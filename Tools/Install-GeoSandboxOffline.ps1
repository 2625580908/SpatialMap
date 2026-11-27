param([string]$Serial = 'PB311XKGL4300135G')
$ErrorActionPreference = 'Continue'
$adb = 'C:/Program Files/Unity/Hub/Editor/6000.0.70f1/Editor/Data/PlaybackEngines/AndroidPlayer/SDK/platform-tools/adb.exe'
$package = 'com.picoxr.geosandbox.offline'
# PowerShell 5 treats adb's successful daemon-start stderr as a terminating error.
$ErrorActionPreference = 'Continue'
& $adb start-server *> 'Logs/GeoSandbox-offline-adb-start.txt'
$adbStartExit = $LASTEXITCODE
if ($adbStartExit -ne 0) { throw 'ADB server startup failed.' }
& $adb -s $Serial install -r 'Builds/GeoSandbox-PICO-Spatial-Offline.apk' *> 'Logs/GeoSandbox-offline-install.txt'
if ($LASTEXITCODE -ne 0) { Get-Content 'Logs/GeoSandbox-offline-install.txt'; throw 'Offline install failed.' }
$wifiBefore = (& $adb -s $Serial shell settings get global wifi_on | Out-String).Trim()
if ($wifiBefore -notin @('0', '1', '2')) { throw 'Cannot determine original device Wi-Fi state.' }
try {
    & $adb -s $Serial shell svc wifi disable
    Start-Sleep -Seconds 2
    $wifiDuring = (& $adb -s $Serial shell settings get global wifi_on | Out-String).Trim()
    if ($wifiDuring -ne '0') { throw "Wi-Fi did not turn off: $wifiDuring" }
    & $adb -s $Serial shell ip route *> 'Logs/GeoSandbox-offline-device-routes.txt'
    & $adb -s $Serial shell am force-stop com.picoxr.geosandbox
    & $adb -s $Serial shell am force-stop $package
    & $adb -s $Serial shell input keyevent KEYCODE_WAKEUP
    & $adb -s $Serial shell am start -W -n "$package/com.unity3d.player.SpatialAdapterPlayerActivity" *> 'Logs/GeoSandbox-offline-launch.txt'
    if ($LASTEXITCODE -ne 0) { throw 'Offline launch failed.' }
    # An unattended headset may immediately sleep again after the first wake event.
    for ($wakeAttempt = 0; $wakeAttempt -lt 25; $wakeAttempt++) {
        & $adb -s $Serial shell input keyevent KEYCODE_WAKEUP
        Start-Sleep -Seconds 1
    }
    $appPid = (& $adb -s $Serial shell pidof $package | Out-String).Trim()
    if (!$appPid) { throw 'Offline application process is missing.' }
    & $adb -s $Serial logcat -d "--pid=$appPid" *> 'Logs/GeoSandbox-offline-device-raw.log'
    if ($LASTEXITCODE -ne 0) { throw 'Cannot read offline application log.' }
    $raw = [IO.File]::ReadAllText((Join-Path (Get-Location) 'Logs/GeoSandbox-offline-device-raw.log'))
    $safe = $raw -replace 'https?://[^\s"<>]+', '[URL]' -replace 'eyJ[A-Za-z0-9_-]+\.[A-Za-z0-9_-]+\.[A-Za-z0-9_-]+', '[TOKEN]'
    [IO.File]::WriteAllText((Join-Path (Get-Location) 'Logs/GeoSandbox-offline-device.log'), $safe)
    $ready = $safe -match '\[GeoSandboxOffline\] example=Ready meshes=23 network=NotRequired'
    $textureUploads = [regex]::Matches($safe, '\[SpatialRasterText\].*upload=Success').Count
    $fatal = $safe -match 'FATAL EXCEPTION|Fatal signal|SIGSEGV'
    & $adb -s $Serial shell screencap -p /sdcard/GeoSandbox-offline-screen.png
    if ($LASTEXITCODE -ne 0) { throw 'Device screenshot capture failed.' }
    & $adb -s $Serial pull /sdcard/GeoSandbox-offline-screen.png Logs/GeoSandbox-offline-device.png *> 'Logs/GeoSandbox-offline-screenshot-pull.txt'
    if ($LASTEXITCODE -ne 0) { throw 'Device screenshot download failed.' }
    & $adb -s $Serial shell mkdir -p "/sdcard/Android/data/$package/files/OfflineModels"
    $packages = & $adb -s $Serial shell pm list packages com.picoxr.geosandbox
    $note = "Install: Success`nOffline process: $appPid`nExample ready in device log: $ready`n" +
        "Raster label texture upload confirmations: $textureUploads`nFatal crash markers: $fatal`n" +
        "Wi-Fi state during startup test: $wifiDuring (disabled), restored afterwards if previously enabled.`n" +
        "Installed packages:`n$($packages -join "`n")`n" +
        "Visual readability and controller interaction require a usable headset view.`n"
    [IO.File]::WriteAllText((Join-Path (Get-Location) 'Logs/GeoSandbox-offline-device-check.txt'), $note)
    Write-Output $note
    if (!$ready) { throw 'Device did not confirm the built-in example became ready.' }
    if ($fatal) { throw 'Fatal crash marker found in offline application log.' }
}
finally {
    if ($wifiBefore -eq '1' -or $wifiBefore -eq '2') { & $adb -s $Serial shell svc wifi enable }
}
