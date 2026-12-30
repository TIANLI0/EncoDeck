// SPDX-License-Identifier: GPL-3.0-only
// Wire values from mEDIFIER doc/KnownCommands/W820NB_Double_Gold.txt (https://github.com/wh201906/mEDIFIER,
// 10056b5, MIT, Copyright (c) 2023 Self Not Found; MIT notice in THIRD_PARTY_NOTICES.md), HyperEars
// docs/edifier-bes-protocol.md (https://github.com/silverpoetry/HyperEars, 361d279, GPL-3.0-only) and
// BudsLink edifierBudsConfig.js (https://github.com/maniacx/BudsLink, ba3160d, GPL-3.0). W830NB noise
// values, ambient levels and scenes from the user recordings in issue #18.
using System.Globalization;
using System.Text;
using EncoDeck.Core.Capabilities;
using EncoDeck.Core.Profiles;
using EncoDeck.Core.State;

namespace EncoDeck.Protocol.Brands.Edifier;

/// <summary>Noise dialects, ambient levels, sound effects and button control of EDIFIER models.</summary>
internal static class EdifierSettings
{
    public const string DeepLevel = "deep";
    public const string ComfortLevel = "comfort";
    public const string WindLevel = "anti-wind";
    public const string BroadbandLevel = "broadband";
    public const string AdaptiveLevel = "adaptive";

    private const string AmbientPrefix = "ambient";

    public static string AmbientLevelId(int level) => AmbientPrefix + level.ToString("+0;-0;0", CultureInfo.InvariantCulture);

    public static bool TryParseAmbientLevelId(string? id, out int level)
    {
        level = 0;
        return id is not null && id.StartsWith(AmbientPrefix, StringComparison.Ordinal)
            && int.TryParse(id.AsSpan(AmbientPrefix.Length), NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out level)
            && level is >= EdifierConstants.AmbientLevelMin and <= EdifierConstants.AmbientLevelMax;
    }

    /// <summary>Sound effect presets 0–3 (classic, pop, classical, rock).</summary>
    public static IReadOnlyList<EqualizerPreset> SoundEffects { get; } =
    [
        new(PresetId(0), "Classic", "Edifier_Eq_Classic", CapabilitySupport.Supported),
        new(PresetId(1), "Pop", "Edifier_Eq_Pop", CapabilitySupport.Supported),
        new(PresetId(2), "Classical", "Edifier_Eq_Classical", CapabilitySupport.Supported),
        new(PresetId(3), "Rock", "Edifier_Eq_Rock", CapabilitySupport.Supported),
    ];

    /// <summary>
    /// Lolli Pro 5 sound effect presets (EQ group 56): pure, dynamic, vocal, bass. Slot 4 is the
    /// audiophile (custom 4-band curve) option, exposed as the custom EQ curve rather than a preset.
    /// </summary>
    public static IReadOnlyList<EqualizerPreset> LolliPro5SoundEffects { get; } =
    [
        new(PresetId(0), "Pure", "Edifier_Lolli_Eq_Pure", CapabilitySupport.Supported),
        new(PresetId(1), "Dynamic", "Edifier_Lolli_Eq_Dynamic", CapabilitySupport.Supported),
        new(PresetId(2), "Vocal", "Edifier_Lolli_Eq_Vocal", CapabilitySupport.Supported),
        new(PresetId(3), "Bass", "Edifier_Lolli_Eq_Bass", CapabilitySupport.Supported),
    ];

    public static string PresetId(int value) => $"edifier-eq-{value}";

    public static bool TryParsePresetId(string presetId, out byte value)
    {
        value = 0;
        return presetId.StartsWith("edifier-eq-", StringComparison.Ordinal) && byte.TryParse(presetId.AsSpan(11), out value) && value <= 4;
    }

    /// <summary>Lolli Pro 5 touch assignment rows: left/right × double/triple tap × long hold, function 1–7.</summary>
    public static IReadOnlyList<BrandGestureSlot> LolliPro5TapSlots { get; } = BuildLolliPro5TapSlots();

