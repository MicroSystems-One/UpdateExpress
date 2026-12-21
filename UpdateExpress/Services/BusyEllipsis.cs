namespace UpdateExpress.Services;

/// <summary>
/// Animated trailing dots for busy UI labels (ScanButton, Reading disks, …).
/// Cycle: "." → ".." → "..." → "...." → "....." then repeat.
/// </summary>
internal static class BusyEllipsis
{
    public const int StepCount = 5;

    /// <summary>Append 1–5 dots from a zero-based step that advances each tick.</summary>
    public static string Format(string baseText, int step)
    {
        int dots = (step % StepCount) + 1;
        return baseText + new string('.', dots);
    }
}
