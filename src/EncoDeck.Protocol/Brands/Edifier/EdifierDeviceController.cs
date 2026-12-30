// SPDX-License-Identifier: GPL-3.0-only
// Ported from OppoPodsManager (https://github.com/Zhaoyi-ya/OppoPodsManager), GPL-3.0-or-later.
// Ambient level, button control, game mode, sound effect and power-off timer follow mEDIFIER
// (https://github.com/wh201906/mEDIFIER, 10056b5, MIT, Copyright (c) 2023 Self Not Found) and the
// write-then-read-back flow of Macifier (https://github.com/luanyufei/Macifier, 5479859, MIT,
// Copyright (c) 2024-present Macifier Contributors); MIT notices in THIRD_PARTY_NOTICES.md. BES v2
// XOR payloads, noise slots and TWS models follow HyperEars (https://github.com/silverpoetry/HyperEars,
// 361d279, GPL-3.0-only) and BudsLink (https://github.com/maniacx/BudsLink, ba3160d, GPL-3.0).
// W830NB noise slot, ambient level and scene follow the user recordings in issue #18.
using EncoDeck.Core.Commands;
using EncoDeck.Core.State;
using EncoDeck.Protocol.Oppo;
using EncoDeck.Protocol.Transport;
using Microsoft.Extensions.Logging;

namespace EncoDeck.Protocol.Brands.Edifier;

/// <summary>
/// Controller for EDIFIER headphones and earbuds over SPP or GATT: battery, noise control and the
/// settings each model is known to have. Free Pro starts with D8. Most state is polled because
/// unsolicited notifications are rare. Every optional setting is offered only after the headset
/// answered its query, and every write is confirmed by reading the setting back.
/// </summary>
public sealed class EdifierDeviceController : BrandControllerBase
{
    internal static readonly TimeSpan RequestTimeout = TimeSpan.FromSeconds(2);
    internal static readonly TimeSpan PollInterval = TimeSpan.FromSeconds(30);

    /// <summary>The W860NB PRO plays a ~1.9 s voice prompt after a noise change and ignores requests meanwhile (HyperEars).</summary>
    private static readonly TimeSpan PromptRetryDelay = TimeSpan.FromSeconds(2);

    /// <summary>
    /// Lolli Pro 5 read-back polling: its mode-change prompt leaves <c>0xCC</c> unanswered for ~2.0–2.2 s,
    /// then it answers within ~20 ms. Short polls confirm as soon as it is ready instead of sleeping a fixed 2 s.
    /// </summary>
    private static readonly TimeSpan NoisePollTimeout = TimeSpan.FromMilliseconds(400);
    private static readonly TimeSpan NoisePollInterval = TimeSpan.FromMilliseconds(100);
    private const int NoisePollAttempts = 10;

    /// <summary>Margin after a Lolli Pro 5 noise read-back already confirmed that its prompt is over.</summary>
    private static readonly TimeSpan LolliNoiseMargin = TimeSpan.FromMilliseconds(250);

    /// <summary>Detail of a scene the headset refused: it sent a <see cref="EdifierConstants.StateNotice"/> instead of the echo and kept its scene.</summary>
    public const string SceneUnavailableDetail = "scene-unavailable";

    /// <summary>
    /// Voice prompts of this model (W830NB, issue #18): after a noise mode, sound effect or scene change the
    /// headset ignores writes until the prompt ends, so these writes wait for it. Settable for tests.
    /// </summary>
    internal EdifierPrompts? Prompts { get; set; }

    /// <summary>When the voice prompt of the last announced change is over (see <see cref="Prompts"/>).</summary>
    private DateTimeOffset _quietUntil;

    /// <summary>One prompted write at a time, so each one sees the prompt of the one before.</summary>
    private readonly SemaphoreSlim _promptGate = new(1, 1);

    /// <summary>Number of <see cref="EdifierConstants.StateNotice"/> frames received.</summary>
    private int _notices;

    private EdifierFrameDecoder _decoder = new();
    private readonly Lock _gate = new();
    private readonly List<(byte Command, TaskCompletionSource<EdifierFrame> Waiter)> _waiters = [];
    private readonly CancellationTokenSource _pollStop = new();
    private Task? _pollTask;
    private readonly TaskCompletionSource _deferredSettings = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private EdifierProfile _profile;
    private EdifierFeatures _confirmed;
    private bool _version2;
    private bool _xor;
    private bool _xorKnown;

    /// <summary>Last ambient level the headset reported; plain ambient writes keep it (W830NB).</summary>
    private int _ambientLevel;

    /// <summary>Second <c>0x08</c> byte of the W830NB scene report (06 in every recording), echoed on writes.</summary>
    private byte _sceneExtra = 6;

    // Lolli Pro 5: group/type and trailing bytes reported by each setting, echoed on writes.
    private byte _wearGroup = 1;
    private byte _hdGroup = 0x0C;
    private byte[] _hdTail = [];
    private byte _sensType = 2;
    private byte[] _sensTail = [];

    public EdifierDeviceController(IDuplexByteChannel channel, ControllerContext context, EdifierProfile? profile = null)
        : base(channel, context)
    {
        _profile = profile ?? new EdifierProfile("edifier", "EDIFIER headphones", "edifier", isGeneric: true);
        if (Spec.DetectNoiseLayout)
            _profile = _profile.WithSpec(Spec with { Anc = EdifierAnc.Probe });
        _version2 = Spec.Framing is not (EdifierFraming.V1 or EdifierFraming.FreeProV1);
        _xor = Spec.Framing == EdifierFraming.V2Xor;
        _xorKnown = Spec.Framing != EdifierFraming.Negotiate;
        _decoder = new EdifierFrameDecoder(_version2);
        Prompts = Spec.Prompts;
    }

    private EdifierSpec Spec => _profile.Spec;

    private bool IsTws => _profile.IsTws;

    private EdifierProfile CurrentProfile
    {
        get
        {
            EdifierFeatures confirmed;
            lock (_gate) confirmed = _confirmed;
            return _profile.WithConfirmed(confirmed, Context.AllowExperimental());
        }
    }

    private bool Has(EdifierFeatures feature)
    {
        lock (_gate) return _confirmed.HasFlag(feature);
    }

    /// <summary>
    /// Noise control is read only where the dialect is known: v1 headsets, the community-recorded
    /// v2 slots, and unknown TWS only after falling back to v1 (some firmware drops the link on it).
    /// </summary>
    private bool CanQueryNoise => Spec.Anc switch
    {
        EdifierAnc.None => false,
        EdifierAnc.Probe => !_version2 || Spec.DetectNoiseLayout,
        _ => true,
    };

    protected override async Task<bool> StartSessionAsync(CancellationToken cancellationToken)
    {
        Store.TryUpdate(DeviceId, s => s with { Profile = CurrentProfile, NoiseControl = IsTws || Spec.DetectNoiseLayout ? null : s.NoiseControl });
        if (Spec.Framing == EdifierFraming.FreeProV1)
        {
            // The observed BB 16 D8 reply contains 21 opaque bytes. Do not log or reuse its contents.
            var reply = await RequestAsync(EdifierConstants.FreeProHandshake, [], cancellationToken).ConfigureAwait(false);
            if (reply is not { Payload.Length: 21 }) return false;
        }
        bool battery = await RefreshBatteryAsync(cancellationToken).ConfigureAwait(false);
        if (Spec.Framing == EdifierFraming.Negotiate && !battery)
        {
            // Negotiate with read-only state queries; never send a control to guess a version.
            lock (_gate)
            {
                _version2 = false;
                _xor = false;
                _xorKnown = true;
                _decoder = new EdifierFrameDecoder();
            }
            battery = await RefreshBatteryAsync(cancellationToken).ConfigureAwait(false);
        }
        if (Spec.DetectNoiseLayout && !battery) return false;
        bool noise = CanQueryNoise && await RefreshNoiseAsync(cancellationToken).ConfigureAwait(false) is not null;
        if (!battery && !noise && Spec.Framing == EdifierFraming.V1)
        {
            battery = await TryBesFramingAsync(cancellationToken).ConfigureAwait(false);
        }
        if (!battery && !noise)
        {
            // An open channel that answers nothing is not speaking this protocol.
            Logger.LogInformation("EDIFIER device answered neither battery nor noise query");
            return false;
        }
        await QuerySettingsAsync(cancellationToken).ConfigureAwait(false);
        _pollTask ??= Task.Run(() => PollAsync(_pollStop.Token), CancellationToken.None);
        return true;
    }

