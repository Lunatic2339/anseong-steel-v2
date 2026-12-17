#requires -Version 5.1
# 착용판 9.0P: 두 보드를 확인하고 게임을 연다. -CheckOnly는 상태만 본다.
param([switch]$CheckOnly,[switch]$Full)
$ErrorActionPreference='Stop'
$exe=Join-Path $PSScriptRoot 'Anseong.exe'
$reader=Join-Path $PSScriptRoot 'ReadSensor.ps1'
if(!(Test-Path -LiteralPath $reader)){$reader=Join-Path $PSScriptRoot '../r7/station_ota/ReadSensor.ps1'}
if(!$CheckOnly -and !(Test-Path -LiteralPath $exe)){throw 'Anseong.exe가 없습니다'}
if(!$CheckOnly -and (Get-Process -Name Anseong -ErrorAction SilentlyContinue)){throw '열려 있는 게임을 먼저 닫으세요.'}
$failed=@()
try {
    foreach($side in 'Left','Right'){
        $s=$null
        # 보드가 와이파이에 다시 붙는 데 몇 초 걸릴 수 있다: 30초쯤 기다려 준다.
        for($attempt=1;$attempt -le 10;$attempt++){
            try { $s=& $reader -Hand $side -Count 1 -AtlasSession:(!$CheckOnly) -UnloadedGame; break }
            catch {
                Write-Host "$side   $attempt/10   응답 없음, 기다리는 중" -ForegroundColor Yellow
                if($attempt -lt 10){Start-Sleep -Milliseconds 1500}
            }
        }
        if(!$s -or $s.Version -ne '9.0P' -or $s.Magnet -ne 'MAG_OK'){
            if($s){Write-Host "$side   설치된 판 $($s.Version)   자석 $($s.Magnet)" -ForegroundColor Yellow}
            $failed+=$side
            continue
        }
        Write-Host "$side   $($s.Version)   $($s.Model)   $($s.PreviewPct)   엔코더 $($s.Raw)   신호 $($s.RSSI)dBm" -ForegroundColor Green
    }
    if($failed.Count){
        Write-Host "확인 실패: $($failed -join ', ')   보드 전원과 와이파이를 확인하세요. 장치 없이 하려면 solo.bat." -ForegroundColor Yellow
    } elseif(!$CheckOnly){
        $env:ATLAS_TRIM_L='0'
        $env:ATLAS_TRIM_R='0'
        $env:ATLAS_REPORT=Join-Path $PSScriptRoot ('Reports/'+(Get-Date -Format 'yyyyMMdd-HHmmss-fff'))
        [IO.Directory]::CreateDirectory($env:ATLAS_REPORT)|Out-Null
        Write-Host "기록  $env:ATLAS_REPORT"
        $launch=@('-mode','solo','-atlasMonitor','-atlasUnloaded')
        # -Full(PlayFull.bat): 테두리 없는 전체 화면에, 전투 동안 PC 화면을 넓은 시야로 따로 그린다.
        # 아니면(Play.bat) 지금까지처럼 창에 헤드셋 한쪽 눈 화면으로 시작한다. 어느 쪽이든 F3으로 넓은 화면을 켜고 끈다.
        if($Full){ $launch+=@('-screen-fullscreen','1','-window-mode','borderless') }
        else { $launch+=@('-screen-fullscreen','0','-screen-width','1280','-screen-height','800','-narrowMonitor') }
        Start-Process -FilePath $exe -WorkingDirectory $PSScriptRoot -ArgumentList $launch | Out-Null
        Write-Host '게임을 열었습니다. 멈추려면 게임 창에서 F8.'
    }
} finally {
    $env:ATLAS_SENSOR_L=$null
    $env:ATLAS_SENSOR_R=$null
    $env:ATLAS_REPORT=$null
    $env:ATLAS_TRIM_L=$null
    $env:ATLAS_TRIM_R=$null
}
if($failed.Count){exit 1}
