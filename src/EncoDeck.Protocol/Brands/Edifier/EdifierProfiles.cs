// SPDX-License-Identifier: GPL-3.0-only
// Ported from OppoPodsManager (https://github.com/Zhaoyi-ya/OppoPodsManager), GPL-3.0-or-later.
// Per-model feature gating follows mEDIFIER Qt/devices/deviceinfo.json (https://github.com/wh201906/mEDIFIER,
// 10056b5, MIT, Copyright (c) 2023 Self Not Found; MIT notice in THIRD_PARTY_NOTICES.md) and the
// device records of HyperEars (https://github.com/silverpoetry/HyperEars, 361d279, GPL-3.0-only).
// W830NB framing follows the devicePEQ capture (https://github.com/jeromeof/devicePEQ, 0617f38, 0BSD).
using System.Text;
using EncoDeck.Core.Capabilities;
using EncoDeck.Core.Commands;
using EncoDeck.Core.Devices;
using EncoDeck.Core.Profiles;
using EncoDeck.Core.State;
using EncoDeck.Protocol.Transport;

namespace EncoDeck.Protocol.Brands.Edifier;

/// <summary>Built-in EDIFIER profiles: known SPP models plus a name-only family fallback.</summary>
public static partial class EdifierProfiles
{
    private const EdifierFeatures W820Features =
        EdifierFeatures.Noise | EdifierFeatures.AmbientLevel | EdifierFeatures.GameMode | EdifierFeatures.PowerOffTimer;

    public static IReadOnlyList<IDeviceProfile> CreateBuiltIn() =>
    [
        // mEDIFIER: tested on W820NB (no sound effect / button control); Macifier: W820NB hardware test.
        new EdifierProfile("edifier-w820nb", "EDIFIER W820NB", "w820nb", isGeneric: false,
            spec: EdifierSpec.Headphones(W820Features, "W820NB: mEDIFIER and Macifier hardware tests (noise, ambient level, game mode, power-off timer)")),
        // mEDIFIER capture doc/KnownCommands/W820NB_Double_Gold.txt; HyperEars PR #50 real-device V1 record.
        new EdifierProfile("edifier-w820nb-double-gold", "EDIFIER W820NB Double Gold", "w820nb双金标", isGeneric: false,
            spec: EdifierSpec.Headphones(W820Features | EdifierFeatures.KeyControl | EdifierFeatures.SoundEffect,
                "W820NB Double Gold: mEDIFIER frame capture and HyperEars PR #50 real-device record",
                aliases: ["w820nb双金标版", "w820nbdoublegold"])),
        new EdifierProfile("edifier-w200bt", "EDIFIER W200BT", "w200bt", isGeneric: false),
        // Edifier Connect 8.5.3 product 605: over-ear (IsTWS=false), private SPP and BLE.
        // #37 has no capture. Determine the framing and noise layout from reads on each connection.
        new EdifierProfile("edifier-605", "EDIFIER Atom Max 2.0", "atommax20", isGeneric: false,
            gattService: "48098903-1a48-11e9-ab14-d663bd873d93",
            spec: new EdifierSpec(EdifierFraming.Negotiate, StateBattery: false, EdifierAnc.Probe,
                EdifierFeatures.Noise | EdifierFeatures.GameMode,
                Experimental: EdifierFeatures.Noise | EdifierFeatures.GameMode,
                Evidence: "Atom Max 2.0: Edifier Connect product 605, single battery. Controls require a recognized response. No hardware verification.",
                DetectNoiseLayout: true)),
        // mEDIFIER deviceinfo.json hides noise, ambient, button control and game mode on W200BT Plus.
        new EdifierProfile("edifier-w200bt-plus", "EDIFIER W200BT Plus", "w200btplus", isGeneric: false,
            spec: EdifierSpec.Headphones(EdifierFeatures.PowerOffTimer | EdifierFeatures.SoundEffect,
                "W200BT Plus: mEDIFIER hardware test (sound effect, power-off timer); no noise control", noise: EdifierAnc.None)),
        // HyperEars: W860NB PRO verified on real hardware (BES v2, XOR payloads, noise slot 0x10).
        new EdifierProfile("edifier-w860nb-pro", "EDIFIER W860NB PRO", "w860nbpro", isGeneric: false,
            spec: new EdifierSpec(EdifierFraming.V2Xor, StateBattery: false, EdifierAnc.SlotW860, EdifierFeatures.Noise,
                Evidence: "W860NB PRO: HyperEars real-device verification (battery, noise slot 0x10)")),
        // devicePEQ W830NB capture: BES v2 with XOR payloads, sound effect set 0xC4 / query 0xD5; v1
        // frames go unanswered and the link drops. Issue #18 user recordings: noise slot 0x1B with an
        // ambient level byte, and a three-way scene in 0x08. Issue #18 also confirms scene writes on beta.3.
        new EdifierProfile("edifier-w830nb", "EDIFIER W830NB", "w830nb", isGeneric: false,
            spec: new EdifierSpec(EdifierFraming.V2Xor, StateBattery: false, EdifierAnc.SlotW830,
                EdifierFeatures.Noise | EdifierFeatures.SoundEffect | EdifierFeatures.SceneMode,
                Evidence: "W830NB: devicePEQ capture (BES v2, XOR payloads, sound effect), issue #18 recordings (noise slot 0x1B with ambient level, scene mode) and beta.3 hardware confirmation of scene switching",
                Prompts: EdifierPrompts.W830)),
        // Free Pro (firmware 3.0.0): Edifier Connect 8.4.39 on the private RFCOMM service, not standard SPP.
        new EdifierProfile("edifier-182", "漫步者・花再 Free Pro", "freepro", isGeneric: false,
            spec: new EdifierSpec(EdifierFraming.FreeProV1, StateBattery: false, EdifierAnc.V1,
                EdifierFeatures.Noise | EdifierFeatures.GameMode | EdifierFeatures.SoundEffect,
                Evidence: "花再 Free Pro 3.0.0: Edifier Connect capture and Windows hardware verification (D8, single battery, ANC/ambient, four presets, game mode).",
                RequireBrand: true)),
        .. CreateTwsProfiles(),
        new EdifierProfile("edifier", "EDIFIER headphones", "edifier", isGeneric: true),
    ];