    /// <summary>
    /// A v1 headset that answered nothing may be a later edition on BES v2 framing sold under the
    /// same name (W820NB 三金标版 answers neither v1 query). Only the read-only battery query is sent;
    /// on an answer the session continues with battery alone, because the v1 noise layout and
    /// settings are not known to carry over to v2 firmware.
    /// </summary>
    private async Task<bool> TryBesFramingAsync(CancellationToken ct)
    {
        lock (_gate)
        {
            _profile = _profile.WithSpec(EdifierSpec.BesFallback(Spec));
            _confirmed = EdifierFeatures.None;
            _version2 = true;
            _xor = false;
            _xorKnown = false;
            _decoder = new EdifierFrameDecoder(version2: true);
        }
        if (!await RefreshBatteryAsync(ct).ConfigureAwait(false)) return false;
        bool xor;
        lock (_gate) xor = _xor;
        Logger.LogInformation("EDIFIER headset answered BES v2 framing ({Payloads} payloads); offering battery only", xor ? "XOR" : "plaintext");
        Store.TryUpdate(DeviceId, s => s with { Profile = CurrentProfile, NoiseControl = null });
        return true;
    }

    /// <summary>One read per setting the model is known to have; an answer confirms it for this session.</summary>
    private async Task QuerySettingsAsync(CancellationToken ct)
    {
        var features = Spec.Features;
        if (features.HasFlag(EdifierFeatures.KeyControl)) await QueryAsync(EdifierConstants.QueryKeyControl, [EdifierConstants.KeyControlSlot], ct).ConfigureAwait(false);
        if (features.HasFlag(EdifierFeatures.TapMapping))
        {
            foreach (int trigger in EdifierConstants.LolliTapTriggers)
                await QueryAsync(EdifierConstants.QueryKeyControl, [(byte)trigger], ct).ConfigureAwait(false);
        }
        if (features.HasFlag(EdifierFeatures.SoundEffect)) await QueryAsync(EdifierConstants.QuerySoundEffect, [], ct).ConfigureAwait(false);
        if (features.HasFlag(EdifierFeatures.InEarSwitch) || features.HasFlag(EdifierFeatures.WearMode))
            await QueryAsync(EdifierConstants.QueryInEarSwitch, [], ct).ConfigureAwait(false);
        if (features.HasFlag(EdifierFeatures.PromptVolume)) await QueryAsync(EdifierConstants.QueryPromptVolume, [], ct).ConfigureAwait(false);
        if (features.HasFlag(EdifierFeatures.CustomEq)) await QueryAsync(EdifierConstants.QueryCustomEq, [], ct).ConfigureAwait(false);
    }

    /// <summary>
    /// Game mode and the auto power-off timer are read after the session is ready: a variant that
    /// does not answer them would otherwise hold back battery and noise control for a full request
    /// timeout each. Either setting still appears only once the headset answered for it.
    /// </summary>
    private async Task QueryDeferredSettingsAsync(CancellationToken ct)
    {
        try
        {
            var features = Spec.Features;
            if (features.HasFlag(EdifierFeatures.GameMode) || features.HasFlag(EdifierFeatures.SceneMode)) await QueryAsync(EdifierConstants.QueryGameMode, [], ct).ConfigureAwait(false);
            if (features.HasFlag(EdifierFeatures.PowerOffTimer)) await QueryAsync(EdifierConstants.QueryPowerOffTimer, [], ct).ConfigureAwait(false);
            if (features.HasFlag(EdifierFeatures.HdCodec)) await QueryAsync(EdifierConstants.QueryHdCodec, [], ct).ConfigureAwait(false);
            if (features.HasFlag(EdifierFeatures.Sensitivity)) await QueryAsync(EdifierConstants.QuerySensitivity, [], ct).ConfigureAwait(false);
        }
        finally
        {
            _deferredSettings.TrySetResult();
        }
    }

    /// <summary>Completes once the deferred game-mode / power-off reads have been answered or timed out.</summary>
    internal Task DeferredSettingsRead => _deferredSettings.Task;

    private async Task<EdifierFrame?> QueryAsync(byte command, byte[] payload, CancellationToken ct)
    {
        var frame = await RequestAsync(command, payload, ct).ConfigureAwait(false);
        return frame is not null && Apply(frame, StateSource.QueryResponse) ? frame : null;
    }

    protected override void OnReceived(ReadOnlySpan<byte> data)
    {
        IReadOnlyList<EdifierFrame> frames;
        bool version2;
        lock (_gate)
        {
            frames = _decoder.Feed(data);
            version2 = _version2;
        }
        if (frames.Count == 0 && Context.Trace is { } trace)
        {
            // Only the head bytes: enough to tell another framing from a partial frame.
            trace.OnBrandFrame(FrameDirection.Received,
                $"EDIFIER no complete frame in {data.Length} bytes, head {Convert.ToHexString(data[..Math.Min(3, data.Length)])}", Now);
        }
        foreach (var raw in frames)
        {
            Touch();
            var frame = Decrypt(raw);
            TaskCompletionSource<EdifierFrame>? waiter = null;
            lock (_gate)
            {
                int index = _waiters.FindIndex(w => w.Command == frame.Command);
                if (index >= 0)
                {
                    waiter = _waiters[index].Waiter;
                    _waiters.RemoveAt(index);
                }
            }
            TraceFrame(FrameDirection.Received, frame.Command, frame.Payload, version2, unsolicited: waiter is null);
            if (waiter is not null)
            {
                waiter.TrySetResult(frame);
            }
            else
            {
                if (frame.Command == EdifierConstants.StateNotice) Interlocked.Increment(ref _notices);
                // Late or unsolicited answer: still apply what it says.
                Apply(frame, StateSource.DeviceNotification);
            }
        }
    }

    /// <summary>
    /// Removes the v2 payload XOR. When the model's dialect is unknown, the first TWS state answer
    /// decides: its leading peer byte is 1–3 in plaintext and 0xA4/0xA7/0xA6 when XORed.
    /// </summary>
    private EdifierFrame Decrypt(EdifierFrame frame)
    {
        lock (_gate)
        {
            if (!_version2) return frame;
            if (!_xorKnown && Spec.StateBattery && frame.Command == EdifierConstants.QueryTwsState && frame.Payload is [var peer, ..])
            {
                if (peer is 1 or 2 or 3)
                {
                    _xorKnown = true;
                }
                else if ((peer ^ EdifierConstants.PayloadXor) is 1 or 2 or 3)
                {
                    _xor = _xorKnown = true;
                }
            }
            // A headset's battery answer decides the same way: a percentage never has the top bit
            // set in plaintext and always has it once XORed with 0xA5.
            if (!_xorKnown && !Spec.StateBattery && frame.Command == EdifierConstants.QueryBattery && frame.Payload is [var percent, ..]
                && (!Spec.DetectNoiseLayout || frame.Payload.Length is 1 or 2))
            {
                if (percent <= 100)
                {
                    _xorKnown = true;
                }
                else if ((percent ^ EdifierConstants.PayloadXor) <= 100)
                {
                    _xor = _xorKnown = true;
                }
            }
            if (!_xor) return frame;
        }
        byte[] payload = [.. frame.Payload];
        EdifierFrameCodec.Xor(payload);
        return frame with { Payload = payload };
    }