    private static IReadOnlyList<BrandGestureSlot> BuildLolliPro5TapSlots()
    {
        var choices = EdifierConstants.LolliTapFunctions
            .Select(f => new BrandGestureChoice(f, [$"Edifier_Lolli_Func_{f}"])).ToArray();
        (int Trigger, EarSide Side, GestureAction Action, string Label)[] rows =
        [
            (1, EarSide.Left, GestureAction.DoubleSqueeze, "Gesture_Tap2"),
            (2, EarSide.Right, GestureAction.DoubleSqueeze, "Gesture_Tap2"),
            (3, EarSide.Left, GestureAction.TripleSqueeze, "Gesture_Tap3"),
            (4, EarSide.Right, GestureAction.TripleSqueeze, "Gesture_Tap3"),
            (8, EarSide.Left, GestureAction.SqueezeAndHold, "Gesture_TapHold"),
            (9, EarSide.Right, GestureAction.SqueezeAndHold, "Gesture_TapHold"),
        ];
        return rows.Select(r => new BrandGestureSlot(r.Side, r.Trigger, r.Action, r.Label, choices)).ToArray();
    }

    /// <summary>The physical button's noise cycle as one setting for both ears (function = mode mask).</summary>
    public static BrandGestureSlot KeyControlSlot { get; } = new(
        EarSide.Both,
        0,
        GestureAction.SingleSqueeze,
        "Edifier_ButtonCycle",
        [.. EdifierConstants.KeyControlMasks.Select(mask => new BrandGestureChoice(mask, MaskLabels(mask)))]);

    private static string[] MaskLabels(int mask) =>
    [
        .. (mask & 1) != 0 ? new[] { "NoiseMode_Off" } : [],
        .. (mask & 2) != 0 ? new[] { "NoiseMode_NoiseCancellation" } : [],
        .. (mask & 4) != 0 ? new[] { "NoiseMode_Transparency" } : [],
    ];

    /// <summary>Slot byte that prefixes v2 noise payloads, or null for v1 dialects.</summary>
    public static byte? Slot(EdifierAnc anc) => anc switch
    {
        EdifierAnc.SlotW860 => EdifierConstants.AncSlotW860,
        EdifierAnc.SlotEvo or EdifierAnc.SlotW830 => EdifierConstants.AncSlotEvo,
        EdifierAnc.SlotX5 => EdifierConstants.AncSlotX5,
        EdifierAnc.SlotLolliPro5 => EdifierConstants.AncSlotLolliPro5,
        _ => null,
    };

    // #37: only use a layout identified by a complete 0xCC report. In particular, v2
    // identifiers are not v1 modes, and 0x1B alone does not establish W830NB levels.
    internal static EdifierAnc? HeadphoneNoiseLayout(bool version2, ReadOnlySpan<byte> p)
    {
        if (!version2)
            return p is [>= 1 and <= 3] or [>= 1 and <= 3, >= 3 and <= 9] ? EdifierAnc.V1 : null;
        return p switch
        {
            [EdifierConstants.AncSlotW860, >= 1 and <= 5] => EdifierAnc.SlotW860,
            [EdifierConstants.AncSlotEvo, >= 1 and <= 6] or [EdifierConstants.AncSlotEvo, 5, >= 3 and <= 9] => EdifierAnc.SlotEvo,
            [EdifierConstants.AncSlotX5, >= 1 and <= 3] => EdifierAnc.SlotX5,
            [EdifierConstants.AncSlotLolliPro5, >= 1 and <= 6] or [EdifierConstants.AncSlotLolliPro5, EdifierConstants.LolliAmbient, >= 3 and <= 9] => EdifierAnc.SlotLolliPro5,
            _ => null,
        };
    }

    /// <summary>W830NB value of the ambient mode; its level follows as a third byte.</summary>
    private const byte W830Ambient = 5;