    /// <summary>Lower-case letters and digits only, so "W820NB Plus" becomes "w820nbplus".</summary>
    internal static string Normalize(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return string.Empty;
        var sb = new StringBuilder(value.Length);
        foreach (char c in value.ToLowerInvariant())
        {
            if (char.IsLetterOrDigit(c)) sb.Append(c);
        }
        return sb.ToString();
    }
}

/// <summary>How a model frames its requests.</summary>
internal enum EdifierFraming
{
    /// <summary><c>AA len cmd … crc16</c>, plaintext.</summary>
    V1,

    /// <summary>BES v2 <c>AA EC cmd lenHi lenLo … sum8</c>, plaintext payloads.</summary>
    V2,

    /// <summary>BES v2 with XOR 0xA5 payloads.</summary>
    V2Xor,

    /// <summary>Try v2 with a read-only state query, fall back to v1; XOR detected from the answer.</summary>
    Negotiate,

    /// <summary>Free Pro: v1 after a D8 exchange, no BES fallback.</summary>
    FreeProV1,
}

/// <summary>Noise-control dialect: how <c>0xCC</c> / <c>0xC1</c> payloads are laid out.</summary>
internal enum EdifierAnc
{
    /// <summary>No noise control; <c>0xCC</c> is never sent (FitClip Ultra drops the link on it).</summary>
    None,

    /// <summary>V1 <c>[mode][ambient level]</c>: 1 standard (off), 2 noise cancelling, 3 ambient.</summary>
    V1,

    /// <summary>Unknown TWS, or a v1 headset found on v2 framing: V1 modes, queried only over v1 framing.</summary>
    Probe,

    /// <summary><c>[10][value]</c>: 1 deep, 2 comfort, 3 wind, 4 ambient, 5 off (W860NB PRO).</summary>
    SlotW860,

    /// <summary><c>[1B][value]</c>: 1–3 noise cancelling, 4 wind, 5 ambient, 6 off (花再 Evo Pro, FitBuds Turbo).</summary>
    SlotEvo,

    /// <summary>
    /// <c>[1B][value]</c>: 1 deep, 2 comfort, 3 broadband, 4 wind, 6 off; ambient is <c>[1B][05][level]</c>
    /// with level −3…+3 sent as 3–9 (W830NB).
    /// </summary>
    SlotW830,

