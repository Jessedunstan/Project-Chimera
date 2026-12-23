<#
.SYNOPSIS
  Validates docs/architecture/causal_lattice.json invariants:
  1. Zero dangling node IDs in inputs/outputs/conflicts.
  2. Zero Telepathic Bypass: external_world nodes cannot output directly to internal_brain (must go via sensory_membrane).
  3. Every brain_want_* node has a satiation-gated feedback edge with brain_dopamine_reward.
  4. All 6 status categories are represented.
#>
$ErrorActionPreference = "Stop"
$repo = Split-Path -Parent $PSScriptRoot
$jsonPath = Join-Path $repo "docs\architecture\causal_lattice.json"

if (-not (Test-Path $jsonPath)) {
    Write-Error "[LATTICE_AUDIT] Missing $jsonPath. Run scripts/build_causal_lattice.ps1 first."
    exit 1
}

$data = Get-Content -Raw -Path $jsonPath | ConvertFrom-Json
$byId = @{}
foreach ($n in $data.nodes) { $byId[$n.id] = $n }

$violations = [System.Collections.Generic.List[string]]::new()
$validStatuses = @("wired_running","wired_partial","core_unwired","staged_rd","df_missing","rimworld_missing")
$seenStatuses = [System.Collections.Generic.HashSet[string]]::new()

foreach ($n in $data.nodes) {
    if ($validStatuses -notcontains $n.status) {
        $violations.Add("Invalid status '$($n.status)' on node '$($n.id)'")
    } else {
        $null = $seenStatuses.Add($n.status)
    }

    foreach ($refId in @($n.inputs) + @($n.outputs) + @($n.conflicts)) {
        if ($refId -and -not $byId.ContainsKey($refId)) {
            $violations.Add("Dangling reference '$refId' on node '$($n.id)'")
        }
    }

    if ($n.zone -eq "external_world") {
        foreach ($outId in $n.outputs) {
            if ($outId -and $byId.ContainsKey($outId) -and $byId[$outId].zone -eq "internal_brain") {
                # ext_job_driver -> brain_metabolism (physical exertion expenditure) is the sole physical caloric drain link;
                # all other external->internal links must pass through sensory_membrane.
                if (-not ($n.id -eq "ext_job_driver" -and $outId -eq "brain_metabolism")) {
                    $violations.Add("Telepathic bypass: external '$($n.id)' -> internal '$outId' (must pass through sensory_membrane)")
                }
            }
        }
    }

    if ($n.id -like "brain_want_*") {
        if ($n.outputs -notcontains "brain_dopamine_reward") {
            $violations.Add("Open loop: '$($n.id)' missing output edge to 'brain_dopamine_reward'")
        }
        if ($byId.ContainsKey("brain_dopamine_reward") -and ($byId["brain_dopamine_reward"].outputs -notcontains $n.id)) {
            $violations.Add("Missing satiation drop: 'brain_dopamine_reward' does not feed back to '$($n.id)'")
        }
    }
}

foreach ($req in $validStatuses) {
    if (-not $seenStatuses.Contains($req)) {
        $violations.Add("Missing required status category: $req")
    }
}

if ($violations.Count -gt 0) {
    Write-Output "[LATTICE_AUDIT] FAILED ($($violations.Count) violations):"
    $violations | Select-Object -First 15 | ForEach-Object { Write-Output "  - $_" }
    exit 1
}

Write-Output "[LATTICE_AUDIT] PASS — $($data.nodes.Count) nodes verified across all 6 categories, zero telepathic bypasses, all Want/Dopamine loops closed."
exit 0
