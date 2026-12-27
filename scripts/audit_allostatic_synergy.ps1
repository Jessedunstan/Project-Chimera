<#
.SYNOPSIS
  Deterministic Allostatic Performance & Multi-Physics Synergy Auditor for Project Chimera.
  Scans src/Chimera.Core and src/Chimera.Presentation.Godot/Scripts/World (with comments/strings
  stripped via CsScanUtils.ps1) and writes a deterministic diagnostic report to
  docs/ALLOSTATIC_PERF_AND_SYNERGY_AUDIT.md (UTF-8 BOM).

.PARAMETER Strict
  When set, exits 1 if SimWorker != RESOLVED, BotTrigger != WIRED, MultiPhysics != WIRED, AllostaticPriority != WIRED, or WorkerSection != SPLIT.
  Default (omitted) emits DIAGNOSTIC status and exits 0.
#>
param(
    [switch]$Strict
)

$ErrorActionPreference = "Stop"

$repo = Split-Path -Parent $PSScriptRoot
. (Join-Path $PSScriptRoot "lib\CsScanUtils.ps1")

$coreDir = Join-Path $repo "src\Chimera.Core"
$worldDir = Join-Path $repo "src\Chimera.Presentation.Godot\Scripts\World"
$simWorkerPath = Join-Path $worldDir "MainWorld.SimulationWorker.cs"
$frameProfilerPath = Join-Path $worldDir "MainWorld.FrameProfiler.cs"
$reportPath = Join-Path $repo "docs\ALLOSTATIC_PERF_AND_SYNERGY_AUDIT.md"

