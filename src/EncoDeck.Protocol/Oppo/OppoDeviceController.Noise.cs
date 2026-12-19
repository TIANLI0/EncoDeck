// SPDX-License-Identifier: GPL-3.0-only
using EncoDeck.Core.Commands;
using EncoDeck.Core.State;
using Microsoft.Extensions.Logging;

namespace EncoDeck.Protocol.Oppo;

public sealed partial class OppoDeviceController
{
    public const string LeAudioNoiseRejectedDetail = "le-audio-noise-rejected";

    // Only a native RFCOMM controller gets this factory. The main session stays open and
    // continues handling notifications throughout the short GATT transaction.
    internal Func<CancellationToken, Task<OppoSession?>>? OpenPrimaryGattSession { get; init; }
    private readonly SemaphoreSlim _noiseGate = new(1, 1);

    private async Task<CommandResult> SetNoiseModeAsync(NoiseControlState target, OppoRequest request, CancellationToken cancellationToken)
    {
        OppoSession? gatt = null;
        DeviceState Preview(DeviceState state) =>
            state with { NoiseControl = Observed.From(target, _time.GetUtcNow(), StateSource.Optimistic) };

        if (!Model.PreferGattNoiseOnLeAudio || OpenPrimaryGattSession is null
            || _store.Current is not { IsLeAudio: true, LinkViaBridge: false })
            return await ExecuteConfirmedAsync(PendingKeys.NoiseControl, Preview, request, ReadBackAsync, cancellationToken).ConfigureAwait(false);

        // Never overlap two subscriptions to the same characteristic (one would unsubscribe the other).
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, _session.Lifetime);
        try { await _noiseGate.WaitAsync(linked.Token).ConfigureAwait(false); }
        catch (OperationCanceledException)
        {
            return cancellationToken.IsCancellationRequested ? new(CommandStatus.Cancelled) : CommandResult.NotConnected;
        }

        try
        {
            return await ExecuteConfirmedAsync(PendingKeys.NoiseControl, Preview, request, ReadBackAsync,
                linked.Token, send: SendAsync).ConfigureAwait(false);
        }
        finally
        {
            try
            {
                if (gatt is not null)
                {
                    gatt.UnsolicitedFrame -= OnGattNoise;
                    await gatt.DisposeAsync().ConfigureAwait(false);
                }
            }
            finally { _noiseGate.Release(); }
        }

        async Task<RequestResult> SendAsync(CancellationToken ct)
        {
            gatt = await TryOpenNoiseGattAsync(OpenPrimaryGattSession, ct).ConfigureAwait(false);
            ct.ThrowIfCancellationRequested();
            var state = _store.Current;
            if (!_session.IsOpen || state.Device?.DeviceId != _identity.DeviceId || !state.IsLeAudio || state.LinkViaBridge
                || !Model.PreferGattNoiseOnLeAudio)
                return new(RequestStatus.Cancelled, null);

            // Only fall back before the SET. From this point onward a lost response permits GETs only.
            if (gatt is null && (ProductId is not { } pid || !Model.ProductIds.Contains(pid)))
                return new(RequestStatus.Cancelled, null);
            if (gatt is not null) gatt.UnsolicitedFrame += OnGattNoise;
            _logger.LogInformation("LE Audio noise control via {Transport}", gatt is null ? "RFCOMM" : "primary GATT");
            return await (gatt ?? _session).RequestAsync(request, CommandTimeout, ct).ConfigureAwait(false);
        }

        async Task<(bool Matches, RequestStatus Status)> ReadBackAsync(CancellationToken ct)
        {
            var readBack = await (gatt ?? _session).RequestAsync(NoiseQuery, CommandTimeout, ct).ConfigureAwait(false);
            if (gatt is not null && readBack.Response is null && !ct.IsCancellationRequested && _session.IsOpen)
                readBack = await _session.RequestAsync(NoiseQuery, CommandTimeout, ct).ConfigureAwait(false);
            if (readBack.Response is not { } frame) return (false, readBack.Status);
            var actual = ApplyNoise(frame, StateSource.CommandConfirmation);
            bool matches = actual is not null && actual.Mode == target.Mode && (target.LevelId is null || actual.LevelId == target.LevelId);
            return (matches, RequestStatus.Success);
        }
    }

    // The X4 can push 0x0204/03 before 0x8404, including the current smart level.
    // Other notifications and replies belong to the long-lived session.
    private void OnGattNoise(object? sender, OppoFrame frame)
    {
        if (frame.Command == OppoCommand.DeviceEvent && frame.Payload is [OppoEventCode.NoiseControl, ..])
            ApplyNoise(frame, StateSource.DeviceNotification);
    }

    private async Task<OppoSession?> TryOpenNoiseGattAsync(Func<CancellationToken, Task<OppoSession?>> open, CancellationToken ct)
    {
        // A silent earbud can have the service but not the control role. Check its response
        // before committing to that transport. Do not initialize a second full controller.
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(ct);
        deadline.CancelAfter(CommandTimeout);
        OppoSession? candidate = null;
        try
        {
            candidate = await open(deadline.Token).ConfigureAwait(false);
            if (candidate is null) return null;
            var hello = await candidate.RequestAsync(new(OppoCommand.Handshake, []), CommandTimeout, deadline.Token).ConfigureAwait(false);
            if (hello.Response is not { } hs) return null;
            if (!OppoCapabilityBitmap.TryParse(hs, out var caps) || !caps!.Allows(OppoCommand.SetNoiseControl))
                throw new InvalidDataException("Primary GATT handshake did not confirm noise control support.");
            var identity = await candidate.RequestAsync(new(OppoCommand.QueryProductId, []), CommandTimeout, deadline.Token).ConfigureAwait(false);
            if (identity.Response is not { } id) return null;
            if (!OppoParsers.TryParseProductId(id, out uint pid) || !Model.ProductIds.Contains(pid))
                throw new InvalidDataException("Primary GATT product ID differs from the connected model.");
            var ready = candidate;
            candidate = null;
            return ready;
        }
        catch (OperationCanceledException) when (deadline.IsCancellationRequested && !ct.IsCancellationRequested) { return null; }
        finally
        {
            if (candidate is not null) await candidate.DisposeAsync().ConfigureAwait(false);
        }
    }
}
