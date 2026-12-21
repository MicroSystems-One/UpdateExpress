using System.IO;
using UpdateExpress.Services;
using Xunit;

namespace UpdateExpress.Tests;

public class CrashLogTests
{
    [Fact]
    public void Sanitize_redacts_secrets_and_keeps_the_exception_message()
    {
        string clean = CrashLog.Sanitize("Value cannot be null. (Parameter 'element')");
        Assert.Equal("Value cannot be null. (Parameter 'element')", clean);

        string redacted = CrashLog.Sanitize("Login failed password=hunter2 token: abc123 Bearer xyz");
        Assert.DoesNotContain("hunter2", redacted);
        Assert.DoesNotContain("abc123", redacted);
        Assert.DoesNotContain("xyz", redacted);
        Assert.Contains("password=<redacted>", redacted);
        Assert.Contains("token=<redacted>", redacted);
        Assert.Contains("Bearer <redacted>", redacted);
    }

    [Fact]
    public void Sanitize_redacts_a_full_authorization_header()
    {
        string header = CrashLog.Sanitize("Request failed Authorization: Bearer abc123");
        Assert.DoesNotContain("abc123", header);
        Assert.DoesNotContain("Bearer abc123", header);
        Assert.Contains("authorization=<redacted>", header);

        string assigned = CrashLog.Sanitize("authorization=Bearer xyz-token");
        Assert.DoesNotContain("xyz-token", assigned);
        Assert.Contains("authorization=<redacted>", assigned);
    }

    [Fact]
    public void Unwrap_uses_the_single_task_exception()
    {
        var inner = new InvalidOperationException("popup closed");
        var wrapped = new AggregateException(inner);
        Assert.Same(inner, CrashLog.Unwrap(wrapped));
    }

    [Fact]
    public void Crash_hooks_log_type_and_message_and_a_normal_exit_does_not()
    {
        string root = RepoRoot();
        string crash = File.ReadAllText(Path.Combine(root, "UpdateExpress", "Services", "CrashLog.cs"));
        string program = File.ReadAllText(Path.Combine(root, "UpdateExpress", "Program.cs"));
        string app = File.ReadAllText(Path.Combine(root, "UpdateExpress", "App.xaml.cs"));

        Assert.Contains("CrashLog.Install()", program);
        Assert.Contains("UnhandledException", crash);
        Assert.Contains("UnobservedTaskException", crash);
        Assert.Contains("DispatcherUnhandledException", app);
        Assert.Contains("CrashLog.RecordDispatcher", app);
        Assert.Contains("\"UnexpectedClose\"", crash);
        Assert.Contains("ExceptionType", crash);
        Assert.Contains("Message = Sanitize", crash);
        Assert.DoesNotContain("args.Handled = true", app);

        int exit = app.IndexOf("protected override void OnExit", StringComparison.Ordinal);
        Assert.True(exit >= 0);
        string onExit = app[exit..];
        Assert.DoesNotContain("UnexpectedClose", onExit);
        Assert.DoesNotContain("CrashLog", onExit);
    }

    private static string RepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null)
        {
            if (File.Exists(Path.Combine(dir.FullName, "UpdateExpress", "MainWindow.xaml")))
                return dir.FullName;
            dir = dir.Parent;
        }
        throw new DirectoryNotFoundException("UpdateExpress repo root");
    }
}
