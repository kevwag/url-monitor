# Builds URL Monitor into dist\UrlMonitor.exe using the C# compiler that ships with
# the .NET Framework, so no SDK, IDE or NuGet packages are required.

$ErrorActionPreference = 'Stop'

$root = Split-Path -Parent $MyInvocation.MyCommand.Path
$sourceDir = Join-Path $root 'src'
$iconPath = Join-Path $root 'Assets\app.ico'
$outputDir = Join-Path $root 'dist'
$outputPath = Join-Path $outputDir 'UrlMonitor.exe'

$compilerCandidates = @(
    (Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'),
    (Join-Path $env:WINDIR 'Microsoft.NET\Framework\v4.0.30319\csc.exe')
)
$compiler = $compilerCandidates | Where-Object { Test-Path -LiteralPath $_ } | Select-Object -First 1
if (-not $compiler) {
    throw 'Could not find csc.exe from the .NET Framework 4.x. URL Monitor requires Windows with .NET Framework 4.8.'
}

if (-not (Test-Path -LiteralPath $iconPath)) {
    & (Join-Path $root 'tools\Generate-AppIcon.ps1') -OutputPath $iconPath
}

if (-not (Test-Path -LiteralPath $outputDir)) {
    New-Item -ItemType Directory -Path $outputDir -Force | Out-Null
}

$sources = @(Get-ChildItem -LiteralPath $sourceDir -Filter '*.cs' -Recurse | Sort-Object FullName | ForEach-Object { $_.FullName })
if ($sources.Count -eq 0) {
    throw "No C# source files found in $sourceDir"
}

$compilerArguments = @(
    '/nologo',
    '/target:winexe',
    '/optimize+',
    '/warn:4',
    '/codepage:65001',
    "/out:$outputPath",
    "/win32icon:$iconPath",
    '/reference:System.dll',
    '/reference:System.Core.dll',
    '/reference:System.Drawing.dll',
    '/reference:System.Windows.Forms.dll',
    '/reference:System.Net.Http.dll'
) + $sources

& $compiler @compilerArguments
if ($LASTEXITCODE -ne 0) {
    throw "Build failed with exit code $LASTEXITCODE"
}

Write-Host "Built $outputPath"
