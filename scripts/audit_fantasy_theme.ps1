#requires -Version 5.1
<#
 Project Chimera - Fantasy Theme Gate (owner demand 2026-12-29).
 Fails (exit 1) if sci-fi / real-world-tech vocabulary appears on the PLAYER-FACING surface:
   - docs/architecture/BRANCH_ROADMAP_BOARD.json (titles + milestones)
   - HANDOFF_STATE.md
   - slash-command verbs in MainWorld.Commands.cs
   - file names under src/Chimera.Core/Physics and Scripts/World/MainWorld.*.cs
   - public type/enum names declared in those files
 Exceptions: docs/FANTASY_THEME_EXCEPTIONS.md (owner-approved only, one term per line starting with '- ').
#>
param([switch]$Quiet)
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
Set-Location $root

# Stems that are lab/sci-fi vocabulary. Matched case-insensitively against names/titles/commands.
$banned = @(
 'electrohydrodynamic','ion\s?thruster','ionthruster','corona','thermogalvanic','magnetorheolog','magnetostrict',
 'superfluid','cryogenic','piezo','thermoacoustic','triboelectric','tribo\b','magnetocaloric','peltier','thermoelectric',
 'caloritronic','superconduct','electrostatic','precipitator','spin\s?valve','plasma','laser','reactor','nanotech',
 'cyber','satellite','orbital','drone','semiconductor','transistor','capacitor','magnetohydrodynamic','mhd',
 'flux\s?levitation','maglev','monorail','turbine','sonar','telegraph','hvac','bionic','seismic\s?grid',
 'beacon\s?relay','fountain\s?pressure','landau','butler','soret','seebeck','townsend','bingham','arrhenius','\batom\b','voltage','\bvolt'
)
$exceptions = @()
$exFile = Join-Path $root 'docs/FANTASY_THEME_EXCEPTIONS.md'
if (Test-Path $exFile) {
  $exceptions = Get-Content $exFile | Where-Object { $_ -match '^- ' } | ForEach-Object { $_.Substring(2).Trim().ToLowerInvariant() }
}
$rx = '(?i)(' + (($banned) -join '|') + ')'
$violations = New-Object System.Collections.Generic.List[string]

function Test-Text([string]$where, [string]$text) {
  foreach ($m in [regex]::Matches($text, $rx)) {
    $term = $m.Value.ToLowerInvariant()
    if ($exceptions -contains $term) { continue }
    $violations.Add("$where :: '$($m.Value)'")
  }
}

# 1. Roadmap board: titles + milestones + ids
$board = Join-Path $root 'docs/architecture/BRANCH_ROADMAP_BOARD.json'
if (Test-Path $board) {
  $json = Get-Content $board -Raw | ConvertFrom-Json
  foreach ($b in $json.branches) {
    if ($b.status -eq 'MERGED_ON_MAIN' -and $false) { continue }
    Test-Text "BOARD[$($b.id)].title" ([string]$b.title)
    foreach ($ms in $b.milestones) { Test-Text "BOARD[$($b.id)].milestone" ([string]$ms) }
  }
}

# 2. Handoff
$ho = Join-Path $root 'HANDOFF_STATE.md'
if (Test-Path $ho) { Test-Text 'HANDOFF_STATE.md' (Get-Content $ho -Raw) }

# 3. Slash command verbs
$cmd = Join-Path $root 'src/Chimera.Presentation.Godot/Scripts/World/MainWorld.Commands.cs'
if (Test-Path $cmd) {
  foreach ($line in (Get-Content $cmd)) {
    foreach ($m in [regex]::Matches($line, 'verb\s*==\s*"(/[a-z0-9_]+)"')) { Test-Text "CMD" $m.Groups[1].Value }
  }
}

# 4. File names + declared type names
$files = @()
$files += Get-ChildItem (Join-Path $root 'src/Chimera.Core/Physics') -Filter *.cs -ErrorAction SilentlyContinue
$files += Get-ChildItem (Join-Path $root 'src/Chimera.Presentation.Godot/Scripts/World') -Filter 'MainWorld.*.cs' -ErrorAction SilentlyContinue
foreach ($f in $files) {
  Test-Text "FILE $($f.Name)" $f.BaseName
  foreach ($line in (Get-Content $f.FullName)) {
    $t = [regex]::Match($line, '^\s*public\s+(?:sealed\s+|static\s+|partial\s+|readonly\s+)*(?:class|struct|enum|record)\s+([A-Za-z0-9_]+)')
    if ($t.Success) { Test-Text "TYPE in $($f.Name)" $t.Groups[1].Value }
  }
}

$uniq = $violations | Sort-Object -Unique
Write-Host "================================================================="
Write-Host " Project Chimera - Fantasy Theme Gate (this is a FANTASY realm)"
Write-Host "================================================================="
if ($uniq.Count -gt 0) {
  if (-not $Quiet) { $uniq | Select-Object -First 80 | ForEach-Object { Write-Host "  [SCI-FI] $_" } }
  Write-Host "[FAIL] $($uniq.Count) sci-fi/real-world-tech names on the player-facing surface. Reskin to fantasy or ASK THE OWNER."
  exit 1
}
Write-Host "[PASS] Zero sci-fi vocabulary on the player-facing surface."
exit 0
