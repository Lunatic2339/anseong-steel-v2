#requires -Version 5.1
# Offline analysis only. No board or game access.
param([string]$Root=$PSScriptRoot,[int]$WaitForGame=0)
$ErrorActionPreference='Stop'
if($WaitForGame -gt 0){Wait-Process -Id $WaitForGame -ErrorAction SilentlyContinue}
$reports=Join-Path $Root 'Reports'
if(!(Test-Path $reports)){Write-Host '아직 실행 기록이 없습니다.';return}
function Read-AtlasRows($path){
    if(Test-Path -LiteralPath $path){Import-Csv -LiteralPath $path -Encoding UTF8}
}
$rows=foreach($dir in (Get-ChildItem $reports -Directory |Sort-Object Name)){
    $path=$dir.FullName
    if(!(Test-Path "$path/mode.txt")){continue}
    $mode=(Get-Content "$path/mode.txt" -First 1).Trim()
    $samples=@(Read-AtlasRows "$path/hands.csv" | Where-Object {[int]$_.run -gt 0 -and $_.clockMs -and $_.stage})
    $starts=@($samples|Where-Object stage -eq 'Reach')
    if(!$starts.Count){continue}
    $hands=@{L=@(Read-AtlasRows "$path/L.csv"); R=@(Read-AtlasRows "$path/R.csv")}
    $lines=@("ATLAS    $($dir.Name)    $mode", '팔 거리는 어깨와 컨트롤러 사이의 거리입니다. 틱 부호는 엔코더 증감만 나타냅니다.', '장력과 실제 감긴 길이는 측정하지 않습니다. 지연 시간은 정상 응답의 왕복 시간입니다.')
    for($i=0;$i -lt $starts.Count;$i++){
        $start=$starts[$i]
        $end=if($i+1 -lt $starts.Count){[long]$starts[$i+1].clockMs}else{[long]::MaxValue}
        $run=@($samples|Where-Object run -eq $start.run)
        $guard=$run | Where-Object stage -eq 'Guard' | Select-Object -First 1
        $combat=@($run|Where-Object stage -in 'Combat','Shield','Sword','LeftPunch','RightPunch')
        $note=$run | Where-Object reason | Select-Object -Last 1 -ExpandProperty reason
        $off=@($run|Where-Object disabled -eq '1').Count
        $state=if($mode -eq 'MEASURE'){'기록 전용'}elseif($off){'연동 중지'}elseif(@($run|Where-Object confirmed -eq '1').Count){'사용자 확인'}else{'확인 전'}
        $lines+=@('',"제 $($start.run) 판   $state   $note")
        foreach($side in 'L','R'){
            $col=if($side -eq 'L'){'leftMm'}else{'rightMm'}
            $reach=[int]$start.$col
            $near=if($guard){[int]$guard.$col}
            $span=if($guard){$reach-$near}
            $net=@($hands[$side] | Where-Object {([long]$_.clockMs -ge [long]$start.clockMs) -and ([long]$_.clockMs -lt $end) -and $_.status})
            $ok=@($net|Where-Object status -eq 'OK')
            $lag=@($ok|ForEach-Object{[int]$_.rttMs}|Sort-Object)
            $p95=if($lag.Count){$lag[[math]::Ceiling(.95*$lag.Count)-1]}
            $p50=if($lag.Count){$lag[[math]::Ceiling(.50*$lag.Count)-1]}
            $timeout=@($net|Where-Object status -eq 'Timeout').Count
            $expired=@($net|Where-Object status -eq 'Expired').Count
            $fault=@($net|Where-Object status -eq 'SensorFault').Count
            $trial=@($run|Where-Object { $_.stage -eq 'Direction' -and $_.trialHand -eq $side -and $_.trial -in 'Prime','Fold','Settle' })
            $tickCol=if($side -eq 'L'){'lastLeftTicks'}else{'lastRightTicks'}
            $first=$trial|Where-Object trial -eq 'Fold'|Select-Object -First 1
            $last=$trial|Where-Object trial -eq 'Settle'|Select-Object -Last 1
            $delta=if($first -and $last -and $first.$tickCol -ne '' -and $last.$tickCol -ne ''){[long]$last.$tickCol-[long]$first.$tickCol}
            if($null -eq $delta){
                $reachPacket=$ok | Where-Object { $_.event -eq 'Reach' -and $_.model -eq 'REACH' } | Select-Object -First 1
                $guardPacket=$ok | Where-Object { $_.event -eq 'Guard' -and $_.model -eq 'READY' } | Select-Object -First 1
                if($reachPacket -and $guardPacket -and $reachPacket.boot -eq $guardPacket.boot -and $reachPacket.encoderTicks -ne '' -and $guardPacket.encoderTicks -ne ''){
                    $delta=[long]$guardPacket.encoderTicks-[long]$reachPacket.encoderTicks
                }
            }
            $trim=if($mode -eq 'SPOOL82'){[int]($ok | Where-Object event -eq 'Reach' | Select-Object -First 1 -ExpandProperty previewMs)}else{0}
            $watch=if(@($ok | Where-Object model -eq 'DRIFT').Count){'종료 제동 중 축 이동 감지'}
                elseif(@($ok | Where-Object model -eq 'PARK').Count){'종료 제동 응답 확인'}
                elseif(@($ok | Where-Object model -eq 'MOVED').Count){'종료 후 축 이동 감지'}
                elseif(@($ok | Where-Object model -eq 'WATCH').Count){'종료 후 감시 응답 확인'}else{'종료 후 감시 미확인'}
            $drives=@($ok|Where-Object model -eq 'RECOVER').Count
            $brakes=@($ok|Where-Object model -eq 'BRAKE').Count
            $trajectory=@($combat|Where-Object { $_.tracked -eq '1' -and [int]$_.$col -gt 0 } | ForEach-Object {[int]$_.$col})
            $range=$trajectory|Measure-Object -Minimum -Maximum
            $min=if($trajectory.Count){$range.Minimum}
            $max=if($trajectory.Count){$range.Maximum}
            $signed=if($null -ne $delta){$delta.ToString('+0;-0;0')+' 틱'}else{'미측정'}
            $spanText=if($guard){"가드 $near mm   차이 $span mm"}else{'가드 미완료'}
            $lines+=@("$side   뻗기 $reach mm   $spanText   초기 여유 설정 $trim mm   보정 변화 $signed",
                "    정상 $($ok.Count) / $($net.Count)   미응답 $timeout   기한 초과 $expired   센서 이상 $fault   왕복 중앙값 $p50 ms   95백분위 $p95 ms",
                "    회수 상태 $drives 표본  ·  제동 상태 $brakes 표본  ·  $watch")
            [pscustomobject]@{session=$dir.Name;run=$start.run;mode=$mode;state=$state;hand=$side;reachMm=$reach;guardMm=$near;spanMm=$span;initialMm=$trim;trialDeltaTicks=$delta;combatMinMm=$min;combatMaxMm=$max;combatFrames=$trajectory.Count;recoverySamples=$drives;brakeSamples=$brakes;records=$net.Count;ok=$ok.Count;timeout=$timeout;expired=$expired;sensorFault=$fault;other=$net.Count-$ok.Count-$timeout-$expired-$fault;rttMedianMs=$p50;rttP95Ms=$p95;endWatch=$watch;note=$note}
        }
    }
    [IO.File]::WriteAllLines("$path/결과.txt",[string[]]$lines,[Text.UTF8Encoding]::new($true))
    $latest=$lines
}
if(!$rows){Write-Host '팔을 뻗은 보정 기록이 아직 없습니다.';return}
$rows|Export-Csv -LiteralPath "$reports/비교.csv" -NoTypeInformation -Encoding UTF8
$latest | ForEach-Object {Write-Host $_}
Write-Host "전체 판 비교   $reports\비교.csv"
