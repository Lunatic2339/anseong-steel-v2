#requires -Version 5.1
# 착용판 9.0P의 따로 둔 판(r9-noenc): 두 보드를 확인하고 게임을 연다. -CheckOnly는 상태만 본다.
# 원래 판과 다른 점은 게임에 -atlasBorrow를 주는 것 하나다: 엔코더를 못 읽는 팔을 스텝 수로 돌리고,
# 그 팔에 다른 팔이 보정에서 잰 값을 전한다. 보드의 펌웨어(r9-noenc)는 이 스위치를 준 게임에서만 그렇게 돈다.
# -Turn: 엔코더 없는 팔의 감는 방향을 반대로(-atlasBorrowTurn). 그 팔이 푸는 쪽으로 돌 때 쓴다.
param([switch]$CheckOnly,[switch]$Full,[switch]$Turn)
$ErrorActionPreference='Stop'
$exe=Join-Path $PSScriptRoot 'Anseong.exe'
$reader=Join-Path $PSScriptRoot 'ReadSensor.ps1'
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
                # 붙어 있는데도 확인이 안 될 수 있다(센서 쪽): 까닭을 같이 보인다.
                $why=switch -Wildcard ($_.Exception.Message){
                    'Invalid angle' {'센서가 자석을 못 읽음'}
                    'Sensor * is not ready*' {'센서 준비 안 됨'}
                    'Game board not idle' {'보드가 아직 움직이는 중'}
                    'Board identity not verified' {'응답 없음'}
                    'No Wi-Fi route' {'응답 없음'}
                    'No verified sensor data*' {'응답 없음'}
                    default {$_}
                }
                Write-Host "$side   $attempt/10   $why, 기다리는 중" -ForegroundColor Yellow
                if($attempt -lt 10){Start-Sleep -Milliseconds 1500}
            }
        }
        if(!$s -or $s.Version -ne '9.0P'){
            if($s){Write-Host "$side   설치된 판 $($s.Version)" -ForegroundColor Yellow}
            $failed+=$side
            continue
        }
        if($s.Raw -lt 0 -or $s.Magnet -ne 'MAG_OK'){
            # 보드는 붙어 있는데 엔코더를 못 읽는다(선이 빠졌거나 센서가 죽었다): 게임은 열고, 그 팔만 포스피드백 없이 한다.
            $why=if($s.Ack -ne 0 -or $s.Status -lt 0){'센서 칩이 답하지 않음(센서 선)'}else{'자석을 못 잡음'}
            # 상태 한 칸의 까닭 글자가 n이면 r9-noenc 펌웨어다: 이 폴더의 게임이 켜 주면 스텝 수로 감는다.
            if("$($s.PreviewPct)" -match '^[^/]*/\d+/\d+[FR][+\-0]n'){
                $way=if($Turn){' 감는 방향은 반대로 합니다.'}else{''}
                Write-Host "$side   $($s.Version)   $($s.Model)   엔코더를 못 읽음, $why. 이 폴더의 게임에서는 스텝 수로 대신 감고, 보정에서는 다른 팔이 감은 만큼 감습니다.$way" -ForegroundColor Yellow
            } else {
                Write-Host "$side   $($s.Version)   $($s.Model)   엔코더를 못 읽음, $why. 게임은 엽니다. 이 보드에는 엔코더 없이 감는 펌웨어(r9-noenc)가 올라가 있지 않아, 이 팔은 포스피드백 없이 합니다." -ForegroundColor Magenta
            }
            continue
        }
        Write-Host "$side   $($s.Version)   $($s.Model)   $($s.PreviewPct)   엔코더 $($s.Raw)   신호 $($s.RSSI)dBm" -ForegroundColor Green
        # 자석이 센서에서 멀거나(16) 너무 가까우면(8) 센서가 표시를 낸다. 각도는 읽히니 게임은 한다.
        if($s.Status -band 128){Write-Host "$side   엔코더를 못 읽어 스텝 수로 대신 감습니다(줄이 팽팽한지는 재지 못합니다). 보정에서는 다른 팔이 감은 만큼 감습니다." -ForegroundColor Yellow}
        elseif($s.Status -band 16){Write-Host "$side   센서와 자석 사이가 벌어져 약하게 읽힙니다. 게임은 됩니다. 더 벌어지면 그 팔 모터가 멈춥니다." -ForegroundColor Yellow}
        elseif($s.Status -band 8){Write-Host "$side   자석이 센서에 너무 가깝게 읽힙니다. 게임은 됩니다." -ForegroundColor Yellow}
    }
    if($failed.Count){
        Write-Host "확인 실패: $($failed -join ', ')   보드 전원과 와이파이를 확인하세요. 장치 없이 하려면 solo.bat." -ForegroundColor Yellow
    } elseif(!$CheckOnly){
        $env:ATLAS_TRIM_L='0'
        $env:ATLAS_TRIM_R='0'
        $env:ATLAS_REPORT=Join-Path $PSScriptRoot ('Reports/'+(Get-Date -Format 'yyyyMMdd-HHmmss-fff'))
        [IO.Directory]::CreateDirectory($env:ATLAS_REPORT)|Out-Null
        Write-Host "기록  $env:ATLAS_REPORT"
        $launch=@('-mode','solo','-atlasMonitor','-atlasUnloaded',$(if($Turn){'-atlasBorrowTurn'}else{'-atlasBorrow'}))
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
