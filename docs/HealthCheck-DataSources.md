# Health Check Data Sources

Health Report 2.0 reuses UpdateExpress readers. Collection is read-only. A failed reader marks that check **Ikke tilgjengelig** and does not stop the rest of the check. Missing values are not replaced with zero or an assumed healthy state.

## Existing inventory

| Check | Source |
|---|---|
| Windows updates, drivers, firmware | Existing Windows Update inventory and compatibility filtering |
| Application updates | Existing WinGet inventory |
| Disk reported health | `DriveHealthReader` |
| Windows lifecycle | Offline Microsoft lifecycle table in `WindowsSupportReader` |
| Internet connectivity | Existing TCP 443 probe |
| Internet performance | Existing UpdateExpress speed and stability test |
| Device identity | `MachineIdentityReader` |
| Processor, memory, firmware, thermal zones | `PcHardwareReader` |

Windows support status is not guessed. If the release is not in the built-in table, or the edition is LTSC, the check is not marked supported. ESU enrollment cannot be verified by this indicator and is not assumed.

## Extended security and hardware

| Check | Source | If it cannot be read |
|---|---|---|
| Antivirus | `Get-MpComputerStatus` and Windows Security Center | Ikke tilgjengelig |
| Firewall profiles and other firewall products | Existing firewall readers | Ikke tilgjengelig |
| Secure Boot | Secure Boot registry value | Ikke tilgjengelig |
| TPM | Existing TPM / firmware read | Ikke tilgjengelig |
| BitLocker / device encryption | `Win32_EncryptableVolume` | Ikke tilgjengelig. Often needs administrator rights. Not classified as critical. |
| UAC, SmartScreen | Policy and Explorer registry values | Ikke tilgjengelig |
| Memory Integrity, VBS | Device Guard registry values | Ikke tilgjengelig. Optional features that are off are warnings, not critical. |
| Windows Update service, Security Center service | Service state | Ikke tilgjengelig |
| Pending reboot | RebootRequired registry keys | Ikke tilgjengelig |
| System disk free space | `DriveInfo` | Ikke tilgjengelig |
| Battery | `Win32_Battery` and full-charge capacity | Ikke relevant when no battery is present. Health is full-charge capacity divided by design capacity. It is not estimated. |
| CPU temperature, GPU temperature, fan RPM | Thermal zone, graphics-driver performance data, and Win32_Fan when Windows reports a speed | Ikke tilgjengelig when Windows does not report the value. A missing fan or temperature reading does not lower the score. A confirmed high temperature does. On a virtual machine, physical fan speed and physical temperatures are normally unavailable, and that is not a hardware fault. |
| CPU usage, memory usage, disk usage, disk space | Processor performance counter, GlobalMemoryStatusEx, and DriveInfo | Ikke tilgjengelig when Windows does not report the value. High CPU, memory, or disk usage from one health refresh is information and does not reduce the score. Two samples inside that refresh are not sustained usage. Warning applies only when high usage is still present on a later refresh, separated in time from the first. Low system-disk space keeps the existing thresholds. |
| Tamper Protection | `Get-MpComputerStatus` | Ikke tilgjengelig when Defender does not report it. |
| Credential Guard | Device Guard registry | Ikke tilgjengelig when the value cannot be read. Off is a warning, not critical. |
| Cloud-delivered protection | `Get-MpComputerStatus` MAPSReporting | Ikke tilgjengelig when Defender is active and does not report it. Off is a warning, not critical. |
| Last quick scan, last full scan | `Get-MpComputerStatus` scan end times | Informasjon when Defender reports a time. Ikke tilgjengelig when Defender is active and the time is missing. A missing time lowers coverage. |
| Virtual machine | BIOS and model strings for Hyper-V, VMware, VirtualBox, QEMU/KVM | Enhetstype ukjent when the strings are inconclusive |
| Network details | Existing local network reader: adapter, link speed, gateway, DNS, addresses, Wi-Fi | Ikke tilgjengelig |

## Not collected

These values are marked Ikke tilgjengelig rather than estimated:

- Cloud-delivered protection and Defender scan times, unless `Get-MpComputerStatus` returns them.
- Detailed NVMe SMART attribute tables and SSD remaining life. Windows reported disk health is used. Life is not estimated.
- Physical CPU temperature, GPU temperature, fan speed, and SSD remaining life on a virtual machine.
- Expected ISP speed. No new external speed, IP, or ISP service was added.
- Third-party antivirus health beyond Windows Security Center. Registration alone is not treated as proof that signatures are current.
- Defender in passive mode is not a warning when Security Center reports another active product with current signatures.

## Virtual machines

Battery is Ikke relevant. Physical temperature and SSD life are Ikke tilgjengelig and are not scored. Missing physical SMART data is not reported as a hardware failure. Virtual TPM and Secure Boot are checked when Windows reports them.

## Privacy of collection

Technical failures are handled per check. The health check does not send measurements to a new service.
