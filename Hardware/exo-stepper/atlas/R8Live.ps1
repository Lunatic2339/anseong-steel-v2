#requires -Version 5.1
# Desktop-only companion. No serial ports, OTA access or motor commands.
param([int]$GameId=0, [switch]$CheckFailed)
$ErrorActionPreference='Stop'
$reader=Join-Path $PSScriptRoot 'ReadSensor.ps1'
if(!(Test-Path -LiteralPath $reader)){$reader=Join-Path $PSScriptRoot '../r7/station_ota/ReadSensor.ps1'}
Add-Type -AssemblyName System.Windows.Forms,System.Drawing
$source=[IO.File]::ReadAllText((Join-Path $PSScriptRoot 'R8View.cs'))
Add-Type -TypeDefinition $source -ReferencedAssemblies System.Windows.Forms,System.Drawing,System.Core
[System.Windows.Forms.Application]::EnableVisualStyles()
$window=[AtlasR8.MonitorWindow]::new($PSScriptRoot,$GameId,$CheckFailed.IsPresent)
$jobs=@()
$poll={
    param($window,$index,$reader)
    $ErrorActionPreference='Stop'
    $side=@('Left','Right')[$index]
    $mode=$window.Mode
    while(!$mode.Stop){
        if($mode.Game){Start-Sleep -Milliseconds 150;continue}
        try {
            & $reader -Hand $side -Count 180 -IntervalMs 120 -LiveControl $mode -WarningAction Stop |
                ForEach-Object {
                    $bench=$_.Version -in '8.0G','8.1G','8.2G' -and $_.Lock -eq 'BENCH'
                    $state=if($_.PWM -ne 0 -and !$bench){'OutputActive'}
                        elseif($bench -and $_.Model -eq 'FAULT'){'SensorFault'}
                        elseif(!$bench -and ($_.Version -ne '8.0L' -or $_.Lock -ne 'LOCKED')){'R8 잠금 확인 필요'}
                        elseif($_.ReportAgeMs -gt 180){'Stale'}
                        elseif($_.Ack -ne 0 -or $_.Magnet -ne 'MAG_OK' -or ($_.Status -band 56) -ne 32 -or
                               $_.Raw -lt 0 -or $_.Raw -gt 4095){'SensorFault'}
                        else{'OK'}
                    $window.Submit($index,$state,$_.Raw,$_.Ticks,$_.RSSI,$_.PWM,$_.ReportAgeMs,$_.Model,$_.PreviewPct,$_.Boot,$bench)
                }
        } catch {
            $reason=switch -Regex ($_.Exception.Message) {
                'identity' {'보드 확인 실패'; break}
                'route|Wi-Fi|InterfaceAlias' {'Wi-Fi 확인 필요'; break}
                'signature|delayed|format|size' {'Invalid'; break}
                'reply' {'Timeout'; break}
                default {'조회 실패'}
            }
            $window.Submit($index,$reason,0,0,0,0,0,'','','')
            Start-Sleep -Milliseconds 850
        }
    }
}
try {
    foreach($i in 0,1){
        $ps=[PowerShell]::Create()
        $jobs+=$ps
        [void]$ps.AddScript($poll.ToString()).AddArgument($window).AddArgument($i).AddArgument($reader)
        [void]$ps.BeginInvoke()
    }
    [System.Windows.Forms.Application]::Run($window)
} finally {
    $window.Mode.Stop=$true
    foreach($ps in $jobs){$ps.Stop();$ps.Dispose()}
    $window.Dispose()
}
