# 팔 줄 감기 컨트롤 : 버튼 · 그림 · 설정 칸 · 테스트 기록  (2026-12-14)
# ESP32 에 ..\arm_winder 스케치가 올라가 있어야 합니다. 주고받는 글은 ..\규약.md 와 같습니다(한 줄에 명령 하나).
#
# 실행: 같은 폴더의 wind_control.bat 을 더블클릭  (포트를 직접 고르려면: wind_control.bat COM14)
# Arduino IDE 의 시리얼 모니터는 닫아 두세요. 포트는 한 번에 한 프로그램만 쓸 수 있습니다.
#
# 화면
#   - 위: 지금 상태(색깔), 위치·보정값 한 줄, 테스트 기록(이름 · 시작/중지 · 폴더)
#   - 그림: 스풀(모터 축)이 엔코더 각도대로 돌고, 줄 끝의 "손"이 가드 ↔ 펼침 사이 어디쯤인지 보여 줌
#           파란 점 = 엔코더가 잰 실제 각도, 빨간 동그라미 = 모터에 명령한 각도 (둘이 벌어지면 미끄러진 것)
#   - 버튼: 보정 · 자동 · 멈춤 · 수동 감기/풀기(누르고 있는 동안)
#           게임 흉내: 붙잡기(R) · 당기기(J) 시험, 연결 신호를 1초 끊어 안전 시험, 맡은 팔(왼팔/오른팔) 저장
#   - 설정 칸: 속도 · 힘 · 감지 감도를 바꾸면 바로 ESP32 에 적용
# 테스트 기록: [● 기록 시작]을 누르면 ESP32 폴더 아래 logs 폴더에 CSV 로 저장 (엑셀로 열림)
#   초당 약 50줄(각도·상태) + 이벤트(보정 완료, 팽팽해짐 등) + PC 에서 누른 버튼·설정 변경
# 키보드로도 됩니다: 1 2 A X / R T(누르고 있기) / F S / + - / D / G J K / H / L(기록 시작·중지)
# 안전: 키·버튼을 떼거나 다른 창을 누르면 수동 감기가 멈춥니다.
#       이 창은 0.05초마다 연결 신호 H 를 보냅니다. 창을 닫거나 연결이 끊기면 ESP32 가 0.3초 안에 다 끄고 줄을 풀어 줍니다.

param(
  [string]$Port = "",
  [string]$LogDir = "",          # 기록 폴더 (비우면 ESP32\logs)
  [string]$PreviewPath = ""      # 보드 없이 화면만 그려서 그림 파일로 저장(개발 확인용)
)

Add-Type -AssemblyName System.Windows.Forms
Add-Type -AssemblyName System.Drawing
[System.Windows.Forms.Application]::EnableVisualStyles()

$Inv = [System.Globalization.CultureInfo]::InvariantCulture
$preview = [bool]$PreviewPath
if (-not $LogDir) { $LogDir = Join-Path (Split-Path $PSScriptRoot -Parent) 'logs' }

function Show-Error([string]$msg) {
  [void][System.Windows.Forms.MessageBox]::Show($msg, "팔 줄 감기 컨트롤")
}

# ---------------- 포트 열기 ----------------
$sp = $null
if (-not $preview) {
  if (-not $Port) {
    $dev = Get-CimInstance Win32_PnPEntity |
      Where-Object { $_.Name -match 'CH340|CH910|CP210|USB Serial|USB-SERIAL' -and $_.Name -match '\(COM\d+\)' } |
      Select-Object -First 1
    if ($dev -and $dev.Name -match '\((COM\d+)\)') { $Port = $Matches[1] }
  }
  if (-not $Port) {
    Show-Error "ESP32 포트를 찾지 못했어요.`nUSB 연결을 확인하거나, wind_control.bat COM14 처럼 포트를 직접 적어 실행하세요."
    exit 1
  }
  $sp = New-Object System.IO.Ports.SerialPort $Port, 115200, ([System.IO.Ports.Parity]::None), 8, ([System.IO.Ports.StopBits]::One)
  $sp.Encoding = [System.Text.Encoding]::UTF8
  $sp.DtrEnable = $false
  $sp.RtsEnable = $false
  $sp.WriteTimeout = 200
  $sp.ReadBufferSize = 65536
  try { $sp.Open() } catch {
    Show-Error "포트 $Port 를 열 수 없어요.`nArduino IDE 시리얼 모니터가 열려 있으면 닫고 다시 실행하세요.`n`n$($_.Exception.Message)"
    exit 1
  }
} else { $Port = "(미리보기)" }

# ---------------- 상태 ----------------
$script:windKey = $false; $script:unwindKey = $false
$script:windMouse = $false; $script:unwindMouse = $false
$script:lastHold = ""                 # 기록용: 지난번 수동 누름 상태
$script:down = New-Object 'System.Collections.Generic.HashSet[string]'
$script:rxBuf = ""
$script:tick = 0
$script:gotParams = $false
$script:updatingParams = $false
$script:lastParamsLine = ""
$script:nuds = @{}
# 그림·기록용 데이터 (ESP32 의 #D, #C 줄)
$script:D = @{ have = $false; t = 0; w = 0.0; cmd = 0.0; ext = 0.0; guard = 0.0; he = 0; hg = 0; end = 20.0; spool = 8.0;
               mode = 0; en = 0; mag = 0; sign = 0; rpm = 0.0; force = 60; duty = 0; brake = 0; arm = -1; lead = 0.0;
               slack = -999.0; bias = 0.0; extmm = -1; guardmm = -1 }
$script:armId = "?"                   # 장치에 저장된 맡은 팔 (I 줄)
$script:lastDataTick = -1000          # 마지막으로 #D 를 받은 타이머 칸 (안 오면 자세한 출력 V,1 을 다시 부탁)
$script:pauseTicks = 0                # 연결 신호 끊기 시험: 남은 타이머 칸
# 기록
$script:rec = $null                   # StreamWriter (기록 중이 아니면 $null)
$script:recPath = ""
$script:recRows = 0
$script:recWatch = New-Object System.Diagnostics.Stopwatch

