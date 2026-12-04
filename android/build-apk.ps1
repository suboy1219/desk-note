param([switch]$SkipTests)
$ErrorActionPreference = 'Stop'
$androidRoot = $PSScriptRoot
$projectRoot = Split-Path -Parent $androidRoot
$signingDirectory = Join-Path $env:LOCALAPPDATA 'DeskNote\android-signing'
$signingStore = Join-Path $signingDirectory 'release.p12'
$passwordFile = Join-Path $signingDirectory 'password.xml'
$previousStore = $env:DESKNOTE_SIGNING_STORE
$previousPassword = $env:DESKNOTE_SIGNING_PASSWORD
function Invoke-Checked {
    param([string]$Command, [string[]]$Arguments)
    & $Command @Arguments
    if ($LASTEXITCODE -ne 0) { throw "Command failed: $Command (exit $LASTEXITCODE)" }
}
if (-not $env:JAVA_HOME) { throw 'Set JAVA_HOME to a JDK 17 installation.' }
$sdk = if ($env:ANDROID_HOME) { $env:ANDROID_HOME } else { $env:ANDROID_SDK_ROOT }
if (-not $sdk -or -not (Test-Path -LiteralPath (Join-Path $sdk 'platforms\android-36\android.jar'))) {
    throw 'Install Android SDK platform 36 and set ANDROID_HOME.'
}
try {
    New-Item -ItemType Directory -Path $signingDirectory -Force | Out-Null
    if ((Test-Path -LiteralPath $signingStore) -ne (Test-Path -LiteralPath $passwordFile)) {
        throw 'The signing key or its password file is missing. Restore both before building updates.'
    }
    if (-not (Test-Path -LiteralPath $signingStore)) {
        $keyBytes = [Security.Cryptography.RandomNumberGenerator]::GetBytes(32)
        $securePassword = ConvertTo-SecureString ([Convert]::ToBase64String($keyBytes)) -AsPlainText -Force
        $securePassword | Export-Clixml -LiteralPath $passwordFile
    } else { $securePassword = Import-Clixml -LiteralPath $passwordFile }
    $env:DESKNOTE_SIGNING_STORE = $signingStore
    $env:DESKNOTE_SIGNING_PASSWORD = ConvertFrom-SecureString $securePassword -AsPlainText
    if (-not (Test-Path -LiteralPath $signingStore)) {
        Invoke-Checked (Join-Path $env:JAVA_HOME 'bin\keytool.exe') @('-genkeypair', '-keystore', $signingStore,
            '-storetype', 'PKCS12', '-alias', 'desknote', '-keyalg', 'RSA', '-keysize', '3072', '-sigalg', 'SHA256withRSA',
            '-validity', '10000', '-dname', 'CN=DeskNote Local, OU=Android, O=DeskNote',
            '-storepass:env', 'DESKNOTE_SIGNING_PASSWORD', '-keypass:env', 'DESKNOTE_SIGNING_PASSWORD', '-noprompt')
    }
    Push-Location -LiteralPath $androidRoot
    try {
        $tasks = @('--console=plain', ':app:assembleRelease', ':app:lintRelease')
        if (-not $SkipTests) { $tasks += ':app:testReleaseUnitTest' }
        Invoke-Checked (Join-Path $androidRoot 'gradlew.bat') $tasks
    } finally { Pop-Location }
    $version = [regex]::Match((Get-Content -LiteralPath (Join-Path $androidRoot 'app\build.gradle') -Raw), "versionName '([^']+)'").Groups[1].Value
    $outputDirectory = Join-Path $projectRoot 'dist\android'
    New-Item -ItemType Directory -Path $outputDirectory -Force | Out-Null
    $apk = Join-Path $outputDirectory "DeskNote-v$version-android.apk"
    Copy-Item -LiteralPath (Join-Path $androidRoot 'app\build\outputs\apk\release\app-release.apk') -Destination $apk -Force
    $buildTools = Get-ChildItem -LiteralPath (Join-Path $sdk 'build-tools') -Directory |
        Where-Object { $_.Name -match '^\d+\.\d+\.\d+$' } | Sort-Object { [version]$_.Name } -Descending | Select-Object -First 1
    Invoke-Checked (Join-Path $buildTools.FullName 'apksigner.bat') @('verify', '--verbose', $apk)
    Invoke-Checked (Join-Path $buildTools.FullName 'zipalign.exe') @('-c', '-P', '16', '4', $apk)
    $hash = (Get-FileHash -LiteralPath $apk -Algorithm SHA256).Hash.ToLowerInvariant()
    "$hash  $([IO.Path]::GetFileName($apk))" | Set-Content -LiteralPath (Join-Path $outputDirectory 'SHA256SUMS.txt') -Encoding utf8NoBOM
    Write-Output "APK: $apk"
} finally {
    $env:DESKNOTE_SIGNING_STORE = $previousStore
    $env:DESKNOTE_SIGNING_PASSWORD = $previousPassword
}
