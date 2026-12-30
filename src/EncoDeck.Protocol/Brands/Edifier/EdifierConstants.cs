// SPDX-License-Identifier: GPL-3.0-only
// Ported from OppoPodsManager (https://github.com/Zhaoyi-ya/OppoPodsManager), GPL-3.0-or-later.
// Further commands ported from mEDIFIER (https://github.com/wh201906/mEDIFIER, 10056b5, MIT,
// Copyright (c) 2023 Self Not Found) and Macifier (https://github.com/luanyufei/Macifier, 5479859,
// MIT, Copyright (c) 2024-present Macifier Contributors) — MIT notice in THIRD_PARTY_NOTICES.md —
// and from HyperEars (https://github.com/silverpoetry/HyperEars, 361d279) and BudsLink
// (https://github.com/maniacx/BudsLink, ba3160d), both GPL-3.0.
namespace EncoDeck.Protocol.Brands.Edifier;

/// <summary>
/// Constants of the EDIFIER SPP control protocol (as documented by mEDIFIER / its Klinkore fork,
/// via OppoPodsManager), with TWS state and GATT service facts from Edifier Connect 8.5.3.
/// </summary>
public static class EdifierConstants
{
    /// <summary>Fixed RFCOMM SPP service UUID used by EDIFIER headphones.</summary>
    public static readonly Guid SppServiceId = new("EDF00000-EDFE-DFED-FEDF-EDFEDFEDFEDF");

    public static readonly Guid GattReadId = new("48090001-1a48-11e9-ab14-d663bd873d93");
    public static readonly Guid GattWriteId = new("48090002-1a48-11e9-ab14-d663bd873d93");

    public static bool IsGattService(Guid uuid)
    {
        string value = uuid.ToString();
        return value.StartsWith("4809", StringComparison.Ordinal) && value.EndsWith("-1a48-11e9-ab14-d663bd873d93", StringComparison.Ordinal);
    }

    public const byte RequestHead = 0xAA;
    public const byte ResponseHeadBb = 0xBB;
    public const byte ResponseHeadCc = 0xCC;

    /// <summary>Checksum seed: sum = 8217 + every byte before the checksum (big-endian, 2 bytes).</summary>
    public const ushort ChecksumSeed = 8217;

    /// <summary>Free Pro opens its private RFCOMM session with an empty v1 D8 request.</summary>
    internal const byte FreeProHandshake = 0xD8;

    /// <summary>Battery query; the response echoes the command with payload[0] = percent.</summary>
    public const byte QueryBattery = 0xD0;

    /// <summary>TWS state: [peer, leftPercent, rightPercent, casePercent?, flags?, ...].</summary>
    public const byte QueryTwsState = 0xF2;

    /// <summary>Noise query; the response payload is [mode, ambientVolume?].</summary>
    public const byte QueryNoiseMode = 0xCC;

    /// <summary>Noise set with payload [mode]; the device echoes the command as acknowledgement.</summary>
    public const byte SetNoiseMode = 0xC1;

    public const byte NoiseOff = 1;
    public const byte NoiseAnc = 2;
    public const byte NoiseTransparency = 3;

    // Commands below: W820NB Double Gold frames captured in mEDIFIER doc/KnownCommands, W820NB
    // frames from Macifier's hardware test, and the BES v2 dialects recorded by HyperEars and BudsLink.

    /// <summary>Ambient (transparency) level byte after <see cref="NoiseTransparency"/>: 3–9 for −3…+3.</summary>
    public const byte AmbientLevelOffset = 6;
    public const int AmbientLevelMin = -3;
    public const int AmbientLevelMax = 3;

    /// <summary>Game (low latency) mode: query → <c>[0|1]</c>; set <c>[0|1]</c> is echoed.</summary>
    public const byte QueryGameMode = 0x08;
    public const byte SetGameMode = 0x09;

    /// <summary>
    /// Unsolicited notice. The W830NB sent <c>16 08</c> instead of echoing a spatial-scene write while it was
    /// used through BlueCaster, and kept its scene (issue #18); its other meanings are not recorded.
    /// </summary>
    public const byte StateNotice = 0x16;

    /// <summary>
    /// Power-off timer: query → <c>[00]</c> (off) or <c>[minutes hi][minutes lo]</c>; set
    /// <c>[hi][lo]</c>; disable with an empty <see cref="DisablePowerOffTimer"/>. Set and disable are
    /// answered with a <c>CC</c>-headed <c>[01]</c>. A set of zero minutes powers the headphones off
    /// at once, so zero is only ever sent as a disable.
    /// </summary>
    public const byte QueryPowerOffTimer = 0xD3;
    public const byte SetPowerOffTimer = 0xD1;
    public const byte DisablePowerOffTimer = 0xD2;

