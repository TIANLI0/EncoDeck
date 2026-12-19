// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.IO;
using System.Runtime.InteropServices;

namespace EncoDeck.Platform.LeAudioSync;

/// <summary>
/// Research (elevated): the Intel controller's LE feature mask, DDC id 0x0126. The driver's own start-up reads it,
/// ORs 0xC0 into byte 3 and writes it back; on the affected Solar A3 units the read-back can still show 0x3C, i.e.
/// those two feature bits are missing. Writing 0xFC is the driver's intended state and the first user-mode candidate
/// for the one-frame left/right offset (the firmware may then use a different LC3/ISO path).
///
/// The write goes through IOCTL_BTH_HCI_VENDOR_COMMAND, which needs administrator rights and SeLoadDriverPrivilege,
/// so it only runs in EncoDeck's elevated child. The original mask is kept in ProgramData so the change can be undone.
/// </summary>
public static class IntelLeAudioFeatureMask
{
    public const ushort DdcLeFeatureMask = 0x0126;
    public const byte FeatureBits = 0xC0;

    private const uint IoctlBthHciVendorCommand = 0x410050;
    private const uint TokenAdjustPrivileges = 0x20;
    private const uint TokenQuery = 0x8;
    private const uint SePrivilegeEnabled = 0x2;

