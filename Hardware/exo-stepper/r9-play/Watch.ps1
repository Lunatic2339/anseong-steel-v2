#requires -Version 5.1
# 착용판 9.0P: 게임하는 동안 두 보드를 지켜본다. 두 가지를 따로 알린다(소리는 내지 않는다: 체험 중인 분들이 있다).
#  - 보드 연결: 1초마다 핑. 세 번 연달아 없으면 끊김(빨간 줄). 전원을 뺐다 꽂을 일이다.
#  - 센서(엔코더): 보드마다 2초쯤에 한 번 읽기 전용 상태 물음. 보드는 3ms마다 센서를 읽고 못 읽은 횟수를 세는데,
#    두 물음 사이에 그것이 얼마나 늘었는지로 본다(노란 줄, 아예 못 읽으면 자주색 줄). 센서 판과 자석을 볼 일이다.
# 보드에는 핑과 읽기 전용 상태 물음만 보낸다(게임이 보내는 것에는 끼어들지 않는다). 바뀐 것은 Reports/watch-날짜.txt에 남는다.
param([int]$Seconds=0)
$ErrorActionPreference='Continue'
$reader=Join-Path $PSScriptRoot 'ReadSensor.ps1'
if(!(Test-Path -LiteralPath $reader)){$reader=Join-Path $PSScriptRoot '../r7/station_ota/ReadSensor.ps1'}
$boards=@()
foreach($h in 'Left','Right'){
    $ip=$null
    try { $ip=(Get-Content -LiteralPath "D:\AnseongBuilds\R7-$h-OTA\Private\$($h.ToLowerInvariant()).json" -Raw -ErrorAction Stop | ConvertFrom-Json).Address } catch {}
    if($ip -notmatch '^172\.30\.1\.[0-9]{1,3}$'){ $ip=if($h -eq 'Left'){'172.30.1.73'}else{'172.30.1.57'} }
    $boards+=[pscustomobject]@{
        Hand=$h;Name=$(if($h -eq 'Left'){'왼쪽'}else{'오른쪽'});Ip=$ip;Up=$null;Since=Get-Date;Miss=0
        # 센서: Sense는 알린 상태(ok, flaky, dead, mute), Frac은 지난 물음 뒤로 못 읽은 비율
        Sense=$null;Frac=0.0;Why='';Boot=$null;Total=[long]0;Bad=[long]0;Mute=0;BadRun=0;OkRun=0;Pend=$null;PendN=0
    }
}
$folder=Join-Path $PSScriptRoot 'Reports'
[IO.Directory]::CreateDirectory($folder)|Out-Null
$log=Join-Path $folder ('watch-'+(Get-Date -Format 'yyyyMMdd')+'.txt')
# 한글은 화면에서 두 칸을 차지한다.
function Wide([string]$t){ $n=0; foreach($c in $t.ToCharArray()){ if([int]$c -ge 0x1100){$n+=2}else{$n++} }; return $n }
function Fit([string]$t){
    $cols=78
    try { $w=$Host.UI.RawUI.WindowSize.Width; if($w -gt 20){$cols=$w-2} } catch {}
    while((Wide $t) -gt $cols){ $t=$t.Substring(0,$t.Length-1) }
    return $t+(' '*($cols-(Wide $t)))
}
function Say([string]$text,[string]$color){
    $line="$(Get-Date -Format 'HH:mm:ss')  $text"
    Write-Host ("`r"+(Fit '')+"`r") -NoNewline
    Write-Host $line -ForegroundColor $color
    # 창을 여럿 띄우면 같은 순간에 같은 파일에 쓴다. 막히면 잠깐 뒤 다시 쓴다.
    for($i=0;$i -lt 6;$i++){
        try { Add-Content -LiteralPath $log -Value $line -Encoding UTF8 -ErrorAction Stop; break }
        catch { Start-Sleep -Milliseconds (20+(Get-Random -Maximum 80)) }
    }
}
function Alive([string]$ip){
    # 핑 도구는 물을 때마다 새로 만든다(한 번 탈이 난 것을 계속 쓰지 않게).
    $p=New-Object System.Net.NetworkInformation.Ping
    try { return ($p.Send($ip,600).Status -eq 'Success') } catch { return $false } finally { $p.Dispose() }
}
function Ask($b){
    try { return (& $reader -Hand $b.Hand -Count 1 3>$null | Select-Object -Last 1) } catch { return $null }
}
# 센서가 지금 내는 표시(AS5600 상태 값). 0x20 자석 잡힘, 0x10 약함, 0x08 셈.
function Why($s){
    if($s.Ack -ne 0 -or $s.Status -lt 0){ return '센서가 답하지 않음' }
    if(($s.Status -band 32) -eq 0){ return '자석을 못 잡음' }
    if($s.Status -band 16){ return '자석이 약하게 읽힘' }
    if($s.Status -band 8){ return '자석이 너무 세게 읽힘' }
    return ''
}
# 지난 물음 뒤로 보드가 센서를 읽은 횟수 가운데 못 읽은 비율로 매긴다. 처음 물었거나 보드가 새로 켜졌으면 기준만 잡는다.
function Grade($b,$s){
    $total=[long]$s.GoodTotal+[long]$s.BadTotal; $bad=[long]$s.BadTotal
    $fresh=($b.Boot -ne $s.Boot) -or ($total -le $b.Total)
    if(!$fresh){ $b.Frac=($bad-$b.Bad)/[double]($total-$b.Total) }
    $b.Boot=$s.Boot; $b.Total=$total; $b.Bad=$bad
    $w=Why $s; if($w){ $b.Why=$w }
    if($fresh){ return $null }
    if($b.Frac -ge 0.5){ return 'dead' }
    if($b.Frac -ge 0.02){ return 'flaky' }
    return 'ok'
}
function Label($b){
    switch($b.Sense){
        'ok'    { return '센서 정상' }
        'flaky' { return "센서 $([int][math]::Round(100*$b.Frac))% 놓침" }
        'dead'  { return '센서 못 읽음' }
        'mute'  { return '답 없음' }
    }
    return ''
}
function Tell($b){
    $why=if($b.Why){" ($($b.Why))"}else{''}
    $pct=[int][math]::Round(100*$b.Frac)
    switch($b.Sense){
        'ok'    { Say "$($b.Name) 센서 정상" 'Green' }
        'flaky' { Say "$($b.Name) 센서 이상$why, 읽기의 $pct%를 놓침. 보드 연결은 정상  →  센서 판이 흔들리는지, 자석과 벌어졌는지 보세요" 'Yellow' }
        'dead'  { Say "$($b.Name) 센서 못 읽음$why, 이 팔은 줄을 감지 않습니다. 보드 연결은 정상  →  센서 선과 자석을 보세요" 'Magenta' }
        'mute'  { Say "$($b.Name) 보드가 상태 물음에 답하지 않음(핑은 됨)" 'Yellow' }
    }
}
# 센서 표시는 오락가락할 수 있다. 나빠진 것은 두 번 연달아 보이면 알리고, 정상은 다섯 번 연달아 보여야 알린다.
function Check($b){
    if($b.Miss -gt 0){ return }
    $s=Ask $b
    if($s){ $b.Mute=0; $now=Grade $b $s; if($null -eq $now){ return } }
    else { $b.Mute++; if($b.Mute -lt 3){ return }; $now='mute' }
    if($now -eq 'ok'){ $b.OkRun++; $b.BadRun=0 } else { $b.BadRun++; $b.OkRun=0 }
    if($now -eq $b.Pend){ $b.PendN++ } else { $b.Pend=$now; $b.PendN=1 }
    $next=$b.Sense
    if($null -eq $b.Sense -or $now -eq 'mute'){ $next=$now }   # 답 없음은 이미 세 번을 기다린 것이다
    elseif($b.Sense -eq 'ok'){ if($b.BadRun -ge 2){ $next=$now } }
    elseif($now -eq 'ok'){ if($b.OkRun -ge 5){ $next='ok' } }
    elseif($now -ne $b.Sense -and $b.PendN -ge 3){ $next=$now }
    if($next -ne $b.Sense){ $b.Sense=$next; if($next -eq 'ok'){ $b.Why='' }; Tell $b }
}
Write-Host '두 보드를 지켜봅니다. 보드 연결이 끊기면 빨간 줄, 센서(엔코더)를 못 읽으면 노란 줄이나 자주색 줄로 알립니다(소리 없음).'
Write-Host '빨간 줄: 보드 전원을 뺐다 꽂거나 EN 버튼을 누르면 10초쯤 뒤 보정 없이 이어서 돕니다.'
Write-Host '노란·자주색 줄: 보드는 붙어 있습니다. 전원이 아니라 센서 판과 자석을 보세요. 창을 닫으면 끝납니다.'
$until=if($Seconds -gt 0){(Get-Date).AddSeconds($Seconds)}else{[datetime]::MaxValue}
$turn=0
while((Get-Date) -lt $until){
    foreach($b in $boards){
        $ok=Alive $b.Ip
        if($ok){$b.Miss=0}else{$b.Miss++}
        # 한두 번 빠진 것은 끊김으로 치지 않는다(3번 연달아 없으면 끊김).
        $up=[bool]($ok -or ($b.Up -eq $true -and $b.Miss -lt 3))
        if($null -eq $b.Up -or $b.Up -ne $up){
            $b.Sense=$null; $b.Boot=$null; $b.Why=''; $b.Mute=0; $b.BadRun=0; $b.OkRun=0; $b.Pend=$null; $b.PendN=0
            if($up){
                # 센서는 여기서 기준만 잡고, 2초쯤 뒤 첫 판정을 따로 한 줄로 알린다.
                $d=''; $s=Ask $b
                if($s){ [void](Grade $b $s); $d="  $($s.Model)  $($s.PreviewPct)  신호 $($s.RSSI)dBm" }
                if($null -eq $b.Up){ Say "$($b.Name) 연결됨$d" 'Green' }
                else { Say "$($b.Name) 다시 연결됨 ($([int]((Get-Date)-$b.Since).TotalSeconds)초 만에)$d" 'Green' }
            } else {
                Say "$($b.Name) 끊김  →  보드 전원을 뺐다 꽂거나 EN 버튼을 누르세요" 'Red'
            }
            $b.Up=$up; $b.Since=Get-Date
        }
    }
    # 센서는 한 바퀴에 한 보드씩 번갈아 묻는다(보드마다 2초쯤에 한 번).
    $b=$boards[$turn % $boards.Count]; $turn++
    if($b.Up){ Check $b }
    $parts=foreach($b in $boards){
        if(!$b.Up){ "$($b.Name) 끊김 $([int]((Get-Date)-$b.Since).TotalSeconds)초" }
        else { $l=Label $b; if($l){ "$($b.Name) 연결, $l" } else { "$($b.Name) 연결" } }
    }
    $state=($parts -join '   ')
    $down=@($boards | Where-Object { !$_.Up }).Count
    $sick=@($boards | Where-Object { $_.Up -and $_.Sense -and $_.Sense -ne 'ok' }).Count
    $color=if($down){'Red'}elseif($sick){'Yellow'}else{'DarkGray'}
    Write-Host ("`r"+(Fit "$(Get-Date -Format 'HH:mm:ss')  $state")) -NoNewline -ForegroundColor $color
    try { $Host.UI.RawUI.WindowTitle=$(if($down){"끊김: $state"}elseif($sick){"센서 이상: $state"}else{"보드 정상: $state"}) } catch {}
    Start-Sleep -Milliseconds 700
}
Write-Host ''
