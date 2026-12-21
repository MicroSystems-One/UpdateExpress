using System;
using Microsoft.Win32;

namespace UpdateExpress.Services;

/// <summary>The Windows restart flags this reader already uses. False when a flag could not be read.</summary>
internal sealed class RebootPendingIndicators
{
    public bool WindowsUpdate { get; init; }
    public bool Servicing { get; init; }
    public bool FileOperations { get; init; }
    public bool Any => WindowsUpdate || Servicing || FileOperations;
}

/// <summary>
/// Read-only detection of common Windows reboot-pending indicators.
/// </summary>
internal static class RebootPendingReader
{
    internal static bool IsRebootPending() => Read().Any;

    internal static RebootPendingIndicators Read()
    {
        bool windowsUpdate = KeyExists(@"SOFTWARE\Microsoft\Windows\CurrentVersion\WindowsUpdate\Auto Update\RebootRequired");
        bool servicing = KeyExists(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Component Based Servicing\RebootPending");
        bool fileOperations = false;
        try
        {
            using var sm = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\Session Manager");
            if (sm?.GetValue("PendingFileRenameOperations") is string[] renames && renames.Length > 0)
                fileOperations = true;
        }
        catch { }

        return new RebootPendingIndicators
        {
            WindowsUpdate = windowsUpdate,
            Servicing = servicing,
            FileOperations = fileOperations
        };
    }

    internal static string Detail()
    {
        var parts = new System.Collections.Generic.List<string>();
        try
        {
            var indicators = Read();
            if (indicators.WindowsUpdate)
                parts.Add("Windows Update RebootRequired");
            if (indicators.Servicing)
                parts.Add("CBS RebootPending");
            if (indicators.FileOperations)
                parts.Add("PendingFileRenameOperations");
        }
        catch (Exception ex) { return "Could not read reboot indicators: " + ex.Message; }
        return parts.Count == 0 ? "No reboot pending indicators." : string.Join("; ", parts);
    }

    private static bool KeyExists(string path)
    {
        try
        {
            using var key = Registry.LocalMachine.OpenSubKey(path);
            return key is not null;
        }
        catch { return false; }
    }
}
