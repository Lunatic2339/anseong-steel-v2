# 착용판 9.0P의 따로 둔 판(r9-noenc)을 와이파이로 한 보드에 올리고 다시 켠다. 먼저 이 폴더의 Build.ps1.
# 원래 판으로 되돌리려면 r9-play의 Upload.ps1.
param([Parameter(Mandatory=$true)][ValidateSet('Left','Right')][string]$Hand,
      [string]$OutRoot="D:\AnseongBuilds\R7-$Hand-OTA",
      [string]$Python="$env:LOCALAPPDATA\Python\pythoncore-3.14-64\python.exe",
      [string]$WifiInterface='Wi-Fi 2',[switch]$Flip)
$ErrorActionPreference='Stop'
$side=$Hand.ToLowerInvariant()
$private=Join-Path $OutRoot 'Private'
$app=Join-Path $OutRoot "R9-NoEnc\bin\${side}_ota$(if($Flip){'_flip'}).ino.bin"
if(!(Test-Path -LiteralPath $app)){throw '먼저 Build.ps1'}
$size=(Get-Item -LiteralPath $app).Length
if($size -lt 1 -or $size -gt 0x140000){throw '이미지 크기가 맞지 않다'}
$binding=Get-Content "$private\$side.json" -Raw | ConvertFrom-Json
$Address=$binding.Address
if($Address -notmatch '^172\.30\.1\.[0-9]{1,3}$'){throw '등록된 보드 주소가 아니다'}
$local=(Find-NetRoute -RemoteIPAddress $Address | Where-Object {$_.IPAddress -and $_.InterfaceAlias -eq $WifiInterface}).IPAddress
if(!$local -or $local -eq $Address){throw '와이파이 경로가 없다'}
& "$env:SystemRoot\System32\PING.EXE" -S $local -n 1 -w 1400 $Address | Out-Null
$endpoint=Get-NetNeighbor -InterfaceAlias $WifiInterface -IPAddress $Address
if(!$binding.Mac -or $endpoint.LinkLayerAddress -ne $binding.Mac -or
    $endpoint.State -notin 'Reachable','Stale','Delay','Probe'){throw '등록된 보드가 아니다'}
$tool="$env:LOCALAPPDATA\Arduino15\packages\esp32\hardware\esp32\3.3.12\tools\espota.py"
if(!(Test-Path -LiteralPath $tool)){throw 'ESP32 Arduino 3.3.12 도구가 없다'}
if(!(Test-Path -LiteralPath $Python)){throw 'Python이 없다'}
$auth=ConvertTo-SecureString ([IO.File]::ReadAllText("$private\n17-$side.dpapi"))
$runner=@'
import importlib.util,sys,secrets
spec=importlib.util.spec_from_file_location('espota',sys.argv[1])
ota=importlib.util.module_from_spec(spec)
spec.loader.exec_module(ota)
ota.TIMEOUT=3
ota.PROGRESS=False
ota.update_progress=lambda v: None
key=sys.stdin.readline().strip()
if len(key)!=48 or not all(c in '0123456789ABCDEF' for c in key):
    raise SystemExit('Invalid OTA key')
raise SystemExit(ota.serve(sys.argv[2],sys.argv[3],3232,50000+secrets.randbelow(14000),
                          key,False,sys.argv[4],ota.FLASH))
'@
try {
    # 올리는 도구는 진행 상황을 오류 줄로 내보낸다: 그것 때문에 멈추지 않게 한다.
    $ErrorActionPreference='Continue'
    $said=[Net.NetworkCredential]::new('',$auth).Password | & $Python -I -c $runner $tool $Address $local $app 2>&1 | ForEach-Object { "$_" }
    $code=$LASTEXITCODE
    $ErrorActionPreference='Stop'
    $said | Where-Object { $_ -match 'rror|Fail|fail|No response|Success|Result' } | Select-Object -First 8
    if($code){throw '올리기 실패. 보드 상태를 확인하고 다시 한다.'}
    Write-Output "$Hand 올림. 다시 켜지는 중."
} finally { $auth.Dispose() }