    /// <summary><c>[17][value]</c>: 1 noise cancelling, 2 ambient, 3 off (X5 Pro).</summary>
    SlotX5,

    /// <summary>
    /// <c>[2E][value]</c>: 1 adaptive, 2 deep, 3 comfort, 4 anti-wind, 5 ambient, 6 off; ambient is
    /// <c>[2E][05][level]</c> with level −3…+3 sent as 3–9 (Lolli Pro 5).
    /// </summary>
    SlotLolliPro5,
}

/// <summary>Model settings beyond battery; each is offered only after the headset answers its query.</summary>
[Flags]
public enum EdifierFeatures
{
    None = 0,
    Noise = 1,
    AmbientLevel = 2,
    KeyControl = 4,
    GameMode = 8,
    PowerOffTimer = 16,
    InEarSwitch = 32,
    SoundEffect = 64,

    /// <summary>Music / game / spatial scene in <c>0x08</c> as <c>[scene][extra]</c> (W830NB), instead of a game Boolean.</summary>
    SceneMode = 128,

    /// <summary>Per-trigger left/right touch mapping in <c>0xF0</c> / <c>0xF1</c> (Lolli Pro 5).</summary>
    TapMapping = 256,

    /// <summary>HD/LDAC codec selection in <c>0x91</c> / <c>0x92</c> (Lolli Pro 5).</summary>
    HdCodec = 512,

    /// <summary>Pressure sensitivity in <c>0xFD</c> / <c>0xFE</c> (Lolli Pro 5).</summary>
    Sensitivity = 1024,

    /// <summary>Prompt volume in <c>0x05</c> / <c>0x06</c> (Lolli Pro 5).</summary>
    PromptVolume = 2048,

    /// <summary>Three-level wear detection in <c>0xFB</c> / <c>0xFC</c> as <c>[group][level]</c> (Lolli Pro 5).</summary>
    WearMode = 4096,

    /// <summary>4-band adjustable user EQ in <c>0x43</c> / <c>0x44</c> (Lolli Pro 5).</summary>
    CustomEq = 8192,
}

/// <summary>
/// How long a headset announces each kind of change with a voice prompt. Writes sent meanwhile go unanswered
/// and are lost, so the next write of any of these settings waits until the prompt is over.
/// </summary>
internal sealed record EdifierPrompts(TimeSpan Noise, TimeSpan SoundEffect, TimeSpan Scene)
{
    /// <summary>
    /// W830NB, issue #18 recordings. Noise mode: a change 1.07 s after the previous one went unanswered, 1.27 s
    /// was applied (ambient level steps alone are not announced). Sound effect: 1.6 s went unanswered. Scene:
    /// 1.3 s went unanswered, 2.3 s was applied.
    /// </summary>
    public static EdifierPrompts W830 { get; } = new(TimeSpan.FromMilliseconds(1500), TimeSpan.FromMilliseconds(2500), TimeSpan.FromMilliseconds(2500));

    /// <summary>
    /// Lolli Pro 5 local hardware: a mode change answers queries again ~2.0–2.2 s later. App-initiated
    /// noise writes poll the read-back until it answers, so only button-initiated changes need this wait;
    /// ambient level steps inside ambient are announced with no prompt at all.
    /// </summary>
    public static EdifierPrompts LolliPro5 { get; } = new(TimeSpan.FromMilliseconds(2400), TimeSpan.FromMilliseconds(2500), TimeSpan.FromMilliseconds(2500));
}

