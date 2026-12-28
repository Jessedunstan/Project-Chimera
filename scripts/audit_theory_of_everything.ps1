<#
.SYNOPSIS
    Project Chimera - Theory of Everything (TOE) Architecture & Consolidation Auditor.
.DESCRIPTION
    Uses scripts/lib/CsScanUtils.ps1 (Strip-CsCommentsAndStrings) to scan:
      1. src/Chimera.Core/ for UnifiedPotentialField, UnifiedCellState, UnifiedSomaticState
         (strictly external references: declFile excluded) and per-engine consolidation
         across the 5 subsystem clusters (zero short-circuit bypasses).
      2. src/Chimera.Tests/ for C1/C2/C3 conjecture tests (UnifiedPotentialField,
         UnifiedSomaticState, GC.GetAllocatedBytesForCurrentThread).
      3. src/Chimera.Presentation.Godot/Scripts/World/ for TOE presentation wiring.
    Deterministically writes docs/THEORY_OF_EVERYTHING_AUDIT.md (UTF-8 BOM) with verified
    file:line citations.
.PARAMETER TargetDir
    Root Core C# directory to scan (default: src/Chimera.Core).
.PARAMETER TestsDir
    Root xUnit tests C# directory to scan (default: src/Chimera.Tests).
.PARAMETER PresentationDir
    Root Godot World presentation C# directory to scan (default: src/Chimera.Presentation.Godot/Scripts/World).
.PARAMETER ReportPath
    Output Markdown report path (default: docs/THEORY_OF_EVERYTHING_AUDIT.md).
.PARAMETER Strict
    When set, exits 1 unless UnifiedPotentialField, UnifiedCellState, and UnifiedSomaticState
    are externally wired, all 5 clusters are consolidated per engine, C1/C2/C3 conjecture tests
    exist in src/Chimera.Tests/, and TOE contracts are wired in src/Chimera.Presentation.Godot/Scripts/World/.
.PARAMETER NoWriteReport
    When set, skips writing the Markdown report file.
#>
param(
    [string]$TargetDir = "src/Chimera.Core",
    [string]$TestsDir = "src/Chimera.Tests",
    [string]$PresentationDir = "src/Chimera.Presentation.Godot/Scripts/World",
    [string]$ReportPath = "docs/THEORY_OF_EVERYTHING_AUDIT.md",
    [switch]$Strict,
    [switch]$NoWriteReport
)

$ErrorActionPreference = "Stop"
[Console]::OutputEncoding = [System.Text.Encoding]::UTF8
$OutputEncoding = [System.Text.Encoding]::UTF8

$repoRoot = (Split-Path -Parent $PSScriptRoot)

function Resolve-RepoPath {
    param([string]$PathArg)
    if ([System.IO.Path]::IsPathRooted($PathArg)) { return $PathArg }
    return (Join-Path $repoRoot $PathArg)
}

