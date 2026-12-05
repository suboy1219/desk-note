param(
    [switch]$Install,
    [string]$Device,
    [string]$CliPath = 'D:\tools\harmony-cli\node_modules\@deveco\deveco-cli\dist\cli.js'
)
$ErrorActionPreference = 'Stop'
if (-not $env:DEVECO_CLI_STUDIO_PATH) { $env:DEVECO_CLI_STUDIO_PATH = 'D:\tools\DevEcoStudio' }
if (-not (Test-Path -LiteralPath $CliPath)) { throw 'Set -CliPath to the installed DevEco CLI dist/cli.js.' }
function Invoke-Cli {
    param([string[]]$CliArguments)
    & node $CliPath @CliArguments
    if ($LASTEXITCODE -ne 0) { throw "DevEco CLI failed (exit $LASTEXITCODE)." }
}
Push-Location -LiteralPath $PSScriptRoot
try {
    if (-not (Test-Path -LiteralPath 'build-profile.json5')) {
        Copy-Item -LiteralPath 'build-profile.template.json5' -Destination 'build-profile.json5'
    }
    $profile = Get-Content -LiteralPath 'build-profile.json5' -Raw | ConvertFrom-Json
    if ($profile.app.signingConfigs.Count -eq 0) { Invoke-Cli -CliArguments @('signature', 'generate', '--product', 'default') }
    & node (Join-Path $PSScriptRoot 'tests\model.test.cjs')
    if ($LASTEXITCODE -ne 0) { throw 'Harmony model tests failed.' }
    Invoke-Cli -CliArguments @('build', '--build-mode', 'release')
    $packages = @(Get-ChildItem -LiteralPath 'entry\build\default\outputs\default' -Filter '*-signed.hap' -File)
    if ($packages.Count -ne 1) { throw 'Expected exactly one signed entry HAP.' }
    $destination = Join-Path (Split-Path -Parent $PSScriptRoot) 'dist\harmony'
    New-Item -ItemType Directory -Path $destination -Force | Out-Null
    $version = (Get-Content -LiteralPath 'AppScope\app.json5' -Raw | ConvertFrom-Json).app.versionName
    $hap = Join-Path $destination "DeskNote-v$version-harmony.hap"
    Copy-Item -LiteralPath $packages[0].FullName -Destination $hap -Force
    $checksum = (Get-FileHash -LiteralPath $hap -Algorithm SHA256).Hash.ToLowerInvariant()
    "$checksum  $([IO.Path]::GetFileName($hap))" | Set-Content -LiteralPath (Join-Path $destination 'SHA256SUMS.txt') -Encoding utf8NoBOM
    if ($Install) {
        $runArguments = @('run', '--skip-build', '--build-mode', 'release')
        if ($Device) { $runArguments += @('--device', $Device) }
        Invoke-Cli -CliArguments $runArguments
    }
    Write-Output "HAP: $hap"
} finally { Pop-Location }