# 상태 코드(ESP32 #D 의 mode) → 이름, 색
$modeNames = @{ 0 = "정지 (전류 끔)"; 1 = "정지 (붙잡음)"; 2 = "수동 감기"; 3 = "수동 풀기"; 4 = "보정 중";
                5 = "자동: 팽팽 유지"; 6 = "자동: 끝에서 최대 힘"; 7 = "자동: 풀어 줌"; 8 = "자동: 늘어진 줄 감기";
                9 = "붙잡기 (R)"; 10 = "당기기 (J)" }
function Get-ModeColor([int]$m) {
  switch ($m) {
    0 { return [System.Drawing.Color]::Gray }
    1 { return [System.Drawing.Color]::SteelBlue }
    2 { return [System.Drawing.Color]::ForestGreen }
    3 { return [System.Drawing.Color]::DarkOrange }
    4 { return [System.Drawing.Color]::RoyalBlue }
    5 { return [System.Drawing.Color]::SteelBlue }
    6 { return [System.Drawing.Color]::Firebrick }
    7 { return [System.Drawing.Color]::DarkOrange }
    8 { return [System.Drawing.Color]::ForestGreen }
    9 { return [System.Drawing.Color]::Purple }
    10 { return [System.Drawing.Color]::MediumVioletRed }
  }
  return [System.Drawing.Color]::Gray
}

# ---------------- 기록 (CSV) ----------------
function Format-Num($v, [string]$fmt) { return ([double]$v).ToString($fmt, $Inv) }
function Format-Csv([string]$text) { return '"' + $text.Replace('"', '""') + '"' }

function Write-RecLine([string]$line) {
  if ($script:rec) { $script:rec.WriteLine($line); $script:recRows++ }
}
# 이벤트 한 줄 (데이터 칸은 비우고 마지막 '이벤트' 칸에 내용)
function Write-RecEvent([string]$text) {
  if (-not $script:rec) { return }
  $now = Get-Date
  Write-RecLine ((@($now.ToString("HH:mm:ss.fff"), $script:recWatch.ElapsedMilliseconds) + (@('') * 19) + @(Format-Csv $text)) -join ',')
}
# 데이터 한 줄 (#D 를 받을 때마다)
function Write-RecData {
  if (-not $script:rec) { return }
  $D = $script:D
  $w = [double]$D.w; $cmd = [double]$D.cmd
  $cmPerDeg = [Math]::PI * [double]$D.spool / 360
  $toExt = ''; $fromGuard = ''
  if ($D.he -eq 1) { $toExt = Format-Num (($w - [double]$D.ext) * $cmPerDeg) '0.00' }
  if ($D.hg -eq 1) { $fromGuard = Format-Num (([double]$D.guard - $w) * $cmPerDeg) '0.00' }
  $mode = [int]$D.mode
  $cols = @(
    (Get-Date).ToString("HH:mm:ss.fff"),
    $script:recWatch.ElapsedMilliseconds,
    [int64]$D.t,
    $mode,
    (Format-Csv $modeNames[$mode]),
    (Format-Num $w '0.00'),
    (Format-Num $cmd '0.00'),
    (Format-Num ($cmd - $w) '0.00'),
    $toExt,
    $fromGuard,
    [int]$D.en,
    [int]$D.mag,
    (Format-Num $D.rpm '0.0'),
    [int]$D.force,
    $(if ($D.he -eq 1) { Format-Num $D.ext '0.00' } else { '' }),
    $(if ($D.hg -eq 1) { Format-Num $D.guard '0.00' } else { '' }),
    $(if ([int]$D.arm -ge 0) { [int]$D.arm } else { '' }),
    (Format-Num $D.lead '0'),
    $(if ([double]$D.slack -gt -900) { Format-Num $D.slack '0' } else { '' }),
    (Format-Num $D.bias '0'),
    [int]$D.brake,
    ''
  )
  Write-RecLine ($cols -join ',')
}

function Start-Rec {
  if ($script:rec) { return }
  if (-not (Test-Path $LogDir)) { [void](New-Item -ItemType Directory -Path $LogDir) }
  $memo = $memoBox.Text.Trim()
  $safe = ($memo -replace '[\\/:*?"<>|\s]+', '_')
  $name = "log_" + (Get-Date -Format "yyyyMMdd_HHmmss") + $(if ($safe) { "_" + $safe } else { "" }) + ".csv"
  $script:recPath = Join-Path $LogDir $name
  $script:rec = New-Object System.IO.StreamWriter($script:recPath, $false, (New-Object System.Text.UTF8Encoding($true)))
  $script:rec.WriteLine("PC시각,경과ms,ESP시각ms,상태코드,상태,감긴각도_엔코더(도),명령각도(도),차이_명령-실제(도),펼침까지(cm),가드에서나온(cm),전류(1=켬),자석(1=감지),속도(RPM),힘(%),펼침보정각도,가드보정각도,팔거리_장치짐작(mm),게임팔속도(mm/s),게임이본늘어짐(mm),배운어긋남(mm),브레이크(%),이벤트")
  $script:recRows = 0
  $script:recWatch.Restart()
  Write-RecEvent ("기록 시작 · 테스트 이름: " + $(if ($memo) { $memo } else { "(없음)" }) + " · 포트 " + $Port)
  if ($script:lastParamsLine) { Write-RecEvent ("설정 " + $script:lastParamsLine) }
  $btnRec.Text = "■ 기록 중지  (L)"
  $btnRec.ForeColor = [System.Drawing.Color]::White
  $btnRec.BackColor = [System.Drawing.Color]::Firebrick
  $memoBox.Enabled = $false
  Add-Log ("기록 시작: " + $script:recPath)
}

function Stop-Rec {
  if (-not $script:rec) { return }
  Write-RecEvent "기록 끝"
  $rows = $script:recRows
  $secs = $script:recWatch.Elapsed.TotalSeconds
  $script:rec.Flush(); $script:rec.Close(); $script:rec = $null
  $script:recWatch.Stop()
  $btnRec.Text = "● 기록 시작  (L)"
  $btnRec.ForeColor = [System.Drawing.Color]::Firebrick
  $btnRec.BackColor = [System.Drawing.Color]::White
  $memoBox.Enabled = $true
  Add-Log ("기록 저장: {0}  ({1}줄, {2:0.0}초)" -f $script:recPath, $rows, $secs)
  $viz.Invalidate()
}

