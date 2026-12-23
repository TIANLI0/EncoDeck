// SPDX-License-Identifier: GPL-3.0-only
using System.Text;
using EncoDeck.Core.Capabilities;
using EncoDeck.Core.Commands;
using EncoDeck.Core.Devices;
using EncoDeck.Core.Profiles;
using EncoDeck.Core.State;
using EncoDeck.Protocol.Transport;

namespace EncoDeck.Protocol.Brands.Qcy;

/// <summary>Built-in QCY profiles. Only the verified Crossky C50S model is matched.</summary>
public static class QcyProfiles
{
    public static IReadOnlyList<IDeviceProfile> CreateBuiltIn() => [new QcyCrosskyC50sProfile()];
}

/// <summary>
/// QCY Crossky C50S. The control protocol runs over a companion BLE GATT service (0xA001) and every
/// capability is offered only after this connection read back a valid value for it.
/// </summary>
public sealed class QcyCrosskyC50sProfile : IControllableProfile
{
    public const string Id = "qcy-crossky-c50s";

    public static readonly Guid GattServiceId = new("0000a001-0000-1000-8000-00805f9b34fb");

    private const string Evidence = "Verified by read-back on the QCY companion GATT service.";

    internal QcyCrosskyC50sProfile(
        bool batteryConfirmed = false,
        bool firmwareConfirmed = false,
        bool gamingConfirmed = false,
        bool spatialConfirmed = false,
        bool promptVolumeConfirmed = false)
    {
        BatteryConfirmed = batteryConfirmed;
        FirmwareConfirmed = firmwareConfirmed;
        GamingConfirmed = gamingConfirmed;
        SpatialConfirmed = spatialConfirmed;
        PromptVolumeConfirmed = promptVolumeConfirmed;
    }

    internal bool BatteryConfirmed { get; }
    internal bool FirmwareConfirmed { get; }
    internal bool GamingConfirmed { get; }
    internal bool SpatialConfirmed { get; }
    internal bool PromptVolumeConfirmed { get; }

    internal QcyCrosskyC50sProfile With(
        bool battery = false,
        bool firmware = false,
        bool gaming = false,
        bool spatial = false,
        bool promptVolume = false)
    {
        bool newBattery = battery || BatteryConfirmed;
        bool newFirmware = firmware || FirmwareConfirmed;
        bool newGaming = gaming || GamingConfirmed;
        bool newSpatial = spatial || SpatialConfirmed;
        bool newPromptVolume = promptVolume || PromptVolumeConfirmed;
        return newBattery == BatteryConfirmed && newFirmware == FirmwareConfirmed && newGaming == GamingConfirmed
            && newSpatial == SpatialConfirmed && newPromptVolume == PromptVolumeConfirmed
            ? this
            : new QcyCrosskyC50sProfile(newBattery, newFirmware, newGaming, newSpatial, newPromptVolume);
    }

    public string Brand => "qcy";

    public bool IsGeneric => false;

    public string ModelId => Id;

    public string DisplayName => "QCY Crossky C50S";

    public string ImageKey => Id;

    public DeviceForm Form => DeviceForm.Earbuds;

    public IReadOnlyList<Guid> ControlServiceUuids => [GattServiceId];

    public bool ManagesLeAudioLink => false;

    public IReadOnlyCollection<DeviceToggle> Toggles => [DeviceToggle.GamingMode];

    public IDeviceCapabilities Capabilities => DeviceCapabilities.CreateBuilder()
        .Set(DeviceCapability.BatteryLevel, BatteryConfirmed ? CapabilitySupport.Supported : CapabilitySupport.Unknown, Evidence)
        .Set(DeviceCapability.ChargingStatus, CapabilitySupport.Unsupported, "The battery report carries no charging bit.")
        .Set(DeviceCapability.NoiseCancellation, CapabilitySupport.Unsupported, "The open-ear clip design has no noise cancellation.")
        .Set(DeviceCapability.Equalizer, CapabilitySupport.Unsupported, "No equalizer setting is exposed by the state report or write characteristic.")
        .Set(DeviceCapability.SpatialAudio, SpatialConfirmed ? CapabilitySupport.Supported : CapabilitySupport.Unknown, Evidence)
        .Set(DeviceCapability.HeadTracking, CapabilitySupport.Unsupported, "Spatial audio is fixed, without head tracking.")
        .Set(DeviceCapability.GamingMode, GamingConfirmed ? CapabilitySupport.Supported : CapabilitySupport.Unknown, Evidence)
        .Set(DeviceCapability.PromptVolume, PromptVolumeConfirmed ? CapabilitySupport.Supported : CapabilitySupport.Unknown, Evidence)
        .Set(DeviceCapability.FirmwareInformation, FirmwareConfirmed ? CapabilitySupport.Supported : CapabilitySupport.Unknown, Evidence)
        .Build();

    public IReadOnlyList<NoiseControlOption> NoiseControlOptions => [];

    public IReadOnlyList<EqualizerPreset> EqualizerPresets => [];

    public int MatchScore(DeviceIdentity identity) =>
        NormalizeName(identity.Name) == "qcycrosskyc50s" ? 100 : 0;

    /// <summary>Use the same spelling for both the Classic device and companion advertisements.</summary>
    public static string NormalizeName(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return string.Empty;
        try { return new(value.Normalize(NormalizationForm.FormKC).ToLowerInvariant().Where(char.IsLetterOrDigit).ToArray()); }
        catch (ArgumentException) { return string.Empty; } // Malformed UTF-16 in a device name.
    }

    public IDeviceController CreateController(IDuplexByteChannel channel, ControllerContext context) =>
        new QcyDeviceController(channel, context, this);

    public override string ToString() => ModelId;
}
