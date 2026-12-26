// SPDX-License-Identifier: GPL-3.0-only
using EncoDeck.Core.Resources;
using EncoDeck.Platform.Resources;
using Microsoft.Extensions.Logging.Abstractions;
using Windows.Graphics.Imaging;

namespace EncoDeck.Tests.Platform;

public sealed class ArtworkEditorTests : IDisposable
{
    private static readonly DeviceResourceKey Unknown = new("local", null, null, "Unlisted headset");
    private const DeviceResourceRole Popup = DeviceResourceRole.PopupAnimation;
    private const DeviceResourceRole Night = DeviceResourceRole.PopupAnimationDark;
    private readonly string _root = Directory.CreateTempSubdirectory("encodeck-editor-").FullName;
    private FileDeviceResourceProvider Create() => new(Path.Combine(_root, "user"), Path.Combine(_root, "bundled"),
        NullLogger<FileDeviceResourceProvider>.Instance);
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData(1920, 1080)]
    [InlineData(1080, 1920)]
    [InlineData(1, 1)]
    [InlineData(100, 1)]
    [InlineData(960, 1041)]
    public void FillPanAndRotationNeverExposeAnEdge(int w, int h)
    {
        var frame = new ArtworkFrame(w, h, Zoom: 2.4);
        var (width, height) = ArtworkFrame.Viewport(Popup);
        for (int i = 0; i < 4; i++)
        {
            var moved = frame.Move(100000, -100000, width, height);
            var (scale, dx, dy) = moved.Place(width, height);
            Assert.True(moved.Valid);
            Assert.Equal(1, moved.X);
            Assert.Equal(-1, moved.Y);
            Assert.Equal((i % 2 == 0 ? w : h) * scale, width + 2 * dx, 6);
            Assert.Equal((i % 2 == 0 ? h : w) * scale, height + 2 * dy, 6);
            frame = frame.Rotate();
        }
        Assert.Equal(new ArtworkFrame(w, h, Zoom: 2.4), frame);
    }

    [Fact]
    public void FitKeepsAllPixelsAndFillUsesTheActualSlotDimensions()
    {
        var full = new ArtworkFrame(1600, 800, Fill: false);
        Assert.Equal((0u, 0u, 1600u, 800u), full.Crop(DeviceResourceRole.Device));
        var fill = full with { Fill = true };
        Assert.Equal((350u, 0u, 900u, 800u), fill.Crop(DeviceResourceRole.Case));
        Assert.Equal((0u, 0u, 900u, 800u), fill.Move(900, 0, 72, 64).Crop(DeviceResourceRole.RightBud));
        Assert.Equal((700u, 0u, 900u, 800u), fill.Move(-900, 0, 72, 64).Crop(DeviceResourceRole.LeftBud));
        Assert.Equal((320d, 347d), ArtworkFrame.Viewport(Night));
    }

    [Fact]
    public async Task UniversalThemeWorksOfflineAndYieldsToSpecificPopups()
    {
        using var provider = Create();
        var source = await PhotoAsync(80, 40);
        Assert.Null(ArtworkSelection.ForDevice(provider, Unknown, Popup));
        await provider.EditCustomAsync(DeviceResourceKey.SharedPopup, Popup, source,
            (_, frame) => Task.FromResult<ArtworkFrame?>(frame with { ShowIcon = true, ShowBattery = false, Zoom = 1.5 }), Ct);
        var selected = ArtworkSelection.ForDevice(provider, Unknown, Popup)!;
        Assert.True(selected.FromSharedPopup);
        Assert.Equal(selected with { FromDefaultVariant = true }, ArtworkSelection.ForDevice(provider, Unknown, Night));
        Assert.Null(ArtworkSelection.ForDevice(provider, Unknown, DeviceResourceRole.Device));
        Assert.Equal(new ArtworkFrame(80, 40, ShowIcon: true, ShowBattery: false, Zoom: 1.5), ArtworkFrame.Read(selected.Path));
        await provider.SetCustomAsync(Unknown, Popup, source, Ct);
        Assert.False(ArtworkSelection.ForDevice(provider, Unknown, Popup)!.FromSharedPopup);
        Assert.False(ArtworkSelection.ForDevice(provider, Unknown, Night)!.FromSharedPopup);
        provider.ClearCustom(Unknown, Popup);
        Assert.Equal(selected, ArtworkSelection.ForDevice(provider, Unknown, Popup));
        provider.ClearCustom(DeviceResourceKey.SharedPopup, Popup);
        Assert.Null(ArtworkSelection.ForDevice(provider, Unknown, Popup));
    }

    [Fact]
    public async Task NightOnlyOverrideLeavesSharedDayPopupAvailable()
    {
        using var provider = Create();
        var source = await PhotoAsync(80, 40);
        Assert.False(DeviceResourceKey.SharedPopup.CanDownload);
        await provider.SetCustomAsync(DeviceResourceKey.SharedPopup, Popup, source, Ct);
        await provider.SetCustomAsync(Unknown, Night, source, Ct);
        Assert.True(ArtworkSelection.ForDevice(provider, Unknown, Popup)!.FromSharedPopup);
        Assert.False(ArtworkSelection.ForDevice(provider, Unknown, Night)!.FromSharedPopup);
    }

    [Fact]
    public async Task UniversalThemeNeverReplacesAnOfficialDayAnimationAtNight()
    {
        using var provider = Create();
        var source = await PhotoAsync(64, 32);
        var folder = Directory.CreateDirectory(Path.Combine(provider.OfficialRoot, "demo")).FullName;
        File.Copy(source, Path.Combine(folder, "official.png"));
        await File.WriteAllTextAsync(Path.Combine(folder, "manifest.json"),
            """{"models":[{"modelId":"demo","resources":{"popupAnimation":"official.png"}}]}""", Ct);
        await provider.SetCustomAsync(DeviceResourceKey.SharedPopup, Popup, source, Ct);
        var key = new DeviceResourceKey("demo", null, null);
        Assert.Equal(DeviceResourceOrigin.Official, ArtworkSelection.ForDevice(provider, key, Popup)!.Origin);
        Assert.Null(ArtworkSelection.ForDevice(provider, key, Night)); // DeviceViewModel uses the day popup
        Assert.True(ArtworkSelection.ForDevice(provider, Unknown, Popup)!.FromSharedPopup);
    }

    [Fact]
    public async Task CancelAndInvalidCropPreserveTheCurrentSelection()
    {
        using var provider = Create();
        var source = await PhotoAsync(100, 40);
        await provider.SetCustomAsync(Unknown, Popup, source, Ct);
        var old = provider.Resolve(Unknown, Popup);
        string? preview = null;
        Assert.False(await provider.EditCustomAsync(Unknown, Popup, source, (path, _) =>
        {
            preview = path;
            Assert.True(File.Exists(path));
            Assert.Equal(old, provider.Resolve(Unknown, Popup));
            return Task.FromResult<ArtworkFrame?>(null);
        }, Ct));
        Assert.False(File.Exists(preview));
        await Assert.ThrowsAsync<InvalidDataException>(() => provider.EditCustomAsync(Unknown, Popup, source,
            (_, f) => Task.FromResult<ArtworkFrame?>(f with { Zoom = double.NaN }), Ct));
        using var switchDevice = CancellationTokenSource.CreateLinkedTokenSource(Ct);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => provider.EditCustomAsync(Unknown, Popup, source,
            (_, f) => { switchDevice.Cancel(); return Task.FromResult<ArtworkFrame?>(f); }, switchDevice.Token));
        Assert.Equal(old, provider.Resolve(Unknown, Popup));
        Assert.Single(Directory.EnumerateDirectories(provider.CustomFolder(Unknown)));
    }

    [Fact]
    public async Task LargePhotoIsReducedAndRotatedHomeCropKeepsAlphaAndOriginal()
    {
        using var provider = Create();
        string source = await PhotoAsync(4096, 1024);
        var bytes = await File.ReadAllBytesAsync(source, Ct);
        await provider.EditCustomAsync(Unknown, DeviceResourceRole.Device, source, (_, frame) =>
        {
            Assert.Equal(new ArtworkFrame(3072, 768, false), frame);
            return Task.FromResult<ArtworkFrame?>(frame.Rotate() with { Fill = true, Zoom = 2, Y = 1 });
        }, Ct);
        var file = provider.Resolve(Unknown, DeviceResourceRole.Device)!;
        using var input = File.OpenRead(file.Path).AsRandomAccessStream();
        var decoder = await BitmapDecoder.CreateAsync(input).AsTask(Ct);
        Assert.Equal(384u, decoder.PixelWidth);
        Assert.Equal(288u, decoder.PixelHeight);
        var pixels = await decoder.GetPixelDataAsync().AsTask(Ct);
        Assert.Equal(128, pixels.DetachPixelData()[3]);
        Assert.Equal(bytes, await File.ReadAllBytesAsync(source, Ct));
        Assert.Null(ArtworkFrame.Read(file.Path));
    }

    [Fact]
    public void PopupAndHomePickersIncludeMotionAndCameraPhotos()
    {
        foreach (var role in new[] { Popup, Night, DeviceResourceRole.DeviceAnimation, DeviceResourceRole.DeviceAnimationDark })
        {
            var choices = CustomArtworkImport.PickerExtensions(role).ToArray();
            foreach (var ext in new[] { ".gif", ".webp", ".mp4", ".m4v", ".mov", ".webm", ".heic", ".heif", ".json" })
                Assert.Contains(ext, choices);
            Assert.Equal(ArtworkFrame.IsPopup(role), choices.Contains(".zip"));
        }
        Assert.DoesNotContain(".mp4", CustomArtworkImport.PickerExtensions(DeviceResourceRole.Case));
    }

    [Fact]
    public async Task GifFramingUsesTheWholeCanvasEvenWhenTheFirstFrameIsSmaller()
    {
        using var provider = Create();
        var source = Path.Combine(_root, "patch.gif");
        byte[] bytes = Convert.FromBase64String("R0lGODlhAQABAIAAAAAAAP///ywAAAAAAQABAAACAUwAOw==");
        bytes[6] = 48;
        bytes[8] = 32;
        await File.WriteAllBytesAsync(source, bytes, Ct);
        await provider.EditCustomAsync(Unknown, Popup, source, (_, frame) =>
        {
            Assert.Equal((48, 32), (frame.Width, frame.Height));
            return Task.FromResult<ArtworkFrame?>(frame);
        }, Ct);
    }

    [Fact]
    public async Task AnimatedFilesRemainUnchangedWhenFramed()
    {
        using var provider = Create();
        var source = Path.Combine(_root, "animation.gif");
        byte[] bytes = Convert.FromBase64String("R0lGODlhAQABAIAAAAAAAP///ywAAAAAAQABAAACAUwAOw==");
        await File.WriteAllBytesAsync(source, bytes, Ct);
        await provider.EditCustomAsync(Unknown, Popup, source, (_, frame) =>
            Task.FromResult<ArtworkFrame?>(frame with { Zoom = 2, ShowTitle = false }), Ct);
        var file = provider.Resolve(Unknown, Popup)!;
        Assert.Equal(bytes, await File.ReadAllBytesAsync(file.Path, Ct));
        Assert.False(ArtworkFrame.Read(file.Path)!.ShowTitle);
        await File.WriteAllTextAsync(Path.Combine(Path.GetDirectoryName(file.Path)!, "frame.json"), "{", Ct);
        Assert.Null(ArtworkFrame.Read(file.Path));
    }

    private async Task<string> PhotoAsync(int width, int height)
    {
        string file = Path.Combine(_root, "camera.png");
        using var output = File.Create(file).AsRandomAccessStream();
        var encoder = await BitmapEncoder.CreateAsync(BitmapEncoder.PngEncoderId, output).AsTask(Ct);
        var pixels = new byte[width * height * 4];
        for (int i = 0; i < pixels.Length; i += 4)
        {
            pixels[i + 2] = 170;
            pixels[i + 3] = (i / 4 % width) < width / 2 ? (byte)128 : (byte)255;
        }
        encoder.SetPixelData(BitmapPixelFormat.Bgra8, BitmapAlphaMode.Straight, (uint)width, (uint)height, 96, 96, pixels);
        await encoder.FlushAsync().AsTask(Ct);
        return file;
    }

    public void Dispose() => Directory.Delete(_root, true);
}
