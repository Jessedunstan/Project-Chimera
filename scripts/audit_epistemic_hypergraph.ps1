# scripts/audit_epistemic_hypergraph.ps1
# Project Chimera — Epistemic Neural Hypergraph Tension Auditor & Relational Cognition Engine
# Evaluates comparative multi-dimensional gap vectors (Syntactic, Sim, Visual, Control) across all subsystems
# Updates edge tension, Hebbian relational weights, and network equilibrium metrics.

[CmdletBinding()]
param(
    [switch]$Detailed,
    [switch]$NoSave
)

function Clamp-Value([double]$val, [double]$min, [double]$max) {
    if ($val -lt $min) { return $min }
    if ($val -gt $max) { return $max }
    return $val
}

$repoRoot = Split-Path -Parent $PSScriptRoot
$topologyPath = Join-Path $repoRoot "docs/NEURAL_HYPERGRAPH_TOPOLOGY.json"
$mainWorldPath = Join-Path $repoRoot "src/Chimera.Presentation.Godot/Scripts/World/MainWorld.cs"
$testDir = Join-Path $repoRoot "src/Chimera.Tests"
$stagingDir = Join-Path $repoRoot "src/Staging"

if (-not (Test-Path $topologyPath)) {
    Write-Error "Topology file not found: $topologyPath"
    exit 1
}

Write-Host "=========================================================================" -ForegroundColor Cyan
Write-Host " Project Chimera: Epistemic Neural Hypergraph Tension & Cognition Engine " -ForegroundColor Cyan
Write-Host " Scanning repository topology and evaluating comparative gap vectors     " -ForegroundColor Cyan
Write-Host "=========================================================================" -ForegroundColor Cyan

$jsonContent = [System.IO.File]::ReadAllText($topologyPath, [System.Text.Encoding]::UTF8)
$topology = $jsonContent | ConvertFrom-Json

$mainWorldContent = ""
if (Test-Path $mainWorldPath) {
    # MainWorld is a partial class in many files (MainWorld.cs, MainWorld.<Area>.cs): read all of them.
    $mainWorldContent = ((Get-ChildItem -Path (Split-Path $mainWorldPath) -Filter 'MainWorld*.cs' | Sort-Object Name | ForEach-Object { [System.IO.File]::ReadAllText($_.FullName) }) -join "`n")
}

$allTestsContent = ""
if (Test-Path $testDir) {
    $testFiles = Get-ChildItem -Path $testDir -Filter "*.cs" -Recurse
    foreach ($tf in $testFiles) {
        $allTestsContent += " " + $tf.Name + " " + [System.IO.File]::ReadAllText($tf.FullName, [System.Text.Encoding]::UTF8)
    }
}

# 1. Audit Nodes
$nodeLookup = @{}
$missingNodes = 0
foreach ($node in $topology.nodes) {
    $nodeLookup[$node.id] = $node
    $authPath = Join-Path $repoRoot $node.authorityFile
    $exists = Test-Path $authPath
    if (-not $exists) {
        Write-Host "  [WARN] Node '$($node.id)' authority file missing: $($node.authorityFile)" -ForegroundColor Yellow
        $missingNodes++
    }
}

Write-Host "Audited $($topology.nodes.Count) nodes ($missingNodes missing authority files)." -ForegroundColor Green

# 2. Evaluate Hyperedges and Dynamic Gap Vectors
$totalTension = 0.0
$highTensionCount = 0
$equilibriumCount = 0

