namespace UpdateExpress.Services;

/// <summary>
/// One hardware read shared by This PC, the health PC-information panel, the health rows, and the PDF.
/// A health refresh captures one snapshot. Other surfaces reuse it instead of sampling the CPU again.
/// </summary>
internal static class PcHardwareSession
{
    private static readonly object Gate = new();
    private static PcHardwareReader.Snapshot? _current;
    private static Task<PcHardwareReader.Snapshot>? _inflight;
    private static int _reads;

    internal static event Action? Changed;

    internal static int ReadCount
    {
        get { lock (Gate) return _reads; }
    }

    internal static PcHardwareReader.Snapshot? Current
    {
        get { lock (Gate) return _current; }
    }

    internal static void ResetForTests()
    {
        lock (Gate)
        {
            _current = null;
            _inflight = null;
            _reads = 0;
        }
    }

    /// <summary>Starts one read for a refresh. A read already in progress is reused.</summary>
    internal static Task<PcHardwareReader.Snapshot> RefreshAsync(
        CancellationToken cancellationToken = default,
        Func<PcHardwareReader.Snapshot>? reader = null)
    {
        lock (Gate)
        {
            if (_inflight is { IsCompleted: false })
                return _inflight;
            _inflight = ReadAsync(reader ?? PcHardwareReader.Read, cancellationToken);
            return _inflight;
        }
    }

    /// <summary>The snapshot from the current refresh, or one new read when none exists yet.</summary>
    internal static Task<PcHardwareReader.Snapshot> CurrentOrRefreshAsync(
        CancellationToken cancellationToken = default,
        Func<PcHardwareReader.Snapshot>? reader = null)
    {
        lock (Gate)
        {
            if (_current is not null && _inflight is not { IsCompleted: false })
                return Task.FromResult(_current);
        }
        return RefreshAsync(cancellationToken, reader);
    }

    private static async Task<PcHardwareReader.Snapshot> ReadAsync(
        Func<PcHardwareReader.Snapshot> reader,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var snapshot = await Task.Run(reader, cancellationToken).ConfigureAwait(false);
        lock (Gate)
        {
            _current = snapshot;
            _reads++;
        }
        Changed?.Invoke();
        return snapshot;
    }
}
