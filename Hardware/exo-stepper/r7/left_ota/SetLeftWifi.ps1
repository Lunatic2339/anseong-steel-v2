param([string]$Port='COM14',[Parameter(Mandatory=$true)][string]$Ssid,
      [Security.SecureString]$WifiKey,[string]$OutDir='D:\AnseongBuilds\R7-Left-OTA')
& "$PSScriptRoot\..\station_ota\SetWifi.ps1" -Hand Left -Port $Port -Ssid $Ssid -WifiKey $WifiKey -OutDir $OutDir