    public override async Task<CommandResult> RefreshAsync(CancellationToken cancellationToken)
    {
        bool battery = await RefreshBatteryAsync(cancellationToken).ConfigureAwait(false);
        bool noise = CanQueryNoise && await RefreshNoiseAsync(cancellationToken).ConfigureAwait(false) is not null;
        if (Has(EdifierFeatures.GameMode) || Has(EdifierFeatures.SceneMode)) await QueryAsync(EdifierConstants.QueryGameMode, [], cancellationToken).ConfigureAwait(false);
        if (Has(EdifierFeatures.PowerOffTimer)) await QueryAsync(EdifierConstants.QueryPowerOffTimer, [], cancellationToken).ConfigureAwait(false);
        if (Has(EdifierFeatures.HdCodec)) await QueryAsync(EdifierConstants.QueryHdCodec, [], cancellationToken).ConfigureAwait(false);
        if (Has(EdifierFeatures.Sensitivity)) await QueryAsync(EdifierConstants.QuerySensitivity, [], cancellationToken).ConfigureAwait(false);
        if (Has(EdifierFeatures.CustomEq)) await QueryAsync(EdifierConstants.QueryCustomEq, [], cancellationToken).ConfigureAwait(false);
        bool noiseExpected = CanQueryNoise && (Spec.StaticNoise && !IsTws || Has(EdifierFeatures.Noise));
        return battery && (noise || !noiseExpected) ? CommandResult.Ok : new CommandResult(CommandStatus.Timeout, "Device did not answer every query.");
    }

    public override async Task<CommandResult> SetNoiseControlAsync(NoiseControlState target, CancellationToken cancellationToken)
    {
        var profile = CurrentProfile;
        if (Spec.Experimental.HasFlag(EdifierFeatures.Noise) && !profile.Offers(EdifierFeatures.Noise))
            return NotSupported("Experimental noise control is disabled or has not been confirmed.");
        if (profile.NoiseControlOptions.Count == 0) return NotSupported("Noise control has not been confirmed by this device.");
        int ambientLevel;
        bool currentlyAmbient;
        lock (_gate)
        {
            ambientLevel = _ambientLevel;
            currentlyAmbient = Store.Current.NoiseControl?.Value.Mode == NoiseControlMode.Transparency;
        }
        bool offered = profile.NoiseControlOptions.Any(o => o.Matches(target))
            || target.LevelId is null && profile.NoiseControlOptions.Any(o => o.Mode == target.Mode);
        if (!offered
            || EdifierSettings.EncodeNoise(Spec.Anc, target, Has(EdifierFeatures.AmbientLevel), ambientLevel, currentlyAmbient) is not { } payload)
        {
            return NotSupported($"Noise mode {target.Mode}/{target.LevelId}");
        }
        if (Closed.IsCompleted) return CommandResult.NotConnected;
        return await AfterVoicePromptAsync(p => p.Noise, () => Store.Current.NoiseControl?.Value is not { } shown || AnnouncesNoise(shown, target),
            ct => WriteNoiseAsync(target, payload, ct), cancellationToken,
            Spec.Anc == EdifierAnc.SlotLolliPro5 ? LolliNoiseMargin : null).ConfigureAwait(false);
    }

    /// <summary>
    /// Whether the headset announces going from one noise state to another: a new mode or noise-cancelling
    /// sub-mode does, an ambient level step does not (issue #18: steps 0.5 s apart were all applied).
    /// </summary>
    private static bool AnnouncesNoise(NoiseControlState from, NoiseControlState to) =>
        from.Mode != to.Mode || to.Mode == NoiseControlMode.NoiseCancellation && to.LevelId is not null && from.LevelId != to.LevelId;

    // Prompted writes are serialized by AfterVoicePromptAsync and requests by RequestAsync; no command gate here.
    private Task<CommandResult> WriteNoiseAsync(NoiseControlState target, byte[] payload, CancellationToken cancellationToken) =>
        RunCommandAsync(PendingKeys.NoiseControl, null, async ct =>
        {
            var ack = await RequestAsync(EdifierConstants.SetNoiseMode, payload, ct).ConfigureAwait(false);
            // Even without an ack the write may have landed: trust a matching read-back.
            if (Spec.Anc == EdifierAnc.SlotLolliPro5)
            {
                var actual = await RefreshNoiseAsyncPolled(ct).ConfigureAwait(false);
                if (actual is null) return new CommandResult(CommandStatus.Timeout, ack is null ? PendingKeys.NoiseControl : "Read-back");
                // Entering ambient sends [2E 05]; a requested level is a second, immediate gain write.
                if (target.Mode == NoiseControlMode.Transparency && payload.Length == 2 && target.LevelId is not null
                    && !EdifierSettings.Satisfies(actual, target))
                {
                    if (!EdifierSettings.TryParseAmbientLevelId(target.LevelId, out int ambient))
                        return new CommandResult(CommandStatus.Rejected, "Invalid ambient level.");
                    byte[] gain = [EdifierConstants.AncSlotLolliPro5, EdifierConstants.LolliAmbient,
                        (byte)(ambient + EdifierConstants.AmbientLevelOffset)];
                    await RequestAsync(EdifierConstants.SetNoiseMode, gain, ct).ConfigureAwait(false);
                    actual = await RefreshNoiseAsyncPolled(ct).ConfigureAwait(false);
                }
                return actual is not null && EdifierSettings.Satisfies(actual, target)
                    ? CommandResult.Ok
                    : new CommandResult(ack is null ? CommandStatus.Timeout : CommandStatus.Rejected, "Device reports a different noise mode.");
            }
            var legacy = await RefreshNoiseAsync(ct).ConfigureAwait(false);
            // Over-ear BES headsets announce the new mode; the W830NB is given the same grace as the W860NB PRO.
            if (legacy is null && Spec.Anc is EdifierAnc.SlotW860 or EdifierAnc.SlotW830)
            {
                await Task.Delay(PromptRetryDelay, Context.Time, ct).ConfigureAwait(false);
                legacy = await RefreshNoiseAsync(ct).ConfigureAwait(false);
            }
            if (legacy is null) return new CommandResult(CommandStatus.Timeout, ack is null ? PendingKeys.NoiseControl : "Read-back");
            return EdifierSettings.Satisfies(legacy, target)
                ? CommandResult.Ok
                : new CommandResult(ack is null ? CommandStatus.Timeout : CommandStatus.Rejected, "Device reports a different noise mode.");
        }, cancellationToken, s => s with { NoiseControl = Observed.From(target, Now, StateSource.Optimistic) });

    public override Task<CommandResult> SetToggleAsync(DeviceToggle toggle, bool enabled, CancellationToken cancellationToken)
    {
        byte value = enabled ? (byte)1 : (byte)0;
        return toggle switch
        {
            DeviceToggle.GamingMode when CurrentProfile.Offers(EdifierFeatures.GameMode) => WriteSettingAsync(
                PendingKeys.Toggle(toggle), EdifierConstants.SetGameMode, [value], EdifierConstants.QueryGameMode, [],
                s => s.Toggles.TryGetValue(toggle, out var on) && on.Value == enabled, cancellationToken),
            DeviceToggle.InEarDetection when CurrentProfile.Offers(EdifierFeatures.InEarSwitch) => WriteSettingAsync(
                PendingKeys.Toggle(toggle), EdifierConstants.SetInEarSwitch, [value], EdifierConstants.QueryInEarSwitch, [],
                s => s.Toggles.TryGetValue(toggle, out var on) && on.Value == enabled, cancellationToken),
            _ => Task.FromResult(NotSupported(toggle.ToString())),
        };
    }

