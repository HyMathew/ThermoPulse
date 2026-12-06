# Changelog

All notable changes to ThermoPulse are documented in this file.

## [1.1.0] - 2026-12-06

### Added
- GPU and NVMe SSD temperature telemetry (polled every 3 seconds to keep CPU overhead low), filtering out static NVMe warning/critical threshold sensors so real drive composite temps are reported.
- `ThermalAdvisor` single-line root-cause diagnostics (throttling proximity, high sustained wattage, hot at low power, top process attribution).
- Process actions in the top-processes context menu: lower priority to `BelowNormal`, restore `Normal`, open executable in Explorer, copy name, or terminate non-protected processes.
- Click-through fullscreen mini-HUD (`Ctrl+Alt+H`) with lock/unlock drag repositioning (`WS_EX_TRANSPARENT`).
- Global hotkey `Ctrl+Alt+T` to toggle the dashboard from anywhere.
- Bilingual UI (`Auto`, `FR`, `EN`) and Windows 11 `Dark` / `Light` / `Auto` theme parity.
- Two tray icon styles (`Badge` and `Minimal`) and an in-app GitHub Releases update checker.
- CodeQL, Dependabot, `SECURITY.md`, Winget manifest templates, and portable `.zip` release artifacts.

## [1.0.0] - 2026-12-06

### Added
- Initial public release: DPI-aware system tray numeric temperature icon, Windows 11 taskbar pill with 24-point sparkline, 240° radial gauge flyout, 14-core P-Core/E-Core heatmap, interactive 5-minute history chart, Windows power plan switcher, CSV spike logging, and silent Task Scheduler startup scripts.