# ---------------- 보내기 ----------------
# 시험용 명령 (게임이 보내는 것과 같은 모양)
$cmdGrip = 'R,255,300'          # 최대 힘으로 0.3초 붙잡기
$cmdPull = 'J,255,30,300'       # 최대 힘으로 3cm 당기고 0.3초까지 붙잡기
$cmdNames = @{ 'C,1' = '펼침 보정'; 'C,2' = '가드 보정'; 'A' = '자동 켜기/끄기'; 'X' = '멈춤(전류 끔)'; 'D' = '감기 방향 바꾸기';
               'F' = '속도 +5'; 'S' = '속도 -5'; '+' = '힘 +10'; '-' = '힘 -10'; '?' = '도움말';
               $cmdGrip = '붙잡기 시험'; $cmdPull = '당기기 시험'; 'I,L' = '왼팔로 저장'; 'I,R' = '오른팔로 저장' }
# 명령 한 줄 보내기 (줄 끝 \n 을 붙임)
function Send-Key([string]$c) {
  try { if ($sp -and $sp.IsOpen) { $sp.Write($c + "`n") } } catch { }
  if ($script:rec -and $cmdNames.ContainsKey($c)) { Write-RecEvent ("[PC] " + $cmdNames[$c]) }
}
# 설정 바꾸기 (T,이름,값)
function Send-Line([string]$t) {
  try { if ($sp -and $sp.IsOpen) { $sp.Write($t + "`n") } } catch { }
  if ($script:rec) { Write-RecEvent ("[PC] 설정 " + $t.Substring(2)) }
}
function Release-All {
  $script:windKey = $false; $script:unwindKey = $false
  $script:windMouse = $false; $script:unwindMouse = $false
  $script:down.Clear()
}

# ---------------- 글꼴 ----------------
$fontUi     = New-Object System.Drawing.Font("Malgun Gothic", 10)
$fontBtn    = New-Object System.Drawing.Font("Malgun Gothic", 11, [System.Drawing.FontStyle]::Bold)
$fontTitle  = New-Object System.Drawing.Font("Malgun Gothic", 10, [System.Drawing.FontStyle]::Bold)
$fontState  = New-Object System.Drawing.Font("Malgun Gothic", 22, [System.Drawing.FontStyle]::Bold)
$fontViz    = New-Object System.Drawing.Font("Malgun Gothic", 10)
$fontVizB   = New-Object System.Drawing.Font("Malgun Gothic", 14, [System.Drawing.FontStyle]::Bold)
$fontVizS   = New-Object System.Drawing.Font("Malgun Gothic", 8.5)
$fontHand   = New-Object System.Drawing.Font("Malgun Gothic", 10, [System.Drawing.FontStyle]::Bold)

# ---------------- 창 ----------------
$form = New-Object System.Windows.Forms.Form
$form.Text = "팔 줄 감기 컨트롤 - $Port"
$form.ClientSize = New-Object System.Drawing.Size(1122, 946)
$form.StartPosition = 'CenterScreen'
$form.KeyPreview = $true
$form.AutoScroll = $true
$form.ImeMode = [System.Windows.Forms.ImeMode]::Disable     # 한글 입력 상태여도 키가 그대로 들어오게
$form.BackColor = [System.Drawing.Color]::WhiteSmoke

function New-Label([string]$text, [int]$x, [int]$y, [int]$w, [int]$h, $font) {
  $l = New-Object System.Windows.Forms.Label
  $l.Text = $text
  $l.Location = New-Object System.Drawing.Point($x, $y)
  $l.Size = New-Object System.Drawing.Size($w, $h)
  $l.Font = $font
  $form.Controls.Add($l)
  return $l
}
function New-Btn([string]$text, [int]$x, [int]$y, [int]$w, [int]$h) {
  $b = New-Object System.Windows.Forms.Button
  $b.Text = $text
  $b.Location = New-Object System.Drawing.Point($x, $y)
  $b.Size = New-Object System.Drawing.Size($w, $h)
  $b.Font = $fontBtn
  $b.TabStop = $false
  $b.BackColor = [System.Drawing.Color]::White
  $form.Controls.Add($b)
  return $b
}
function New-Param([string]$name, [string]$label, [decimal]$min, [decimal]$max, [decimal]$inc, [int]$dec, [decimal]$val, [int]$x, [int]$y) {
  [void](New-Label $label $x $y 205 20 $fontUi)
  $n = New-Object System.Windows.Forms.NumericUpDown
  $n.Location = New-Object System.Drawing.Point($x, ($y + 20))
  $n.Size = New-Object System.Drawing.Size(150, 26)
  $n.Font = $fontUi
  $n.Minimum = $min; $n.Maximum = $max; $n.Increment = $inc; $n.DecimalPlaces = $dec; $n.Value = $val
  $n.Tag = $name
  $n.ImeMode = [System.Windows.Forms.ImeMode]::Disable
  $n.Add_ValueChanged({
    param($s, $e)
    if (-not $script:updatingParams) { Send-Line ("T,{0},{1}" -f $s.Tag, $s.Value.ToString($Inv)) }
  })
  $form.Controls.Add($n)
  $script:nuds[$name] = $n
}

$stateLabel  = New-Label "연결 중" 16 6 570 46 $fontState
$statusLabel = New-Label "(ESP32 응답 기다리는 중)" 16 52 1090 24 $fontUi

# 기록 (오른쪽 위)
[void](New-Label "테스트 이름 (파일 이름에 붙음)" 596 2 200 18 $fontVizS)
$memoBox = New-Object System.Windows.Forms.TextBox
$memoBox.Location = New-Object System.Drawing.Point(596, 20)
$memoBox.Size = New-Object System.Drawing.Size(180, 26)
$memoBox.Font = $fontUi
$form.Controls.Add($memoBox)
$btnRec    = New-Btn "● 기록 시작  (L)" 786 8 190 40
$btnRec.ForeColor = [System.Drawing.Color]::Firebrick
$btnFolder = New-Btn "기록 폴더"        986 8 120 40

