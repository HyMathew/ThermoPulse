param(
    [string]$SourceBinDir = (Join-Path $PSScriptRoot "..\publish"),
    [string]$ProbeOutput = ""
)

$ErrorActionPreference = "Stop"

$principal = New-Object Security.Principal.WindowsPrincipal([Security.Principal.WindowsIdentity]::GetCurrent())
if (-not $principal.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)) {
    $argList = "-NoProfile -ExecutionPolicy Bypass -File `"$PSCommandPath`" -SourceBinDir `"$SourceBinDir`""
    if (-not [string]::IsNullOrWhiteSpace($ProbeOutput)) {
        $argList += " -ProbeOutput `"$ProbeOutput`""
    }
    Start-Process -FilePath "powershell.exe" -ArgumentList $argList -Verb RunAs -Wait
    exit $LASTEXITCODE
}

$resolvedSource = (Resolve-Path $SourceBinDir).Path
$installDir = Join-Path $env:LOCALAPPDATA "ThermoPulse\app"
$exePath = Join-Path $installDir "ThermoPulse.exe"

if (-not (Test-Path (Join-Path $resolvedSource "ThermoPulse.exe"))) {
    throw "ThermoPulse.exe introuvable dans '$resolvedSource'. Compilez d'abord en mode Release."
}

# Stop running instance before updating binaries
Get-Process -Name "ThermoPulse" -ErrorAction SilentlyContinue | Stop-Process -Force -ErrorAction SilentlyContinue
Start-Sleep -Milliseconds 400

New-Item -ItemType Directory -Force -Path $installDir | Out-Null
Remove-Item -Path (Join-Path $installDir "*") -Recurse -Force -ErrorAction SilentlyContinue
Copy-Item -Path (Join-Path $resolvedSource "*") -Destination $installDir -Recurse -Force

$currentUser = [System.Security.Principal.WindowsIdentity]::GetCurrent().Name
$taskName = "ThermoPulse"
$action = New-ScheduledTaskAction -Execute $exePath -WorkingDirectory $installDir
$trigger = New-ScheduledTaskTrigger -AtLogOn -User $currentUser
$settings = New-ScheduledTaskSettingsSet `
    -AllowStartIfOnBatteries `
    -DontStopIfGoingOnBatteries `
    -ExecutionTimeLimit ([TimeSpan]::Zero) `
    -MultipleInstances IgnoreNew `
    -StartWhenAvailable

$taskPrincipal = New-ScheduledTaskPrincipal -UserId $currentUser -LogonType Interactive -RunLevel Highest

Register-ScheduledTask -TaskName $taskName -Action $action -Trigger $trigger -Settings $settings -Principal $taskPrincipal -Force -ErrorAction Stop | Out-Null

if (-not [string]::IsNullOrWhiteSpace($ProbeOutput)) {
    & $exePath --probe $ProbeOutput
}

Start-ScheduledTask -TaskName $taskName -ErrorAction Stop

Write-Host "ThermoPulse installe dans '$installDir' et demarre avec elevation silencieuse." -ForegroundColor Green
