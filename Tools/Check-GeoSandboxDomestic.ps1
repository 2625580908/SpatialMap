param([string]$OutputDirectory = 'Temp/GeoSandboxDomesticCompile')
$ErrorActionPreference = 'Stop'
$unityData = 'C:/Program Files/Unity/Hub/Editor/6000.0.70f1/Editor/Data'
$output = $OutputDirectory.Replace('\', '/')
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
    $additional = if ($assembly -eq 'Assembly-CSharp') { @('Runtime/GeoSandboxOfflineModels.cs') }
        else { @('Editor/GeoSandboxOfflineSceneBuilder.cs', 'Editor/GeoSandboxOfflineCheck.cs', 'Editor/GeoSandboxDomesticSceneBuilder.cs') }
    foreach ($file in $additional) {
        $entry = '"Assets/GeoSandbox/' + $file + '"'
        if ($lines -notcontains $entry) { $lines += $entry }
    }
    $rsp = "$output/$assembly.rsp"
    $responsePath = if ([IO.Path]::IsPathRooted($rsp)) { $rsp } else { Join-Path (Get-Location) $rsp }
    [IO.File]::WriteAllLines($responsePath, $lines)
    & "$unityData/NetCoreRuntime/dotnet.exe" "$unityData/DotNetSdkRoslyn/csc.dll" "@$rsp" *> "$output/$assembly.log"
    if ($LASTEXITCODE -ne 0) { Get-Content "$output/$assembly.log"; exit $LASTEXITCODE }
    Get-Content "$output/$assembly.log"
}
