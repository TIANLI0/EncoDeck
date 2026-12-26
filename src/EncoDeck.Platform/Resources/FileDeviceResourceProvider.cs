// SPDX-License-Identifier: GPL-3.0-only
using System.Text.Json;
using System.Text.Json.Serialization;
using EncoDeck.Core.Resources;
using Microsoft.Extensions.Logging;

namespace EncoDeck.Platform.Resources;

/// <summary>Manifest of a resource pack (<c>pack.json</c>) or of one downloaded official resource set (<c>manifest.json</c>).</summary>
public sealed record ResourcePackManifest
{
    public int Schema { get; init; } = 1;
    public string? Name { get; init; }
    /// <summary>Resource source, e.g. "encoapi" or "custom".</summary>
    public string? Source { get; init; }
    public List<ResourcePackModel> Models { get; init; } = [];
    public DateTimeOffset? UpdatedAt { get; init; }
    public bool RepresentativeArtwork { get; init; }
}

public sealed record ResourcePackModel
{
    /// <summary>6-digit hex product id, e.g. "06EC10".</summary>
    public string? ProductId { get; init; }
    /// <summary>Model id, or <see cref="AnyModel"/> for generic art used when nothing more specific exists.</summary>
    public string? ModelId { get; init; }
    /// <summary>Distinguishes devices sharing a family profile.</summary>
    public string? ResourceIdentity { get; init; }
    public int? ColorId { get; init; }
    /// <summary>Role name (device, case, leftBud, rightBud, popupAnimation) → path relative to the pack folder.</summary>
    public Dictionary<string, string> Resources { get; init; } = new(StringComparer.OrdinalIgnoreCase);

    public const string AnyModel = "*";
}

[JsonSourceGenerationOptions(WriteIndented = true, PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase, ReadCommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true)]
[JsonSerializable(typeof(ResourcePackManifest))]
public sealed partial class ResourcePackJsonContext : JsonSerializerContext;

/// <summary>
/// Resolves user-selected files first, followed by downloaded and existing local caches.
/// File changes invalidate the cache automatically.
/// </summary>
public sealed class FileDeviceResourceProvider : IDeviceResourceProvider, IDisposable
{
    private readonly string _userRoot;
    private readonly string _bundledPacksRoot;
    private readonly ILogger _logger;
    private readonly Lock _gate = new();
    private int _generation;
    private readonly Dictionary<(DeviceResourceKey, DeviceResourceRole), DeviceResourceFile?> _cache = [];
    private List<(string Folder, ResourcePackManifest Manifest, DeviceResourceOrigin Origin)>? _packs;
    private FileSystemWatcher? _watcher;
    private Timer? _debounce;

    public FileDeviceResourceProvider(string userResourceRoot, string bundledPacksRoot, ILogger<FileDeviceResourceProvider> logger)
    {
        _userRoot = userResourceRoot;
        _bundledPacksRoot = bundledPacksRoot;
        _logger = logger;
    }

    public string UserRoot => _userRoot;
    public string CustomRoot => Path.Combine(_userRoot, "custom");
    public string OfficialRoot => Path.Combine(_userRoot, "official");
    /// <summary>Legacy cache directory.</summary>
    public string OnlineRoot => Path.Combine(_userRoot, "online");
    public string DownloadRoot => Path.Combine(_userRoot, "downloads");
    public string PacksRoot => Path.Combine(_userRoot, "packs");

    public event EventHandler? Changed;

    public void StartWatching()
    {
        Directory.CreateDirectory(_userRoot);
        if (_watcher is not null) return;
        _watcher = new FileSystemWatcher(_userRoot) { IncludeSubdirectories = true, NotifyFilter = NotifyFilters.FileName | NotifyFilters.DirectoryName | NotifyFilters.LastWrite };
        _watcher.Changed += OnFileSystemChanged;
        _watcher.Created += OnFileSystemChanged;
        _watcher.Deleted += OnFileSystemChanged;
        _watcher.Renamed += OnFileSystemChanged;
        _watcher.EnableRaisingEvents = true;
    }

    private void OnFileSystemChanged(object sender, FileSystemEventArgs e)
    {
        lock (_gate)
        {
            _debounce ??= new Timer(_ => Invalidate(), null, Timeout.Infinite, Timeout.Infinite);
            _debounce.Change(TimeSpan.FromMilliseconds(600), Timeout.InfiniteTimeSpan);
        }
    }

    public void Invalidate()
    {
        lock (_gate)
        {
            _generation++;
            _cache.Clear();
            _packs = null;
        }
        Changed?.Invoke(this, EventArgs.Empty);
    }

