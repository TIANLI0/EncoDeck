// SPDX-License-Identifier: GPL-3.0-only
using EncoDeck.Platform.Media;

namespace EncoDeck.Tests.Platform;

public sealed class TurntableMotionTests
{
    [Fact]
    public void PlaybackFollowsFrameTimingAndLoops()
    {
        var motion = new TurntableMotion([100, 100, 100]);
        motion.Advance(0.1); Assert.Equal(1, motion.Frame);
        motion.Advance(0.1); Assert.Equal(2, motion.Frame);
        motion.Advance(0.1); Assert.Equal(0, motion.Frame);
    }

    [Fact]
    public void ManualRotationIsDampedWrapsBothDirectionsAndHoldsTheSelectedAngle()
    {
        var motion = new TurntableMotion(Enumerable.Repeat(33, 180).ToArray()) { AutoPlay = false };
        motion.BeginDrag();
        motion.DragTo(400, 500);
        motion.Advance(0.016);
        Assert.InRange(motion.Frame, 1, 89);
        for (int i = 0; i < 30; i++) motion.Advance(0.1);
        Assert.InRange(motion.Frame, 89, 90);
        motion.EndDrag();
        for (int i = 0; i < 60; i++) motion.Advance(0.1);
        Assert.Equal(90, motion.Frame);
        Assert.False(motion.IsMoving);
        motion.BeginDrag();
        motion.DragTo(-8000, 500, animate: false);
        Assert.InRange(motion.Frame, 0, 179);
    }

    [Fact]
    public void Air5Pro_ClickHoldDragAndArrowKeysNeverInterruptAutoplay()
    {
        var durations = Enumerable.Range(0, 487).Select(i => i % 3 == 0 ? 16 : 17).ToArray();
        var motion = new TurntableMotion(durations);
        var uninterrupted = new TurntableMotion(durations);
        for (int i = 0; i < 600; i++)
        {
            if (i % 60 == 0) { motion.BeginDrag(); motion.EndDrag(); }
            if (i % 60 == 10) motion.BeginDrag();
            if (i % 60 is > 10 and < 40) motion.DragTo(i * 3, 500, animate: false);
            if (i % 60 == 40) motion.EndDrag();
            if (i % 60 == 45) motion.Step(-5);
            motion.Advance(1.0 / 60);
            uninterrupted.Advance(1.0 / 60);
            Assert.False(motion.IsDragging);
            Assert.Equal(uninterrupted.Frame, motion.Frame);
        }
    }

    [Fact]
    public void EnablingAutoplayMidDragResumesImmediatelyAndIgnoresStaleRelease()
    {
        var motion = new TurntableMotion(Enumerable.Repeat(20, 500).ToArray()) { AutoPlay = false };
        motion.BeginDrag();
        motion.DragTo(400, 500, animate: false);
        Assert.Equal(250, motion.Frame);
        motion.AutoPlay = true;
        motion.DragTo(-400, 500, animate: false);
        motion.EndDrag();
        motion.Advance(0.021);
        Assert.False(motion.IsDragging);
        Assert.Equal(251, motion.Frame);
        motion.AutoPlay = false;
        motion.Advance(0.1);
        Assert.Equal(251, motion.Frame);
        Assert.False(motion.IsMoving);
    }

    [Fact]
    public void ReducedMotionDisablesPlaybackButKeepsDragAndKeyboardUsable()
    {
        var motion = new TurntableMotion(Enumerable.Repeat(33, 180).ToArray()) { AutoPlay = false };
        motion.Advance(0.1);
        Assert.Equal(0, motion.Frame);
        motion.BeginDrag(); motion.DragTo(400, 500, animate: false);
        Assert.Equal(90, motion.Frame);
        motion.EndDrag(); motion.Step(-5);
        Assert.Equal(85, motion.Frame);
        motion.Advance(double.NaN);
        Assert.Equal(85, motion.Frame);
    }
}