    /// <summary>
    /// Decodes a (decrypted) <c>0xCC</c> answer. A payload for another slot, or a value outside the
    /// dialect, is not guessed at (null). Evo values 1–3 are all noise cancelling; their strengths are not named.
    /// </summary>
    public static NoiseControlState? DecodeNoise(EdifierAnc anc, ReadOnlySpan<byte> p, bool ambientLevels)
    {
        if (Slot(anc) is { } slot)
        {
            if (p.Length < 2 || p[0] != slot) return null;
            if (anc is EdifierAnc.SlotW830 or EdifierAnc.SlotLolliPro5 && p[1] == W830Ambient)
            {
                // A level outside −3…+3 is not guessed at; a report without one is plain ambient.
                if (p.Length < 3) return new(NoiseControlMode.Transparency);
                return AmbientLevel(p[2]) is { } ambient ? new(NoiseControlMode.Transparency, AmbientLevelId(ambient)) : null;
            }
            return (anc, p[1]) switch
            {
                (EdifierAnc.SlotW860, 1) => new(NoiseControlMode.NoiseCancellation, DeepLevel),
                (EdifierAnc.SlotW860, 2) => new(NoiseControlMode.NoiseCancellation, ComfortLevel),
                (EdifierAnc.SlotW860, 3) => new(NoiseControlMode.NoiseCancellation, WindLevel),
                (EdifierAnc.SlotW860, 4) => new(NoiseControlMode.Transparency),
                (EdifierAnc.SlotW860, 5) => new(NoiseControlMode.Off),
                (EdifierAnc.SlotEvo, 1 or 2 or 3) => new(NoiseControlMode.NoiseCancellation),
                (EdifierAnc.SlotEvo, 4) => new(NoiseControlMode.NoiseCancellation, WindLevel),
                (EdifierAnc.SlotEvo, 5) => new(NoiseControlMode.Transparency),
                (EdifierAnc.SlotEvo, 6) => new(NoiseControlMode.Off),
                (EdifierAnc.SlotW830, 1) => new(NoiseControlMode.NoiseCancellation, DeepLevel),
                (EdifierAnc.SlotW830, 2) => new(NoiseControlMode.NoiseCancellation, ComfortLevel),
                (EdifierAnc.SlotW830, 3) => new(NoiseControlMode.NoiseCancellation, BroadbandLevel),
                (EdifierAnc.SlotW830, 4) => new(NoiseControlMode.NoiseCancellation, WindLevel),
                (EdifierAnc.SlotW830, 6) => new(NoiseControlMode.Off),
                (EdifierAnc.SlotX5, 1) => new(NoiseControlMode.NoiseCancellation),
                (EdifierAnc.SlotX5, 2) => new(NoiseControlMode.Transparency),
                (EdifierAnc.SlotX5, 3) => new(NoiseControlMode.Off),
                (EdifierAnc.SlotLolliPro5, EdifierConstants.LolliAdaptive) => new(NoiseControlMode.NoiseCancellation, AdaptiveLevel),
                (EdifierAnc.SlotLolliPro5, EdifierConstants.LolliDeep) => new(NoiseControlMode.NoiseCancellation, DeepLevel),
                (EdifierAnc.SlotLolliPro5, EdifierConstants.LolliComfort) => new(NoiseControlMode.NoiseCancellation, ComfortLevel),
                (EdifierAnc.SlotLolliPro5, EdifierConstants.LolliWind) => new(NoiseControlMode.NoiseCancellation, WindLevel),
                (EdifierAnc.SlotLolliPro5, EdifierConstants.LolliNoiseOff) => new(NoiseControlMode.Off),
                _ => null,
            };
        }
        if (anc is not (EdifierAnc.V1 or EdifierAnc.Probe) || p.IsEmpty) return null;
        return p[0] switch
        {
            EdifierConstants.NoiseOff => new(NoiseControlMode.Off),
            EdifierConstants.NoiseAnc => new(NoiseControlMode.NoiseCancellation),
            EdifierConstants.NoiseTransparency when ambientLevels && p.Length >= 2 && AmbientLevel(p[1]) is { } level =>
                new(NoiseControlMode.Transparency, AmbientLevelId(level)),
            EdifierConstants.NoiseTransparency => new(NoiseControlMode.Transparency),
            _ => null,
        };
    }