    public DeviceResourceFile? Resolve(DeviceResourceKey key, DeviceResourceRole role)
    {
        while (true)
        {
            int generation;
            lock (_gate)
            {
                if (_cache.TryGetValue((key, role), out var cached)) return cached;
                generation = _generation;
            }
            var result = ResolveUncached(key, role);
            lock (_gate)
            {
                if (_generation == generation) return _cache[(key, role)] = result;
            }
        }
    }

    private DeviceResourceFile? ResolveUncached(DeviceResourceKey key, DeviceResourceRole role)
    {
        // A user's default also takes precedence over an online night variant.
        if (ResolveCustom(key, role) is { } custom) return custom;
        if (role is DeviceResourceRole.PopupAnimationDark or DeviceResourceRole.DeviceAnimationDark)
        {
            var primary = role == DeviceResourceRole.PopupAnimationDark ? DeviceResourceRole.PopupAnimation : DeviceResourceRole.DeviceAnimation;
            if (ResolveCustom(key, primary, preferNight: true) is { } shared) return shared with { FromDefaultVariant = true };
        }
        if (key == DeviceResourceKey.SharedPopup) return null;

        // Downloaded resources and existing local packs. Prefer an exact colour within each source.
        var candidates = Packs()
            .Select(p => (p.Folder, p.Manifest, p.Origin, Model: BestModel(p.Manifest, key)))
            .Where(p => p.Model is not null)
            // Before the earbuds report their colour (not connected yet) any colour of the model will do.
            .Where(p => p.Origin != DeviceResourceOrigin.Downloaded || p.Model!.ColorId is null || key.ColorId is null || p.Model.ColorId == key.ColorId)
            .OrderBy(p => p.Origin)
            .ThenBy(p => p.Model!.ColorId is { } color ? color == key.ColorId ? 0 : 2 : 1);
        foreach (var (folder, manifest, origin, model) in candidates)
        {
            if (model is null || !model.Resources.TryGetValue(RoleName(role), out var relative)) continue;
            string path = Path.GetFullPath(Path.Combine(folder, relative));
            if (!path.StartsWith(Path.GetFullPath(folder).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) || !File.Exists(path)) continue;
            return new DeviceResourceFile(path, IDeviceResourceProvider.KindOf(path), origin, manifest.Name, manifest.RepresentativeArtwork);
        }

        // Generic entries in existing local packs are used only as a fallback.
        foreach (var (folder, manifest, origin) in Packs().OrderBy(p => p.Origin))
        {
            var model = manifest.Models.FirstOrDefault(m => m.ModelId == ResourcePackModel.AnyModel);
            if (model is null || !model.Resources.TryGetValue(RoleName(role), out var relative)) continue;
            string path = Path.GetFullPath(Path.Combine(folder, relative));
            if (!path.StartsWith(Path.GetFullPath(folder).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) || !File.Exists(path)) continue;
            return new DeviceResourceFile(path, IDeviceResourceProvider.KindOf(path), origin, manifest.Name);
        }
        return null;
    }

    /// <summary>Entry for the device: matched by product id or model id; exact colour first, then colourless, then any.</summary>
    internal static ResourcePackModel? BestModel(ResourcePackManifest manifest, DeviceResourceKey key)
    {
        var matching = manifest.Models.Where(m => m.ResourceIdentity is not null
            ? string.Equals(m.ResourceIdentity, key.CacheIdentity, StringComparison.Ordinal)
            : (
            (m.ProductId is not null && key.ProductId is not null && string.Equals(m.ProductId, key.ProductIdText, StringComparison.OrdinalIgnoreCase)) ||
            (m.ModelId is not null && string.Equals(m.ModelId, key.ModelId, StringComparison.OrdinalIgnoreCase)))).ToList();
        return matching.FirstOrDefault(m => m.ColorId is not null && m.ColorId == key.ColorId)
            ?? matching.FirstOrDefault(m => m.ColorId is null)
            ?? matching.FirstOrDefault();
    }

    private List<(string Folder, ResourcePackManifest Manifest, DeviceResourceOrigin Origin)> Packs()
    {
        lock (_gate)
        {
            if (_packs is not null) return _packs;
        }
        var list = new List<(string, ResourcePackManifest, DeviceResourceOrigin)>();
        AddManifests(list, DownloadRoot, "manifest.json", DeviceResourceOrigin.Downloaded);
        AddManifests(list, OfficialRoot, "manifest.json", DeviceResourceOrigin.Official);
        AddManifests(list, OnlineRoot, "manifest.json", DeviceResourceOrigin.Official);
        AddManifests(list, PacksRoot, "pack.json", DeviceResourceOrigin.ImportedPack);
        AddManifests(list, _bundledPacksRoot, "pack.json", DeviceResourceOrigin.BundledPack);
        lock (_gate) _packs = list;
        return list;
    }

