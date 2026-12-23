// SPDX-License-Identifier: GPL-3.0-only
using System.IO.Compression;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Text.Json.Nodes;
using EncoDeck.Core.Resources;
using EncoDeck.Platform.Media;
using Windows.Graphics.Imaging;
using Windows.Storage.Streams;

namespace EncoDeck.Platform.Resources;

/// <summary>Stages just the files needed to display one local artwork choice.</summary>
public static class CustomArtworkImport
{
    private static readonly string[] Images = [".png", ".jpg", ".jpeg", ".bmp", ".gif", ".webp"];
    private static readonly string[] Motion = [.. Images, ".mp4", ".m4v", ".mov", ".webm", ".json"];
    private static readonly string[] Popup = [.. Motion, ".zip"];

    public static IReadOnlyList<string> Extensions(DeviceResourceRole role) => role switch
    {
        DeviceResourceRole.PopupAnimation or DeviceResourceRole.PopupAnimationDark => Popup,
        DeviceResourceRole.DeviceAnimation or DeviceResourceRole.DeviceAnimationDark => Motion,
        DeviceResourceRole.DeviceModel => [".webp"],
        _ => Images,
    };

    internal static async Task PrepareAsync(string source, DeviceResourceRole role, string folder, CancellationToken ct)
    {
        string ext = Path.GetExtension(source).ToLowerInvariant();
        if (!Extensions(role).Contains(ext)) throw new NotSupportedException("Unsupported artwork type.");
        source = Path.GetFullPath(source);
        using var input = File.OpenRead(source);
        if (input.Length is 0 or > EncoApiResourceClient.MaxArchive) throw new InvalidDataException("Invalid file size.");
        Directory.CreateDirectory(folder);
        try
        {
            if (ext == ".zip")
            {
                using var archive = new ZipArchive(input, ZipArchiveMode.Read);
                EncoApiResourceClient.ValidateArchive(archive);
                var configs = archive.Entries.Where(e => e.Name.Equals("config.json", StringComparison.OrdinalIgnoreCase)
                    && !e.FullName.StartsWith("__MACOSX/", StringComparison.Ordinal)).ToArray();
                if (configs.Length != 1 || configs[0].Length > 1024 * 1024) throw new InvalidDataException("Expected one popup configuration.");
                string prefix = configs[0].FullName[..^configs[0].Name.Length];
                using var config = configs[0].Open();
                await PreparePackAsync(ParseObject(config), role, folder, name => archive.GetEntry(prefix + name)?.Open(), ct);
                return;
            }
            if (ext == ".json" && role is DeviceResourceRole.PopupAnimation or DeviceResourceRole.PopupAnimationDark)
            {
                var config = ParseObject(input);
                if (config["discoveryStates"] is not null)
                {
                    if (input.Length > 1024 * 1024) throw new InvalidDataException("Popup configuration too large.");
                    string root = Path.GetDirectoryName(source)!;
                    await PreparePackAsync(config, role, folder, name =>
                    {
                        string path = EncoApiResourceClient.Within(root, name);
                        return File.Exists(path) ? File.OpenRead(path) : null;
                    }, ct);
                    return;
                }
                input.Position = 0;
            }
            await SaveAsync(input, Path.Combine(folder, "media" + ext), ct);
        }
        catch (Exception ex) when (ex is JsonException or COMException or SharpGen.Runtime.SharpGenException
            or ArgumentException or InvalidOperationException or OverflowException or FormatException)
        {
            throw new InvalidDataException("Cannot decode artwork.", ex);
        }
    }

    private static JsonObject ParseObject(Stream stream) =>
        JsonNode.Parse(stream, documentOptions: new() { AllowTrailingCommas = true, CommentHandling = JsonCommentHandling.Skip })
            as JsonObject ?? throw new InvalidDataException("Expected an object.");