    /// <summary>Button control: legacy noise-cycle mask, or Lolli Pro 5's per-trigger touch function.</summary>
    public override Task<CommandResult> SetKeyFunctionAsync(KeyFunction assignment, CancellationToken cancellationToken = default)
    {
        var profile = CurrentProfile;
        if (profile.Offers(EdifierFeatures.TapMapping)
            && EdifierSettings.LolliPro5TapSlots.Any(slot => slot.Matches(assignment))
            && EdifierConstants.LolliTapFunctions.Contains(assignment.Function))
        {
            byte trigger = (byte)assignment.Button;
            byte function = (byte)assignment.Function;
            return WriteSettingAsync(PendingKeys.KeyFunction, EdifierConstants.SetKeyControl, [trigger, function],
                EdifierConstants.QueryKeyControl, [trigger],
                s => s.KeyFunctions?.Value.Any(k => k.Button == trigger && k.Action == assignment.Action && k.Function == function) == true,
                cancellationToken);
        }
        if (profile.Offers(EdifierFeatures.KeyControl)
            && EdifierSettings.KeyControlSlot.Matches(assignment)
            && EdifierConstants.KeyControlMasks.Contains(assignment.Function))
        {
            byte mask = (byte)assignment.Function;
            return WriteSettingAsync(PendingKeys.KeyFunction, EdifierConstants.SetKeyControl, [EdifierConstants.KeyControlSlot, mask],
                EdifierConstants.QueryKeyControl, [EdifierConstants.KeyControlSlot],
                s => s.KeyFunctions?.Value.Any(k => EdifierSettings.KeyControlSlot.Matches(k) && k.Function == mask) == true, cancellationToken);
        }
        return Task.FromResult(NotSupported("This button setting"));
    }

    public override Task<CommandResult> SetEqualizerPresetAsync(string presetId, CancellationToken cancellationToken)
    {
        var profile = CurrentProfile;
        if (!profile.Offers(EdifierFeatures.SoundEffect) || !profile.EqualizerPresets.Any(p => p.Id == presetId)
            || !EdifierSettings.TryParsePresetId(presetId, out byte value))
        {
            return Task.FromResult(NotSupported("This equalizer preset"));
        }
        return AfterVoicePromptAsync(p => p.SoundEffect, () => Store.Current.Equalizer?.Value.ActivePresetId != presetId,
            ct => WriteSettingAsync(PendingKeys.Equalizer, EdifierConstants.SetSoundEffect, [value], EdifierConstants.QuerySoundEffect, [],
                s => s.Equalizer?.Value.ActivePresetId == presetId, ct),
            cancellationToken);
    }

    /// <summary>
    /// The curve is EQ slot 4 ("发烧友" / audiophile) on Lolli Pro 5. Selecting it switches the
    /// device to that slot and rewrites its current bands; <c>0xD5</c> reports slot 4 for it.
    /// </summary>
    public override Task<CommandResult> SelectCustomEqualizerAsync(int id, CancellationToken cancellationToken = default) =>
        !CurrentProfile.Offers(EdifierFeatures.CustomEq)
        || Store.Current.CustomEqualizers?.Value.FirstOrDefault() is not { } curve || curve.Id != id
            ? Task.FromResult(NotSupported("Custom EQ curve"))
            : SaveCustomEqualizerAsync(curve, cancellationToken);

    /// <summary>
    /// Lolli Pro 5's 4-band device-side curve: activates EQ slot 4 (<c>0xC4 04</c>) if needed,
    /// writes each band with <c>0x44</c> (frequency, gain, Q), and reads the whole curve back
    /// with <c>0x43</c>, the same flow as the official app.
    /// </summary>
    public override Task<CommandResult> SaveCustomEqualizerAsync(CustomEqualizer preset, CancellationToken cancellationToken = default)
    {
        if (!CurrentProfile.Offers(EdifierFeatures.CustomEq) || !EdifierSettings.IsValidLolliCustomEq(preset))
            return Task.FromResult(NotSupported("Custom EQ curve"));
        return RunCommandAsync(PendingKeys.CustomEqualizer, null, async ct =>
        {
            if (!await EnsureAudiophileModeAsync(ct).ConfigureAwait(false))
                return new CommandResult(CommandStatus.Rejected, "The headset did not enter the audiophile EQ slot.");
            for (int i = 0; i < preset.Bands.Count; i++)
            {
                byte[] payload = EdifierSettings.EncodeLolliCustomEqBand(i, preset.Bands[i]);
                var ack = await RequestAsync(EdifierConstants.SetCustomEq, payload, ct).ConfigureAwait(false);
                if (ack is not { Payload: [0x01] })
                    ack = await RequestAsync(EdifierConstants.SetCustomEq, payload, ct).ConfigureAwait(false);
                if (ack is not { Payload: [0x01] })
                    return new CommandResult(CommandStatus.Timeout, $"Custom EQ band {i}");
            }
            if (await QueryAsync(EdifierConstants.QueryCustomEq, [], ct).ConfigureAwait(false) is null)
                return new CommandResult(CommandStatus.Timeout, "Custom EQ read-back");
            return Store.Current.CustomEqualizers?.Value is [var curve]
                && EdifierSettings.SameLolliCustomEqBands(curve.Bands, preset.Bands)
                ? CommandResult.Ok
                : new CommandResult(CommandStatus.Rejected, "The headset kept a different EQ curve.");
        }, cancellationToken,
            s => s with { CustomEqualizers = Observed.From<IReadOnlyList<CustomEqualizer>>([preset with { IsSelected = true }], Now, StateSource.Optimistic) });
    }

    /// <summary>
    /// Ensures the headset is in EQ slot 4 (audiophile / custom curve) before editing band parameters.
    /// Slot 4 is only reported by <c>0xD5</c>; <c>0x43</c> returns the curve even while another slot is active.
    /// </summary>
    private async Task<bool> EnsureAudiophileModeAsync(CancellationToken ct)
    {
        if (Store.Current.Equalizer?.Value.RawPresetValue == 4) return true;
        await RequestAsync(EdifierConstants.SetSoundEffect, [4], ct).ConfigureAwait(false);
        return await QueryAsync(EdifierConstants.QuerySoundEffect, [], ct).ConfigureAwait(false) is { Payload: [4] };
    }

    /// <summary>Id of the power-off timer in <see cref="DeviceState.Options"/> (value in minutes, 0 = off).</summary>
    internal const string PowerOffOption = "edifier-power-off-timer";

    /// <summary>
    /// The power-off timer as a device option: off plus the official durations, and the reported value
    /// when it is not one of them (shown as reported, never offered for writing by the controller).
    /// </summary>
    internal static DeviceOption PowerOffTimerOption(int minutes) => PowerOffTimerOption(minutes, EdifierConstants.PowerOffTimerMinutes);

    private static DeviceOption PowerOffTimerOption(int minutes, IReadOnlyList<int> allowed)
    {
        int[] values = [0, .. allowed.Where(m => m != 0), .. allowed.Contains(minutes) || minutes == 0 ? [] : new[] { minutes }];
        var choices = values.Select(m => m == 0 ? new DeviceOptionChoice(0, "AutoOff_Off")
            : m % 60 == 0 ? new DeviceOptionChoice(m, "PowerOff_Hours", (m / 60).ToString(System.Globalization.CultureInfo.InvariantCulture))
            : new DeviceOptionChoice(m, "PowerOff_Minutes", m.ToString(System.Globalization.CultureInfo.InvariantCulture))).ToArray();
        return new DeviceOption(PowerOffOption, "PowerOff_Timer", minutes, choices, 10) { DescriptionKey = "PowerOff_Timer_Description" };
    }

