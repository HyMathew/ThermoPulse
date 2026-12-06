<p align="center">
  <img src="docs/assets/icon.png" width="76" height="76" alt="ThermoPulse icon" />
</p>

<h1 align="center">ThermoPulse</h1>

<p align="center">
  Windows 11 taskbar CPU, GPU &amp; NVMe thermal monitor built for hot laptops and hybrid Intel CPUs.
</p>

<p align="center">
  <a href="https://github.com/HyMathew/ThermoPulse/actions/workflows/ci.yml"><img src="https://github.com/HyMathew/ThermoPulse/actions/workflows/ci.yml/badge.svg" alt="CI"></a>
  <a href="https://github.com/HyMathew/ThermoPulse/actions/workflows/codeql.yml"><img src="https://github.com/HyMathew/ThermoPulse/actions/workflows/codeql.yml/badge.svg" alt="CodeQL"></a>
  <a href="https://github.com/HyMathew/ThermoPulse/releases/latest"><img src="https://img.shields.io/github/v/release/HyMathew/ThermoPulse?color=0ea5e9&label=release" alt="Latest release"></a>
  <a href="LICENSE"><img src="https://img.shields.io/badge/license-MIT-64748b" alt="MIT License"></a>
</p>

<p align="center">
  <img src="docs/assets/taskbar-pill.png" height="34" alt="Taskbar pill showing temperature, live sparkline, and watts" />
  &nbsp;&nbsp;
  <img src="docs/assets/hud-osd.png" height="34" alt="Click-through fullscreen mini-HUD" />
</p>

---

My laptop (Intel Core i7-12700H) kept hitting 90 °C+ during builds and video encoding, and I wanted live temperatures sitting directly on the Windows 11 taskbar without keeping a heavy hardware suite open. Most older tray tools still rely on `WinRing0` — which Windows Defender now flags (`CVE-2020-14979`) — or bury per-core temperatures and CPU hogs inside nested tree views.