    /// <summary>Ambient level −3…+3 for a level byte 3–9, else null.</summary>
    public static int? AmbientLevel(byte value) =>
        value - EdifierConstants.AmbientLevelOffset is var level and >= EdifierConstants.AmbientLevelMin and <= EdifierConstants.AmbientLevelMax ? level : null;

    /// <summary>
    /// Plaintext <c>0xC1</c> payload for a target, or null when the dialect cannot express it. The
    /// W830NB ambient payload mirrors its report <c>[1B][05][level]</c>; plain ambient keeps
    /// <paramref name="ambientFallback"/> (the last level the headset reported) rather than resetting it.
    /// Lolli Pro 5 enters ambient with <c>[2E][05]</c> and only accepts the gain byte once it is already there.
    /// </summary>
    public static byte[]? EncodeNoise(EdifierAnc anc, NoiseControlState target, bool ambientLevels, int ambientFallback = 0,
        bool currentlyAmbient = false)
    {
        string? level = target.LevelId;
        if (anc is EdifierAnc.SlotW830 or EdifierAnc.SlotLolliPro5 && target.Mode == NoiseControlMode.Transparency)
        {
            int ambient = ambientFallback;
            if (level is not null && !TryParseAmbientLevelId(level, out ambient)) return null;
            if (ambient is < EdifierConstants.AmbientLevelMin or > EdifierConstants.AmbientLevelMax) ambient = 0;
            byte slotByte = anc == EdifierAnc.SlotLolliPro5 ? EdifierConstants.AncSlotLolliPro5 : EdifierConstants.AncSlotEvo;
            if (anc == EdifierAnc.SlotLolliPro5 && !currentlyAmbient) return [slotByte, W830Ambient];
            return [slotByte, W830Ambient, (byte)(ambient + EdifierConstants.AmbientLevelOffset)];
        }
        if (Slot(anc) is { } slot)
        {
            byte? value = (anc, target.Mode, level) switch
            {
                (EdifierAnc.SlotW860, NoiseControlMode.Off, null) => 5,
                (EdifierAnc.SlotW860, NoiseControlMode.NoiseCancellation, null or DeepLevel) => 1,
                (EdifierAnc.SlotW860, NoiseControlMode.NoiseCancellation, ComfortLevel) => 2,
                (EdifierAnc.SlotW860, NoiseControlMode.NoiseCancellation, WindLevel) => 3,
                (EdifierAnc.SlotW860, NoiseControlMode.Transparency, null) => 4,
                (EdifierAnc.SlotEvo, NoiseControlMode.Off, null) => 6,
                (EdifierAnc.SlotEvo, NoiseControlMode.NoiseCancellation, null) => 1,
                (EdifierAnc.SlotEvo, NoiseControlMode.NoiseCancellation, WindLevel) => 4,
                (EdifierAnc.SlotEvo, NoiseControlMode.Transparency, null) => 5,
                (EdifierAnc.SlotW830, NoiseControlMode.Off, null) => 6,
                (EdifierAnc.SlotW830, NoiseControlMode.NoiseCancellation, null or DeepLevel) => 1,
                (EdifierAnc.SlotW830, NoiseControlMode.NoiseCancellation, ComfortLevel) => 2,
                (EdifierAnc.SlotW830, NoiseControlMode.NoiseCancellation, BroadbandLevel) => 3,
                (EdifierAnc.SlotW830, NoiseControlMode.NoiseCancellation, WindLevel) => 4,
                (EdifierAnc.SlotX5, NoiseControlMode.Off, null) => 3,
                (EdifierAnc.SlotX5, NoiseControlMode.NoiseCancellation, null) => 1,
                (EdifierAnc.SlotX5, NoiseControlMode.Transparency, null) => 2,
                (EdifierAnc.SlotLolliPro5, NoiseControlMode.Off, null) => EdifierConstants.LolliNoiseOff,
                (EdifierAnc.SlotLolliPro5, NoiseControlMode.NoiseCancellation, AdaptiveLevel) => EdifierConstants.LolliAdaptive,
                (EdifierAnc.SlotLolliPro5, NoiseControlMode.NoiseCancellation, null or DeepLevel) => EdifierConstants.LolliDeep,
                (EdifierAnc.SlotLolliPro5, NoiseControlMode.NoiseCancellation, ComfortLevel) => EdifierConstants.LolliComfort,
                (EdifierAnc.SlotLolliPro5, NoiseControlMode.NoiseCancellation, WindLevel) => EdifierConstants.LolliWind,
                _ => null,
            };
            return value is { } v ? [slot, v] : null;
        }
        if (anc is not (EdifierAnc.V1 or EdifierAnc.Probe)) return null;
        return (target.Mode, level) switch
        {
            (NoiseControlMode.Off, null) => [EdifierConstants.NoiseOff],
            (NoiseControlMode.NoiseCancellation, null) => [EdifierConstants.NoiseAnc],
            (NoiseControlMode.Transparency, null) => [EdifierConstants.NoiseTransparency],
            (NoiseControlMode.Transparency, _) when ambientLevels && TryParseAmbientLevelId(level, out int ambient) =>
                [EdifierConstants.NoiseTransparency, (byte)(ambient + EdifierConstants.AmbientLevelOffset)],
            _ => null,
        };
    }

