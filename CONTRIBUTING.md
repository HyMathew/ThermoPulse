# Contributing

Contributions and bug reports are welcome, especially around sensor compatibility on AMD Ryzen, Intel Core Ultra, and multi-monitor high-DPI taskbar setups.

## Local setup

1. Install the [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0) on Windows 10/11 x64.
2. Install [PawnIO](https://github.com/namazso/PawnIO) if you want live hardware sensor reads (`winget install namazso.PawnIO`).
3. Run the test suite before opening a PR:

```powershell
dotnet test ThermoPulse.slnx -c Release
```

Keep formatting consistent with `.editorconfig` and verify `dotnet build -c Release -p:TreatWarningsAsErrors=true` passes cleanly.
