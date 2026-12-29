#requires -Version 5.1
<#
 Project Chimera - Fantasy Theme Gate (owner demand 2026-12-29).
 Fails (exit 1) if sci-fi / real-world-tech vocabulary appears on the PLAYER-FACING surface:
   - docs/architecture/BRANCH_ROADMAP_BOARD.json (id, branchName, lanePaths, title, milestones)
   - HANDOFF_STATE.md
   - docs/*.md and wiki/**/*.md (excluding FANTASY_OWNER_QUESTIONS.md, FANTASY_NAME_MAP.json, FANTASY_THEME_EXCEPTIONS.md, docs/archive/)
   - docs/architecture/causal_lattice.json
   - slash-command verbs across MainWorld*.cs (excluding owner-question deferred verbs)
   - file names, public type/enum names, and enum members under src/Chimera.Core/**/*.cs and src/Chimera.Presentation.Godot/Scripts/**/*.cs
   - player-facing Label3D / HUD / chat strings and Get*DebugLine() / Build*DebugOverlayLine() methods under src/Chimera.Presentation.Godot/Scripts/**/*.cs
 Exceptions: docs/FANTASY_THEME_EXCEPTIONS.md (owner-approved only, one term per line starting with '- ').
#>
param([switch]$Quiet, [switch]$All)
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
Set-Location $root

# Stems that are lab/sci-fi vocabulary. Matched case-insensitively against names/titles/commands/player-facing strings.
$banned = @(
 'electrohydrodynamic','ion\s?thruster','ionthruster','corona','thermogalvanic','magnetorheolog','magnetostrict',
 'superfluid','cryogenic','piezo','thermoacoustic','triboelectric','tribo\b','magnetocaloric','peltier','thermoelectric',
 'caloritronic','superconduct','electrostatic','precipitator','spin\s?valve','plasma','laser','reactor','nanotech',
 'cyber','satellite','orbital','drone','semiconductor','transistor','capacitor','magnetohydrodynamic','mhd',
 'flux\s?levitation','maglev','monorail','turbine','(?:(?-i:Sonar|SONAR)|\bsonar)','telegraph','hvac','bionic','seismic\s?grid',
 'beacon\s?relay','fountain\s?pressure','landau','butler','soret','seebeck','townsend','bingham','arrhenius','\batom\b','voltage','\bvolt',
 'bio[- ]?scanner','malachor','hologram','holographic','monomolecular','atomsmash','toe field','ghz','khz',
 'luciferin','terfenol','galfenol','brayton','ericsson','stirling','meissner','pulsetube','carbonyl',
 'cobaltferrite','ferriferrocyanide','ironchloride','cryolock'
)
$exceptions = @()
$exFile = Join-Path $root 'docs/FANTASY_THEME_EXCEPTIONS.md'
if (Test-Path $exFile) {
  $exceptions = Get-Content $exFile | Where-Object { $_ -match '^- ' } | ForEach-Object { $_.Substring(2).Trim().ToLowerInvariant() }
}
$rx = '(?i)(' + (($banned) -join '|') + ')'
$violations = New-Object System.Collections.Generic.List[string]

function Test-Text([string]$where, [string]$text) {
  if ([string]::IsNullOrEmpty($text)) { return }
  foreach ($m in [regex]::Matches($text, $rx)) {
    $term = $m.Value.ToLowerInvariant()
    if ($exceptions -contains $term) { continue }
    $violations.Add("$where :: '$($m.Value)'")
  }
}

# 1. Roadmap board: ids, branchNames, lanePaths, titles, milestones (all entries, no dead skip)
$board = Join-Path $root 'docs/architecture/BRANCH_ROADMAP_BOARD.json'
if (Test-Path $board) {
  $json = Get-Content $board -Raw | ConvertFrom-Json
  foreach ($b in $json.branches) {
    Test-Text "BOARD[$($b.id)].id" ([string]$b.id)
    Test-Text "BOARD[$($b.id)].branchName" ([string]$b.branchName)
    foreach ($lp in $b.lanePaths) { Test-Text "BOARD[$($b.id)].lanePath" ([string]$lp) }
    Test-Text "BOARD[$($b.id)].title" ([string]$b.title)
    foreach ($ms in $b.milestones) { Test-Text "BOARD[$($b.id)].milestone" ([string]$ms) }
  }
}