    public static string StateDirectory => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "EncoDeck", "LeAudioSync");

    public static string OriginalPath => Path.Combine(StateDirectory, "mask-original.txt");
    public static string ResultPath => Path.Combine(StateDirectory, "mask-result.txt");

    /// <summary>The current 8-byte mask, or null with a reason.</summary>
    public static byte[]? Read(out string detail)
    {
        detail = "";
        try
        {
            var eventBytes = SendVendor(0xFC8C, [0x26, 0x01]);
            if (eventBytes.Length < 6 || eventBytes[0] != 0x0E)
            {
                detail = $"unexpected reply: {Convert.ToHexString(eventBytes)}";
                return null;
            }
            if (eventBytes[3] != 0x8C || eventBytes[4] != 0xFC)
            {
                detail = $"unexpected opcode: {Convert.ToHexString(eventBytes)}";
                return null;
            }
            if (eventBytes[5] != 0)
            {
                detail = $"controller status 0x{eventBytes[5]:X2}";
                return null;
            }
            int at = -1;
            for (int i = 6; i + 1 < eventBytes.Length; i++)
                if (eventBytes[i] == 0x26 && eventBytes[i + 1] == 0x01) { at = i + 2; break; }
            if (at < 0 || at + 8 > eventBytes.Length)
            {
                detail = $"mask not in reply: {Convert.ToHexString(eventBytes)}";
                return null;
            }
            return eventBytes.AsSpan(at, 8).ToArray();
        }
        catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            detail = ex.Message;
            return null;
        }
    }

    /// <summary>Reads, sets the driver's 0xC0 bits and writes the mask back; reads it back to verify.</summary>
    public static bool ApplyFix(out string detail)
    {
        detail = "";
        byte[]? before = Read(out detail);
        if (before is null) return false;
        SaveOriginal(before);
        byte[] after = (byte[])before.Clone();
        after[3] |= FeatureBits;
        if (!Write(after, out detail)) return false;
        byte[]? readBack = Read(out detail);
        if (readBack is null) return false;
        if (!readBack.AsSpan().SequenceEqual(after))
        {
            detail = $"readback {Convert.ToHexString(readBack)} != {Convert.ToHexString(after)}";
            return false;
        }
        detail = $"{Convert.ToHexString(before)} -> {Convert.ToHexString(readBack)}";
        return true;
    }

    /// <summary>Writes the original mask saved by the first apply.</summary>
    public static bool Restore(out string detail)
    {
        detail = "";
        if (!File.Exists(OriginalPath))
        {
            detail = "no saved original mask";
            return false;
        }
        byte[] original;
        try
        {
            original = Convert.FromHexString(File.ReadAllText(OriginalPath).Trim());
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or FormatException)
        {
            detail = $"cannot read {OriginalPath}: {ex.Message}";
            return false;
        }
        if (original.Length != 8)
        {
            detail = $"saved mask has {original.Length} bytes";
            return false;
        }
        if (!Write(original, out detail)) return false;
        byte[]? readBack = Read(out detail);
        if (readBack is null) return false;
        if (!readBack.AsSpan().SequenceEqual(original))
        {
            detail = $"readback {Convert.ToHexString(readBack)} != {Convert.ToHexString(original)}";
            return false;
        }
        detail = $"restored {Convert.ToHexString(readBack)}";
        return true;
    }

    /// <summary>Runs in the elevated child: apply or restore, then write a result file for the UI.</summary>
    public static bool RunElevated(string action)
    {
        bool ok;
        string detail;
        switch (action.ToLowerInvariant())
        {
            case "apply":
                ok = ApplyFix(out detail);
                break;
            case "restore":
                ok = Restore(out detail);
                break;
            default:
                ok = false;
                detail = $"unknown action '{action}'";
                break;
        }
        try
        {
            Directory.CreateDirectory(StateDirectory);
            File.WriteAllText(ResultPath,
                $"{(ok ? "ok" : "error")}{Environment.NewLine}{detail}{Environment.NewLine}" +
                $"mask={(Read(out _) is { } mask ? Convert.ToHexString(mask) : "?")}{Environment.NewLine}");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
        }
        return ok;
    }

    private static bool Write(byte[] mask, out string detail)
    {
        detail = "";
        try
        {
            // HCI 0xFC8B: DDC_Length, DDC_ID (2), DDC_Data (8).
            byte[] parameters = new byte[3 + mask.Length];
            parameters[0] = (byte)(2 + mask.Length);
            parameters[1] = 0x26;
            parameters[2] = 0x01;
            mask.CopyTo(parameters, 3);
            var eventBytes = SendVendor(0xFC8B, parameters);
            if (eventBytes.Length < 6 || eventBytes[0] != 0x0E)
            {
                detail = $"unexpected reply: {Convert.ToHexString(eventBytes)}";
                return false;
            }
            if (eventBytes[5] != 0)
            {
                detail = $"write status 0x{eventBytes[5]:X2}";
                return false;
            }
            return true;
        }
        catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            detail = ex.Message;
            return false;
        }
    }

    private static void SaveOriginal(byte[] mask)
    {
        try
        {
            if (File.Exists(OriginalPath)) return;
            Directory.CreateDirectory(StateDirectory);
            File.WriteAllText(OriginalPath, Convert.ToHexString(mask) + Environment.NewLine);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
        }
    }

    private static byte[] SendVendor(ushort opcode, byte[] parameters)
    {
        EnableLoadDriverPrivilege();
        var find = new BluetoothFindRadioParams { Size = (uint)Marshal.SizeOf<BluetoothFindRadioParams>() };
        nint findHandle = BluetoothFindFirstRadio(ref find, out nint radio);
        if (findHandle == 0) throw new InvalidOperationException("No Bluetooth radio.");
        BluetoothFindRadioClose(findHandle);
        try
        {
            byte[] input = new byte[9 + parameters.Length];
            BitConverter.GetBytes((uint)2).CopyTo(input, 0);       // Intel manufacturer id
            BitConverter.GetBytes(opcode).CopyTo(input, 6);
            input[8] = (byte)parameters.Length;
            parameters.CopyTo(input, 9);
            byte[] output = new byte[512];
            if (!DeviceIoControl(radio, IoctlBthHciVendorCommand, input, (uint)input.Length,
                    output, (uint)output.Length, out uint returned, 0))
                throw new System.ComponentModel.Win32Exception(Marshal.GetLastPInvokeError());
            return output.AsSpan(0, (int)returned).ToArray();
        }
        finally
        {
            CloseHandle(radio);
        }
    }

    private static void EnableLoadDriverPrivilege()
    {
        if (!OpenProcessToken(GetCurrentProcess(), TokenAdjustPrivileges | TokenQuery, out nint token))
            throw new System.ComponentModel.Win32Exception(Marshal.GetLastPInvokeError());
        try
        {
            if (!LookupPrivilegeValue(null, "SeLoadDriverPrivilege", out Luid luid))
                throw new System.ComponentModel.Win32Exception(Marshal.GetLastPInvokeError());
            var privileges = new TokenPrivileges { Count = 1, Luid = luid, Attributes = SePrivilegeEnabled };
            Marshal.SetLastPInvokeError(0);
            AdjustTokenPrivileges(token, false, ref privileges, 0, 0, 0);
            int error = Marshal.GetLastPInvokeError();
            if (error != 0) throw new System.ComponentModel.Win32Exception(error);
        }
        finally
        {
            CloseHandle(token);
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct BluetoothFindRadioParams
    {
        public uint Size;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Luid
    {
        public uint LowPart;
        public int HighPart;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct TokenPrivileges
    {
        public uint Count;
        public Luid Luid;
        public uint Attributes;
    }

    [DllImport("bthprops.cpl", SetLastError = true)]
    private static extern nint BluetoothFindFirstRadio(ref BluetoothFindRadioParams parameters, out nint radio);

    [DllImport("bthprops.cpl")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool BluetoothFindRadioClose(nint find);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool DeviceIoControl(nint device, uint code, byte[] input, uint inputSize,
        byte[] output, uint outputSize, out uint returned, nint overlapped);

    [DllImport("kernel32.dll")]
    private static extern nint GetCurrentProcess();

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool CloseHandle(nint handle);

    [DllImport("advapi32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool OpenProcessToken(nint process, uint access, out nint token);

    [DllImport("advapi32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool LookupPrivilegeValue(string? system, string name, out Luid luid);

    [DllImport("advapi32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool AdjustTokenPrivileges(nint token, [MarshalAs(UnmanagedType.Bool)] bool disableAll,
        ref TokenPrivileges state, uint length, nint previous, nint returnLength);
}
