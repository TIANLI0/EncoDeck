// SPDX-License-Identifier: GPL-3.0-only
using System.Diagnostics;
using EncoDeck.Platform.LeAudioSync;

namespace EncoDeck.App.Services;

/// <summary>
/// Labs LE Audio: runs the Intel LE feature-mask write (DDC 0x0126) in an elevated child, because
/// IOCTL_BTH_HCI_VENDOR_COMMAND needs administrator rights and SeLoadDriverPrivilege. The child writes a small result
/// file; the UI reads it without elevation. The original mask is kept by <see cref="IntelLeAudioFeatureMask"/> in
/// ProgramData, so restoring does not need a second UAC after the first apply.
/// </summary>
public static class LeAudioMaskCompanion
{
    public const string Argument = "--le-sync-mask";

    public sealed record MaskResult(bool Ok, string Detail, string? Mask);

    /// <summary>Runs in the elevated child, before any window or single-instance check.</summary>
    public static bool RunElevated(IReadOnlyList<string> arguments) =>
        IntelLeAudioFeatureMask.RunElevated(arguments.ElementAtOrDefault(0) ?? "");

    public static Task<MaskResult> ApplyAsync() => RunAsync("apply");

    public static Task<MaskResult> RestoreAsync() => RunAsync("restore");

    /// <summary>The last result written by the elevated child, or null when none exists.</summary>
    public static MaskResult? ReadLastResult()
    {
        try
        {
            if (!File.Exists(IntelLeAudioFeatureMask.ResultPath)) return null;
            string[] lines = File.ReadAllLines(IntelLeAudioFeatureMask.ResultPath);
            if (lines.Length == 0) return null;
            bool ok = string.Equals(lines[0], "ok", StringComparison.OrdinalIgnoreCase);
            string detail = lines.Length > 1 ? lines[1] : "";
            string? mask = lines.Length > 2 && lines[2].StartsWith("mask=", StringComparison.OrdinalIgnoreCase)
                ? lines[2][5..]
                : null;
            return new MaskResult(ok, detail, mask);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    private static async Task<MaskResult> RunAsync(string action)
    {
        string exe = Environment.ProcessPath ?? throw new InvalidOperationException("Unknown executable path.");
        try { File.Delete(IntelLeAudioFeatureMask.ResultPath); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        var start = new ProcessStartInfo(exe, $"{Argument} {action}")
        {
            UseShellExecute = true,
            Verb = "runas",
            WindowStyle = ProcessWindowStyle.Hidden,
        };
        try
        {
            using var process = Process.Start(start) ?? throw new IOException("Cannot start the elevated helper.");
            await process.WaitForExitAsync().ConfigureAwait(false);
            return ReadLastResult() ?? new MaskResult(false, $"helper exited with {process.ExitCode}", null);
        }
        catch (System.ComponentModel.Win32Exception ex) when (ex.NativeErrorCode == 1223)
        {
            throw new OperationCanceledException("The administrator prompt was declined.", ex);
        }
    }
}
