#requires -Version 7.0
# R8 output-locked model. The game process never receives an OTA password.
param([switch]$CheckOnly)
$ErrorActionPreference='Stop'
$exe=Join-Path $PSScriptRoot 'Anseong.exe'
$reader=Join-Path $PSScriptRoot 'ReadSensor.ps1'
if(!(Test-Path -LiteralPath $reader)){$reader=Join-Path $PSScriptRoot '../r7/station_ota/ReadSensor.ps1'}
if(!$CheckOnly -and !(Test-Path -LiteralPath $exe)){throw 'Anseong.exe is missing'}
try {
    Write-Host 'ATLAS R8  |  양팔 센서와 출력 잠금 확인 중'
    foreach($side in 'Left','Right'){
        $s=& $reader -Hand $side -Count 1 -AtlasSession
        if ($s.Version -ne '8.0L' -or $s.Lock -ne 'LOCKED' -or $s.PWM -ne 0) {throw "$side R8 check failed"}
        Write-Host "$side   $($s.Version)  $($s.Lock)   $($s.Magnet)   Raw $($s.Raw)    PWM $($s.PWM)  요청 $($s.Model)"
    }
    Write-Host '출력 잠금 시험판입니다. HOLD는 고정 요청입니다. 실제 줄을 잡아 주지 않습니다.'
    if($CheckOnly){return}
    $env:ATLAS_REPORT=Join-Path $PSScriptRoot ('Reports/'+(Get-Date -Format 'yyyyMMdd-HHmmss-fff'))
    [IO.Directory]::CreateDirectory($env:ATLAS_REPORT)|Out-Null
    Write-Host "기록  $env:ATLAS_REPORT"
    $p=Start-Process -FilePath $exe -WorkingDirectory $PSScriptRoot -ArgumentList @('-mode','solo','-atlasMonitor') -WindowStyle Normal -PassThru
} finally {
    $env:ATLAS_SENSOR_L=$null
    $env:ATLAS_SENSOR_R=$null
    $env:ATLAS_REPORT=$null
}
