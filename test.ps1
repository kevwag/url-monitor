# Compiles and runs the dependency-free tests in tests\UrlCheckerTests.cs.
# Uses the .NET Framework C# compiler, the same one build.ps1 uses.

$ErrorActionPreference = 'Stop'

$root = Split-Path -Parent $MyInvocation.MyCommand.Path
$sourceDir = Join-Path $root 'src'

$compilerCandidates = @(
    (Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'),
    (Join-Path $env:WINDIR 'Microsoft.NET\Framework\v4.0.30319\csc.exe')
)
$compiler = $compilerCandidates | Where-Object { Test-Path -LiteralPath $_ } | Select-Object -First 1
if (-not $compiler) {
    throw 'Could not find csc.exe from the .NET Framework 4.x.'
}

$testExe = Join-Path ([System.IO.Path]::GetTempPath()) ("UrlMonitorTests-{0}.exe" -f $PID)
$sources = @(
    (Join-Path $root 'tests\UrlCheckerTests.cs'),
    (Join-Path $sourceDir 'UrlChecker.cs'),
    (Join-Path $sourceDir 'UrlHelper.cs'),
    (Join-Path $sourceDir 'IconFactory.cs'),
    (Join-Path $sourceDir 'NativeMethods.cs'),
    (Join-Path $sourceDir 'IndicatorState.cs'),
    (Join-Path $sourceDir 'AppInfo.cs'),
    (Join-Path $sourceDir 'MonitorTarget.cs'),
    (Join-Path $sourceDir 'AppSettings.cs'),
    (Join-Path $sourceDir 'FileLogger.cs')
)

try {
    & $compiler /nologo /target:exe /optimize+ /codepage:65001 "/out:$testExe" `
        /reference:System.dll /reference:System.Core.dll /reference:System.Drawing.dll /reference:System.Net.Http.dll `
        @sources
    if ($LASTEXITCODE -ne 0) {
        throw "Test build failed with exit code $LASTEXITCODE"
    }

    & $testExe
    $testExitCode = $LASTEXITCODE
}
finally {
    if (Test-Path -LiteralPath $testExe) {
        Remove-Item -LiteralPath $testExe -Force -ErrorAction SilentlyContinue
    }
}

if ($testExitCode -ne 0) {
    throw "Tests failed with exit code $testExitCode"
}
