// SPDX-License-Identifier: GPL-3.0-only
// Protocol facts from RoseLink 3.8.6 over Android Bluetooth SPP, verified on a
// ROSE Ceramics MK2 (weak water sand / 弱水时砂) running firmware 160.
using System.Text;
using EncoDeck.Core.Capabilities;
using EncoDeck.Core.Commands;
using EncoDeck.Core.Devices;
using EncoDeck.Core.Profiles;
using EncoDeck.Core.State;
using EncoDeck.Protocol.Transport;

namespace EncoDeck.Protocol.Brands.Rose;

/// <summary>Built-in ROSE profiles. Only the Ceramics MK2 model is verified, so only it is matched.</summary>
public static class RoseProfiles
{
    public static IReadOnlyList<IDeviceProfile> CreateBuiltIn() => [new RoseCeramicsMk2Profile()];
}

/// <summary>
/// ROSE Ceramics MK2. Noise control, ANC level, EQ and gaming mode are offered only after a valid
/// value for them has been received on this connection, whether from a query response or an
/// unsolicited device push.
/// </summary>
public sealed class RoseCeramicsMk2Profile : IControllableProfile
{
    private const string Evidence = "RoseLink 3.8.6 capture on ROSE Ceramics MK2, firmware 160.";

    public const string Id = "rose-ceramics-mk2";

    private const string ModelBody = "ceramicsmk2";
    private static readonly string[] BrandPrefixes = ["rose", "rosetechnics", "弱水时砂"];

    internal RoseCeramicsMk2Profile(
        bool noiseConfirmed = false,
        bool ancLevelConfirmed = false,
        bool eqConfirmed = false,
        bool gameConfirmed = false)
    {
        NoiseConfirmed = noiseConfirmed;
        AncLevelConfirmed = ancLevelConfirmed;
        EqConfirmed = eqConfirmed;
        GameConfirmed = gameConfirmed;
    }

    internal bool NoiseConfirmed { get; }
    internal bool AncLevelConfirmed { get; }
    internal bool EqConfirmed { get; }
    internal bool GameConfirmed { get; }

    internal RoseCeramicsMk2Profile With(bool noise = false, bool ancLevel = false, bool eq = false, bool game = false) =>
        new(noise || NoiseConfirmed, ancLevel || AncLevelConfirmed, eq || EqConfirmed, game || GameConfirmed);

    public string Brand => "rose";

    public bool IsGeneric => false;

    public string ModelId => Id;

    public string DisplayName => "ROSE Ceramics MK2";

    public string ImageKey => Id;

    public DeviceForm Form => DeviceForm.Earbuds;

    public IReadOnlyList<Guid> ControlServiceUuids => [new("0cf12d31-fac3-4553-bd80-d6832e7b3931")];

    /// <summary>Control runs over Classic SPP; whether audio uses LE Audio is Windows' decision.</summary>
    public bool ManagesLeAudioLink => false;

    public IReadOnlyCollection<DeviceToggle> Toggles => GameConfirmed ? [DeviceToggle.GamingMode] : [];

    public IDeviceCapabilities Capabilities => DeviceCapabilities.CreateBuilder()
        .Set(DeviceCapability.BatteryLevel, CapabilitySupport.Supported, Evidence)
        // The status frames captured so far carry no charging bit; nothing is claimed.
        .Set(DeviceCapability.ChargingStatus, CapabilitySupport.Unsupported, "Not reported by the ROSE status frames.")
        .Set(DeviceCapability.FirmwareInformation, CapabilitySupport.Supported, Evidence)
        .Set(DeviceCapability.NoiseCancellation, NoiseConfirmed ? CapabilitySupport.Supported : CapabilitySupport.Unknown, Evidence)
        .Set(DeviceCapability.NoiseCancellationLevel, NoiseConfirmed && AncLevelConfirmed ? CapabilitySupport.Supported : CapabilitySupport.Unknown, Evidence)
        .Set(DeviceCapability.AdaptiveNoiseCancellation, CapabilitySupport.Unsupported, "The firmware has no adaptive noise mode.")
        .Set(DeviceCapability.Equalizer, EqConfirmed ? CapabilitySupport.Supported : CapabilitySupport.Unknown, Evidence)
        .Set(DeviceCapability.CustomEqualizer, CapabilitySupport.Unsupported, "The firmware has three fixed presets.")
        .Set(DeviceCapability.GamingMode, GameConfirmed ? CapabilitySupport.Supported : CapabilitySupport.Unknown, Evidence)
        .Build();