foreach ($edge in $topology.hyperedges) {
    $hasStaging = $false
    $authorityTokens = @()
    
    foreach ($nodeId in $edge.nodes) {
        if ($nodeLookup.ContainsKey($nodeId)) {
            $node = $nodeLookup[$nodeId]
            $file = $node.authorityFile
            if ($file -match "^src/Staging/") {
                $hasStaging = $true
            }
            $baseName = [System.IO.Path]::GetFileNameWithoutExtension($file)
            $authorityTokens += $baseName
        }
    }

    # Evaluate Gap Vectors dynamically
    $gap = $edge.gapVector

    # Syntactic Gap: If authority file is in Staging, syntax is unpromoted
    if ($hasStaging) {
        if ($gap.syntacticGap -lt 0.5) { $gap.syntacticGap = 0.65 }
    } else {
        $gap.syntacticGap = 0.0
    }

    # Sim Gap: Check if verified in tests
    $testFound = $false
    foreach ($token in $authorityTokens) {
        if ($token.Length -gt 5 -and $allTestsContent.Contains($token)) {
            $testFound = $true
            break
        }
    }
    if ($testFound) {
        $gap.simGap = 0.0
    } elseif ($gap.simGap -eq 0.0 -and $hasStaging) {
        $gap.simGap = 0.2
    }

    # Control Gap: Check if wired into MainWorld.cs
    $wiredInMainWorld = $false
    foreach ($token in $authorityTokens) {
        if ($token.Length -gt 5 -and $mainWorldContent.Contains($token)) {
            $wiredInMainWorld = $true
            break
        }
    }
    if ($wiredInMainWorld) {
        if ($gap.controlGap -gt 0.3) { $gap.controlGap = 0.1 }
    }

    # Tension Equation: tau = clamp(0.25*D_code + 0.25*D_sim + 0.25*D_visual + 0.25*D_control, 0.0, 1.0)
    $rawTension = 0.25 * $gap.syntacticGap + 0.25 * $gap.simGap + 0.25 * $gap.visualGap + 0.25 * $gap.controlGap
    $clampedTension = [Math]::Round((Clamp-Value $rawTension 0.0 1.0), 3)
    $edge.tension = $clampedTension

    # Status classification
    if ($clampedTension -le 0.25) {
        $edge.status = "RESOLVED_EQUILIBRIUM"
        $equilibriumCount++
    } else {
        $edge.status = "TENSE_GAP"
        $highTensionCount++
    }

    # Hebbian Weight Update: W(t+1) = (1 - gamma)*W(t) + eta * exp(-tau^2 / (2 * sigma^2)) * R_verified
    $gamma = 0.02
    $eta = 0.05
    $sigma = 0.4
    $hebbianBonus = $eta * [Math]::Exp(- ($clampedTension * $clampedTension) / (2.0 * $sigma * $sigma))
    $newWeight = [Math]::Round((1.0 - $gamma) * $edge.weight + $hebbianBonus, 3)
    $edge.weight = [Math]::Round((Clamp-Value $newWeight 0.1 1.0), 3)

    $totalTension += $clampedTension

    if ($Detailed) {
        $color = if ($edge.status -eq "RESOLVED_EQUILIBRIUM") { "Green" } else { "Yellow" }
        Write-Host "  Edge: $($edge.id) -> Tau: $($edge.tension) | Status: $($edge.status)" -ForegroundColor $color
    }
}

# 3. Update Summary
$meanTension = [Math]::Round($totalTension / [Math]::Max(1, $topology.hyperedges.Count), 3)
$topology.summary.totalNodes = $topology.nodes.Count
$topology.summary.totalHyperedges = $topology.hyperedges.Count
$topology.summary.highTensionGaps = $highTensionCount
$topology.summary.equilibriumBridges = $equilibriumCount
$topology.summary.meanNetworkTension = $meanTension
$topology.lastUpdated = (Get-Date).ToString("yyyy-MM-ddTHH:mm:sszzz")

Write-Host "-------------------------------------------------------------------------" -ForegroundColor DarkGray
Write-Host " Epistemic Network Telemetry Summary:" -ForegroundColor White
Write-Host "   Total Subsystem Nodes:       $($topology.summary.totalNodes)" -ForegroundColor Cyan
Write-Host "   Total Cognitive Hyperedges:  $($topology.summary.totalHyperedges)" -ForegroundColor Cyan
Write-Host "   Resolved Equilibrium Bridges:$($topology.summary.equilibriumBridges)" -ForegroundColor Green
Write-Host "   Active High-Tension Gaps:    $($topology.summary.highTensionGaps)" -ForegroundColor Yellow
Write-Host "   Mean Network Tension:        $($topology.summary.meanNetworkTension)" -ForegroundColor Magenta
Write-Host "-------------------------------------------------------------------------" -ForegroundColor DarkGray

# 4. Save updated topology
if (-not $NoSave) {
    $updatedJson = $topology | ConvertTo-Json -Depth 10
    $utf8NoBom = New-Object System.Text.UTF8Encoding($false)
    [System.IO.File]::WriteAllText($topologyPath, $updatedJson, $utf8NoBom)
    Write-Host "[OK] Epistemic Neural Hypergraph updated and saved to: docs/NEURAL_HYPERGRAPH_TOPOLOGY.json" -ForegroundColor Green

    # 5. Automatically re-render HTML Dashboard with latest topology
    $gapAuditScript = Join-Path $PSScriptRoot "audit_feature_gaps.ps1"
    if (Test-Path $gapAuditScript) {
        & $gapAuditScript -GenerateHtml
    }
}

Write-Host "=========================================================================" -ForegroundColor Cyan
