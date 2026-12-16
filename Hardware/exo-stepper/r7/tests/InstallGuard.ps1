# Place next to guard_bench and bin in the Windows package. Never guesses a port.
param([ValidatePattern('^COM[1-9][0-9]{0,2}$')][string]$Port,
      [ValidateSet('Right','Left')][string]$Hand)
$ErrorActionPreference='Stop'
if (!$Port) {
    & arduino-cli board list
    Write-Host 'No flash attempted. Disconnect motor power, VIN and external USB power. Specify -Hand Right or Left and -Port COMnumber with only the target board on PC USB.'
    return
}
if (!$Hand -or (Split-Path -Leaf $PSScriptRoot) -ne $Hand) {throw 'Choose the matching ESP32/Right or ESP32/Left folder and specify -Hand.'}
$device = Get-PnpDevice -PresentOnly -Class Ports | Where-Object {
    $_.InstanceId -like 'USB\*' -and $_.FriendlyName -match ("\(" + $Port + "\)")
}
if (!$device) { throw 'The selected port is not a connected USB serial port.' }
$sketch = Join-Path $PSScriptRoot 'guard_bench'
$bin = Join-Path $PSScriptRoot 'bin'
if (!(Test-Path -LiteralPath "$bin/guard_bench.ino.bin")) { throw 'Use the complete R7-Guard-USB package.' }
$source=Get-Content -LiteralPath "$sketch/guard_bench.ino" -First 2
if ($source[0] -ne '#define R7_CHECK_STATION 1' -or (($source[1] -eq '#define R7_CHECK_RIGHT 1') -ne ($Hand -eq 'Right'))) {throw 'Unexpected firmware profile.'}
$expected=((Get-Content -LiteralPath "$PSScriptRoot/SHA256.txt" -Raw) -split ' ')[0]
if ((Get-FileHash -LiteralPath "$bin/guard_bench.ino.bin").Hash -ne $expected) {throw 'Firmware digest mismatch.'}
Write-Host "Replacing $Hand ESP32 program on $Port. Motor supplies and external VIN must be disconnected."
& arduino-cli upload --verify --fqbn esp32:esp32:esp32 --port $Port --input-dir $bin $sketch
if ($LASTEXITCODE) { throw "Upload failed ($LASTEXITCODE)" }
Write-Host 'Guard bench firmware flashed. Leave the motor supply off for the first USB connection check.'
