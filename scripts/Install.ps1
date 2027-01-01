$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
& (Join-Path $PSScriptRoot 'Build-Installer.ps1')
Start-Process -FilePath (Join-Path $root 'dist\Lume-Setup-x64.exe') -Wait