# 그림 패널 (깜빡이지 않게 더블 버퍼)
$viz = New-Object System.Windows.Forms.Panel
$viz.Location = New-Object System.Drawing.Point(16, 80)
$viz.Size = New-Object System.Drawing.Size(1090, 274)
$viz.BackColor = [System.Drawing.Color]::White
$viz.BorderStyle = 'FixedSingle'
$dbProp = [System.Windows.Forms.Control].GetProperty('DoubleBuffered', [System.Reflection.BindingFlags]'NonPublic,Instance')
$dbProp.SetValue($viz, $true, $null)
$form.Controls.Add($viz)

# 버튼
[void](New-Label "보정 · 자동" 16 360 300 20 $fontTitle)
$btnExt   = New-Btn "① 펼침 보정  (1)"       16 380 260 40
$btnGuard = New-Btn "② 가드 보정  (2)"       286 380 260 40
$btnAuto  = New-Btn "자동 켜기 / 끄기  (A)"   556 380 260 40
$btnStop  = New-Btn "■ 멈춤 · 전류 끔  (X)"   826 380 280 40
$btnStop.ForeColor = [System.Drawing.Color]::Firebrick

[void](New-Label "수동 (버튼·키를 누르고 있는 동안만)" 16 426 400 20 $fontTitle)
$btnWind   = New-Btn "감기  (R 누르고 있기)"  16 446 260 40
$btnUnwind = New-Btn "풀기  (T 누르고 있기)"  286 446 260 40
$btnDir    = New-Btn "감기 방향 바꾸기  (D)"  556 446 260 40
$btnHelp   = New-Btn "도움말  (H)"            826 446 280 40
$btnWind.ForeColor = [System.Drawing.Color]::ForestGreen
$btnUnwind.ForeColor = [System.Drawing.Color]::DarkOrange

[void](New-Label "게임 흉내 · 맡은 팔 (게임이 보내는 것과 같은 명령)" 16 492 600 20 $fontTitle)
$btnGrip  = New-Btn "붙잡기 0.3초  (G)"       16  512 210 40
$btnPull  = New-Btn "당기기 3cm  (J)"         236 512 210 40
$btnPause = New-Btn "연결 신호 1초 끊기  (K)" 456 512 210 40
$btnLeft  = New-Btn "왼팔로 저장"             676 512 210 40
$btnRight = New-Btn "오른팔로 저장"           896 512 210 40
$btnGrip.ForeColor = [System.Drawing.Color]::Purple
$btnPull.ForeColor = [System.Drawing.Color]::MediumVioletRed

# 설정 칸 (기본값은 펌웨어와 같게. 연결되면 ESP32 의 실제 값으로 바뀜)
[void](New-Label "설정 (바꾸면 바로 적용 · 전원을 끄면 기본값으로 돌아감)" 16 560 600 20 $fontTitle)
New-Param "rpm"     "감는 속도 (RPM)"           5   150   5    0 80   16  580
New-Param "force"   "감기·유지 힘 (%)"          10  100   10   0 60   236 580
New-Param "endpct"  "끝 구간 힘 (%)"            10  100   10   0 100  456 580
New-Param "end"     "끝 구간 길이 (도)"         0   90    5    0 20   676 580
New-Param "still"   "풀어 준 뒤 감기 대기 (ms)" 30  1000  10   0 100  896 580
New-Param "stall"   "팽팽함 감지 (도)"          0.5 3     0.1  2 1.3  16  630
New-Param "pull"    "당김 감지 (도)"            0.3 5     0.1  2 1.0  236 630
New-Param "slack"   "늘어짐 감지 (도)"          0.1 2     0.05 2 0.3  456 630
New-Param "probe"   "팽팽한지 확인 간격 (ms)"   50  2000  50   0 300  676 630
New-Param "lead"    "미리 따라가기 (mm/s, 0=끔)" 0  2000  10   0 120  896 630
New-Param "slip"    "붙잡기→브레이크 (도, 0=끔)" 0   10    0.1  1 1.5  16  680
New-Param "heat"    "10초 붙잡기 한도 (ms)"     0   10000 100  0 4000 236 680
New-Param "endms"   "끝 힘 유지 한도 (ms)"      100 60000 100  0 3000 456 680
New-Param "fastrpm"  "빠르게 감기·당기기 (RPM)"  5   150   5    0 150  676 680
New-Param "fastramp" "빠르게 감을 때 가속 (RPM/초)" 100 5000 100 0 1500 896 680
New-Param "drag"     "펼 때 브레이크 (%)"         0   100   10   0 100  16  730
New-Param "margin"   "빠르게 감다 늦추는 여유 (mm)" 0  200   5    0 20   236 730

# 화면 기록창
$log = New-Object System.Windows.Forms.TextBox
$log.Location = New-Object System.Drawing.Point(16, 786)
$log.Size = New-Object System.Drawing.Size(1090, 118)
$log.Multiline = $true
$log.ReadOnly = $true
$log.ScrollBars = 'Vertical'
$log.TabStop = $false
$log.ImeMode = [System.Windows.Forms.ImeMode]::Disable
$log.Font = $fontUi
$form.Controls.Add($log)

[void](New-Label ("키보드: 1 펼침 보정 · 2 가드 보정 · A 자동 · X 멈춤 · R/T 누르고 있기 감기/풀기 · F/S 속도 · +/- 힘 · D 방향 · G 붙잡기 · J 당기기 · K 연결 신호 끊기 · L 기록 · H 도움말" +
                  "     ※ 설정 칸이나 이름 칸을 누른 뒤에는 그림을 한 번 클릭하면 키가 다시 먹어요") 16 910 1100 30 $fontVizS)

function Add-Log([string]$line) {
  if ($log.Lines.Length -gt 400) { $log.Clear() }
  $log.AppendText((Get-Date -Format "HH:mm:ss.fff") + "  " + $line + "`r`n")
}

