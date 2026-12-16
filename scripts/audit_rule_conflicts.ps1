# audit_rule_conflicts.ps1 - fails when live rule files contradict each other or drift.
# Prevents "new rule written on top of old rule". Canon lives in scripts/rule_canon.json.
param([string]$Root = (Split-Path -Parent $PSScriptRoot))
$ErrorActionPreference = 'Stop'
$canon = Get-Content (Join-Path $Root 'scripts\rule_canon.json') -Raw -Encoding UTF8 | ConvertFrom-Json
$fails = New-Object System.Collections.Generic.List[string]
function Fail([string]$m) { $script:fails.Add($m) }

# Resolve live files
$live = New-Object System.Collections.Generic.List[string]
foreach ($f in $canon.live_files) { $fp = Join-Path $Root $f; if (Test-Path $fp) { $live.Add($fp) } else { Fail "C0 live file missing: $f" } }
foreach ($g in $canon.live_globs) { Get-ChildItem (Join-Path $Root $g) -ErrorAction SilentlyContinue | ForEach-Object { $live.Add($_.FullName) } }

# C1 always-loaded file size cap
$agents = Join-Path $Root 'AGENTS.md'
$kb = (Get-Item $agents).Length / 1KB
if ($kb -gt $canon.agents_md_max_kb) { Fail ("C1 AGENTS.md is {0:N1} KB, cap is {1} KB" -f $kb, $canon.agents_md_max_kb) }

# C2 swarm role count: roster rows, roster claim, AGENTS claim, swarm skill claim must all agree
$rosterText = Get-Content (Join-Path $Root 'docs\SWARM_ROSTER.md') -Raw -Encoding UTF8
$rows = ([regex]::Matches($rosterText, '(?m)^\| `[a-z0-9-]+` \|')).Count
$claims = @{}
$m = [regex]::Match($rosterText, '\*\*(\d+) swarm roles\*\*'); if ($m.Success) { $claims['SWARM_ROSTER claim'] = [int]$m.Groups[1].Value } else { Fail 'C2 SWARM_ROSTER.md has no "**N swarm roles**" claim' }
$m = [regex]::Match((Get-Content $agents -Raw -Encoding UTF8), 'all (\d+) roles'); if ($m.Success) { $claims['AGENTS.md claim'] = [int]$m.Groups[1].Value } else { Fail 'C2 AGENTS.md has no "all N roles" claim' }
$sp = Join-Path $Root '.agents\skills\chimera-swarm-protocol\SKILL.md'
if (Test-Path $sp) { $m = [regex]::Match((Get-Content $sp -Raw -Encoding UTF8), '(\d+)-role'); if ($m.Success) { $claims['swarm-protocol skill claim'] = [int]$m.Groups[1].Value } }
foreach ($k in $claims.Keys) { if ($claims[$k] -ne $rows) { Fail "C2 role count mismatch: $k = $($claims[$k]) but SWARM_ROSTER has $rows rows" } }

# C3 stale terms in live files (history lines allowed)
$allow = $canon.history_line_allow
foreach ($fp in $live) {
  $rel = $fp.Substring($Root.Length).TrimStart('\')
  $i = 0
  foreach ($line in (Get-Content $fp -Encoding UTF8)) {
    $i++
    if ($line -match $allow) { continue }
    foreach ($s in $canon.stale_terms) {
      if ($line.IndexOf($s.term, [StringComparison]::OrdinalIgnoreCase) -ge 0) { Fail "C3 stale term '$($s.term)' at ${rel}:$i - $($s.reason)" }
    }
  }
}

# C4 canonical chat names must appear verbatim in AGENTS.md and CHAT_ROSTER.md
$aText = Get-Content $agents -Raw -Encoding UTF8
$cText = Get-Content (Join-Path $Root 'docs\CHAT_ROSTER.md') -Raw -Encoding UTF8
foreach ($n in $canon.chat_names) {
  if ($aText.IndexOf($n) -lt 0) { Fail "C4 chat name '$n' missing from AGENTS.md" }
  if ($cText.IndexOf($n) -lt 0) { Fail "C4 chat name '$n' missing from docs/CHAT_ROSTER.md" }
}

# C5 skills: AGENTS.md directory <-> disk, and frontmatter name == folder
$sec = [regex]::Match($aText, '(?s)## 5\. Skill Directory.*?(?=\r?\n## \d|\z)').Value
$listed = [regex]::Matches($sec, '`(chimera-[a-z-]+)`') | ForEach-Object { $_.Groups[1].Value } | Sort-Object -Unique
$onDisk = Get-ChildItem (Join-Path $Root '.agents\skills') -Directory | ForEach-Object { $_.Name } | Sort-Object
foreach ($s in $listed) { if ($onDisk -notcontains $s) { Fail "C5 AGENTS.md lists skill '$s' but no folder exists (ghost)" } }
foreach ($s in $onDisk) { if ($listed -notcontains $s) { Fail "C5 skill folder '$s' exists but is not in AGENTS.md section 5 (orphan)" } }
foreach ($s in $onDisk) {
  $f = Join-Path $Root ".agents\skills\$s\SKILL.md"
  if (-not (Test-Path $f)) { Fail "C5 skill '$s' has no SKILL.md"; continue }
  $nm = [regex]::Match((Get-Content $f -Raw -Encoding UTF8), '(?m)^name:\s*(\S+)')
  if (-not $nm.Success -or $nm.Groups[1].Value -ne $s) { Fail "C5 skill folder '$s' frontmatter name mismatch" }
}

if ($fails.Count -gt 0) {
  Write-Host "RULE-CONFLICT AUDIT: FAIL ($($fails.Count))" -ForegroundColor Red
  $fails | ForEach-Object { Write-Host "  $_" -ForegroundColor Red }
  Write-Host "Fix by SUPERSEDING the old text in place (edit/delete it), not by adding a new rule on top." -ForegroundColor Yellow
  exit 1
}
Write-Host ("RULE-CONFLICT AUDIT: PASS (AGENTS.md {0:N1} KB, {1} roles, {2} skills, {3} live files)" -f $kb, $rows, $onDisk.Count, $live.Count) -ForegroundColor Green
exit 0
