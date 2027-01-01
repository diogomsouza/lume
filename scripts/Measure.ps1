$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$exe = Join-Path $root 'app\Lume.exe'
if (Get-Process -Name Lume -ErrorAction SilentlyContinue | Where-Object { $_.Path -eq $exe -and $_.MainWindowHandle -ne 0 }) {
    throw 'Close the Lume window before starting the measurement.'
}

function Invoke-LumeCommand([string[]] $parameters) {
    $process = Start-Process -FilePath $exe -WindowStyle Hidden -ArgumentList $parameters -PassThru -Wait
    if ($process.ExitCode -ne 0) {
        throw (Get-Content -Raw -LiteralPath "$root\data\ultima-execucao.txt")
    }
}

Invoke-LumeCommand @('--stop')
try {
    foreach ($mode in 4, 5, 13) {
        Write-Output "Measuring effect $mode..."
        Invoke-LumeCommand @('--measure', "$mode")
        Get-Content -Raw -LiteralPath "$root\data\medicao-$mode.json"
    }
}
finally {
    Start-Process -FilePath $exe -ArgumentList '--restore' -WindowStyle Hidden
}
