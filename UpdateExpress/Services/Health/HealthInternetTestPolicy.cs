namespace UpdateExpress.Services.Health;

/// <summary>
/// The health-check internet speed test never starts without a current Yes.
/// A previous report or a previous Yes does not authorize a later automatic start.
/// </summary>
internal static class HealthInternetTestPolicy
{
    /// <summary>
    /// Opening Health Check status always asks, including a return visit after a previous test.
    /// </summary>
    internal static bool AskBeforeHealthCheck => true;

    /// <summary>
    /// The speed test runs only when this check received an explicit Yes.
    /// Decline, a skipped prompt, or a leftover Yes from an earlier check does not start it.
    /// </summary>
    internal static bool ShouldRunInternetTest(bool askedThisCheck, bool approvedThisCheck) =>
        askedThisCheck && approvedThisCheck;
}
