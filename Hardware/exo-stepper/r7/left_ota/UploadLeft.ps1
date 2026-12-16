[CmdletBinding(SupportsShouldProcess)]
param([string]$OutDir='D:\AnseongBuilds\R7-Left-OTA',
      [string]$Python="$env:LOCALAPPDATA\Python\pythoncore-3.14-64\python.exe",
      [string]$WifiInterface='Wi-Fi 2',[string]$Address)
& "$PSScriptRoot\..\station_ota\Upload.ps1" -Hand Left @PSBoundParameters
