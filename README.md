<p align="center">
  <img src="docs/assets/icon.png" width="76" height="76" alt="ThermoPulse icon" />
</p>

<h1 align="center">ThermoPulse</h1>

<p align="center">
  Lightweight Windows 11 taskbar CPU temperature monitor built for hot laptops and hybrid Intel CPUs.
</p>

<p align="center">
  <img src="docs/assets/taskbar-pill.png" height="34" alt="Taskbar pill showing 94°C, live sparkline, and 29W" />
</p>

---

My laptop (Intel Core i7-12700H) kept spiking into the 90 °C range during builds and video work, and I wanted the live package temperature sitting directly on the Windows 11 taskbar without opening a full hardware suite. Most older tray tools still bundle `WinRing0` — which Windows Defender now flags (`CVE-2020-14979`) — or hide per-core temps and offending processes behind awkward tree views.

`ThermoPulse` uses `LibreHardwareMonitorLib` (`0.9.6`) with the signed [`PawnIO`](https://github.com/namazso/PawnIO) kernel driver, stays out of Defender's way, and lets you see *why* your CPU is heating up in one click.

<p align="center">
  <img src="docs/assets/flyout-overview.png" width="380" alt="ThermoPulse overview flyout" />
  &nbsp;&nbsp;
  <img src="docs/assets/flyout-cores.png" width="380" alt="ThermoPulse 14-core P-Core and E-Core thermal matrix" />
</p>

## What it does

- **System tray badge**: crisp DPI-scaled numeric icon (`16×16` at 100%, `32×32` at 200%) with a bottom thermal accent strip and automatic dark/light taskbar contrast.
- **Taskbar pill**: fixed-width capsule anchored next to the notification area (`°C`, 24-point live sparkline, package watts), with automatic fullscreen hiding (`SHQueryUserNotificationState`) and right-click placement menu.
- **Overview flyout**: 240° radial gauge, session `Min / Avg / Max / Spikes`, 5-minute interactive chart (hover to inspect exact timestamp & temperature), and `ΔTjMax` thermal headroom.
- **Per-core thermal matrix**: groups hybrid **P-Cores** and **E-Cores** separately and highlights the hottest core.
- **Process culprit tracker**: live top CPU consumers with RAM tooltip and right-click *Open file location* in Explorer.
- **1-click power plan switch**: detects available Windows power plans via `powercfg` (e.g., *Balanced* ↔ *Quiet*) so you can throttle heat immediately without digging through Control Panel.
- **Spike CSV logger**: writes lightweight daily logs to `%LocalAppData%\ThermoPulse\logs\` whenever temperatures cross the hot threshold (`80 °C` by default).

## Install & run

1. **Install the PawnIO driver** (required on Windows 11 for CPU MSR thermal registers):

   ```powershell
   winget install namazso.PawnIO
   ```

2. **Download `ThermoPulse-v*-win-x64.exe`** from [Releases](https://github.com/HyMathew/ThermoPulse/releases) (single self-contained executable — no `.NET` install needed) and run it **as Administrator**.

   > **Note on SmartScreen & UAC**  
   > The release binary is not signed with a commercial EV certificate, so Windows SmartScreen will show a prompt on first launch (*More info → Run anyway*).  
   > To avoid UAC prompts on every boot, enable **Lancement au démarrage (Admin)** inside the **Réglages** tab (or run [`scripts/install-autostart.ps1`](scripts/install-autostart.ps1)), which registers a `HighestAvailable` Scheduled Task at logon.

## Windows 11 design notes

Windows 11 removed legacy `IDeskBand` taskbar toolbars, and normal `Topmost="True"` WPF windows routinely slip behind `Shell_TrayWnd` whenever you click the taskbar, open Start, or press `Win + D`. A few Win32 details make the pill behave predictably:

- `EnsureHandle()` runs in the constructor so `WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE` and `DWMWA_EXCLUDED_FROM_PEEK` (`12`) are applied before the first frame renders (preventing `(0, 0)` flashes on toggle).
- `GetWindow(hwnd, GW_OWNER)` also promotes WPF's hidden owner window to `HWND_TOPMOST`.
- `SetWinEventHook(EVENT_SYSTEM_FOREGROUND)` re-asserts `HWND_TOPMOST` when Explorer regains focus, and `TaskbarCreated` + `DisplaySettingsChanged` re-compute pixel coordinates via `SetWindowPos`.

## Build from source

Requires Windows 10/11 (`x64`) and the [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0).

```powershell
# Run unit tests
dotnet test ThermoPulse.slnx -c Release

# Build with warnings as errors
dotnet build ThermoPulse.slnx -c Release -p:TreatWarningsAsErrors=true

# Publish standalone single-file executable
dotnet publish ThermoPulse.App/ThermoPulse.App.csproj `
  -c Release -r win-x64 --self-contained true `
  -p:PublishSingleFile=true `
  -p:IncludeNativeLibrariesForSelfExtract=true `
  -p:EnableCompressionInSingleFile=true `
  -o ./publish
```

There is also a helper CLI flag `--probe <output.json>` that prints a single JSON telemetry snapshot and exits, which is handy for checking sensor compatibility on different CPUs.

## Known limitations

- **Windows x64 only**: hardware MSR polling relies on `PawnIO` and `LibreHardwareMonitorLib`.
- **Administrator privileges**: running as a standard user only shows CPU load and top processes; CPU package/core temperatures and watts require elevation.
- **UI language**: the app UI is currently in French; configuration lives in `%LocalAppData%\ThermoPulse\config.json`.

## License

[MIT](LICENSE)
