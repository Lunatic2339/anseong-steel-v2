#requires -Version 5.1
# Only the separated 8.2G launcher can request an unloaded game session key.
param([switch]$CheckOnly,[switch]$WithMonitor,[switch]$UnloadedGame,[switch]$MeasureOnly)
if($MeasureOnly){$UnloadedGame=$true}
$ErrorActionPreference='Stop'
$exe=Join-Path $PSScriptRoot 'Anseong.exe'
$reader=Join-Path $PSScriptRoot 'ReadSensor.ps1'
if(!(Test-Path -LiteralPath $reader)){$reader=Join-Path $PSScriptRoot '../r7/station_ota/ReadSensor.ps1'}
if(!$CheckOnly -and !(Test-Path -LiteralPath $exe)){throw 'Anseong.exe is missing'}
$gameId=0
$trimL=$trimR=0
$version=if($UnloadedGame){'8.2G'}else{'8.0L'}
$mode=if($UnloadedGame){'BENCH'}else{'LOCKED'}
if($UnloadedGame -and !$CheckOnly){
    if(Get-Process -Name Anseong,R7-Guard -ErrorAction SilentlyContinue){throw '기존 게임 또는 점검 앱을 닫으세요.'}
    if($MeasureOnly){
        Write-Host '기록 전용 VR   ·   모터 구동 요청 없음   ·   양팔 거리와 엔코더 기록' -ForegroundColor Cyan
    } else {
        Write-Host 'ATLAS 8.2G   |   트리거를 놓으면 모터가 움직일 수 있습니다.' -ForegroundColor Yellow
        Write-Host '미착용 · 와이어와 하중 완전 분리 · 고정 시험대 · 덮개와 독립 차단 수단 필수' -ForegroundColor Yellow
        Write-Host '보정 중 B 또는 게임 창에서 F8로 중지. 정상 엔딩은 전기 제동, 정지 고정력 없음.'
        Write-Host 'Y는 팔을 접을 때부터 회수합니다. 첫 보정에 실측 여유를 반영하려면 Y 뒤에 왼쪽과 오른쪽 mm를 띄어 쓰세요.'
        Write-Host '각각 0 또는 10~100 mm. 모르면 Y만 입력하세요. 다음 판에 초기값을 재사용하지 않습니다.'
        $answer=(Read-Host '두 장치 조건 확인 후 Y 또는 Y 왼쪽mm 오른쪽mm').Trim()
        if($answer -match '^Y\s+([0-9]{1,3})\s+([0-9]{1,3})$'){
            $trimL=[int]$Matches[1]
            $trimR=[int]$Matches[2]
            foreach($v in $trimL,$trimR){if($v -ne 0 -and ($v -lt 10 -or $v -gt 100)){throw '범위 밖 초기 길이. 실행하지 않았습니다.'}}
        }elseif($answer -ne 'Y'){Write-Host '실행 취소';return}
        Write-Host "첫 보정 기준  L $trimL mm   R $trimR mm   /   엔코더 이동량 차감, 장력 측정 불가"
    }
}
$failed=@()
try {
    Write-Host "ATLAS $version  |  양팔 센서와 출력 상태 확인 중"
    foreach($side in 'Left','Right'){
        $s=$null
        for($attempt=1;$attempt -le 3;$attempt++){
            try {
                $s=& $reader -Hand $side -Count 1 -AtlasSession:(!$CheckOnly) -UnloadedGame:$UnloadedGame
                break
            } catch {
                Write-Host "$side   $attempt/3   $($_.Exception.Message)" -ForegroundColor Yellow
                if($attempt -lt 3){Start-Sleep -Milliseconds 350}
            }
        }
        if(!$s -or $s.Version -ne $version -or $s.Lock -ne $mode -or $s.PWM -ne 0 -or $s.Magnet -ne 'MAG_OK' -or $s.Model -eq 'FAULT' -or $s.Ack -ne 0 -or $s.ReportAgeMs -gt 180){
            if($s -and $s.Version -ne $version){Write-Host "$side   설치됨 $($s.Version)   필요 $version   Firmware 폴더를 확인하세요." -ForegroundColor Yellow}
            $failed+=$side
            continue
        }
        Write-Host "$side   $($s.Version)  $($s.Lock)   $($s.Magnet)   Raw $($s.Raw)    PWM $($s.PWM)  요청 $($s.Model)"
    }
    if(!$UnloadedGame){Write-Host '출력 잠금 시험판입니다. HOLD는 고정 요청입니다. 실제 줄을 잡아 주지 않습니다.'}
    if($failed.Count){
        Write-Host "확인 실패  $($failed -join ', ')    보드 USB 전원과 Wi-Fi 연결, 센서 상태를 점검하세요." -ForegroundColor Yellow
        Write-Host '연동 실행을 보류했습니다. 연결과 펌웨어를 확인하세요. 게임만 실행할 때는 solo.bat을 사용하세요.'
    } elseif(!$CheckOnly){
        $env:ATLAS_TRIM_L=[string]$trimL
        $env:ATLAS_TRIM_R=[string]$trimR
        $env:ATLAS_REPORT=Join-Path $PSScriptRoot ('Reports/'+(Get-Date -Format 'yyyyMMdd-HHmmss-fff'))
        [IO.Directory]::CreateDirectory($env:ATLAS_REPORT)|Out-Null
        Write-Host "기록  $env:ATLAS_REPORT"
        $options=@('-mode','solo','-atlasMonitor')
        if($UnloadedGame){$options+='-atlasUnloaded'}
        if($MeasureOnly){$options+='-atlasMeasure'}
        $p=Start-Process -FilePath $exe -WorkingDirectory $PSScriptRoot -ArgumentList $options -WindowStyle Normal -PassThru
        $gameId=$p.Id
        # Attach another monitor to this run without copying game credentials.
        try {[IO.File]::WriteAllText((Join-Path $env:ATLAS_REPORT 'game.pid'),[string]$gameId)}
        catch {Write-Warning '게임 기록에 실행 번호를 남기지 못했습니다.'}
    }
} finally {
    $env:ATLAS_SENSOR_L=$null
    $env:ATLAS_SENSOR_R=$null
    $env:ATLAS_REPORT=$null
    $env:ATLAS_TRIM_L=$null
    $env:ATLAS_TRIM_R=$null
}
if($gameId -gt 0 -and $UnloadedGame){
    $reportTool=Join-Path $PSScriptRoot 'Results.ps1'
    if(Test-Path -LiteralPath $reportTool){
        try {
            # Started only after game credentials were dropped in the parent.
            $psExe=Join-Path $env:SystemRoot 'System32\WindowsPowerShell\v1.0\powershell.exe'
            Start-Process -FilePath $psExe -WindowStyle Hidden -WorkingDirectory $PSScriptRoot -ArgumentList @(
                '-NoProfile','-NonInteractive','-File',('"{0}"' -f $reportTool),'-WaitForGame',"$gameId")
        }catch{ Write-Warning '게임 종료 후 R8-Results.bat으로 결과를 확인하세요.' }
    }
}
if($WithMonitor -and !$CheckOnly){
    & (Join-Path $PSScriptRoot 'R8Live.ps1') -GameId $gameId -CheckFailed:($failed.Count -gt 0)
}
if($failed.Count){exit 1}
