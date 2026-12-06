param(
    [Parameter(Mandatory = $true)]
    [string]$Version,

    [Parameter(Mandatory = $true)]
    [string]$Sha256
)

$ErrorActionPreference = "Stop"
$cleanVersion = $Version.TrimStart('v', 'V')
$wingetDir = Join-Path $PSScriptRoot "..\packaging\winget"

Get-ChildItem $wingetDir -Filter "*.yaml" | ForEach-Object {
    $content = Get-Content $_.FullName -Raw
    $content = $content -replace "PackageVersion:\s*[^\r\n]+", "PackageVersion: $cleanVersion"
    $content = $content -replace "v[0-9]+\.[0-9]+\.[0-9]+", "v$cleanVersion"
    $content = $content -replace "InstallerSha256:\s*[^\r\n]+", "InstallerSha256: $($Sha256.ToUpperInvariant())"
    Set-Content -Path $_.FullName -Value $content -NoNewline
}

Write-Host "Updated Winget manifests for v$cleanVersion with SHA256 $Sha256" -ForegroundColor Green
