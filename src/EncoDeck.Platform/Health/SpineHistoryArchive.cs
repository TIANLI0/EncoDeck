// SPDX-License-Identifier: GPL-3.0-only
using System.Collections.Immutable;
using System.Runtime.InteropServices.WindowsRuntime;
using System.Text.Json;
using System.Text.Json.Serialization;
using EncoDeck.Core.State;
using Windows.Security.Cryptography.DataProtection;

namespace EncoDeck.Platform.Health;

internal sealed record SpineRecord(DateTimeOffset LastRead, ImmutableDictionary<DateTimeOffset, SpineDuration> Hours);

[JsonSourceGenerationOptions(IgnoreReadOnlyProperties = true)]
[JsonSerializable(typeof(Dictionary<string, SpineRecord>), TypeInfoPropertyName = "Records")]
internal sealed partial class SpineArchiveJson : JsonSerializerContext;

/// <summary>Private per-device history. Only the sync worker accesses this file.</summary>
internal sealed class SpineHistoryArchive(string path)
{
    private Dictionary<string, SpineRecord>? _records;
    private bool _erasePending;
    private string TemporaryPath => path + ".tmp";

    public void Clear()
    {
        _records = null;
        _erasePending = true;
        try
        {
            File.Delete(path);
            File.Delete(TemporaryPath);
        }
        catch (DirectoryNotFoundException) { }
        _erasePending = false;
    }

    public async Task<SpineRecord?> RestoreAsync(string? id, DateTimeOffset first, DateTimeOffset now)
    {
        // A locked file at opt-out must not become visible again on a quick re-enable.
        if (_erasePending) Clear();
        if (_records is null)
        {
            if (File.Exists(path))
            {
                var bytes = await File.ReadAllBytesAsync(path).ConfigureAwait(false);
                var plain = await new DataProtectionProvider().UnprotectAsync(bytes.AsBuffer());
                _records = JsonSerializer.Deserialize(plain.ToArray(), SpineArchiveJson.Default.Records);
            }
            _records ??= [];
        }
        bool changed = false;
        foreach (var (device, record) in _records.ToArray())
        {
            var valid = record.Hours.RemoveRange(record.Hours.Keys.Where(h => h < first || h > now));
            if (valid.Count == 0) changed |= _records.Remove(device);
            else if (valid.Count != record.Hours.Count)
            {
                _records[device] = record with { Hours = valid };
                changed = true;
            }
        }
        if (changed) await SaveAsync().ConfigureAwait(false);
        return id is null ? null : _records.GetValueOrDefault(id);
    }

    public async Task SaveAsync(string id, SpineHealthState health)
    {
        if (health.LastRead is not { } last || health.Hours.Count == 0) return;
        if (_erasePending) Clear();
        _records ??= [];
        _records[id] = new(last, health.Hours);
        await SaveAsync().ConfigureAwait(false);
    }

    private async Task SaveAsync()
    {
        if (_records is not { Count: > 0 }) { File.Delete(path); return; }
        var plain = JsonSerializer.SerializeToUtf8Bytes(_records, SpineArchiveJson.Default.Records);
        var blob = await new DataProtectionProvider("LOCAL=user").ProtectAsync(plain.AsBuffer());
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        try
        {
            await File.WriteAllBytesAsync(TemporaryPath, blob.ToArray()).ConfigureAwait(false);
            File.Move(TemporaryPath, path, overwrite: true);
        }
        finally { File.Delete(TemporaryPath); }
    }
}
