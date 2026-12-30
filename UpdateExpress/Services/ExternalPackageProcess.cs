using System.ComponentModel;
using System.Diagnostics;
using System.Text;

namespace UpdateExpress.Services;

internal readonly record struct ExternalProcessResult(
    int ExitCode,
    string StandardOutput,
    string StandardError)
{
    public string Combined =>
        string.IsNullOrEmpty(StandardError)
            ? StandardOutput
            : StandardOutput + Environment.NewLine + StandardError;
}

internal static class ExternalPackageProcess
{
    internal static async Task<ExternalProcessResult> RunAsync(
        string fileName,
        IReadOnlyList<string> arguments,
        TimeSpan timeout,
        CancellationToken cancellationToken = default)
    {
        ProcessStartInfo psi = BuildStartInfo(fileName, arguments);

        using var process = new Process { StartInfo = psi };
        try
        {
            if (!process.Start())
                throw new InvalidOperationException(fileName + " could not start.");
        }
        catch (Win32Exception ex)
        {
            throw new InvalidOperationException(fileName + " could not start: " + ex.Message, ex);
        }

        var outputTask = process.StandardOutput.ReadToEndAsync(cancellationToken);
        var errorTask = process.StandardError.ReadToEndAsync(cancellationToken);
        using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeoutCts.CancelAfter(timeout);
        try
        {
            await process.WaitForExitAsync(timeoutCts.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            try { process.Kill(entireProcessTree: true); } catch { }
            if (cancellationToken.IsCancellationRequested)
                throw;
            throw new TimeoutException(fileName + " timed out after " + (int)timeout.TotalSeconds + " seconds.");
        }

        string output = await outputTask.ConfigureAwait(false);
        string error = await errorTask.ConfigureAwait(false);
        return new(process.ExitCode, output, error);
    }

    internal static ProcessStartInfo BuildStartInfo(string fileName, IReadOnlyList<string> arguments)
    {
        if (fileName.EndsWith(".ps1", StringComparison.OrdinalIgnoreCase))
        {
            var psi = new ProcessStartInfo("powershell.exe")
            {
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true,
                StandardOutputEncoding = Encoding.UTF8,
                StandardErrorEncoding = Encoding.UTF8
            };
            psi.ArgumentList.Add("-NoProfile");
            psi.ArgumentList.Add("-ExecutionPolicy");
            psi.ArgumentList.Add("Bypass");
            psi.ArgumentList.Add("-File");
            psi.ArgumentList.Add(fileName);
            foreach (var arg in arguments)
                psi.ArgumentList.Add(arg);
            return psi;
        }

        if (fileName.EndsWith(".cmd", StringComparison.OrdinalIgnoreCase) ||
            fileName.EndsWith(".bat", StringComparison.OrdinalIgnoreCase))
        {
            var cmd = new ProcessStartInfo("cmd.exe")
            {
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true,
                StandardOutputEncoding = Encoding.UTF8,
                StandardErrorEncoding = Encoding.UTF8
            };
            // /s strips the outer quotes and leaves the quoted shim path intact.
            // Paths such as Program Files (x86) contain parentheses, which defeat
            // cmd's quote-preservation rule when the command string is not wrapped.
            cmd.Arguments = BuildCmdArguments(fileName, arguments);
            return cmd;
        }

        var direct = new ProcessStartInfo(fileName)
        {
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8
        };
        foreach (var arg in arguments)
            direct.ArgumentList.Add(arg);
        return direct;
    }

    internal static string BuildCmdArguments(string fileName, IReadOnlyList<string> arguments)
    {
        var command = new StringBuilder("/d /s /c \"");
        command.Append(QuoteCmdToken(fileName));
        foreach (var arg in arguments)
        {
            command.Append(' ');
            command.Append(QuoteCmdToken(arg));
        }
        command.Append('"');
        return command.ToString();
    }

    private static string QuoteCmdToken(string value)
    {
        if (value.IndexOfAny(['"', '\r', '\n']) >= 0)
            throw new InvalidOperationException("Package manager command cannot contain quotes or line breaks.");
        return "\"" + value + "\"";
    }
}