/// <summary>What a model is known to speak, and with what evidence.</summary>
/// <param name="Experimental">Features without reply samples: offered after read-back only while experimental features are on.</param>
/// <param name="RequireBrand">Require an EDIFIER or 花再 prefix and an exact model match to avoid name collisions.</param>
/// <param name="Prompts">Voice prompts after a change, during which the headset ignores writes; null where none were observed.</param>
/// <param name="DetectNoiseLayout">For single-battery headsets with ANC whose dialect is identified from a complete noise report.</param>
internal sealed record EdifierSpec(
    EdifierFraming Framing,
    bool StateBattery,
    EdifierAnc Anc,
    EdifierFeatures Features,
    EdifierFeatures Experimental = EdifierFeatures.None,
    string Evidence = "EDIFIER v1 protocol (mEDIFIER via OppoPodsManager). No local hardware verification.",
    IReadOnlyList<string>? Aliases = null,
    bool RequireBrand = false,
    EdifierPrompts? Prompts = null,
    bool DetectNoiseLayout = false,
    IReadOnlyList<EqualizerPreset>? EqPresets = null,
    IReadOnlyList<int>? PowerOffMinutes = null)
{
    /// <summary>Noise control that is offered before any read-back (v1 headphones, as before).</summary>
    public bool StaticNoise => Framing == EdifierFraming.V1 && Anc == EdifierAnc.V1 && !StateBattery;

    public static EdifierSpec Headphones(EdifierFeatures features, string evidence, IReadOnlyList<string>? aliases = null, EdifierAnc noise = EdifierAnc.V1) =>
        new(EdifierFraming.V1, StateBattery: false, noise, features, Evidence: evidence, Aliases: aliases);

    public static EdifierSpec LegacyHeadphones { get; } = new(EdifierFraming.V1, false, EdifierAnc.V1, EdifierFeatures.Noise);

    public static EdifierSpec LegacyTws { get; } = new(EdifierFraming.Negotiate, true, EdifierAnc.Probe, EdifierFeatures.Noise,
        Evidence: "TWS state from the EDIFIER v2 protocol; noise control only after a v1 read-back. No hardware verification.");

    /// <summary>
    /// A v1 headset that answered only the BES v2 battery query: battery alone. Its noise layout and
    /// settings are unknown, so noise control is never queried or offered (<see cref="EdifierAnc.Probe"/>
    /// only reads it over v1 framing).
    /// </summary>
    public static EdifierSpec BesFallback(EdifierSpec listed) => listed with
    {
        Framing = EdifierFraming.Negotiate,
        Anc = listed.Anc == EdifierAnc.None ? EdifierAnc.None : EdifierAnc.Probe,
        Features = EdifierFeatures.None,
        Experimental = EdifierFeatures.None,
        Evidence = "Battery answered over BES v2 framing, not the v1 framing this model is listed with; noise control and settings are unknown for this variant.",
    };
}

/// <summary>One EDIFIER model (or the generic family).</summary>
public sealed class EdifierProfile : IControllableProfile, IBrandGestureProfile, IBandEqualizerProfile
{
    private readonly string _nameKey;
    private readonly bool _offerExperimental;

    /// <summary>
    /// Lolli Pro 5's single device-side 4-band curve: gain −3..+3 dB in 0.5 dB steps (codes 0..12),
    /// Q 0.7..2.0 in 0.1 steps (codes 7..20), and each band's frequency adjustable within its own range.
    /// </summary>
    public static BandEqualizerSpec LolliPro5BandEqualizer { get; } = new(0, 12, 2)
    {
        GainOffset = 6,
        BandRanges =
        [
            new BandFrequencyRange(20, 200),
            new BandFrequencyRange(201, 2000),
            new BandFrequencyRange(2001, 4000),
            new BandFrequencyRange(4001, 6000),
        ],
        MinQ = EdifierConstants.LolliCustomEqMinQCode,
        MaxQ = EdifierConstants.LolliCustomEqMaxQCode,
        QScale = 10,
    };

    /// <summary>Offered only once the headset answered the <c>0x43</c> curve query.</summary>
    public BandEqualizerSpec? BandEqualizer => Offers(EdifierFeatures.CustomEq) ? LolliPro5BandEqualizer : null;

    internal EdifierProfile(string modelId, string displayName, string nameKey, bool isGeneric,
        bool isTws = false, bool hasSpp = true, bool noiseConfirmed = false, string? gattService = null,
        EdifierSpec? spec = null, string? alternateGattService = null,
        EdifierFeatures confirmed = EdifierFeatures.None, bool offerExperimental = false)
    {
        ModelId = modelId;
        DisplayName = displayName;
        _nameKey = nameKey;
        IsGeneric = isGeneric;
        IsTws = isTws;
        HasSpp = hasSpp;
        GattService = gattService;
        AlternateGattService = alternateGattService;
        Spec = spec ?? (isTws ? EdifierSpec.LegacyTws : EdifierSpec.LegacyHeadphones);
        Confirmed = noiseConfirmed ? confirmed | EdifierFeatures.Noise : confirmed;
        _offerExperimental = offerExperimental;
        Capabilities = BuildCapabilities();
        NoiseControlOptions = BuildNoiseOptions();
        EqualizerPresets = Confirmed.HasFlag(EdifierFeatures.SoundEffect) ? Spec.EqPresets ?? EdifierSettings.SoundEffects : [];
        GestureSlots = Spec.Features.HasFlag(EdifierFeatures.TapMapping) ? EdifierSettings.LolliPro5TapSlots
            : Spec.Features.HasFlag(EdifierFeatures.KeyControl) ? [EdifierSettings.KeyControlSlot] : [];
    }

