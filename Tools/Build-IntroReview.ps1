# -GameFolder adds the review launchers to an existing solo build. Both modes then use the same player.
[CmdletBinding(DefaultParameterSetName = 'Standalone')]
param(
    [Parameter(Mandatory = $true, ParameterSetName = 'Standalone')][string]$OutputFolder,
    [Parameter(Mandatory = $true, ParameterSetName = 'Integrated')][string]$GameFolder
)
$ErrorActionPreference = 'Stop'
$ffmpeg = (Get-Command ffmpeg.exe -CommandType Application | Select-Object -First 1).Source
if ($PSCmdlet.ParameterSetName -eq 'Integrated') {
    $target = (Resolve-Path -LiteralPath $GameFolder).Path
    foreach ($file in @('solo.bat','Anseong.exe','Anseong_Data/Managed/Anseong.Runtime.dll')) {
        if (!(Test-Path -LiteralPath "$target/$file" -PathType Leaf)) { throw "Missing $file in solo build" }
    }
    $assembly = [IO.File]::ReadAllBytes("$target/Anseong_Data/Managed/Anseong.Runtime.dll")
    if (![Text.Encoding]::ASCII.GetString($assembly).Contains('IntroReviewClock')) { throw 'Build lacks intro review support' }
} else {
    $target = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($OutputFolder)
    if (Test-Path -LiteralPath $target) { throw "Choose a new output folder: $target" }
    $bash = 'C:/Program Files/Git/bin/bash.exe'
    $previousOut = $env:ANSEONG_REVIEW_OUT
    $previousWho = $env:UNITY_WHO
    Push-Location (Join-Path $PSScriptRoot '../Game')
    try {
        $env:ANSEONG_REVIEW_OUT = $target.Replace('\','/')
        $env:UNITY_WHO = 'VR-Review'
        & $bash ../Tools/unity-turn.sh -batchmode -noaudio -projectPath . -quit -executeMethod Anseong.EditorTools.HangarPlayCheck.BuildIntroReview -logFile Logs/VR-IntroReview-build.log
        if ($LASTEXITCODE -ne 0) { throw 'Unity build failed. See Game/Logs/VR-IntroReview-build.log' }
    } finally {
        Pop-Location
        $env:ANSEONG_REVIEW_OUT = $previousOut
        $env:UNITY_WHO = $previousWho
    }
}

$media = Join-Path $target 'Anseong_Data/StreamingAssets'
if (!(Test-Path -LiteralPath "$media/intro.58.png")) { throw 'Missing 58s still' }
# 1.5 seconds before each cut, including every frame from the 60 fps source.
foreach ($clip in @(@{name='Main'; start='56.500'}, @{name='Black'; start='54.200'})) {
    $dest = Join-Path $media "ReviewFrames/$($clip.name)"
    $null = New-Item -ItemType Directory -Path $dest -Force
    & $ffmpeg -hide_banner -v error -n -ss $clip.start -i "$media/intro.mp4" -an -vf 'fps=60,scale=1920:1080:flags=lanczos' -frames:v 90 -q:v 2 -start_number 0 "$dest/%02d.jpg"
    if ($LASTEXITCODE -ne 0 -or @(Get-ChildItem -LiteralPath $dest -Filter '*.jpg').Count -ne 90) { throw "Failed to export $dest" }
}
@('@echo off', 'start "" "%~dp0Anseong.exe" -mode solo -introReview -noaudio -port 18764 -logFile "%~dp0Review.log"') | Set-Content -Encoding ASCII -LiteralPath "$target/VR-Review.bat"
@('@echo off', 'start "" "%~dp0Anseong.exe" -mode solo -introReview -vrCutOnBlack -noaudio -port 18765 -logFile "%~dp0Review-Black.log"') | Set-Content -Encoding ASCII -LiteralPath "$target/VR-Review-Black.bat"
Write-Output "$target/VR-Review.bat"
