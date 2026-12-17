# Windows PowerShell 5.1 or PowerShell 7. Authenticated read-only query, no USB, motor or OTA commands.
param([Parameter(Mandatory=$true)][ValidateSet('Left','Right')][string]$Hand,
      [string]$OutDir="D:\AnseongBuilds\R7-$Hand-OTA",
      [string]$WifiInterface='Wi-Fi 2',[string]$Address,
      [ValidateRange(1,180)][int]$Count=10,[switch]$AtlasSession,[switch]$UnloadedGame,
      [ValidateRange(80,5000)][int]$IntervalMs=900,[hashtable]$LiveControl)
$ErrorActionPreference='Stop'
$side=$Hand.ToLowerInvariant()
$private=Join-Path $OutDir 'Private'
$binding=Get-Content "$private\$side.json" -Raw | ConvertFrom-Json
if(!$Address){$Address=$binding.Address}
if($Address -notmatch '^172\.30\.1\.[0-9]{1,3}$' -or ([ipaddress]$Address).GetAddressBytes()[3] -in 0,255) {
    throw 'Expected the local KT network'
}
$wifi=Get-NetIPInterface -InterfaceAlias $WifiInterface -AddressFamily IPv4
$local=(Find-NetRoute -RemoteIPAddress $Address -InterfaceIndex $wifi.InterfaceIndex | Where-Object {$_.IPAddress -and $_.InterfaceAlias -eq $WifiInterface}).IPAddress
if(!$local -or $local -eq $Address){throw 'No Wi-Fi route'}
& "$env:SystemRoot\System32\PING.EXE" -S $local -n 1 -w 1400 $Address | Out-Null
$peer=Get-NetNeighbor -InterfaceAlias $WifiInterface -IPAddress $Address
if(!$binding.Mac -or $peer.LinkLayerAddress -ne $binding.Mac -or
    $peer.State -notin 'Reachable','Stale','Delay','Probe'){throw 'Board identity not verified'}
$auth=ConvertTo-SecureString ([IO.File]::ReadAllText("$private\n17-$side.dpapi"))
$ascii=[Text.Encoding]::ASCII
$udp=[Net.Sockets.UdpClient]::new([Net.IPEndPoint]::new([ipaddress]$local,0))
try {
    $secret=$ascii.GetBytes([Net.NetworkCredential]::new('',$auth).Password)
    $sha=[Security.Cryptography.SHA256]::Create()
    $digest=$ascii.GetBytes([BitConverter]::ToString($sha.ComputeHash($secret)).Replace('-','').ToLowerInvariant())
    $derive=[Security.Cryptography.HMACSHA256]::new($digest)
    $key=$derive.ComputeHash($ascii.GetBytes('N17.sensor.read.v1'))
    $mac=[Security.Cryptography.HMACSHA256]::new($key)
    $rng=[Security.Cryptography.RandomNumberGenerator]::Create()
    $nonce=[byte[]]::new(16)
    $udp.Connect([ipaddress]$Address,3234)
    $udp.Client.ReceiveTimeout=1200
    $letter=$Hand.ToUpperInvariant()[0]
    $ok=0
    for($i=0;$i -lt $Count;++$i) {
        if($LiveControl -and ($LiveControl.Stop -or $LiveControl.Game)){return}
        $rng.GetBytes($nonce)
        [byte[]]$q=$ascii.GetBytes("NS1$letter")+$nonce
        [byte[]]$packet=$q+$mac.ComputeHash($q)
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
        $expected=$mac.ComputeHash($data)
        # Compare every byte, including on .NET Framework.
        $diff=0
        for($j=0;$j -lt 32;$j++){$diff=$diff -bor ($tag[$j] -bxor $expected[$j])}
        if($diff -ne 0){throw 'Invalid sensor signature'}
        if($ascii.GetString($data,0,4) -ne "NR1$letter" -or [BitConverter]::ToString($data,4,16) -ne [BitConverter]::ToString($nonce)){
            Write-Warning 'Skipped delayed sensor packet'
            continue
        }
        $d=$ascii.GetString($data,20,$signed-20).Split(',')
        $isR8=$d.Length -eq 18 -and $d[0] -eq '8.0L' -and $d[16] -eq 'LOCKED'
        $game=$d.Length -eq 18 -and $d[0] -in '8.0G','8.1G','8.2G','9.0P' -and $d[16] -eq 'BENCH'
        if(!$game -and !$isR8 -and ($d.Length -ne 14 -or $d[0] -ne '7.4')){throw 'Incompatible status format'}
        if($AtlasSession){
            if($game -ne $UnloadedGame.IsPresent){throw 'Wrong firmware for this launcher'}
            if($game -and $d[14] -notin 'IDLE','READY','PAUSED','REACH','WATCH','MOVED','PARK','DRIFT'){throw 'Game board not idle'}
            # 9.0P reads the angle whenever the magnet is detected (0x20). The "too weak" (0x10) and
            # "too strong" (0x08) flags alone must not keep the game from starting: StartPlay warns instead.
            # 9.0P also plays on with an encoder it cannot read at all: the board ignores game packets for
            # that arm (no force feedback there) and the other arm works as usual. StartPlay shows the warning.
            $play=$d[0] -eq '9.0P'
            if(!$play -and ([int]$d[10] -lt 0 -or [int]$d[10] -gt 4095 -or ([int]$d[9] -band 32) -eq 0)){throw 'Invalid angle'}
            if($d[13] -ne '0' -or [int]$d[4] -gt 180 -or (!$play -and ($d[8] -ne '0' -or $d[11] -ne 'MAG_OK'))){
                throw "Sensor $letter is not ready for monitoring"
            }
            # Game access is separate from all sensor lookups and requires explicit opt-in.
            $context=if($d[0] -in '8.2G','9.0P'){'ATLAS.game.unloaded.v3'}elseif($d[0] -eq '8.1G'){'ATLAS.game.unloaded.v2'}else{'ATLAS.game.unloaded.v1'}
            $sessionKey=if($game){$gameKey=$derive.ComputeHash($ascii.GetBytes($context));$gameKey}else{$key}
            # Never write credentials to the report or the command line.
            [Environment]::SetEnvironmentVariable("ATLAS_SENSOR_$letter", "$local|$Address|$($d[0])|"+[Convert]::ToBase64String([byte[]]$sessionKey),'Process')
        }
        $ok++
        [pscustomobject]@{
            Version=$d[0];Model=$d[14];PreviewPct=$d[15];Lock=$d[16];Ticks=$d[17]
            Hand=$letter;Boot=$d[1];UptimeMs=[long]$d[2];Sequence=[long]$d[3];ReportAgeMs=[int]$d[4]
            GoodTotal=[long]$d[5];BadTotal=[long]$d[6];KHz=[int]$d[7];Ack=[int]$d[8]
            Status=[int]$d[9];Raw=[int]$d[10];Magnet=$d[11];RSSI=[int]$d[12];PWM=[int]$d[13]
        }
        if($i+1 -lt $Count){Start-Sleep -Milliseconds $IntervalMs}
    }
    if(!$ok){throw 'No verified sensor data. Check power, Wi-Fi and sensor firmware.'}
} finally {
    foreach($buf in @($secret,$digest,$key,$gameKey,$sessionKey)){if($buf){[Array]::Clear($buf,0,$buf.Length)}}
    foreach($alg in @($sha,$derive,$mac,$rng)){if($alg){$alg.Dispose()}}
    $auth.Dispose()
    $udp.Dispose()
}
