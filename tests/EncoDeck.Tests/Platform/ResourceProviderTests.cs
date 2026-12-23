// SPDX-License-Identifier: GPL-3.0-only
using System.IO.Compression;
using System.Text.Json;
using EncoDeck.Core.Devices;
using EncoDeck.Core.Privacy;
using EncoDeck.Core.Resources;
using EncoDeck.Core.State;
using EncoDeck.Platform.Resources;
using Microsoft.Extensions.Logging.Abstractions;

namespace EncoDeck.Tests.Platform;

public sealed class ResourceProviderTests : IDisposable
{
    private static readonly DeviceResourceKey X4 = new("oppo-enco-x4", 0x06EC10, 2);
    private static readonly byte[] Gif = Convert.FromBase64String("R0lGODlhAQABAIAAAAAAAP///ywAAAAAAQABAAACAUwAOw==");

    private readonly string _root = Directory.CreateTempSubdirectory("encodeck-res").FullName;
    private string UserRoot => Path.Combine(_root, "user");
    private string BundledRoot => Path.Combine(_root, "bundled");

    private FileDeviceResourceProvider Create() => new(UserRoot, BundledRoot, NullLogger<FileDeviceResourceProvider>.Instance);

    private static void WritePack(string folder, string manifestName, ResourcePackManifest manifest, params string[] files)
    {
        Directory.CreateDirectory(folder);
        File.WriteAllText(Path.Combine(folder, manifestName), JsonSerializer.Serialize(manifest, ResourcePackJsonContext.Default.ResourcePackManifest));
        foreach (var file in files)
        {
            string path = Path.Combine(folder, file);
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllBytes(path, [1, 2, 3]);
        }
    }

    private static ResourcePackManifest Manifest(string name, int? colorId, params (string Role, string File)[] resources) => new()
    {
        Name = name,
        Models = [new ResourcePackModel { ProductId = "06EC10", ModelId = "oppo-enco-x4", ColorId = colorId, Resources = resources.ToDictionary(r => r.Role, r => r.File, StringComparer.OrdinalIgnoreCase) }],
    };

    [Fact]
    public void NothingInstalled_ResolvesNull()
    {
        using var provider = Create();
        Assert.Null(provider.Resolve(X4, DeviceResourceRole.Device));
    }

    [Fact]
    public async Task PriorityOrder_CustomThenOnlineThenImportedThenBundled()
    {
        WritePack(Path.Combine(BundledRoot, "b"), "pack.json", Manifest("bundled", null, ("device", "d.png")), "d.png");
        using var provider = Create();
        Assert.Equal(DeviceResourceOrigin.BundledPack, provider.Resolve(X4, DeviceResourceRole.Device)!.Origin);

        WritePack(Path.Combine(UserRoot, "packs", "p"), "pack.json", Manifest("imported", null, ("device", "d.png")), "d.png");
        provider.Invalidate();
        Assert.Equal(DeviceResourceOrigin.ImportedPack, provider.Resolve(X4, DeviceResourceRole.Device)!.Origin);

        WritePack(Path.Combine(UserRoot, "online", "06EC10"), "manifest.json", Manifest("online", null, ("device", "d.png")), "d.png");
        provider.Invalidate();
        Assert.Equal(DeviceResourceOrigin.Official, provider.Resolve(X4, DeviceResourceRole.Device)!.Origin);

        string custom = Path.Combine(_root, "mine.gif");
        File.WriteAllBytes(custom, Gif);
        await provider.SetCustomAsync(X4, DeviceResourceRole.Device, custom, TestContext.Current.CancellationToken);
        var resolved = provider.Resolve(X4, DeviceResourceRole.Device)!;
        Assert.Equal(DeviceResourceOrigin.Custom, resolved.Origin);
        Assert.Equal(DeviceResourceKind.AnimatedImage, resolved.Kind);

        provider.ClearCustom(X4, DeviceResourceRole.Device);
        Assert.Equal(DeviceResourceOrigin.Official, provider.Resolve(X4, DeviceResourceRole.Device)!.Origin);
    }

