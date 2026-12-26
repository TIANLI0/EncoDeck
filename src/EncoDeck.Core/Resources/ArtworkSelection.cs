// SPDX-License-Identifier: GPL-3.0-only
namespace EncoDeck.Core.Resources;

public static class ArtworkSelection
{
    /// <summary>Prefer all usable device-specific choices, including the day popup on a dark desktop.</summary>
    public static DeviceResourceFile? ForDevice(IDeviceResourceProvider provider, DeviceResourceKey key, DeviceResourceRole role)
    {
        DeviceResourceFile? Lookup(DeviceResourceRole slot)
        {
            var file = provider.Resolve(key, slot);
            return key.Brand == "huawei" ? HuaweiArtworkPolicy.ForRole(file, slot) : file;
        }

        var chosen = Lookup(role);
        if (chosen is not null || role is not (DeviceResourceRole.PopupAnimation or DeviceResourceRole.PopupAnimationDark))
            return chosen;
        // A device's day popup also works at night. A night-only override leaves daytime free.
        if (role == DeviceResourceRole.PopupAnimationDark && Lookup(DeviceResourceRole.PopupAnimation) is not null)
            return null;
        return provider.Resolve(DeviceResourceKey.SharedPopup, role) is { } shared
            ? shared with { FromSharedPopup = true } : null;
    }
}
