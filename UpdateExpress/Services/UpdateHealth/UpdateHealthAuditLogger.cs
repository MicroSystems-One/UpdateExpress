using System.IO;

namespace UpdateExpress.Services.UpdateHealth;

/// <summary>
/// Local diagnostic record. It does not include a serial number or the Graph token.
/// Windows Event Log is not registered here, so this version does not create a machine-wide event source.
/// </summary>
internal static class UpdateHealthAuditLogger
{
    internal static void Write(string action, string status, string detail)
    {
        ActivityLog.TryWrite("UpdateHealth", status, new
        {
            Action = action,
            Detail = detail,
            At = DateTimeOffset.Now
        }, source: "Update Health Protection");
        try
        {
            string dir = UpdateHealthMonitor.DirectoryPath;
            Directory.CreateDirectory(dir);
            string line = System.Text.Json.JsonSerializer.Serialize(new
            {
                At = DateTimeOffset.Now,
                Action = action,
                Status = status,
                Detail = detail
            });
            File.AppendAllText(Path.Combine(dir, "uhp-audit.jsonl"), line + Environment.NewLine);
        }
        catch
        {
            // The activity log already received the same event.
        }
    }
}
