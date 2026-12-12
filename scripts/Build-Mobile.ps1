#requires -Version 7.1
[CmdletBinding()]
param(
    [ValidateSet('Debug', 'Release')][string]$Configuration = 'Debug',
    [string]$AndroidSdk = "$env:LOCALAPPDATA/Android/Sdk",
    [string]$JavaSdk = $env:JAVA_HOME,
    [string]$ServerOrigin,
    [ValidateSet('android-arm64', 'android-x64')][string]$Runtime = 'android-arm64',
    [switch]$Install,
    [string]$Device = 'emulator-5554'
)
$ErrorActionPreference = 'Stop'
$senseiRoot = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
if (!$JavaSdk) {
    $senseiLocalJdk = Get-ChildItem (Join-Path $senseiRoot '.tmp/temurin21') -Directory -ErrorAction SilentlyContinue | Select-Object -First 1
    if ($senseiLocalJdk) { $JavaSdk = $senseiLocalJdk.FullName }
}
if (!$PSBoundParameters.ContainsKey('AndroidSdk') -and !(Test-Path -LiteralPath (Join-Path $AndroidSdk 'platforms/android-36/android.jar'))) {
    $senseiLocalSdk = Join-Path $senseiRoot '.tmp/mobile-android-sdk'
    if (Test-Path -LiteralPath (Join-Path $senseiLocalSdk 'platforms/android-36/android.jar')) { $AndroidSdk = $senseiLocalSdk }
}
if (!$JavaSdk) { throw 'Set JAVA_HOME to JDK 21 or pass -JavaSdk.' }
$senseiArguments = @('build', (Join-Path $senseiRoot 'mobile/src/Sensei.Mobile'), '--configuration', $Configuration,
    "-p:AndroidSdkDirectory=$AndroidSdk", "-p:JavaSdkDirectory=$JavaSdk", "-p:RuntimeIdentifier=$Runtime")
if ($ServerOrigin) { $senseiArguments += "-p:SenseiServerOrigin=$ServerOrigin" }
& "$PSScriptRoot/Invoke-Dev.ps1" { & dotnet @senseiArguments }
if ($LASTEXITCODE -ne 0) { throw 'Android build failed.' }
$senseiApk = Get-ChildItem (Join-Path $senseiRoot "mobile/src/Sensei.Mobile/bin/$Configuration/net10.0-android/$Runtime") -Filter '*-Signed.apk' | Select-Object -First 1
if (!$senseiApk) { throw 'Signed APK was not produced.' }
$senseiArtifacts = Join-Path $senseiRoot 'mobile/artifacts'
New-Item -ItemType Directory -Force -Path $senseiArtifacts | Out-Null
Copy-Item -LiteralPath $senseiApk.FullName -Destination (Join-Path $senseiArtifacts "SenseiPlusPlus-$Runtime.apk") -Force
if ($Install) {
    $senseiAdb = Join-Path $AndroidSdk 'platform-tools/adb.exe'
    if ((& $senseiAdb -s $Device shell getprop sys.boot_completed).Trim() -ne '1') { throw 'Android has not finished booting.' }
    & $senseiAdb -s $Device shell cmd package path android
    if ($LASTEXITCODE -ne 0) { throw 'Android package services are not ready.' }
    & $senseiAdb -s $Device reverse tcp:5173 tcp:5173
    & $senseiAdb -s $Device install -r $senseiApk.FullName
    if ($LASTEXITCODE -ne 0) { throw 'APK installation failed.' }
    & $senseiAdb -s $Device shell monkey -p com.senseiplusplus.mobile -c android.intent.category.LAUNCHER 1
}
Write-Host "APK: $(Join-Path $senseiArtifacts "SenseiPlusPlus-$Runtime.apk")"