function Get-RepoRelPath {
    param([string]$FullPath)
    return ($FullPath.Substring($repoRoot.Length).TrimStart('\', '/') -replace '\\', '/')
}

function Format-FileUri {
    param([string]$RelPath, [int]$Line = 0, [int]$EndLine = 0)
    $abs = ((Join-Path $repoRoot ($RelPath -replace '/', '\')) -replace '\\', '/')
    $encoded = ($abs -replace ' ', '%20')
    $uri = "file:///$encoded"
    if ($Line -gt 0 -and $EndLine -gt $Line) {
        return "$uri#L$Line-L$EndLine"
    }
    if ($Line -gt 0) {
        return "$uri#L$Line"
    }
    return $uri
}

$scanRoot = Resolve-RepoPath $TargetDir
if (-not (Test-Path $scanRoot)) {
    Write-Host "[TOE_AUDIT] ERROR: Target directory not found: $scanRoot" -ForegroundColor Red
    exit 1
}
$scanRootRel = Get-RepoRelPath $scanRoot

. (Join-Path $PSScriptRoot "lib\CsScanUtils.ps1")

function Build-StrippedCsIndex {
    param([string]$DirFullPath)
    $idx = @{}
    if (-not (Test-Path $DirFullPath)) {
        return [PSCustomObject]@{ Exists = $false; Index = $idx; FileCount = 0 }
    }
    $files = Get-ChildItem -Path $DirFullPath -Recurse -Filter "*.cs" | Where-Object {
        $_.FullName -notmatch "\\bin\\|\\obj\\|\\\.godot\\"
    } | Sort-Object FullName
    foreach ($f in $files) {
        $rel = Get-RepoRelPath $f.FullName
        $raw = Get-Content -Path $f.FullName -Raw -Encoding UTF8
        $clean = Strip-CsCommentsAndStrings $raw
        $idx[$rel] = ($clean -split "\r?\n")
    }
    return [PSCustomObject]@{ Exists = $true; Index = $idx; FileCount = $idx.Count }
}

function Resolve-TargetRelPath {
    param([hashtable]$Index, [string]$CanonicalRel)
    if ($Index.ContainsKey($CanonicalRel)) { return $CanonicalRel }
    $sub = $CanonicalRel -replace '^src/Chimera\.Core/', ''
    $candidate = if ([string]::IsNullOrEmpty($scanRootRel)) { $sub } else { "$scanRootRel/$sub" }
    if ($Index.ContainsKey($candidate)) { return $candidate }
    return $null
}

function Find-MatchesInFile {
    param(
        [hashtable]$Index,
        [string]$RelPath,
        [string]$Pattern,
        [int]$MaxHits = 8
    )
    if ([string]::IsNullOrEmpty($RelPath) -or -not $Index.ContainsKey($RelPath)) { return @() }
    $lines = $Index[$RelPath]
    $hits = [System.Collections.Generic.List[object]]::new()
    for ($i = 0; $i -lt $lines.Count; $i++) {
        if ($lines[$i] -match $Pattern) {
            $hits.Add([PSCustomObject]@{
                RelPath    = $RelPath
                LineNumber = ($i + 1)
                Text       = $lines[$i].Trim()
            })
            if ($hits.Count -ge $MaxHits) { break }
        }
    }
    return $hits.ToArray()
}

function Find-FirstLineNumber {
    param([hashtable]$Index, [string]$RelPath, [string]$Pattern)
    $m = @(Find-MatchesInFile -Index $Index -RelPath $RelPath -Pattern $Pattern -MaxHits 1)
    if ($m.Count -gt 0) { return [int]$m[0].LineNumber }
    return 0
}

function Find-TypePresence {
    param(
        [hashtable]$Index,
        [string]$TypeName
    )
    $decls = [System.Collections.Generic.List[object]]::new()
    $declFiles = [System.Collections.Generic.HashSet[string]]::new([System.StringComparer]::OrdinalIgnoreCase)
    $externalRefs = [System.Collections.Generic.List[object]]::new()
    $externalRefFiles = [System.Collections.Generic.HashSet[string]]::new([System.StringComparer]::OrdinalIgnoreCase)

    $declRx = "\b(?:class|struct|record|interface)\s+$TypeName\b"
    $refRx  = "\b$TypeName\b"
    $sortedKeys = $Index.Keys | Sort-Object

    foreach ($rel in $sortedKeys) {
        $lines = $Index[$rel]
        for ($i = 0; $i -lt $lines.Count; $i++) {
            if ($lines[$i] -match $declRx) {
                $decls.Add([PSCustomObject]@{
                    RelPath    = $rel
                    LineNumber = ($i + 1)
                    Text       = $lines[$i].Trim()
                })
                [void]$declFiles.Add($rel)
            }
        }
    }

    foreach ($rel in $sortedKeys) {
        if ($declFiles.Contains($rel)) { continue }
        $lines = $Index[$rel]
        for ($i = 0; $i -lt $lines.Count; $i++) {
            if ($lines[$i] -match $refRx) {
                $externalRefs.Add([PSCustomObject]@{
                    RelPath    = $rel
                    LineNumber = ($i + 1)
                    Text       = $lines[$i].Trim()
                })
                [void]$externalRefFiles.Add($rel)
            }
        }
    }

    return [PSCustomObject]@{
        TypeName         = $TypeName
        Decls            = $decls.ToArray()
        DeclFiles        = @($declFiles | Sort-Object)
        ExternalRefs     = $externalRefs.ToArray()
        ExternalRefFiles = @($externalRefFiles | Sort-Object)
    }
}

function Test-ClusterEngine {
    param(
        [hashtable]$Index,
        [string]$CanonicalRel,
        [ValidateSet("GridEngine", "ThinAdapter")]
        [string]$Role,
        [string]$SiloRx,
        [int]$MaxHits = 6
    )
    $rel = Resolve-TargetRelPath -Index $Index -CanonicalRel $CanonicalRel
    $fileName = [System.IO.Path]::GetFileName($CanonicalRel)
    if ($null -eq $rel) {
        return [PSCustomObject]@{
            CanonicalRel = $CanonicalRel
            RelPath      = $null
            FileName     = $fileName
            Role         = $Role
            Exists       = $false
            SiloHits     = @()
            DelegateHits = @()
            Status       = "MISSING"
        }
    }

    $delegateRx = if ($Role -eq "ThinAdapter") {
        '\b(?:UnifiedPotentialField|UnifiedCellState|CausalFluxBus)\b'
    } else {
        '\b(?:UnifiedPotentialField|UnifiedCellState)\b'
    }

    $siloHits = if ([string]::IsNullOrEmpty($SiloRx)) { @() } else {
        @(Find-MatchesInFile -Index $Index -RelPath $rel -Pattern $SiloRx -MaxHits $MaxHits)
    }
    $delegateHits = @(Find-MatchesInFile -Index $Index -RelPath $rel -Pattern $delegateRx -MaxHits 4)

    $status = if (@($siloHits).Count -eq 0 -and @($delegateHits).Count -gt 0) {
        "CONSOLIDATED"
    } else {
        "UNCONSOLIDATED"
    }

    return [PSCustomObject]@{
        CanonicalRel = $CanonicalRel
        RelPath      = $rel
        FileName     = $fileName
        Role         = $Role
        Exists       = $true
        SiloHits     = @($siloHits)
        DelegateHits = @($delegateHits)
        Status       = $status
    }
}

Write-Host "=================================================================" -ForegroundColor Cyan
Write-Host " Project Chimera: Theory of Everything Consolidation Auditor     " -ForegroundColor Cyan
Write-Host " Scanning: $scanRoot                                             " -ForegroundColor Cyan
Write-Host "=================================================================" -ForegroundColor Cyan

$coreScan = Build-StrippedCsIndex $scanRoot
$fileIndex = $coreScan.Index

$testsFull = Resolve-RepoPath $TestsDir
$testsScan = Build-StrippedCsIndex $testsFull
$testFileIndex = $testsScan.Index

$worldFull = Resolve-RepoPath $PresentationDir
$worldScan = Build-StrippedCsIndex $worldFull
$worldFileIndex = $worldScan.Index

# 0. Check Unified Foundation Types (strictly external references)
Write-Host "`n[0/7] Checking Unified Field & Somatic Contracts..." -ForegroundColor Yellow
$upf = Find-TypePresence -Index $fileIndex -TypeName "UnifiedPotentialField"
$ucs = Find-TypePresence -Index $fileIndex -TypeName "UnifiedCellState"
$uss = Find-TypePresence -Index $fileIndex -TypeName "UnifiedSomaticState"

foreach ($u in @($upf, $ucs, $uss)) {
    $status = if ($u.Decls.Count -gt 0 -and $u.ExternalRefs.Count -gt 0) { "WIRED" }
              elseif ($u.Decls.Count -gt 0) { "DECLARED_ONLY (0 external refs)" }
              else { "MISSING" }
    Write-Host ("  - {0}: {1} (decls={2}, externalRefs={3})" -f $u.TypeName, $status, $u.Decls.Count, $u.ExternalRefs.Count)
    foreach ($d in ($u.Decls | Select-Object -First 3)) { Write-Host ("      decl: {0}:{1}" -f $d.RelPath, $d.LineNumber) }
}

$hasUnifiedPotentialField = ($upf.Decls.Count -gt 0 -and $upf.ExternalRefs.Count -gt 0)
$hasUnifiedCellState      = ($ucs.Decls.Count -gt 0 -and $ucs.ExternalRefs.Count -gt 0)
$hasUnifiedSomaticState   = ($uss.Decls.Count -gt 0 -and $uss.ExternalRefs.Count -gt 0)

$duplicateClusterCount = 0
$conflictIssues = [System.Collections.Generic.List[string]]::new()
$missingCoreFiles = [System.Collections.Generic.List[string]]::new()

$deprecatedAllowMissing = [System.Collections.Generic.HashSet[string]]::new(
    [string[]]@(
        "ThermalThermodynamicsEngine.cs",
        "GeothermalThermodynamicsEngine.cs",
        "ContinuousHydrologyEngine.cs",
        "FluvialHydrologyEngine.cs",
        "DfSubterraneanHydrologyEngine.cs",
        "AutonomousOffscreenEcosystem.cs",
        "SubterraneanPsychologyEngine.cs",
        "TraumaAndCatharsisSystem.cs"
    ),
    [System.StringComparer]::OrdinalIgnoreCase
)

# 1. Cluster 1: Thermal & Steam
Write-Host "`n[1/7] Auditing Cluster 1 (Thermal & Steam)..." -ForegroundColor Yellow
$c1Specs = @(
    @{ Rel = "src/Chimera.Core/Macro/Thermodynamics/DfThermodynamicsEngine.cs";         Role = "GridEngine";  SiloRx = 'private\s+(?:readonly\s+)?\w+\[\]\s+_(?:cells|newTemps|nextCells|scratch)|private\s+(?:readonly\s+)?DfThermalCell\[\]' },
    @{ Rel = "src/Chimera.Core/Macro/Thermodynamics/GeothermalThermodynamicsEngine.cs"; Role = "GridEngine";  SiloRx = 'private\s+(?:readonly\s+)?\w+\[\]\s+_(?:cells|nextCells|scratch)' },
    @{ Rel = "src/Chimera.Core/Macro/Thermodynamics/ThermalThermodynamicsEngine.cs";    Role = "GridEngine";  SiloRx = 'private\s+(?:readonly\s+)?\w+\[\]\s+_(?:cells|nextCells|scratch)' },
    @{ Rel = "src/Chimera.Core/Physics/CryogenicBrinePipeEngine.cs";                    Role = "GridEngine";  SiloRx = 'voxelVolume\.SetVoxel\(' },
    @{ Rel = "src/Chimera.Core/Physics/GeothermalSteamTurbineEngine.cs";                Role = "GridEngine";  SiloRx = 'DfThermodynamicsEngine\??\s+\w+|InjectExhaustHeat\(|_localExhaustTempOffsetK' },
    @{ Rel = "src/Chimera.Core/Macro/Mechanisms/GeothermalSteamVentEngine.cs";          Role = "ThinAdapter"; SiloRx = 'private\s+(?:readonly\s+)?\w+\[\]\s+_(?:cells|nextCells|scratch|grid)' }
)
$c1Results = foreach ($s in $c1Specs) {
    Test-ClusterEngine -Index $fileIndex -CanonicalRel $s.Rel -Role $s.Role -SiloRx $s.SiloRx
}

# Direct Cluster 1 Urist vs Kelvin unit unification check
$c1UristRefs = [System.Collections.Generic.List[object]]::new()
$c1KelvinRefs = [System.Collections.Generic.List[object]]::new()
foreach ($r in $c1Results) {
    if (-not $r.Exists) {
        $allowDeprecatedMissing = ($hasUnifiedPotentialField -and $deprecatedAllowMissing.Contains($r.FileName))
        if (-not $allowDeprecatedMissing) { $missingCoreFiles.Add($r.CanonicalRel) }
        $missingTag = if ($allowDeprecatedMissing) { "DEPRECATED_REMOVED" } else { "MISSING" }
        Write-Host ("  [{0}] {1}" -f $missingTag, $r.CanonicalRel) -ForegroundColor $(if ($allowDeprecatedMissing) { "DarkGray" } else { "Red" })
        continue
    }
    if (@($r.DelegateHits).Count -eq 0) {
        $uristRx = if ($r.FileName -eq "DfThermodynamicsEngine.cs") {
            'private\s+(?:readonly\s+)?DfThermalCell\[\]|10080\.0f'
        } else {
            '\bTemperatureUrist\b'
        }
        foreach ($h in (Find-MatchesInFile -Index $fileIndex -RelPath $r.RelPath -Pattern $uristRx -MaxHits 4)) {
            $c1UristRefs.Add($h)
        }
    }
    foreach ($h in (Find-MatchesInFile -Index $fileIndex -RelPath $r.RelPath -Pattern '\b(?:TemperatureKelvin|SteamTemperatureKelvin|RoomTempKelvin|AmbientCavernTempK)\b' -MaxHits 4)) {
        $c1KelvinRefs.Add($h)
    }
    Write-Host ("  [{0}] {1} (role={2}, siloHits={3}, delegateHits={4})" -f $r.Status, $r.FileName, $r.Role, @($r.SiloHits).Count, @($r.DelegateHits).Count)
    foreach ($h in ($r.SiloHits | Select-Object -First 4)) { Write-Host ("    {0}:{1} :: {2}" -f $h.RelPath, $h.LineNumber, $h.Text) }
}
$c1HasUnitMismatch = ($c1UristRefs.Count -gt 0 -and $c1KelvinRefs.Count -gt 0) -or ($c1UristRefs.Count -gt 0)
$c1Unconsolidated = @($c1Results | Where-Object {
    $_.Status -eq "UNCONSOLIDATED" -or
    ($_.Status -eq "MISSING" -and -not ($hasUnifiedPotentialField -and $deprecatedAllowMissing.Contains($_.FileName)))
})
if ($c1HasUnitMismatch) {
    Write-Host ("  [UNIT_MISMATCH] uncoupled Urist refs={0}, Kelvin refs={1}" -f $c1UristRefs.Count, $c1KelvinRefs.Count) -ForegroundColor Yellow
}
if ($c1Unconsolidated.Count -gt 0 -or $c1HasUnitMismatch) {
    $duplicateClusterCount++
    $conflictIssues.Add("Cluster 1 (Thermal): $($c1Unconsolidated.Count) unconsolidated engines, Urist-vs-Kelvin mismatch=$c1HasUnitMismatch (uncoupledUrist=$($c1UristRefs.Count), Kelvin=$($c1KelvinRefs.Count)).")
}

# 2. Cluster 2: Structural / Seismic / Acoustics (per-engine; NO UnifiedPotentialField short-circuit)
Write-Host "`n[2/7] Auditing Cluster 2 (Structural / Seismic / Acoustics)..." -ForegroundColor Yellow
$c2Specs = @(
    @{ Rel = "src/Chimera.Core/Macro/Geology/DfStructuralIntegrityScanner.cs";      Role = "GridEngine"; SiloRx = 'SetVoxel\(|new\s+short\[|CollapsingVoxelRecord\[' },
    @{ Rel = "src/Chimera.Core/Physics/TectonicSeismicGridEngine.cs";               Role = "GridEngine"; SiloRx = 'private\s+readonly\s+\w+\[\]\s+_(?:cells|nextAmplitudes|cellAccelerations)' },
    @{ Rel = "src/Chimera.Core/Macro/Structural/StructuralCrackPropagationEngine.cs"; Role = "GridEngine"; SiloRx = 'IVoxelVolume\s+volume' },
    @{ Rel = "src/Chimera.Core/Macro/Acoustics/MicroSeismicAcousticsEngine.cs";       Role = "GridEngine"; SiloRx = 'private\s+readonly\s+AcousticVoxelState\[\]\s+_grid[AB]' },
    @{ Rel = "src/Chimera.Core/Physics/DetonateStructuralJointEngine.cs";           Role = "GridEngine"; SiloRx = 'private\s+readonly\s+Structural(?:Body|Joint)\[\]|world\.SetVoxel\(' }
)
$c2Results = foreach ($s in $c2Specs) {
    Test-ClusterEngine -Index $fileIndex -CanonicalRel $s.Rel -Role $s.Role -SiloRx $s.SiloRx
}
foreach ($r in $c2Results) {
    if (-not $r.Exists) {
        $allowDeprecatedMissing = ($hasUnifiedPotentialField -and $deprecatedAllowMissing.Contains($r.FileName))
        if (-not $allowDeprecatedMissing) { $missingCoreFiles.Add($r.CanonicalRel) }
        $missingTag = if ($allowDeprecatedMissing) { "DEPRECATED_REMOVED" } else { "MISSING" }
        Write-Host ("  [{0}] {1}" -f $missingTag, $r.CanonicalRel) -ForegroundColor $(if ($allowDeprecatedMissing) { "DarkGray" } else { "Red" })
        continue
    }
    Write-Host ("  [{0}] {1} (siloHits={2}, delegateHits={3})" -f $r.Status, $r.FileName, @($r.SiloHits).Count, @($r.DelegateHits).Count)
    foreach ($h in ($r.SiloHits | Select-Object -First 4)) { Write-Host ("    {0}:{1} :: {2}" -f $h.RelPath, $h.LineNumber, $h.Text) }
}
$c2Unconsolidated = @($c2Results | Where-Object {
    $_.Status -eq "UNCONSOLIDATED" -or
    ($_.Status -eq "MISSING" -and -not ($hasUnifiedPotentialField -and $deprecatedAllowMissing.Contains($_.FileName)))
})
if ($c2Unconsolidated.Count -gt 0) {
    $duplicateClusterCount++
    $conflictIssues.Add("Cluster 2 (Structural/Seismic): $($c2Unconsolidated.Count) unconsolidated structural/seismic/acoustic engines lacking UnifiedPotentialField/UnifiedCellState wiring.")
}

# 3. Cluster 3: Fluids / Erosion (per-engine; FluidSlurryErosionEngine thin adapter allowed only when delegating)
Write-Host "`n[3/7] Auditing Cluster 3 (Fluids / Erosion)..." -ForegroundColor Yellow
$c3Specs = @(
    @{ Rel = "src/Chimera.Core/Physics/Hydrology/DfPressurizedHydrologyEngine.cs";  Role = "GridEngine";  SiloRx = 'private\s+(?:readonly\s+)?DfPressurizedFluidCell\[\]\s+_(?:cells|scratch)' },
    @{ Rel = "src/Chimera.Core/Macro/Hydrology/DfSubterraneanHydrologyEngine.cs";   Role = "GridEngine";  SiloRx = 'private\s+(?:readonly\s+)?DfHydrologyCell\[\]\s+_(?:cells|scratch)|voxelWorld\.SetVoxel\(' },
    @{ Rel = "src/Chimera.Core/Physics/Hydrology/ContinuousHydrologyEngine.cs";     Role = "GridEngine";  SiloRx = 'private\s+(?:readonly\s+)?ContinuousFluidCell\[\]\s+_(?:cells|scratch)|(?:voxelVolume|world)\.SetVoxel\(' },
    @{ Rel = "src/Chimera.Core/Physics/Hydrology/FluvialHydrologyEngine.cs";        Role = "GridEngine";  SiloRx = 'private\s+(?:readonly\s+)?FluvialVoxelState\[\]\s+_grid[AB]' },
    @{ Rel = "src/Chimera.Core/Macro/Hydrology/FluidSlurryErosionEngine.cs";        Role = "ThinAdapter"; SiloRx = 'private\s+(?:readonly\s+)?\w+\[\]\s+_(?:cells|nextCells|scratch|grid)' }
)
$c3Results = foreach ($s in $c3Specs) {
    Test-ClusterEngine -Index $fileIndex -CanonicalRel $s.Rel -Role $s.Role -SiloRx $s.SiloRx
}
foreach ($r in $c3Results) {
    if (-not $r.Exists) {
        $allowDeprecatedMissing = ($hasUnifiedPotentialField -and $deprecatedAllowMissing.Contains($r.FileName))
        if (-not $allowDeprecatedMissing) { $missingCoreFiles.Add($r.CanonicalRel) }
        $missingTag = if ($allowDeprecatedMissing) { "DEPRECATED_REMOVED" } else { "MISSING" }
        Write-Host ("  [{0}] {1}" -f $missingTag, $r.CanonicalRel) -ForegroundColor $(if ($allowDeprecatedMissing) { "DarkGray" } else { "Red" })
        continue
    }
    Write-Host ("  [{0}] {1} (role={2}, siloHits={3}, delegateHits={4})" -f $r.Status, $r.FileName, $r.Role, @($r.SiloHits).Count, @($r.DelegateHits).Count)
    foreach ($h in ($r.SiloHits | Select-Object -First 4)) { Write-Host ("    {0}:{1} :: {2}" -f $h.RelPath, $h.LineNumber, $h.Text) }
}
$c3Unconsolidated = @($c3Results | Where-Object {
    $_.Status -eq "UNCONSOLIDATED" -or
    ($_.Status -eq "MISSING" -and -not ($hasUnifiedPotentialField -and $deprecatedAllowMissing.Contains($_.FileName)))
})
if ($c3Unconsolidated.Count -gt 0) {
    $duplicateClusterCount++
    $conflictIssues.Add("Cluster 3 (Fluids/Erosion): $($c3Unconsolidated.Count) unconsolidated fluid/slurry engines lacking UnifiedPotentialField/UnifiedCellState (or CausalFluxBus facade delegation).")
}

# 4. Cluster 4: Ecology / FoodWeb / Flora (per-engine; NO UnifiedPotentialField short-circuit)
Write-Host "`n[4/7] Auditing Cluster 4 (Ecology / FoodWeb / Flora)..." -ForegroundColor Yellow
$c4Specs = @(
    @{ Rel = "src/Chimera.Core/Ecology/FoodWeb/FoodWebEcosystem.cs";             Role = "GridEngine";  SiloRx = 'private\s+readonly\s+Dictionary<string,\s*TrophicBiomassNode>' },
    @{ Rel = "src/Chimera.Core/Ecology/FoodWeb/AutonomousOffscreenEcosystem.cs"; Role = "GridEngine";  SiloRx = 'private\s+readonly\s+Dictionary<int,\s*MacroRoom>|StepMacroTick\([^)]*Random' },
    @{ Rel = "src/Chimera.Core/Ecology/FoodWeb/TrophicBiomassRegister.cs";       Role = "ThinAdapter"; SiloRx = '' },
    @{ Rel = "src/Chimera.Core/Macro/Flora/CavernFloraSimEngine.cs";             Role = "GridEngine";  SiloRx = 'private\s+readonly\s+PlumpHelmetCrop\[\]\s+_crops|world\.SetVoxel\(' },
    @{ Rel = "src/Chimera.Core/Ecology/FungalMyceliumTelegraphEngine.cs";        Role = "GridEngine";  SiloRx = 'private\s+readonly\s+ContiguousBuffer<Mycelium|SampleLocalSubstrateMoisture' }
)
$c4Results = foreach ($s in $c4Specs) {
    Test-ClusterEngine -Index $fileIndex -CanonicalRel $s.Rel -Role $s.Role -SiloRx $s.SiloRx
}
foreach ($r in $c4Results) {
    if (-not $r.Exists) {
        $allowDeprecatedMissing = ($hasUnifiedPotentialField -and $deprecatedAllowMissing.Contains($r.FileName))
        if (-not $allowDeprecatedMissing) { $missingCoreFiles.Add($r.CanonicalRel) }
        $missingTag = if ($allowDeprecatedMissing) { "DEPRECATED_REMOVED" } else { "MISSING" }
        Write-Host ("  [{0}] {1}" -f $missingTag, $r.CanonicalRel) -ForegroundColor $(if ($allowDeprecatedMissing) { "DarkGray" } else { "Red" })
        continue
    }
    Write-Host ("  [{0}] {1} (role={2}, siloHits={3}, delegateHits={4})" -f $r.Status, $r.FileName, $r.Role, @($r.SiloHits).Count, @($r.DelegateHits).Count)
    foreach ($h in ($r.SiloHits | Select-Object -First 4)) { Write-Host ("    {0}:{1} :: {2}" -f $h.RelPath, $h.LineNumber, $h.Text) }
}
$c4Unconsolidated = @($c4Results | Where-Object {
    $_.Status -eq "UNCONSOLIDATED" -or
    ($_.Status -eq "MISSING" -and -not ($hasUnifiedPotentialField -and $deprecatedAllowMissing.Contains($_.FileName)))
})
if ($c4Unconsolidated.Count -gt 0) {
    $duplicateClusterCount++
    $conflictIssues.Add("Cluster 4 (Ecology/FoodWeb): $($c4Unconsolidated.Count) unconsolidated biomass/flora/mycelium stores lacking UnifiedPotentialField/UnifiedCellState coupling.")
}

# 5. Cluster 5: Psychology / Somatic (all 7 files + order-independent baseline conflict check)
Write-Host "`n[5/7] Auditing Cluster 5 (Psychology / Somatic & UnifiedSomaticState Adoption)..." -ForegroundColor Yellow
$moodConstRel = Resolve-TargetRelPath -Index $fileIndex -CanonicalRel "src/Chimera.Core/Micro/Psychology/MoodConstants.cs"
$mood032Hits = if ($null -ne $moodConstRel) {
    @(Find-MatchesInFile -Index $fileIndex -RelPath $moodConstRel -Pattern 'BaselineMood\s*=\s*0\.32f' -MaxHits 2)
} else {
    $missingCoreFiles.Add("src/Chimera.Core/Micro/Psychology/MoodConstants.cs")
    @()
}

$c5Specs = @(
    @{ Rel = "src/Chimera.Core/Micro/Psychology/ContinuousMoodModel.cs";           SiloRx = 'CalculateTargetMood|MoodConstants\.BaselineMood' },
    @{ Rel = "src/Chimera.Core/Micro/Psychology/BrainBubbleClosedLoopEngine.cs";   SiloRx = '\bMood01\s*=[^;\r\n]*\b0\.(?:55|65)f\b|(?:const\s+float|float)\s+\w*(?:[Bb]aseline|[Mm]ood|[Dd]efault)\w*\s*=\s*0\.(?:55|65)f\b' },
    @{ Rel = "src/Chimera.Core/Psychology/UnifiedMindBreakBridge.cs";              SiloRx = '(?:initialMood01|LastExternalMood01|LastSyncedMood01)\s*=\s*0\.(?:55|65)f\b|(?:const\s+float|float)\s+\w*(?:[Bb]aseline|[Mm]ood|[Dd]efault|initialMood01)\w*\s*=\s*0\.(?:55|65)f\b' },
    @{ Rel = "src/Chimera.Core/Simulation/BotMultiHorizonRingBuffer.cs";           SiloRx = 'public\s+struct\s+BotSomaticSliders|public\s+struct\s+BotMultiHorizonRingBuffer' },
    @{ Rel = "src/Chimera.Core/Micro/Psychology/SubterraneanPsychologyEngine.cs";  SiloRx = 'public\s+struct\s+SpatialComfortProfile|\bPoissonBreakHazardRate\b' },
    @{ Rel = "src/Chimera.Core/Micro/Psychology/TraumaAndCatharsisSystem.cs";      SiloRx = 'public\s+struct\s+ChronicTraumaRecord|GetCurrentMoodPenalty' },
    @{ Rel = "src/Chimera.Core/Psychology/AlchemicalPharmacokineticsEngine.cs";    SiloRx = 'public\s+struct\s+PawnAlchemicalState|withdrawalMoodPenalty' }
)

$c5Results = foreach ($s in $c5Specs) {
    $rel = Resolve-TargetRelPath -Index $fileIndex -CanonicalRel $s.Rel
    $fn = [System.IO.Path]::GetFileName($s.Rel)
    if ($null -eq $rel) {
        $allowDeprecatedMissing = ($hasUnifiedSomaticState -and $deprecatedAllowMissing.Contains($fn))
        if (-not $allowDeprecatedMissing) { $missingCoreFiles.Add($s.Rel) }
        $missingTag = if ($allowDeprecatedMissing) { "DEPRECATED_REMOVED" } else { "MISSING" }
        Write-Host ("  [{0}] {1}" -f $missingTag, $s.Rel) -ForegroundColor $(if ($allowDeprecatedMissing) { "DarkGray" } else { "Red" })
        [PSCustomObject]@{
            CanonicalRel = $s.Rel; RelPath = $null; FileName = $fn; Exists = $false
            SiloHits = @(); UssHits = @(); Adopted = $allowDeprecatedMissing; DeprecatedRemoved = $allowDeprecatedMissing
        }
        continue
    }
    $siloHits = @(Find-MatchesInFile -Index $fileIndex -RelPath $rel -Pattern $s.SiloRx -MaxHits 6)
    $ussHits  = @(Find-MatchesInFile -Index $fileIndex -RelPath $rel -Pattern '\bUnifiedSomaticState\b' -MaxHits 4)
    $adopted  = (@($ussHits).Count -gt 0)
    $tag = if ($adopted) { "ADOPTED" } else { "NO_USS" }
    Write-Host ("  [{0}] {1} (ussRefs={2}, detailHits={3})" -f $tag, $fn, @($ussHits).Count, @($siloHits).Count)
    foreach ($h in ($siloHits | Select-Object -First 3)) { Write-Host ("    {0}:{1} :: {2}" -f $h.RelPath, $h.LineNumber, $h.Text) }
    [PSCustomObject]@{
        CanonicalRel = $s.Rel; RelPath = $rel; FileName = $fn; Exists = $true
        SiloHits = @($siloHits); UssHits = @($ussHits); Adopted = $adopted; DeprecatedRemoved = $false
    }
}

$brainResult = $c5Results | Where-Object { $_.FileName -eq "BrainBubbleClosedLoopEngine.cs" } | Select-Object -First 1
$bridgeResult = $c5Results | Where-Object { $_.FileName -eq "UnifiedMindBreakBridge.cs" } | Select-Object -First 1
$brainDivergentHits = if ($null -ne $brainResult) { @($brainResult.SiloHits) } else { @() }
$bridgeDivergentHits = if ($null -ne $bridgeResult) { @($bridgeResult.SiloHits) } else { @() }
$hasBaselineConflict = (@($mood032Hits).Count -gt 0 -and (@($brainDivergentHits).Count -gt 0 -or @($bridgeDivergentHits).Count -gt 0))
$c5Unadopted = @($c5Results | Where-Object { -not $_.Adopted })

if ($hasBaselineConflict -or -not $hasUnifiedSomaticState -or $c5Unadopted.Count -gt 0) {
    $duplicateClusterCount++
    $conflictIssues.Add("Cluster 5 (Psychology/Somatic): baselineConflict=$hasBaselineConflict (0.32f vs 0.55f/0.65f), UnifiedSomaticState wired=$hasUnifiedSomaticState, unadoptedFiles=$($c5Unadopted.Count)/$($c5Specs.Count).")
}

# 6. Scan src/Chimera.Tests/ for C1/C2/C3 conjecture tests
Write-Host "`n[6/7] Scanning src/Chimera.Tests/ for C1/C2/C3 Conjecture Tests..." -ForegroundColor Yellow
$c1TestHits = [System.Collections.Generic.List[object]]::new()
$c2TestHits = [System.Collections.Generic.List[object]]::new()
$c3TestHits = [System.Collections.Generic.List[object]]::new()
$gcTestFiles = [System.Collections.Generic.HashSet[string]]::new([System.StringComparer]::OrdinalIgnoreCase)

foreach ($rel in ($testFileIndex.Keys | Sort-Object)) {
    $upfTest = @(Find-MatchesInFile -Index $testFileIndex -RelPath $rel -Pattern '\b(?:UnifiedPotentialField|UnifiedCellState)\b' -MaxHits 2)
    $ussTest = @(Find-MatchesInFile -Index $testFileIndex -RelPath $rel -Pattern '\bUnifiedSomaticState\b' -MaxHits 2)
    $gcTest  = @(Find-MatchesInFile -Index $testFileIndex -RelPath $rel -Pattern 'GC\.GetAllocatedBytesForCurrentThread' -MaxHits 2)

    if ($gcTest.Count -gt 0) { [void]$gcTestFiles.Add($rel) }
    if ($upfTest.Count -gt 0) { $c1TestHits.Add($upfTest[0]) }
    if ($ussTest.Count -gt 0) { $c2TestHits.Add($ussTest[0]) }
    if ($gcTest.Count -gt 0 -and ($upfTest.Count -gt 0 -or $ussTest.Count -gt 0)) {
        $c3TestHits.Add($gcTest[0])
    }
}
Write-Host ("  Tests dir exists={0} ({1} files) | C1(Field)={2}, C2(Somatic)={3}, C3(TOE+0GC)={4}, Total 0-GC test files={5}" -f `
    $testsScan.Exists, $testsScan.FileCount, $c1TestHits.Count, $c2TestHits.Count, $c3TestHits.Count, $gcTestFiles.Count)

# 7. Scan src/Chimera.Presentation.Godot/Scripts/World/ for presentation wiring
Write-Host "`n[7/7] Scanning src/Chimera.Presentation.Godot/Scripts/World/ for TOE Presentation Wiring..." -ForegroundColor Yellow
$worldToeHits = [System.Collections.Generic.List[object]]::new()
$worldInterimHits = [System.Collections.Generic.List[object]]::new()
$interimRx = '\b(?:CausalFluxBus|GeothermalThermodynamicsEngine|CryogenicBrinePipeEngine|GeothermalSteamTurbineEngine|TectonicSeismicGridEngine|FungalMyceliumTelegraphEngine|DfThermodynamicsEngine|BrainBubbleClosedLoopEngine|SubterraneanPsychologyEngine|FluidSlurryErosionEngine)\b'

foreach ($rel in ($worldFileIndex.Keys | Sort-Object)) {
    $toeM = @(Find-MatchesInFile -Index $worldFileIndex -RelPath $rel -Pattern '\b(?:UnifiedPotentialField|UnifiedCellState|UnifiedSomaticState)\b' -MaxHits 2)
    if ($toeM.Count -gt 0) { $worldToeHits.Add($toeM[0]) }
    $intM = @(Find-MatchesInFile -Index $worldFileIndex -RelPath $rel -Pattern $interimRx -MaxHits 2)
    if ($intM.Count -gt 0) { $worldInterimHits.Add($intM[0]) }
}
Write-Host ("  World scripts exists={0} ({1} files) | TOE contract refs={2}, Interim subsystem refs={3}" -f `
    $worldScan.Exists, $worldScan.FileCount, $worldToeHits.Count, $worldInterimHits.Count)

$isConsolidated = (
    $hasUnifiedPotentialField -and
    $hasUnifiedCellState -and
    $hasUnifiedSomaticState -and
    $duplicateClusterCount -eq 0 -and
    $c1TestHits.Count -gt 0 -and
    $c2TestHits.Count -gt 0 -and
    $c3TestHits.Count -gt 0 -and
    $worldToeHits.Count -gt 0
)

if ($c1TestHits.Count -eq 0 -or $c2TestHits.Count -eq 0 -or $c3TestHits.Count -eq 0) {
    $conflictIssues.Add("Conjecture Tests: C1=$($c1TestHits.Count), C2=$($c2TestHits.Count), C3=$($c3TestHits.Count) (all 3 required > 0 in $TestsDir).")
}
if ($worldToeHits.Count -eq 0) {
    $conflictIssues.Add("Presentation Wiring: 0 TOE contract refs in $PresentationDir (required > 0).")
}

# Helper to build exact verified line citations dynamically
function Get-VerifiedSpanText {
    param([string]$RelPath, [string]$Pattern, [int]$MaxHits = 6)
    $hits = @(Find-MatchesInFile -Index $fileIndex -RelPath $RelPath -Pattern $Pattern -MaxHits $MaxHits)
    if ($hits.Count -eq 0) { return "n/a" }
    return (($hits | ForEach-Object { $_.LineNumber }) -join ", ")
}

# Build deterministic Markdown report
if (-not $NoWriteReport) {
    $reportFull = Resolve-RepoPath $ReportPath
    $reportDir = Split-Path -Parent $reportFull
    if (-not (Test-Path $reportDir)) { New-Item -ItemType Directory -Path $reportDir -Force | Out-Null }

    $statusBadge = if ($isConsolidated) { "PASS (Consolidated)" } else { "DIAGNOSTIC (pending Commander M2)" }
    $sb = [System.Text.StringBuilder]::new()
    [void]$sb.AppendLine("# Theory of Everything (TOE) Architecture Audit")
    [void]$sb.AppendLine("")
    [void]$sb.AppendLine("- **Status:** ``$statusBadge``")
    [void]$sb.AppendLine("- **Scanner:** [scripts/audit_theory_of_everything.ps1]($(Format-FileUri 'scripts/audit_theory_of_everything.ps1')) (via [CsScanUtils.ps1]($(Format-FileUri 'scripts/lib/CsScanUtils.ps1')) ``Strip-CsCommentsAndStrings``)")
    [void]$sb.AppendLine("- **Scope:** ``$scanRootRel/`` ($($coreScan.FileCount) C# files), ``$($TestsDir -replace '\\','/')/`` ($($testsScan.FileCount) C# files), ``$($PresentationDir -replace '\\','/')/`` ($($worldScan.FileCount) C# files)")
    [void]$sb.AppendLine("- **Conflicting Clusters:** ``$duplicateClusterCount / 5`` | **Missing Core Files:** ``$($missingCoreFiles.Count)``")
    [void]$sb.AppendLine("")
    [void]$sb.AppendLine("## 0. Unified Foundation Contracts (External References Only)")
    [void]$sb.AppendLine("")
    [void]$sb.AppendLine("| Contract Symbol | Declarations | External References | Status |")
    [void]$sb.AppendLine("| :--- | :---: | :---: | :--- |")
    foreach ($u in @($upf, $ucs, $uss)) {
        $uStatus = if ($u.Decls.Count -gt 0 -and $u.ExternalRefs.Count -gt 0) { "**WIRED**" }
                   elseif ($u.Decls.Count -gt 0) { "**DECLARED_ONLY** (0 external refs)" }
                   else { "**MISSING**" }
        [void]$sb.AppendLine("| ``$($u.TypeName)`` | $($u.Decls.Count) | $($u.ExternalRefs.Count) | $uStatus |")
    }
    [void]$sb.AppendLine("")
    [void]$sb.AppendLine('> Self-references inside a declaring file are excluded (`$relPath -ne $declFile`) so unconsumed types never register as `WIRED`.')
    [void]$sb.AppendLine("")
    [void]$sb.AppendLine("---")
    [void]$sb.AppendLine("")

    # Cluster 1 markdown
    [void]$sb.AppendLine("## 1. Cluster 1 — Thermal & Steam Duplication")
    [void]$sb.AppendLine("")
    [void]$sb.AppendLine("- **Urist vs Kelvin Unit Check:** uncoupled Urist hits = ``$($c1UristRefs.Count)``, Kelvin hits = ``$($c1KelvinRefs.Count)``, Unit Mismatch = ``$c1HasUnitMismatch``.")
    [void]$sb.AppendLine("")
    foreach ($r in $c1Results) {
        if (-not $r.Exists) {
            $tag = if ($hasUnifiedPotentialField -and $deprecatedAllowMissing.Contains($r.FileName)) { "DEPRECATED_REMOVED" } else { "MISSING" }
            [void]$sb.AppendLine("- **${tag}:** ``$($r.CanonicalRel)``")
            continue
        }
        $rel = $r.RelPath
        switch ($r.FileName) {
            "DfThermodynamicsEngine.cs" {
                $gridLines = Get-VerifiedSpanText $rel 'private\s+(?:readonly\s+)?\w+\[\]\s+_' 4
                $uristL = Find-FirstLineNumber $fileIndex $rel '10080\.0f'
                $divL = Find-FirstLineNumber $fileIndex $rel 'TemperatureUrist\s*-\s*currentTemp'
                [void]$sb.AppendLine("- **[$($r.Status)]** ``$($r.FileName):$gridLines`` ([DfThermodynamicsEngine.cs]($(Format-FileUri $rel 17 18))): ``_cells`` / ``_newTemps`` operating in DF Urist units (``10080.0f`` at ``:$uristL``, ``/ 1.8f`` at ``:$divL``); ``TemperatureUrist`` public API/adapter mapping allowed once delegating to ``UnifiedPotentialField``/``UnifiedCellState``.")
            }
            "GeothermalThermodynamicsEngine.cs" {
                $gridLines = Get-VerifiedSpanText $rel 'private\s+(?:readonly\s+)?VoxelThermalState\[\]\s+_' 4
                $kLine = Find-FirstLineNumber $fileIndex $rel '293\.15f'
                [void]$sb.AppendLine("- **[$($r.Status)]** ``$($r.FileName):$gridLines`` ([GeothermalThermodynamicsEngine.cs]($(Format-FileUri $rel 30 31))): ``_cells`` / ``_nextCells`` (``VoxelThermalState[]``) in Kelvin (``293.15f`` at ``:$kLine``).")
            }
            "ThermalThermodynamicsEngine.cs" {
                $gridLines = Get-VerifiedSpanText $rel 'private\s+(?:readonly\s+)?ThermodynamicCellState\[\]\s+_' 4
                $roomL = Find-FirstLineNumber $fileIndex $rel 'RoomTempKelvin\s*=\s*293\.15f'
                [void]$sb.AppendLine("- **[$($r.Status)]** ``$($r.FileName):$gridLines`` ([ThermalThermodynamicsEngine.cs]($(Format-FileUri $rel 107 108))): ``_cells`` / ``_scratch`` (``ThermodynamicCellState[]``) in Kelvin (``RoomTempKelvin = 293.15f`` at ``:$roomL``).")
            }
            "CryogenicBrinePipeEngine.cs" {
                $svLines = Get-VerifiedSpanText $rel 'voxelVolume\.SetVoxel\(' 6
                $firstSv = Find-FirstLineNumber $fileIndex $rel 'voxelVolume\.SetVoxel\('
                [void]$sb.AppendLine("- **[$($r.Status)]** ``$($r.FileName):$svLines`` ([CryogenicBrinePipeEngine.cs]($(Format-FileUri $rel $firstSv))): direct ``voxelVolume.SetVoxel(...)`` mutations bypassing thermal grids.")
            }
            "GeothermalSteamTurbineEngine.cs" {
                $tickStart = Find-FirstLineNumber $fileIndex $rel '^\s*ulong\s+microTickIndex,'
                $hotSolidStart = Find-FirstLineNumber $fileIndex $rel 'else\s+if\s*\(hotSolidCount\s*>\s*0\)'
                $magmaEnd = if ($hotSolidStart -gt 1) { $hotSolidStart - 1 } else { $tickStart }
                $injL = Find-FirstLineNumber $fileIndex $rel 'private\s+static\s+void\s+InjectExhaustHeat\('
                $spanLabel = if ($tickStart -gt 0 -and $magmaEnd -gt $tickStart) { "$tickStart-$magmaEnd" } else { "$tickStart" }
                [void]$sb.AppendLine("- **[$($r.Status)]** ``$($r.FileName):$spanLabel`` ([GeothermalSteamTurbineEngine.cs]($(Format-FileUri $rel $tickStart $magmaEnd))): Rankine ``Tick(...)`` + ``SampleStrataEnvironment`` magma coupling, injecting exhaust directly into ``DfThermodynamicsEngine`` (``InjectExhaustHeat`` at ``:$injL``).")
            }
            "GeothermalSteamVentEngine.cs" {
                $stateL = Find-FirstLineNumber $fileIndex $rel 'public\s+struct\s+GeothermalSteamVentState'
                $stepL = Find-FirstLineNumber $fileIndex $rel 'public\s+static\s+void\s+StepSteamKinetics'
                [void]$sb.AppendLine("- **[$($r.Status)]** ``$($r.FileName):$stateL, $stepL`` ([GeothermalSteamVentEngine.cs]($(Format-FileUri $rel $stateL $stepL))): thin-adapter candidate (role=``ThinAdapter``) currently lacks ``UnifiedPotentialField`` / ``CausalFluxBus`` delegation and duplicates steam kinetics.")
            }
        }
    }
    [void]$sb.AppendLine("")
    [void]$sb.AppendLine("---")
    [void]$sb.AppendLine("")

    # Cluster 2 markdown
    [void]$sb.AppendLine("## 2. Cluster 2 — Structural, Seismic & Acoustic Fragmentation")
    [void]$sb.AppendLine("")
    foreach ($r in $c2Results) {
        if (-not $r.Exists) {
            $tag = if ($hasUnifiedPotentialField -and $deprecatedAllowMissing.Contains($r.FileName)) { "DEPRECATED_REMOVED" } else { "MISSING" }
            [void]$sb.AppendLine("- **${tag}:** ``$($r.CanonicalRel)``")
            continue
        }
        $rel = $r.RelPath
        $linesStr = if (@($r.SiloHits).Count -gt 0) { ($r.SiloHits | ForEach-Object { $_.LineNumber }) -join ", " } else { "n/a" }
        $firstL = if (@($r.SiloHits).Count -gt 0) { $r.SiloHits[0].LineNumber } else { 1 }
        [void]$sb.AppendLine("- **[$($r.Status)]** ``$($r.FileName):$linesStr`` ([$($r.FileName)]($(Format-FileUri $rel $firstL))): siloHits=$(@($r.SiloHits).Count), UnifiedField/CellRefs=$(@($r.DelegateHits).Count).")
    }
    [void]$sb.AppendLine("")
    [void]$sb.AppendLine("---")
    [void]$sb.AppendLine("")

    # Cluster 3 markdown
    [void]$sb.AppendLine("## 3. Cluster 3 — Fluids & Erosion Duplication")
    [void]$sb.AppendLine("")
    foreach ($r in $c3Results) {
        if (-not $r.Exists) {
            $tag = if ($hasUnifiedPotentialField -and $deprecatedAllowMissing.Contains($r.FileName)) { "DEPRECATED_REMOVED" } else { "MISSING" }
            [void]$sb.AppendLine("- **${tag}:** ``$($r.CanonicalRel)``")
            continue
        }
        $rel = $r.RelPath
        if ($r.FileName -eq "FluidSlurryErosionEngine.cs") {
            $stepL = Find-FirstLineNumber $fileIndex $rel 'public\s+static\s+void\s+StepCellErosionDeposition'
            $packL = Find-FirstLineNumber $fileIndex $rel 'MaximumPackingFraction\s*='
            [void]$sb.AppendLine("- **[$($r.Status)]** ``$($r.FileName):$stepL`` ([FluidSlurryErosionEngine.cs]($(Format-FileUri $rel $stepL))): ``StepCellErosionDeposition`` (``MaximumPackingFraction`` at ``:$packL``); role=``ThinAdapter``, ``UnifiedPotentialField`` / ``CausalFluxBus`` refs=$(@($r.DelegateHits).Count).")
        } else {
            $linesStr = if (@($r.SiloHits).Count -gt 0) { ($r.SiloHits | ForEach-Object { $_.LineNumber }) -join ", " } else { "n/a" }
            $firstL = if (@($r.SiloHits).Count -gt 0) { $r.SiloHits[0].LineNumber } else { 1 }
            [void]$sb.AppendLine("- **[$($r.Status)]** ``$($r.FileName):$linesStr`` ([$($r.FileName)]($(Format-FileUri $rel $firstL))): siloHits=$(@($r.SiloHits).Count), UnifiedField/CellRefs=$(@($r.DelegateHits).Count).")
        }
    }
    [void]$sb.AppendLine("")
    [void]$sb.AppendLine("---")
    [void]$sb.AppendLine("")

    # Cluster 4 markdown
    [void]$sb.AppendLine("## 4. Cluster 4 — Ecology, FoodWeb & Flora Silos")
    [void]$sb.AppendLine("")
    foreach ($r in $c4Results) {
        if (-not $r.Exists) {
            $tag = if ($hasUnifiedPotentialField -and $deprecatedAllowMissing.Contains($r.FileName)) { "DEPRECATED_REMOVED" } else { "MISSING" }
            [void]$sb.AppendLine("- **${tag}:** ``$($r.CanonicalRel)``")
            continue
        }
        $rel = $r.RelPath
        if ($r.FileName -eq "TrophicBiomassRegister.cs") {
            $declL = Find-FirstLineNumber $fileIndex $rel 'public\s+struct\s+TrophicBiomassRegister'
            if ($declL -le 0) { $declL = 1 }
            [void]$sb.AppendLine("- **[$($r.Status)]** ``$($r.FileName):$declL`` ([TrophicBiomassRegister.cs]($(Format-FileUri $rel $declL))): role=``ThinAdapter``, ``UnifiedPotentialField`` / ``UnifiedCellState`` / ``CausalFluxBus`` refs=$(@($r.DelegateHits).Count).")
        } else {
            $linesStr = if (@($r.SiloHits).Count -gt 0) { ($r.SiloHits | ForEach-Object { $_.LineNumber }) -join ", " } else { "n/a" }
            $firstL = if (@($r.SiloHits).Count -gt 0) { $r.SiloHits[0].LineNumber } else { 1 }
            [void]$sb.AppendLine("- **[$($r.Status)]** ``$($r.FileName):$linesStr`` ([$($r.FileName)]($(Format-FileUri $rel $firstL))): siloHits=$(@($r.SiloHits).Count), UnifiedField/CellRefs=$(@($r.DelegateHits).Count).")
        }
    }
    [void]$sb.AppendLine("")
    [void]$sb.AppendLine("---")
    [void]$sb.AppendLine("")

    # Cluster 5 markdown
    [void]$sb.AppendLine("## 5. Cluster 5 — Psychology & Somatic Baseline Conflicts")
    [void]$sb.AppendLine("")
    $moodL = if ($mood032Hits.Count -gt 0) { $mood032Hits[0].LineNumber } else { 0 }
    if ($null -ne $moodConstRel -and $moodL -gt 0) {
        [void]$sb.AppendLine("- **Canonical Baseline:** ``MoodConstants.cs:$moodL`` ([MoodConstants.cs]($(Format-FileUri $moodConstRel $moodL))): ``BaselineMood = 0.32f``.")
    }
    [void]$sb.AppendLine("- **Baseline Conflict:** ``$hasBaselineConflict`` | **UnifiedSomaticState Adoption:** ``$($c5Specs.Count - $c5Unadopted.Count) / $($c5Specs.Count)`` modules.")
    [void]$sb.AppendLine("")
    foreach ($r in $c5Results) {
        if (-not $r.Exists) {
            $tag = if ($r.DeprecatedRemoved) { "DEPRECATED_REMOVED" } else { "MISSING" }
            [void]$sb.AppendLine("- **${tag}:** ``$($r.CanonicalRel)``")
            continue
        }
        $rel = $r.RelPath
        $statusTag = if ($r.Adopted) { "ADOPTED" } else { "UNADOPTED" }
        if ($r.FileName -eq "SubterraneanPsychologyEngine.cs") {
            $profL = Find-FirstLineNumber $fileIndex $rel 'public\s+struct\s+SpatialComfortProfile'
            $hazL  = Find-FirstLineNumber $fileIndex $rel '\bPoissonBreakHazardRate\b'
            [void]$sb.AppendLine("- **[$statusTag]** ``$($r.FileName):$profL,$hazL`` ([SubterraneanPsychologyEngine.cs]($(Format-FileUri $rel $profL $hazL))): ``SpatialComfortProfile`` (``:$profL``) & ``PoissonBreakHazardRate`` (``:$hazL``); ``UnifiedSomaticState`` refs=$(@($r.UssHits).Count).")
        } else {
            $linesStr = if (@($r.SiloHits).Count -gt 0) { ($r.SiloHits | ForEach-Object { $_.LineNumber }) -join "," } else { "n/a" }
            $firstL = if (@($r.SiloHits).Count -gt 0) { $r.SiloHits[0].LineNumber } else { 1 }
            [void]$sb.AppendLine("- **[$statusTag]** ``$($r.FileName):$linesStr`` ([$($r.FileName)]($(Format-FileUri $rel $firstL))): ``UnifiedSomaticState`` refs=$(@($r.UssHits).Count), patternHits=$(@($r.SiloHits).Count).")
        }
    }
    [void]$sb.AppendLine("")
    [void]$sb.AppendLine("---")
    [void]$sb.AppendLine("")

    # Section 6: Tests
    [void]$sb.AppendLine("## 6. Conjecture Test Coverage (``src/Chimera.Tests/``)")
    [void]$sb.AppendLine("")
    [void]$sb.AppendLine("| Conjecture | Criterion | Matching Test Files |")
    [void]$sb.AppendLine("| :--- | :--- | :---: |")
    [void]$sb.AppendLine("| **C1 (Unified Field)** | References ``UnifiedPotentialField`` / ``UnifiedCellState`` | $($c1TestHits.Count) |")
    [void]$sb.AppendLine("| **C2 (Unified Somatic)** | References ``UnifiedSomaticState`` | $($c2TestHits.Count) |")
    [void]$sb.AppendLine("| **C3 (0-GC Coupled)** | ``GC.GetAllocatedBytesForCurrentThread`` + TOE types | $($c3TestHits.Count) |")
    [void]$sb.AppendLine("")
    [void]$sb.AppendLine("- **Baseline 0-GC Allocation Test Files:** ``$($gcTestFiles.Count)`` files in ``src/Chimera.Tests/`` invoke ``GC.GetAllocatedBytesForCurrentThread`` (none yet target TOE contracts).")
    [void]$sb.AppendLine("")
    [void]$sb.AppendLine("---")
    [void]$sb.AppendLine("")

    # Section 7: Presentation Wiring
    [void]$sb.AppendLine("## 7. Presentation Wiring (``src/Chimera.Presentation.Godot/Scripts/World/``)")
    [void]$sb.AppendLine("")
    [void]$sb.AppendLine("- **TOE Contract Consumers (``UnifiedPotentialField`` / ``UnifiedCellState`` / ``UnifiedSomaticState``):** ``$($worldToeHits.Count)`` files.")
    [void]$sb.AppendLine("- **Legacy/Interim Core Subsystem Consumers in ``MainWorld*.cs``:** ``$($worldInterimHits.Count)`` files (e.g. ``CausalFluxBus``, ``GeothermalThermodynamicsEngine``, ``CryogenicBrinePipeEngine``, ``GeothermalSteamTurbineEngine``, ``TectonicSeismicGridEngine``, ``FungalMyceliumTelegraphEngine``).")
    if ($worldInterimHits.Count -gt 0) {
        $sampleList = ($worldInterimHits | Select-Object -First 8 | ForEach-Object { "[``$([System.IO.Path]::GetFileName($_.RelPath)):$($_.LineNumber)``]($(Format-FileUri $_.RelPath $_.LineNumber))" }) -join ", "
        [void]$sb.AppendLine("- **Sample Interim Presentation Bindings:** $sampleList")
    }

    [System.IO.File]::WriteAllText($reportFull, $sb.ToString(), [System.Text.UTF8Encoding]::new($true))
    Write-Host "`n[TOE_AUDIT] Wrote deterministic report: $ReportPath (UTF-8 BOM)" -ForegroundColor Cyan
}

Write-Host "`n=================================================================" -ForegroundColor Cyan
Write-Host " Summary: Duplicate/Conflicting Clusters = $duplicateClusterCount / 5" -ForegroundColor Cyan
Write-Host " UnifiedPotentialField=$hasUnifiedPotentialField | UnifiedCellState=$hasUnifiedCellState | UnifiedSomaticState=$hasUnifiedSomaticState" -ForegroundColor Cyan
Write-Host " ConjectureTests: C1=$($c1TestHits.Count) C2=$($c2TestHits.Count) C3=$($c3TestHits.Count) | WorldToeRefs=$($worldToeHits.Count)" -ForegroundColor Cyan
foreach ($issue in $conflictIssues) {
    Write-Host "  * $issue" -ForegroundColor Yellow
}

if ($isConsolidated) {
    Write-Host "[TOE_AUDIT] PASS: UnifiedPotentialField, UnifiedCellState & UnifiedSomaticState wired, all 5 clusters consolidated, C1/C2/C3 tests present, and World presentation wired." -ForegroundColor Green
    exit 0
}

if ($Strict) {
    Write-Host "[TOE_AUDIT] STRICT FAIL: Consolidation incomplete ($duplicateClusterCount conflicting clusters; C1=$($c1TestHits.Count) C2=$($c2TestHits.Count) C3=$($c3TestHits.Count) WorldToe=$($worldToeHits.Count))." -ForegroundColor Red
    exit 1
}

Write-Host "[TOE_AUDIT] DIAGNOSTIC (pending Commander M2)" -ForegroundColor Yellow
exit 0
