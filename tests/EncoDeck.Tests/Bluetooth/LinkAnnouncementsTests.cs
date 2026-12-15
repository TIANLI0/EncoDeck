// SPDX-License-Identifier: GPL-3.0-only
using EncoDeck.Bluetooth;

namespace EncoDeck.Tests.Bluetooth;

public class LinkAnnouncementsTests
{
    [Fact]
    public void AlreadyConnectedAtLaunchOrSelection_AnnouncesOnceUntilDisconnected()
    {
        var links = new LinkAnnouncements();
        Assert.True(links.ShouldAnnounce("air5", initial: true));
        links.RetainConnected(new HashSet<string> { "air5", "pro3" });
        Assert.True(links.ShouldAnnounce("pro3", initial: true));
        Assert.False(links.ShouldAnnounce("air5", initial: true));
        links.RetainConnected(new HashSet<string> { "air5" });
        Assert.True(links.ShouldAnnounce("pro3", initial: true));
        Assert.False(links.ShouldAnnounce("air5", initial: true));
    }

    [Fact]
    public void LiveLinkWinsRaceWithInitialCheck_AndDoesNotDependOnWatcherPolling()
    {
        var links = new LinkAnnouncements();
        Assert.True(links.ShouldAnnounce("buds", initial: false));
        Assert.False(links.ShouldAnnounce("buds", initial: true));
        Assert.True(links.ShouldAnnounce("buds", initial: false));
    }
}
