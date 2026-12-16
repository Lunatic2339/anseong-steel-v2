# Place next to guard_bench and bin in the Windows package. Never guesses a port.
param([ValidatePattern('^COM[1-9][0-9]{0,2}$')][string]$Port)
$ErrorActionPreference='Stop'
if (!$Port) {
    & arduino-cli board list
    Write-Host 'No flash attempted. Disconnect both motor supplies and VIN. Use -Port COMnumber with only the left board on USB.'
    return
}
$device = Get-PnpDevice -PresentOnly -Class Ports | Where-Object {
    $_.InstanceId -like 'USB\*' -and $_.FriendlyName -match ("\(" + $Port + "\)")
}
if (!$device) { throw 'The selected port is not a connected USB serial port.' }
$sketch = Join-Path $PSScriptRoot 'guard_bench'
$bin = Join-Path $PSScriptRoot 'bin'
if (!(Test-Path -LiteralPath "$bin/guard_bench.ino.bin")) { throw 'Use the complete R7-Guard-USB package.' }
Write-Host 'This replaces the current left ESP32 program. Motor supplies and external VIN must be disconnected.'
& arduino-cli upload --verify --fqbn esp32:esp32:esp32 --port $Port --input-dir $bin $sketch
if ($LASTEXITCODE) { throw "Upload failed ($LASTEXITCODE)" }
Write-Host 'Guard bench firmware flashed. Leave the motor supply off for the first USB connection check.'
