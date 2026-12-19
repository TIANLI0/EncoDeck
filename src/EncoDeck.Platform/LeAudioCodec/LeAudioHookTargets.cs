// SPDX-License-Identifier: GPL-3.0-only
using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Reflection.PortableExecutable;
using System.Runtime.InteropServices;

namespace EncoDeck.Platform.LeAudioCodec;

/// <summary>A function the hook patches: its offset in the module and the whole instructions it moves to its trampoline.</summary>
public sealed record LeAudioHookTarget(string Name, int Rva, byte[] Prologue);

/// <summary>Why <see cref="LeAudioHookTargets.ResolveAsync"/> found nothing to hook.</summary>
public enum LeAudioHookResolveError
{
    None,
    /// <summary>Microsoft's public symbols for this build could not be downloaded (offline, proxy, not published yet).</summary>
    SymbolsUnavailable,
    /// <summary>This build has no such functions, or they start with code the hook cannot move safely.</summary>
    Unsupported,
}

/// <summary>
/// Finds the functions the hook patches in whatever build of Microsoft.Bluetooth.Audio.dll is installed: the
/// DLL's public symbols (Microsoft's symbol server, cached) name them, and their first instructions must be ones the
/// trampoline can run elsewhere. Nothing is tied to a Windows version; a build that renamed or rewrote them is
/// reported unsupported.
/// </summary>
public static partial class LeAudioHookTargets
{
    /// <summary>The functions, in the order the hook DLL expects them (Hook0, Hook1, Hook2).</summary>
    public static readonly string[] Functions =
    [
        "Microsoft::Bluetooth::Profiles::Bap::UnicastClient::LC3ClientCodec::GetPreferredConfigurationFromCapabilities",
        "Microsoft::Bluetooth::Profiles::Bap::UnicastClient::LC3ClientCodec::FindQosSettings",
        "Microsoft::Bluetooth::Profiles::Cap::Initiator::Details::CapAcceptorSetEndpointImpl::StreamingAudioContextChanged",
        "Microsoft::Bluetooth::Profiles::Bap::UnicastClient::Details::AscsDeviceServiceImpl::ConfigQos",
    ];
    internal const int RequiredFunctionCount = 2;
    // This callback's private ABI is verified only for the implementation that reads a DWORD from its third argument.
    private const int ContextReadOffset = 0xCA;

    /// <summary>The patch is an absolute jump of 14 bytes; at most this many bytes of prologue are moved.</summary>
    internal const int JumpSize = 14;
    internal const int MaxPrologue = 24;

    private const string SymbolServer = "https://msdl.microsoft.com/download/symbols";
    private static readonly SemaphoreSlim DbgHelpGate = new(1, 1);
    private static readonly SemaphoreSlim DownloadGate = new(1, 1);

    /// <summary>
    /// A download only fails when no data arrives for this long, never for taking long: the symbol server can be as slow
    /// as 20 KB/s, ten minutes for the 12 MB.
    /// </summary>
    private static readonly TimeSpan StallTimeout = TimeSpan.FromSeconds(30);

    /// <summary>Stalls in a row (no new data in between) before the download gives up; the part fetched is kept.</summary>
    private const int MaxStalls = 4;

