$ErrorActionPreference = "Stop"

$principal = New-Object Security.Principal.WindowsPrincipal([Security.Principal.WindowsIdentity]::GetCurrent())
if (-not $principal.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)) {
    Start-Process -FilePath "powershell.exe" -ArgumentList "-NoProfile -ExecutionPolicy Bypass -File `"$PSCommandPath`"" -Verb RunAs -Wait
    exit $LASTEXITCODE
}

Get-Process -Name "ThermoPulse" -ErrorAction SilentlyContinue | Stop-Process -Force -ErrorAction SilentlyContinue

if (Get-ScheduledTask -TaskName "ThermoPulse" -ErrorAction SilentlyContinue) {
    Unregister-ScheduledTask -TaskName "ThermoPulse" -Confirm:$false
    Write-Host "Tache planifiee 'ThermoPulse' supprimee." -ForegroundColor Yellow
} else {
    Write-Host "Aucune tache planifiee 'ThermoPulse' trouvee." -ForegroundColor Cyan
}
