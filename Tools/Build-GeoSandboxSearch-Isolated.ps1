param(
    [switch]$ReuseScene,
    [switch]$VerifyRelay,
    [switch]$DomesticSearch,
    [switch]$NationalSearch,
    [string]$ScratchRoot = "$env:LOCALAPPDATA/Temp/GeoSandbox-Pico-Visibility/Project",
    [string]$MirrorRoot = "$env:LOCALAPPDATA/Temp/GeoSandbox-Pico-Visibility/UnityMirror",
    [string]$LogsDirectory = "$env:LOCALAPPDATA/Temp/GeoSandbox-Pico-Visibility"
)
$ErrorActionPreference = 'Stop'
$source = (Get-Location).Path
if ($NationalSearch) { $DomesticSearch = $true }
if ($DomesticSearch -and ($ReuseScene -or $VerifyRelay)) { throw 'National search uses its own protocol and cross-province verification.' }
$sceneName = if ($DomesticSearch) { 'GeoSandboxNationalSearch' } else { 'GeoSandboxSearch' }
if (!(Test-Path (Join-Path $ScratchRoot 'Library'))) { throw 'Use an existing isolated Unity copy with its Library cache.' }
if (!(Test-Path (Join-Path $MirrorRoot 'Editor/Data/il2cpp/il2cpp_root'))) {
    New-Item -ItemType Directory -Force $LogsDirectory | Out-Null
    & robocopy.exe 'C:/Program Files/Unity/Hub/Editor/6000.0.70f1/Editor/Data' (Join-Path $MirrorRoot 'Editor/Data') /E /MT:16 /R:1 /W:1 /XJ /XF *.pdb /XD 'Unity.ILPP.Trigger' /NFL /NDL *> (Join-Path $LogsDirectory 'GeoSandbox-search-mirror-repair.log')
    if ($LASTEXITCODE -gt 7) { throw 'Unity mirror support-file repair failed.' }
}
$missingPackageMetadata = Get-ChildItem (Join-Path $ScratchRoot 'Library/PackageCache') -Directory -Filter 'com.unity.inputsystem@*' |
    Get-ChildItem -Recurse -File -Filter '*.asmdef' | Where-Object { !(Test-Path "$($_.FullName).meta") }
