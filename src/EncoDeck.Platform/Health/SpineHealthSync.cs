// SPDX-License-Identifier: GPL-3.0-only
using EncoDeck.Core.Commands;
using EncoDeck.Core.Configuration;
using EncoDeck.Core.Devices;
using EncoDeck.Core.State;
using EncoDeck.Platform.Settings;
using EncoDeck.Protocol.Oppo.Models;

namespace EncoDeck.Platform.Health;

/// <summary>One read-only poller for the selected control session, independent of window lifetime.</summary>
public sealed class SpineHealthSync(IDeviceStateStore store, ISettingsStore settings,
    Func<CancellationToken, Task<CommandResult>> read, string archivePath, TimeProvider? clock = null) : IAsyncDisposable
{
    private readonly Lock _gate = new();
    private readonly TimeProvider _time = clock ?? TimeProvider.System;
    private readonly SpineHistoryArchive _archive = new(archivePath);
    private CancellationTokenSource? _stop;
    private Task _worker = Task.CompletedTask;
    private (bool Enabled, string? Device, bool Ready)? _session;
    private bool _disposed;

    public static bool Supported(DeviceState state) =>
        state.Profile is OppoDeviceProfile p && p.Definition.FeatureSwitches.Any(f => f.Toggle == DeviceToggle.SpineMonitoring);

    public void Start()
    {
        settings.Changed += OnSettings;
        store.StateChanged += OnState;
        Reconcile();
    }

    private void OnSettings(object? sender, AppSettings e) => Reconcile();
    private void OnState(object? sender, DeviceStateChangedEventArgs e) => Reconcile();

    private void Reconcile()
    {
        lock (_gate)
        {
            if (_disposed) return;
            var state = store.Current;
            bool enabled = settings.Current.SpineHealthEnabled;
            string? id = enabled ? state.Device?.DeviceId : null;
            bool ready = id is not null && state.Connection == DeviceConnectionState.ControlReady && Supported(state);
            var next = (enabled, id, ready);
            if (_session == next) return;
            var previous = _session?.Device;
            _session = next;
            var prior = _worker;
            var priorStop = _stop;
            priorStop?.Cancel();
            if (previous is not null)
                store.TryUpdate(previous, s => id == previous ? SpineHealthState.EndSession(s)
                    : SpineHealthState.EndSession(s) with { SpineHealth = new() });
            var stop = _stop = new CancellationTokenSource();
            // Serialize file access, including rapid off/on and device changes. An opt-out
            // must still erase the archive if another session begins before deletion finishes.
            _worker = Task.Run(async () =>
            {
                try { await prior.ConfigureAwait(false); }
                finally { priorStop?.Dispose(); }
                if (enabled) await RunAsync(id, ready, stop.Token).ConfigureAwait(false);
                else
                {
                    try { _archive.Clear(); }
                    catch (Exception e) when (e is IOException or UnauthorizedAccessException)
                    {
                        store.TryUpdate(null, s => s with
                        {
                            LastError = new DeviceError("Unable to delete local posture history.", null,
                                _time.GetUtcNow(), "Health_ClearFailed"),
                        });
                    }
                }
            });
        }
    }

    private async Task RunAsync(string? id, bool ready, CancellationToken ct)
    {
        DateTime? day = null;
        try
        {
            while (!ct.IsCancellationRequested)
            {
                var today = _time.GetLocalNow().Date;
                if (day != today)
                {
                    day = today;
                    var first = SpineHealthState.StartOfWeek(_time);
                    SpineRecord? saved = null;
                    bool failed = false;
                    try { saved = await _archive.RestoreAsync(id, first, _time.GetUtcNow()).ConfigureAwait(false); }
                    catch (Exception) { failed = true; }
                    if (id is not null)
                    {
                        store.TryUpdate(id, s =>
                        {
                            if (ct.IsCancellationRequested) return s;
                            var current = s.SpineHealth;
                            var hours = current.Hours.RemoveRange(current.Hours.Keys.Where(h => h < first));
                            if (saved is not null) hours = saved.Hours.SetItems(hours);
                            return s with { SpineHealth = current with
                            {
                                Hours = hours, LastRead = current.LastRead ?? saved?.LastRead, StorageFailed = failed,
                            } };
                        });
                    }
                }

                var tomorrow = today.AddDays(1);
                var untilTomorrow = new DateTimeOffset(tomorrow, _time.LocalTimeZone.GetUtcOffset(tomorrow)) - _time.GetUtcNow();
                if (untilTomorrow <= TimeSpan.Zero) continue;
                if (!ready || id is null)
                {
                    await Task.Delay(untilTomorrow, _time, ct).ConfigureAwait(false);
                    continue;
                }
                var state = store.Current;
                if (state.Device?.DeviceId != id || !settings.Current.SpineHealthEnabled || !Supported(state)
                    || state.Connection != DeviceConnectionState.ControlReady) return;
                if (state.SpineHealth.Calibrating || state.IsFitTestRunning || state.IsPending(PendingKeys.AnyToggle))
                {
                    await Task.Delay(TimeSpan.FromSeconds(5), _time, ct).ConfigureAwait(false);
                    continue;
                }
                bool success;
                try { success = (await read(ct).ConfigureAwait(false)).IsSuccess; }
                catch (Exception) { ct.ThrowIfCancellationRequested(); success = false; }
                ct.ThrowIfCancellationRequested();
                var updated = store.Current;
                if (updated.Device?.DeviceId != id) return;
                bool storageFailed = updated.SpineHealth.StorageFailed;
                if (success && updated.SpineHealth.Hours.Count != 0)
                {
                    try
                    {
                        await _archive.SaveAsync(id, updated.SpineHealth).ConfigureAwait(false);
                        storageFailed = false;
                    }
                    catch (Exception) { storageFailed = true; }
                }
                store.TryUpdate(id, s => ct.IsCancellationRequested ? s :
                    s with { SpineHealth = s.SpineHealth with { SyncFailed = !success, StorageFailed = storageFailed } });
                var interval = TimeSpan.FromMinutes(success ? 5 : 1);
                await Task.Delay(interval < untilTomorrow ? interval : untilTomorrow, _time, ct).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { }
    }

    public async ValueTask DisposeAsync()
    {
        settings.Changed -= OnSettings;
        store.StateChanged -= OnState;
        lock (_gate)
        {
            if (_disposed) return;
            _disposed = true;
            _stop?.Cancel();
        }
        await _worker.ConfigureAwait(false);
        _stop?.Dispose();
    }
}
