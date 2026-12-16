# Interactive, one board at a time. No game, COM port or motor commands.
[CmdletBinding(SupportsShouldProcess)]
param([ValidateSet('Left','Right')][string]$Hand,[ValidateSet('Game','Locked')][string]$Mode)
$ErrorActionPreference='Stop'
Write-Host 'ATLAS   /   R8   ·   이 PC에 등록된 ESP32 한 대 교체' -ForegroundColor Cyan
Write-Host '교체하면 보드가 재부팅됩니다. 미착용, 와이어와 하중 분리, 회전부 덮개 및 독립 차단 수단을 확인하세요.'
Write-Host '양쪽 모터 12V와 외부 VIN을 분리하세요. ESP32는 USB로만 전원을 공급하세요.' -ForegroundColor Yellow
Write-Host '게임과 점검 앱을 닫고 실물과 일치하는 쪽만 선택하세요. 양쪽 모두 개정 L298N 전용입니다.'
if(Get-Process -Name Anseong,R7-Guard -ErrorAction SilentlyContinue){throw '게임과 점검 앱을 종료한 뒤 다시 시도하세요.'}
if(!$Hand){
    $choice=Read-Host '대상 선택   L 왼쪽  /  R 오른쪽  /  Enter 취소'
    if($choice -eq 'L'){$Hand='Left'}elseif($choice -eq 'R'){$Hand='Right'}else{return}
}
if(!$Mode){
    $choice=Read-Host 'G 무부하 VR 8.1G  /  L 게임용 출력 잠금 8.0L 복구  /  Enter 취소'
    if($choice -eq 'G'){$Mode='Game'}elseif($choice -eq 'L'){$Mode='Locked'}else{return}
}
$version=if($Mode -eq 'Game'){'8.1G'}else{'8.0L'}
$expected="$Hand $version"
$file=Join-Path $PSScriptRoot "Images\$Mode\$Hand.bin"
$tool=Join-Path $PSScriptRoot 'Tools\Upload.ps1'
$args8=@{Hand=$Hand;MatchImage=$file;R8Game=($Mode -eq 'Game');R8Locked=($Mode -eq 'Locked')}
if($WhatIfPreference){& $tool @args8 -WhatIf;return}
if((Read-Host "위 조건과 USB 단독 전원을 확인했다면 [$expected] 안의 내용만 입력하세요") -cne $expected){
    Write-Host '취소했습니다.'
    return
}
if($PSCmdlet.ShouldProcess($expected,'보드 펌웨어 교체 후 재시작')){
    $reply=& $tool @args8
    if($reply -match '^ArduinoOTA acknowledged'){
        Write-Host '전송 확인. 보드 재시작과 센서 응답을 기다립니다.'
        Start-Sleep -Seconds 3
        $reader=Join-Path $PSScriptRoot 'Tools\ReadSensor.ps1'
        for($i=0;$i -lt 10;$i++){
            try {
                $v=& $reader -Hand $Hand -Count 1
                if($v.Version -eq $version -and $v.Magnet -eq 'MAG_OK' -and $v.Ack -eq 0 -and
                    $v.PWM -eq 0 -and $v.ReportAgeMs -le 180 -and ($version -eq '8.0L' -or $v.Model -eq 'IDLE')){
                    Write-Host "$Hand   $version   $($v.Magnet)   PWM 0   재시작 확인" -ForegroundColor Green
                    return
                }
            } catch { Write-Host '응답 대기 중' }
            Start-Sleep -Milliseconds 650
        }
        throw '재시작 또는 센서 응답 미확인. 12V를 연결하거나 게임을 실행하지 마세요.'
    } else { Write-Host '전송 확인이 없습니다. 상태를 확인하기 전에는 구동하지 마세요.' }
}
