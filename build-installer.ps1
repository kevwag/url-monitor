# Builds the application and then compiles installer\UrlMonitor.iss into
# dist\URLMonitor-Setup-<version>.exe using Inno Setup.
#
# If Inno Setup 6 is not installed, this script downloads the pinned official
# release into tools\InnoSetup (per-user, no admin rights needed).

param(
    [switch]$SkipAppBuild
)

$ErrorActionPreference = 'Stop'

$root = Split-Path -Parent $MyInvocation.MyCommand.Path
$innoVersion = '6.7.4'
$innoUrl = 'https://github.com/jrsoftware/issrc/releases/download/is-6_7_4/innosetup-6.7.4.exe'
$innoSha256 = 'A549929319F9120716677C685535CA4671E4B937B5FDC87E2585F32D8EB30E8C'
$toolsDir = Join-Path $root 'tools\InnoSetup'

function Find-Iscc {
    $candidates = @()
    if ($env:ISCC_PATH) { $candidates += $env:ISCC_PATH }
    $candidates += (Join-Path $toolsDir 'ISCC.exe')
    if (${env:ProgramFiles(x86)}) { $candidates += (Join-Path ${env:ProgramFiles(x86)} 'Inno Setup 6\ISCC.exe') }
    if ($env:ProgramFiles) { $candidates += (Join-Path $env:ProgramFiles 'Inno Setup 6\ISCC.exe') }
    if ($env:LOCALAPPDATA) { $candidates += (Join-Path $env:LOCALAPPDATA 'Programs\Inno Setup 6\ISCC.exe') }
    $command = Get-Command 'ISCC.exe' -ErrorAction SilentlyContinue
    if ($command) { $candidates += $command.Source }

    foreach ($candidate in $candidates) {
        if ($candidate -and (Test-Path -LiteralPath $candidate)) {
            return $candidate
        }
    }

    return $null
}

if (-not $SkipAppBuild) {
    & (Join-Path $root 'build.ps1')
    if ($LASTEXITCODE -ne 0) {
        throw "Application build failed with exit code $LASTEXITCODE"
    }
}

if (-not (Test-Path -LiteralPath (Join-Path $root 'dist\UrlMonitor.exe'))) {
    throw 'dist\UrlMonitor.exe was not found. Run build.ps1 first.'
}

$appInfoPath = Join-Path $root 'src\AppInfo.cs'
$appInfo = Get-Content -LiteralPath $appInfoPath -Raw
if ($appInfo -notmatch 'Version\s*=\s*"([^"]+)"') {
    throw "Could not read the version from $appInfoPath"
}
$version = $Matches[1]

$iscc = Find-Iscc
if (-not $iscc) {
    Write-Host "Inno Setup was not found. Downloading official Inno Setup $innoVersion..."
    $setupPath = Join-Path ([System.IO.Path]::GetTempPath()) "innosetup-$innoVersion.exe"

    $downloadRequired = $true
    if (Test-Path -LiteralPath $setupPath) {
        $existingHash = (Get-FileHash -LiteralPath $setupPath -Algorithm SHA256).Hash
        if ($existingHash -eq $innoSha256) {
            $downloadRequired = $false
        }
    }

    if ($downloadRequired) {
        $oldProgress = $ProgressPreference
        $ProgressPreference = 'SilentlyContinue'
        try {
            Invoke-WebRequest -Uri $innoUrl -OutFile $setupPath -UseBasicParsing
        }
        finally {
            $ProgressPreference = $oldProgress
        }
    }

    $hash = (Get-FileHash -LiteralPath $setupPath -Algorithm SHA256).Hash
    if ($hash -ne $innoSha256) {
        throw "Inno Setup download failed its SHA-256 check (got $hash)."
    }

    Write-Host "Installing Inno Setup $innoVersion to $toolsDir (per-user)..."
    $installArgs = @(
        '/VERYSILENT',
        '/SUPPRESSMSGBOXES',
        '/NORESTART',
        '/CURRENTUSER',
        '/NOICONS',
        "/DIR=`"$toolsDir`""
    )
    $installer = Start-Process -FilePath $setupPath -ArgumentList $installArgs -PassThru -Wait
    if ($installer.ExitCode -ne 0) {
        throw "Inno Setup installer failed with exit code $($installer.ExitCode)"
    }

    $iscc = Find-Iscc
    if (-not $iscc) {
        throw "Inno Setup was installed but ISCC.exe could not be found under $toolsDir"
    }
}

$scriptPath = Join-Path $root 'installer\UrlMonitor.iss'
Write-Host "Compiling installer with $iscc ..."
& $iscc "/DMyAppVersion=$version" $scriptPath
if ($LASTEXITCODE -ne 0) {
    throw "Installer build failed with exit code $LASTEXITCODE"
}

$setupOutput = Join-Path $root "dist\URLMonitor-Setup-$version.exe"
if (-not (Test-Path -LiteralPath $setupOutput)) {
    throw "Installer was not created at $setupOutput"
}

$setupSize = (Get-Item -LiteralPath $setupOutput).Length
$setupHash = (Get-FileHash -LiteralPath $setupOutput -Algorithm SHA256).Hash
Write-Host "Built $setupOutput ($setupSize bytes)"
Write-Host "SHA-256: $setupHash"