    /// <summary>Timer values offered by the official app in the W820NB Double Gold capture.</summary>
    public static IReadOnlyList<int> PowerOffTimerMinutes { get; } = [5, 15, 30, 60, 180];

    /// <summary>Button control (noise modes the physical button cycles): query <c>[0A]</c> → <c>[0A][mask]</c>; set <c>[0A][mask]</c>.</summary>
    public const byte QueryKeyControl = 0xF0;
    public const byte SetKeyControl = 0xF1;
    public const byte KeyControlSlot = 0x0A;

    /// <summary>Button control masks (1 = standard/off, 2 = noise cancelling, 4 = ambient) the official app offers.</summary>
    public static IReadOnlyList<int> KeyControlMasks { get; } = [7, 6, 5, 3];

    /// <summary>Built-in sound effect: set <c>[0..3]</c> (classic, pop, classical, rock); query → <c>[value]</c>.</summary>
    public const byte SetSoundEffect = 0xC4;
    public const byte QuerySoundEffect = 0xD5;

    /// <summary>In-ear detection switch (BES v2 TWS): query → <c>[0|1]</c>; set <c>[0|1]</c>.</summary>
    public const byte QueryInEarSwitch = 0xFB;
    public const byte SetInEarSwitch = 0xFC;

    /// <summary>Second byte of every BES v2 frame.</summary>
    public const byte AppCode = 0xEC;

    /// <summary>XOR applied to every BES v2 payload byte, both directions, unless the model sends plaintext.</summary>
    public const byte PayloadXor = 0xA5;

    /// <summary>BES v2 noise slots (first payload byte of <see cref="QueryNoiseMode"/> / <see cref="SetNoiseMode"/>).</summary>
    public const byte AncSlotW860 = 0x10;
    public const byte AncSlotEvo = 0x1B;
    public const byte AncSlotX5 = 0x17;

    /// <summary>Lolli Pro 5: noise group 46, ambient value 5, EQ group 56, scene group 6 (plaintext BES v2).</summary>
    public const byte AncSlotLolliPro5 = 46;
    public const byte LolliAmbient = 5;
    public const byte LolliEqGroup = 56;
    public const byte LolliSceneGroup = 6;
    public const byte LolliAdaptive = 1;
    public const byte LolliDeep = 2;
    public const byte LolliComfort = 3;
    public const byte LolliWind = 4;
    public const byte LolliNoiseOff = 6;

    /// <summary>Lolli Pro 5: per-trigger touch assignment, query <c>[trigger]</c> → <c>[trigger][func][sub?]</c>; set <c>[trigger][func][sub?]</c>.</summary>
    public static IReadOnlyList<int> LolliTapTriggers { get; } = [1, 2, 3, 4, 8, 9];

    /// <summary>Lolli Pro 5: touch functions 1–7 (previous, next, volume up/down, noise, scene, voice assistant).</summary>
    public static IReadOnlyList<int> LolliTapFunctions { get; } = [1, 2, 3, 4, 5, 6, 7];

    /// <summary>Lolli Pro 5: HD/LDAC codec query/set <c>[group][value][...]</c>; 0 = off, 2 = 96 kHz, 4 = 44.1/48 kHz.</summary>
    public const byte QueryHdCodec = 0x91;
    public const byte SetHdCodec = 0x92;

    /// <summary>Lolli Pro 5: pressure sensitivity query/set <c>[type][value][...]</c>.</summary>
    public const byte QuerySensitivity = 0xFD;
    public const byte SetSensitivity = 0xFE;

    /// <summary>Lolli Pro 5: prompt volume query/set <c>[0..15]</c>.</summary>
    public const byte QueryPromptVolume = 0x05;
    public const byte SetPromptVolume = 0x06;

    /// <summary>
    /// Lolli Pro 5 custom EQ: <c>0x43</c> reads the 4-band curve, <c>0x44</c> writes one band
    /// <c>[bandIndex, 0x00, frequencyBE16, gainCode, qCode]</c> answered with <c>[0x01]</c>.
    /// </summary>
    public const byte QueryCustomEq = 0x43;
    public const byte SetCustomEq = 0x44;

    /// <summary>Lolli Pro 5 custom EQ: 4 bands, gain 2*dB+6 (−3..+3 dB → 0..12), Q*10 (0.7..2.0 → 7..20).</summary>
    public const int LolliCustomEqMinGainCode = 0;
    public const int LolliCustomEqMaxGainCode = 12;
    public const int LolliCustomEqMinQCode = 7;
    public const int LolliCustomEqMaxQCode = 20;
    public static IReadOnlyList<int> LolliCustomEqBandFrequencies { get; } = [60, 1000, 4000, 6000];

    /// <summary>Lolli Pro 5 power-off timer choices (minutes).</summary>
    public static IReadOnlyList<int> LolliPowerOffMinutes { get; } = [0, 10, 20, 30, 60, 90];
}