    // HeyMelody resolves {NIGHT} in resource paths. Prefer the reconnect state, just like PopupTimeline.
    // Never extract arbitrary zip entries or persist paths from the pack as filesystem destinations.
    private static async Task PreparePackAsync(JsonObject config, DeviceResourceRole role, string folder,
        Func<string, Stream?> open, CancellationToken ct)
    {
        var states = config["discoveryStates"] as JsonObject;
        string stateName = states?["backConnectedState"] is JsonObject ? "backConnectedState" : "connectedState";
        if (states?[stateName] is not JsonObject state) throw new InvalidDataException("No connection state.");
        static string? PathOf(JsonObject obj, string field) => obj[field]?["path"]?.GetValue<string>();
        string media = PathOf(config, "videoRes") ?? PathOf(config, "strangeRes") ?? PathOf(state, "fgAnimRes")
            ?? PathOf(state, "imageRes") ?? PathOf(state, "budsImageRes") ?? throw new InvalidDataException("No popup media.");
        string[] layers = ["budsImageRes", "boxImageRes", "fgAnimRes"];
        bool separateNight = false;
        bool dark = role == DeviceResourceRole.PopupAnimationDark;
        await StageVariantAsync(folder, dark);
        if (!dark && separateNight) await StageVariantAsync(Path.Combine(folder, "night"), true);

        async Task StageVariantAsync(string target, bool night)
        {
            Directory.CreateDirectory(target);
            var local = (JsonObject)config.DeepClone();
            var selected = local["discoveryStates"]![stateName]!.AsObject();
            string primary = media;
            string? mainFile = await CopyResourceAsync(primary, "media", Motion);
            if (mainFile is null && primary == PathOf(state, "fgAnimRes") && PathOf(state, "budsImageRes") is { } buds)
            {
                primary = buds;
                mainFile = await CopyResourceAsync(primary, "media", Images);
            }
            if (mainFile is null) throw new InvalidDataException("Missing popup media.");
            bool video = IDeviceResourceProvider.KindOf(mainFile) == DeviceResourceKind.Video;
            if (!video && primary != PathOf(state, "budsImageRes")) return;
            foreach (string field in layers)
            {
                if (PathOf(state, field) is not { Length: > 0 } path) continue;
                // Some packs reference an absent optional foreground. Let the existing layout
                // show the earbuds and case instead of leaving an empty foreground layer.
                var file = primary == path ? mainFile : await CopyResourceAsync(path, field, Images);
                if (file is null) selected.Remove(field);
                else selected[field]!["path"] = file;
            }
            if (video)
            {
                local["videoRes"] ??= new JsonObject();
                local["videoRes"]!["path"] = mainFile;
            }
            string json = local.ToJsonString();
            if (PopupTimeline.Parse(json) is null || PopupLayout.Parse(json) is null) throw new InvalidDataException("Invalid popup layout.");
            await File.WriteAllTextAsync(Path.Combine(target, "config.json"), json, ct);

            async Task<string?> CopyResourceAsync(string path, string name, string[] allowed)
            {
                string extension = Path.GetExtension(path).ToLowerInvariant();
                if (!allowed.Contains(extension)) throw new InvalidDataException("Invalid resource type.");
                string dayPath = path.Replace("{NIGHT}", "");
                string nightPath = path.Replace("{NIGHT}", "-night");
                using var day = open(dayPath);
                using var other = dayPath == nightPath ? null : open(nightPath);
                separateNight |= day is not null && other is not null;
                var input = night ? other ?? day : day ?? other;
                if (input is null) return null;
                string file = name + extension;
                await SaveAsync(input, Path.Combine(target, file), ct);
                return file;
            }
        }
    }

    private static async Task SaveAsync(Stream source, string destination, CancellationToken ct)
    {
        await using (var output = new FileStream(destination, FileMode.CreateNew, FileAccess.Write, FileShare.None))
        {
            var buffer = new byte[81920];
            int read;
            while ((read = await source.ReadAsync(buffer, ct)) != 0)
            {
                if (output.Length + read > EncoApiResourceClient.MaxArchive) throw new InvalidDataException("Artwork too large.");
                await output.WriteAsync(buffer.AsMemory(0, read), ct);
            }
            if (output.Length == 0) throw new InvalidDataException("Empty artwork.");
        }
        ct.ThrowIfCancellationRequested();
        switch (IDeviceResourceProvider.KindOf(destination))
        {
            case DeviceResourceKind.Video:
                using (var reader = SilentVideoReader.Open(destination, maxHeight: 480))
                {
                    CheckDimensions(reader.Width, reader.Height);
                    if (!reader.ReadFrame(new byte[reader.FrameBytes], out _)) throw new InvalidDataException("No video frames.");
                }
                break;
            case DeviceResourceKind.Lottie:
                using (var input = File.OpenRead(destination))
                {
                    var animation = ParseObject(input);
                    if (animation["layers"] is not JsonArray { Count: > 0 } || animation["fr"]?.GetValue<double>() is not > 0
                        || !(animation["op"]?.GetValue<double>() > animation["ip"]?.GetValue<double>()))
                        throw new InvalidDataException("Not a Lottie animation.");
                    CheckDimensions(animation["w"]?.GetValue<int>() ?? 0, animation["h"]?.GetValue<int>() ?? 0);
                    if (animation["assets"] is JsonArray assets && assets.Any(a => a?["p"]?.GetValue<string>() is { } p
                        && !p.StartsWith("data:image/", StringComparison.OrdinalIgnoreCase)))
                        throw new InvalidDataException("Lottie images must be embedded.");
                }
                break;
            default:
                var bytes = await File.ReadAllBytesAsync(destination, ct);
                if (destination.EndsWith(".webp", StringComparison.Ordinal) && AnimatedWebp.TryParse(bytes) is { } animationWebp)
                {
                    CheckDimensions(animationWebp.CanvasWidth, animationWebp.CanvasHeight);
                    bytes = animationWebp.ToStillWebp(0);
                }
                using (IRandomAccessStream stream = new MemoryStream(bytes).AsRandomAccessStream())
                {
                    var decoder = await BitmapDecoder.CreateAsync(stream).AsTask(ct);
                    var codec = decoder.DecoderInformation.CodecId;
                    bool matches = Path.GetExtension(destination) switch
                    {
                        ".png" => codec == BitmapDecoder.PngDecoderId,
                        ".jpg" or ".jpeg" => codec == BitmapDecoder.JpegDecoderId,
                        ".gif" => codec == BitmapDecoder.GifDecoderId,
                        ".bmp" => codec == BitmapDecoder.BmpDecoderId,
                        ".webp" => bytes.Length >= 12 && bytes.AsSpan(8, 4).SequenceEqual("WEBP"u8),
                        _ => false,
                    };
                    if (!matches) throw new InvalidDataException("The image type does not match its extension.");
                    CheckDimensions((int)decoder.PixelWidth, (int)decoder.PixelHeight);
                    using var frame = await decoder.GetSoftwareBitmapAsync().AsTask(ct);
                }
                break;
        }
    }

    private static void CheckDimensions(int width, int height)
    {
        if (width <= 0 || height <= 0 || (long)width * height > 16_777_216)
            throw new InvalidDataException("Invalid artwork dimensions.");
    }
}
