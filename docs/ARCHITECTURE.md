# Architecture

ThermoPulse splits hardware polling and state logic (`ThermoPulse.Core`) from Win32/WPF presentation (`ThermoPulse.App`) so core thermal rules, history buffers, power-plan parsers, layout math, and report exports can be unit-tested without starting a window.

## Project layout

- `ThermoPulse.Core` — `LibreHardwareThermalProvider`, `ThermalHistoryBuffer`, `ThermalClassifier`, `ThermalAdvisor`, `ProcessCpuSampler`, `ProcessControlService`, `PowerPlanService`, `SpikeLogger`, `ThermalReportExporter`, `AutoStartService`, `UpdateCheckerService`, `ConfigService`.
- `ThermoPulse.App` — `App` (tray lifecycle, polling loop, `WM_HOTKEY` host), `TrayIconRenderer`, `TaskbarPillWindow`, `HudOverlayWindow`, `FlyoutWindow`, `ThermalArcGauge`, `LocalizationService`, `ThemeService`, `NativeMethods`.
- `ThermoPulse.Tests` — xUnit suite covering all pure core services, GDI icon handle disposal, Win11 layout clamping, and localization key parity.

## Polling & overhead

`LibreHardwareThermalProvider` reads CPU package/core temperatures, power, load, and clocks on every tick (`1000 ms` default). Secondary devices (GPU and NVMe SMART temperatures) are polled every `3 s` and cached between ticks to keep CPU overhead around `0.15%–0.2%`.

For NVMe drives, `SelectStorageTemperature` discards static threshold descriptors (`Warning Temperature`, `Critical Temperature`) so only real drive/composite temperatures appear.

## Taskbar Z-order & GDI lifecycle

- `TrayIconRenderer` renders at `GetSystemMetrics(SM_CXSMICON)` and frees the temporary `HICON` via `DestroyIcon` immediately after cloning into a managed `Icon`. The previous tray `Icon` is disposed on every tick.
- `TaskbarPillWindow` creates its HWND (`EnsureHandle()`) in the constructor so `WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE` and `DWMWA_EXCLUDED_FROM_PEEK` apply before the first `Show()`.
- `SetWinEventHook(EVENT_SYSTEM_FOREGROUND)` re-asserts `HWND_TOPMOST` when `Shell_TrayWnd` or Start takes focus, and `PillLayoutCalculator` clamps coordinates in physical device pixels.
