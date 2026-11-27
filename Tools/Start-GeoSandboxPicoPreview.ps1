param([string]$Serial = 'PB311XKGL4300135G')
# Windows PowerShell 5 reports benign adb daemon startup stderr as an error.
# Native command success is checked using its exit code below.
$ErrorActionPreference = 'Continue'
$adb = 'C:/Program Files/Unity/Hub/Editor/6000.0.70f1/Editor/Data/PlaybackEngines/AndroidPlayer/SDK/platform-tools/adb.exe'
$serverApk = Join-Path $PSScriptRoot '../Packages/SpatialAdapter/Server/SpatialAdapterServer.apk'
$previewLogs = Join-Path $env:TEMP 'GeoSandbox-Pico-Preview'
New-Item -ItemType Directory -Force $previewLogs -ErrorAction Stop | Out-Null
& $adb -s $Serial install -r $serverApk *> (Join-Path $previewLogs 'install.txt')
if ($LASTEXITCODE -ne 0) { throw "Preview server installation failed. See $previewLogs/install.txt" }
& $adb -s $Serial shell am force-stop com.spatialadapter.server
if ($LASTEXITCODE -ne 0) { throw 'Preview server restart failed.' }
& $adb -s $Serial shell am start -W -n com.spatialadapter.server/.MainActivity *> (Join-Path $previewLogs 'launch.txt')
if ($LASTEXITCODE -ne 0) { throw 'Preview server launch failed.' }
& $adb -s $Serial forward tcp:27182 tcp:27182
if ($LASTEXITCODE -ne 0) { throw 'Preview USB forwarding failed.' }
$serverPid = (& $adb -s $Serial shell pidof com.spatialadapter.server | Out-String).Trim()
if (!$serverPid) { throw 'Preview server process missing.' }
Write-Output "PICO preview server running: $serverPid. USB localhost:27182 is ready."
Write-Output 'Restart Unity Play mode to reconnect. Keep the headset awake for visual verification.'