    private static int? PowerOffMinutes(DeviceState state) =>
        state.Options.TryGetValue(PowerOffOption, out var option) ? option.Value.Value : null;

    /// <summary>
    /// Power-off timer: zero disables it (never a zero-minute set, which powers off at once); other
    /// values must be one of the official choices. Confirmed by reading the timer back.
    /// </summary>
    public override Task<CommandResult> SetOptionAsync(string id, int value, CancellationToken cancellationToken = default)
    {
        var profile = CurrentProfile;
        if (id == EdifierSettings.SceneOption) return SetSceneAsync(value, cancellationToken);
        if (id == PowerOffOption && profile.Offers(EdifierFeatures.PowerOffTimer))
        {
            var choices = Spec.PowerOffMinutes ?? EdifierConstants.PowerOffTimerMinutes;
            if (value != 0 && !choices.Contains(value)) return Task.FromResult(NotSupported($"A {value}-minute timer"));
            return value == 0
                ? WriteSettingAsync("power-off-timer", EdifierConstants.DisablePowerOffTimer, [], EdifierConstants.QueryPowerOffTimer, [],
                    s => PowerOffMinutes(s) == 0, cancellationToken)
                : WriteSettingAsync("power-off-timer", EdifierConstants.SetPowerOffTimer, [(byte)(value >> 8), (byte)value], EdifierConstants.QueryPowerOffTimer, [],
                    s => PowerOffMinutes(s) == value, cancellationToken);
        }
        if (id == EdifierSettings.WearModeOption && profile.Offers(EdifierFeatures.WearMode))
        {
            if (value is not (0 or 1 or 2)) return Task.FromResult(NotSupported($"Wear mode {value}"));
            byte group;
            lock (_gate) group = _wearGroup;
            return WriteSettingAsync("wear-mode", EdifierConstants.SetInEarSwitch, [group, (byte)value], EdifierConstants.QueryInEarSwitch, [],
                s => s.Options.TryGetValue(EdifierSettings.WearModeOption, out var o) && o.Value.Value == value, cancellationToken);
        }
        if (id == EdifierSettings.HdCodecOption && profile.Offers(EdifierFeatures.HdCodec))
            return value is 0 or 2 or 4
                ? SetLolliHdCodecAsync(value, cancellationToken)
                : Task.FromResult(NotSupported($"HD codec {value}"));
        if (id == EdifierSettings.SensitivityOption && profile.Offers(EdifierFeatures.Sensitivity))
        {
            int max;
            byte[] payload;
            lock (_gate)
            {
                max = _sensType == 1 ? 31 : 15;
                payload = [.. new[] { _sensType, (byte)value }, .. _sensTail];
            }
            if (value < 0 || value > max) return Task.FromResult(NotSupported($"Sensitivity {value}"));
            return WriteSettingAsync("sensitivity", EdifierConstants.SetSensitivity, payload, EdifierConstants.QuerySensitivity, [],
                s => s.Options.TryGetValue(EdifierSettings.SensitivityOption, out var o) && o.Value.Value == value, cancellationToken);
        }
        return Task.FromResult(NotSupported($"Option {id}"));
    }

    /// <summary>
    /// Every LDAC change on the Lolli Pro 5 restarts its radio, so the read-back channel drops by design.
    /// The <c>0x92</c> acknowledgement confirms the request; the reconnected session reads the new value back.
    /// </summary>
    private async Task<CommandResult> SetLolliHdCodecAsync(int value, CancellationToken ct)
    {
        byte[] payload;
        lock (_gate) payload = [.. new[] { _hdGroup, (byte)value }, .. _hdTail];
        var ack = await RequestAsync(EdifierConstants.SetHdCodec, payload, ct).ConfigureAwait(false);
        if (ack is null && !Closed.IsCompleted)
            return new CommandResult(CommandStatus.Timeout, "hd-codec");
        Store.TryUpdate(DeviceId, s => s with
        {
            Options = s.Options.SetItem(EdifierSettings.HdCodecOption,
                Observed.From(EdifierSettings.HdCodecOptionValue(value), Now, StateSource.CommandConfirmation)),
            LinkRestarting = true,
        });
        Logger.LogInformation("Lolli Pro 5 LDAC -> {Value}; earbuds restart the radio", value);
        return CommandResult.Ok;
    }

    /// <summary>Lolli Pro 5 prompt volume (0–15) in <c>0x05</c> / <c>0x06</c>.</summary>
    public override Task<CommandResult> SetPromptVolumeAsync(int level, CancellationToken cancellationToken = default)
    {
        if (!CurrentProfile.Offers(EdifierFeatures.PromptVolume) || level is < 0 or > 15)
            return Task.FromResult(NotSupported("Prompt volume"));
        return WriteSettingAsync("prompt-volume", EdifierConstants.SetPromptVolume, [(byte)level],
            EdifierConstants.QueryPromptVolume, [], s => s.PromptVolume?.Value == level, cancellationToken);
    }

    private static int? SceneValue(DeviceState state) =>
        state.Options.TryGetValue(EdifierSettings.SceneOption, out var option) ? option.Value.Value : null;

    /// <summary>
    /// W830NB scene (music / game / spatial). No write was recorded, so the <c>0x09</c> payload mirrors
    /// the <c>0x08</c> report; confirmed by the W830NB user in issue #18, and still read back on every write.
    /// Waits for the voice prompt of the previous change (<see cref="AfterVoicePromptAsync"/>); a refused scene
    /// is reported as such and not sent again.
    /// </summary>
    private Task<CommandResult> SetSceneAsync(int scene, CancellationToken ct)
    {
        if (!CurrentProfile.Offers(EdifierFeatures.SceneMode)) return Task.FromResult(NotSupported("Scene mode"));
        if (scene is not (EdifierSettings.SceneMusic or EdifierSettings.SceneGame or EdifierSettings.SceneSpatial)) return Task.FromResult(NotSupported($"Scene {scene}"));
        return AfterVoicePromptAsync(p => p.Scene, () => SceneValue(Store.Current) != scene, c => WriteSceneAsync(scene, c), ct);
    }

    private async Task<CommandResult> WriteSceneAsync(int scene, CancellationToken ct)
    {
        byte[] payload;
        if (Spec.Features.HasFlag(EdifierFeatures.TapMapping))
        {
            // Lolli Pro 5 scene write takes a single value byte; its 0x08 report's second byte is the group id.
            payload = [(byte)scene];
        }
        else
        {
            byte extra;
            lock (_gate) extra = _sceneExtra;
            payload = [(byte)scene, extra];
        }
        int notices = Volatile.Read(ref _notices);
        var result = await WriteSettingAsync("scene-mode", EdifierConstants.SetGameMode, payload, EdifierConstants.QueryGameMode, [],
            s => SceneValue(s) == scene, ct).ConfigureAwait(false);
        if (!result.IsSuccess && result.Status != CommandStatus.Cancelled && Volatile.Read(ref _notices) != notices)
        {
            // A notice instead of the echo and the scene unchanged: refused in the current state (spatial audio
            // while streaming LHDC through BlueCaster; it switches on SBC, issue #18). Sending it again would not help.
            result = new CommandResult(CommandStatus.Rejected, SceneUnavailableDetail);
            Store.TryUpdate(DeviceId, s => s with { LastError = new DeviceError(SceneUnavailableDetail, CommandStatus.Rejected, Now) });
            Logger.LogInformation("Command scene-mode -> refused by the headset ({Notice:X2} notice)", EdifierConstants.StateNotice);
        }
        return result;
    }

