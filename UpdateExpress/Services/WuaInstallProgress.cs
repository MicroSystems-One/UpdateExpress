using System.Runtime.InteropServices;

namespace UpdateExpress.Services;

public readonly record struct WuaActivity(
    string Phase,
    string Kb,
    int Number,
    int Total,
    int Percent,
    long BytesDownloaded = 0,
    long BytesTotal = 0);

public static class WuaProgressText
{
    public static bool Norwegian
    {
        get
        {
            try { return string.Equals(ReminderSchedule.Load().Language, "no", StringComparison.OrdinalIgnoreCase); }
            catch { return false; }
        }
    }

    public static string PleaseWait(bool norwegian) => norwegian
        ? "Laste ned og installere oppdateringer kan ta litt tid, vennligst vent."
        : "Downloading and installing updates can take a while. Please wait.";

    /// <summary>Shown while a large package is transferring, so a quiet stretch is not read as a hang.</summary>
    public static string LargeFileNote(bool norwegian) => norwegian
        ? "Stor nedlasting. Størrelsen og klokken oppdateres mens filen kommer inn."
        : "Large download. The size and the timer keep updating while the file arrives.";

    public static string FormatBytes(long bytes)
    {
        if (bytes < 0) bytes = 0;
        const double kb = 1024d;
        const double mb = 1024d * 1024d;
        const double gb = 1024d * 1024d * 1024d;
        // Stay in MB well past 1 GB so the number changes with each megabyte, not only every tenth of a GB.
        if (bytes >= 10L * 1024 * 1024 * 1024) return $"{bytes / gb:0.00} GB";
        if (bytes >= 1024 * 1024) return $"{bytes / mb:0.0} MB";
        if (bytes >= 1024) return $"{bytes / kb:0} KB";
        return $"{bytes} B";
    }

    /// <summary>Percent from bytes when the size is known. A reported 0% is not used in place of moving bytes.</summary>
    public static int ResolvePercent(int reportedPercent, long downloaded, long total)
    {
        if (total > 0)
            return (int)Math.Clamp(downloaded * 100.0 / total, 0, 100);
        if (reportedPercent >= 0)
            return Math.Clamp(reportedPercent, 0, 100);
        return -1;
    }

    public static string Transfer(bool norwegian, long downloaded, long total, int percent)
    {
        if (downloaded <= 0 && total <= 0)
            return norwegian ? "venter på data" : "waiting for data";
        string pct = percent >= 0 ? $" ({percent}%)" : "";
        if (total > 0)
            return norwegian
                ? $"{FormatBytes(downloaded)} av {FormatBytes(total)}{pct}"
                : $"{FormatBytes(downloaded)} of {FormatBytes(total)}{pct}";
        return norwegian
            ? $"{FormatBytes(downloaded)} lastet ned"
            : $"{FormatBytes(downloaded)} downloaded";
    }

    /// <summary>Main-window label for OEM HTTP package downloads (Lenovo/Dell/HP EXE, etc.).</summary>
    public static string OemPackage(
        bool norwegian,
        string title,
        int number,
        int total,
        long bytesDownloaded,
        long bytesTotal)
    {
        string label = string.IsNullOrWhiteSpace(title) ? "OEM" : title.Trim();
        int percent = ResolvePercent(-1, bytesDownloaded, bytesTotal);
        string transfer = Transfer(norwegian, bytesDownloaded, bytesTotal, percent);
        if (total > 1)
        {
            return norwegian
                ? $"Laster ned OEM-pakke ({label}) {number} av {total} — {transfer}"
                : $"Downloading OEM package ({label}) {number} of {total} — {transfer}";
        }

        return norwegian
            ? $"Laster ned OEM-pakke ({label}) — {transfer}"
            : $"Downloading OEM package ({label}) — {transfer}";
    }