    /// <summary>
    /// Fetches <paramref name="url"/> to <paramref name="path"/> through a <c>.partial</c> file that is kept when the
    /// download stalls or the caller gives up, and resumed (HTTP range) on the next attempt, in this call or a later one.
    /// False when the server refuses it or it keeps stalling; throws only when cancelled.
    /// </summary>
    internal static async Task<bool> DownloadAsync(HttpClient http, string url, string path, TimeSpan stallTimeout, CancellationToken ct)
    {
        string partial = path + ".partial";
        int stalls = 0;
        while (true)
        {
            long have = File.Exists(partial) ? new FileInfo(partial).Length : 0;
            long start = have;
            using var stall = CancellationTokenSource.CreateLinkedTokenSource(ct);
            stall.CancelAfter(stallTimeout);
            try
            {
                using var request = new HttpRequestMessage(HttpMethod.Get, url);
                if (have > 0) request.Headers.Range = new RangeHeaderValue(have, null);
                using var response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, stall.Token).ConfigureAwait(false);
                if (response.StatusCode == HttpStatusCode.RequestedRangeNotSatisfiable)
                {
                    // The kept part is not a prefix of this file any more: start over.
                    File.Delete(partial);
                    if (++stalls >= MaxStalls) return false;
                    continue;
                }
                if (!response.IsSuccessStatusCode) return false;
                bool append = have > 0 && response.StatusCode == HttpStatusCode.PartialContent;
                if (!append) have = start = 0;
                long? total = append ? response.Content.Headers.ContentRange?.Length : response.Content.Headers.ContentLength;
                await using (var source = await response.Content.ReadAsStreamAsync(stall.Token).ConfigureAwait(false))
                await using (var file = new FileStream(partial, append ? FileMode.Append : FileMode.Create, FileAccess.Write, FileShare.None))
                {
                    var buffer = new byte[81920];
                    int read;
                    while ((read = await source.ReadAsync(buffer, stall.Token).ConfigureAwait(false)) > 0)
                    {
                        await file.WriteAsync(buffer.AsMemory(0, read), ct).ConfigureAwait(false);
                        have += read;
                        stall.CancelAfter(stallTimeout);
                    }
                }
                if (total is null || have == total)
                {
                    File.Move(partial, path, overwrite: true);
                    return true;
                }
                if (have > total)
                {
                    File.Delete(partial);
                    return false;
                }
                // The connection closed early: resume below.
            }
            catch (Exception ex) when (!ct.IsCancellationRequested && ex is OperationCanceledException or HttpRequestException or IOException)
            {
            }
            if (have > start) stalls = 0;
            if (++stalls >= MaxStalls) return false;
        }
    }

    public static async Task<(IReadOnlyList<LeAudioHookTarget>? Targets, LeAudioHookResolveError Error)> ResolveAsync(
        string dllPath, string cacheDirectory, CancellationToken ct = default)
    {
        byte[] image;
        CodeViewDebugDirectoryData codeView;
        try
        {
            image = await File.ReadAllBytesAsync(dllPath, ct).ConfigureAwait(false);
            using var pe = new PEReader(new MemoryStream(image));
            var entry = pe.ReadDebugDirectory().FirstOrDefault(e => e.Type == DebugDirectoryEntryType.CodeView);
            if (entry.DataSize == 0) return (null, LeAudioHookResolveError.Unsupported);
            codeView = pe.ReadCodeViewDebugDirectoryData(entry);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or BadImageFormatException)
        {
            return (null, LeAudioHookResolveError.Unsupported);
        }

        string pdbName = Path.GetFileName(codeView.Path);
        string key = codeView.Guid.ToString("N").ToUpperInvariant() + codeView.Age.ToString("X", CultureInfo.InvariantCulture);
        string pdbDirectory = Path.Combine(cacheDirectory, pdbName, key);
        string pdbPath = Path.Combine(pdbDirectory, pdbName);
        if (!File.Exists(pdbPath))
        {
            await DownloadGate.WaitAsync(ct).ConfigureAwait(false);
            try
            {
                // Another caller may have fetched it while this one waited.
                if (!File.Exists(pdbPath))
                {
                    Directory.CreateDirectory(pdbDirectory);
                    using var http = new HttpClient { Timeout = Timeout.InfiniteTimeSpan };
                    if (!await DownloadAsync(http, $"{SymbolServer}/{pdbName}/{key}/{pdbName}", pdbPath, StallTimeout, ct).ConfigureAwait(false))
                        return (null, LeAudioHookResolveError.SymbolsUnavailable);
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                return (null, LeAudioHookResolveError.SymbolsUnavailable);
            }
            finally
            {
                DownloadGate.Release();
            }
        }

        int?[]? rvas;
        await DbgHelpGate.WaitAsync(ct).ConfigureAwait(false);
        try { rvas = LookUp(dllPath, image.Length, pdbDirectory, Functions); }
        finally { DbgHelpGate.Release(); }
        if (rvas is null || rvas[..RequiredFunctionCount].Any(rva => rva is null)) return (null, LeAudioHookResolveError.Unsupported);

        var targets = new List<LeAudioHookTarget>();
        using (var pe = new PEReader(new MemoryStream(image)))
        {
            for (int i = 0; i < Functions.Length; i++)
            {
                if (rvas[i] is { } rva && pe.GetSectionData(rva) is { Length: >= MaxPrologue } block
                    && (i < RequiredFunctionCount || (i == 2 && IsKnownContextCallback(block)) || i >= 3)
                    && block.GetContent(0, MaxPrologue).ToArray() is { } code && PrologueLength(code) is { } length)
                    targets.Add(new LeAudioHookTarget(Functions[i], rva, code[..length]));
                else if (i < RequiredFunctionCount)
                    return (null, LeAudioHookResolveError.Unsupported);
            }
        }
        return (targets, LeAudioHookResolveError.None);
    }

    private static bool IsKnownContextCallback(PEMemoryBlock block)
    {
        // mov r8d,[rdi]; mov rax,[rcx]; mov rax,[rax+78h]
        ReadOnlySpan<byte> instructions = [0x44, 0x8B, 0x07, 0x48, 0x8B, 0x01, 0x48, 0x8B, 0x40, 0x78];
        return block.Length >= ContextReadOffset + instructions.Length
            && block.GetContent(ContextReadOffset, instructions.Length).AsSpan().SequenceEqual(instructions);
    }

    /// <summary>
    /// Length of the whole instructions that cover the 14-byte jump, or null when one of them cannot run from a
    /// trampoline (RIP-relative, a branch, or anything this small decoder does not know). Covers the usual x64 function
    /// prologues: register saves to the stack, push, sub/add rsp, mov/lea between registers.
    /// </summary>
    internal static int? PrologueLength(ReadOnlySpan<byte> code)
    {
        int at = 0;
        while (at < JumpSize)
        {
            if (InstructionLength(code[at..]) is not { } length || at + length > MaxPrologue) return null;
            at += length;
        }
        return at;
    }

    private static int? InstructionLength(ReadOnlySpan<byte> code)
    {
        int at = 0;
        if (code.Length > 0 && code[0] is >= 0x40 and <= 0x4F) at++; // REX
        if (at >= code.Length) return null;
        byte opcode = code[at++];
        switch (opcode)
        {
            case >= 0x50 and <= 0x57: // push r64
                return at;
            case 0x89 or 0x8B or 0x8D or 0x01 or 0x03 or 0x29 or 0x2B or 0x31 or 0x33 or 0x85: // mov / lea / add / sub / xor / test r, r/m
                return ModRm(code, at, immediate: 0);
            case 0x83: // group 1 r/m, imm8 (sub rsp, 28h)
                return ModRm(code, at, immediate: 1);
            case 0x81: // group 1 r/m, imm32
                return ModRm(code, at, immediate: 4);
            default:
                return null;
        }
    }

    private static int? ModRm(ReadOnlySpan<byte> code, int at, int immediate)
    {
        if (at >= code.Length) return null;
        byte modRm = code[at++];
        int mod = modRm >> 6, rm = modRm & 7;
        if (mod == 3) return at + immediate;
        if (mod == 0 && rm == 5) return null; // RIP-relative: would point elsewhere from the trampoline
        if (rm == 4)
        {
            if (at >= code.Length) return null;
            byte sib = code[at++];
            if (mod == 0 && (sib & 7) == 5) at += 4;
        }
        at += mod switch { 1 => 1, 2 => 4, _ => 0 };
        return at + immediate;
    }

    /// <summary>
    /// The functions' offsets from the module base, read from its public symbols with the system's DbgHelp; null for a
    /// name the symbols do not have, and null altogether when the module cannot be loaded.
    /// </summary>
    private static unsafe int?[]? LookUp(string dllPath, int size, string pdbDirectory, string[] names)
    {
        // Any unique value identifies the session when no process is attached.
        nint session = 0x4C48;
        const ulong Base = 0x10000000;
        SymSetOptions(SymOptUndName | SymOptFailCriticalErrors | SymOptNoPrompts | SymOptExactSymbols);
        if (!SymInitializeW(session, pdbDirectory, false)) return null;
        try
        {
            if (SymLoadModuleExW(session, 0, dllPath, null, Base, (uint)size, 0, 0) == 0) return null;
            const int MaxName = 512;
            int bufferSize = sizeof(SYMBOL_INFOW) + MaxName * sizeof(char);
            byte* buffer = stackalloc byte[bufferSize];
            var result = new int?[names.Length];
            for (int i = 0; i < names.Length; i++)
            {
                new Span<byte>(buffer, bufferSize).Clear();
                var info = (SYMBOL_INFOW*)buffer;
                info->SizeOfStruct = (uint)sizeof(SYMBOL_INFOW);
                info->MaxNameLen = MaxName;
                if (SymFromNameW(session, names[i], info)) result[i] = checked((int)(info->Address - Base));
            }
            return result;
        }
        finally
        {
            SymCleanup(session);
        }
    }

    private const uint SymOptUndName = 0x2;
    private const uint SymOptFailCriticalErrors = 0x200;
    private const uint SymOptExactSymbols = 0x400;
    private const uint SymOptNoPrompts = 0x80000;

    [StructLayout(LayoutKind.Sequential)]
    private struct SYMBOL_INFOW
    {
        public uint SizeOfStruct;
        public uint TypeIndex;
        public ulong Reserved0;
        public ulong Reserved1;
        public uint Index;
        public uint Size;
        public ulong ModBase;
        public uint Flags;
        public ulong Value;
        public ulong Address;
        public uint Register;
        public uint Scope;
        public uint Tag;
        public uint NameLen;
        public uint MaxNameLen;
        public char Name;
    }

    [LibraryImport("dbghelp.dll")]
    private static partial uint SymSetOptions(uint options);

    [LibraryImport("dbghelp.dll", EntryPoint = "SymInitializeW", SetLastError = true, StringMarshalling = StringMarshalling.Utf16)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool SymInitializeW(nint process, string? searchPath, [MarshalAs(UnmanagedType.Bool)] bool invadeProcess);

    [LibraryImport("dbghelp.dll", EntryPoint = "SymLoadModuleExW", SetLastError = true, StringMarshalling = StringMarshalling.Utf16)]
    private static partial ulong SymLoadModuleExW(nint process, nint file, string imageName, string? moduleName, ulong baseOfDll, uint dllSize, nint data, uint flags);

    [LibraryImport("dbghelp.dll", EntryPoint = "SymFromNameW", SetLastError = true, StringMarshalling = StringMarshalling.Utf16)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static unsafe partial bool SymFromNameW(nint process, string name, SYMBOL_INFOW* symbol);

    [LibraryImport("dbghelp.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool SymCleanup(nint process);
}