    [Fact]
    public void ColourSpecificEntry_IsPreferred_ThenColourless()
    {
        var manifest = new ResourcePackManifest
        {
            Name = "colours",
            Models =
            [
                new ResourcePackModel { ProductId = "06EC10", ColorId = null, Resources = new(StringComparer.OrdinalIgnoreCase) { ["device"] = "default.png" } },
                new ResourcePackModel { ProductId = "06EC10", ColorId = 2, Resources = new(StringComparer.OrdinalIgnoreCase) { ["device"] = "white.png" } },
            ],
        };
        WritePack(Path.Combine(UserRoot, "packs", "c"), "pack.json", manifest, "default.png", "white.png");
        using var provider = Create();
        Assert.EndsWith("white.png", provider.Resolve(X4, DeviceResourceRole.Device)!.Path);
        Assert.EndsWith("default.png", provider.Resolve(X4 with { ColorId = 1 }, DeviceResourceRole.Device)!.Path);
        // Entries keyed only by product id cannot match before the product id is known.
        Assert.Null(provider.Resolve(new DeviceResourceKey("oppo-enco-x4", null, null), DeviceResourceRole.Device));
    }

    [Fact]
    public void ExactColour_InAnotherOnlineManifest_BeatsNewerWrongColour()
    {
        string pink = Path.Combine(UserRoot, "online", "06EC10", "2");
        string white = Path.Combine(UserRoot, "online", "06EC10", "1");
        WritePack(pink, "manifest.json", Manifest("pink", 2, ("device", "pink.png")), "pink.png");
        WritePack(white, "manifest.json", Manifest("white", 1, ("device", "white.png")), "white.png");
        File.SetLastWriteTimeUtc(Path.Combine(pink, "manifest.json"), DateTime.UtcNow.AddMinutes(-1));
        File.SetLastWriteTimeUtc(Path.Combine(white, "manifest.json"), DateTime.UtcNow);
        using var provider = Create();
        Assert.EndsWith("pink.png", provider.Resolve(X4, DeviceResourceRole.Device)!.Path);
        Assert.EndsWith("white.png", provider.Resolve(X4 with { ColorId = 1 }, DeviceResourceRole.Device)!.Path);
    }

    [Fact]
    public void SourcePriority_BeatsColourMatchInLowerPrioritySource()
    {
        WritePack(Path.Combine(UserRoot, "online", "default"), "manifest.json",
            Manifest("online", null, ("device", "online.png")), "online.png");
        WritePack(Path.Combine(UserRoot, "packs", "exact"), "pack.json",
            Manifest("imported", 2, ("device", "imported.png")), "imported.png");
        using var provider = Create();
        Assert.EndsWith("online.png", provider.Resolve(X4, DeviceResourceRole.Device)!.Path);
    }

    [Fact]
    public void ModelIdEntry_MatchesBeforeProductIdIsKnown()
    {
        WritePack(Path.Combine(UserRoot, "packs", "m"), "pack.json", Manifest("model", null, ("device", "d.png")), "d.png");
        using var provider = Create();
        Assert.NotNull(provider.Resolve(new DeviceResourceKey("oppo-enco-x4", null, null), DeviceResourceRole.Device));
    }

    [Fact]
    public void VideoPopup_IsClassifiedAsVideo_AndMissingRoleIsNull()
    {
        WritePack(Path.Combine(UserRoot, "packs", "v"), "pack.json", Manifest("video", null, ("popupAnimation", "anim/popup.mp4")), "anim/popup.mp4");
        using var provider = Create();
        Assert.Equal(DeviceResourceKind.Video, provider.Resolve(X4, DeviceResourceRole.PopupAnimation)!.Kind);
        Assert.Null(provider.Resolve(X4, DeviceResourceRole.Case));
    }

