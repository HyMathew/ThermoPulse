# Troubleshooting

## CPU temperature shows `--` / "Administrator rights required"

Intel and AMD thermal MSRs cannot be read from a standard user token on Windows 11.

1. Make sure [`PawnIO`](https://github.com/namazso/PawnIO) is installed:
   ```powershell
   winget install namazso.PawnIO
   ```
2. Run `ThermoPulse.exe` **as Administrator**, or enable **Launch at startup (Admin)** inside **Settings** (which registers a `HighestAvailable` Scheduled Task so Windows does not prompt for UAC on future logins).

## Tray icon is hidden behind the `^` overflow chevron

Windows 11 collapses newly registered tray icons into the overflow menu by default. Open the chevron (`^`), drag the ThermoPulse temperature badge onto the taskbar, or toggle it on under **Settings → Personalization → Taskbar → Other system tray icons**.

## Windows SmartScreen warning on first launch

GitHub Release binaries are not signed with a commercial EV certificate. Click **More info → Run anyway** on the first run, and optionally verify the `.sha256` file from the Release page beforehand:

```powershell
Get-FileHash .\ThermoPulse-v1.2.0-win-x64.exe -Algorithm SHA256
```

## Taskbar pill hides in games or fullscreen video

This is intentional (`SHQueryUserNotificationState`). Press `Ctrl + Alt + H` (or enable **Fullscreen mini-HUD** in Settings) to display the compact click-through OSD during fullscreen apps.

## NVMe temperature doesn't show up

If you run inside a VM, RAID array, or behind certain USB enclosures, SMART passthrough may be unavailable to `LibreHardwareMonitorLib`.