    /// <summary>
    /// Runs a write the headset may announce with a voice prompt (<see cref="Prompts"/>; just the write on models
    /// without them). It first waits for the prompt of the previous change, made here or with the headset's
    /// button; an unanswered write is sent once more after <see cref="PromptRetryDelay"/> (a prompt this controller
    /// did not see); an applied change holds off the next prompted write until its own prompt is over.
    /// </summary>
    /// <param name="prompt">The length of this kind of prompt.</param>
    /// <param name="changes">Whether the write changes what the headset reports, checked just before it is sent.</param>
    private async Task<CommandResult> AfterVoicePromptAsync(Func<EdifierPrompts, TimeSpan> prompt, Func<bool> changes,
        Func<CancellationToken, Task<CommandResult>> write, CancellationToken ct, TimeSpan? afterSuccess = null)
    {
        if (Prompts is not { } prompts) return await write(ct).ConfigureAwait(false);
        try
        {
            await _promptGate.WaitAsync(ct).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            return new CommandResult(CommandStatus.Cancelled);
        }
        try
        {
            TimeSpan wait;
            lock (_gate) wait = _quietUntil - Now;
            if (wait > TimeSpan.Zero)
            {
                Logger.LogDebug("Write waits {Wait} ms for the headset's voice prompt", (int)wait.TotalMilliseconds);
                await Task.Delay(wait, Context.Time, ct).ConfigureAwait(false);
            }
            bool announced = changes();
            var result = await write(ct).ConfigureAwait(false);
            if (result.Status == CommandStatus.Timeout)
            {
                await Task.Delay(PromptRetryDelay, Context.Time, ct).ConfigureAwait(false);
                result = await write(ct).ConfigureAwait(false);
            }
            if (result.IsSuccess && announced) ExpectPrompt(afterSuccess ?? prompt(prompts));
            return result;
        }
        catch (OperationCanceledException)
        {
            return new CommandResult(CommandStatus.Cancelled);
        }
        finally
        {
            _promptGate.Release();
        }
    }

    /// <summary>The headset is announcing a change now: prompted writes wait <paramref name="length"/>.</summary>
    private void ExpectPrompt(TimeSpan length)
    {
        lock (_gate)
        {
            var until = Now + length;
            if (until > _quietUntil) _quietUntil = until;
        }
    }

    /// <summary>
    /// Sends a setting, then reads it back and checks the store; the write's own echo or
    /// acknowledgement is never taken as the new state.
    /// </summary>
    private Task<CommandResult> WriteSettingAsync(string description, byte command, byte[] payload, byte queryCommand, byte[] queryPayload,
        Func<DeviceState, bool> applied, CancellationToken cancellationToken) =>
        RunCommandAsync(description, null, async ct =>
        {
            var ack = await RequestAsync(command, payload, ct).ConfigureAwait(false);
            var readBack = await QueryAsync(queryCommand, queryPayload, ct).ConfigureAwait(false);
            if (readBack is null) return new CommandResult(CommandStatus.Timeout, ack is null ? description : "Read-back");
            if (applied(Store.Current)) return CommandResult.Ok;
            return new CommandResult(ack is null ? CommandStatus.Timeout : CommandStatus.Rejected, "The headset kept the previous setting.");
        }, cancellationToken);

    private async Task<bool> RefreshBatteryAsync(CancellationToken cancellationToken)
    {
        var frame = await RequestAsync(Spec.StateBattery ? EdifierConstants.QueryTwsState : EdifierConstants.QueryBattery, [], cancellationToken).ConfigureAwait(false);
        return frame is not null && Apply(frame, StateSource.QueryResponse);
    }

    /// <summary>Queries the noise mode; returns the parsed state, or null without a valid answer.</summary>
    private async Task<NoiseControlState?> RefreshNoiseAsync(CancellationToken cancellationToken)
    {
        var frame = await RequestAsync(EdifierConstants.QueryNoiseMode, [], cancellationToken).ConfigureAwait(false);
        if (frame is null || !Apply(frame, StateSource.QueryResponse)) return null;
        return Store.Current.NoiseControl?.Value;
    }

    /// <summary>
    /// Polls <c>0xCC</c> with short timeouts until the headset finishes its voice prompt and answers.
    /// Lolli Pro 5 ignores queries for ~2 s after a mode write, then answers within ~20 ms.
    /// </summary>
    private async Task<NoiseControlState?> RefreshNoiseAsyncPolled(CancellationToken cancellationToken)
    {
        for (int attempt = 0; attempt < NoisePollAttempts; attempt++)
        {
            var frame = await RequestAsync(EdifierConstants.QueryNoiseMode, [], cancellationToken, NoisePollTimeout).ConfigureAwait(false);
            if (frame is not null && Apply(frame, StateSource.QueryResponse)) return Store.Current.NoiseControl?.Value;
            if (attempt < NoisePollAttempts - 1)
                await Task.Delay(NoisePollInterval, Context.Time, cancellationToken).ConfigureAwait(false);
        }
        return null;
    }

