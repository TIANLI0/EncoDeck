// SPDX-License-Identifier: GPL-3.0-only
namespace EncoDeck.Bluetooth;

/// <summary>Under DeviceManager's connection lock, remember links already announced across monitor replacements.</summary>
internal sealed class LinkAnnouncements
{
    private readonly HashSet<string> _announced = new(StringComparer.Ordinal);

    public void RetainConnected(IReadOnlySet<string> connected) => _announced.RemoveWhere(id => !connected.Contains(id));

    // A real down/up transition is authoritative even if it was too short for the paired-device
    // watcher to see. The popup policy still debounces reconnect jitter.
    public bool ShouldAnnounce(string id, bool initial) => _announced.Add(id) || !initial;
}
