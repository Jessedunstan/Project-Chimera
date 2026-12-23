<#
.SYNOPSIS
  Validates docs/architecture/BRANCH_ROADMAP_BOARD.json:
  1. At least 2 branches are OPEN_FOR_SHAUN so Shaun always has big parallel work.
  2. Zero dangling prerequisite/unlock branch IDs.
  3. Zero lanePaths overlap between OPEN_FOR_SHAUN and IN_PROGRESS_LOCAL branches.
#>
$ErrorActionPreference = "Stop"
$repo = Split-Path -Parent $PSScriptRoot
$boardPath = Join-Path $repo "docs\architecture\BRANCH_ROADMAP_BOARD.json"

if (-not (Test-Path $boardPath)) {
    Write-Error "[BRANCH_BOARD] Missing $boardPath"
    exit 1
}

$board = Get-Content -Raw -Path $boardPath | ConvertFrom-Json
$byId = @{}
foreach ($b in $board.branches) { $byId[$b.id] = $b }

$violations = [System.Collections.Generic.List[string]]::new()
$openForShaun = @($board.branches | Where-Object { $_.status -eq "OPEN_FOR_SHAUN" })
$localActive = @($board.branches | Where-Object { $_.status -eq "IN_PROGRESS_LOCAL" })

if ($openForShaun.Count -lt 2) {
    $violations.Add("Must keep at least 2 OPEN_FOR_SHAUN branches (found $($openForShaun.Count)).")
}

foreach ($b in $board.branches) {
    foreach ($refId in @($b.prerequisites) + @($b.unlocks)) {
        if ($refId -and -not $byId.ContainsKey($refId)) {
            $violations.Add("Dangling branch ref '$refId' on '$($b.id)'")
        }
    }
}

foreach ($s in $openForShaun) {
    foreach ($l in $localActive) {
        foreach ($sp in $s.lanePaths) {
            foreach ($lp in $l.lanePaths) {
                if ($sp -eq $lp) {
                    $violations.Add("Lane collision between OPEN_FOR_SHAUN '$($s.id)' and IN_PROGRESS_LOCAL '$($l.id)' on '$sp'")
                }
            }
        }
    }
}

if ($violations.Count -gt 0) {
    Write-Output "[BRANCH_BOARD] FAILED ($($violations.Count) violations):"
    $violations | ForEach-Object { Write-Output "  - $_" }
    exit 1
}

Write-Output "[BRANCH_BOARD] PASS — $($board.branches.Count) branches, $($openForShaun.Count) OPEN_FOR_SHAUN, zero lane collisions."
exit 0
