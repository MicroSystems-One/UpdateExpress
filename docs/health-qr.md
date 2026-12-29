# Health report QR payload

The finished health report can show one QR code on the in-app Helsesjekk view. The code carries a compact snapshot of scores, check statuses, and selected identity and measured values so another app, such as Time Manager, can read the same report. The health PDF does not print a QR code.

The Updates front page shows a separate identity QR with prefix `UEID1:`. That format is in [`docs/identity-qr.md`](identity-qr.md).

The in-app QR is closed when the finished report opens. On the finished report, **Vis QR-kode** / **Show QR code** sits on the top action row, immediately to the left of **Oppdater status** / **Refresh status**. That button shows the code. The same button then reads **Skjul QR-kode** / **Hide QR code** and closes the code again. The page title and info icon stay in place. The action row with **Vis QR-kode** / **Show QR code**, **Oppdater status** / **Refresh status**, **Lagre som PDF** / **Save as PDF**, and **Skriv ut** / **Print** stays in place.

The payload is not a URL. It is a versioned text string: the prefix `UEHR1:` followed by compact JSON with no extra spaces.

Health checks stay read-only. The QR is built from the same `HealthAssessmentSnapshot` as the report. The stored list of earlier internet measurements is not included. Empty optional values are omitted.

## Identifying information

The health check reads the same firmware identity as the overview, including the machine serial, product number, and model. On a detected virtual machine with no firmware serial, that serial field is the stable SMBIOS UUID. The in-app QR includes identifying fields when those values are present. The finished health-report screen lists the device name, manufacturer, and model. The overview and This PC show the serial.

A PDF follows the **Identifying information** choice in the generate dialog. When that choice is off, these keys are omitted:

- `deviceName`
- `serialNumber`
- `manufacturer`
- `productNumber`
- `model`
- `ipAddress`

When a value is empty, or is the placeholder `—`, that key is omitted. The Windows device name is not written in `serialNumber`. `ipAddress` is the local IP from the health report. The public WAN address is not included.

Operating system, BIOS version, RAID, measured check values, antivirus, and firewall status are not identifying fields. They stay in the QR when identifying information is off.

## Size rule

The encoder uses QR error correction M. A single QR holds at most 2331 UTF-8 bytes at version 40.

The payload always keeps scores and check statuses. When an internet test is on the report, the latest test is added only if the full string still fits in 2331 bytes. If those internet details would push the payload past that limit, they are omitted. Earlier measurements are never added.

When the in-app QR is visible, it is drawn from the generated matrix at a whole number of physical pixels per module, at least 1 and preferably 2, and no wider than 400 DIP. The quiet zone stays 4 modules. The image is not forced into a fixed 132-pixel square. Click the visible code to open an enlarged scan view. The payload format and keys are unchanged.

## Fields

