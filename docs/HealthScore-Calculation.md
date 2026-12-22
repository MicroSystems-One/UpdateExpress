# Health Score Calculation

Health Score 2.0 produces three independent values. The in-app health check and the PDF use the same calculator.

## Values

1. **System Health Score** — 0–100, or not calculated.
2. **Health Check Coverage** — 0–100 %.
3. **Internet Performance Score** — 0–100, only when an internet measurement is included.

Internet performance never enters the System Health Score.

## Category weights

Defined in `HealthScorePolicy`:

| Category | Weight |
|---|---|
| Security and protection | 35 % |
| Windows updates | 25 % |
| Hardware health | 20 % |
| Application updates | 10 % |
| Drivers and firmware | 10 % |

Inside a category, each relevant check keeps its relative weight. Those relative weights are normalized so the category contributes exactly its category weight. A category with many checks does not outweigh a category with one check.

Checks with status Information or Not applicable, and checks with weight 0, are excluded. Internet connectivity is informational and is not part of the System Health Score. A missing fan or temperature reading is shown as Ikke tilgjengelig and does not lower the score. A confirmed high temperature does. High CPU, memory, or disk usage from one health refresh is Informasjon and does not lower the score. Warning applies only when high usage is still present on a later refresh, separated in time from the first. Cloud-delivered protection is a relevant security check. A Defender scan time that Windows reports is informational. A missing cloud-protection or scan reading is Ikke tilgjengelig and is included in coverage, the completed count, and the unavailable count shown on the report.

## Check contribution

| Status | Score fraction | Counts as completed |
|---|---|---|
| Healthy | 100 % | Yes |
| Warning | 50 % | Yes |
| Critical | 0 % | Yes |
| Not checked | none | No |
| Not available | none | No |
| Not applicable | excluded | No |
| Information | excluded | No |

The System Health Score is the weighted result of completed relevant checks only. Not checked and Not available are not treated as approved.

If no relevant check has been completed, the score is **Ikke beregnet** / **Not calculated**.

## Coverage

Coverage is the normalized weight of completed checks divided by the normalized weight of every relevant check.

A result with coverage below 100 % is **Kontroll ikke fullført** / **Check not complete**, even if the completed checks score 100. The report also shows how many controls were completed, for example 5 of 7.

If any relevant check is Not checked or Not available, the numeric score is a preliminary result. Classification is not Optimal or God while coverage is below 100 %.

A category with no completed relevant check is **Ikke beregnet** / **Not calculated**. The same rule applies when a relevant check in that category is still Not checked. A healthy pending-reboot result does not score Windows updates 100/100 while the Windows update inventory is Not checked.

## Classification

Applied to a calculated System Health Score:

| Score | Classification |
|---|---|
| 95–100 | Optimal, only when coverage is 100 % |
| 80–94 | God / Good, only when coverage is 100 % |
| 60–79 | Bør følges opp / Should be followed up |
| 40–59 | Krever tiltak / Requires action |
| 0–39 | Kritisk / Critical |

## Critical override

A confirmed critical finding blocks overall status Optimal or God, regardless of the numeric score. Confirmed cases include:

- no active antivirus protection
- a relevant Windows Firewall profile turned off
- Windows without security support
- a critical disk failure
- confirmed missing critical security updates

Missing information is not classified as a confirmed critical failure. An unavailable antivirus read lowers coverage. It does not by itself force the critical override.

## System disk thresholds

Configurable in `HealthScorePolicy`:

- more than 20 % free: Tilfredsstillende
- 10–20 % free, or less than 10 GB free: Bør følges opp
- less than 10 % free: Krever tiltak

## Internet Performance Score

The existing UpdateExpress model is kept. Measured download and upload are divided by the number of people sharing the connection. Activity ratings for browsing, gaming, streaming, and video calls are converted to 0–100 and weighted 65 %. Stability is weighted 35 %, after a penalty when latency under load rises well above idle latency.

A score below 100 is not treated as a poor connection. Recommendations describe the measured jitter, packet loss, disconnects, or shared bandwidth. They do not ask the user to close a gap to 100/100.

A short test is not evidence of long-term stability. A latency spike is loaded latency more than 40 ms above idle latency. A disconnect is a failed stability sample after a successful one.

## Optional updates

Optional Windows updates do not reduce the System Health Score. Application updates that are available are a warning. Driver and firmware updates use the existing compatibility-filtered inventory.