    public string Brand => "edifier";

    public bool IsGeneric { get; }

    public bool IsTws { get; }

    internal bool HasSpp { get; }

    internal EdifierSpec Spec { get; }

    /// <summary>Settings the headset answered for in this session.</summary>
    public EdifierFeatures Confirmed { get; }

    internal bool NoiseConfirmed => Confirmed.HasFlag(EdifierFeatures.Noise);

    internal string? GattService { get; }

    internal string? AlternateGattService { get; }

    internal EdifierProfile WithNoiseConfirmed(bool confirmed = true) =>
        WithConfirmed(confirmed ? Confirmed | EdifierFeatures.Noise : Confirmed & ~EdifierFeatures.Noise, _offerExperimental);

    internal EdifierProfile WithConfirmed(EdifierFeatures confirmed, bool offerExperimental) =>
        confirmed == Confirmed && offerExperimental == _offerExperimental
            ? this
            : new(ModelId, DisplayName, _nameKey, IsGeneric, IsTws, HasSpp, false, GattService, Spec, AlternateGattService, confirmed, offerExperimental);

    /// <summary>The same model speaking another dialect than listed; nothing is confirmed for it yet.</summary>
    internal EdifierProfile WithSpec(EdifierSpec spec) =>
        new(ModelId, DisplayName, _nameKey, IsGeneric, IsTws, HasSpp, false, GattService, spec, AlternateGattService, EdifierFeatures.None, _offerExperimental);

    /// <summary>Whether a confirmed feature may be offered: always, or for features without reply samples only when opted in.</summary>
    internal bool Offers(EdifierFeatures feature) =>
        Confirmed.HasFlag(feature) && (!Spec.Experimental.HasFlag(feature) || _offerExperimental);

    public string ModelId { get; }

    public string DisplayName { get; }

    public string ImageKey => ModelId;

    public DeviceForm Form => IsTws ? DeviceForm.Earbuds : DeviceForm.Headphones;

    public IDeviceCapabilities Capabilities { get; }

    public IReadOnlyList<NoiseControlOption> NoiseControlOptions { get; }

    public IReadOnlyList<EqualizerPreset> EqualizerPresets { get; }

    public IReadOnlyList<BrandGestureSlot> GestureSlots { get; }

    public IReadOnlyCollection<DeviceToggle> Toggles =>
    [
        .. Offers(EdifierFeatures.GameMode) ? new[] { DeviceToggle.GamingMode } : [],
        .. Offers(EdifierFeatures.InEarSwitch) ? new[] { DeviceToggle.InEarDetection } : [],
    ];

    public IReadOnlyList<Guid> ControlServiceUuids =>
    [
        .. HasSpp ? new[] { EdifierConstants.SppServiceId } : [],
        .. GattService is { } uuid ? new[] { new Guid(uuid) } : [],
        .. AlternateGattService is { } alternate ? new[] { new Guid(alternate) } : [],
    ];

    /// <summary>Exact model name scores 100, a variant ("W820NB Plus") 90, the family fallback 10.</summary>
    public int MatchScore(DeviceIdentity identity)
    {
        string name = EdifierProfiles.Normalize(identity.Name);
        if (name.Length == 0) return 0;
        if (IsGeneric) return name.Contains(_nameKey, StringComparison.Ordinal) ? 10 : 0;
        bool branded = false;
        string withoutBrand = name;
        if (withoutBrand.StartsWith("edifier", StringComparison.Ordinal))
        {
            withoutBrand = withoutBrand["edifier".Length..];
            branded = true;
        }
        if (withoutBrand.StartsWith("漫步者", StringComparison.Ordinal))
        {
            withoutBrand = withoutBrand[3..];
            branded = true;
        }
        // 花再 is an EDIFIER sub-brand ("漫步者・花再 Evo Pro").
        if (withoutBrand.StartsWith("花再", StringComparison.Ordinal))
        {
            withoutBrand = withoutBrand[2..];
            branded = true;
        }
        if (Spec.RequireBrand && !branded) return 0;
        // Loli is a common spelling of Lolli. Exact matching prevents Pro 2S/3i and
        // Max 2.0 from being swallowed by the shorter model (or claiming unrelated Atom devices).
        if (IsTws) return withoutBrand.Replace("loli", "lolli", StringComparison.Ordinal) == _nameKey ? 100 : 0;
        if (Spec.DetectNoiseLayout) return withoutBrand == _nameKey ? 100 : 0;
        if (withoutBrand == _nameKey || Spec.Aliases?.Contains(withoutBrand) == true) return 100;
        return !Spec.RequireBrand && name.Contains(_nameKey, StringComparison.Ordinal) ? 90 : 0;
    }

