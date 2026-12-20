using System;
using System.Diagnostics;
using System.Text;
using Microsoft.Win32;

namespace UpdateExpress.Services;

public static class ProxyDiagnostics
{
    // No configuration changes. HKCU always refers to the user running this process.
    public static string ReadOnlyReport()
    {
        var output = new StringBuilder();
        output.AppendLine(AppLanguage.T("Update Express – Proxy diagnostics (READ ONLY)"));
        output.AppendLine(AppLanguage.Tf("Windows user: {0}", Environment.UserDomainName + "\\" + Environment.UserName));
        output.AppendLine();
        output.AppendLine(AppLanguage.T("=== WinHTTP (machine-wide) ==="));
        try
        {
            var start = new ProcessStartInfo("netsh.exe") { UseShellExecute = false, CreateNoWindow = true,
                RedirectStandardOutput = true, RedirectStandardError = true };
            start.ArgumentList.Add("winhttp"); start.ArgumentList.Add("show"); start.ArgumentList.Add("proxy");
            using var proc = Process.Start(start) ?? throw new InvalidOperationException(AppLanguage.T("netsh did not start"));
            var stdout = proc.StandardOutput.ReadToEndAsync();
            var stderr = proc.StandardError.ReadToEndAsync();
            if (!proc.WaitForExit(10000)) { proc.Kill(); output.AppendLine(AppLanguage.T("Timed out reading WinHTTP proxy.")); }
            else { output.AppendLine(LocalizeWinHttpOutput(stdout.GetAwaiter().GetResult().Trim()));
                if (proc.ExitCode != 0) output.AppendLine(AppLanguage.T("Error: ") + stderr.GetAwaiter().GetResult()); }
        }
        catch (Exception ex) { output.AppendLine(AppLanguage.T("Unable to read WinHTTP: ") + ex.Message); }
        output.AppendLine(); output.AppendLine(AppLanguage.T("=== Current-user Windows proxy (HKCU) ==="));
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Internet Settings");
            if (key is null) output.AppendLine(AppLanguage.T("Internet Settings registry key not found."));
            else
            {
                var pac = key.GetValue("AutoConfigURL") as string;
                var enabled = Convert.ToInt32(key.GetValue("ProxyEnable", 0)) != 0;
                var server = key.GetValue("ProxyServer") as string;
                output.AppendLine(AppLanguage.T("PAC setup script: ") + (string.IsNullOrWhiteSpace(pac) ? AppLanguage.T("Not configured") : pac));
                output.AppendLine(AppLanguage.T("Manual user proxy: ") + (enabled ? AppLanguage.T("Enabled") : AppLanguage.T("Disabled")));
                output.AppendLine(AppLanguage.T("User proxy server: ") + (string.IsNullOrWhiteSpace(server) ? AppLanguage.T("Not configured") : server));
                output.AppendLine(AppLanguage.T("Auto detect (WPAD): Not evaluated in this read-only view."));
            }
        }
        catch (Exception ex) { output.AppendLine(AppLanguage.T("Unable to read user proxy: ") + ex.Message); }
        output.AppendLine();
        output.AppendLine(AppLanguage.T("Note: WinHTTP and user PAC are independent settings. This report does not test PAC routing or change configuration."));
        output.AppendLine(AppLanguage.T("If launched elevated under a DIFFERENT account, HKCU may not be the intended end user."));
        return output.ToString();
    }

    /// <summary>
    /// Keep proxy addresses and other Windows values. Replace headings and status
    /// labels that netsh writes so the report follows the app language.
    /// </summary>
    internal static string LocalizeWinHttpOutput(string raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return raw;
        var lines = raw.Replace("\r\n", "\n").Split('\n');
        for (int i = 0; i < lines.Length; i++)
            lines[i] = LocalizeWinHttpLine(lines[i]);
        return string.Join(Environment.NewLine, lines);
    }

    private static string LocalizeWinHttpLine(string line)
    {
        string trimmed = line.Trim();
        if (trimmed.Length == 0) return line;
        string indent = line[..(line.Length - line.TrimStart().Length)];
        if (IsHeading(trimmed, "Current WinHTTP proxy settings:", "Gjeldende WinHTTP-proxyinnstillinger:"))
            return indent + AppLanguage.T("Current WinHTTP proxy settings:");
        if (IsHeading(trimmed, "Direct access (no proxy server).", "Direkte tilgang (ingen proxyserver)."))
            return indent + AppLanguage.T("Direct access (no proxy server).");
        if (TrySplitLabel(trimmed, "Proxy Server(s)", "Proxyserver(e)", out var proxyValue))
            return indent + AppLanguage.T("Proxy Server(s)") + " : " + proxyValue;
        if (TrySplitLabel(trimmed, "Bypass List", "Unntaksliste", out var bypassValue))
            return indent + AppLanguage.T("Bypass List") + " : " + bypassValue;
        return line;
    }

    private static bool IsHeading(string trimmed, string english, string norwegian) =>
        trimmed.Equals(english, StringComparison.OrdinalIgnoreCase)
        || trimmed.Equals(norwegian, StringComparison.OrdinalIgnoreCase);

    private static bool TrySplitLabel(string trimmed, string english, string norwegian, out string value)
    {
        value = "";
        foreach (var label in new[] { english, norwegian })
        {
            if (!trimmed.StartsWith(label, StringComparison.OrdinalIgnoreCase)) continue;
            string rest = trimmed[label.Length..].TrimStart();
            if (rest.StartsWith(':')) rest = rest[1..].TrimStart();
            value = rest;
            return true;
        }
        return false;
    }
}
