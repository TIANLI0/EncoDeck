// SPDX-License-Identifier: GPL-3.0-only
using EncoDeck.Bluetooth.LeAudio;

namespace EncoDeck.Tests.Bluetooth;

public sealed class WindowsSpatialSoundTests
{
    private const ulong Address = 0x001122334455;
    private static readonly AudioEndpointInfo Stereo =
        new("render", "FreeBuds Pro 3", "BTHENUM\\DEV_001122334455", AudioEndpointKind.ClassicA2dpRender, false);

    [Fact]
    public void UsesOnlyTheUniqueActiveStereoEndpointForThisHeadset()
    {
        var other = Stereo with { ParentInstanceId = "BTHENUM\\DEV_111122223333" };
        AudioEndpointInfo[] invalid =
        [
            other, Stereo with { IsActive = false }, Stereo with { IsDisabled = true }, Stereo with { IsStateKnown = false },
            Stereo with { Kind = AudioEndpointKind.ClassicHfpRender }, Stereo with { Kind = AudioEndpointKind.LeAudioRender },
        ];
        Assert.Null(WindowsSpatialSound.SelectOutput(invalid, Address));
        Assert.Same(Stereo, WindowsSpatialSound.SelectOutput([.. invalid, Stereo], Address));
        Assert.Null(WindowsSpatialSound.SelectOutput([Stereo, Stereo with { InstanceId = "another" }], Address));
        var associated = Stereo with { ParentInstanceId = null, AssociatedBluetoothAddresses = [Address] };
        Assert.Same(associated, WindowsSpatialSound.SelectOutput([associated], Address));
        Assert.Null(WindowsSpatialSound.SelectOutput([associated with { AssociatedBluetoothAddresses = [0] }], 0));
    }

    [Fact]
    public void DistinguishesActiveSonicFromAPreferenceAndProtectsOtherProviders()
    {
        var sonic = Guid.NewGuid();
        string on = sonic.ToString("B").ToUpperInvariant(), off = Guid.Empty.ToString(), other = Guid.NewGuid().ToString();
        Assert.Equal(WindowsSpatialMode.Sonic, WindowsSpatialSound.Classify(on, on, sonic, true));
        Assert.Equal(WindowsSpatialMode.SonicInactive, WindowsSpatialSound.Classify(on, off, sonic, true));
        Assert.Equal(WindowsSpatialMode.Off, WindowsSpatialSound.Classify(off, off, sonic, true));
        Assert.Equal(WindowsSpatialMode.Other, WindowsSpatialSound.Classify(other, off, sonic, true));
        Assert.Equal(WindowsSpatialMode.Other, WindowsSpatialSound.Classify(on, other, sonic, true));
        Assert.Equal(WindowsSpatialMode.Unavailable, WindowsSpatialSound.Classify(off, off, sonic, false));
        Assert.Equal(WindowsSpatialMode.Unavailable, WindowsSpatialSound.Classify(null, "invalid", sonic, true));
    }

    [Theory]
    [InlineData(WindowsSpatialMode.Other, true)]
    [InlineData(WindowsSpatialMode.Other, false)]
    [InlineData(WindowsSpatialMode.Unavailable, true)]
    [InlineData(WindowsSpatialMode.Sonic, true)]
    [InlineData(WindowsSpatialMode.Off, false)]
    public async Task DoesNotWriteIfTheFormatChangedBeforeTheClick(WindowsSpatialMode mode, bool enable)
    {
        Assert.False(await WindowsSpatialSound.TrySwitchAsync(enable, () => mode,
            () => throw new InvalidOperationException("must not write"), TestContext.Current.CancellationToken));
    }

    [Theory]
    [InlineData(true, WindowsSpatialMode.Off, WindowsSpatialMode.Sonic, true, true)]
    [InlineData(true, WindowsSpatialMode.Off, WindowsSpatialMode.SonicInactive, true, true)]
    [InlineData(false, WindowsSpatialMode.Sonic, WindowsSpatialMode.Off, true, true)]
    [InlineData(false, WindowsSpatialMode.SonicInactive, WindowsSpatialMode.Off, true, true)]
    [InlineData(true, WindowsSpatialMode.Off, WindowsSpatialMode.Off, true, false)]
    [InlineData(true, WindowsSpatialMode.Off, WindowsSpatialMode.Off, false, false)]
    [InlineData(false, WindowsSpatialMode.Sonic, WindowsSpatialMode.Other, true, false)]
    public async Task RequiresWindowsSuccessAndReadBack(bool enable, WindowsSpatialMode before, WindowsSpatialMode after,
        bool accepted, bool expected)
    {
        int calls = 0;
        bool success = await WindowsSpatialSound.TrySwitchAsync(enable, () => calls == 0 ? before : after,
            () => { calls++; return Task.FromResult(accepted); }, TestContext.Current.CancellationToken);
        Assert.Equal(expected, success);
        Assert.Equal(1, calls);
    }
}
