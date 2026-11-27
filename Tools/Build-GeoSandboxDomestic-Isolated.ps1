param([switch]$ReuseCopy, [string]$ScratchRoot = '', [string]$MirrorRoot = '', [string]$LogsDirectory = '')
$ErrorActionPreference = 'Stop'
$source = (Get-Location).Path
$isolated = if ($ScratchRoot) { [IO.Path]::GetFullPath($ScratchRoot) } else { Join-Path $source 'Temp/GeoSandboxDomesticBuild' }
$buildLogs = if ($LogsDirectory) { [IO.Path]::GetFullPath($LogsDirectory) } else { Join-Path $source 'Logs' }
New-Item -ItemType Directory -Force $buildLogs | Out-Null
New-Item -ItemType Directory -Force $isolated | Out-Null
if (!(Test-Path 'Packages/com.cesium.unity-domestic-1.26.1.tgz')) {
    & python (Join-Path $source 'Tools/Prepare-GeoSandboxDomesticCesium.py')
    if ($LASTEXITCODE -ne 0) { throw 'Domestic Cesium compatibility package failed.' }
}
if (!$ReuseCopy) {
    foreach ($folder in @('Assets', 'Packages', 'ProjectSettings', 'Library')) {
        $copyLog = Join-Path $buildLogs "GeoSandbox-domestic-copy-$folder.log"
        & robocopy.exe (Join-Path $source $folder) (Join-Path $isolated $folder) /E /MT:16 /R:1 /W:1 /XJ /NFL /NDL *> $copyLog
        if ($LASTEXITCODE -gt 7) { Get-Content $copyLog; throw "Copy failed: $folder" }
    }
}
Copy-Item (Join-Path $source 'Packages/com.cesium.unity-domestic-1.26.1.tgz') (Join-Path $isolated 'Packages') -Force
$manifestPath = Join-Path $isolated 'Packages/manifest.json'
$manifest = Get-Content (Join-Path $source 'Packages/manifest.json') -Raw | ConvertFrom-Json
$manifest.dependencies.'com.cesium.unity' = 'file:com.cesium.unity-domestic-1.26.1.tgz'
[IO.File]::WriteAllText($manifestPath, ($manifest | ConvertTo-Json -Depth 20))
foreach ($relative in @('Assets/GeoSandbox/Runtime/GeoSandboxSettings.cs',
    'Assets/GeoSandbox/Runtime/GeoSandboxController.cs', 'Assets/GeoSandbox/Runtime/GeoSandboxPage.cs',
    'Assets/GeoSandbox/Runtime/GeoSandboxSpatialTiles.cs',
    'Assets/GeoSandbox/Runtime/GeoSandboxMeshClipper.cs',
    'Assets/GeoSandbox/Runtime/GeoSandboxRasterText.cs',
    'Assets/GeoSandbox/Resources/GeoSandboxSpatialSurface.mat',
    'Assets/GeoSandbox/Editor/GeoSandboxSceneBuilder.cs',
    'Assets/GeoSandbox/Editor/GeoSandboxDomesticSceneBuilder.cs')) {
    Copy-Item (Join-Path $source $relative) (Join-Path $isolated $relative) -Force
}
# Suppress unrelated automatic builders only in the isolated copy.
# Their menu methods remain available in the user's original project.
foreach ($hook in @(
    @{ Path = 'Assets/Editor/SpatialTestBuildRunner.cs'; Old = 'EditorApplication.delayCall += BuildOnce;'; New = '' },
    @{ Path = 'Assets/Tripo/Editor/TripoSpatialSceneBuilder.cs'; Old = 'static TripoSpatialSceneBuilder() { EditorApplication.delayCall += Install; }'; New = 'static TripoSpatialSceneBuilder() { }' }
)) {
    $content = [IO.File]::ReadAllText((Join-Path $source $hook.Path))
    if (!$content.Contains($hook.Old)) { throw "Automatic hook changed: $($hook.Path)" }
    [IO.File]::WriteAllText((Join-Path $isolated $hook.Path), $content.Replace($hook.Old, $hook.New))
}
& python (Join-Path $source 'Tools/Clean-GeoSandboxDomesticOutputs.py') $isolated
if ($LASTEXITCODE -ne 0) { throw 'Generated-output cleanup failed.' }
$privateConfig = Join-Path $isolated 'Assets/GeoSandbox/Resources/GeoSandboxPicoConfig.json'
if (Test-Path $privateConfig) { Remove-Item $privateConfig }
New-Item -ItemType Directory -Force (Join-Path $isolated 'Logs') | Out-Null
$unity = if ($MirrorRoot) { Join-Path $MirrorRoot 'Editor/Unity.exe' } else { Join-Path $source 'Temp/GeoSandboxUnity/Editor/Unity.exe' }
if (!(Test-Path $unity)) { throw 'Run Tools/Prepare-GeoSandboxUnityMirror.ps1 first.' }
$buildLog = Join-Path $buildLogs 'GeoSandbox-domestic-Unity.log'
$arguments = @('-batchmode', '-projectPath', "`"$isolated`"", '-executeMethod', 'GeoSandboxDomesticSceneBuilder.BuildAndVerify',
    '-logFile', "`"$buildLog`"")
$process = Start-Process $unity -ArgumentList $arguments -PassThru
[IO.File]::WriteAllText((Join-Path $buildLogs 'GeoSandbox-domestic-Unity-pid.txt'), $process.Id.ToString())
$process.WaitForExit()
if ($process.ExitCode -ne 0) { throw "Unity failed: $($process.ExitCode). See $buildLog" }
$apk = Join-Path $isolated 'Builds/GeoSandbox-PICO-Spatial-Domestic.apk'
if (!(Test-Path $apk)) { throw 'Domestic APK missing.' }
Copy-Item $apk (Join-Path $source 'Builds/GeoSandbox-PICO-Spatial-Domestic.apk') -Force
Copy-Item (Join-Path $isolated 'Logs/GeoSandbox-domestic-*') $buildLogs -Force
foreach ($folder in @('Assets/Scenes', 'Assets/GeoSandbox')) {
    Get-ChildItem (Join-Path $isolated $folder) -File -Filter '*Domestic*' | ForEach-Object {
        if ($_.Name -notlike 'README*') {
            Copy-Item $_.FullName (Join-Path $source "$folder/$($_.Name)") -Force
        }
    }
}
Copy-Item (Join-Path $isolated 'Assets/GeoSandbox/Resources/DomesticRasterText') (Join-Path $source 'Assets/GeoSandbox/Resources') -Recurse -Force
Copy-Item (Join-Path $isolated 'Assets/GeoSandbox/Editor/GeoSandboxDomesticSceneBuilder.cs.meta') (Join-Path $source 'Assets/GeoSandbox/Editor') -Force
Write-Output 'Domestic APK, settings, scene and live preview copied to workspace.'
