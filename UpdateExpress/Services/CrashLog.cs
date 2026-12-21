using System;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

namespace UpdateExpress.Services;

/// <summary>
/// Records an unexpected close or unhandled exception in the activity log.
/// A normal window close is not a crash and is not written here.
/// A hard kill, such as End task in Task Manager, cannot be logged by this process.
/// </summary>
internal static class CrashLog
{
    private static readonly object Gate = new();
    private static Exception? _lastLogged;
    private static bool _hooksInstalled;

    internal static void Install()
    {
        lock (Gate)
        {
            if (_hooksInstalled) return;
            _hooksInstalled = true;
        }

        AppDomain.CurrentDomain.UnhandledException += (_, e) =>
        {
            if (e.ExceptionObject is Exception ex)
                Record(e.IsTerminating ? "AppDomainUnhandledException" : "AppDomainException", ex, unexpectedClose: e.IsTerminating);
        };
        TaskScheduler.UnobservedTaskException += (_, e) =>
        {
            Record("UnobservedTaskException", e.Exception, unexpectedClose: false);
            e.SetObserved();
        };
    }

    internal static void RecordDispatcher(Exception exception) =>
        Record("DispatcherUnhandledException", exception, unexpectedClose: true);

    internal static void Record(string kind, Exception exception, bool unexpectedClose)
    {
        if (exception is null) return;
        lock (Gate)
        {
            if (ReferenceEquals(_lastLogged, exception)) return;
            _lastLogged = exception;
        }

        Exception reported = Unwrap(exception);
        ActivityLog.TryWrite(
            "Application",
            unexpectedClose ? "UnexpectedClose" : "UnhandledException",
            new
            {
                Kind = kind,
                ExceptionType = reported.GetType().FullName ?? reported.GetType().Name,
                Message = Sanitize(reported.Message)
            },
            mode: "Automatic",
            source: "Update Express");
    }

    internal static Exception Unwrap(Exception exception)
    {
        if (exception is AggregateException aggregate)
        {
            aggregate = aggregate.Flatten();
            if (aggregate.InnerExceptions.Count == 1 && aggregate.InnerExceptions[0] is Exception inner)
                return inner;
        }
        return exception;
    }

    internal static string Sanitize(string? message)
    {
        if (string.IsNullOrWhiteSpace(message)) return "";
        string text = message.Replace('\r', ' ').Replace('\n', ' ').Trim();
        // Redact the bearer token before named fields, so an Authorization header
        // cannot leave the credential after the scheme is replaced.
        text = Regex.Replace(text, @"(?i)\bBearer\s+\S+", "Bearer <redacted>");
        text = Regex.Replace(
            text,
            @"(?i)\bauthorization\b\s*[=:]\s*(?:Bearer\s+)?(?:<redacted>|\S+)",
            "authorization=<redacted>");
        text = Regex.Replace(
            text,
            @"(?i)\b(password|passwd|pwd|token|secret|api[_-]?key|access[_-]?key)\b\s*[=:]\s*\S+",
            "$1=<redacted>");
        if (text.Length > 500) text = text[..500];
        return text;
    }
}
