#requires -Version 5.1
# 착용판 9.0P: 게임하는 동안 두 보드를 지켜본다. 두 가지를 따로 알린다(소리는 내지 않는다: 체험 중인 분들이 있다).
#  - 보드 연결: 1초마다 핑. 세 번 연달아 없으면 끊김(빨간 줄). 전원을 뺐다 꽂을 일이다.
#  - 센서(엔코더): 보드마다 2초쯤에 한 번 읽기 전용 상태 물음을 세 번 보낸다. 줄마다 아래를 나눠 적는다.
#      칩이 답하는가(엔코더 인식), 자석을 잡는가, 자석이 먼가 가까운가, 읽기를 얼마나 놓치는가, 지금 각도.
#    놓친 비율은 보드가 3ms마다 센서를 읽으며 센 "못 읽은 횟수"가 두 물음 사이에 얼마나 늘었는지로 본다.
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
        # 센서. Sense: 알린 상태(ok, flaky, dead, mute). Frac: 지난 물음 뒤로 못 읽은 비율.
        # Win: 최근 표본 24개의 종류. Dist: 자석 거리(good, far, near). Cause: 못 읽는 까닭(chip, lostfar, lost).
        Sense=$null;Frac=0.0;Boot=$null;Total=[long]0;Bad=[long]0;Mute=0;BadRun=0;OkRun=0;Pend=$null;PendN=0
        Win=(New-Object System.Collections.ArrayList);Dist=$null;Cause='';Deg=-1;Told=$null;ToldAt=[datetime]::MinValue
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
function Ask($b,[int]$n){
    try { return @(& $reader -Hand $b.Hand -Count $n -IntervalMs 80 3>$null) } catch { return @() }
}
# 표본 하나의 종류. AS5600 상태 값: 0x20 자석 잡힘, 0x10 자석이 약함(멂), 0x08 자석이 셈(가까움).
function Tag($s){
    if($s.Status -ge 0 -and ($s.Status -band 128)){ return 'blind' }   # 보드가 엔코더 없이 스텝 수로 도는 중(펌웨어가 내는 표시)
    if($s.Ack -ne 0 -or $s.Status -lt 0){ return 'chip' }      # 칩이 I2C에 답하지 않음
    if(($s.Status -band 32) -eq 0){ if($s.Status -band 16){ return 'lostfar' }; return 'lost' }
    if($s.Status -band 16){ return 'far' }
    if($s.Status -band 8){ return 'near' }
    return 'good'
}
# 표본을 최근 24개에 넣고 자석 거리와 못 읽는 까닭을 다시 매긴다.
# 멀다·가깝다 표시는 축이 도는 동안 깜빡일 수 있어, 절반 넘게 보이면 그렇다고 하고 15% 아래로 내려가야 푼다.
function Note($b,$ss){
    foreach($s in $ss){ [void]$b.Win.Add((Tag $s)) }
    while($b.Win.Count -gt 24){ $b.Win.RemoveAt(0) }
    $det=@($b.Win | Where-Object { $_ -in 'far','near','good' })
    if($det.Count -ge 3){
        $far=@($det | Where-Object { $_ -eq 'far' }).Count/[double]$det.Count
        $near=@($det | Where-Object { $_ -eq 'near' }).Count/[double]$det.Count
        $fresh=if($far -ge 0.5){'far'}elseif($near -ge 0.5){'near'}else{'good'}
        if($b.Dist -eq 'far'){ if($far -le 0.15){ $b.Dist=$fresh } }
        elseif($b.Dist -eq 'near'){ if($near -le 0.15){ $b.Dist=$fresh } }
        else { $b.Dist=$fresh }
    }
    $chip=@($b.Win | Where-Object { $_ -eq 'chip' }).Count
    $lostfar=@($b.Win | Where-Object { $_ -eq 'lostfar' }).Count
    $lost=@($b.Win | Where-Object { $_ -eq 'lost' }).Count
    if($chip -gt 0 -and $chip -ge ($lost+$lostfar)){ $b.Cause='chip' }
    elseif($lostfar -gt 0 -and $lostfar -ge $lost){ $b.Cause='lostfar' }
    elseif($lost -gt 0){ $b.Cause='lost' }
    elseif($b.Sense -eq 'ok'){ $b.Cause='' }
    $raw=[int]$ss[-1].Raw
    $b.Deg=if($raw -ge 0){ [int][math]::Round($raw*360/4096.0) }else{ -1 }
}
# 지난 물음 뒤로 보드가 센서를 읽은 횟수 가운데 못 읽은 비율로 매긴다. 처음 물었거나 보드가 새로 켜졌으면 기준만 잡는다.
function Grade($b,$s){
    $total=[long]$s.GoodTotal+[long]$s.BadTotal; $bad=[long]$s.BadTotal
    $fresh=($b.Boot -ne $s.Boot) -or ($total -le $b.Total)
    if(!$fresh){ $b.Frac=($bad-$b.Bad)/[double]($total-$b.Total) }
    $b.Boot=$s.Boot; $b.Total=$total; $b.Bad=$bad
    if($fresh){ return $null }
    if($b.Frac -ge 0.5){ return 'dead' }
    if($b.Frac -ge 0.02){ return 'flaky' }
    return 'ok'
}
# 아래 상태 줄에 쓰는 짧은 말
function Label($b){
    $deg=if($b.Deg -ge 0){" $($b.Deg)도"}else{''}
    $gap=if($b.Dist -eq 'far'){'(자석 멂)'}elseif($b.Dist -eq 'near'){'(자석 가까움)'}else{''}
    switch($b.Sense){
        'ok'    { return "센서 정상$gap$deg" }
        'flaky' { return "센서 $([int][math]::Round(100*$b.Frac))% 놓침$gap$deg" }
        'dead'  {
            if($b.Cause -eq 'chip'){ return '센서 칩 응답 없음' }
            if($b.Cause -eq 'lostfar'){ return '자석 못 잡음(없거나 멂)' }
            if($b.Cause -eq 'lost'){ return '자석 못 잡음' }
            return '센서 못 읽음'
        }
        'mute'  { return '답 없음' }
        'blind' { return '엔코더 없이 감는 중' }
    }
    return ''
}
# 기록에 남기는 자세한 한 줄
function Tell($b){
    $pct=[int][math]::Round(100*$b.Frac)
    $gap=if($b.Dist -eq 'far'){'자석이 멂'}elseif($b.Dist -eq 'near'){'자석이 너무 가까움'}elseif($b.Dist -eq 'good'){'자석 거리 알맞음'}else{'자석 거리는 아직 모름'}
    $deg=if($b.Deg -ge 0){"각도 $($b.Deg)도"}else{'각도 못 읽음'}
    $n="$($b.Name) 센서"
    $still='이 팔은 줄을 감지 않습니다. 보드 연결은 정상'
    switch($b.Sense){
        'ok' {
            if($b.Dist -eq 'far'){ Say "$n 읽힘, 다만 자석이 멂. 칩 응답함, 자석 잡힘, 놓침 $pct%, $deg  →  지금은 읽히지만 여유가 없습니다. 센서 판을 자석 쪽으로 조금 붙이세요" 'Yellow' }
            elseif($b.Dist -eq 'near'){ Say "$n 읽힘, 다만 자석이 너무 가까움. 칩 응답함, 자석 잡힘, 놓침 $pct%, $deg  →  센서 판을 자석에서 조금 띄우세요" 'Yellow' }
            else { Say "$n 정상. 칩 응답함, 자석 잡힘, $gap, 놓침 $pct%, $deg" 'Green' }
        }
        'flaky' {
            if($b.Cause -eq 'chip'){ Say "$n 이상, 칩이 가끔 답하지 않음(엔코더 인식 문제). 놓침 $pct%, 보드 연결은 정상  →  센서 선(전원·GND·SDA·SCL)이 헐거운지 보세요" 'Yellow' }
            elseif($b.Cause){ Say "$n 이상, 자석을 가끔 놓침. 칩 응답함, $gap, 놓침 $pct%, 보드 연결은 정상  →  축이 도는 동안 일부 각도에서 놓칩니다. 자석이 축 한가운데 있는지, 기울지 않았는지, 센서와 멀지 않은지 보세요" 'Yellow' }
            else { Say "$n 이상, 읽기를 가끔 놓침(칩 응답인지 자석인지는 아직 못 잡음). $gap, 놓침 $pct%, 보드 연결은 정상  →  센서 선과 자석을 보세요" 'Yellow' }
        }
        'dead' {
            if($b.Cause -eq 'chip'){ Say "$n 칩이 답하지 않음(엔코더 인식 안 됨). $still  →  센서 선(전원·GND·SDA·SCL)이 빠졌는지 보세요" 'Magenta' }
            elseif($b.Cause -eq 'lostfar'){ Say "$n 자석을 못 잡음(자석이 없거나 너무 멂). 칩은 응답함. $still  →  자석이 빠졌는지 보고, 센서 판을 자석 쪽으로 붙이세요" 'Magenta' }
            elseif($b.Cause -eq 'lost'){ Say "$n 자석을 못 잡음. 칩은 응답함. $still  →  자석이 축 한가운데 있는지, 센서와의 간격을 보세요" 'Magenta' }
            else { Say "$n 못 읽음(칩 응답인지 자석인지는 아직 못 잡음). 놓침 $pct%. $still  →  센서 선과 자석을 보세요" 'Magenta' }
        }
        'mute' { Say "$($b.Name) 보드가 상태 물음에 답하지 않음(핑은 됨)" 'Yellow' }
        'blind' { Say "$($b.Name) 엔코더를 못 읽어 스텝 수로 대신 감는 중. 게임이 보내는 손 거리만으로 감고, 줄이 팽팽한지는 재지 못합니다. 보드 연결은 정상  →  센서 선을 고치면 저절로 엔코더로 돌아갑니다" 'Yellow' }
    }
}
# 센서 표시는 오락가락할 수 있다. 나빠진 것은 두 번 연달아 보이면 알리고, 정상은 다섯 번 연달아 보여야 알린다.
function Check($b){
    if($b.Miss -gt 0){ return }
    $ss=@(Ask $b $(if($b.Mute -gt 0){1}else{3}))
    if($ss.Count){
        $b.Mute=0; Note $b $ss; $now=Grade $b $ss[-1]
        # 엔코더 없이 도는 중이면 못 읽은 비율을 따질 것 없이 그 상태로 알린다(바로 알린다).
        if((Tag $ss[-1]) -eq 'blind'){ $now='blind' }
        if($null -eq $now){ return }
    }
    else { $b.Mute++; if($b.Mute -lt 3){ return }; $now='mute' }
    if($now -eq 'ok'){ $b.OkRun++; $b.BadRun=0 } else { $b.BadRun++; $b.OkRun=0 }
    if($now -eq $b.Pend){ $b.PendN++ } else { $b.Pend=$now; $b.PendN=1 }
    $next=$b.Sense
    if($null -eq $b.Sense -or $now -eq 'mute' -or $now -eq 'blind'){ $next=$now }   # 답 없음은 이미 세 번을 기다린 것이다
    elseif($b.Sense -eq 'ok'){ if($b.BadRun -ge 2){ $next=$now } }
    elseif($now -eq 'ok'){ if($b.OkRun -ge 5){ $next='ok' } }
    elseif($now -ne $b.Sense -and $b.PendN -ge 3){ $next=$now }
    $changed=$next -ne $b.Sense
    $b.Sense=$next
    # 상태가 같아도 까닭이나 자석 거리가 바뀌면 다시 알린다(10초에 한 번까지).
    $key="$($b.Sense)|$(if($b.Sense -in 'flaky','dead'){$b.Cause})|$(if($b.Sense -in 'ok','flaky'){$b.Dist})"
    if($key -ne $b.Told -and ($changed -or ((Get-Date)-$b.ToldAt).TotalSeconds -ge 10)){ $b.Told=$key; $b.ToldAt=Get-Date; Tell $b }
}
Write-Host '두 보드를 지켜봅니다. 보드 연결이 끊기면 빨간 줄, 센서(엔코더)에 탈이 있으면 노란 줄이나 자주색 줄로 까닭과 함께 알립니다(소리 없음).'
Write-Host '센서 줄에는 칩이 답하는지(엔코더 인식), 자석을 잡는지, 자석이 먼지 가까운지, 읽기를 얼마나 놓치는지, 지금 각도가 나옵니다.'
Write-Host '빨간 줄: 보드 전원을 뺐다 꽂거나 EN 버튼을 누르면 10초쯤 뒤 보정 없이 이어서 돕니다. 창을 닫으면 끝납니다.'
$until=if($Seconds -gt 0){(Get-Date).AddSeconds($Seconds)}else{[datetime]::MaxValue}
$turn=0
while((Get-Date) -lt $until){
    foreach($b in $boards){
        $ok=Alive $b.Ip
        if($ok){$b.Miss=0}else{$b.Miss++}
        # 한두 번 빠진 것은 끊김으로 치지 않는다(3번 연달아 없으면 끊김).
        $up=[bool]($ok -or ($b.Up -eq $true -and $b.Miss -lt 3))
        if($null -eq $b.Up -or $b.Up -ne $up){
            $b.Sense=$null; $b.Boot=$null; $b.Mute=0; $b.BadRun=0; $b.OkRun=0; $b.Pend=$null; $b.PendN=0
            $b.Win.Clear(); $b.Dist=$null; $b.Cause=''; $b.Deg=-1; $b.Told=$null; $b.ToldAt=[datetime]::MinValue
            if($up){
                # 센서는 여기서 기준만 잡고, 2초쯤 뒤 첫 판정을 따로 한 줄로 알린다.
                $d=''; $ss=@(Ask $b 3)
                if($ss.Count){ Note $b $ss; [void](Grade $b $ss[-1]); $s=$ss[-1]; $d="  $($s.Model)  $($s.PreviewPct)  신호 $($s.RSSI)dBm" }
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
    $sick=@($boards | Where-Object { $_.Up -and $_.Sense -and ($_.Sense -ne 'ok' -or $_.Dist -in 'far','near') }).Count
    $color=if($down){'Red'}elseif($sick){'Yellow'}else{'DarkGray'}
    Write-Host ("`r"+(Fit "$(Get-Date -Format 'HH:mm:ss')  $state")) -NoNewline -ForegroundColor $color
    try { $Host.UI.RawUI.WindowTitle=$(if($down){"끊김: $state"}elseif($sick){"센서 확인: $state"}else{"보드 정상: $state"}) } catch {}
    Start-Sleep -Milliseconds 700
}
Write-Host ''