# 2. Handoff
$ho = Join-Path $root 'HANDOFF_STATE.md'
if (Test-Path $ho) { Test-Text 'HANDOFF_STATE.md' (Get-Content $ho -Raw) }

# 3. Docs & Wiki markdown (excluding FANTASY_OWNER_QUESTIONS.md, FANTASY_NAME_MAP.json, FANTASY_THEME_EXCEPTIONS.md, docs/archive/)
$docFiles = @()
$docFiles += Get-ChildItem (Join-Path $root 'docs') -Filter *.md -File -ErrorAction SilentlyContinue |
  Where-Object { $_.Name -notin @('FANTASY_OWNER_QUESTIONS.md', 'FANTASY_THEME_EXCEPTIONS.md') }
$wikiDir = Join-Path $root 'wiki'
if (Test-Path $wikiDir) {
  $docFiles += Get-ChildItem $wikiDir -Recurse -Filter *.md -File -ErrorAction SilentlyContinue
}
foreach ($df in $docFiles) {
  $rel = $df.FullName.Substring($root.Length + 1).Replace('\', '/')
  if ($rel -like 'docs/archive/*') { continue }
  Test-Text "DOC $rel" (Get-Content $df.FullName -Raw)
}

# 3b. Causal lattice JSON
$latticeFile = Join-Path $root 'docs/architecture/causal_lattice.json'
if (Test-Path $latticeFile) { Test-Text 'docs/architecture/causal_lattice.json' (Get-Content $latticeFile -Raw) }

# 4. Slash command verbs across all MainWorld*.cs (excluding deferred owner-question verbs)
$deferredVerbs = @('/simbot','/simbot-chaos','/follow_bot','/follow-bot','/follow_simbot','/follow-simbot','/followsimbot','/multiverse','/gatesync')
$cmdFiles = Get-ChildItem (Join-Path $root 'src/Chimera.Presentation.Godot/Scripts/World') -Filter 'MainWorld*.cs' -ErrorAction SilentlyContinue
foreach ($cf in $cmdFiles) {
  foreach ($line in (Get-Content $cf.FullName)) {
    foreach ($m in [regex]::Matches($line, '(?:verb\s*==|case)\s*"(/[a-z0-9_-]+)"')) {
      $v = $m.Groups[1].Value
      if ($deferredVerbs -contains $v.ToLowerInvariant()) { continue }
      Test-Text "CMD $($cf.Name)" $v
    }
  }
}

# 5. Core + Presentation C# files: file names, public type/enum names, enum members, and player-facing Label3D/HUD/chat strings
$csFiles = @()
$csFiles += Get-ChildItem (Join-Path $root 'src/Chimera.Core') -Recurse -Filter *.cs -File -ErrorAction SilentlyContinue
$csFiles += Get-ChildItem (Join-Path $root 'src/Chimera.Presentation.Godot/Scripts') -Recurse -Filter *.cs -File -ErrorAction SilentlyContinue

$uiTriggers = 'Label3D|\.Text\b|AddLogMessage|TriggerAlertBanner|HotbarItem|ItemDefinition|ScenarioInfo|CommandEntry|DebugLine|StatusText|hudLabel|commandChat'
foreach ($f in $csFiles) {
  $rel = $f.FullName.Substring($root.Length + 1).Replace('\', '/')
  Test-Text "FILE $rel" $f.BaseName

  $isPresentation = $rel -like 'src/Chimera.Presentation.Godot/Scripts/*'
  $isUiCatalog = $rel -match '/Scripts/UI/|MicroVoxelItemCatalog\.cs$'
  $inEnum = $false
  $enumBraceDepth = 0
  $inDebugMethod = $false
  $debugMethodStarted = $false
  $debugMethodBraceDepth = 0
  $inPlayerStringStmt = $false
  $stmtInterpolated = $false

  $lines = Get-Content $f.FullName
  for ($li = 0; $li -lt $lines.Count; $li++) {
    $line = $lines[$li]
    $trimmed = $line.Trim()
    if ($trimmed.StartsWith('//')) { continue }

    $t = [regex]::Match($line, '^\s*public\s+(?:sealed\s+|static\s+|partial\s+|readonly\s+)*(?:class|struct|enum|record)\s+([A-Za-z0-9_]+)')
    if ($t.Success) {
      Test-Text "TYPE in $rel" $t.Groups[1].Value
      if ($line -match '\benum\b') {
        $inEnum = $true
        $enumBraceDepth = 0
      }
    }

    if ($inEnum) {
      $opens = ([regex]::Matches($line, '\{')).Count
      $closes = ([regex]::Matches($line, '\}')).Count
      $enumBraceDepth += ($opens - $closes)
      if ($enumBraceDepth -gt 0) {
        $em = [regex]::Match($trimmed, '^([A-Za-z_][A-Za-z0-9_]*)\s*(?:=|,|$)')
        if ($em.Success -and $em.Groups[1].Value -notin @('public','private','internal','enum')) {
          Test-Text "ENUM_MEMBER in $rel" $em.Groups[1].Value
        }
      } elseif ($closes -gt 0) {
        $inEnum = $false
      }
    }

    if ($isPresentation) {
      if (-not $inDebugMethod -and $line -match '\b(?:Get[A-Za-z0-9_]*DebugLine|Build[A-Za-z0-9_]*DebugOverlayLine)\s*\(') {
        $inDebugMethod = $true
        $debugMethodStarted = $false
        $debugMethodBraceDepth = 0
      }
      if ($inDebugMethod) {
        $dOpens = ([regex]::Matches($line, '\{')).Count
        $dCloses = ([regex]::Matches($line, '\}')).Count
        if ($dOpens -gt 0) { $debugMethodStarted = $true }
        $debugMethodBraceDepth += ($dOpens - $dCloses)
      }

      if ($line -match $uiTriggers) {
        $inPlayerStringStmt = $true
      }
      if ($inPlayerStringStmt -or $inDebugMethod -or $isUiCatalog) {
        $lineForStrings = [regex]::Replace($line, '\bName\s*=\s*\$?"[^"\\]*(?:\\.[^"\\]*)*"', '')
        if ($lineForStrings -match '\$"') { $stmtInterpolated = $true }
        foreach ($sm in [regex]::Matches($lineForStrings, '"([^"\\]*(?:\\.[^"\\]*)*)"')) {
          $strVal = $sm.Groups[1].Value
          if ($stmtInterpolated) {
            # Strip C# interpolation expressions { ... } so internal symbol names do not trigger UI string checks
            $strVal = [regex]::Replace($strVal, '\{[^{}]+\}', '')
          }
          Test-Text "UI_STR ${rel}:$($li + 1)" $strVal
        }
      }
      if ($trimmed.EndsWith(';')) {
        $inPlayerStringStmt = $false
        $stmtInterpolated = $false
      }
      if ($inDebugMethod -and $debugMethodStarted -and $debugMethodBraceDepth -le 0) {
        $inDebugMethod = $false
        $debugMethodStarted = $false
        $debugMethodBraceDepth = 0
      }
    }
  }
}

$uniq = $violations | Sort-Object -Unique
Write-Host "================================================================="
Write-Host " Project Chimera - Fantasy Theme Gate (this is a FANTASY realm)"
Write-Host "================================================================="
if ($uniq.Count -gt 0) {
  if (-not $Quiet) {
    $toPrint = if ($All) { $uniq } else { $uniq | Select-Object -First 80 }
    $toPrint | ForEach-Object { Write-Host "  [SCI-FI] $_" }
  }
  Write-Host "[FAIL] $($uniq.Count) sci-fi/real-world-tech names on the player-facing surface. Reskin to fantasy or ASK THE OWNER."
  exit 1
}
Write-Host "[PASS] Zero sci-fi vocabulary on the player-facing surface."
exit 0