    private void AddManifests(List<(string, ResourcePackManifest, DeviceResourceOrigin)> list, string root, string fileName, DeviceResourceOrigin origin)
    {
        if (!Directory.Exists(root)) return;
        foreach (var manifestFile in Directory.EnumerateFiles(root, fileName, SearchOption.AllDirectories).OrderByDescending(File.GetLastWriteTimeUtc))
        {
            try
            {
                using var stream = File.OpenRead(manifestFile);
                var manifest = JsonSerializer.Deserialize(stream, ResourcePackJsonContext.Default.ResourcePackManifest);
                if (manifest is not null) list.Add((Path.GetDirectoryName(manifestFile)!, manifest, origin));
            }
            catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException)
            {
                _logger.LogWarning(ex, "Ignoring unreadable resource manifest {File}", manifestFile);
            }
        }
    }

    private string ModelFolder(DeviceResourceKey key) => Path.Combine(CustomRoot, SafeName(key.ModelId));

    // A single family profile can represent many different models (e.g. Redmi Buds).
    public string CustomFolder(DeviceResourceKey key) => key switch
    {
        { ModelId: "oppo-generic", ProductId: not null } => Path.Combine(ModelFolder(key), key.ProductIdText),
        { UsesOplusId: false, DeviceName: not null } => Path.Combine(ModelFolder(key), SafeName(key.CacheIdentity)),
        _ => ModelFolder(key),
    };

    private static string? CurrentFolder(string dir, string name)
    {
        string marker = Path.Combine(dir, name + ".current");
        if (!File.Exists(marker) || new FileInfo(marker).Length != 32) return null;
        return Guid.TryParseExact(File.ReadAllText(marker), "N", out var id) ? Path.Combine(dir, $"{name}-{id:N}") : null;
    }

    private static IEnumerable<FileInfo> RoleFiles(string dir, string name) => !Directory.Exists(dir) ? [] :
        new DirectoryInfo(dir).EnumerateFiles(name + ".*").Where(f =>
            string.Equals(Path.GetFileNameWithoutExtension(f.Name), name, StringComparison.OrdinalIgnoreCase)
            && IDeviceResourceProvider.SupportedExtensions.Contains(f.Extension));

    private DeviceResourceFile? ResolveCustom(DeviceResourceKey key, DeviceResourceRole role, bool preferNight = false)
    {
        string name = RoleName(role);
        try
        {
            lock (_gate)
            {
                string dir = CustomFolder(key);
                var folder = CurrentFolder(dir, name);
                FileInfo? file = folder is not null && preferNight ? RoleFiles(Path.Combine(folder, "night"), "media").FirstOrDefault() : null;
                if (folder is not null) file ??= RoleFiles(folder, "media").FirstOrDefault();
                string? label = folder is not null && file is not null && new FileInfo(Path.Combine(folder, "name.txt")) is { Exists: true, Length: <= 1024 } source
                    ? File.ReadAllText(source.FullName) : null;
                // Legacy files at the model root may be shared by several family members.
                if (file is null && !File.Exists(Path.Combine(dir, name + ".ignore-legacy")))
                    file = RoleFiles(ModelFolder(key), name).MaxBy(f => f.LastWriteTimeUtc);
                return file is null ? null : new DeviceResourceFile(file.FullName, IDeviceResourceProvider.KindOf(file.Name), DeviceResourceOrigin.Custom, label ?? file.Name);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _logger.LogDebug("Custom artwork could not be read for {Role} ({Reason})", role, ex.GetType().Name);
            return null;
        }
    }

    public Task SetCustomAsync(DeviceResourceKey key, DeviceResourceRole role, string sourceFile, CancellationToken cancellationToken = default) =>
        SaveCustomAsync(key, role, sourceFile, null, cancellationToken);

    /// <summary>Preview the staged copy on the caller's context. Returning null leaves the current choice intact.</summary>
    public Task<bool> EditCustomAsync(DeviceResourceKey key, DeviceResourceRole role, string sourceFile,
        Func<string, ArtworkFrame, Task<ArtworkFrame?>> edit, CancellationToken cancellationToken = default) =>
        SaveCustomAsync(key, role, sourceFile, edit, cancellationToken);

    private async Task<bool> SaveCustomAsync(DeviceResourceKey key, DeviceResourceRole role, string sourceFile,
        Func<string, ArtworkFrame, Task<ArtworkFrame?>>? edit, CancellationToken cancellationToken)
    {
        string dir = CustomFolder(key);
        string name = RoleName(role);
        string id = Guid.NewGuid().ToString("N");
        string folder = Path.Combine(dir, $"{name}-{id}");
        string marker = Path.Combine(dir, name + ".current");
        string temporary = folder + ".tmp";
        string? previous = null;
        try
        {
            // Decode off the UI thread. The new path also prevents stale WinUI image/animation caches
            // when the user replaces a file with another of the very same format.
            var size = await Task.Run(() => CustomArtworkImport.PrepareAsync(sourceFile, role, folder, cancellationToken, edit is not null), cancellationToken)
                .ConfigureAwait(edit is not null);
            if (edit is not null)
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (size is null) throw new InvalidDataException("Missing preview dimensions.");
                bool popup = ArtworkFrame.IsPopup(role);
                string photo = Path.Combine(folder, "preview.png");
                string media = File.Exists(photo) ? photo : RoleFiles(folder, "media").Single().FullName;
                var choice = await edit(media, size with { Fill = popup });
                if (choice is null)
                {
                    Retire(folder);
                    return false;
                }
                cancellationToken.ThrowIfCancellationRequested();
                if (!choice.Valid || choice.Width != size.Width || choice.Height != size.Height)
                    throw new InvalidDataException("Invalid crop.");
                if (popup) await choice.WriteAsync(folder, cancellationToken).ConfigureAwait(false);
                else if (media == photo)
                    await Task.Run(() => CustomArtworkImport.CropPhotoAsync(media, role, choice, cancellationToken), cancellationToken).ConfigureAwait(false);
            }
            var existing = ResolveCustom(key, role);
            string label = existing is not null && existing.Path == sourceFile && existing.PackName is not null
                ? existing.PackName : Path.GetFileName(sourceFile);
            await File.WriteAllTextAsync(Path.Combine(folder, "name.txt"), label, cancellationToken).ConfigureAwait(false);
            await File.WriteAllTextAsync(temporary, id, cancellationToken).ConfigureAwait(false);
            lock (_gate)
            {
                cancellationToken.ThrowIfCancellationRequested();
                previous = CurrentFolder(dir, name);
                File.Move(temporary, marker, overwrite: true);
            }
        }
        catch
        {
            Retire(folder);
            if (File.Exists(temporary)) File.Delete(temporary);
            throw;
        }
        Invalidate();
        Retire(previous);
        return true;
    }

    public void ClearCustom(DeviceResourceKey key, DeviceResourceRole role) => ClearCustom(key, [role]);

    public void ClearCustom(DeviceResourceKey key, IEnumerable<DeviceResourceRole> roles)
    {
        try
        {
            foreach (var role in roles)
            {
                string dir = CustomFolder(key);
                string name = RoleName(role);
                string? previous;
                lock (_gate)
                {
                    previous = CurrentFolder(dir, name);
                    string legacy = ModelFolder(key);
                    if (dir == legacy)
                    {
                        foreach (var file in RoleFiles(legacy, name)) file.Delete();
                    }
                    else if (RoleFiles(legacy, name).Any())
                    {
                        Directory.CreateDirectory(dir);
                        File.WriteAllText(Path.Combine(dir, name + ".ignore-legacy"), string.Empty);
                    }
                    if (previous is not null) File.Delete(Path.Combine(dir, name + ".current"));
                }
                Retire(previous);
            }
        }
        finally { Invalidate(); }
    }

    private void Retire(string? folder)
    {
        if (folder is null || !Directory.Exists(folder)) return;
        try { Directory.Delete(folder, recursive: true); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // A visible popup may still have the old video open. It is no longer referenced.
            _logger.LogDebug(ex, "Old artwork is still in use");
        }
    }

    public static string RoleName(DeviceResourceRole role) => role switch
    {
        DeviceResourceRole.Device => "device",
        DeviceResourceRole.Case => "case",
        DeviceResourceRole.LeftBud => "leftBud",
        DeviceResourceRole.RightBud => "rightBud",
        DeviceResourceRole.PopupAnimationDark => "popupAnimationDark",
        DeviceResourceRole.DeviceModel => "deviceModel",
        DeviceResourceRole.DeviceAnimation => "deviceAnimation",
        DeviceResourceRole.DeviceAnimationDark => "deviceAnimationDark",
        DeviceResourceRole.PopupAnimation => "popupAnimation",
        _ => throw new ArgumentOutOfRangeException(nameof(role)),
    };

    private static string SafeName(string name)
    {
        string safe = string.Concat(name.Select(c => Path.GetInvalidFileNameChars().Contains(c) ? '_' : c)).TrimEnd(' ', '.');
        return safe.Length > 0 ? safe : throw new ArgumentException("Missing artwork identity.", nameof(name));
    }

    public void Dispose()
    {
        _watcher?.Dispose();
        _debounce?.Dispose();
    }
}
