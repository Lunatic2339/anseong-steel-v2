# USB provisioning only. No secrets in the build, shell arguments or serial replies.
# PowerShell 7 on Windows. Wi-Fi credentials are retained in the board's NVS.
param([Parameter(Mandatory=$true)][ValidateSet('Left','Right')][string]$Hand,
      [Parameter(Mandatory=$true)][string]$Port,[Parameter(Mandatory=$true)][string]$Ssid,
      [Security.SecureString]$WifiKey,
      [string]$OutDir="D:\AnseongBuilds\R7-$Hand-OTA")
$ErrorActionPreference='Stop'
$letter=$Hand.ToUpperInvariant()[0]
if(!$IsWindows -or $PSVersionTable.PSVersion.Major -lt 7){throw 'Use PowerShell 7 on Windows'}
if(!$WifiKey){$WifiKey=Read-Host '2.4 GHz Wi-Fi password' -AsSecureString}
$ssidBytes=[Text.Encoding]::UTF8.GetBytes($Ssid)
if($ssidBytes.Length -lt 1 -or $ssidBytes.Length -gt 32){throw 'Invalid SSID length'}
$private=Join-Path $OutDir 'Private'
New-Item -ItemType Directory -Path $private -Force | Out-Null
$file=Join-Path $private ('n17-'+$Hand.ToLowerInvariant()+'.dpapi')
$serial=[System.IO.Ports.SerialPort]::new($Port,115200)
$serial.DtrEnable=$false
$serial.RtsEnable=$false
$serial.ReadTimeout=550
$serial.WriteTimeout=1500
try {
    $serial.Open()
    $limit=[DateTime]::UtcNow.AddSeconds(12)
    $seen=$false
    $idle=$false
    while([DateTime]::UtcNow -lt $limit -and !($seen -and $idle)) {
        try {$line=$serial.ReadLine().Trim()} catch [TimeoutException] {continue}
        if($line -match "^OTAGT,$letter,7\.[34],(SETUP|READY|JOIN),") {$seen=$true}
        if($line -match "^GT,$letter,[A-F0-9]{8},(IDLE|FAULT),") {$idle=$true}
    }
    if(!($seen -and $idle)){throw "$Hand OTA station not confirmed idle"}
    if(!(Test-Path -LiteralPath $file)) {
        $secret=ConvertTo-SecureString ([Convert]::ToHexString([Security.Cryptography.RandomNumberGenerator]::GetBytes(24))) -AsPlainText -Force
        $encrypted=ConvertFrom-SecureString $secret
        [IO.File]::WriteAllText($file,$encrypted)
    }
    $auth=ConvertTo-SecureString ([IO.File]::ReadAllText($file))
    $authBytes=[Text.Encoding]::ASCII.GetBytes([Net.NetworkCredential]::new('',$auth).Password)
    $digest=[Convert]::ToHexString([Security.Cryptography.SHA256]::HashData($authBytes)).ToLowerInvariant()
    $psk=[Text.Encoding]::UTF8.GetBytes([Net.NetworkCredential]::new('',$WifiKey).Password)
    if($psk.Length -lt 8 -or $psk.Length -gt 64){throw 'Invalid Wi-Fi password length'}
    $serial.WriteLine("!N17$letter,"+[Convert]::ToHexString($ssidBytes)+','+[Convert]::ToHexString($psk)+','+$digest)
    $limit=[DateTime]::UtcNow.AddSeconds(34)
    $saved=$false
    while([DateTime]::UtcNow -lt $limit) {
        try {$line=$serial.ReadLine().Trim()} catch [TimeoutException] {continue}
        if($line -eq "OTAGT,$letter,REJECT"){throw 'Board rejected settings'}
        if($line -eq "OTAGT,$letter,SAVED") {$saved=$true; Write-Output 'USB settings accepted'}
        if($saved -and $line -match "^OTAGT,$letter,7\.[34],READY,([\d.]+),3,(-?\d+)$") {
            Write-Output "$Hand OTA online at $($Matches[1]), RSSI $($Matches[2]) dBm"
            return
        }
    }
    throw 'No confirmed Wi-Fi connection. Check OTAGT status over USB.'
} finally {
    if($psk){[Array]::Clear($psk,0,$psk.Length)}
    if($authBytes){[Array]::Clear($authBytes,0,$authBytes.Length)}
    $serial.Dispose()
}
