param([string]$Serial = 'PB311XKGL4300135G', [string]$LogsDirectory = 'Logs')
$ErrorActionPreference = 'Continue'
$adb = 'C:/Program Files/Unity/Hub/Editor/6000.0.70f1/Editor/Data/PlaybackEngines/AndroidPlayer/SDK/platform-tools/adb.exe'
$package = 'com.picoxr.geosandbox.domestic'
$deviceLogs = [IO.Path]::GetFullPath($LogsDirectory)
New-Item -ItemType Directory -Force $deviceLogs | Out-Null
& $adb -s $Serial install -r 'Builds/GeoSandbox-PICO-Spatial-Domestic.apk' *> (Join-Path $deviceLogs 'GeoSandbox-domestic-install.txt')
if ($LASTEXITCODE -ne 0) { Get-Content (Join-Path $deviceLogs 'GeoSandbox-domestic-install.txt'); throw 'Domestic install failed.' }
$wifi = (& $adb -s $Serial shell settings get global wifi_on | Out-String).Trim()
if ($wifi -ne '1') { & $adb -s $Serial shell svc wifi enable }
& $adb -s $Serial shell am force-stop $package
& $adb -s $Serial shell input keyevent KEYCODE_WAKEUP
& $adb -s $Serial shell am start -W -n "$package/com.unity3d.player.SpatialAdapterPlayerActivity" *> (Join-Path $deviceLogs 'GeoSandbox-domestic-launch.txt')
if ($LASTEXITCODE -ne 0) { throw 'Domestic launch failed.' }
Start-Sleep -Seconds 10
$appPid = (& $adb -s $Serial shell pidof $package | Out-String).Trim()
if (!$appPid) { throw 'Domestic application process missing.' }
& $adb -s $Serial logcat -d "--pid=$appPid" *> (Join-Path $deviceLogs 'GeoSandbox-domestic-device-raw.log')
$raw = [IO.File]::ReadAllText((Join-Path $deviceLogs 'GeoSandbox-domestic-device-raw.log'))
$safe = $raw -replace 'https?://[^\s"<>]+', '[URL]' -replace 'eyJ[A-Za-z0-9_-]+\.[A-Za-z0-9_-]+\.[A-Za-z0-9_-]+', '[TOKEN]'
[IO.File]::WriteAllText((Join-Path $deviceLogs 'GeoSandbox-domestic-device.log'), $safe)
$fatal = $safe -match 'FATAL EXCEPTION|Fatal signal|SIGSEGV'
$power = (& $adb -s $Serial shell dumpsys power | Select-String 'mWakefulness=' | Out-String).Trim()
$packages = & $adb -s $Serial shell pm list packages com.picoxr.geosandbox
$note = "Install: Success`nProcess: $appPid`nFatal crash markers: $fatal`n$power`n" +
    "Wi-Fi enabled for domestic online loading.`nPackages:`n$($packages -join "`n")`n" +
    "Visual rendering and interaction require the headset to remain awake and worn.`n"
[IO.File]::WriteAllText((Join-Path $deviceLogs 'GeoSandbox-domestic-device-check.txt'), $note)
Write-Output $note
if ($fatal) { throw 'Fatal crash detected.' }
