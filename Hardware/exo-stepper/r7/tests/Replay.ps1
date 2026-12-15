# Offline replay of an unmodified, record-only Windows auto-play CSV.
param([string]$Csv = "$PSScriptRoot/../../../../Game/Logs/R7-play.csv")
$ErrorActionPreference = 'Stop'
$events = Import-Csv -LiteralPath $Csv -Encoding UTF8
$rows = foreach ($event in $events) {
    # Connection and status records are present if Player.py attached the two idle peers.
    if ($event.command -eq '' -or $event.command -match '^(I,|S,|X$)') { continue }
    if ($event.link -ne 'Off' -or $event.command -notmatch '^(R,255,[0-9]+|N)$') { throw 'Expected an offline battle trace' }
    $ms = [int][Math]::Round([double]::Parse($event.time_s, [Globalization.CultureInfo]::InvariantCulture) * 1000)
    "$ms $($event.arm) $($event.command)"
}
$rows | & "$PSScriptRoot/../private/Sim.exe" --replay
if ($LASTEXITCODE) { throw "Replay failed ($LASTEXITCODE)" }