    public static string Stage(bool norwegian, string phase, string kb, int number, int total, int percent,
        long bytesDownloaded = 0, long bytesTotal = 0, TimeSpan? elapsed = null)
    {
        string label = string.IsNullOrWhiteSpace(kb) ? "…" : kb;
        string extra = phase switch
        {
            "download" => " — " + Transfer(norwegian, bytesDownloaded, bytesTotal, percent),
            _ when percent >= 0 => $" — {percent}%",
            _ => ""
        };
        if (elapsed is TimeSpan span && phase is "download" or "install")
            extra += " · " + span.ToString(@"mm\:ss");
        return phase switch
        {
            "download" => norwegian
                ? $"Laster ned ({label}) {number} av {total} oppdateringer{extra}"
                : $"Downloading ({label}) {number} of {total} updates{extra}",
            "install" => norwegian
                ? $"Installerer ({label}) {number} av {total} oppdateringer{extra}"
                : $"Installing ({label}) {number} of {total} updates{extra}",
            "downloaded" => norwegian
                ? $"Lastet ned ({label}) {number} av {total} oppdateringer"
                : $"Downloaded ({label}) {number} of {total} updates",
            _ => label
        };
    }
}

public static class WuaJobs
{
    public static dynamic Download(dynamic session, dynamic collection, Action<string>? report, Action<WuaActivity>? activity)
    {
        int total = Count(collection);
        bool norwegian = WuaProgressText.Norwegian;
        dynamic downloader = session.CreateUpdateDownloader();
        downloader.Updates = collection;
        var sink = new DownloadSink();
        dynamic job;
        try { job = downloader.BeginDownload(sink, sink, null); }
        catch (Exception ex)
        {
            report?.Invoke("Live download progress unavailable: " + ex.Message);
            Publish("download", collection, 0, total, -1, norwegian, report, activity);
            return downloader.Download();
        }
        Track(
            () => ReadDownload(job, sink),
            (transfer, log) => Publish("download", collection, transfer, total, norwegian, report, activity, log),
            () => sink.Completed || Completed(job));
        return downloader.EndDownload(job);
    }

    public static dynamic Install(dynamic session, dynamic collection, Action<string>? report, Action<WuaActivity>? activity, bool allowPrompts)
    {
        int total = Count(collection);
        bool norwegian = WuaProgressText.Norwegian;
        dynamic installer = session.CreateUpdateInstaller();
        installer.Updates = collection;
        installer.AllowSourcePrompts = allowPrompts;
        installer.ForceQuiet = !allowPrompts;
        var sink = new InstallSink();
        dynamic job;
        try { job = installer.BeginInstall(sink, sink, null); }
        catch (Exception ex)
        {
            report?.Invoke("Live install progress unavailable: " + ex.Message);
            Publish("install", collection, 0, total, -1, norwegian, report, activity);
            return installer.Install();
        }
        Track(
            () => ReadInstall(job, sink),
            (transfer, log) => Publish("install", collection, transfer, total, norwegian, report, activity, log),
            () => sink.Completed || Completed(job));
        return installer.EndInstall(job);
    }

    public static string Label(dynamic collection, int index)
    {
        try
        {
            int total = Count(collection);
            if (index < 0 || index >= total) return "";
            dynamic update = collection.Item(index);
            var ids = new List<string>();
            try { foreach (var id in update.KBArticleIDs) ids.Add("KB" + Convert.ToString(id)); }
            catch (COMException) { }
            if (ids.Count > 0) return ids[0];
            string title = Convert.ToString(update.Title) ?? "";
            return title.Length > 48 ? title[..48] + "…" : title;
        }
        catch { return ""; }
    }

    private static void Publish(string phase, dynamic collection, int index, int total, int percent, bool norwegian, Action<string>? report, Action<WuaActivity>? activity)
        => Publish(phase, collection, new Transfer(index, percent, 0, 0), total, norwegian, report, activity, writeLog: true);

