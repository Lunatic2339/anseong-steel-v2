# Run from the Windows package. This preview uses only a loopback socket.
$ErrorActionPreference='Stop'
$exe=Join-Path $PSScriptRoot 'R7-Guard.exe'
$sim=Join-Path $PSScriptRoot 'Verification/GuardRig.exe'
if (!(Test-Path -LiteralPath $exe) -or !(Test-Path -LiteralPath $sim)) { throw 'Extract the complete v5.3 package first.' }
$listener=[System.Net.Sockets.TcpListener]::new([Net.IPAddress]::Loopback,0)
$listener.Start()
try { $port=$listener.LocalEndpoint.Port } finally { $listener.Stop() }
if ($port -lt 1024 -or $port -gt 65535) { throw 'Invalid simulation port.' }
$rig=Start-Process -FilePath $sim -WindowStyle Hidden -ArgumentList "$port normal quarter" -PassThru
try {
    Start-Sleep -Milliseconds 300
    if ($rig.HasExited) { throw 'Could not start the simulated encoder.' }
    $app=Start-Process -FilePath $exe -WorkingDirectory $PSScriptRoot -WindowStyle Normal -ArgumentList "-guardRig $port" -PassThru -Wait
    if (!$rig.WaitForExit(4000) -or $app.ExitCode -ne 0 -or $rig.ExitCode -ne 0) { throw 'Preview stopped. See Logs.' }
} finally {
    if (!$rig.HasExited) { $rig.Kill() }
}