    public IReadOnlyList<NoiseControlOption> NoiseControlOptions => !NoiseConfirmed
        ? []
        : AncLevelConfirmed ? LevelOptions : ModeOnlyOptions;

    private static readonly IReadOnlyList<NoiseControlOption> ModeOnlyOptions =
    [
        new(NoiseControlMode.Off, null, "Off", "NoiseMode_Off", CapabilitySupport.Supported),
        new(NoiseControlMode.NoiseCancellation, null, "Noise cancelling", "NoiseMode_NoiseCancellation", CapabilitySupport.Supported),
        new(NoiseControlMode.NoiseCancellation, "anti-wind", "Anti-wind", "NoiseLevel_AntiWind", CapabilitySupport.Supported),
        new(NoiseControlMode.Transparency, null, "Transparency", "NoiseMode_Transparency", CapabilitySupport.Supported),
    ];

    private static readonly IReadOnlyList<NoiseControlOption> LevelOptions =
    [
        new(NoiseControlMode.Off, null, "Off", "NoiseMode_Off", CapabilitySupport.Supported),
        new(NoiseControlMode.NoiseCancellation, "deep", "Deep", "NoiseLevel_Deep", CapabilitySupport.Supported),
        new(NoiseControlMode.NoiseCancellation, "medium", "Moderate", "NoiseLevel_Medium", CapabilitySupport.Supported),
        new(NoiseControlMode.NoiseCancellation, "light", "Low", "NoiseLevel_Light", CapabilitySupport.Supported),
        new(NoiseControlMode.NoiseCancellation, "anti-wind", "Anti-wind", "NoiseLevel_AntiWind", CapabilitySupport.Supported),
        new(NoiseControlMode.Transparency, null, "Transparency", "NoiseMode_Transparency", CapabilitySupport.Supported),
    ];

    private static readonly IReadOnlyList<EqualizerPreset> EqPresets =
    [
        new("0", "HIFI", "Rose_Eq_Hifi", CapabilitySupport.Supported),
        new("1", "POP", "Rose_Eq_Pop", CapabilitySupport.Supported),
        new("2", "ROCK", "Rose_Eq_Rock", CapabilitySupport.Supported),
    ];

    public IReadOnlyList<EqualizerPreset> EqualizerPresets => EqConfirmed ? EqPresets : [];

    /// <summary>
    /// Accepts a brand prefix (<c>rose</c>, <c>rosetechnics</c>, <c>弱水时砂</c>) followed by exactly
    /// <c>ceramicsmk2</c>; the bare model name and adjacent models are left to other profiles.
    /// </summary>
    public int MatchScore(DeviceIdentity identity)
    {
        string name = RoseName.Normalize(identity.Name);
        foreach (string prefix in BrandPrefixes)
            if (name.StartsWith(prefix, StringComparison.Ordinal) && name[prefix.Length..] == ModelBody)
                return 100;
        return 0;
    }

    public IDeviceController CreateController(IDuplexByteChannel channel, ControllerContext context) =>
        new RoseDeviceController(channel, context, this);

    public override string ToString() => ModelId;
}

internal static class RoseName
{
    /// <summary>Lower-case letters and digits only, so "ROSE Ceramics-MK2" becomes "roseceramicsmk2".</summary>
    public static string Normalize(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return string.Empty;
        var sb = new StringBuilder(value.Length);
        foreach (char c in value.ToLowerInvariant())
            if (char.IsLetterOrDigit(c)) sb.Append(c);
        return sb.ToString();
    }
}