    /// <summary>
    /// UI updates about once per megabyte. The activity log is coarser, so a large file
    /// does not write a line for every megabyte.
    /// </summary>
    private static void Track(Func<Transfer> read, Action<Transfer, bool> publish, Func<bool> done)
    {
        int lastIndex = int.MinValue, lastPercent = int.MinValue;
        long lastBytes = -1, lastLoggedBytes = -1;
        int lastLoggedPercent = int.MinValue, lastLoggedIndex = int.MinValue;
        Wait(done, () =>
        {
            Transfer transfer = read();
            bool first = lastIndex == int.MinValue;
            bool moved = first
                || transfer.Index != lastIndex
                || transfer.Percent != lastPercent
                || transfer.Downloaded - Math.Max(lastBytes, 0) >= 1024 * 1024
                || (transfer.Downloaded > 0 && lastBytes <= 0);
            if (!moved) return;
            lastIndex = transfer.Index;
            lastPercent = transfer.Percent;
            lastBytes = transfer.Downloaded;
            bool log = first
                || transfer.Index != lastLoggedIndex
                || transfer.Percent != lastLoggedPercent
                || transfer.Downloaded - Math.Max(lastLoggedBytes, 0) >= 16L * 1024 * 1024;
            if (log)
            {
                lastLoggedIndex = transfer.Index;
                lastLoggedPercent = transfer.Percent;
                lastLoggedBytes = transfer.Downloaded;
            }
            publish(transfer, log);
        });
    }

    private static void Publish(string phase, dynamic collection, Transfer transfer, int total, bool norwegian, Action<string>? report, Action<WuaActivity>? activity, bool writeLog)
    {
        int number = Math.Clamp(transfer.Index + 1, 1, Math.Max(total, 1));
        string kb = Label(collection, transfer.Index);
        var update = new WuaActivity(phase, kb, number, total, transfer.Percent, transfer.Downloaded, transfer.Total);
        try { activity?.Invoke(update); } catch { }
        if (!writeLog) return;
        try
        {
            report?.Invoke(WuaProgressText.Stage(
                norwegian, phase, kb, number, total, transfer.Percent, transfer.Downloaded, transfer.Total));
        }
        catch { }
    }

    private static void Wait(Func<bool> done, Action tick)
    {
        try { tick(); } catch { }
        while (!done())
        {
            try { System.Windows.Forms.Application.DoEvents(); } catch { }
            Thread.Sleep(250);
            try { tick(); } catch { }
        }
        try { tick(); } catch { }
    }

    private static int Count(dynamic collection)
    {
        try { return (int)collection.Count; }
        catch { return 0; }
    }

    private static bool Completed(dynamic job)
    {
        try { return (bool)job.IsCompleted; }
        catch { return false; }
    }

    private readonly record struct Transfer(int Index, int Percent, long Downloaded, long Total);

    private static Transfer ReadDownload(dynamic job, DownloadSink sink)
    {
        var fallback = new Transfer(sink.Index, sink.Percent, sink.BytesDownloaded, sink.BytesTotal);
        try { return ReadTransfer(job.GetProgress(), fallback); }
        catch { return fallback; }
    }

    private static Transfer ReadInstall(dynamic job, InstallSink sink)
    {
        var fallback = new Transfer(sink.Index, sink.Percent, sink.BytesDownloaded, sink.BytesTotal);
        try { return ReadTransfer(job.GetProgress(), fallback); }
        catch { return fallback; }
    }

    private static Transfer ReadTransfer(dynamic progress, Transfer fallback)
    {
        int index = fallback.Index;
        int reported = fallback.Percent;
        long downloaded = fallback.Downloaded;
        long total = fallback.Total;
        try { index = Convert.ToInt32(progress.CurrentUpdateIndex); } catch { }
        try { reported = Convert.ToInt32(progress.CurrentUpdatePercentComplete); } catch { }
        try { downloaded = Convert.ToInt64(progress.CurrentUpdateBytesDownloaded); } catch { }
        try { total = Convert.ToInt64(progress.CurrentUpdateBytesToDownload); } catch { }
        if (total <= 0)
        {
            try
            {
                downloaded = Convert.ToInt64(progress.TotalBytesDownloaded);
                total = Convert.ToInt64(progress.TotalBytesToDownload);
            }
            catch { }
        }
        return new Transfer(index, WuaProgressText.ResolvePercent(reported, downloaded, total), downloaded, total);
    }

    [ComImport, Guid("C574DE85-7358-43F6-AAE8-8697E62D8BA7"), InterfaceType(ComInterfaceType.InterfaceIsIDispatch)]
    private interface IWuaDownloadJob { }

