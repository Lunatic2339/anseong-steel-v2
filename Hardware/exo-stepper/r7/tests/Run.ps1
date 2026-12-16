# Run both dual and standalone-left tests against independent C++ spool simulators.
$ErrorActionPreference = 'Stop'
& "$PSScriptRoot/Compile.bat"
if ($LASTEXITCODE) { throw 'C++ tests failed' }
$private = (Resolve-Path "$PSScriptRoot/../private").Path
$old = @($env:UNITY_WHO, $env:R7_TEST_L, $env:R7_TEST_R, $env:R7_TEST_DEMO)
$servers = @()
Push-Location (Join-Path $PSScriptRoot '../../../../Game')
try {
    foreach ($side in 'L','R','DEMO') {
        $listener = [Net.Sockets.TcpListener]::new([Net.IPAddress]::Loopback, 0)
        $listener.Start()
        $port = $listener.LocalEndpoint.Port
        $listener.Stop()
        Set-Item -LiteralPath "Env:R7_TEST_$side" -Value $port
        $arm = if ($side -eq 'DEMO') { 'L' } else { $side }
        $servers += Start-Process -WindowStyle Hidden -PassThru -FilePath "$private/Sim.exe" -ArgumentList $arm,$port -RedirectStandardOutput "$private/trace-$side.txt"
    }
    $env:UNITY_WHO = 'player-cockpit-R7'
    & 'C:/Program Files/Git/bin/bash.exe' ../Tools/unity-turn.sh -batchmode -projectPath . -runTests -testPlatform EditMode -testResults Logs/R7-native.xml -logFile Logs/R7-native.log
    if ($LASTEXITCODE) { throw 'Unity failed. See Game/Logs/R7-native.log and R7-native.xml' }
    foreach ($server in $servers) {
        if (!$server.WaitForExit(3000) -or $server.ExitCode -ne 0) { throw 'Simulator did not finish' }
    }
    foreach ($side in 'L','R','DEMO') {
        $lines = Get-Content -LiteralPath "$private/trace-$side.txt"
        foreach ($command in 'C,1,630','C,2,350','A,1','L,350,0','R,255,120','R,255,300','X') {
            if ($lines -notcontains $command) { throw "$side did not receive $command" }
        }
    }
    $impulses = (Get-Content -LiteralPath "$private/trace-DEMO.txt" | Where-Object { $_ -like 'R,*' }) -join ' '
    if ($impulses -ne 'R,255,300 R,255,150 R,255,120 R,255,500 R,255,300') { throw "Unexpected left-only impacts: $impulses" }
    Write-Output 'PASS: dual and standalone left firmware. Exactly five left demo impacts and no mirrored right hit.'
} finally {
    foreach ($server in $servers) { if (!$server.HasExited) { $server.Kill() }; $server.Dispose() }
    $env:UNITY_WHO, $env:R7_TEST_L, $env:R7_TEST_R, $env:R7_TEST_DEMO = $old
    Pop-Location
}
