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

My laptop (Intel Core i7-12700H) kept spiking into the 90 °C range during builds and video encoding, and I wanted live package temperatures sitting directly on the Windows 11 taskbar without keeping a bulky hardware suite open. Most older tray tools still rely on `WinRing0` — which Windows Defender flags (`CVE-2020-14979`) — or hide per-core temps, NVMe heat, and runaway processes inside nested tree views.

`ThermoPulse` pairs `LibreHardwareMonitorLib` (`0.9.6`) with the signed [`PawnIO`](https://github.com/namazso/PawnIO) kernel driver, gives you a quick switch to disable Intel Turbo Boost (`99%` processor state cap) when things get too loud, and runs cleanly at ~0.15% CPU.

<p align="center">
  <img src="docs/assets/flyout-overview.png" width="210" alt="Dark mode overview" />
  &nbsp;
  <img src="docs/assets/flyout-light.png" width="210" alt="Light mode overview" />
  &nbsp;
  <img src="docs/assets/flyout-cores.png" width="210" alt="14-core P/E matrix" />
  &nbsp;
  <img src="docs/assets/flyout-settings.png" width="210" alt="Settings" />
</p>

## What it includes

- **Three tray icon styles**: `Badge`, `Minimal`, and `Arc` (240° gauge ring), rendered at `GetSystemMetrics(SM_CXSMICON)` with automatic dark/light taskbar contrast.

  <img src="docs/assets/tray-styles.png" height="44" alt="Tray icon styles: Badge, Minimal, and Arc" />

- **Taskbar pill**: fixed-width capsule anchored next to the clock (`°C`, 24-point sparkline, package watts) that stays above `Shell_TrayWnd` and hides automatically during fullscreen apps.
- **Click-through fullscreen mini-HUD (`Ctrl + Alt + H`)**: floating overlay (`WS_EX_TRANSPARENT`) showing CPU, watts, load, GPU, and NVMe SSD temps; unlock in Settings to drag it anywhere.
- **CPU Turbo cap & power plans**: toggle Windows power plans (*Balanced* ↔ *Quiet*) or cap `PROCTHROTTLEMAX` (`Turbo 100%` / `99% No Turbo` / `80% Eco`) straight from the flyout.
- **Thermal root-cause advisor**: detects proximity to `TjMax` throttling, high sustained wattage, or hot-at-low-power states (airflow cue).
- **Hybrid core matrix**: separates **P-Cores** and **E-Cores** and outlines the hottest core in real time.
- **Process actions**: right-click top CPU consumers to lower priority to `BelowNormal`, restore `Normal`, jump to the executable in Explorer, or end a runaway process.
- **Logs & HTML report**: logs spikes above `80 °C` to `%LocalAppData%\ThermoPulse\logs\` and exports standalone HTML reports with an inline SVG chart.
- **Bilingual & themed**: live switching between **Auto / FR / EN** and **Dark / Light / Auto**.

## Install

1. **Install the PawnIO driver** (needed on Windows 11 for CPU MSRs and NVMe SMART temperatures):

   ```powershell
   winget install namazso.PawnIO
   ```

2. **Download a release** from [Releases](https://github.com/HyMathew/ThermoPulse/releases):
   - `ThermoPulse-v1.2.0-win-x64.exe` — standalone single-file executable (no `.NET` install needed).
   - `ThermoPulse-v1.2.0-win-x64-portable.zip` — lightweight archive if you already have the `.NET 10 Desktop Runtime`.

3. **Run as Administrator**, or enable **Launch at startup (Admin)** inside **Settings** (or run [`scripts/install-autostart.ps1`](scripts/install-autostart.ps1)) to register a `HighestAvailable` Scheduled Task with no UAC prompts on future logins.

### Verify checksum & build provenance

Release artifacts carry both a `.sha256` file and a GitHub SLSA build provenance attestation (`actions/attest`):

```powershell
Get-FileHash .\ThermoPulse-v1.2.0-win-x64.exe -Algorithm SHA256
Get-Content .\ThermoPulse-v1.2.0-win-x64.exe.sha256

# Optional: verify SLSA provenance via GitHub CLI
gh attestation verify .\ThermoPulse-v1.2.0-win-x64.exe --owner HyMathew
```

## Shortcuts & CLI flags

| Input | Action |
| :--- | :--- |
| `Ctrl + Alt + T` | Toggle flyout (`Esc` closes) |
| `Ctrl + Alt + H` | Toggle fullscreen click-through mini-HUD |
| `--probe <out.json>` | Write one telemetry snapshot as JSON and exit |
| `--export-preview <dir>` | Render PNG previews from live sensors (`RenderTargetBitmap`) |

## Build & test

Requires Windows 10/11 (`x64`) and the [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0).

```powershell
dotnet format ThermoPulse.slnx --verify-no-changes
dotnet build ThermoPulse.slnx -c Release -p:TreatWarningsAsErrors=true
dotnet test ThermoPulse.slnx -c Release --collect:"XPlat Code Coverage"
```

Further technical notes are split into [`docs/ARCHITECTURE.md`](docs/ARCHITECTURE.md) and [`docs/TROUBLESHOOTING.md`](docs/TROUBLESHOOTING.md).

## License & governance

- [MIT License](LICENSE)
- [Contributing](CONTRIBUTING.md) · [Code of Conduct](CODE_OF_CONDUCT.md) · [Security Policy](SECURITY.md)
