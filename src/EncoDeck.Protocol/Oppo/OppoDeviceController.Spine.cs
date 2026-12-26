// SPDX-License-Identifier: GPL-3.0-only
using System.Threading.Channels;
using EncoDeck.Core.Commands;
using EncoDeck.Core.State;

namespace EncoDeck.Protocol.Oppo;

public sealed partial class OppoDeviceController
{
    private TaskCompletionSource<byte>? _calibration;
    private Channel<byte[]>? _history;
    private int _spineBusy;
    private DateTime? _historyDay;

    internal static bool IsSpineFeature(byte id) => id is 0x22 or 0x23 or 0x24 or 0x3C;

    private bool SupportsSpine => _remoteCapabilities?.Allows(OppoCommand.QuerySpineHistory) == true
        && Model.FeatureSwitches.Any(f => f.Toggle == DeviceToggle.SpineMonitoring);

    private static bool IsReportingSwitch(DeviceToggle toggle) => toggle is DeviceToggle.WindNoiseReduction
        or DeviceToggle.SpineMonitoring or DeviceToggle.SpineFatigueReminder
        or DeviceToggle.SpineExerciseReminder or DeviceToggle.SpineReminderTone;

    private CommandResult? CheckReportedSwitch(DeviceToggle toggle, bool enabled)
    {
        var state = _store.Current;
        if (state.Device?.DeviceId != _identity.DeviceId || !state.Toggles.TryGetValue(toggle, out var report)
            || report.Source is not (StateSource.QueryResponse or StateSource.DeviceNotification or StateSource.CommandConfirmation))
            return CommandResult.Unsupported("No current switch status from the earbuds.");
        if (toggle == DeviceToggle.WindNoiseReduction)
            return _remoteCapabilities?.SupportsWindNoiseReduction == true ? null : CommandResult.Unsupported("Wind noise reduction unavailable.");
        if (!SupportsSpine || !state.SpineHealth.Active) return CommandResult.Unsupported("Neck posture monitoring unavailable.");
        if (state.SpineHealth.Calibrating) return new(CommandStatus.Rejected, "calibrating");
        if (!enabled) return null;
        if (state.SpineHealth.Calibrated != true) return new(CommandStatus.Rejected, "calibration-required");
        if (toggle != DeviceToggle.SpineMonitoring &&
            (!state.Toggles.TryGetValue(DeviceToggle.SpineMonitoring, out var monitoring) || !monitoring.Value
                || monitoring.Source is StateSource.Optimistic or StateSource.Cache))
            return new(CommandStatus.Rejected, "monitoring-required");
        return null;
    }

    private void UpdateSpine(Func<SpineHealthState, SpineHealthState> update) =>
        _store.TryUpdate(_identity.DeviceId, s => s.SpineHealth.Active ? s with { SpineHealth = update(s.SpineHealth) } : s);

    private async Task<bool?> ReadCalibrationAsync(CancellationToken ct)
    {
        var response = await QueryAsync(new(OppoCommand.QuerySpineCalibration, []), ct).ConfigureAwait(false);
        ct.ThrowIfCancellationRequested();
        return response?.Response?.Payload switch
        {
            [0, 0, ..] => false,
            [0, 1, ..] => true,
            _ => null,
        };
    }

    private void ApplySpineEvent(byte[] payload)
    {
        switch (payload)
        {
            case [1, var result, ..]:
                Volatile.Read(ref _calibration)?.TrySetResult(result);
                break;
            case [3, ..]:
                // No background collection, including unsolicited data from another host.
                Volatile.Read(ref _history)?.Writer.TryWrite(payload);
                break;
        }
    }

