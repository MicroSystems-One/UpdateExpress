namespace UpdateExpress.Services.Health;

/// <summary>
/// Remembers high usage from the previous health refresh.
/// Two samples inside one refresh, including the health check's own CPU spike, are not sustained usage.
/// </summary>
internal static class UsageRefreshHistory
{
    private static readonly object Gate = new();
    private static DateTime? _at;
    private static bool _cpuHigh;
    private static bool _memoryHigh;
    private static bool _diskHigh;

    internal static void ResetForTests()
    {
        lock (Gate)
        {
            _at = null;
            _cpuHigh = false;
            _memoryHigh = false;
            _diskHigh = false;
        }
    }

    internal static void RememberForTests(DateTime at, bool cpuHigh, bool memoryHigh, bool diskHigh)
    {
        lock (Gate)
        {
            _at = at;
            _cpuHigh = cpuHigh;
            _memoryHigh = memoryHigh;
            _diskHigh = diskHigh;
        }
    }

    internal static bool WasHighOnEarlierRefresh(string id, DateTime now)
    {
        lock (Gate)
        {
            if (_at is not DateTime previous) return false;
            if (now - previous < HealthScorePolicy.UsageRefreshSeparation) return false;
            return id switch
            {
                "hw-cpu-usage" => _cpuHigh,
                "hw-memory-usage" => _memoryHigh,
                "hw-disk-usage" => _diskHigh,
                _ => false
            };
        }
    }

    internal static void Remember(DateTime at, double? cpu, double? memory, double? disk)
    {
        lock (Gate)
        {
            _at = at;
            _cpuHigh = IsHigh(cpu);
            _memoryHigh = IsHigh(memory);
            _diskHigh = IsHigh(disk);
        }
    }

    internal static bool IsHigh(double? percent) =>
        percent is double value && value >= HealthScorePolicy.UsageSustainedHighPercent;
}
