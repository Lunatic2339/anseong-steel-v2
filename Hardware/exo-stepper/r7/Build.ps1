# Arduino-ESP32 3.x. Builds only. Never opens a board or changes a network.
[CmdletBinding()]
param(
    [ValidateSet(-1,0,1)][int]$LeftWind = 0,
    [ValidateSet(-1,0,1)][int]$RightWind = 0,
    [ValidateSet('both','left','right')][string]$Side = 'both',
    [switch]$LeftOnly
)
$ErrorActionPreference = 'Stop'
if ($LeftOnly) {
    if ($RightWind -ne 0 -or ($PSBoundParameters.ContainsKey('Side') -and $Side -ne 'left')) {
        throw 'Standalone left demo cannot build the right board.'
    }
    $Side = 'left'
}
$local = Join-Path $PSScriptRoot 'private'
New-Item -ItemType Directory -Path $local -Force | Out-Null
$keys = Join-Path $local 'access.json'
function New-R7Secret {
    $bytes = New-Object byte[] 20
    $rng = [Security.Cryptography.RandomNumberGenerator]::Create()
    try { $rng.GetBytes($bytes) } finally { $rng.Dispose() }
    return [BitConverter]::ToString($bytes).Replace('-','')
}
if (!(Test-Path -LiteralPath $keys)) {
    [ordered]@{ssid='N17-ARMS'; wifi=New-R7Secret; left=New-R7Secret; right=New-R7Secret} |
        ConvertTo-Json | Set-Content -LiteralPath $keys -Encoding ascii
}
$cred = Get-Content -LiteralPath $keys -Raw | ConvertFrom-Json
foreach ($key in @('wifi','left','right')) {
    if ($cred.$key -notmatch '^[A-Za-z0-9]{16,63}$') { throw "Check $key in $keys" }
}
if ($cred.ssid -notmatch '^[A-Za-z0-9_-]{1,32}$') { throw "Check ssid in $keys" }
@"
#pragma once
#define R7_SSID "$($cred.ssid)"
#define R7_WIFI "$($cred.wifi)"
#if R7_RIGHT
#define R7_OTA "$($cred.right)"
#define R7_WIND ($RightWind)
#else
#define R7_OTA "$($cred.left)"
#define R7_WIND ($LeftWind)
#endif
"@ | Set-Content -Encoding ascii -LiteralPath (Join-Path $PSScriptRoot 'libraries/R7/src/Local.h')
foreach ($arm in @('left','right')) {
    if ($Side -ne 'both' -and $arm -ne $Side) { continue }
    $wind = if ($arm -eq 'right') { $RightWind } else { $LeftWind }
    $mode = if ($wind -eq 0) { 'locked' } else { "bench_$wind" }
    $target = if ($LeftOnly) { 'left_demo' } else { $arm }
    $out = Join-Path $local "$target-$mode"
    Write-Host "R7 $target $mode -> $out"
    & arduino-cli compile --fqbn esp32:esp32:esp32 --libraries (Join-Path $PSScriptRoot 'libraries') --output-dir $out (Join-Path $PSScriptRoot "r7_$target")
    if ($LASTEXITCODE) { throw "R7 $arm compile failed ($LASTEXITCODE)" }
}