    public async Task<CommandResult> CalibrateSpineAsync(CancellationToken cancellationToken = default)
    {
        if (!SupportsSpine || _remoteCapabilities?.Allows(OppoCommand.SetDetectionMode) != true)
            return CommandResult.Unsupported("Neck posture calibration unavailable.");
        if (!_session.IsOpen) return CommandResult.NotConnected;
        if (Interlocked.CompareExchange(ref _spineBusy, 1, 0) != 0) return new(CommandStatus.Rejected, "busy");
        var completion = new TaskCompletionSource<byte>(TaskCreationOptions.RunContinuationsAsynchronously);
        bool started = false;
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, _keepAliveStop.Token);
        try
        {
            var ct = linked.Token;
            if (_store.Current.IsFitTestRunning) return new(CommandStatus.Rejected, "busy");
            if (_store.Current.SpineHealth is not { Active: true, Calibrated: not null })
                return new(CommandStatus.Rejected, "calibration-unknown");
            var wear = await QueryAsync(new(OppoCommand.QueryWearState, []), ct).ConfigureAwait(false);
            ct.ThrowIfCancellationRequested();
            if (wear?.Response is not { } frame || !OppoParsers.TryParseWearState(frame, out var entries)
                || !entries.Any(e => e.Component == 1 && e.IsInEar) || !entries.Any(e => e.Component == 2 && e.IsInEar))
                return new(CommandStatus.Rejected, WearRequiredDetail);
            UpdateSpine(s => s with { Calibrating = true });
            Volatile.Write(ref _calibration, completion);
            started = true;
            var start = await SendAckedAsync(new(OppoCommand.SetDetectionMode, [6, 1], SequenceMode.FixedSet), ct).ConfigureAwait(false);
            if (!start.IsSuccess)
            {
                started = start.Status is CommandStatus.Cancelled or CommandStatus.Timeout;
                return start;
            }
            // An ACK accepts the request. Only the sensor's subsequent result means success.
            var result = await completion.Task.WaitAsync(TimeSpan.FromSeconds(15), _time, ct).ConfigureAwait(false);
            started = false;
            if (result != 0) return new(CommandStatus.Rejected, "calibration-failed");
            bool calibrated = await ReadCalibrationAsync(ct).ConfigureAwait(false) ?? true;
            UpdateSpine(s => s with { Calibrated = calibrated });
            return calibrated ? CommandResult.Ok : new(CommandStatus.Rejected, "calibration-failed");
        }
        catch (TimeoutException) { return new(CommandStatus.Timeout); }
        catch (OperationCanceledException) { return new(CommandStatus.Cancelled); }
        finally
        {
            Volatile.Write(ref _calibration, null);
            if (started && _session.IsOpen)
                await SendAckedAsync(new(OppoCommand.SetDetectionMode, [6, 0], SequenceMode.FixedSet), CancellationToken.None).ConfigureAwait(false);
            UpdateSpine(s => s with { Calibrating = false });
            Volatile.Write(ref _spineBusy, 0);
        }
    }

    public async Task<CommandResult> ReadSpineHistoryAsync(CancellationToken cancellationToken = default)
    {
        if (!SupportsSpine) return CommandResult.Unsupported("Neck posture history unavailable.");
        if (!_session.IsOpen) return CommandResult.NotConnected;
        if (Interlocked.CompareExchange(ref _spineBusy, 1, 0) != 0) return new(CommandStatus.Rejected, "busy");
        const int maxPages = SpineHealthState.Days * 25 + 1;
        var channel = Channel.CreateBounded<byte[]>(maxPages);
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, _keepAliveStop.Token);
        try
        {
            var ct = linked.Token;
            var midnight = _time.GetLocalNow().Date;
            var first = SpineHealthState.StartOfWeek(_time);
            var since = _historyDay == midnight && _store.Current.SpineHealth.Active
                ? new DateTimeOffset(midnight, _time.LocalTimeZone.GetUtcOffset(midnight)) : first;
            ct.ThrowIfCancellationRequested();
            _store.TryUpdate(_identity.DeviceId, s => ct.IsCancellationRequested ? s :
                s with { SpineHealth = s.SpineHealth with { Active = true, Reading = true, SyncFailed = false } });
            byte[] ids = [.. Model.FeatureStatusIds.Where(IsSpineFeature)];
            await QueryAsync(new(OppoCommand.QueryFeatureStatus, [(byte)ids.Length, .. ids], SequenceMode.FixedQuery), ct).ConfigureAwait(false);
            bool? calibrated = await ReadCalibrationAsync(ct).ConfigureAwait(false);
            UpdateSpine(s => s with { Calibrated = calibrated });
            ct.ThrowIfCancellationRequested();
            Volatile.Write(ref _history, channel);
            if (!await _session.SendAsync(OppoCommand.QuerySpineHistory, OppoSpineHistory.Request(since), cancellationToken: ct).ConfigureAwait(false))
                return CommandResult.NotConnected;

            // The device can split hourly records across notifications, without an end marker.
            // Keep the previous result intact until a complete, validated response arrives.
            var hours = _store.Current.SpineHealth.Hours.ToBuilder();
            foreach (var key in hours.Keys.Where(k => k < first).ToArray()) hours.Remove(key);
            for (int page = 0; page < maxPages; page++)
            {
                using var timeout = new CancellationTokenSource(page == 0 ? TimeSpan.FromSeconds(6) : TimeSpan.FromMilliseconds(600), _time);
                using var read = CancellationTokenSource.CreateLinkedTokenSource(ct, timeout.Token);
                byte[] payload;
                try { payload = await channel.Reader.ReadAsync(read.Token).ConfigureAwait(false); }
                catch (OperationCanceledException) when (!ct.IsCancellationRequested && timeout.IsCancellationRequested)
                {
                    if (page == 0) return new(CommandStatus.Timeout);
                    break;
                }
                if (!OppoSpineHistory.TryRead(payload, since, _time.GetUtcNow(), out var items))
                    return new(CommandStatus.Rejected, "invalid-history");
                foreach (var (start, duration) in items) hours[start] = duration;
                if (hours.Count > SpineHealthState.Days * 25) return new(CommandStatus.Rejected, "invalid-history");
                if (payload[1] == 0) break;
                if (page == maxPages - 1) return new(CommandStatus.Rejected, "invalid-history");
            }
            ct.ThrowIfCancellationRequested();
            _historyDay = midnight;
            UpdateSpine(s => ct.IsCancellationRequested ? s : s with { Hours = hours.ToImmutable(), LastRead = _time.GetUtcNow() });
            return CommandResult.Ok;
        }
        catch (ChannelClosedException) { return CommandResult.NotConnected; }
        catch (OperationCanceledException) { return new(CommandStatus.Cancelled); }
        finally
        {
            Volatile.Write(ref _history, null);
            UpdateSpine(s => s with { Reading = false });
            Volatile.Write(ref _spineBusy, 0);
        }
    }
}
