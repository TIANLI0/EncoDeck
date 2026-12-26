// SPDX-License-Identifier: GPL-3.0-only
using System.Collections.Immutable;
using System.Text;
using EncoDeck.Core.Commands;
using EncoDeck.Core.Configuration;
using EncoDeck.Core.Devices;
using EncoDeck.Core.Privacy;
using EncoDeck.Core.State;
using EncoDeck.Platform.Health;
using EncoDeck.Platform.Settings;
using EncoDeck.Protocol.Oppo.Models;
using EncoDeck.Tests.Protocol;

namespace EncoDeck.Tests.Platform;

public sealed class SpineHealthSyncTests : IDisposable
{
    private readonly string _path = Path.Combine(Path.GetTempPath(), $"encodeck-health-{Guid.NewGuid():N}.dat");
    private readonly DeviceStateStore _store = new();
    private readonly Settings _settings = new();
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private sealed class Settings : ISettingsStore
    {
        public AppSettings Current { get; private set; } = new();
        public event EventHandler<AppSettings>? Changed;
        public void Update(Func<AppSettings, AppSettings> mutate)
        {
            Current = mutate(Current);
            Changed?.Invoke(this, Current);
        }
    }

    private void Enable(bool value) => _settings.Update(s => s with { SpineHealthEnabled = value });

    private static DeviceState Session(string id, bool online = true, bool supported = true)
    {
        var caps = Convert.FromHexString("FF775AEEEE8FA65F5700000000000000");
        if (!supported) caps[5] &= 0xFE;
        return DeviceState.Empty with
        {
            Device = new DeviceIdentity(id, "Earbuds", new BluetoothAddress(0)),
            Profile = new OppoDeviceProfile(OppoModels.EncoX4.Adapt(new(caps), null)),
            Connection = online ? DeviceConnectionState.ControlReady : DeviceConnectionState.PairedNotConnected,
            ControlCapabilities = caps,
        };
    }

    private static SpineHealthState Sample(DateTimeOffset now, int seconds = 1500) => new()
    {
        Active = true, Calibrated = true, LastRead = now,
        Hours = ImmutableDictionary<DateTimeOffset, SpineDuration>.Empty.Add(now, new(seconds, 300, 0)),
    };

    private static async Task EventuallyAsync(Func<bool> condition)
    {
        for (int i = 0; i < 250 && !condition(); i++) await Task.Delay(20, Ct);
        Assert.True(condition());
    }

    [Fact]
    public async Task SpineSync_OnlyRunsWithOptInAndReadySupportedEarbuds()
    {
        int starts = 0, stops = 0;
        async Task<CommandResult> Read(CancellationToken ct)
        {
            Interlocked.Increment(ref starts);
            try { await Task.Delay(Timeout.Infinite, ct); }
            finally { Interlocked.Increment(ref stops); }
            return CommandResult.Ok;
        }

        _store.Reset(Session("x4"));
        await using var sync = new SpineHealthSync(_store, _settings, Read, _path);
        sync.Start();
        Assert.False(_settings.Current.SpineHealthEnabled);
        await Task.Delay(60, Ct);
        Assert.Equal(0, starts);
        _store.Reset(Session("x4", supported: false));
        Enable(true);
        await Task.Delay(60, Ct);
        Assert.Equal(0, starts);
        _store.Reset(Session("x4"));
        await EventuallyAsync(() => starts == 1);
        _store.TryUpdate("x4", s => s with { SpineHealth = Sample(DateTimeOffset.UtcNow) });
        _settings.Update(s => s with { EnableExperimentalFeatures = true });
        Assert.Equal(1, starts);
        _store.Reset(Session("op4"));
        await EventuallyAsync(() => stops == 1 && starts == 2);
        _store.Reset(Session("op4", online: false));
        await EventuallyAsync(() => stops == 2);
        _store.Reset(Session("op4"));
        await EventuallyAsync(() => starts == 3);
        _store.TryUpdate("op4", s => s with { SpineHealth = Sample(DateTimeOffset.UtcNow) });
        Enable(false);
        await EventuallyAsync(() => stops == 3);
        Assert.Empty(_store.Current.SpineHealth.Hours);
        Assert.False(_store.Current.SpineHealth.Active);
    }

