param([switch]$ReuseCopy, [string]$UnityExecutable = 'C:/Program Files/Unity/Hub/Editor/6000.0.70f1/Editor/Unity.exe')
$ErrorActionPreference = 'Stop'
$source = (Get-Location).Path
$isolated = Join-Path $source 'Temp/GeoSandboxOfflineBuild'
$logDirectory = Join-Path $source 'Logs'
New-Item -ItemType Directory -Force $isolated | Out-Null
foreach ($folder in $(if ($ReuseCopy) { @() } else { @('Assets', 'Packages', 'ProjectSettings', 'Library') })) {
    $copyLog = Join-Path $logDirectory "GeoSandbox-offline-copy-$folder.log"
    & robocopy.exe (Join-Path $source $folder) (Join-Path $isolated $folder) /E /MT:16 /R:1 /W:1 /XJ /NFL /NDL *> $copyLog
    if ($LASTEXITCODE -gt 7) { Get-Content $copyLog; throw "Copy failed: $folder" }
}
# Refresh changed source while retaining the compiled native code cache.
foreach ($relative in @('Assets/GeoSandbox/Editor/GeoSandboxOfflineSceneBuilder.cs',
    'Assets/GeoSandbox/Runtime/GeoSandboxOfflineModels.cs', 'Assets/GeoSandbox/Runtime/GeoSandboxPage.cs')) {
    Copy-Item (Join-Path $source $relative) (Join-Path $isolated $relative) -Force
}
# Copied Gradle/Data directories retain files from previous APKs even when their
# source Resources no longer exist. Remove these generated outputs before packaging.
& python (Join-Path $source 'Tools/Clean-GeoSandboxOfflineOutputs.py')
if ($LASTEXITCODE -ne 0) { throw 'Isolated generated-output cleanup failed.' }
# This isolated build does not need the online credentials or its build request.
$privateConfig = Join-Path $isolated 'Assets/GeoSandbox/Resources/GeoSandboxPicoConfig.json'
if (Test-Path $privateConfig) { Remove-Item $privateConfig }
New-Item -ItemType Directory -Force (Join-Path $isolated 'Logs') | Out-Null
$unity = $UnityExecutable
$buildLog = Join-Path $logDirectory 'GeoSandbox-offline-Unity.log'
$arguments = @('-projectPath', "`"$isolated`"", '-executeMethod', 'GeoSandboxOfflineSceneBuilder.BuildApk',
    '-quit', '-logFile', "`"$buildLog`"")
$process = Start-Process $unity -ArgumentList $arguments -PassThru
[IO.File]::WriteAllText((Join-Path $logDirectory 'GeoSandbox-offline-Unity-pid.txt'), $process.Id.ToString())
$process.WaitForExit()
if ($process.ExitCode -ne 0) { throw "Unity failed with exit code $($process.ExitCode). See $buildLog" }
$apk = Join-Path $isolated 'Builds/GeoSandbox-PICO-Spatial-Offline.apk'
if (!(Test-Path $apk)) { throw 'Unity exited without creating the offline APK.' }
Copy-Item $apk (Join-Path $source 'Builds/GeoSandbox-PICO-Spatial-Offline.apk')
Copy-Item (Join-Path $isolated 'Logs/GeoSandbox-offline-*') $logDirectory -Force
# Bring back only offline assets; the active online scene and its assets stay intact.
foreach ($folder in @('Assets/Scenes', 'Assets/GeoSandbox', 'Assets/GeoSandbox/Resources')) {
    Get-ChildItem (Join-Path $isolated $folder) -File -Filter '*Offline*' | ForEach-Object {
        Copy-Item $_.FullName (Join-Path $source "$folder/$($_.Name)") -Force
    }
}
$rasterSource = Join-Path $isolated 'Assets/GeoSandbox/Resources/OfflineRasterText'
Copy-Item $rasterSource (Join-Path $source 'Assets/GeoSandbox/Resources') -Recurse -Force
foreach ($relative in @('Assets/GeoSandbox/Runtime/GeoSandboxOfflineModels.cs.meta',
    'Assets/GeoSandbox/Editor/GeoSandboxOfflineSceneBuilder.cs.meta',
    'Assets/GeoSandbox/Editor/GeoSandboxOfflineCheck.cs.meta')) {
    if (!(Test-Path (Join-Path $source $relative))) {
        Copy-Item (Join-Path $isolated $relative) (Join-Path $source $relative)
    } elseif ($relative -eq 'Assets/GeoSandbox/Runtime/GeoSandboxOfflineModels.cs.meta') {
        $isolatedGuid = [regex]::Match((Get-Content (Join-Path $isolated $relative) -Raw), 'guid:\s*([a-f0-9]{32})').Groups[1].Value
        $sourceGuid = [regex]::Match((Get-Content (Join-Path $source $relative) -Raw), 'guid:\s*([a-f0-9]{32})').Groups[1].Value
        if ($sourceGuid -and $isolatedGuid -and $sourceGuid -ne $isolatedGuid) {
            $sceneFile = Join-Path $source 'Assets/Scenes/GeoSandboxOffline.unity'
            $sceneText = (Get-Content $sceneFile -Raw).Replace($isolatedGuid, $sourceGuid)
            [IO.File]::WriteAllText($sceneFile, $sceneText)
        }
    }
}
Write-Output 'Offline APK and offline scene assets copied to the workspace.'