# ---------------- ESP32 출력 처리 ----------------
function Parse-KV([string]$text) {
  $h = @{}
  foreach ($tok in $text.Split(' ', [System.StringSplitOptions]::RemoveEmptyEntries)) {
    $i = $tok.IndexOf('=')
    if ($i -gt 0) {
      [double]$v = 0
      if ([double]::TryParse($tok.Substring($i + 1), [System.Globalization.NumberStyles]::Float, $Inv, [ref]$v)) {
        $h[$tok.Substring(0, $i)] = $v
      }
    }
  }
  return $h
}

function Update-ParamControls($kv) {
  $script:updatingParams = $true
  try {
    foreach ($name in @($kv.Keys)) {
      if ($script:nuds.ContainsKey($name)) {
        $n = $script:nuds[$name]
        $v = [decimal]$kv[$name]
        if ($v -lt $n.Minimum) { $v = $n.Minimum }
        if ($v -gt $n.Maximum) { $v = $n.Maximum }
        if (-not $n.ContainsFocus) { $n.Value = $v }      # 사람이 고치는 중인 칸은 건드리지 않음
      }
    }
    if ($kv.ContainsKey('force')) { $script:D.force = [int]$kv['force'] }
  } finally { $script:updatingParams = $false }
  $script:gotParams = $true
}

function Process-Line([string]$line) {
  if ($line.StartsWith('#D ')) {                          # 각도·상태 (초당 50번)
    $kv = Parse-KV $line.Substring(3)
    foreach ($k in @($kv.Keys)) { $script:D[$k] = $kv[$k] }
    $script:D.have = $true
    $script:lastDataTick = $script:tick
    Write-RecData
    $viz.Invalidate()
    return
  }
  if ($line.StartsWith('#C ')) {                          # 보정값·설정 일부 (초당 10번)
    $kv = Parse-KV $line.Substring(3)
    foreach ($k in @($kv.Keys)) { $script:D[$k] = $kv[$k] }
    return
  }
  if ($line.StartsWith('#P ')) {                          # 설정값
    $script:lastParamsLine = $line.Substring(3)
    Update-ParamControls (Parse-KV $script:lastParamsLine)
    return
  }
  if ($line.StartsWith('S,')) { return }                   # 게임용 상태 줄 (0.1초마다). 이 창은 #D 로 그림
  if ($line.StartsWith('I,')) {                           # 맡은 팔
    $script:armId = $line.Substring(2).Trim()
    $armName = switch ($script:armId) { 'L' { '왼팔' } 'R' { '오른팔' } default { '맡은 팔 모름' } }
    $form.Text = "팔 줄 감기 컨트롤 - $Port - $armName"
    return
  }
  if ($line.StartsWith('E,')) {                           # 게임용 사건 줄 (보정 끝, 밀려서 놓음 등)
    Add-Log ("[신호] " + $line)
    Write-RecEvent $line
    return
  }
  $end = $line.IndexOf(']')
  if ($line.StartsWith('[') -and $end -gt 0) {             # 0.1초마다 오는 상태 줄
    $stateLabel.Text = $line.Substring(1, $end - 1)
    $stateLabel.ForeColor = Get-ModeColor ([int]$script:D.mode)
    $statusLabel.Text = $line.Substring($end + 1).Trim()
    return
  }
  if ($line.Trim().Length -gt 0) {                         # 보정 완료, 팽팽해짐 같은 이벤트 줄
    Add-Log $line
    Write-RecEvent $line
  }
}