    [Fact]
    public void ManifestPathsCannotEscapeThePack()
    {
        File.WriteAllBytes(Path.Combine(_root, "outside.png"), [1]);
        WritePack(Path.Combine(UserRoot, "packs", "evil"), "pack.json", Manifest("evil", null, ("device", "..\\..\\..\\outside.png")));
        using var provider = Create();
        Assert.Null(provider.Resolve(X4, DeviceResourceRole.Device));
    }

    [Fact]
    public async Task UnsupportedCustomFile_IsRejected()
    {
        using var provider = Create();
        string exe = Path.Combine(_root, "bad.exe");
        File.WriteAllBytes(exe, [0]);
        await Assert.ThrowsAsync<NotSupportedException>(() => provider.SetCustomAsync(X4, DeviceResourceRole.Device, exe, TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task ReplacingSameFormat_RefreshesPathAndSurvivesRestart_EvenWhenImportingTheCurrentFile()
    {
        using var provider = Create();
        const DeviceResourceRole role = DeviceResourceRole.PopupAnimation;
        string source = Path.Combine(_root, "shot.GIF");
        File.WriteAllBytes(source, Gif);
        var ct = TestContext.Current.CancellationToken;
        int changes = 0;
        provider.Changed += (_, _) => changes++;
        await provider.SetCustomAsync(X4, role, source, ct);
        File.Delete(source);
        string original = provider.Resolve(X4, role)!.Path;
        await provider.SetCustomAsync(X4, role, original, ct);
        string current = provider.Resolve(X4, role)!.Path;
        Assert.NotEqual(original, current);
        Assert.False(File.Exists(original));
        Assert.Equal(2, changes);
        using var restarted = Create();
        Assert.Equal(current, restarted.Resolve(X4 with { ColorId = 1 }, role)!.Path);
        Assert.Equal(Gif, File.ReadAllBytes(current));
    }

    [Theory]
    [InlineData("fake.png")]
    [InlineData("fake.json")]
    [InlineData("fake.zip")]
    [InlineData("fake.mp4")]
    public async Task BadMediaOrCancellation_DoesNotLoseLastChoice(string invalid)
    {
        using var provider = Create();
        const DeviceResourceRole role = DeviceResourceRole.PopupAnimation;
        string first = Path.Combine(_root, "first.gif");
        File.WriteAllBytes(first, Gif);
        var ct = TestContext.Current.CancellationToken;
        await provider.SetCustomAsync(X4, role, first, ct);
        string current = provider.Resolve(X4, role)!.Path;
        string bad = Path.Combine(_root, invalid);
        File.WriteAllText(bad, "{}");
        await Assert.ThrowsAsync<InvalidDataException>(() => provider.SetCustomAsync(X4, role, bad, ct));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => provider.SetCustomAsync(X4, role, first, new CancellationToken(true)));
        provider.Invalidate();
        Assert.Equal(current, provider.Resolve(X4, role)!.Path);
        Assert.Equal(Gif, File.ReadAllBytes(current));
        Assert.Single(Directory.GetDirectories(provider.CustomFolder(X4)));
    }

    [Fact]
    public async Task CustomDefaultBeatsDownloadedNight_ExplicitNightWins_ResetRestoresOnline()
    {
        WritePack(Path.Combine(UserRoot, "online", "06EC10"), "manifest.json",
            Manifest("online", null, ("popupAnimationDark", "dark.mp4")), "dark.mp4");
        using var provider = Create();
        const DeviceResourceRole primary = DeviceResourceRole.PopupAnimation;
        const DeviceResourceRole dark = DeviceResourceRole.PopupAnimationDark;
        string source = Path.Combine(_root, "shot.gif");
        File.WriteAllBytes(source, Gif);
        var ct = TestContext.Current.CancellationToken;
        await provider.SetCustomAsync(X4, primary, source, ct);
        Assert.True(provider.Resolve(X4, dark)!.FromDefaultVariant);
        Assert.Equal(provider.Resolve(X4, primary)!.Path, provider.Resolve(X4, dark)!.Path);
        await provider.SetCustomAsync(X4, dark, source, ct);
        Assert.False(provider.Resolve(X4, dark)!.FromDefaultVariant);
        Assert.NotEqual(provider.Resolve(X4, primary)!.Path, provider.Resolve(X4, dark)!.Path);
        provider.ClearCustom(X4, dark);
        Assert.True(provider.Resolve(X4, dark)!.FromDefaultVariant);
        provider.ClearCustom(X4, primary);
        Assert.Equal(DeviceResourceOrigin.Official, provider.Resolve(X4, dark)!.Origin);
    }

    [Theory]
    [InlineData("rose-ceramics-mk2", "ROSE Ceramics MK2")]
    [InlineData("qcy-crossky-c50s", "QCY Crossky C50S")]
    public async Task LocalOnlyProfiles_KeepCustomPopupsSeparateFromOplusResources(string model, string name)
    {
        using var provider = Create();
        var key = new DeviceResourceKey(model, 0x06EC10, 1, name);
        Assert.False(key.UsesOplusId);
        Assert.False(key.CanDownload);
        Assert.NotEqual(X4.CacheIdentity, key.CacheIdentity);
        string source = Path.Combine(_root, "local.gif");
        File.WriteAllBytes(source, Gif);
        const DeviceResourceRole role = DeviceResourceRole.PopupAnimation;
        await provider.SetCustomAsync(key, role, source, TestContext.Current.CancellationToken);
        Assert.Equal("local.gif", provider.Resolve(key, role)?.PackName);
        Assert.Null(provider.Resolve(X4, role));
        provider.ClearCustom(key, role);
        Assert.Null(provider.Resolve(key, role));
    }

    [Fact]
    public async Task UnknownBluetoothModels_CanCustomizeWithoutSharingFilesOrDownloading()
    {
        DeviceResourceKey For(string name) => DeviceResourceKey.FromState(DeviceState.Empty with
        {
            Device = new DeviceIdentity(name, name, new BluetoothAddress(0)),
        })!;
        using var provider = Create();
        var first = For("Custom buds");
        Assert.False(first.CanDownload);
        Assert.NotEqual(first.CacheIdentity, For("Other buds").CacheIdentity);
        string source = Path.Combine(_root, "popup.gif");
        File.WriteAllBytes(source, Gif);
        await provider.SetCustomAsync(first, DeviceResourceRole.PopupAnimation, source, TestContext.Current.CancellationToken);
        Assert.Equal("popup.gif", provider.Resolve(For("Custom buds"), DeviceResourceRole.PopupAnimation)?.PackName);
        Assert.Null(provider.Resolve(For("Other buds"), DeviceResourceRole.PopupAnimation));
    }

    [Fact]
    public async Task ResetForOneFamilyMember_PreservesOtherDevicesAndUnrelatedFiles()
    {
        var one = new DeviceResourceKey("redmi-buds", null, null, "Redmi Buds 8 Pro");
        var two = one with { DeviceName = "Redmi Buds 5" };
        using var provider = Create();
        string source = Path.Combine(_root, "shot.gif");
        File.WriteAllBytes(source, Gif);
        foreach (var key in new[] { one, two })
        foreach (var role in new[] { DeviceResourceRole.Device, DeviceResourceRole.PopupAnimation })
            await provider.SetCustomAsync(key, role, source, TestContext.Current.CancellationToken);
        string other = Path.Combine(provider.CustomFolder(one), "device.notes.txt");
        File.WriteAllText(other, "keep");
        string shared = Path.Combine(provider.CustomRoot, one.ModelId, "case.gif");
        File.WriteAllBytes(shared, Gif);
        provider.ClearCustom(one, [DeviceResourceRole.Device, DeviceResourceRole.PopupAnimation, DeviceResourceRole.Case]);
        Assert.Null(provider.Resolve(one, DeviceResourceRole.Case));
        Assert.Equal(shared, provider.Resolve(two, DeviceResourceRole.Case)!.Path);
        Assert.True(File.Exists(other));
        Assert.Null(provider.Resolve(one, DeviceResourceRole.Device));
        Assert.Null(provider.Resolve(one, DeviceResourceRole.PopupAnimation));
        Assert.True(File.Exists(provider.Resolve(two, DeviceResourceRole.Device)!.Path));
        Assert.True(File.Exists(provider.Resolve(two, DeviceResourceRole.PopupAnimation)!.Path));
    }

    [Fact]
    public async Task HeyMelodyZip_UsesReconnectAndNightPaths_AndOnlyCopiesReferencedMedia()
    {
        string source = Path.Combine(_root, "popup.zip");
        using (var archive = ZipFile.Open(source, ZipArchiveMode.Create))
        {
            using (var config = new StreamWriter(archive.CreateEntry("wrapped/config.json").Open()))
                config.Write("""{"discoveryStates":{"connectedState":{"imageRes":{"path":"missing.png"}},"backConnectedState":{"imageRes":{"path":"res/image{NIGHT}/buds.gif"}}}}""");
            using (var day = archive.CreateEntry("wrapped/res/image/buds.gif").Open()) day.Write(Gif);
            using (var night = archive.CreateEntry("wrapped/res/image-night/buds.gif").Open()) night.Write(Gif);
            archive.CreateEntry("wrapped/unrelated.exe");
        }
        using var provider = Create();
        await provider.SetCustomAsync(X4, DeviceResourceRole.PopupAnimation, source, TestContext.Current.CancellationToken);
        string primary = provider.Resolve(X4, DeviceResourceRole.PopupAnimation)!.Path;
        string dark = provider.Resolve(X4, DeviceResourceRole.PopupAnimationDark)!.Path;
        Assert.NotEqual(primary, dark);
        Assert.Equal(Gif, File.ReadAllBytes(primary));
        Assert.Equal(Gif, File.ReadAllBytes(dark));
        Assert.Empty(Directory.EnumerateFiles(UserRoot, "*.exe", SearchOption.AllDirectories));
    }

    [Fact]
    public async Task UnpackedPicturesOnly_CopiesCaseAndBudsAndDropsAbsentForeground()
    {
        using var provider = Create();
        string dir = Directory.CreateDirectory(Path.Combine(_root, "pack")).FullName;
        string source = Path.Combine(dir, "config.json");
        File.WriteAllText(source, """
            {"discoveryStates":{"connectedState":{
                "budsImageRes":{"path":"buds.gif"},"boxImageRes":{"path":"case.gif"},"closeDelay":3500,
                "fgAnimRes":{"path":"missing.webp"}
            }}}
            """);
        File.WriteAllBytes(Path.Combine(dir, "buds.gif"), Gif);
        File.WriteAllBytes(Path.Combine(dir, "case.gif"), Gif);
        await provider.SetCustomAsync(X4, DeviceResourceRole.PopupAnimation, source, TestContext.Current.CancellationToken);
        var file = provider.Resolve(X4, DeviceResourceRole.PopupAnimation)!;
        Assert.Equal("config.json", file.PackName);
        var layout = PopupLayout.TryReadFor(file.Path)!;
        Assert.False(layout.HasForegroundAnimation);
        Assert.True(layout.IsCompact);
        Assert.Equal(TimeSpan.FromMilliseconds(3500), PopupTimeline.TryReadFor(file.Path)!.CloseDelay);
        var arrangement = layout.Arrange(80, 75, 60, false);
        Assert.Equal([PopupImage.Buds, PopupImage.Box], arrangement.Groups.Select(g => g.Image));
        Assert.Equal(Gif, File.ReadAllBytes(Path.Combine(Path.GetDirectoryName(file.Path)!, layout.BoxImage!)));
        provider.ClearCustom(X4, DeviceResourceRole.PopupAnimation);
        Assert.True(File.Exists(source));
        Assert.True(File.Exists(Path.Combine(dir, "case.gif")));
    }

    [Fact]
    public async Task Lottie_RequiresSelfContainedAssetsAndAMotionSlot()
    {
        using var provider = Create();
        string source = Path.Combine(_root, "motion.json");
        var ct = TestContext.Current.CancellationToken;
        File.WriteAllText(source, """{"v":"5.7.1","w":120,"h":120,"fr":30,"ip":0,"op":60,"layers":[{"ty":4}]}""");
        await Assert.ThrowsAsync<NotSupportedException>(() => provider.SetCustomAsync(X4, DeviceResourceRole.Case, source, ct));
        await provider.SetCustomAsync(X4, DeviceResourceRole.DeviceAnimation, source, ct);
        Assert.Equal(DeviceResourceKind.Lottie, provider.Resolve(X4, DeviceResourceRole.DeviceAnimation)!.Kind);
        File.WriteAllText(source, """{"w":120,"h":120,"fr":30,"ip":0,"op":60,"layers":[{}],"assets":[{"p":"missing.png"}]}""");
        await Assert.ThrowsAsync<InvalidDataException>(() => provider.SetCustomAsync(X4, DeviceResourceRole.PopupAnimation, source, ct));
    }

    [Fact]
    public void LegacyCustomFile_OverridesOnlineAndResetOnlyRemovesExactRoleFiles()
    {
        using var provider = Create();
        string dir = Directory.CreateDirectory(provider.CustomFolder(X4)).FullName;
        string legacy = Path.Combine(dir, "popupAnimation.gif");
        string other = Path.Combine(dir, "popupAnimation.backup.gif");
        File.WriteAllBytes(legacy, Gif);
        File.WriteAllBytes(other, Gif);
        WritePack(Path.Combine(UserRoot, "online", "06EC10"), "manifest.json",
            Manifest("online", null, ("popupAnimation", "boot.mp4")), "boot.mp4");
        Assert.Equal(legacy, provider.Resolve(X4, DeviceResourceRole.PopupAnimation)!.Path);
        provider.ClearCustom(X4, DeviceResourceRole.PopupAnimation);
        Assert.Equal(DeviceResourceOrigin.Official, provider.Resolve(X4, DeviceResourceRole.PopupAnimation)!.Origin);
        Assert.True(File.Exists(other));
    }

    [Fact]
    public async Task PopupImport_RejectsTraversalInZipAndLocalConfig()
    {
        using var provider = Create();
        string pack = Path.Combine(_root, "popup.zip");
        using (var archive = ZipFile.Open(pack, ZipArchiveMode.Create))
        {
            archive.CreateEntry("config.json");
            archive.CreateEntry("../escaped.gif");
        }
        var ct = TestContext.Current.CancellationToken;
        await Assert.ThrowsAsync<InvalidDataException>(() => provider.SetCustomAsync(X4, DeviceResourceRole.PopupAnimation, pack, ct));
        string config = Path.Combine(Directory.CreateDirectory(Path.Combine(_root, "pack")).FullName, "config.json");
        File.WriteAllBytes(Path.Combine(_root, "outside.gif"), Gif);
        File.WriteAllText(config, """{"discoveryStates":{"connectedState":{"imageRes":{"path":"../outside.gif"}}}}""");
        await Assert.ThrowsAsync<InvalidDataException>(() => provider.SetCustomAsync(X4, DeviceResourceRole.PopupAnimation, config, ct));
        Assert.Null(provider.Resolve(X4, DeviceResourceRole.PopupAnimation));
    }

    public void Dispose()
    {
        try
        {
            Directory.Delete(_root, recursive: true);
        }
        catch (IOException)
        {
        }
    }
}
