# Health Report 2.0

Health Report 2.0 is the shared health check used by the in-app Helsesjekk view and by the PDF report. Both surfaces read one `HealthAssessmentSnapshot`. Scores, statuses, and recommendations are calculated once.

## What changed

The health check now reports three separate values:

- System Health Score, 0–100
- Health Check Coverage, 0–100 %
- Internet Performance Score, 0–100

Internet performance does not change the System Health Score.

Each check has a stable ID, category, status, measured value, expected value, description, recommendation, data source, and time. Missing information is never shown as healthy.

Standardized statuses:

| Status | Norwegian | Colour |
|---|---|---|
| Healthy | Tilfredsstillende | #059669 |
| Warning | Bør følges opp | #D97706 |
| Critical | Krever tiltak | #DC2626 |
| Not checked | Ikke kontrollert | #64748B |
| Not available | Ikke tilgjengelig | #64748B |
| Not applicable | Ikke relevant | #64748B |
| Information | Informasjon | #0866B5 |

Status is always shown as text and colour.

## Reports

Saving a PDF opens a dialog. The user chooses Standard or Extended, and whether to include system information, security, hardware, the internet test, recommendations, and identifying information.

- Standard Health Report: one A4 page.
- Extended Health Report: normally four pages — summary, control results, system and security details, internet test.

Both reports use the same snapshot. A new internet speed test starts only when the user asks for a new health check and approves the internet test. The summary lists the current CPU temperature, GPU temperature, fan RPM, CPU usage, memory usage, disk usage, and disk space, with the same values and statuses as the in-app health check. A missing reading is shown as Ikke tilgjengelig / Not available.

The PDF embeds Inter with Identity-H so Norwegian letters and symbols such as ≥, ≤ and ° are preserved. The footer names MicroSystems, the report time, the UpdateExpress version, the report ID, and the page number. The report is a diagnostic snapshot. It is not a security certification.

The finished in-app report keeps the QR code closed until **Vis QR-kode** / **Show QR code** is pressed. That button sits on the top action row, immediately to the left of **Oppdater status** / **Refresh status**. The PDF does not print a QR code. A chapter may continue on the next page only when the continuation stays inside that same chapter and repeats the chapter title. One sentence is not split across pages. The payload format is in [`docs/health-qr.md`](health-qr.md).

## Privacy

An anonymized report replaces the device name and removes local and public IP addresses from the snapshot used for the PDF, including the header. User name and domain are not added by the report generator. PDF generation does not upload the report.

## Read-only

The health check reads Windows state. It does not install updates, change drivers, change firewall or antivirus settings, or repair the PC.

## History

The snapshot model can later be stored for comparison. This release does not add a history database.
