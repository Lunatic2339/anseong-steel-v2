# Build the same runtime sources with no maps, Resources or StreamingAssets.
param([string]$BuildRoot='D:/AnseongBuilds')
$ErrorActionPreference='Stop'
$root=(Resolve-Path "$PSScriptRoot/../../../..").Path
$game=Join-Path $root Game
$work=Join-Path $BuildRoot '_R7-Work-v6/Unity'
$out=Join-Path $BuildRoot 'R7-Check-v6p2'
$source=Join-Path $game 'Assets/_Anseong/Runtime'
$previous=@($env:UNITY_WHO,$env:R7_GUARD_CAPTURE,$env:GIT_DIR)
$gitDir=git -C $root rev-parse --absolute-git-dir
if ($LASTEXITCODE) {throw 'Cannot locate the repository lock directory'}
foreach ($sub in 'Assets/Runtime','Assets/Editor','Packages','ProjectSettings','Logs') {
    New-Item -ItemType Directory -Force -Path (Join-Path $work $sub) | Out-Null
}
foreach ($file in Get-ChildItem -LiteralPath $source -Recurse -File | Where-Object { $_.Extension -in '.cs','.asmdef' }) {
    $dest=Join-Path "$work/Assets/Runtime" $file.FullName.Substring($source.Length+1)
    New-Item -ItemType Directory -Force -Path (Split-Path $dest) | Out-Null
    Copy-Item -LiteralPath $file.FullName -Destination $dest
}
Copy-Item -LiteralPath "$game/Assets/_Anseong/Editor/GuardBenchBuild.cs" -Destination "$work/Assets/Editor"
foreach ($name in 'ProjectVersion.txt','ProjectSettings.asset') {
    Copy-Item -LiteralPath "$game/ProjectSettings/$name" -Destination "$work/ProjectSettings"
}
$packages=(Get-Content -LiteralPath "$game/Packages/manifest.json" -Raw | ConvertFrom-Json).dependencies
$packages.PSObject.Properties.Remove('com.anseong.foundation')
$packages | Add-Member -NotePropertyName 'com.unity.modules.screencapture' -NotePropertyValue '1.0.0' -Force
$json=@{dependencies=$packages} | ConvertTo-Json -Depth 6
[IO.File]::WriteAllText("$work/Packages/manifest.json",$json)
Push-Location $work
try {
    $env:UNITY_WHO='player-cockpit-R7-guard'
    $env:R7_GUARD_CAPTURE='1'
    $env:GIT_DIR=$gitDir
    & 'C:/Program Files/Git/bin/bash.exe' "$($root.Replace('\','/'))/Tools/unity-turn.sh" -batchmode -projectPath . -quit -executeMethod Anseong.EditorTools.GuardBenchBuild.Build -logFile Logs/Guard-build.log
    if ($LASTEXITCODE) { throw "Check $work/Logs/Guard-build.log" }
    New-Item -Path $out -ItemType Directory -Force | Out-Null
    foreach ($item in Get-ChildItem -LiteralPath "$work/Builds/R7-Guard" | Where-Object { $_.Name -notlike '*DoNotShip*' -and $_.Name -ne 'Logs' }) {
        Copy-Item -LiteralPath $item.FullName -Destination $out -Recurse -Force
    }
    Write-Host "$out/R7-Guard.exe"
} finally {
    $env:UNITY_WHO,$env:R7_GUARD_CAPTURE,$env:GIT_DIR=$previous
    Pop-Location
}
