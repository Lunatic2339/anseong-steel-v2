#requires -Version 5.1
# 착용판 9.0P: 게임하는 동안 두 보드가 붙어 있는지 1초마다 본다. 끊기면 빨간 줄로 알린다(소리는 내지 않는다: 체험 중인 분들이 있다).
# 보드에는 핑과 읽기 전용 상태 물음만 보낸다(게임이 보내는 것에는 끼어들지 않는다). 끊김과 돌아옴은 Reports/watch-날짜.txt에 남는다.
param([int]$Seconds=0)
$ErrorActionPreference='Continue'
$reader=Join-Path $PSScriptRoot 'ReadSensor.ps1'
if(!(Test-Path -LiteralPath $reader)){$reader=Join-Path $PSScriptRoot '../r7/station_ota/ReadSensor.ps1'}
$boards=@()
foreach($h in 'Left','Right'){
    $ip=$null
    try { $ip=(Get-Content -LiteralPath "D:\AnseongBuilds\R7-$h-OTA\Private\$($h.ToLowerInvariant()).json" -Raw -ErrorAction Stop | ConvertFrom-Json).Address } catch {}
    if($ip -notmatch '^172\.30\.1\.[0-9]{1,3}$'){ $ip=if($h -eq 'Left'){'172.30.1.73'}else{'172.30.1.57'} }
    $boards+=[pscustomobject]@{Hand=$h;Name=$(if($h -eq 'Left'){'왼쪽'}else{'오른쪽'});Ip=$ip;Up=$null;Since=Get-Date;Miss=0;Nag=Get-Date}
}
$folder=Join-Path $PSScriptRoot 'Reports'
[IO.Directory]::CreateDirectory($folder)|Out-Null
$log=Join-Path $folder ('watch-'+(Get-Date -Format 'yyyyMMdd')+'.txt')
$ping=New-Object System.Net.NetworkInformation.Ping
function Say([string]$text,[string]$color){
    $line="$(Get-Date -Format 'HH:mm:ss')  $text"
    Write-Host ("`r"+(' '*78)+"`r") -NoNewline
    Write-Host $line -ForegroundColor $color
    try { Add-Content -LiteralPath $log -Value $line -Encoding UTF8 } catch {}
}
function Detail($b){
    try { $s=& $reader -Hand $b.Hand -Count 1 3>$null; return "  $($s.Model)  $($s.PreviewPct)  신호 $($s.RSSI)dBm" } catch { return '' }
}
Write-Host '두 보드를 1초마다 확인합니다. 끊기면 빨간 줄로 알립니다(소리 없음).'
Write-Host '끊긴 보드는 전원을 뺐다 꽂거나 EN 버튼을 누르면 10초쯤 뒤 보정 없이 이어서 돕니다. 창을 닫으면 끝납니다.'
$until=if($Seconds -gt 0){(Get-Date).AddSeconds($Seconds)}else{[datetime]::MaxValue}
while((Get-Date) -lt $until){
    foreach($b in $boards){
        $ok=$false
        try { $ok=($ping.Send($b.Ip,600).Status -eq 'Success') } catch {}
        if($ok){$b.Miss=0}else{$b.Miss++}
        # 한두 번 빠진 것은 끊김으로 치지 않는다(3번 연달아 없으면 끊김).
        $up=[bool]($ok -or ($b.Up -eq $true -and $b.Miss -lt 3))
        if($null -eq $b.Up -or $b.Up -ne $up){
            if($up){
                $d=Detail $b
                if($null -eq $b.Up){ Say "$($b.Name) 연결됨$d" 'Green' }
                else {
                    Say "$($b.Name) 다시 연결됨 ($([int]((Get-Date)-$b.Since).TotalSeconds)초 만에)$d" 'Green'
                }
            } else {
                Say "$($b.Name) 끊김  →  보드 전원을 뺐다 꽂거나 EN 버튼을 누르세요" 'Red'
            }
            $b.Up=$up; $b.Since=Get-Date; $b.Nag=Get-Date
        }
    }
    $parts=foreach($b in $boards){
        if($b.Up){ "$($b.Name) 연결" } else { "$($b.Name) 끊김 $([int]((Get-Date)-$b.Since).TotalSeconds)초" }
    }
    $state=($parts -join '   ')
    $down=@($boards | Where-Object { !$_.Up }).Count
    Write-Host ("`r$(Get-Date -Format 'HH:mm:ss')  $state".PadRight(78)) -NoNewline -ForegroundColor $(if($down){'Red'}else{'DarkGray'})
    try { $Host.UI.RawUI.WindowTitle=$(if($down){"끊김: $state"}else{"보드 연결됨: $state"}) } catch {}
    Start-Sleep -Milliseconds 700
}
Write-Host ''