    /// <summary>Applies an answer to the store; returns whether it was valid for this model.</summary>
    private bool Apply(EdifierFrame frame, StateSource source)
    {
        var now = Now;
        var p = frame.Payload;
        if (Spec.DetectNoiseLayout && frame.Command == EdifierConstants.QueryBattery && p is not ([<= 100] or [<= 100, 0 or 1]))
            return false;
        if (Spec.DetectNoiseLayout && frame.Command == EdifierConstants.QueryNoiseMode)
        {
            // A notification must never select a write layout. Once selected, reject other slots
            // (including a late reply for another framing) for the rest of this connection.
            if (EdifierSettings.HeadphoneNoiseLayout(_version2, p) is not { } layout) return false;
            if (Spec.Anc == EdifierAnc.Probe)
            {
                if (source != StateSource.QueryResponse) return false;
                lock (_gate) _profile = _profile.WithSpec(Spec with { Anc = layout });
            }
            else if (Spec.Anc != layout) return false;
        }
        if (Spec.Framing == EdifierFraming.FreeProV1)
        {
            // Only accept Free Pro's recorded state layouts. Do not infer an off mode or ambient levels.
            if (frame.Command == EdifierConstants.QueryBattery && p is not [>= 1 and <= 100]) return false;
            if (frame.Command == EdifierConstants.QueryNoiseMode && p is not [EdifierConstants.NoiseAnc or EdifierConstants.NoiseTransparency, 0x06]) return false;
            if (frame.Command == EdifierConstants.QuerySoundEffect && p is not [<= 3]) return false;
        }
        switch (frame.Command)
        {
            case EdifierConstants.QueryTwsState when Spec.StateBattery && ParseTwsBattery(p, now, source) is { } battery:
                Store.TryUpdate(DeviceId, s => s with { Battery = battery, LastUpdateSource = source });
                return true;
            case EdifierConstants.QueryBattery when !Spec.StateBattery && p is [var percent, ..] && percent <= 100:
                // Over-ear/neckband: one reading for the whole headset, shown in the Left slot.
                var reading = Observed.From(new BatteryReading(percent, null), now, source);
                Store.TryUpdate(DeviceId, s => s with
                {
                    Battery = Spec.DetectNoiseLayout ? new BatteryStatus(reading, null, null) : s.Battery with { Left = reading },
                    LastUpdateSource = source,
                });
                return true;
            case EdifierConstants.QueryNoiseMode when CanQueryNoise && (Spec.Anc != EdifierAnc.Probe || p.Length is 1 or 2):
                bool ambient = Spec.Features.HasFlag(EdifierFeatures.AmbientLevel) && p.Length >= 2 && EdifierSettings.AmbientLevel(p[1]) is not null;
                if (EdifierSettings.DecodeNoise(Spec.Anc, p, ambient || Has(EdifierFeatures.AmbientLevel)) is not { } noise) return false;
                Confirm(ambient ? EdifierFeatures.Noise | EdifierFeatures.AmbientLevel : EdifierFeatures.Noise);
                // Changed with the headset's button: it is announcing the mode now. The echo of a write made here
                // matches the optimistic state and adds nothing.
                if (source == StateSource.DeviceNotification && Prompts is { } noisePrompts
                    && Store.Current.NoiseControl?.Value is { } shownNoise && AnnouncesNoise(shownNoise, noise))
                {
                    ExpectPrompt(noisePrompts.Noise);
                }
                if (noise.Mode == NoiseControlMode.Transparency && EdifierSettings.TryParseAmbientLevelId(noise.LevelId, out int level))
                {
                    lock (_gate) _ambientLevel = level;
                }
                Store.TryUpdate(DeviceId, s => s.NoiseControl?.Source == StateSource.Optimistic && source == StateSource.DeviceNotification
                    ? s
                    : s with { NoiseControl = Observed.From(noise, now, source), LastUpdateSource = source });
                return true;
            case EdifierConstants.QueryGameMode when Spec.Features.HasFlag(EdifierFeatures.GameMode) && p is [var game] && game <= 1:
                Confirm(EdifierFeatures.GameMode);
                Store.TryUpdate(DeviceId, s => s with { Toggles = s.Toggles.SetItem(DeviceToggle.GamingMode, Observed.From(game == 1, now, source)), LastUpdateSource = source });
                return true;
            case EdifierConstants.QueryGameMode when Spec.Features.HasFlag(EdifierFeatures.SceneMode) && p is [var scene, var extra] && scene <= EdifierSettings.SceneSpatial:
                lock (_gate) _sceneExtra = extra;
                // Changed with the headset's button: it is announcing the scene now (see Prompts).
                if (source == StateSource.DeviceNotification && Prompts is { } scenePrompts && SceneValue(Store.Current) is { } shown && shown != scene)
                {
                    ExpectPrompt(scenePrompts.Scene);
                }
                Confirm(EdifierFeatures.SceneMode);
                // Like other settings, the scene is offered only after a valid device report.
                if (CurrentProfile.Offers(EdifierFeatures.SceneMode))
                {
                    Store.TryUpdate(DeviceId, s => s with { Options = s.Options.SetItem(EdifierSettings.SceneOption, Observed.From(EdifierSettings.SceneModeOption(scene), now, source)), LastUpdateSource = source });
                }
                return true;
            case EdifierConstants.QueryInEarSwitch when Spec.Features.HasFlag(EdifierFeatures.WearMode) && p is [var wearGroup, var wearLevel] && wearLevel <= 2:
                lock (_gate) _wearGroup = wearGroup;
                Confirm(EdifierFeatures.WearMode);
                Store.TryUpdate(DeviceId, s => s with
                {
                    Options = s.Options.SetItem(EdifierSettings.WearModeOption, Observed.From(EdifierSettings.WearModeOptionValue(wearLevel), now, source)),
                    LastUpdateSource = source,
                });
                return true;
            case EdifierConstants.QueryInEarSwitch when Spec.Features.HasFlag(EdifierFeatures.InEarSwitch) && p is [var inEar] && inEar <= 1:
                Confirm(EdifierFeatures.InEarSwitch);
                Store.TryUpdate(DeviceId, s => s with { Toggles = s.Toggles.SetItem(DeviceToggle.InEarDetection, Observed.From(inEar == 1, now, source)), LastUpdateSource = source });
                return true;
            case EdifierConstants.QueryKeyControl when Spec.Features.HasFlag(EdifierFeatures.TapMapping) && p is [var trigger, var func, ..]
                && EdifierConstants.LolliTapTriggers.Contains(trigger)
                && EdifierSettings.LolliPro5TapSlots.FirstOrDefault(slot => slot.Button == trigger) is { } tapSlot:
                Confirm(EdifierFeatures.TapMapping);
                var tap = new KeyFunction(tapSlot.Side, trigger, tapSlot.Action, func);
                Store.TryUpdate(DeviceId, s => s with
                {
                    KeyFunctions = Observed.From<IReadOnlyList<KeyFunction>>(
                        [.. (s.KeyFunctions?.Value ?? []).Where(k => k.Button != trigger), tap], now, source),
                    LastUpdateSource = source,
                });
                return true;
            case EdifierConstants.QueryKeyControl when Spec.Features.HasFlag(EdifierFeatures.KeyControl) && p is [EdifierConstants.KeyControlSlot, var mask]:
                // Unknown masks are shown as reported and never rewritten.
                Confirm(EdifierFeatures.KeyControl);
                IReadOnlyList<KeyFunction> keys = [new(EarSide.Both, 0, GestureAction.SingleSqueeze, mask)];
                Store.TryUpdate(DeviceId, s => s with { KeyFunctions = Observed.From(keys, now, source), LastUpdateSource = source });
                return true;
            case EdifierConstants.QuerySoundEffect when Spec.Features.HasFlag(EdifierFeatures.SoundEffect) && p is [var effect]:
                Confirm(EdifierFeatures.SoundEffect);
                // Slot 4 is the audiophile (custom curve) selection, not a fifth fixed preset.
                bool customActive = Spec.Features.HasFlag(EdifierFeatures.CustomEq) && effect == 4;
                string? preset = customActive ? null
                    : CurrentProfile.EqualizerPresets.FirstOrDefault(x => x.Id == EdifierSettings.PresetId(effect))?.Id;
                Store.TryUpdate(DeviceId, s => s with
                {
                    Equalizer = Observed.From(new EqualizerState(preset, effect), now, source),
                    CustomEqualizers = Spec.Features.HasFlag(EdifierFeatures.CustomEq) && s.CustomEqualizers?.Value is [var eqCurve]
                        ? Observed.From<IReadOnlyList<CustomEqualizer>>([eqCurve with { IsSelected = customActive }], now, source)
                        : s.CustomEqualizers,
                    LastUpdateSource = source,
                });
                return true;
            case EdifierConstants.QueryPowerOffTimer when Spec.Features.HasFlag(EdifierFeatures.PowerOffTimer) && ParsePowerOffTimer(p) is { } minutes:
                Confirm(EdifierFeatures.PowerOffTimer);
                Store.TryUpdate(DeviceId, s => s with
                {
                    Options = s.Options.SetItem(PowerOffOption, Observed.From(
                        PowerOffTimerOption(minutes, Spec.PowerOffMinutes ?? EdifierConstants.PowerOffTimerMinutes), now, source)),
                    LastUpdateSource = source,
                });
                return true;
            case EdifierConstants.QueryPromptVolume when Spec.Features.HasFlag(EdifierFeatures.PromptVolume) && p is [var volume] && volume <= 15:
                Confirm(EdifierFeatures.PromptVolume);
                Store.TryUpdate(DeviceId, s => s with
                {
                    PromptVolume = Observed.From((int)volume, now, source),
                    LastUpdateSource = source,
                });
                return true;
            case EdifierConstants.QueryCustomEq when Spec.Features.HasFlag(EdifierFeatures.CustomEq)
                && EdifierSettings.TryParseLolliCustomEq(p, out var customEq):
                Confirm(EdifierFeatures.CustomEq);
                Store.TryUpdate(DeviceId, s => s with
                {
                    // Curve read-back refreshes the bands but preserves the current preset/curve selection.
                    CustomEqualizers = Observed.From<IReadOnlyList<CustomEqualizer>>(
                        [customEq with { IsSelected = s.CustomEqualizers?.Value.FirstOrDefault()?.IsSelected == true }], now, source),
                    LastUpdateSource = source,
                });
                return true;
            case EdifierConstants.QueryHdCodec when Spec.Features.HasFlag(EdifierFeatures.HdCodec) && p is [var hdGroup, var hdValue, ..] && hdValue is 0 or 2 or 4:
                lock (_gate) { _hdGroup = hdGroup; _hdTail = p[2..]; }
                Confirm(EdifierFeatures.HdCodec);
                Store.TryUpdate(DeviceId, s => s with
                {
                    Options = s.Options.SetItem(EdifierSettings.HdCodecOption, Observed.From(EdifierSettings.HdCodecOptionValue(hdValue), now, source)),
                    LastUpdateSource = source,
                });
                return true;
            case EdifierConstants.QuerySensitivity when Spec.Features.HasFlag(EdifierFeatures.Sensitivity) && p is [var sensType, var sensValue, ..] && sensValue <= 31:
                lock (_gate) { _sensType = sensType; _sensTail = p[2..]; }
                Confirm(EdifierFeatures.Sensitivity);
                Store.TryUpdate(DeviceId, s => s with
                {
                    Options = s.Options.SetItem(EdifierSettings.SensitivityOption, Observed.From(
                        EdifierSettings.SensitivityOptionValue(sensType, sensValue), now, source)),
                    LastUpdateSource = source,
                });
                return true;
            default:
                return false;
        }
    }

