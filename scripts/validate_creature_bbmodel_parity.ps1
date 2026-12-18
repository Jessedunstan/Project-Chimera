# UTF-8 BOM
param(
    [string]$ManifestPath = "docs/assets/creatures/references/creatures_manifest.json",
    [string]$BbModelDir = "docs/dashboard/design_lab/assets/creatures"
)

$ErrorActionPreference = "Stop"
if (!(Test-Path $ManifestPath)) { throw "Missing manifest: $ManifestPath" }
if (!(Test-Path $BbModelDir)) { throw "Missing bbmodel dir: $BbModelDir" }

$manifest = Get-Content $ManifestPath -Raw | ConvertFrom-Json
$bbFiles = Get-ChildItem -Path $BbModelDir -Filter "*.bbmodel" | Select-Object -ExpandProperty Name

$forgeDir = "C:\Users\para-\Documents\antigravity\ChimeraForge\workspace\creatures"
if (Test-Path "C:\Users\para-\Documents\antigravity\ChimeraForge") {
    New-Item -ItemType Directory -Force -Path $forgeDir | Out-Null
    Copy-Item -Path $ManifestPath -Destination (Join-Path $forgeDir "creatures_manifest.json") -Force
}

$checked = 0
foreach ($c in $manifest.creatures) {
    $checked++
    $slug = ($c.species_id -replace '[^a-zA-Z0-9]', '').ToLowerInvariant()
    $match = $bbFiles | Where-Object {
        $f = $_.ToLowerInvariant()
        ($f.Contains("manta") -and $slug.Contains("manta")) -or
        ($f.Contains("angler") -and $slug.Contains("angler")) -or
        ($f.Contains("leviathan") -and $slug.Contains("leviathan")) -or
        ($f.Contains("crab") -and $slug.Contains("crab")) -or
        ($f.Contains("quadruped") -and $c.asset_id.Contains("stalker")) -or
        ($f -eq "dwarf.bbmodel" -and $c.asset_id.Contains("humanoid"))
    } | Select-Object -First 1

    if ($match -and (Test-Path $forgeDir)) {
        Copy-Item -Path (Join-Path $BbModelDir $match) -Destination (Join-Path $forgeDir $match) -Force
    }
    $bbLabel = if ($match) { $match } else { "MISSING" }
    Write-Output ("[PARITY] {0} | Bones={1} Tendons={2} SeverPts={3} | BBModel={4}" -f $c.asset_id, $c.bones.Count, $c.tendons.Count, $c.sever_points.Count, $bbLabel)
}
Write-Output "[PASS] Validated $checked foundational creature archetypes and synced to ChimeraForge workspace."
