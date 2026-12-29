# PC identity QR payload

The Updates front page shows one identity QR after the firmware identity read finishes. The code does not need a health check. It carries the machine values Time Manager can use to add this PC to a customer equipment list.

The QR stays off the health PDF.

The payload is not a URL. It is a versioned text string: the prefix `UEID1:` followed by compact JSON with no extra spaces. Time Manager tells this code apart from the health-report QR, which uses `UEHR1:`.

The serial is omitted until the CIM identity read finishes. The immediate registry read (`ReadFast`) leaves the serial empty. Empty values, the placeholder `—`, OEM filler serials, and the Windows device name are omitted. The Windows device name is never written in `serialNumber`. When the firmware serial is missing and the machine is a detected virtual machine, the serial field uses the stable SMBIOS UUID. A physical PC with no serial stays empty. Health scores, coverage, check statuses, and report ids are not included.

## Fields

| Field | Type | Meaning |
|---|---|---|
| prefix | text | Always `UEID1:`. The JSON object follows immediately. |
| `deviceName` | string | Windows device name. |
| `serialNumber` | string | Machine serial after the CIM read. Present only when the serial is real. On a detected virtual machine with no firmware serial, this is the SMBIOS UUID. |
| `manufacturer` | string | Manufacturer. |
| `productNumber` | string | Product number. |
| `model` | string | Model. |
| `ipAddress` | string | Local IP. The public WAN address is not included. |
| `operatingSystem` | string | Windows version, for example `Windows 11 Pro 26H2` or `Windows Server 2022 Standard`. |
| `windowsServer` | boolean | `true` when `operatingSystem` names Windows Server. `false` for a Windows client. Omitted when the Windows version is unknown. |

No other keys are written.

## Example

```
UEID1:{"deviceName":"WIN11PRO-01","serialNumber":"2194c1c4-4233-4a3c-9bf5-c6aea805e08b","manufacturer":"innotek GmbH","productNumber":"VirtualBox","model":"VirtualBox","ipAddress":"10.0.2.15","operatingSystem":"Windows 11 Pro 26H2","windowsServer":false}
```

When the machine serial is empty or a placeholder, the payload omits `serialNumber`. A detected virtual machine with no firmware serial still writes `serialNumber` when a stable SMBIOS UUID is available.
