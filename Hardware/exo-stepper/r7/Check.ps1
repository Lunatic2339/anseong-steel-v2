# Read-only link check. Close the game first. Sends only the identity query and heartbeat.
[CmdletBinding()]
param([string]$Left = '192.168.4.200', [string]$Right = '192.168.4.1', [int]$Port = 3333, [switch]$LeftOnly)
$ErrorActionPreference = 'Stop'
if ($LeftOnly -and !$PSBoundParameters.ContainsKey('Left')) { $Left = '192.168.7.1' }
$errorsFound = 0
foreach ($side in 'L','R') {
    if ($LeftOnly -and $side -eq 'R') { continue }
    $address = if ($side -eq 'L') { $Left } else { $Right }
    $client = [Net.Sockets.TcpClient]::new()
    try {
        $request = $client.BeginConnect([Net.IPAddress]::Parse($address), $Port, $null, $null)
        if (!$request.AsyncWaitHandle.WaitOne(1200)) { throw 'connect timeout' }
        $client.EndConnect($request)
        $client.ReceiveTimeout = 250
        $stream = $client.GetStream()
        $bytes = [Text.Encoding]::ASCII.GetBytes("I" + [char]10 + "H" + [char]10)
        $stream.Write($bytes, 0, $bytes.Length)
        $reader = [IO.StreamReader]::new($stream, [Text.Encoding]::ASCII)
        $id = ''; $status = ''
        for ($n=0; $n -lt 5 -and (!$id -or !$status); $n++) {
            $line = $reader.ReadLine()
            if ($line -match '^I,([LR])$') { $id = $Matches[1] }
            if ($line -match '^S,') { $status = $line }
        }
        if ($side -ne $id) { throw "Expected $side, got '$id'." }
        if ($status -notmatch '^S,OFF,0,(0|6),-1,0,0$') { throw "Check driver or sensor: $status" }
        $state = if ($Matches[1] -eq '6') { 'OUTPUT LOCKED' } else { 'bench firmware, outputs currently off' }
        Write-Host "$address  $id  $status  $state"
    } catch {
        $errorsFound++
        Write-Warning "$address $side $($_.Exception.Message)"
    } finally { $client.Dispose() }
}
if ($errorsFound) { throw "$errorsFound board(s) need checking." }