# ---------------- 그림 ----------------
$viz.Add_Paint({
  param($s, $e)
  $g = $e.Graphics
  $g.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::AntiAlias
  $g.TextRenderingHint = [System.Drawing.Text.TextRenderingHint]::ClearTypeGridFit
  $D = $script:D
  $VW = $viz.ClientSize.Width
  $black = [System.Drawing.Brushes]::Black
  $gray = [System.Drawing.Brushes]::DimGray

  # 기록 중 표시
  if ($script:rec) {
    $g.FillEllipse([System.Drawing.Brushes]::Red, 10, 10, 14, 14)
    $el = $script:recWatch.Elapsed
    $g.DrawString(("REC {0:00}:{1:00}  ({2}줄)" -f [int][Math]::Floor($el.TotalMinutes), $el.Seconds, $script:recRows), $fontViz, [System.Drawing.Brushes]::Red, 28, 7)
  }

  if (-not $D.have) {
    $g.DrawString("ESP32 데이터를 기다리는 중…  (Hardware\exo-stepper\arm_winder 스케치가 올라가 있는지, 시리얼 모니터가 닫혀 있는지 확인)", $fontViz, $gray, 20, 110)
    return
  }

  $mode = [int]$D.mode
  $mc = Get-ModeColor $mode
  $w = [double]$D.w
  $cmd = [double]$D.cmd
  $calibrated = ($D.he -eq 1) -and ($D.hg -eq 1) -and (([double]$D.guard - [double]$D.ext) -gt 1)

  # ---- 스풀 (모터 축). 감긴 각도만큼 돌아감
  $cx = 125; $cy = 125; $R = 75
  $ringPen = New-Object System.Drawing.Pen($mc, 7)
  $g.FillEllipse((New-Object System.Drawing.SolidBrush([System.Drawing.Color]::FromArgb(236, 238, 244))), $cx - $R, $cy - $R, 2 * $R, 2 * $R)
  $g.DrawEllipse($ringPen, $cx - $R, $cy - $R, 2 * $R, 2 * $R)
  $spokePen = New-Object System.Drawing.Pen([System.Drawing.Color]::FromArgb(90, 90, 100), 6)
  $spokePen.StartCap = 'Round'; $spokePen.EndCap = 'Round'
  for ($k = 0; $k -lt 3; $k++) {
    $a = ($w + 120 * $k) * [Math]::PI / 180
    $g.DrawLine($spokePen, [float]($cx + 16 * [Math]::Sin($a)), [float]($cy - 16 * [Math]::Cos($a)),
                           [float]($cx + ($R - 12) * [Math]::Sin($a)), [float]($cy - ($R - 12) * [Math]::Cos($a)))
  }
  $g.FillEllipse((New-Object System.Drawing.SolidBrush([System.Drawing.Color]::FromArgb(60, 60, 70))), $cx - 16, $cy - 16, 32, 32)
  # 실제 각도(엔코더) = 파란 점
  $a = $w * [Math]::PI / 180
  $ex = $cx + ($R - 22) * [Math]::Sin($a); $ey = $cy - ($R - 22) * [Math]::Cos($a)
  $g.FillEllipse([System.Drawing.Brushes]::DodgerBlue, [float]($ex - 8), [float]($ey - 8), 16, 16)
  # 명령 각도 = 빨간 동그라미 (전류가 켜져 있을 때만 의미 있음)
  $diff = $cmd - $w
  if ($D.en -eq 1) {
    $a2 = $cmd * [Math]::PI / 180
    $qx = $cx + ($R - 22) * [Math]::Sin($a2); $qy = $cy - ($R - 22) * [Math]::Cos($a2)
    $g.DrawEllipse((New-Object System.Drawing.Pen([System.Drawing.Color]::Red, 2.5)), [float]($qx - 11), [float]($qy - 11), 22, 22)
  }
  $g.DrawString(("스풀 Ø{0:0}cm · {1:+0.00;-0.00}바퀴" -f $D.spool, ($w / 360)), $fontViz, $black, 40, 205)
  $motorText = if ($D.en -eq 1) { "모터 전류 켬 ({0}%)" -f [int]$D.duty } elseif ([int]$D.brake -gt 0) { "전류 끔 · 브레이크 {0}%" -f [int]$D.brake } else { "모터 전류 끔" }
  $g.DrawString($motorText, $fontVizS, $gray, 70, 225)

  # ---- 줄 + 손 (가드 ↔ 펼침)
  $xG = 330; $xE = $VW - 70; $cableY = $cy - $R
  $range = [double]$D.guard - [double]$D.ext
  if ($calibrated) { $frac = ([double]$D.guard - $w) / $range } else { $frac = 0.5 }   # 0 = 가드, 1 = 펼침
  if ($frac -lt -0.12) { $frac = -0.12 }; if ($frac -gt 1.12) { $frac = 1.12 }
  $xH = $xG + $frac * ($xE - $xG)

  # 눈금 띠
  $bandY = 92
  $g.FillRectangle((New-Object System.Drawing.SolidBrush([System.Drawing.Color]::FromArgb(230, 230, 230))), $xG, $bandY, ($xE - $xG), 14)
  if ($calibrated) {
    $endFrac = 1 - ([double]$D.end / $range); if ($endFrac -lt 0) { $endFrac = 0 }
    $xEz = $xG + $endFrac * ($xE - $xG)
    $g.FillRectangle((New-Object System.Drawing.SolidBrush([System.Drawing.Color]::FromArgb(255, 200, 200))), [float]$xEz, $bandY, [float]($xE - $xEz), 14)
    $g.DrawString("최대 힘 구간", $fontVizS, [System.Drawing.Brushes]::Firebrick, [float]($xEz), [float]($bandY - 16))
    # 5cm 마다 눈금 (펼침까지 남은 거리)
    $cmPerDeg = [Math]::PI * [double]$D.spool / 360
    $rangeCm = $range * $cmPerDeg
    $pxPerCm = ($xE - $xG) / $rangeCm
    $tickPen = New-Object System.Drawing.Pen([System.Drawing.Color]::Gray, 1)
    for ($c = 0; $c -le $rangeCm; $c += 5) {
      $tx = $xE - $c * $pxPerCm
      $g.DrawLine($tickPen, [float]$tx, $bandY + 14, [float]$tx, $bandY + 20)
      $g.DrawString([string]$c, $fontVizS, $gray, [float]($tx - 6), [float]($bandY + 20))
    }
    $g.DrawString("← 펼침까지 남은 줄 (cm)", $fontVizS, $gray, [float]($xG + 4), [float]($bandY + 34))
  }
  $g.DrawString("가드", $fontHand, $black, $xG - 14, $bandY + 50)
  $g.DrawString("펼침", $fontHand, $black, $xE - 14, $bandY + 50)

  # 줄
  $cablePen = New-Object System.Drawing.Pen([System.Drawing.Color]::SaddleBrown, 3)
  $g.DrawLine($cablePen, $cx, $cableY, [float]$xH, $cableY)
  # 손
  $handBrush = New-Object System.Drawing.SolidBrush([System.Drawing.Color]::FromArgb(70, $mc))
  $g.FillEllipse($handBrush, [float]($xH - 22), [float]($cableY - 22), 44, 44)
  $g.DrawEllipse((New-Object System.Drawing.Pen($mc, 3)), [float]($xH - 22), [float]($cableY - 22), 44, 44)
  $g.DrawString("손", $fontHand, $black, [float]($xH - 9), [float]($cableY - 10))

  # ---- 숫자
  $tx = 330; $ty = 160
  if ($calibrated) {
    $cmPerDeg = [Math]::PI * [double]$D.spool / 360
    $toExt = ($w - [double]$D.ext) * $cmPerDeg
    $toGuard = ([double]$D.guard - $w) * $cmPerDeg
    $g.DrawString(("펼침까지 {0:0.0} cm   ·   가드에서 {1:0.0} cm 나옴   ·   범위 {2:0.0} cm" -f $toExt, $toGuard, ($range * $cmPerDeg)), $fontVizB, $black, $tx, $ty)
  } else {
    $msg = "보정 전: 팔을 쭉 편 자세에서 ① 펼침 보정, 가드 자세에서 ② 가드 보정"
    if ($D.he -eq 1) { $msg = "펼침 보정 완료 · 가드 자세에서 ② 가드 보정을 하세요" }
    elseif ($D.hg -eq 1) { $msg = "가드 보정 완료 · 팔을 쭉 편 자세에서 ① 펼침 보정을 하세요" }
    $g.DrawString($msg, $fontVizB, [System.Drawing.Brushes]::RoyalBlue, $tx, $ty)
  }
  $line2 = "{0}   ·   엔코더 {1:0.0}°   명령 {2:0.0}°" -f $modeNames[$mode], $w, $cmd
  if ($D.en -eq 1) { $line2 += ("   차이 {0:+0.0;-0.0}°" -f $diff) }
  $line2 += ("   ·   지금 속도 {0:0} RPM" -f $D.rpm)
  $g.DrawString($line2, $fontViz, $black, $tx, $ty + 30)
  if ($D.en -eq 1 -and [Math]::Abs($diff) -gt 3) {
    $g.DrawString(("명령과 실제가 {0:0.0}° 벌어짐 → 미끄러졌거나 막혀 있음" -f [Math]::Abs($diff)), $fontViz, [System.Drawing.Brushes]::Firebrick, $tx, $ty + 52)
  }
  $armName = switch ($script:armId) { 'L' { '왼팔' } 'R' { '오른팔' } default { '모름 (아래 버튼으로 저장)' } }
  $info = "맡은 팔: $armName"
  if ([int]$D.arm -ge 0) { $info += ("  ·  장치 팔 거리 {0}mm" -f [int]$D.arm) }
  if ([Math]::Abs([double]$D.lead) -gt 0.5) { $info += ("  ·  게임 팔 속도 {0:+0;-0}mm/s" -f [double]$D.lead) }
  if ([double]$D.slack -gt -900) { $info += ("  ·  게임 늘어짐 {0:0}mm (어긋남 {1:+0;-0})" -f [double]$D.slack, [double]$D.bias) }
  if ($script:pauseTicks -gt 0) { $info += "  ·  연결 신호 끊는 중" }
  $g.DrawString($info, $fontViz, $gray, $tx, $ty + 74)
  if ($D.mag -ne 1) {
    $g.DrawString("⚠ 자석이 감지되지 않음 (보정·자동이 안 됨)", $fontVizB, [System.Drawing.Brushes]::Red, $VW - 470, 8)
  } elseif ($D.sign -eq 0) {
    $g.DrawString("엔코더 방향 모름 → 보정하면 자동으로 알아냄", $fontViz, [System.Drawing.Brushes]::RoyalBlue, $VW - 360, 8)
  }
})
$viz.Add_Click({ $form.ActiveControl = $null })

