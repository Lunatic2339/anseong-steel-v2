# PowerShell 7. Authenticated read-only query, no USB, motor or OTA commands.
param([Parameter(Mandatory=$true)][ValidateSet('Left','Right')][string]$Hand,
      [string]$OutDir="D:\AnseongBuilds\R7-$Hand-OTA",
      [string]$WifiInterface='Wi-Fi 2',[string]$Address,
      [ValidateRange(1,180)][int]$Count=10,[switch]$AtlasSession)
$ErrorActionPreference='Stop'
$side=$Hand.ToLowerInvariant()
$private=Join-Path $OutDir 'Private'
$binding=Get-Content "$private\$side.json" -Raw | ConvertFrom-Json
if(!$Address){$Address=$binding.Address}
if($Address -notmatch '^172\.30\.1\.[0-9]{1,3}$' -or ([ipaddress]$Address).GetAddressBytes()[3] -in 0,255) {
    throw 'Expected the local KT network'
}
$local=(Find-NetRoute -RemoteIPAddress $Address | Where-Object {$_.IPAddress -and $_.InterfaceAlias -eq $WifiInterface}).IPAddress
if(!$local -or $local -eq $Address){throw 'No Wi-Fi route'}
ping.exe -n 1 -w 1400 $Address | Out-Null
$peer=Get-NetNeighbor -InterfaceAlias $WifiInterface -IPAddress $Address
if(!$binding.Mac -or $peer.LinkLayerAddress -ne $binding.Mac -or
    $peer.State -notin 'Reachable','Stale','Delay','Probe'){throw 'Board identity not verified'}
$auth=ConvertTo-SecureString ([IO.File]::ReadAllText("$private\n17-$side.dpapi"))
$ascii=[Text.Encoding]::ASCII
$udp=[Net.Sockets.UdpClient]::new([Net.IPEndPoint]::new([ipaddress]$local,0))
try {
    $secret=$ascii.GetBytes([Net.NetworkCredential]::new('',$auth).Password)
    $digest=$ascii.GetBytes([Convert]::ToHexString([Security.Cryptography.SHA256]::HashData($secret)).ToLowerInvariant())
    $key=[Security.Cryptography.HMACSHA256]::HashData($digest,$ascii.GetBytes('N17.sensor.read.v1'))
    $udp.Connect([ipaddress]$Address,3234)
    $udp.Client.ReceiveTimeout=1200
    $letter=$Hand.ToUpperInvariant()[0]
    $ok=0
    for($i=0;$i -lt $Count;++$i) {
        $nonce=[Security.Cryptography.RandomNumberGenerator]::GetBytes(16)
        [byte[]]$q=$ascii.GetBytes("NS1$letter")+$nonce
        [byte[]]$packet=$q+[Security.Cryptography.HMACSHA256]::HashData($key,$q)
        [void]$udp.Send($packet,$packet.Length)
        $from=[Net.IPEndPoint]::new([ipaddress]::Any,0)
        try {$resp=$udp.Receive([ref]$from)}
        catch [Net.Sockets.SocketException] {
            Write-Warning "No sensor reply from $Hand for sample $($i+1)"
            continue
        }
        if($resp.Length -lt 53 -or $resp.Length -gt 224){throw 'Unexpected status size'}
        $signed=$resp.Length-32
        [byte[]]$data=$resp[0..($signed-1)]
        [byte[]]$tag=$resp[$signed..($resp.Length-1)]
        $expected=[Security.Cryptography.HMACSHA256]::HashData($key,$data)
        if(![Security.Cryptography.CryptographicOperations]::FixedTimeEquals($tag,$expected)){throw 'Invalid sensor signature'}
        if($ascii.GetString($data,0,4) -ne "NR1$letter" -or [Convert]::ToHexString($data,4,16) -ne [Convert]::ToHexString($nonce)){
            Write-Warning 'Skipped delayed sensor packet'
            continue
        }
        $d=$ascii.GetString($data,20,$signed-20).Split(',')
        $isR8=$d.Length -eq 18 -and $d[0] -eq '8.0L' -and $d[16] -eq 'LOCKED'
        if(!$isR8 -and ($d.Length -ne 14 -or $d[0] -ne '7.4')){throw 'Incompatible status format'}
        if($AtlasSession){
            if($d[8] -ne '0' -or $d[11] -ne 'MAG_OK' -or $d[13] -ne '0' -or [int]$d[4] -gt 180){
                throw "Sensor $letter is not ready for monitoring"
            }
            # Pass only the scoped sensor-read key to this process's monitor child.
            # Never write credentials to the report or the command line.
            [Environment]::SetEnvironmentVariable("ATLAS_SENSOR_$letter", "$local|$Address|$($d[0])|"+[Convert]::ToBase64String($key),'Process')
        }
        $ok++
        [pscustomobject]@{
            Version=$d[0];Model=$d[14];PreviewPct=$d[15];Lock=$d[16];Ticks=$d[17]
            Hand=$letter;Boot=$d[1];UptimeMs=[long]$d[2];Sequence=[long]$d[3];ReportAgeMs=[int]$d[4]
            GoodTotal=[long]$d[5];BadTotal=[long]$d[6];KHz=[int]$d[7];Ack=[int]$d[8]
            Status=[int]$d[9];Raw=[int]$d[10];Magnet=$d[11];RSSI=[int]$d[12];PWM=[int]$d[13]
        }
        if($i+1 -lt $Count){Start-Sleep -Milliseconds 900}
    }
    if(!$ok){throw 'No verified sensor data. Check power, Wi-Fi and v7.4 support.'}
} finally {
    foreach($buf in @($secret,$digest,$key)){if($buf){[Array]::Clear($buf,0,$buf.Length)}}
    $auth.Dispose()
    $udp.Dispose()
}
