param([string]$MirrorRoot = '', [string]$LogsDirectory = '')
$ErrorActionPreference = 'Stop'
$installed = 'C:/Program Files/Unity/Hub/Editor/6000.0.70f1/Editor'
$mirror = if ($MirrorRoot) { Join-Path $MirrorRoot 'Editor' } else { Join-Path (Get-Location) 'Temp/GeoSandboxUnity/Editor' }
$mirrorLogs = if ($LogsDirectory) { $LogsDirectory } else { Join-Path (Get-Location) 'Logs' }
New-Item -ItemType Directory -Force $mirrorLogs | Out-Null
New-Item -ItemType Directory -Force $mirror | Out-Null
function Mirror-Children([string]$from, [string]$to, [string[]]$except) {
    New-Item -ItemType Directory -Force $to | Out-Null
    foreach ($item in Get-ChildItem $from) {
        if ($except -contains $item.Name -or $item.Extension -eq '.pdb') { continue }
        $destination = Join-Path $to $item.Name
        if (Test-Path $destination) { continue }
        if ($item.PSIsContainer) {
            $copyLog = Join-Path $mirrorLogs ("GeoSandbox-mirror-" + $item.Name + ".log")
            & robocopy.exe $item.FullName $destination /E /MT:16 /R:1 /W:1 /XJ /XF *.pdb /NFL /NDL *> $copyLog
            if ($LASTEXITCODE -gt 7) { Get-Content $copyLog; throw "Mirror copy failed: $($item.Name)" }
        } else {
            Copy-Item $item.FullName $destination
        }
    }
}
# All installed files remain unchanged. Only the local trigger is substituted.
Mirror-Children $installed $mirror @('Data', 'BugReporter')
Mirror-Children "$installed/Data" "$mirror/Data" @('Tools')
Mirror-Children "$installed/Data/Tools" "$mirror/Data/Tools" @('Compilation')
Mirror-Children "$installed/Data/Tools/Compilation" "$mirror/Data/Tools/Compilation" @('Unity.ILPP.Trigger')
$triggerDirectory = "$mirror/Data/Tools/Compilation/Unity.ILPP.Trigger"
New-Item -ItemType Directory -Force $triggerDirectory | Out-Null
Copy-Item 'C:/Program Files/Unity/Hub/Editor/6000.3.26f1/Editor/Data/Tools/BuildPipeline/Compilation/Unity.ILPP.Trigger/Unity.ILPP.Trigger.exe' $triggerDirectory -Force
Write-Output "$mirror/Unity.exe"