    public IDeviceController CreateController(IDuplexByteChannel channel, ControllerContext context) =>
        new EdifierDeviceController(channel, context, this);

    public override string ToString() => ModelId;

    private DeviceCapabilities BuildCapabilities()
    {
        string evidence = Spec.Evidence;
        var b = DeviceCapabilities.CreateBuilder()
            .Set(DeviceCapability.BatteryLevel, CapabilitySupport.Supported, evidence)
            .Set(DeviceCapability.ChargingStatus, CapabilitySupport.Unsupported, "No per-component charging evidence.")
            .Set(DeviceCapability.AdaptiveNoiseCancellation, Spec.Anc == EdifierAnc.SlotLolliPro5 ? CapabilitySupport.Supported : CapabilitySupport.Unsupported,
                Spec.Anc == EdifierAnc.SlotLolliPro5 ? evidence : "Not implemented.");

        var noiseSupport = Spec.Experimental.HasFlag(EdifierFeatures.Noise) ? CapabilitySupport.Experimental : CapabilitySupport.Supported;
        b.Set(DeviceCapability.NoiseCancellation, Spec.Anc switch
        {
            EdifierAnc.None => CapabilitySupport.Unsupported,
            _ when Spec.StaticNoise && !IsTws => CapabilitySupport.Supported,
            _ => NoiseConfirmed ? noiseSupport : CapabilitySupport.Unknown,
        }, evidence);
        bool levels = NoiseConfirmed && (Confirmed.HasFlag(EdifierFeatures.AmbientLevel) || Spec.Anc is EdifierAnc.SlotW860 or EdifierAnc.SlotEvo or EdifierAnc.SlotW830 or EdifierAnc.SlotLolliPro5);
        b.Set(DeviceCapability.NoiseCancellationLevel, levels ? noiseSupport : CapabilitySupport.Unsupported,
            levels ? evidence : "No level read back.");
        Feature(DeviceCapability.GamingMode, EdifierFeatures.GameMode);
        Feature(DeviceCapability.TouchCustomization, Spec.Features.HasFlag(EdifierFeatures.TapMapping) ? EdifierFeatures.TapMapping : EdifierFeatures.KeyControl);
        Feature(DeviceCapability.InEarDetection, EdifierFeatures.InEarSwitch);
        Feature(DeviceCapability.Equalizer, EdifierFeatures.SoundEffect);
        Feature(DeviceCapability.CustomEqualizer, EdifierFeatures.CustomEq);
        Feature(DeviceCapability.PromptVolume, EdifierFeatures.PromptVolume);
        Feature(DeviceCapability.Ldac, EdifierFeatures.HdCodec);
        return b.Build();

        void Feature(DeviceCapability capability, EdifierFeatures feature)
        {
            if (!Spec.Features.HasFlag(feature))
            {
                b.Set(capability, CapabilitySupport.Unsupported, "Not implemented for this model.");
            }
            else if (!Confirmed.HasFlag(feature))
            {
                b.Set(capability, CapabilitySupport.Unknown, "Offered after the headset answers the query.");
            }
            else
            {
                bool experimental = Spec.Experimental.HasFlag(feature);
                b.Set(capability, experimental ? CapabilitySupport.Experimental : CapabilitySupport.Supported,
                    experimental ? $"{evidence}; no reply samples, so experimental after read-back." : evidence);
            }
        }
    }