    /// <summary>W830NB scenes in <c>0x08</c> / <c>0x09</c> byte 0 (issue #18 recordings).</summary>
    public const int SceneMusic = 0;
    public const int SceneGame = 1;
    public const int SceneSpatial = 2;

    /// <summary>Id of the W830NB scene in <see cref="DeviceState.Options"/>.</summary>
    public const string SceneOption = "edifier-scene-mode";

    public static DeviceOption SceneModeOption(int scene) => new(SceneOption, "Edifier_Scene", scene,
    [
        new DeviceOptionChoice(SceneMusic, "Edifier_Scene_Music"),
        new DeviceOptionChoice(SceneGame, "Edifier_Scene_Game"),
        new DeviceOptionChoice(SceneSpatial, "Edifier_Scene_Spatial"),
    ], 5) { DescriptionKey = "Edifier_Scene_Description" };

    /// <summary>A read-back satisfies a write: same mode, and the same level unless none was asked for.</summary>
    public static bool Satisfies(NoiseControlState actual, NoiseControlState requested) =>
        actual.Mode == requested.Mode && (requested.LevelId is null || actual.LevelId == requested.LevelId);

    // ---- Lolli Pro 5 device-reported options (generic UI via DeviceState.Options) -------------------

    internal const string WearModeOption = "edifier-wear-mode";
    internal const string HdCodecOption = "edifier-hd-codec";
    internal const string SensitivityOption = "edifier-sensitivity";

    internal static DeviceOption WearModeOptionValue(int value) => new(WearModeOption, "Edifier_Lolli_Wear", value,
    [
        new DeviceOptionChoice(0, "Edifier_Lolli_Wear_Off"),
        new DeviceOptionChoice(1, "Edifier_Lolli_Wear_Play"),
        new DeviceOptionChoice(2, "Edifier_Lolli_Wear_NoAction"),
    ], 12) { DescriptionKey = "Edifier_Lolli_Wear_Description" };

    internal static DeviceOption HdCodecOptionValue(int value) => new(HdCodecOption, "Edifier_Lolli_HdCodec", value,
    [
        new DeviceOptionChoice(0, "Edifier_Lolli_Hd_Off"),
        new DeviceOptionChoice(2, "Edifier_Lolli_Hd_96k"),
        new DeviceOptionChoice(4, "Edifier_Lolli_Hd_48k"),
    ], 3) { DescriptionKey = "Edifier_Lolli_Hd_Description" };