if ($missingPackageMetadata) {
    New-Item -ItemType Directory -Force $LogsDirectory | Out-Null
    & robocopy.exe (Join-Path $source 'Library/PackageCache') (Join-Path $ScratchRoot 'Library/PackageCache') /E /MT:16 /R:1 /W:1 /XJ /NFL /NDL *> (Join-Path $LogsDirectory 'GeoSandbox-search-package-repair.log')
    if ($LASTEXITCODE -gt 7) { throw 'Isolated package cache repair failed.' }
}
if (!(Test-Path (Join-Path $ScratchRoot 'Packages/SpatialAdapter/Plugins/Android/SpatialAdapterBackend.aar'))) {
    New-Item -ItemType Directory -Force $LogsDirectory | Out-Null
    & robocopy.exe (Join-Path $source 'Packages/SpatialAdapter') (Join-Path $ScratchRoot 'Packages/SpatialAdapter') /E /MT:16 /R:1 /W:1 /XJ /NFL /NDL *> (Join-Path $LogsDirectory 'GeoSandbox-search-spatial-package-repair.log')
    if ($LASTEXITCODE -gt 7) { throw 'SpatialAdapter backend repair failed.' }
}
foreach ($font in @('TripoSpatialFont.ttf', 'TripoSpatialFont.ttf.meta')) {
    Copy-Item (Join-Path $source "Assets/Tripo/Resources/$font") (Join-Path $ScratchRoot "Assets/Tripo/Resources/$font") -Force
}
foreach ($folder in @('Runtime', 'Editor')) {
    Copy-Item (Join-Path $source "Assets/GeoSandbox/$folder/*.cs") (Join-Path $ScratchRoot "Assets/GeoSandbox/$folder") -Force
}
foreach ($relative in @('Assets/GeoSandbox/Resources/GeoSandboxPicoConfig.json',
    'Assets/GeoSandbox/Resources/GeoSandboxPicoConfig.json.meta',
    'Assets/GeoSandbox/Resources/GeoSandboxSpatialSurface.mat')) {
    Copy-Item (Join-Path $source $relative) (Join-Path $ScratchRoot $relative) -Force
}
if ($DomesticSearch) {
    & python (Join-Path $source 'Tools/Prepare-GeoSandboxDomesticCesium.py')
    if ($LASTEXITCODE -ne 0) { throw 'Cesium domestic request hook preparation failed.' }
    Copy-Item (Join-Path $source 'Packages/com.cesium.unity-domestic-1.26.1.tgz') (Join-Path $ScratchRoot 'Packages') -Force
    # Refresh source files in the already-resolved local package without deleting the cache.
    & python (Join-Path $source 'Tools/Sync-GeoSandboxDomesticCesium.py') --scratch-root $ScratchRoot
    if ($LASTEXITCODE -ne 0) { throw 'Cesium isolated request hook synchronization failed.' }
    Copy-Item (Join-Path $source 'Assets/GeoSandbox/Resources/GeoSandboxDomesticConfig.json') (Join-Path $ScratchRoot 'Assets/GeoSandbox/Resources') -Force
}
# Recreate only this build's generated scene and settings.
foreach ($relative in @("Assets/Scenes/$sceneName.unity",
    "Assets/GeoSandbox/${sceneName}Settings.asset")) {
    $path = Join-Path $ScratchRoot $relative
    if (!$ReuseScene) {
        if (Test-Path $path) { Remove-Item $path }
        if (Test-Path "$path.meta") { Remove-Item "$path.meta" }
    } elseif (!(Test-Path $path)) { throw "Existing search scene or settings missing: $relative" }
}
New-Item -ItemType Directory -Force $LogsDirectory | Out-Null
$prefix = if ($DomesticSearch) { 'GeoSandbox-national-search' } else { 'GeoSandbox-search' }
$apkName = if ($DomesticSearch) { 'GeoSandbox-PICO-Spatial-National-Search.apk' } else { 'GeoSandbox-PICO-Spatial-Search.apk' }
$buildLog = Join-Path $LogsDirectory "$prefix-Unity.log"
$unity = Join-Path $MirrorRoot 'Editor/Unity.exe'
$entry = if ($DomesticSearch) { 'GeoSandboxDomesticSearchSceneBuilder.BuildAndVerify' } elseif ($VerifyRelay) { 'GeoSandboxSearchSceneBuilder.VerifyRelayAndBuild' } elseif ($ReuseScene) { 'GeoSandboxSearchSceneBuilder.RebuildSearchApk' } else { 'GeoSandboxSearchSceneBuilder.BuildAndVerify' }
$arguments = @('-batchmode', '-projectPath', "`"$ScratchRoot`"",
    '-executeMethod', $entry, '-logFile', "`"$buildLog`"")
$process = Start-Process $unity -ArgumentList $arguments -PassThru
$process.WaitForExit()
if ($process.ExitCode -ne 0) { throw "Unity $prefix build failed; see $buildLog" }
Copy-Item (Join-Path $ScratchRoot "Builds/$apkName") (Join-Path $source 'Builds') -Force
Copy-Item (Join-Path $ScratchRoot "Logs/$prefix-*") $LogsDirectory -Force
foreach ($relative in @("Assets/Scenes/$sceneName.unity",
    "Assets/GeoSandbox/${sceneName}Settings.asset")) {
    Copy-Item (Join-Path $ScratchRoot $relative) (Join-Path $source $relative) -Force
    Copy-Item (Join-Path $ScratchRoot "$relative.meta") (Join-Path $source "$relative.meta") -Force
}
$rasterName = if ($DomesticSearch) { 'NationalSearchRasterText' } else { 'SearchRasterText' }
Copy-Item (Join-Path $ScratchRoot "Assets/GeoSandbox/Resources/$rasterName") (Join-Path $source 'Assets/GeoSandbox/Resources') -Recurse -Force
if ($DomesticSearch) {
    foreach ($relative in @('Assets/GeoSandbox/Resources/GeoSandboxDomesticConfig.json',
        'Assets/GeoSandbox/Runtime/GeoSandboxDomesticConfig.cs', 'Assets/GeoSandbox/Runtime/GeoSandboxGeovisAuth.cs',
        'Assets/GeoSandbox/Editor/GeoSandboxDomesticSearchSceneBuilder.cs')) {
        Copy-Item (Join-Path $ScratchRoot "$relative.meta") (Join-Path $source "$relative.meta") -Force
    }
    # Keep the former domestic search scene usable with the upgraded source and UI.
    Copy-Item (Join-Path $source 'Assets/Scenes/GeoSandboxNationalSearch.unity') (Join-Path $source 'Assets/Scenes/GeoSandboxDomesticSearch.unity') -Force
}
Write-Output "$prefix APK and configured verification completed."