    /// <summary>Records a newly answered setting and publishes the profile that offers it.</summary>
    private void Confirm(EdifierFeatures features)
    {
        lock (_gate)
        {
            if ((_confirmed & features) == features) return;
            _confirmed |= features;
        }
        var profile = CurrentProfile;
        Store.TryUpdate(DeviceId, s => s.Profile is null || s.Profile.ModelId == profile.ModelId ? s with { Profile = profile } : s);
    }

    // Edifier Connect 8.5.3 CommandParser.parseDeviceState / parseTWSBattery.
    // 0 means offline, 255 means unavailable. Neither is a zero-percent battery.
    // Peer 1/2 means only left/right is connected; do not keep a stale other-ear reading.
    // Byte 4 = 3 marks the case as offline (HyperEars PR #54); its other values are not used.
    internal static BatteryStatus? ParseTwsBattery(byte[] payload, DateTimeOffset now, StateSource source)
    {
        if (payload.Length < 3 || payload[0] is not (1 or 2 or 3)) return null;
        Observed<BatteryReading>? Read(byte value) => value is >= 1 and <= 100
            ? Observed.From(new BatteryReading(value, null), now, source) : null;
        bool caseOffline = payload.Length >= 5 && payload[4] == 3;
        return new BatteryStatus(
            payload[0] == 2 ? null : Read(payload[1]),
            payload[0] == 1 ? null : Read(payload[2]),
            payload.Length >= 4 && !caseOffline ? Read(payload[3]) : null);
    }

    /// <summary><c>[00]</c> = off; <c>[hi][lo]</c> = minutes (a two-byte zero is also off).</summary>
    internal static int? ParsePowerOffTimer(byte[] payload) => payload switch
    {
        [0] => 0,
        [var hi, var lo] => (hi << 8) | lo,
        _ => null,
    };

    /// <summary>Sends a request and waits for the frame echoing its command, or null on timeout.</summary>
    private async Task<EdifierFrame?> RequestAsync(byte command, byte[] payload, CancellationToken cancellationToken, TimeSpan? timeout = null)
    {
        var waiter = new TaskCompletionSource<EdifierFrame>(TaskCreationOptions.RunContinuationsAsynchronously);
        bool version2, xor;
        lock (_gate)
        {
            _waiters.Add((command, waiter));
            version2 = _version2;
            xor = _xor;
        }
        try
        {
            byte[] request = version2 ? EdifierFrameCodec.EncodeV2(command, payload, xor: xor) : EdifierFrameCodec.Encode(command, payload);
            TraceFrame(FrameDirection.Sent, command, payload, version2);
            if (!await WriteAsync(request, cancellationToken).ConfigureAwait(false)) return null;
            return await waiter.Task.WaitAsync(timeout ?? RequestTimeout, Context.Time, cancellationToken).ConfigureAwait(false);
        }
        catch (TimeoutException)
        {
            return null;
        }
        finally
        {
            lock (_gate) _waiters.RemoveAll(w => w.Waiter == waiter);
        }
    }

    /// <summary>Commands whose payloads are levels and settings, never names or addresses.</summary>
    private static readonly HashSet<byte> TracedPayloads =
    [
        EdifierConstants.QueryBattery, EdifierConstants.QueryTwsState, EdifierConstants.QueryNoiseMode, EdifierConstants.SetNoiseMode,
        EdifierConstants.QueryGameMode, EdifierConstants.SetGameMode, EdifierConstants.QueryPowerOffTimer, EdifierConstants.SetPowerOffTimer,
        EdifierConstants.DisablePowerOffTimer, EdifierConstants.QueryKeyControl, EdifierConstants.SetKeyControl,
        EdifierConstants.SetSoundEffect, EdifierConstants.QuerySoundEffect, EdifierConstants.QueryInEarSwitch, EdifierConstants.SetInEarSwitch,
        EdifierConstants.QueryHdCodec, EdifierConstants.SetHdCodec, EdifierConstants.QuerySensitivity, EdifierConstants.SetSensitivity,
        EdifierConstants.QueryPromptVolume, EdifierConstants.SetPromptVolume,
        EdifierConstants.QueryCustomEq, EdifierConstants.SetCustomEq,
    ];

    /// <summary>
    /// Payloads of other commands up to this length are logged too: too short for a name or a 6-byte
    /// address, long enough for a mode or level a model pushes in an unrecorded command (issue #18).
    /// </summary>
    internal const int TracedShortPayload = 4;

    /// <summary>
    /// Raw protocol log: plaintext (XOR removed) payloads of known commands and of short payloads;
    /// only the length of anything else. Frames nobody waited for are marked unsolicited.
    /// </summary>
    private void TraceFrame(FrameDirection direction, byte command, byte[] payload, bool version2, bool unsolicited = false)
    {
        if (Context.Trace is not { } trace) return;
        string body = TracedPayloads.Contains(command) || payload.Length <= TracedShortPayload
            ? Convert.ToHexString(payload)
            : $"<{payload.Length} bytes>";
        trace.OnBrandFrame(direction, $"EDIFIER {(version2 ? "v2" : "v1")} {command:X2} {body}{(unsolicited ? " unsolicited" : string.Empty)}", Now);
    }

    private async Task PollAsync(CancellationToken cancellationToken)
    {
        try
        {
            await QueryDeferredSettingsAsync(cancellationToken).ConfigureAwait(false);
            using var timer = new PeriodicTimer(PollInterval, Context.Time);
            while (await timer.WaitForNextTickAsync(cancellationToken).ConfigureAwait(false) && !Closed.IsCompleted)
            {
                if (Store.Current.PendingCommands.Count > 0) continue;
                await RefreshAsync(cancellationToken).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception ex)
        {
            Logger.LogDebug(ex, "EDIFIER polling stopped");
        }
    }

    protected override async ValueTask DisposeCoreAsync()
    {
        await _pollStop.CancelAsync().ConfigureAwait(false);
        if (_pollTask is { } poll)
        {
            try
            {
                await poll.WaitAsync(TimeSpan.FromSeconds(2)).ConfigureAwait(false);
            }
            catch (TimeoutException)
            {
            }
        }
        _pollStop.Dispose();
    }
}