| Field | Type | Meaning |
|---|---|---|
| prefix | text | Always `UEHR1:`. The JSON object follows immediately. |
| `v` | integer | Format version. Current value `1`. |
| `reportId` | string | Report id, for example `HR2-20261223-151311`. |
| `generatedAt` | string | Local report time, `yyyy-MM-ddTHH:mm:ss`. |
| `appVersion` | string | Update Express version that built the report. |
| `deviceName` | string | Present only when the report includes identifying information. |
| `serialNumber` | string | Machine serial from `HealthMachineIdentity.SerialNumber`. Present only when the report includes identifying information and the serial is not empty. On a detected virtual machine with no firmware serial, this is the SMBIOS UUID. |
| `manufacturer` | string | `HealthMachineIdentity.Manufacturer`. Present only when the report includes identifying information. |
| `productNumber` | string | `HealthMachineIdentity.ProductNumber`. Present only when the report includes identifying information. |
| `model` | string | `HealthMachineIdentity.Model`. Present only when the report includes identifying information. |
| `ipAddress` | string | Local IP from `HealthMachineIdentity.LocalIp`. Present only when the report includes identifying information. |
| `operatingSystem` | string | Windows version from `HealthMachineIdentity.WindowsVersion`, for example `Windows 11 Pro 24H2` or `Windows Server 2022 Standard`. |
| `windowsServer` | boolean | `true` when `operatingSystem` names Windows Server. `false` for a Windows client. Omitted when the Windows version is unknown. |
| `biosVersion` | string | BIOS/UEFI version from `HealthHardwareSnapshot.BiosVersion`. |
| `raidFound` | boolean | `true` when a collected disk bus, media type, name, model, or firmware interface names RAID. `false` when disks were inspected and none named RAID. Omitted when the report has no disk identity to inspect. The health report has no separate RAID check. |
| `systemHealthScore` | integer or null | System Health Score, 0–100, or null when not calculated. |
| `coveragePercent` | integer | Health Check Coverage, rounded to a whole percent as shown on the report. |
| `completedCount` | integer | Completed relevant checks. |
| `relevantCount` | integer | Relevant checks. |
| `overallStatus` | string | `HealthOverallStatus` name: `NotCalculated`, `CheckIncomplete`, `Optimal`, `Good`, `FollowUp`, `ActionRequired`, `Critical`. |
| `cpuTempC` | number | CPU temperature in °C, from the hardware snapshot or the `hw-cpu-temp` measured value. |
| `gpuTempC` | number | GPU temperature in °C, from the hardware snapshot or the `hw-gpu-temp` measured value. |
| `diskTempC` | number | Highest reported disk temperature in °C. |
| `cpuUsagePercent` | number | CPU usage percent. |
| `memoryUsagePercent` | number | Memory usage percent. |
| `diskUsagePercent` | number | System volume usage percent, from the C: volume reading or the `hw-disk-usage` measured value. |
| `diskFreePercent` | number | System volume free space percent, from the C: volume reading or the `hw-disk-space` measured value. |
| `windowsUpdateResult` | string | Measured Windows Update result, for example `Up to date`, `Updates available`, `Critical updates missing`, `Not checked`. |
| `driverFirmwareResult` | string | Measured driver and firmware update result from the `driver-updates` check. The health report has one combined driver and firmware result, not a separate firmware-only result. |
| `antivirusProduct` | string | Antivirus product name from the security snapshot, or from the antivirus check when that measured value is a product name. |
| `antivirusUpdatedToday` | boolean | `true` when antivirus definitions were updated on the same local date as the report. Present only when the signature update time was read. |
| `antivirusUpdatedAt` | string | Signature update time, `yyyy-MM-ddTHH:mm:ss`. Present only when that time was read. Third-party antivirus registration does not supply this time. |
| `firewallStatus` | string | Local firewall result: `On`, `Firewall off`, `Partially verified`, or `Unknown`. |
| `categories` | array | Category scores in report order. |
| `categories[].id` | string | `Security`, `WindowsUpdates`, `Hardware`, `ApplicationUpdates`, `DriversFirmware`. |
| `categories[].score` | integer or null | Category score, or null when not calculated. |
| `checks` | array | One pair per check on this report: `[id, status]`. |
| `checks[][0]` | string | Stable check id, for example `sec-antivirus`. |
| `checks[][1]` | string | `HealthCheckStatus` name: `Healthy`, `Warning`, `Critical`, `NotChecked`, `NotAvailable`, `NotApplicable`, `Information`. |
| `internet` | object | Present only when this report includes an internet test and the details still fit. |
| `internet.score` | integer | Current Internet Performance Score. |
| `internet.status` | string | English status key already used by the internet assessment. |
| `internet.downloadMbps` | number or null | Current download measurement. |
| `internet.uploadMbps` | number or null | Current upload measurement. |
| `internet.idlePingMs` | number or null | Response time without load. |
| `internet.downloadLatencyMs` | number or null | Response time during download. |
| `internet.uploadLatencyMs` | number or null | Response time during upload. |
| `internet.jitterMs` | number or null | Variation in response time. |
| `internet.lossPercent` | number or null | Packet loss. |
| `internet.disconnectCount` | integer | Connection interruptions on the current test. |
| `internet.spikeCount` | integer | Delay spikes on the current test. |
| `internet.employeeCount` | integer | Users sharing this network for the current test. |
| `internet.measuredAt` | string | Time of the current internet test, `yyyy-MM-ddTHH:mm:ss`. |

The payload does not include descriptions or recommendations for every check. It does not include the last 5 internet measurements.

PDF section choices can remove checks from the snapshot. The QR lists the checks that remain on that report. Hardware and security values that the chosen sections removed are omitted.

## Example

```
UEHR1:{"v":1,"reportId":"HR2-20261223-151311","generatedAt":"2026-12-23T15:13:11","appVersion":"0.7.3.9","deviceName":"WINDOWS11-VM-01","serialNumber":"PF3ABC12","manufacturer":"Lenovo","productNumber":"21HM","model":"ThinkPad","ipAddress":"10.0.0.2","operatingSystem":"Windows 11 Pro 26H2","windowsServer":false,"biosVersion":"N3MET32W","raidFound":false,"systemHealthScore":99,"coveragePercent":70,"completedCount":14,"relevantCount":22,"overallStatus":"CheckIncomplete","cpuUsagePercent":12,"memoryUsagePercent":39,"diskUsagePercent":54,"diskFreePercent":46,"windowsUpdateResult":"Up to date","driverFirmwareResult":"Not checked","antivirusProduct":"Microsoft Defender Antivirus","antivirusUpdatedToday":true,"antivirusUpdatedAt":"2026-12-23T06:30:23","firewallStatus":"On","categories":[{"id":"Security","score":98},{"id":"WindowsUpdates","score":null},{"id":"Hardware","score":100},{"id":"ApplicationUpdates","score":100},{"id":"DriversFirmware","score":null}],"checks":[["sec-antivirus","Healthy"],["firewall","Healthy"],["windows-updates","NotChecked"]],"internet":{"score":89,"status":"Good for shared use","downloadMbps":126.24,"uploadMbps":136.02,"idlePingMs":5.4,"downloadLatencyMs":27,"uploadLatencyMs":33,"jitterMs":12.4,"lossPercent":0,"disconnectCount":0,"spikeCount":22,"employeeCount":1,"measuredAt":"2026-12-23T15:12:40"}}
```

An anonymized PDF uses the same JSON without `deviceName`, `serialNumber`, `manufacturer`, `productNumber`, `model`, and `ipAddress`. When the machine serial is empty, the identified payload also omits `serialNumber`.
