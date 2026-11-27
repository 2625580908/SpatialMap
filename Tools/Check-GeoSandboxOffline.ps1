$ErrorActionPreference = 'Stop'
$unityData = 'C:/Program Files/Unity/Hub/Editor/6000.0.70f1/Editor/Data'
$output = 'Temp/GeoSandboxOfflineCompile'
New-Item -ItemType Directory -Force $output | Out-Null
foreach ($assembly in @('Assembly-CSharp', 'Assembly-CSharp-Editor')) {
    $lines = Get-Content "Library/Bee/artifacts/1300b0aE.dag/$assembly.rsp"
    $lines = $lines | ForEach-Object {
        if ($_ -match '^-out:') { '-out:"' + $output + '/' + $assembly + '.dll"' }
        elseif ($_ -match '^-refout:') { '-refout:"' + $output + '/' + $assembly + '.ref.dll"' }
        elseif ($_ -eq '-r:"Library/Bee/artifacts/1300b0aE.dag/Assembly-CSharp.ref.dll"') {
            '-r:"' + $output + '/Assembly-CSharp.ref.dll"'
        } else { $_ }
    }
    $source = if ($assembly -eq 'Assembly-CSharp') {
        '"Assets/GeoSandbox/Runtime/GeoSandboxOfflineModels.cs"'
    } else { '"Assets/GeoSandbox/Editor/GeoSandboxOfflineSceneBuilder.cs"' }
    if ($lines -notcontains $source) { $lines += $source }
    if ($assembly -eq 'Assembly-CSharp-Editor' -and $lines -notcontains '"Assets/GeoSandbox/Editor/GeoSandboxOfflineCheck.cs"') {
        $lines += '"Assets/GeoSandbox/Editor/GeoSandboxOfflineCheck.cs"'
    }
    $rsp = "$output/$assembly.rsp"
    [IO.File]::WriteAllLines((Join-Path (Get-Location) $rsp), $lines)
    & "$unityData/NetCoreRuntime/dotnet.exe" "$unityData/DotNetSdkRoslyn/csc.dll" "@$rsp" *> "$output/$assembly.log"
    if ($LASTEXITCODE -ne 0) {
        Get-Content "$output/$assembly.log"
        exit $LASTEXITCODE
    }
}
Get-Content "$output/Assembly-CSharp.log"
Get-Content "$output/Assembly-CSharp-Editor.log"
$androidLines = Get-Content 'Library/Bee/artifacts/1300b0aPDevDbg.dag/Assembly-CSharp.rsp'
$androidLines = $androidLines | ForEach-Object {
    if ($_ -match '^-out:') { '-out:"' + $output + '/Assembly-CSharp-Android.dll"' }
    elseif ($_ -match '^-refout:') { '-refout:"' + $output + '/Assembly-CSharp-Android.ref.dll"' }
    else { $_ }
}
$offlineSource = '"Assets/GeoSandbox/Runtime/GeoSandboxOfflineModels.cs"'
if ($androidLines -notcontains $offlineSource) { $androidLines += $offlineSource }
$androidRsp = "$output/Assembly-CSharp-Android.rsp"
[IO.File]::WriteAllLines((Join-Path (Get-Location) $androidRsp), $androidLines)
& "$unityData/NetCoreRuntime/dotnet.exe" "$unityData/DotNetSdkRoslyn/csc.dll" "@$androidRsp" *> "$output/Assembly-CSharp-Android.log"
Get-Content "$output/Assembly-CSharp-Android.log"
exit $LASTEXITCODE