`ThermoPulse` pairs `LibreHardwareMonitorLib` (`0.9.6`) with the signed [`PawnIO`](https://github.com/namazso/PawnIO) kernel driver, stays clean against Defender, and shows *why* your machine is heating up in one click (or `Ctrl + Alt + T`).

<p align="center">
  <img src="docs/assets/flyout-overview.png" width="275" alt="Overview tab" />
  &nbsp;
  <img src="docs/assets/flyout-cores.png" width="275" alt="14-core P/E thermal matrix" />
  &nbsp;
  <img src="docs/assets/flyout-settings.png" width="275" alt="Settings tab" />
</p>

## Features

- **System tray icon**: DPI-scaled numeric readout (`Badge` or `Minimal` style) with a bottom thermal strip and automatic dark/light taskbar contrast.
- **Taskbar pill**: fixed-width capsule anchored next to the notification area (`°C`, 24-point sparkline, package watts) that auto-hides in fullscreen (`SHQueryUserNotificationState`).
- **Fullscreen mini-HUD (`Ctrl + Alt + H`)**: click-through floating overlay (`WS_EX_TRANSPARENT`) showing CPU, watts, load, GPU, and NVMe SSD temps; unlock in Settings to drag it anywhere.
- **Thermal root-cause advisor**: flags proximity to `TjMax` throttling, sustained high wattage, or high temps at low wattage (dust/airflow cue).
- **Hybrid core matrix**: separates **P-Cores** and **E-Cores** and outlines the hottest core in real time.
- **Process controls**: live top CPU processes with RAM tooltip; right-click to lower priority (`BelowNormal`), open the executable folder in Explorer, or end a runaway task.
- **1-click power plan switch**: detects Windows power plans via `powercfg` (e.g. *Balanced* ↔ *Quiet*) so you can cut heat immediately.
- **Bilingual & themed**: switches live between **English / French / Auto** and **Dark / Light / Auto**.
- **CSV spike logs & updates**: logs spikes above `80 °C` to `%LocalAppData%\ThermoPulse\logs\` and checks GitHub Releases on demand.

## Architecture

```mermaid
flowchart LR
    HW["Intel / AMD CPU · GPU · NVMe"] --> PawnIO["PawnIO Driver (Signed)"]
    PawnIO --> LHM["LibreHardwareMonitorLib 0.9.6"]
    LHM --> Core["ThermoPulse.Core"]
    Core --> Advisor["ThermalAdvisor & ProcessControl"]
    Core --> Tray["Tray Badge / Minimal"]
    Core --> Pill["Taskbar Pill (SetWinEventHook)"]
    Core --> HUD["Click-Through HUD (WS_EX_TRANSPARENT)"]
    Core --> Flyout["WPF Acrylic Flyout (Ctrl+Alt+T)"]
```

## Install

1. **Install the PawnIO driver** (needed on Windows 11 to read CPU MSRs and NVMe SMART temperatures):

   ```powershell
   winget install namazso.PawnIO
   ```

2. **Download a build** from [Releases](https://github.com/HyMathew/ThermoPulse/releases):
   - `ThermoPulse-v*-win-x64.exe` — standalone single-file executable (no `.NET` install required).
   - `ThermoPulse-v*-win-x64-portable.zip` — lightweight archive if you already have the `.NET 10 Desktop Runtime`.

3. **Run as Administrator**, or enable **Launch at startup (Admin)** inside **Settings** (or run [`scripts/install-autostart.ps1`](scripts/install-autostart.ps1)) to register a `HighestAvailable` Scheduled Task with zero UAC popups on boot.

### Verify release checksum (optional)

```powershell
Get-FileHash .\ThermoPulse-v1.1.0-win-x64.exe -Algorithm SHA256
Get-Content .\ThermoPulse-v1.1.0-win-x64.exe.sha256
```

> **SmartScreen note**: Release binaries are not signed with a commercial EV certificate, so Windows SmartScreen prompts once on first launch (*More info → Run anyway*).

## Keyboard shortcuts & CLI flags

| Input | Action |
| :--- | :--- |
| `Ctrl + Alt + T` | Toggle flyout dashboard |
| `Ctrl + Alt + H` | Toggle fullscreen mini-HUD |
| `--probe <out.json>` | Dump one telemetry snapshot as JSON and exit |
| `--export-preview <dir>` | Render PNG previews from live sensors (`RenderTargetBitmap`) |

## Windows 11 taskbar notes

Windows 11 removed legacy `IDeskBand` toolbars, and ordinary `Topmost="True"` WPF windows drop behind `Shell_TrayWnd` when you click the taskbar or press `Win + D`. A few Win32 calls keep the pill reliable:

- `EnsureHandle()` runs in the constructor so `WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE` and `DWMWA_EXCLUDED_FROM_PEEK` (`12`) apply before any frame renders, avoiding `(0, 0)` flashes on toggle.
- `GetWindow(hwnd, GW_OWNER)` also promotes WPF's hidden owner window to `HWND_TOPMOST`.
- `SetWinEventHook(EVENT_SYSTEM_FOREGROUND)` re-asserts `HWND_TOPMOST` when Explorer takes focus, while `TaskbarCreated` and `DisplaySettingsChanged` recompute pixel coordinates atomically via `SetWindowPos`.

## Build from source

Requires Windows 10/11 (`x64`) and the [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0).

```powershell
dotnet test ThermoPulse.slnx -c Release
dotnet build ThermoPulse.slnx -c Release -p:TreatWarningsAsErrors=true

dotnet publish ThermoPulse.App/ThermoPulse.App.csproj `
  -c Release -r win-x64 --self-contained true `
  -p:PublishSingleFile=true `
  -p:IncludeNativeLibrariesForSelfExtract=true `
  -p:EnableCompressionInSingleFile=true `
  -o ./publish
```

## Known limitations

| Mode | CPU Load & Top Processes | CPU Package / Core Temps & Watts | NVMe SMART Temp |
| :--- | :---: | :---: | :---: |
| Standard user | Yes | No (requires elevation) | No |
| Elevated + PawnIO | Yes | Yes | Yes |

- Windows x64 only.
- Integrated GPUs (like Intel Iris Xe) share the CPU die and do not report a separate GPU temperature sensor; discrete NVIDIA/AMD GPUs display automatically when present.
- NVMe warning/critical threshold descriptors are filtered out so only actual composite/sensor drive temperatures appear.

## Contributing & Security

- Bug reports and PRs are welcome — see [CONTRIBUTING.md](CONTRIBUTING.md).
- For security reports, see [SECURITY.md](SECURITY.md).
- Licensed under [MIT](LICENSE).
