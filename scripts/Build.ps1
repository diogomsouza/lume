$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
Push-Location -LiteralPath $root
try {
    dotnet restore Lume.slnx --locked-mode
    if ($LASTEXITCODE -ne 0) { throw 'Failed to restore dependencies.' }

    dotnet build src\Lume.Fans\Lume.Fans.csproj -c Release --no-restore
    if ($LASTEXITCODE -ne 0) { throw 'Failed to build the fan control service.' }

    dotnet test tests\Lume.Tests\Lume.Tests.csproj -c Release --no-restore
    if ($LASTEXITCODE -ne 0) { throw 'Protocol tests failed.' }

    if (Get-Process -Name Lume -ErrorAction SilentlyContinue | Where-Object Path -eq "$root\app\Lume.exe") {
        throw 'Right-click the Lume tray icon and choose Exit before publishing.'
    }

    dotnet publish src\Lume\Lume.csproj -c Release --no-restore -o app
    if ($LASTEXITCODE -ne 0) { throw 'Failed to publish Lume.' }
    Set-Content -LiteralPath 'app\Lume.portable' -Value '' -NoNewline
}
finally {
    Pop-Location
}
