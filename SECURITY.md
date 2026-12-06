# Security Policy

## Supported Versions

| Version | Supported |
| ------- | --------- |
| 1.1.x   | Yes       |
| 1.0.x   | No        |

## Reporting a Vulnerability

If you find a security issue (for example in the Task Scheduler elevation helper, process priority actions, or update check), please open a private report via [GitHub Security Advisories](https://github.com/HyMathew/ThermoPulse/security/advisories/new) instead of a public issue.

## Hardware Driver Trust Boundary

`ThermoPulse` intentionally does **not** ship or load `WinRing0.sys` (`CVE-2020-14979`). Direct CPU/NVMe/GPU hardware reads rely on [`LibreHardwareMonitorLib`](https://github.com/LibreHardwareMonitor/LibreHardwareMonitor) paired with the signed [`PawnIO`](https://github.com/namazso/PawnIO) driver.

Release executables on GitHub are not signed with a commercial EV certificate, which is why Windows SmartScreen prompts on first run. Verify the attached `.sha256` checksum before running any downloaded binary.
