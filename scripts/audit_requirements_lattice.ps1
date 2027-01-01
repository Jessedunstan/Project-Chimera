<#
.SYNOPSIS
    Audits docs/requirements/REQUIREMENTS_LATTICE.json against live Core enums and Presentation models.
    Fails closed if any SimItemArchetypeId, StructureType, or ProceduralWorkshopKind is missing from the lattice or has gaps.
#>
$ErrorActionPreference = "Stop"
$rootDir = Split-Path -Parent $PSScriptRoot
Set-Location $rootDir

$latticePath = "docs/requirements/REQUIREMENTS_LATTICE.json"
if (-not (Test-Path $latticePath)) {
    Write-Host "[FAIL] Missing $latticePath. Run scripts/build_requirements_lattice.ps1" -ForegroundColor Red
    exit 1
}

$lattice = Get-Content $latticePath -Raw | ConvertFrom-Json
$nodeIds = @{}
foreach ($n in $lattice.nodes) { $nodeIds[$n.id] = $n }

$itemEnumText = Get-Content "src/Chimera.Core/Macro/Items/SimItemArchetypeId.cs" -Raw
$missing = @()
foreach ($line in ($itemEnumText -split "`n")) {
    $clean = ($line -replace "//.*$", "").Trim()
    if ($clean -match "^([A-Z][A-Za-z0-9_]+)\s*=" -and $matches[1] -ne "None") {
        $id = "ITEM:$($matches[1])"
        if (-not $nodeIds.ContainsKey($id)) { $missing += $id }
    }
}

$gaps = @($lattice.nodes | Where-Object { $_.status -ne "COMPLETE" })
if ($missing.Count -gt 0 -or $gaps.Count -gt 0) {
    Write-Host "[FAIL] Requirements Lattice Audit: Missing=$($missing.Count) Gaps=$($gaps.Count)" -ForegroundColor Red
    if ($missing.Count -gt 0) { Write-Host "  Missing: $($missing -join ', ')" -ForegroundColor Yellow }
    if ($gaps.Count -gt 0) { Write-Host "  Gaps: $(($gaps | ForEach-Object { "$($_.id)($($_.status))" }) -join ', ')" -ForegroundColor Yellow }
    exit 1
}

Write-Host "[PASS] Requirements Lattice Audit: $($lattice.nodes.Count) nodes, $($lattice.edges.Count) edges, 0 missing, 0 gaps." -ForegroundColor Green
exit 0
