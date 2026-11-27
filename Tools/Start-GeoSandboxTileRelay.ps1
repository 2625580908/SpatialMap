param(
    [string]$Device = '',
    [switch]$Install,
    [ValidateSet(8765)][int]$Port = 8765
)
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
$adb = 'C:/Program Files/Unity/Hub/Editor/6000.0.70f1/Editor/Data/PlaybackEngines/AndroidPlayer/SDK/platform-tools/adb.exe'
$deviceArgs = @()
if ($Device) { $deviceArgs = @('-s', $Device) }
& $adb @deviceArgs get-state
if ($LASTEXITCODE -ne 0) { throw 'Connect and wake the headset, then authorize USB debugging.' }
if ($Install) {
    & $adb @deviceArgs install -r (Join-Path $root 'Builds/GeoSandbox-PICO-Spatial-Search.apk')
    if ($LASTEXITCODE -ne 0) { throw 'Search APK installation failed.' }
}
& $adb @deviceArgs reverse "tcp:$Port" "tcp:$Port"
if ($LASTEXITCODE -ne 0) { throw 'USB reverse connection failed.' }
$python = (Get-Command python -ErrorAction Stop).Source
$relay = Start-Process $python -ArgumentList @("`"$(Join-Path $PSScriptRoot 'GeoSandboxTileRelay.py')`"", '--port', $Port) -PassThru -NoNewWindow
try {
    $ready = $false
    for ($attempt = 0; $attempt -lt 45; $attempt++) {
        if ($relay.HasExited) { throw 'Tile relay exited before startup.' }
        try {
            $health = Invoke-RestMethod "http://127.0.0.1:$Port/health" -TimeoutSec 1
            if ($health.service -eq 'GeoSandboxTileRelay') { $ready = $true; break }
        } catch { }
        Start-Sleep -Seconds 1
    }
    if (!$ready) { throw 'Tile relay startup timed out.' }
    & $adb @deviceArgs shell am force-stop com.picoxr.geosandbox.search
    & $adb @deviceArgs shell am start -n com.picoxr.geosandbox.search/com.unity3d.player.SpatialAdapterPlayerActivity
    if ($LASTEXITCODE -ne 0) { throw 'Could not launch the map application.' }
    Write-Host 'Keep this window and USB cable connected while the map is loading. Press Ctrl+C to stop.'
    $relay.WaitForExit()
} finally {
    if (!$relay.HasExited) { $relay.Kill() }
    & $adb @deviceArgs reverse --remove "tcp:$Port"
}