    private IReadOnlyList<NoiseControlOption> BuildNoiseOptions()
    {
        if (Spec.Anc == EdifierAnc.None || (!NoiseConfirmed && !(Spec.StaticNoise && !IsTws))) return [];
        var options = new List<NoiseControlOption>();
        // Free Pro exposes only ANC and ambient; 06 in its report does not establish level control.
        if (Spec.Framing != EdifierFraming.FreeProV1)
            options.Add(Option(NoiseControlMode.Off, null, "Off", "NoiseMode_Off"));
        options.AddRange([
            Option(NoiseControlMode.NoiseCancellation, null, "Noise cancelling", "NoiseMode_NoiseCancellation"),
            Option(NoiseControlMode.Transparency, null, "Transparency", "NoiseMode_Transparency"),
        ]);
        switch (Spec.Anc)
        {
            case EdifierAnc.V1 when Confirmed.HasFlag(EdifierFeatures.AmbientLevel):
                for (int level = EdifierConstants.AmbientLevelMin; level <= EdifierConstants.AmbientLevelMax; level++)
                {
                    // Numbers need no translation: an empty resource key shows the display name.
                    options.Add(Option(NoiseControlMode.Transparency, EdifierSettings.AmbientLevelId(level), level.ToString("+0;-0;0", System.Globalization.CultureInfo.InvariantCulture), ""));
                }
                break;
            case EdifierAnc.SlotW860:
                options.Add(Option(NoiseControlMode.NoiseCancellation, EdifierSettings.DeepLevel, "Deep", "NoiseLevel_Deep"));
                options.Add(Option(NoiseControlMode.NoiseCancellation, EdifierSettings.ComfortLevel, "Comfort", "Edifier_AncComfort"));
                options.Add(Option(NoiseControlMode.NoiseCancellation, EdifierSettings.WindLevel, "Anti-wind", "NoiseLevel_AntiWind"));
                break;
            case EdifierAnc.SlotEvo:
                options.Add(Option(NoiseControlMode.NoiseCancellation, EdifierSettings.WindLevel, "Anti-wind", "NoiseLevel_AntiWind"));
                break;
            case EdifierAnc.SlotW830:
                options.Add(Option(NoiseControlMode.NoiseCancellation, EdifierSettings.DeepLevel, "Deep", "NoiseLevel_Deep"));
                options.Add(Option(NoiseControlMode.NoiseCancellation, EdifierSettings.ComfortLevel, "Comfort", "Edifier_AncComfort"));
                options.Add(Option(NoiseControlMode.NoiseCancellation, EdifierSettings.BroadbandLevel, "Broadband", "Edifier_AncBroadband"));
                options.Add(Option(NoiseControlMode.NoiseCancellation, EdifierSettings.WindLevel, "Anti-wind", "NoiseLevel_AntiWind"));
                // Every ambient report carries its level, so the levels come with the dialect.
                for (int level = EdifierConstants.AmbientLevelMin; level <= EdifierConstants.AmbientLevelMax; level++)
                {
                    options.Add(Option(NoiseControlMode.Transparency, EdifierSettings.AmbientLevelId(level), level.ToString("+0;-0;0", System.Globalization.CultureInfo.InvariantCulture), ""));
                }
                break;
            case EdifierAnc.SlotLolliPro5:
                options.Add(Option(NoiseControlMode.NoiseCancellation, EdifierSettings.AdaptiveLevel, "Adaptive", "Edifier_Lolli_AncAdaptive"));
                options.Add(Option(NoiseControlMode.NoiseCancellation, EdifierSettings.DeepLevel, "Deep", "NoiseLevel_Deep"));
                options.Add(Option(NoiseControlMode.NoiseCancellation, EdifierSettings.ComfortLevel, "Comfort", "Edifier_AncComfort"));
                options.Add(Option(NoiseControlMode.NoiseCancellation, EdifierSettings.WindLevel, "Anti-wind", "NoiseLevel_AntiWind"));
                for (int level = EdifierConstants.AmbientLevelMin; level <= EdifierConstants.AmbientLevelMax; level++)
                {
                    options.Add(Option(NoiseControlMode.Transparency, EdifierSettings.AmbientLevelId(level), level.ToString("+0;-0;0", System.Globalization.CultureInfo.InvariantCulture), ""));
                }
                break;
        }
        return options;

        NoiseControlOption Option(NoiseControlMode mode, string? level, string name, string key) =>
            new(mode, level, name, key, Spec.Experimental.HasFlag(EdifierFeatures.Noise) ? CapabilitySupport.Experimental : CapabilitySupport.Supported);
    }
}