    [Fact]
    public async Task SpineSync_RetriesWithoutUserActionAndDoesNotStartOverlappingReads()
    {
        Enable(true);
        _store.Reset(Session("x4"));
        int calls = 0;
        async Task<CommandResult> Read(CancellationToken ct)
        {
            if (Interlocked.Increment(ref calls) == 1) return new(CommandStatus.Timeout);
            await Task.Delay(Timeout.Infinite, ct);
            return CommandResult.Ok;
        }
        await using var sync = new SpineHealthSync(_store, _settings, Read, _path, new FastTimeProvider(300));
        sync.Start();
        await EventuallyAsync(() => _store.Current.SpineHealth.SyncFailed);
        await EventuallyAsync(() => calls == 2);
        Assert.Equal(2, calls);
    }

    [Fact]
    public async Task SpineSync_OfflineRestartRestoresOnlySelectedDeviceAndOptOutErasesFile()
    {
        const string id = "device-with-private-identity";
        var data = Sample(DateTimeOffset.UtcNow);
        Enable(true);
        _store.Reset(Session(id));
        Task<CommandResult> Read(CancellationToken ct)
        {
            _store.TryUpdate(id, s => s with { SpineHealth = data });
            return Task.FromResult(CommandResult.Ok);
        }
        await using (var first = new SpineHealthSync(_store, _settings, Read, _path))
        {
            first.Start();
            await EventuallyAsync(() => File.Exists(_path) || _store.Current.SpineHealth.StorageFailed);
            Assert.False(_store.Current.SpineHealth.StorageFailed);
        }
        var raw = Encoding.UTF8.GetString(await File.ReadAllBytesAsync(_path, Ct));
        Assert.DoesNotContain(id, raw);
        Assert.DoesNotContain("Hours", raw);
        _store.Reset(Session(id, online: false));
        await using var second = new SpineHealthSync(_store, _settings, Read, _path);
        second.Start();
        await EventuallyAsync(() => _store.Current.SpineHealth.Hours.Count == 1);
        Assert.Equal(data.Hours, _store.Current.SpineHealth.Hours);
        Assert.Null(_store.Current.SpineHealth.Calibrated);
        Assert.False(_store.Current.SpineHealth.Active);
        _store.Reset(Session("different", online: false));
        Assert.Empty(_store.Current.SpineHealth.Hours);
        _store.Reset(Session(id, online: false));
        await EventuallyAsync(() => _store.Current.SpineHealth.Hours.Count == 1);
        Enable(false);
        Enable(true);
        await EventuallyAsync(() => !File.Exists(_path));
        Assert.Empty(_store.Current.SpineHealth.Hours);
    }

    [Fact]
    public async Task SpineArchive_LockedFileAtOptOutCannotRestorePriorRecords()
    {
        var archive = new SpineHistoryArchive(_path);
        var now = DateTimeOffset.Now;
        await archive.SaveAsync("device", Sample(now));
        using (var locked = File.Open(_path, FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            Assert.Throws<IOException>(archive.Clear);
            await Assert.ThrowsAsync<IOException>(() => archive.RestoreAsync("device", now.AddDays(-6), now));
        }
        Assert.Null(await archive.RestoreAsync("device", now.AddDays(-6), now));
        Assert.False(File.Exists(_path));
    }

    [Fact]
    public async Task SpineArchive_PrunesAcrossAllDevicesAtLocalMidnightAndDoesNotMixThem()
    {
        var first = SpineHealthState.StartOfWeek(TimeProvider.System);
        var now = DateTimeOffset.Now;
        var archive = new SpineHistoryArchive(_path);
        await archive.SaveAsync("first", Sample(first.AddMinutes(-1)));
        await archive.SaveAsync("second", Sample(first, 700));
        await archive.SaveAsync("third", Sample(now, 1200));
        var reloaded = new SpineHistoryArchive(_path);
        Assert.Null(await reloaded.RestoreAsync("first", first, now));
        Assert.Equal(700, (await reloaded.RestoreAsync("second", first, now))!.Hours[first].Good);
        Assert.Equal(1200, (await reloaded.RestoreAsync("third", first, now))!.Hours[now].Good);
        Assert.Null(await reloaded.RestoreAsync("third", now.AddDays(1), now.AddDays(8)));
        Assert.False(File.Exists(_path));
    }

    public void Dispose()
    {
        File.Delete(_path);
        File.Delete(_path + ".tmp");
    }
}
