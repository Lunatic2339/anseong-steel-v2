#requires -Version 7.0
# Both USB ports stay closed. Each response is authenticated by ReadSensor.ps1.
param([ValidateRange(1,180)][int]$Count=10,[string]$WifiInterface='Wi-Fi 2',
      [string]$LeftAddress,[string]$RightAddress)
$reader=Join-Path $PSScriptRoot 'ReadSensor.ps1'
'Left','Right' | ForEach-Object -ThrottleLimit 2 -Parallel {
    $hand=$_
    $address=if($hand -eq 'Left'){$using:LeftAddress}else{$using:RightAddress}
    $read=$using:reader
    & $read -Hand $hand -Count $using:Count -WifiInterface $using:WifiInterface -Address $address |
        Select-Object @{Name='Received';Expression={Get-Date -Format 'HH:mm:ss.fff'}},*
}
