# Only the app image from this build, on the physically identified board.
# Uses Windows PowerShell 5.1 or PowerShell 7, Python, and the ESP32 Arduino 3.3.12 tools.
[CmdletBinding(SupportsShouldProcess)]
param([Parameter(Mandatory=$true)][ValidateSet('Left','Right')][string]$Hand,[switch]$SensorStatus,[switch]$R8Locked,[switch]$R8Game,
      [string]$OutDir="D:\AnseongBuilds\R7-$Hand-OTA",
      [string]$Python="$env:LOCALAPPDATA\Python\pythoncore-3.14-64\python.exe",
      [string]$WifiInterface='Wi-Fi 2',[string]$Address,[string]$MatchImage,[switch]$CheckImageOnly)
$ErrorActionPreference='Stop'
$side=$Hand.ToLowerInvariant()
$private=Join-Path $OutDir 'Private'
if($R8Game -and ($R8Locked -or $SensorStatus)){throw 'Choose a single bench image'}
if($R8Game){$OutDir=Join-Path $OutDir 'R8-Game82'}
elseif($R8Locked){$OutDir=Join-Path $OutDir 'R8-Locked'}
elseif($SensorStatus){$OutDir=Join-Path $OutDir 'Status-v74'}
$app=Join-Path $OutDir ("bin\"+$side+"_ota.ino.bin")
# PowerShell 5.1's Get-FileHash can skip internal pipeline steps under -WhatIf.
function Get-StationImageDigest([string]$path) {
    $sha=[Security.Cryptography.SHA256]::Create()
    try {
        $image=Get-Item -LiteralPath $path
        if($image.Length -lt 1 -or $image.Length -gt 0x140000){throw 'Invalid app image size'}
        return [BitConverter]::ToString($sha.ComputeHash([IO.File]::ReadAllBytes($image.FullName))).Replace('-','')
    } finally { $sha.Dispose() }
}
$actual=Get-StationImageDigest $app
if(($MatchImage -and $actual -ne (Get-StationImageDigest $MatchImage)) -or
    $actual -ne (Get-Content "$OutDir\bin\sha256.txt" -First 1)) {
    throw 'Unverified station app. Rebuild first.'
}
if($CheckImageOnly){Write-Output "Verified $side / $actual"; return}
$binding=Get-Content "$private\$side.json" -Raw | ConvertFrom-Json
if(!$Address){$Address=$binding.Address}
if($Address -notmatch '^172\.30\.1\.[0-9]{1,3}$' -or ([ipaddress]$Address).GetAddressBytes()[3] -in 0,255) {
    throw 'Use the IP reported by OTAGT on the local KT network'
}
$local=(Find-NetRoute -RemoteIPAddress $Address | Where-Object {$_.IPAddress -and $_.InterfaceAlias -eq $WifiInterface}).IPAddress
if(!$local -or $local -eq $Address){throw 'Expected router Wi-Fi route is not active'}
& "$env:SystemRoot\System32\PING.EXE" -S $local -n 1 -w 1400 $Address | Out-Null
$endpoint=Get-NetNeighbor -InterfaceAlias $WifiInterface -IPAddress $Address
if(!$binding.Mac -or $endpoint.LinkLayerAddress -ne $binding.Mac -or
    $endpoint.State -notin 'Reachable','Stale','Delay','Probe'){throw 'Board identity mismatch. Check the board IP over USB.'}
$tool="$env:LOCALAPPDATA\Arduino15\packages\esp32\hardware\esp32\3.3.12\tools\espota.py"
if(!(Test-Path -LiteralPath $tool)){throw 'Arduino ESP32 core 3.3.12 tools are required'}
if(!(Test-Path -LiteralPath $Python)){throw 'Select a Python 3 interpreter with -Python'}
if(!$PSCmdlet.ShouldProcess("n17-$side $Address","Send $Hand station app and reboot via ArduinoOTA")){return}
if($R8Game -and !$PSCmdlet.ShouldContinue(
    'Confirm unloaded, wire disconnected, both 12V supplies and external VIN isolated, USB power only, and covered test stand. This enables the authenticated unloaded Wi-Fi game. No game will be started.',
    "Install 8.2G on ${Hand}?")){return}
$auth=ConvertTo-SecureString ([IO.File]::ReadAllText("$private\n17-$side.dpapi"))
$runner=@'
import importlib.util,sys,secrets
# Legacy Windows PowerShell strips embedded double quotes from -c arguments.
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
    [Net.NetworkCredential]::new('',$auth).Password | & $Python -I -c $runner $tool $Address $local $app
    if($LASTEXITCODE){throw 'OTA upload failed. Confirm board status before retrying.'}
    Write-Output 'ArduinoOTA acknowledged the image. Verify the reboot.'
} finally { $auth.Dispose() }