# 연결 신호 끊기 시험: 1초 동안 H 를 안 보냄 → ESP32 가 0.3초 안에 다 끄는지 본다
function Start-LinkPause {
  Release-All
  $script:pauseTicks = 20
  Add-Log "연결 신호를 1초 끊음 (ESP32 가 0.3초 안에 다 끄고 줄을 풀어 줘야 함)"
  Write-RecEvent "[PC] 연결 신호 1초 끊기"
}

# ---------------- 버튼 동작 ----------------
$btnExt.Add_Click({   Release-All; Send-Key 'C,1'; $form.ActiveControl = $null })
$btnGuard.Add_Click({ Release-All; Send-Key 'C,2'; $form.ActiveControl = $null })
$btnAuto.Add_Click({  Release-All; Send-Key 'A'; $form.ActiveControl = $null })
$btnStop.Add_Click({  Release-All; Send-Key 'X'; $form.ActiveControl = $null })
$btnDir.Add_Click({   Release-All; Send-Key 'D'; $form.ActiveControl = $null })
$btnHelp.Add_Click({  Send-Key '?'; $form.ActiveControl = $null })
$btnGrip.Add_Click({  Release-All; Send-Key $cmdGrip; $form.ActiveControl = $null })
$btnPull.Add_Click({  Release-All; Send-Key $cmdPull; $form.ActiveControl = $null })
$btnPause.Add_Click({ Start-LinkPause; $form.ActiveControl = $null })
$btnLeft.Add_Click({  Send-Key 'I,L'; $form.ActiveControl = $null })
$btnRight.Add_Click({ Send-Key 'I,R'; $form.ActiveControl = $null })
$btnWind.Add_MouseDown({   $script:windMouse = $true })
$btnWind.Add_MouseUp({     $script:windMouse = $false; $form.ActiveControl = $null })
$btnUnwind.Add_MouseDown({ $script:unwindMouse = $true })
$btnUnwind.Add_MouseUp({   $script:unwindMouse = $false; $form.ActiveControl = $null })
$btnRec.Add_Click({ if ($script:rec) { Stop-Rec } else { Start-Rec }; $form.ActiveControl = $null })
$btnFolder.Add_Click({
  if (-not (Test-Path $LogDir)) { [void](New-Item -ItemType Directory -Path $LogDir) }
  Start-Process explorer.exe $LogDir
  $form.ActiveControl = $null
})

# ---------------- 키보드 ----------------
$form.Add_KeyDown({
  param($s, $e)
  if ($form.ActiveControl -is [System.Windows.Forms.NumericUpDown] -or $form.ActiveControl -is [System.Windows.Forms.TextBox]) { return }   # 칸에 입력 중
  $k = $e.KeyCode.ToString()
  $first = $script:down.Add($k)          # 키를 누르고 있으면 KeyDown 이 반복되므로 처음 한 번만 처리
  switch ($k) {
    'R' { $script:windKey = $true }
    'T' { $script:unwindKey = $true }
    default {
      if ($first) {
        switch ($k) {
          'D1'       { Release-All; Send-Key 'C,1' }
          'NumPad1'  { Release-All; Send-Key 'C,1' }
          'D2'       { Release-All; Send-Key 'C,2' }
          'NumPad2'  { Release-All; Send-Key 'C,2' }
          'A'        { Release-All; Send-Key 'A' }
          'F'        { Send-Key 'F' }
          'S'        { Send-Key 'S' }
          'D'        { Release-All; Send-Key 'D' }
          'X'        { Release-All; Send-Key 'X' }
          'G'        { Release-All; Send-Key $cmdGrip }
          'J'        { Release-All; Send-Key $cmdPull }
          'K'        { Start-LinkPause }
          'H'        { Send-Key '?' }
          'L'        { if ($script:rec) { Stop-Rec } else { Start-Rec } }
          'Oemplus'  { Send-Key '+' }
          'Add'      { Send-Key '+' }
          'OemMinus' { Send-Key '-' }
          'Subtract' { Send-Key '-' }
        }
      }
    }
  }
  $e.Handled = $true
  $e.SuppressKeyPress = $true
})
$form.Add_KeyUp({
  param($s, $e)
  $k = $e.KeyCode.ToString()
  [void]$script:down.Remove($k)
  if ($k -eq 'R') { $script:windKey = $false }
  if ($k -eq 'T') { $script:unwindKey = $false }
})
# 다른 창으로 넘어가면 키·버튼을 뗀 것을 못 받을 수 있으니 수동 감기를 바로 멈춤
$form.Add_Deactivate({ Release-All })

