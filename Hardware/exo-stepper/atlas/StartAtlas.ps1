#requires -Version 5.1
# The game process receives scoped sensor-read credentials only.
param([switch]$CheckOnly,[switch]$WithMonitor)
$ErrorActionPreference='Stop'
$exe=Join-Path $PSScriptRoot 'Anseong.exe'
$reader=Join-Path $PSScriptRoot 'ReadSensor.ps1'
if(!(Test-Path -LiteralPath $reader)){$reader=Join-Path $PSScriptRoot '../r7/station_ota/ReadSensor.ps1'}
if(!$CheckOnly -and !(Test-Path -LiteralPath $exe)){throw 'Anseong.exe is missing'}
$gameId=0
$failed=@()
try {
    Write-Host 'ATLAS R8  |  양팔 센서와 출력 잠금 확인 중'
    foreach($side in 'Left','Right'){
        $s=$null
        for($attempt=1;$attempt -le 3;$attempt++){
            try {
                $s=& $reader -Hand $side -Count 1 -AtlasSession
                break
            } catch {
                Write-Host "$side   $attempt/3   $($_.Exception.Message)" -ForegroundColor Yellow
                if($attempt -lt 3){Start-Sleep -Milliseconds 350}
            }
        }
        if(!$s -or $s.Version -ne '8.0L' -or $s.Lock -ne 'LOCKED' -or $s.PWM -ne 0){
            $failed+=$side
            continue
        }
        Write-Host "$side   $($s.Version)  $($s.Lock)   $($s.Magnet)   Raw $($s.Raw)    PWM $($s.PWM)  요청 $($s.Model)"
    }
    Write-Host '출력 잠금 시험판입니다. HOLD는 고정 요청입니다. 실제 줄을 잡아 주지 않습니다.'
    if($failed.Count){
        Write-Host "확인 실패  $($failed -join ', ')    보드 USB 전원과 Wi-Fi 연결, 센서 상태를 점검하세요." -ForegroundColor Yellow
        Write-Host '연동 실행을 보류했습니다. 연결 후 FFB.bat으로 다시 실행하세요. 게임만 실행할 때는 solo.bat을 사용하세요.'
    } elseif(!$CheckOnly){
        $env:ATLAS_REPORT=Join-Path $PSScriptRoot ('Reports/'+(Get-Date -Format 'yyyyMMdd-HHmmss-fff'))
        [IO.Directory]::CreateDirectory($env:ATLAS_REPORT)|Out-Null
        Write-Host "기록  $env:ATLAS_REPORT"
        $p=Start-Process -FilePath $exe -WorkingDirectory $PSScriptRoot -ArgumentList @('-mode','solo','-atlasMonitor') -WindowStyle Normal -PassThru
        $gameId=$p.Id
        # Attach another monitor to this run without copying game credentials.
        try {[IO.File]::WriteAllText((Join-Path $env:ATLAS_REPORT 'game.pid'),[string]$gameId)}
        catch {Write-Warning '게임 기록에 실행 번호를 남기지 못했습니다.'}
    }
} finally {
    $env:ATLAS_SENSOR_L=$null
    $env:ATLAS_SENSOR_R=$null
    $env:ATLAS_REPORT=$null
}
if($WithMonitor -and !$CheckOnly){
    & (Join-Path $PSScriptRoot 'R8Live.ps1') -GameId $gameId -CheckFailed:($failed.Count -gt 0)
}
if($failed.Count){exit 1}