function Get-RelPath {
    param([string]$FullPath)
    $p = $FullPath
    if ($p.StartsWith($repo, [System.StringComparison]::OrdinalIgnoreCase)) {
        $p = $p.Substring($repo.Length).TrimStart('\', '/')
    }
    return ($p -replace '\\', '/')
}

function Get-StrippedLines {
    param([string]$FilePath)
    $raw = [System.IO.File]::ReadAllText($FilePath, [System.Text.Encoding]::UTF8)
    $stripped = Strip-CsCommentsAndStrings -Source $raw
    $rawLines = $raw -split "\r?\n"
    $codeLines = $stripped -split "\r?\n"
    return @{
        RawLines  = $rawLines
        CodeLines = $codeLines
    }
}

$csFiles = @()
foreach ($dir in @($coreDir, $worldDir)) {
    if (Test-Path $dir) {
        $csFiles += Get-ChildItem -Path $dir -Filter "*.cs" -Recurse -File |
            Where-Object { $_.FullName -notmatch '[\\/](\.godot|bin|obj)[\\/]' }
    }
}
$csFiles = $csFiles | Sort-Object { Get-RelPath $_.FullName }

# -------------------------------------------------------------------------
# 1. SimulationWorker Hot-Path Allocations & Unbudgeted RemeshDirty
# -------------------------------------------------------------------------
$simFindings = [System.Collections.Generic.List[pscustomobject]]::new()
$simToArrayCount = 0
$simToListCount = 0
$simNewSnapshotCount = 0
$simRemeshCount = 0

if (Test-Path $simWorkerPath) {
    $parsed = Get-StrippedLines -FilePath $simWorkerPath
    $relSim = Get-RelPath $simWorkerPath
    for ($i = 0; $i -lt $parsed.CodeLines.Length; $i++) {
        $cLine = $parsed.CodeLines[$i]
        $rLine = if ($i -lt $parsed.RawLines.Length) { $parsed.RawLines[$i].Trim() } else { "" }
        $lineNo = $i + 1
        if ($cLine -match '\.ToArray\s*\(') {
            $simToArrayCount++
            $simFindings.Add([pscustomobject]@{
                Kind     = "ToArray() Allocation"
                Location = "${relSim}:${lineNo}"
                Snippet  = $rLine
            })
        }
        if ($cLine -match '\.ToList\s*\(') {
            $simToListCount++
            $simFindings.Add([pscustomobject]@{
                Kind     = "ToList() Allocation"
                Location = "${relSim}:${lineNo}"
                Snippet  = $rLine
            })
        }
        if ($cLine -match '\bnew\s+WorldRenderSnapshot\s*\(') {
            $simNewSnapshotCount++
            $simFindings.Add([pscustomobject]@{
                Kind     = "new WorldRenderSnapshot() Allocation"
                Location = "${relSim}:${lineNo}"
                Snippet  = $rLine
            })
        }
        if ($cLine -match '\bRemeshDirty\s*\(') {
            # Inspect the full call expression up to ';' across wrapped lines for budget/cap parameters
            $callChunks = [System.Collections.Generic.List[string]]::new()
            $maxLookahead = [Math]::Min($parsed.CodeLines.Length - 1, $i + 15)
            for ($j = $i; $j -le $maxLookahead; $j++) {
                $seg = $parsed.CodeLines[$j]
                $callChunks.Add($seg)
                if ($seg -match ';') { break }
            }
            $callExpr = ($callChunks -join " ")
            if ($callExpr -notmatch '(?i)\b(maxChunks|budget|\w*Budget\w*|RateDivisor)\b') {
                $simRemeshCount++
                $simFindings.Add([pscustomobject]@{
                    Kind     = "Unbudgeted RemeshDirty()"
                    Location = "${relSim}:${lineNo}"
                    Snippet  = $rLine
                })
            }
        }
    }
}
$simTotalIssues = $simToArrayCount + $simToListCount + $simNewSnapshotCount + $simRemeshCount
$simStatus = if ($simTotalIssues -eq 0) { "RESOLVED" } else { "OPEN" }

# -------------------------------------------------------------------------
# 2. BotReflectionTrigger Consumer Loop (Catch-22 fixed)
# -------------------------------------------------------------------------
$botHits = [System.Collections.Generic.List[pscustomobject]]::new()
$tryGetCallers = [System.Collections.Generic.List[string]]::new()
$nonTelemetryConsumers = [System.Collections.Generic.List[string]]::new()

$producerAndTelemetryFiles = @(
    "src/Chimera.Core/Simulation/BotMultiHorizonRingBuffer.cs",
    "src/Chimera.Core/Simulation/ChimeraObservatoryEngine.cs",
    "src/Chimera.Core/Navigation/SimBotPlaytestHarness.cs",
    "src/Chimera.Core/Simulation/LatentBotHarness.cs",
    "src/Chimera.Presentation.Godot/Scripts/World/SimBotPersistentMemorySidecar.cs"
)

$observatorySubsystemsRel = "src/Chimera.Core/Simulation/ChimeraObservatorySubsystems.cs"

foreach ($f in $csFiles) {
    $rel = Get-RelPath $f.FullName
    $parsed = Get-StrippedLines -FilePath $f.FullName
    $currentMethod = ""
    $isObservatorySubsystems = ($rel -eq $observatorySubsystemsRel)
    $inStepBotSubsystemLoops = $false
    $stepLoopDepth = 0

    for ($i = 0; $i -lt $parsed.CodeLines.Length; $i++) {
        $cLine = $parsed.CodeLines[$i]
        $lineNo = $i + 1

        if ($isObservatorySubsystems) {
            if ($cLine -match '(?:private|public|internal|protected)\s+(?:static\s+)?[\w<>\[\],\?\s]+\s+([A-Za-z_]\w*)\s*\(') {
                $currentMethod = $Matches[1]
                if ($currentMethod -eq "StepBotSubsystemLoops") {
                    $inStepBotSubsystemLoops = $true
                    $stepLoopDepth = 0
                }
            }
            if ($inStepBotSubsystemLoops) {
                $opens = ([regex]::Matches($cLine, '\{')).Count
                $closes = ([regex]::Matches($cLine, '\}')).Count
                $stepLoopDepth += ($opens - $closes)
                if ($stepLoopDepth -le 0 -and $closes -gt 0) {
                    $inStepBotSubsystemLoops = $false
                }
            }
        }

        if ($cLine -match '\b(_botReflectionTriggers|BotReflectionTrigger|LastReflectionTrigger|TryGetBotHorizons)\b') {
            $rLine = if ($i -lt $parsed.RawLines.Length) { $parsed.RawLines[$i].Trim() } else { "" }

            $role = if ($rel -eq "src/Chimera.Presentation.Godot/Scripts/World/SimBotPersistentMemorySidecar.cs") {
                "TelemetryOnly"
            } elseif ($producerAndTelemetryFiles -contains $rel) {
                "ProducerOrBuffer"
            } elseif ($isObservatorySubsystems) {
                $isPolicyDistillation = ($currentMethod -match '(?i)(Policy|Distill|Reflection|Somatic)') -or ($cLine -match '(_botPolicies|SomaticLatentPolicy|ObserveDemonstration|EvaluateAction)')
                $isWriteOnly = ($cLine -match '\bArray\.Clear\s*\(\s*_botReflectionTriggers') -or ($cLine -match '\bout\s+_botReflectionTriggers\b')
                if (($inStepBotSubsystemLoops -or $isPolicyDistillation) -and -not $isWriteOnly) {
                    $nonTelemetryConsumers.Add("${rel}:${lineNo}")
                    "NonTelemetryConsumer"
                } else {
                    "ProducerOrBuffer"
                }
            } else {
                $nonTelemetryConsumers.Add("${rel}:${lineNo}")
                "NonTelemetryConsumer"
            }

            if ($cLine -match '\bTryGetBotHorizons\b' -and
                $rel -ne "src/Chimera.Core/Simulation/ChimeraObservatoryEngine.cs" -and
                $rel -ne "src/Chimera.Presentation.Godot/Scripts/World/SimBotPersistentMemorySidecar.cs") {
                $tryGetCallers.Add("${rel}:${lineNo}")
            }

            $botHits.Add([pscustomobject]@{
                Role     = $role
                Location = "${rel}:${lineNo}"
                Snippet  = $rLine
            })
        }
    }
}

$botStatus = if ($nonTelemetryConsumers.Count -gt 0) {
    "WIRED"
} elseif ($tryGetCallers.Count -gt 0) {
    "PARTIAL"
} else {
    "DEAD_END"
}

# -------------------------------------------------------------------------
# 3. Siloed Multi-Physics & CausalFluxBus Synergy (Anti-Gaming + Direct Couplings)
# -------------------------------------------------------------------------
$emitVerbPattern = '(?:Emit|Enqueue|Publish|Push|Inject|AddImpulse|RecordFlux|Record|WriteFlux|Write)'
$sampleVerbPattern = '(?:Sample|Consume|Read|Query|TryDequeue|TryRead|Drain|Accumulate|Evaluate|Collect|Get\w*Flux)'

$globalBusVars = [System.Collections.Generic.HashSet[string]]::new([System.StringComparer]::Ordinal)
$null = $globalBusVars.Add("CausalFluxBus")
foreach ($cf in (Get-ChildItem -Path (Join-Path $repo "src") -Recurse -File -Filter "*.cs" -ErrorAction SilentlyContinue | Where-Object { $_.FullName -notmatch "\\(bin|obj|\.godot)\\" })) {
    $cClean = Strip-CsCommentsAndStrings (Get-Content -Raw -Encoding UTF8 $cf.FullName)
    foreach ($m in [regex]::Matches($cClean, '\bCausalFluxBus\??\s+([A-Za-z_]\w*)\b')) {
        $id = $m.Groups[1].Value
        if ($id -notin @("return", "new", "null", "class", "struct", "readonly", "public", "private", "internal")) {
            $null = $globalBusVars.Add($id)
        }
    }
}

function Get-CausalFluxBusSignals {
    param([string[]]$CodeLines, [string]$RelPath)

    $declHits = [System.Collections.Generic.List[string]]::new()
    $emitHits = [System.Collections.Generic.List[string]]::new()
    $sampleHits = [System.Collections.Generic.List[string]]::new()
    $busVars = [System.Collections.Generic.HashSet[string]]::new($globalBusVars, [System.StringComparer]::Ordinal)

    $escapedTargets = ($busVars | ForEach-Object { [regex]::Escape($_) }) -join '|'
    $emitRegex = "\b(?:$escapedTargets)\s*\.\s*${emitVerbPattern}\w*\s*\("
    $sampleRegex = "\b(?:$escapedTargets)\s*\.\s*${sampleVerbPattern}\w*\s*\("

    # Pass 2: record declaration, emit/enqueue, and sample/consume call sites
    for ($i = 0; $i -lt $CodeLines.Length; $i++) {
        $line = $CodeLines[$i]
        $lineNo = $i + 1
        if ($line -match '\bCausalFluxBus\b') {
            $declHits.Add("${RelPath}:${lineNo}")
        }
        if ($line -match $emitRegex) {
            $emitHits.Add("${RelPath}:${lineNo}")
        }
        if ($line -match $sampleRegex) {
            $sampleHits.Add("${RelPath}:${lineNo}")
        }
    }

    return @{
        DeclHits   = $declHits
        EmitHits   = $emitHits
        SampleHits = $sampleHits
    }
}

$causalFluxGlobalDeclHits = [System.Collections.Generic.List[string]]::new()
$causalFluxGlobalEmitHits = [System.Collections.Generic.List[string]]::new()
$causalFluxGlobalSampleHits = [System.Collections.Generic.List[string]]::new()

foreach ($f in $csFiles) {
    $rel = Get-RelPath $f.FullName
    $parsed = Get-StrippedLines -FilePath $f.FullName
    $sig = Get-CausalFluxBusSignals -CodeLines $parsed.CodeLines -RelPath $rel
    foreach ($h in $sig.DeclHits) { $causalFluxGlobalDeclHits.Add($h) }
    foreach ($h in $sig.EmitHits) { $causalFluxGlobalEmitHits.Add($h) }
    foreach ($h in $sig.SampleHits) { $causalFluxGlobalSampleHits.Add($h) }
}

$multiPhysicsSystems = @(
    [pscustomobject]@{
        Name      = "TectonicSeismicGrid"
        CoreRel   = "src/Chimera.Core/Physics/TectonicSeismicGridEngine.cs"
        WorldRel  = "src/Chimera.Presentation.Godot/Scripts/World/MainWorld.TectonicSeismicGrid.cs"
        SelfRegex = '\b(TectonicSeismicGridEngine|_tectonicSeismicEngine)\b'
    },
    [pscustomobject]@{
        Name      = "PiezoCrystalResonator"
        CoreRel   = "src/Chimera.Core/Physics/PiezoCrystalResonatorEngine.cs"
        WorldRel  = "src/Chimera.Presentation.Godot/Scripts/World/MainWorld.PiezoResonators.cs"
        SelfRegex = '\b(PiezoCrystalResonatorEngine|_piezoResonatorEngine)\b'
    },
    [pscustomobject]@{
        Name      = "CryogenicBrinePipe"
        CoreRel   = "src/Chimera.Core/Physics/CryogenicBrinePipeEngine.cs"
        WorldRel  = "src/Chimera.Presentation.Godot/Scripts/World/MainWorld.CryoBrinePipes.cs"
        SelfRegex = '\b(CryogenicBrinePipeEngine|_cryoBrinePipeEngine|_cryogenicBrinePipeEngine)\b'
    },
    [pscustomobject]@{
        Name      = "GeothermalSteamTurbine"
        CoreRel   = "src/Chimera.Core/Physics/GeothermalSteamTurbineEngine.cs"
        WorldRel  = "src/Chimera.Presentation.Godot/Scripts/World/MainWorld.GeothermalTurbines.cs"
        SelfRegex = '\b(GeothermalSteamTurbineEngine|_geothermalTurbineEngine|_geothermalSteamTurbineEngine)\b'
    },
    [pscustomobject]@{
        Name      = "FungalMyceliumTelegraph"
        CoreRel   = "src/Chimera.Core/Ecology/FungalMyceliumTelegraphEngine.cs"
        WorldRel  = "src/Chimera.Presentation.Godot/Scripts/World/MainWorld.MyceliumTelegraph.cs"
        SelfRegex = '\b(FungalMyceliumTelegraphEngine|_myceliumTelegraphEngine|_fungalMyceliumTelegraphEngine)\b'
    },
    [pscustomobject]@{
        Name      = "AbyssalSonar"
        CoreRel   = "src/Chimera.Core/Navigation/AbyssalSonarCartographyEngine.cs"
        WorldRel  = "src/Chimera.Presentation.Godot/Scripts/World/MainWorld.AbyssalSonar.cs"
        SelfRegex = '\b(AbyssalSonarCartographyEngine|_abyssalSonarEngine)\b'
    }
)

$externalCouplingPeers = @(
    [pscustomobject]@{
        Name      = "DfStructuralIntegrityScanner"
        SelfRegex = '\bDfStructuralIntegrityScanner\b'
    },
    [pscustomobject]@{
        Name      = "DfThermodynamicsEngine"
        SelfRegex = '\b(DfThermodynamicsEngine|_thermodynamicsEngine|_thermoEngine)\b'
    }
)

$physicsRows = [System.Collections.Generic.List[pscustomobject]]::new()
$siloedCount = 0
$directPairCount = 0
$partialBusCount = 0
$wiredBusCount = 0

foreach ($sys in $multiPhysicsSystems) {
    $busDeclHits = [System.Collections.Generic.List[string]]::new()
    $busEmitHits = [System.Collections.Generic.List[string]]::new()
    $busSampleHits = [System.Collections.Generic.List[string]]::new()
    $crossHits = [System.Collections.Generic.List[string]]::new()
    $peerTargets = [System.Collections.Generic.HashSet[string]]::new()

    foreach ($relFile in @($sys.CoreRel, $sys.WorldRel)) {
        $fullFile = Join-Path $repo ($relFile -replace '/', '\')
        if (-not (Test-Path $fullFile)) { continue }
        $parsed = Get-StrippedLines -FilePath $fullFile
        $sig = Get-CausalFluxBusSignals -CodeLines $parsed.CodeLines -RelPath $relFile
        foreach ($h in $sig.DeclHits) { $busDeclHits.Add($h) }
        foreach ($h in $sig.EmitHits) { $busEmitHits.Add($h) }
        foreach ($h in $sig.SampleHits) { $busSampleHits.Add($h) }

        for ($i = 0; $i -lt $parsed.CodeLines.Length; $i++) {
            $cLine = $parsed.CodeLines[$i]
            $lineNo = $i + 1
            foreach ($other in $multiPhysicsSystems) {
                if ($other.Name -eq $sys.Name) { continue }
                if ($cLine -match $other.SelfRegex) {
                    $crossHits.Add("${relFile}:${lineNo} -> $($other.Name)")
                    $null = $peerTargets.Add($other.Name)
                }
            }
            foreach ($ext in $externalCouplingPeers) {
                if ($cLine -match $ext.SelfRegex) {
                    $crossHits.Add("${relFile}:${lineNo} -> $($ext.Name)")
                    $null = $peerTargets.Add($ext.Name)
                }
            }
        }
    }

    $status = if ($busEmitHits.Count -gt 0 -and $busSampleHits.Count -gt 0) {
        $wiredBusCount++
        "WIRED_BUS"
    } elseif ($busDeclHits.Count -gt 0 -or $busEmitHits.Count -gt 0 -or $busSampleHits.Count -gt 0) {
        $partialBusCount++
        "PARTIAL_BUS"
    } elseif ($crossHits.Count -gt 0) {
        $directPairCount++
        "DIRECT_PAIR_ONLY"
    } else {
        $siloedCount++
        "SILOED"
    }

    $physicsRows.Add([pscustomobject]@{
        Name          = $sys.Name
        CoreRel       = $sys.CoreRel
        WorldRel      = $sys.WorldRel
        Status        = $status
        BusDeclHits   = $busDeclHits
        BusEmitHits   = $busEmitHits
        BusSampleHits = $busSampleHits
        CrossHits     = $crossHits
        PeerTargets   = @($peerTargets | Sort-Object)
    })
}

$multiPhysicsStatus = if ($wiredBusCount -eq $multiPhysicsSystems.Count) {
    "WIRED"
} elseif ($wiredBusCount -gt 0 -or $partialBusCount -gt 0) {
    "PARTIAL"
} else {
    "SILOED_DIAGNOSTIC"
}

# -------------------------------------------------------------------------
# 4. AllostaticPriority / RateDivisor & Split WorkerSection Buckets
# -------------------------------------------------------------------------
$allostaticCoreHits = [System.Collections.Generic.List[string]]::new()
$allostaticSimHits = [System.Collections.Generic.List[string]]::new()

foreach ($f in $csFiles) {
    $rel = Get-RelPath $f.FullName
    if (-not $rel.StartsWith("src/Chimera.Core/")) { continue }
    $parsed = Get-StrippedLines -FilePath $f.FullName
    for ($i = 0; $i -lt $parsed.CodeLines.Length; $i++) {
        if ($parsed.CodeLines[$i] -match '\b(AllostaticPriority|RateDivisor)\b') {
            $allostaticCoreHits.Add("${rel}:$($i + 1)")
        }
    }
}

if (Test-Path $simWorkerPath) {
    $parsed = Get-StrippedLines -FilePath $simWorkerPath
    $relSim = Get-RelPath $simWorkerPath
    for ($i = 0; $i -lt $parsed.CodeLines.Length; $i++) {
        if ($parsed.CodeLines[$i] -match '\b(AllostaticPriority|RateDivisor)\b') {
            $allostaticSimHits.Add("${relSim}:$($i + 1)")
        }
    }
}

$allostaticStatus = if ($allostaticCoreHits.Count -gt 0 -and $allostaticSimHits.Count -gt 0) {
    "WIRED"
} elseif ($allostaticCoreHits.Count -gt 0 -or $allostaticSimHits.Count -gt 0) {
    "PARTIAL"
} else {
    "OPEN"
}

$workerSectionMembers = [System.Collections.Generic.List[string]]::new()
$hasCollapsedEvolutionBucket = $false
$expectedSplitBuckets = @(
    "EvolutionAndPawns",
    "GraduatedCoreSims",
    "PhaseEAndProving",
    "WorldDimensionsAndRelays",
    "SnapshotCopyAndPublish"
)
$foundSplitBuckets = [System.Collections.Generic.List[string]]::new()

if (Test-Path $frameProfilerPath) {
    $parsed = Get-StrippedLines -FilePath $frameProfilerPath
    $inEnum = $false
    for ($i = 0; $i -lt $parsed.CodeLines.Length; $i++) {
        $cLine = $parsed.CodeLines[$i]
        $lineNo = $i + 1
        if ($cLine -match '\benum\s+WorkerSection\b') {
            $inEnum = $true
            continue
        }
        if ($inEnum) {
            if ($cLine -match '\}') {
                $inEnum = $false
                break
            }
            $tokens = [regex]::Matches($cLine, '\b([A-Za-z_]\w*)\b')
            foreach ($t in $tokens) {
                $name = $t.Groups[1].Value
                if ($name -eq "Count") { continue }
                $workerSectionMembers.Add("${name}@L${lineNo}")
                if ($name -eq "EvolutionAndPublish") {
                    $hasCollapsedEvolutionBucket = $true
                }
                if ($expectedSplitBuckets -contains $name) {
                    $foundSplitBuckets.Add($name)
                }
            }
        }
    }
}

$workerSectionStatus = if (-not $hasCollapsedEvolutionBucket -and $foundSplitBuckets.Count -ge 3) {
    "SPLIT"
} else {
    "COLLAPSED"
}

# -------------------------------------------------------------------------
# 5. Build deterministic Markdown report (UTF-8 BOM, no timestamps)
# -------------------------------------------------------------------------
$sb = [System.Text.StringBuilder]::new()
$null = $sb.AppendLine("# Allostatic Performance & Multi-Physics Synergy Audit")
$null = $sb.AppendLine("")
$null = $sb.AppendLine("> Deterministic diagnostic readiness report generated by ``scripts/audit_allostatic_synergy.ps1`` (comment/string-stripped via ``scripts/lib/CsScanUtils.ps1``). Default mode exits ``0`` (diagnostic); pass ``-Strict`` to enforce ``SimWorker=RESOLVED``, ``BotTrigger=WIRED``, and ``MultiPhysics=WIRED``.")
$null = $sb.AppendLine("")
$null = $sb.AppendLine("## Summary Matrix")
$null = $sb.AppendLine("")
$null = $sb.AppendLine("| Audit Vector | Status | Deterministic Count / Metric | Primary Evidence |")
$null = $sb.AppendLine("| :--- | :--- | :--- | :--- |")
$null = $sb.AppendLine("| 1. SimulationWorker Allocations & Unbudgeted Remesh | **$simStatus** | ``ToArray()`` = $simToArrayCount, ``ToList()`` = $simToListCount, ``new WorldRenderSnapshot()`` = $simNewSnapshotCount, unbudgeted ``RemeshDirty()`` = $simRemeshCount | ``src/Chimera.Presentation.Godot/Scripts/World/MainWorld.SimulationWorker.cs`` |")
$null = $sb.AppendLine("| 2. BotReflectionTrigger Consumer Loop | **$botStatus** | Non-telemetry consumers = $($nonTelemetryConsumers.Count), external ``TryGetBotHorizons`` callers = $($tryGetCallers.Count) | ``src/Chimera.Core/Simulation/ChimeraObservatoryEngine.cs`` + ``ChimeraObservatorySubsystems.cs`` |")
$null = $sb.AppendLine("| 3. Multi-Physics CausalFluxBus Synergy | **$multiPhysicsStatus** | ``CausalFluxBus`` decl = $($causalFluxGlobalDeclHits.Count), emit = $($causalFluxGlobalEmitHits.Count), sample = $($causalFluxGlobalSampleHits.Count); Bus-wired = $wiredBusCount/$($multiPhysicsSystems.Count), Partial-bus = $partialBusCount/$($multiPhysicsSystems.Count), Direct-pair-only = $directPairCount/$($multiPhysicsSystems.Count), Siloed = $siloedCount/$($multiPhysicsSystems.Count) | ``src/Chimera.Core/`` + ``src/Chimera.Presentation.Godot/Scripts/World/`` |")
$null = $sb.AppendLine("| 4. AllostaticPriority / RateDivisor Scheduler | **$allostaticStatus** | Core refs = $($allostaticCoreHits.Count), SimWorker refs = $($allostaticSimHits.Count) | ``src/Chimera.Presentation.Godot/Scripts/World/MainWorld.SimulationWorker.cs`` |")
$null = $sb.AppendLine("| 5. WorkerSection Profiler Buckets | **$workerSectionStatus** | Total buckets = $($workerSectionMembers.Count), collapsed ``EvolutionAndPublish`` = $hasCollapsedEvolutionBucket, split buckets = $($foundSplitBuckets.Count)/$($expectedSplitBuckets.Count) | ``src/Chimera.Presentation.Godot/Scripts/World/MainWorld.FrameProfiler.cs`` |")
$null = $sb.AppendLine("")

$null = $sb.AppendLine("## 1. SimulationWorker Hot-Path Findings (``MainWorld.SimulationWorker.cs``)")
$null = $sb.AppendLine("")
$null = $sb.AppendLine("| Kind | File:Line | Active Code |")
$null = $sb.AppendLine("| :--- | :--- | :--- |")
if ($simFindings.Count -eq 0) {
    $null = $sb.AppendLine("| None | ``MainWorld.SimulationWorker.cs`` | Zero ``ToArray()``/``ToList()``/``new WorldRenderSnapshot()`` allocations and zero unbudgeted ``RemeshDirty()`` calls detected. |")
} else {
    foreach ($sf in $simFindings) {
        $escaped = ($sf.Snippet -replace '\|', '\|')
        $null = $sb.AppendLine("| $($sf.Kind) | ``$($sf.Location)`` | ``$escaped`` |")
    }
}
$null = $sb.AppendLine("")

$null = $sb.AppendLine("## 2. BotReflectionTrigger Consumer Audit")
$null = $sb.AppendLine("")
$null = $sb.AppendLine("- **Non-telemetry consumers (including ``ChimeraObservatorySubsystems.cs`` ``StepBotSubsystemLoops`` / policy distillation):** $($nonTelemetryConsumers.Count)")
$null = $sb.AppendLine("- **External non-telemetry callers of ``ChimeraObservatoryEngine.TryGetBotHorizons``:** $($tryGetCallers.Count)")
$null = $sb.AppendLine("- **Assessment:** ``$botStatus`` $(if ($botStatus -eq 'DEAD_END') { '(producers populate triggers and SimBotPersistentMemorySidecar logs JSON episodes only; no simulation/AI consumer closes the feedback loop)' } elseif ($botStatus -eq 'WIRED') { '(closed-loop simulation/policy consumer active)' } else { '(partial wiring)' })")
$null = $sb.AppendLine("")
$null = $sb.AppendLine("| Role | File:Line | Active Code |")
$null = $sb.AppendLine("| :--- | :--- | :--- |")
foreach ($bh in $botHits) {
    $escaped = ($bh.Snippet -replace '\|', '\|')
    $null = $sb.AppendLine("| $($bh.Role) | ``$($bh.Location)`` | ``$escaped`` |")
}
$null = $sb.AppendLine("")

$null = $sb.AppendLine("## 3. Multi-Physics Silo & ``CausalFluxBus`` Synergy Audit")
$null = $sb.AppendLine("")
$null = $sb.AppendLine("- **Global ``CausalFluxBus`` active-code counts (Core + World):** Decl = $($causalFluxGlobalDeclHits.Count), Emit/Enqueue = $($causalFluxGlobalEmitHits.Count), Sample/Consume = $($causalFluxGlobalSampleHits.Count)")
$null = $sb.AppendLine("")
$null = $sb.AppendLine("| System | Status | Core Engine | World Bridge | CausalFluxBus (Decl / Emit / Sample) | Cross-System Couplings (File:Line) |")
$null = $sb.AppendLine("| :--- | :--- | :--- | :--- | :--- | :--- |")
foreach ($pr in $physicsRows) {
    $busStr = "$($pr.BusDeclHits.Count) / $($pr.BusEmitHits.Count) / $($pr.BusSampleHits.Count)"
    $crossStr = if ($pr.CrossHits.Count -eq 0) { "None (0)" } else { ($pr.CrossHits | ForEach-Object { "``$_``" }) -join "<br>" }
    $null = $sb.AppendLine("| $($pr.Name) | **$($pr.Status)** | ``$($pr.CoreRel)`` | ``$($pr.WorldRel)`` | $busStr | $crossStr |")
}
$null = $sb.AppendLine("")

$null = $sb.AppendLine("## 4. Allostatic Scheduler & Split ``WorkerSection`` Profiler Audit")
$null = $sb.AppendLine("")
$null = $sb.AppendLine("- **``AllostaticPriority`` / ``RateDivisor``:** ``$allostaticStatus`` (Core hits = $($allostaticCoreHits.Count), SimWorker hits = $($allostaticSimHits.Count))")
$null = $sb.AppendLine("- **``WorkerSection`` enum (``MainWorld.FrameProfiler.cs``):** ``$workerSectionStatus`` (``EvolutionAndPublish`` present = $hasCollapsedEvolutionBucket; split buckets found = $($foundSplitBuckets.Count)/$($expectedSplitBuckets.Count))")
$membersStr = if ($workerSectionMembers.Count -gt 0) { ($workerSectionMembers | ForEach-Object { "``$_``" }) -join ', ' } else { 'None' }
$null = $sb.AppendLine("- **Detected ``WorkerSection`` members:** $membersStr")

$reportDir = Split-Path -Parent $reportPath
if (-not (Test-Path $reportDir)) {
    $null = New-Item -ItemType Directory -Path $reportDir -Force
}
$utf8Bom = [System.Text.UTF8Encoding]::new($true)
[System.IO.File]::WriteAllText($reportPath, $sb.ToString(), $utf8Bom)

$summarySuffix = "SimWorker=$simStatus (ToArray=$simToArrayCount, ToList=$simToListCount, NewSnapshot=$simNewSnapshotCount, RemeshDirty=$simRemeshCount) | BotTrigger=$botStatus (NonTelemetry=$($nonTelemetryConsumers.Count), TryGetCallers=$($tryGetCallers.Count)) | MultiPhysics=$multiPhysicsStatus (BusWired=$wiredBusCount/$($multiPhysicsSystems.Count), PartialBus=$partialBusCount/$($multiPhysicsSystems.Count), DirectPair=$directPairCount/$($multiPhysicsSystems.Count), Siloed=$siloedCount/$($multiPhysicsSystems.Count)) | AllostaticPriority=$allostaticStatus | WorkerSection=$workerSectionStatus -> docs/ALLOSTATIC_PERF_AND_SYNERGY_AUDIT.md"

if ($Strict) {
    if ($simStatus -ne "RESOLVED" -or $botStatus -ne "WIRED" -or $multiPhysicsStatus -ne "WIRED" -or $allostaticStatus -ne "WIRED" -or $workerSectionStatus -ne "SPLIT") {
        Write-Output "[ALLOSTATIC_AUDIT] STRICT FAIL | $summarySuffix"
        exit 1
    }
    Write-Output "[ALLOSTATIC_AUDIT] STRICT PASS | $summarySuffix"
    exit 0
}

Write-Output "[ALLOSTATIC_AUDIT] DIAGNOSTIC (pending Commander M1) | $summarySuffix"
exit 0