# ---------------- 0.05초마다: 연결 신호(H) + 누르는 중인 키(W/U) + ESP32 출력 읽기 ----------------
$timer = New-Object System.Windows.Forms.Timer
$timer.Interval = 50
$timer.Add_Tick({
  $script:tick++
  if ($script:pauseTicks -gt 0) {
    $script:pauseTicks--
    if ($script:pauseTicks -eq 0) { Add-Log "연결 신호 다시 보냄" }
  } else {
    try { if ($sp -and $sp.IsOpen) { $sp.Write("H`n") } } catch { }
  }
  $wind = $script:windKey -or $script:windMouse
  $unwind = $script:unwindKey -or $script:unwindMouse
  $hold = ""
  if ($wind -and -not $unwind) { $hold = "W" } elseif ($unwind -and -not $wind) { $hold = "U" }
  if ($hold -and $script:pauseTicks -eq 0) { try { if ($sp -and $sp.IsOpen) { $sp.Write($hold + "`n") } } catch { } }
  if ($hold -ne $script:lastHold) {                          # 기록: 수동 누름·뗌
    if ($script:rec) {
      $txt = switch ($hold) { "W" { "[PC] 수동 감기 누름" } "U" { "[PC] 수동 풀기 누름" } default { "[PC] 수동 뗌" } }
      Write-RecEvent $txt
    }
    $script:lastHold = $hold
  }
  if (-not $script:gotParams -and ($script:tick % 20 -eq 1)) { try { if ($sp -and $sp.IsOpen) { $sp.Write("Q`n") } } catch { } }
  # 그림용 자세한 출력이 1초 넘게 안 오면(ESP32 가 다시 켜졌을 때 등) 다시 부탁
  if (($script:tick - $script:lastDataTick) -gt 20 -and ($script:tick % 20 -eq 5)) {
    try { if ($sp -and $sp.IsOpen) { $sp.Write("V,1`nI`n") } } catch { }
  }
  if ($script:rec -and ($script:tick % 20 -eq 0)) { $script:rec.Flush() }   # 1초마다 파일에 확실히 저장

  try {
    if ($sp -and $sp.IsOpen -and $sp.BytesToRead -gt 0) {
      $script:rxBuf += $sp.ReadExisting()
      $parts = $script:rxBuf -split "`n"
      $script:rxBuf = $parts[$parts.Length - 1]          # 아직 안 끝난 마지막 줄은 남겨 둠
      for ($i = 0; $i -lt $parts.Length - 1; $i++) { Process-Line ($parts[$i].TrimEnd("`r")) }
    }
  } catch {
    $timer.Stop()
    Add-Log "!! 연결이 끊겼어요: $($_.Exception.Message)"
    Write-RecEvent ("연결 끊김: " + $_.Exception.Message)
    $stateLabel.Text = "연결 끊김"; $stateLabel.ForeColor = [System.Drawing.Color]::Red
  }
})

$form.Add_FormClosing({
  $timer.Stop()
  Release-All
  Send-Key 'X'          # 닫을 때 멈추고 전류도 끔
  Stop-Rec
  try { if ($sp) { $sp.Close() } } catch { }
})

# ---------------- 미리보기(보드 없이 화면·기록 확인) ----------------
if ($preview) {
  $memoBox.Text = "미리보기 테스트"
  Process-Line "I,L"
  Process-Line "#P rpm=80 force=60 endpct=100 end=20.0 stall=1.30 pull=1.00 slack=0.30 probe=300 still=100 lead=120 slip=1.5 heat=4000 endms=3000 fastrpm=150 fastramp=1500 drag=100 margin=20 spool=8.0"
  Process-Line "#C ext=10.00 guard=520.00 he=1 hg=1 end=20.0 spool=8.0 sign=1 force=60 extmm=640 guardmm=285 arm=L link=1"
  Start-Rec
  Process-Line "E,CAL,2,1,520.0"
  Process-Line "E,MAP,1.01"
  Process-Line "--- 자동 시작 (A 또는 X 로 끄기)"
  Process-Line "E,AUTO,1"
  Process-Line "S,FOLLOW,60,0,452,3,1"
  Send-Key 'F'
  Send-Key $cmdGrip
  for ($i = 0; $i -lt 5; $i++) {
    Process-Line ("#D t={0} w={1} cmd={2} mode=9 en=1 mag=1 rpm=0.0 duty=100 brake=0 arm={3} lead=-180 slack=35 bias=-12" -f (100000 + 20 * $i), (400 + 2 * $i), (404.6 + 2 * $i), (452 - $i))
  }
  Process-Line "E,SLIP"
  Process-Line "[붙잡기] 펼침 기준  +28.1cm ( +402.3도) | 펼침 10 가드 520 (범위 35.6cm) | 속도  80 RPM 힘 60% | 자석:감지 | 자동"
  $form.StartPosition = 'Manual'
  $form.Location = New-Object System.Drawing.Point(-4000, -4000)
  $form.ShowInTaskbar = $false
  $form.Show()
  [System.Windows.Forms.Application]::DoEvents()
  $bmp = New-Object System.Drawing.Bitmap($form.Width, $form.Height)
  $form.DrawToBitmap($bmp, (New-Object System.Drawing.Rectangle(0, 0, $form.Width, $form.Height)))
  $bmp.Save($PreviewPath, [System.Drawing.Imaging.ImageFormat]::Png)
  Stop-Rec
  "미리보기 저장: $PreviewPath"
  "기록 파일: $script:recPath"
  $form.Close()
  exit 0
}

$form.Add_Shown({
  $form.Activate()
  Add-Log "포트 $Port 연결됨. 처음에는 팔을 쭉 편 자세에서 ① 펼침 보정, 가드 자세에서 ② 가드 보정을 하세요. 테스트를 남기려면 ● 기록 시작."
  try { if ($sp -and $sp.IsOpen) { $sp.Write("H`nV,1`nI`nQ`n") } } catch { }
  $timer.Start()
})
[void]$form.ShowDialog()