    internal static DeviceOption SensitivityOptionValue(int type, int value)
    {
        int max = type switch { 1 => 31, 2 or 4 => 15, _ => 15 };
        return new DeviceOption(SensitivityOption, "Edifier_Lolli_Sensitivity", value, [], 14)
        {
            DescriptionKey = "Edifier_Lolli_Sensitivity_Description",
            Minimum = 0,
            Maximum = max,
        };
    }

    // ---- Lolli Pro 5 custom EQ (0x43 read / 0x44 single-band write) -----------------------------

    internal const int LolliCustomEqPresetId = 1;

    /// <summary>
    /// Parses the <c>0x43</c> answer: <c>0B 04</c> + 4 × <c>[index, type=2, freqBE16, gain, Q]</c>
    /// + opaque tail and UTF-8 curve name. Gains are codes 0..12 (2 × dB + 6), Q is 7..20 (10 × Q).
    /// Only the four band descriptors are used; the curve name is not written by EncoDeck.
    /// </summary>
    internal static bool TryParseLolliCustomEq(byte[] payload, out CustomEqualizer curve)
    {
        curve = null!;
        if (payload.Length < 26 || payload[0] != 0x0B || payload[1] != 4) return false;
        var ranges = EdifierProfile.LolliPro5BandEqualizer.BandRanges!;
        var bands = new EqualizerBand[4];
        for (int i = 0; i < 4; i++)
        {
            int o = 2 + 6 * i;
            int freq = (payload[o + 2] << 8) | payload[o + 3];
            int gain = payload[o + 4];
            int q = payload[o + 5];
            if (payload[o] != i || payload[o + 1] != 2) return false;
            if (freq < ranges[i].MinHz || freq > ranges[i].MaxHz) return false;
            if (gain is < EdifierConstants.LolliCustomEqMinGainCode or > EdifierConstants.LolliCustomEqMaxGainCode) return false;
            if (q is < EdifierConstants.LolliCustomEqMinQCode or > EdifierConstants.LolliCustomEqMaxQCode) return false;
            bands[i] = new EqualizerBand(freq, gain, q);
        }
        // The curve is the device's 5th EQ slot ("发烧友" / audiophile); '@' marks a localized resource key.
        curve = new CustomEqualizer(LolliCustomEqPresetId, "@Edifier_Lolli_Eq_Audiophile", 0, 12, false, bands);
        return true;
    }

    /// <summary>Whether all bands are inside the device's per-band frequency, gain and Q ranges.</summary>
    internal static bool IsValidLolliCustomEq(CustomEqualizer preset)
    {
        var ranges = EdifierProfile.LolliPro5BandEqualizer.BandRanges!;
        if (preset.Id != LolliCustomEqPresetId || preset.Bands.Count != ranges.Count) return false;
        for (int i = 0; i < ranges.Count; i++)
        {
            var band = preset.Bands[i];
            if (band.FrequencyHz < ranges[i].MinHz || band.FrequencyHz > ranges[i].MaxHz) return false;
            if (band.Gain is < EdifierConstants.LolliCustomEqMinGainCode or > EdifierConstants.LolliCustomEqMaxGainCode) return false;
            if (band.Q is < EdifierConstants.LolliCustomEqMinQCode or > EdifierConstants.LolliCustomEqMaxQCode) return false;
        }
        return true;
    }

    /// <summary><c>0x44</c> payload for one band: <c>[index, 0x00, freqBE16, gain, Q]</c>.</summary>
    internal static byte[] EncodeLolliCustomEqBand(int index, EqualizerBand band) =>
        [(byte)index, 0x00, (byte)(band.FrequencyHz >> 8), (byte)band.FrequencyHz, (byte)band.Gain, (byte)band.Q];

    internal static bool SameLolliCustomEqBands(IReadOnlyList<EqualizerBand> a, IReadOnlyList<EqualizerBand> b) =>
        a.Count == b.Count && a.Zip(b).All(pair => pair.First == pair.Second);
}