    [ComImport, Guid("FA565B23-498C-47A0-979D-E7D5B1813360"), InterfaceType(ComInterfaceType.InterfaceIsIDispatch)]
    private interface IWuaDownloadCompletedArgs { }

    [ComImport, Guid("324FF2C6-4981-4B04-9412-57481745AB24"), InterfaceType(ComInterfaceType.InterfaceIsIDispatch)]
    private interface IWuaDownloadProgressArgs { }

    [ComImport, Guid("77254866-9F5B-4C8E-B9E2-C77A8530D64B"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IWuaDownloadCompleted
    {
        void Invoke(IWuaDownloadJob job, IWuaDownloadCompletedArgs args);
    }

    [ComImport, Guid("8C3F1CDD-6173-4591-AEBD-A56A53CA77C1"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IWuaDownloadProgress
    {
        void Invoke(IWuaDownloadJob job, IWuaDownloadProgressArgs args);
    }

    [ComImport, Guid("5C209F0B-BAD5-432A-9556-4699BED2638A"), InterfaceType(ComInterfaceType.InterfaceIsIDispatch)]
    private interface IWuaInstallJob { }

    [ComImport, Guid("250E2106-8EFB-4705-9653-EF13C581B6A1"), InterfaceType(ComInterfaceType.InterfaceIsIDispatch)]
    private interface IWuaInstallCompletedArgs { }

    [ComImport, Guid("E4F14E1E-689D-4218-A0B9-BC189C484A01"), InterfaceType(ComInterfaceType.InterfaceIsIDispatch)]
    private interface IWuaInstallProgressArgs { }

    [ComImport, Guid("45F4F6F3-D602-4F98-9A8A-3EFA152AD2D3"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IWuaInstallCompleted
    {
        void Invoke(IWuaInstallJob job, IWuaInstallCompletedArgs args);
    }

    [ComImport, Guid("E01402D5-F8DA-43BA-A012-38894BD048F1"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IWuaInstallProgress
    {
        void Invoke(IWuaInstallJob job, IWuaInstallProgressArgs args);
    }

    [ComVisible(true)]
    [ClassInterface(ClassInterfaceType.None)]
    public sealed class DownloadSink : IWuaDownloadProgress, IWuaDownloadCompleted
    {
        public volatile bool Completed;
        public int Index;
        public int Percent = -1;
        public long BytesDownloaded;
        public long BytesTotal;
        void IWuaDownloadProgress.Invoke(IWuaDownloadJob job, IWuaDownloadProgressArgs args) => Read(((dynamic)args).Progress);
        void IWuaDownloadCompleted.Invoke(IWuaDownloadJob job, IWuaDownloadCompletedArgs args) => Completed = true;
        private void Read(dynamic progress)
        {
            try
            {
                var transfer = ReadTransfer(progress, new Transfer(Index, Percent, BytesDownloaded, BytesTotal));
                Index = transfer.Index;
                Percent = transfer.Percent;
                BytesDownloaded = transfer.Downloaded;
                BytesTotal = transfer.Total;
            }
            catch { }
        }
    }

    [ComVisible(true)]
    [ClassInterface(ClassInterfaceType.None)]
    public sealed class InstallSink : IWuaInstallProgress, IWuaInstallCompleted
    {
        public volatile bool Completed;
        public int Index;
        public int Percent = -1;
        public long BytesDownloaded;
        public long BytesTotal;
        void IWuaInstallProgress.Invoke(IWuaInstallJob job, IWuaInstallProgressArgs args) => Read(((dynamic)args).Progress);
        void IWuaInstallCompleted.Invoke(IWuaInstallJob job, IWuaInstallCompletedArgs args) => Completed = true;
        private void Read(dynamic progress)
        {
            try
            {
                var transfer = ReadTransfer(progress, new Transfer(Index, Percent, BytesDownloaded, BytesTotal));
                Index = transfer.Index;
                Percent = transfer.Percent;
                BytesDownloaded = transfer.Downloaded;
                BytesTotal = transfer.Total;
            }
            catch { }
        }
    }
}
