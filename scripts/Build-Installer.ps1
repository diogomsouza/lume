param([string] $Compiler)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
Push-Location -LiteralPath $root
try {
    if (!$Compiler) {
        $Compiler = @(
            "$env:LOCALAPPDATA\Programs\Inno Setup 6\ISCC.exe"
            "$([Environment]::GetFolderPath('ProgramFilesX86'))\Inno Setup 6\ISCC.exe"
        ) | Where-Object { Test-Path -LiteralPath $_ -PathType Leaf } | Select-Object -First 1
    }
    if (!$Compiler) { throw 'Use -Compiler to specify the path to ISCC.exe from Inno Setup 6.' }

    # Setup runs offline on the target PC. Always verify the package, even when cached.
    $pawnVersion = '2.2.0'
    $pawnHash = '1F519A22E47187F70A1379A48CA604981C4FCF694F4E65B734AAA74A9FBA3032'
    $pawnFolder = Join-Path $root "installer\obj\pawnio\$pawnVersion"
    $pawnSetup = Join-Path $pawnFolder 'PawnIO_setup.exe'
    if (!(Test-Path -LiteralPath $pawnFolder)) {
        New-Item -ItemType Directory -Path $pawnFolder | Out-Null
    }
    $source = $pawnSetup
    try {
        if (!(Test-Path -LiteralPath $pawnSetup -PathType Leaf)) {
            $source = Join-Path $pawnFolder "$([guid]::NewGuid()).exe"
            $url = "https://github.com/namazso/PawnIO.Setup/releases/download/$pawnVersion/PawnIO_setup.exe"
            Invoke-WebRequest -Uri $url -OutFile $source -UseBasicParsing -TimeoutSec 90
        }
        if ((Get-FileHash -LiteralPath $source -Algorithm SHA256).Hash -ne $pawnHash) {
            throw "SHA-256 mismatch for the official PawnIO $pawnVersion package."
        }
        $signature = Get-AuthenticodeSignature -LiteralPath $source
        if ($signature.Status -ne 'Valid') {
            throw "Invalid PawnIO signature. $($signature.StatusMessage)"
        }
        if ($source -ne $pawnSetup) {
            Move-Item -LiteralPath $source -Destination $pawnSetup
        }
    }
    finally {
        if ($source -ne $pawnSetup -and (Test-Path -LiteralPath $source -PathType Leaf)) {
            Remove-Item -LiteralPath $source
        }
    }

    dotnet restore Lume.slnx --locked-mode
    if ($LASTEXITCODE -ne 0) { throw 'Failed to restore dependencies.' }
    dotnet test tests\Lume.Tests\Lume.Tests.csproj -c Release --no-restore
    if ($LASTEXITCODE -ne 0) { throw 'Tests failed.' }

    dotnet publish src\Lume\Lume.csproj -c Release -r win-x64 --self-contained true -p:RestoreLockedMode=true -o installer\obj\publish
    if ($LASTEXITCODE -ne 0) { throw 'Failed to prepare the installer files.' }

    dotnet publish src\Lume.Fans\Lume.Fans.csproj -c Release -r win-x64 --self-contained true -p:RestoreLockedMode=true -o installer\obj\fan-publish
    if ($LASTEXITCODE -ne 0) { throw 'Failed to prepare the fan control service.' }

    $assets = Get-Content -Raw -LiteralPath src\Lume\obj\project.assets.json | ConvertFrom-Json
    $dependencies = $assets.project.frameworks.'net10.0-windows'.downloadDependencies
    $licenses = 'installer\obj\licenses'
    if (!(Test-Path -LiteralPath $licenses)) {
        New-Item -ItemType Directory -Path $licenses | Out-Null
    }
    foreach ($runtime in 'NETCore', 'WindowsDesktop') {
        $package = "Microsoft.$runtime.App.Runtime.win-x64"
        $dependency = $dependencies | Where-Object name -eq $package
        $version = $dependency.version.TrimStart('[').Split(',')[0]
        $source = $assets.packageFolders.psobject.Properties.Name |
            ForEach-Object { Join-Path $_ "$package\$version" } |
            Where-Object { Test-Path -LiteralPath $_ } | Select-Object -First 1
        if (!$source) { throw "Missing package $package $version." }
        if ($runtime -eq 'NETCore') {
            Copy-Item -LiteralPath "$source\LICENSE.TXT" -Destination "$licenses\dotnet-license.txt"
            Copy-Item -LiteralPath "$source\THIRD-PARTY-NOTICES.TXT" -Destination "$licenses\dotnet-notices.txt"
        }
        else {
            Copy-Item -LiteralPath "$source\LICENSE" -Destination "$licenses\windowsdesktop-license.txt"
        }
    }

    & $Compiler /Q "/DPawnVersion=$pawnVersion" "/DPawnHash=$pawnHash" installer\Lume.iss
    if ($LASTEXITCODE -ne 0) { throw 'Failed to build the installer.' }
    $installer = Get-Item -LiteralPath 'dist\Lume-Setup-x64.exe'
    $hash = (Get-FileHash -LiteralPath $installer.FullName -Algorithm SHA256).Hash.ToLowerInvariant()
    Set-Content -LiteralPath "$($installer.FullName).sha256" -Value "$hash  $($installer.Name)`n" -Encoding ascii -NoNewline
    $installer
}
finally {
    Pop-Location
}
