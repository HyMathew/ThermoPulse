# Changelog

All notable changes to ThermoPulse are documented in this file.

## [1.4.0] - 2026-12-06

### Added
- **Auto-Turbo Guard (`AutoThermalGuard`)**: opt-in closed-loop thermal controller with hysteresis (`5` hot ticks -> `99%` No Turbo, `3` critical ticks -> `80%` Eco, `15` cool ticks below `Warm - 5°C` -> `100%` Turbo).
- **Loopback Metrics Server (`MetricsHttpServer`)**: zero-dependency `TcpListener` on `127.0.0.1:9182` serving OpenMetrics `/metrics`, JSON `/api/v1/snapshot`, and `/healthz`.
- **Diagnostics ZIP Bundle (`DiagnosticsBundleExporter`)**: packages sanitized config, JSON snapshot, HTML thermal report, and latest CSV spike log into `%LocalAppData%\ThermoPulse\exports\`.
- **Icon Studio Quick Presets** (`Obsidian`, `Cyan Arc`, `Flame`, `Thermo`) and CLI `--json` / `--version` flags plus automated `1280×640` `social-preview.png` generation.
- **DevSecOps CI/CD & Tests**: expanded to `81` tests (`79.6%` Core line coverage), added CycloneDX SBOM generation (`anchore/sbom-action`), NuGet vulnerability checks (`dotnet list package --vulnerable`), weekly `security-audit.yml`, and interactive `/metrics` + hysteresis simulators on GitHub Pages.

## [1.3.0] - 2026-12-06

### Added
- **Icon Studio (`Icons` tab)** in the flyout with real-time `64 / 32 / 16 px` previews against dark and light taskbars.
- Two new tray icon styles (`Pill` status capsule and `Thermometer` scaled mercury indicator) alongside `Badge`, `Minimal`, and `Arc`.
- Custom `#RRGGBB` accent color picker + presets, font selector (`Segoe UI`, `Consolas`, `Impact`), `°` degree symbol toggle, accent track toggle, and `.ico` / `.png` fallback icon import.
- Three taskbar pill density layouts (`Compact`, `Standard`, `Detailed`) adjustable live.
- Pure testable abstractions (`SensorAggregator`, `ICommandExecutor`, `ProcessCpuSampler.ComputeTopFromSamples`, HTTP handler injection in `UpdateCheckerService`) and STA WPF rendering tests (`76` total tests).
- GitHub Pages site (`docs/site/index.html`) with interactive Icon Studio simulator, HTML coverage reports (`ReportGenerator`), `CITATION.cff`, PR labeler, release drafter, and Scoop manifest.

## [1.2.0] - 2026-12-06

### Added
- Processor max-state toggle (`100% Turbo` / `99% No Turbo` / `80% Eco`) via `powercfg SUB_PROCESSOR PROCTHROTTLEMAX` to tame thermal spikes directly from the flyout.
- Self-contained HTML thermal diagnostic report export (`ThermalReportExporter`) with inline SVG curve, core table, and process breakdown.
- Third tray icon style (`Arc`: 240° gauge ring + live digits).
- `Escape` key shortcut to dismiss the flyout and accessibility labels on icon buttons.
- CI format verification (`dotnet format`), Cobertura coverage summary, single-file publish smoke check, SLSA build provenance attestation (`actions/attest@v4`), `CODE_OF_CONDUCT.md`, `docs/ARCHITECTURE.md`, and `docs/TROUBLESHOOTING.md`.

### Fixed
- Full Light / Dark theme contrast parity across `GhostBtn`, `TopProcessesList`, `CoreMatrix`, `TaskbarPillWindow`, and `HudOverlayWindow` via `DynamicResource` brushes.
- Reduced per-tick brush allocations by freezing shared WPF `SolidColorBrush` instances and performing a post-discovery GC pass.

## [1.1.0] - 2026-12-06

### Added
- GPU and NVMe SSD temperature telemetry (polled every 3 seconds), filtering out static NVMe warning/critical thresholds.
- `ThermalAdvisor` root-cause diagnostic line and process priority/termination actions.
- Click-through fullscreen mini-HUD (`Ctrl+Alt+H`) and global dashboard hotkey (`Ctrl+Alt+T`).
- Bilingual UI (`Auto`, `FR`, `EN`), Dark/Light theme switcher, and GitHub Releases update checker.

## [1.0.0] - 2026-12-06

### Added
- Initial public release with DPI-scaled tray icon, Windows 11 taskbar pill, 240° radial gauge flyout, 14-core P/E matrix, 5-minute interactive chart, power plan switcher, and CSV spike logging.
