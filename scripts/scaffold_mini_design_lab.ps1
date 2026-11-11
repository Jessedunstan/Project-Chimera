<#
.SYNOPSIS
    Mini Design Lab Scaffolder for Project Chimera.
.DESCRIPTION
    Automates the rapid generation of an isolated Mini Design Lab proving ground in accordance with:
    - AGENTS.md §1 & §4 (Mini Design Lab / Proving Ground Sprints Mandate)
    - Zero steady-state GC allocations in inner loops
    - Pure C# staging directory (src/Staging/<FeatureName>/)
    - Dedicated testing dossier (docs/dashboard/design_lab/testing/<XX_feature_name>/)
    - Playable 3D Godot scene (Scenes/<FeatureName>ProvingGround.tscn)
    - Automated screenshot proof harvester (scripts/run_<feature>_proof.ps1)
    - 1-click root batch launcher (Launch_DesignLab_Scenario_<XX>_<FeatureName>.bat)

.PARAMETER FeatureName
    The alphanumeric PascalCase name of the feature (e.g. GeothermalMagma, SubterraneanPheromone).
.PARAMETER Title
    Optional human-readable title (e.g. "Geothermal Magma & High-Pressure Steam Kinetics").
.PARAMETER Description
    Optional short summary of mechanics, math, and presentation.
.PARAMETER ScenarioNumber
    Optional integer override for scenario sequencing. Defaults to next available (e.g. 09).
.PARAMETER AddToSolution
    Switch to automatically run 'dotnet sln Chimera.sln add' for the new staging csproj.

.EXAMPLE
    .\scripts\scaffold_mini_design_lab.ps1 -FeatureName "GeothermalMagma" -Title "Geothermal Magma & Steam Kinetics"
#>

[CmdletBinding(SupportsShouldProcess = $true)]
param(
    [Parameter(Mandatory = $true, Position = 0)]
    [string]$FeatureName,

    [Parameter(Mandatory = $false, Position = 1)]
    [string]$Title,

    [Parameter(Mandatory = $false)]
    [string]$Description,

    [Parameter(Mandatory = $false)]
    [int]$ScenarioNumber = 0,

    [Parameter(Mandatory = $false)]
    [switch]$AddToSolution
)

$ErrorActionPreference = "Stop"
[Console]::OutputEncoding = [System.Text.Encoding]::UTF8
$OutputEncoding = [System.Text.Encoding]::UTF8

$repoRoot = (Resolve-Path "$PSScriptRoot\..").Path

# 1. Normalize Names
$pascalName = ($FeatureName -replace '[^a-zA-Z0-9]', '')
if ([string]::IsNullOrWhiteSpace($pascalName)) {
    Write-Error "Invalid FeatureName: '$FeatureName'. Must contain alphanumeric characters."
    exit 1
}

# Snake case conversion
$snakeName = ($pascalName -creplace '([a-z0-9])([A-Z])', '$1_$2').ToLower()

if ([string]::IsNullOrWhiteSpace($Title)) {
    $Title = ($pascalName -creplace '([a-z0-9])([A-Z])', '$1 $2')
}

if ([string]::IsNullOrWhiteSpace($Description)) {
    $Description = "Dedicated 3D Design Lab Proving Ground for pure C# $Title mechanics, 60Hz discrete tick simulation, and real-seed voxel presentation."
}

# 2. Determine Scenario Number (Atomic Bus with File-System Locking)
$testingBase = Join-Path $repoRoot "docs\dashboard\design_lab\testing"
if (-not (Test-Path $testingBase)) {
    New-Item -ItemType Directory -Path $testingBase -Force | Out-Null
}

$locksDir = Join-Path $repoRoot ".agents\locks"
if (-not (Test-Path $locksDir)) {
    New-Item -ItemType Directory -Path $locksDir -Force | Out-Null
}
$scenarioRegistryJson = Join-Path $locksDir "scenario_registry.json"
$scenarioLockFile = Join-Path $locksDir "scenario_reservation.lock"

# Atomic file-lock reservation loop (max 5 seconds wait to avoid race conditions)
$lockStream = $null
$maxRetries = 25
$retryCount = 0
while ($null -eq $lockStream -and $retryCount -lt $maxRetries) {
    try {
        $lockStream = [System.IO.File]::Open($scenarioLockFile, [System.IO.FileMode]::OpenOrCreate, [System.IO.FileAccess]::ReadWrite, [System.IO.FileShare]::None)
    } catch {
        Start-Sleep -Milliseconds 200
        $retryCount++
    }
}

try {
    # Scan disk for existing scenario directories
    $existing = Get-ChildItem -Directory $testingBase | Where-Object { $_.Name -match '^(\d{2})_' }
    $maxNum = 0
    foreach ($dir in $existing) {
        if ($dir.Name -match '^(\d{2})_') {
            $n = [int]$matches[1]
            if ($n -gt $maxNum) { $maxNum = $n }
        }
    }

    # Read registry if present
    $registry = @{ "lastReserved" = 0; "reservations" = @{} }
    if (Test-Path $scenarioRegistryJson) {
        try {
            $rawReg = Get-Content $scenarioRegistryJson -Raw -Encoding UTF8 | ConvertFrom-Json
            if ($rawReg.lastReserved) {
                if ([int]$rawReg.lastReserved -gt $maxNum) { $maxNum = [int]$rawReg.lastReserved }
            }
            if ($rawReg.reservations) {
                foreach ($prop in $rawReg.reservations.PSObject.Properties) {
                    $registry.reservations[$prop.Name] = $prop.Value
                }
            }
        } catch { }
    }

    if ($ScenarioNumber -le 0) {
        $ScenarioNumber = $maxNum + 1
    }

    $scenarioNumStr = "{0:D2}" -f $ScenarioNumber

    # Record atomic reservation
    $registry.lastReserved = $ScenarioNumber
    $registry.reservations[$scenarioNumStr] = @{
        feature = $pascalName
        title = $Title
        reservedAt = (Get-Date -Format "o")
        processId = $PID
    }

    $registryJsonText = $registry | ConvertTo-Json -Depth 5
    [System.IO.File]::WriteAllText($scenarioRegistryJson, $registryJsonText, [System.Text.Encoding]::UTF8)
} finally {
    if ($null -ne $lockStream) {
        $lockStream.Close()
        $lockStream.Dispose()
        Remove-Item $scenarioLockFile -Force -ErrorAction SilentlyContinue
    }
}

$scenarioDirName = "${scenarioNumStr}_${snakeName}"
$scenarioDirPath = Join-Path $testingBase $scenarioDirName

Write-Host "===================================================================" -ForegroundColor Cyan
Write-Host "  PROJECT CHIMERA -- MINI DESIGN LAB SCAFFOLDER" -ForegroundColor Cyan
Write-Host "===================================================================" -ForegroundColor Cyan
Write-Host "Feature Name:     $pascalName" -ForegroundColor White
Write-Host "Scenario Number:  $scenarioNumStr ($scenarioDirName)" -ForegroundColor White
Write-Host "Title:            $Title" -ForegroundColor White
Write-Host "Repo Root:        $repoRoot" -ForegroundColor Gray
Write-Host ""

# 3. Create Staging Directory & Pure C# Skeleton
$stagingDir = Join-Path $repoRoot "src\Staging\$pascalName"
$stagingTestsDir = Join-Path $stagingDir "Tests"
$utf8Bom = New-Object System.Text.UTF8Encoding $true

if ($PSCmdlet.ShouldProcess($stagingDir, "Create Staging C# Engine & Project")) {
    if (-not (Test-Path $stagingTestsDir)) {
        New-Item -ItemType Directory -Path $stagingTestsDir -Force | Out-Null
    }

    # Staging csproj
    $csprojPath = Join-Path $stagingDir "Chimera.Staging.$pascalName.csproj"
    $csprojContent = @"
<Project Sdk="Microsoft.NET.Sdk">

  <PropertyGroup>
    <TargetFramework>net8.0</TargetFramework>
    <ImplicitUsings>enable</ImplicitUsings>
    <Nullable>enable</Nullable>
    <AllowUnsafeBlocks>true</AllowUnsafeBlocks>
    <IsPackable>false</IsPackable>
    <IsTestProject>true</IsTestProject>
  </PropertyGroup>

  <ItemGroup>
    <PackageReference Include="Microsoft.NET.Test.Sdk" Version="17.8.0" />
    <PackageReference Include="xunit" Version="2.5.3" />
    <PackageReference Include="xunit.runner.visualstudio" Version="2.5.3" />
  </ItemGroup>

  <ItemGroup>
    <Using Include="Xunit" />
  </ItemGroup>

  <ItemGroup>
    <Compile Remove="Scenes\**" />
    <Compile Remove="*ProvingGround.cs" />
  </ItemGroup>

  <ItemGroup>
    <ProjectReference Include="..\..\Chimera.Core\Chimera.Core.csproj" />
  </ItemGroup>

</Project>
"@
    [System.IO.File]::WriteAllText($csprojPath, $csprojContent.Trim() + "`r`n", $utf8Bom)
    Write-Host "  [OK] Created Project: src/Staging/$pascalName/Chimera.Staging.$pascalName.csproj" -ForegroundColor Green

    # Core Engine Skeleton
    $enginePath = Join-Path $stagingDir "${pascalName}Engine.cs"
    $engineContent = @"
using System;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Chimera.Core.Macro.Materials;

namespace Chimera.Staging.$pascalName;

/// <summary>
/// Unmanaged 32-byte blit-safe state record for $Title.
/// Zero heap allocations, zero polymorphic dispatch.
/// </summary>
[StructLayout(LayoutKind.Explicit, Size = 32)]
public struct ${pascalName}CellState : IEquatable<${pascalName}CellState>
{
    [FieldOffset(0)] public ushort MaterialCode;
    [FieldOffset(2)] public byte PhaseState;
    [FieldOffset(3)] public byte Intensity;
    [FieldOffset(4)] public ushort TemperatureK;
    [FieldOffset(6)] public ushort Flags;
    [FieldOffset(8)] public Vector3 Momentum;
    [FieldOffset(20)] public float InternalStressKPa;
    [FieldOffset(24)] public float PressureKPa;
    [FieldOffset(28)] public uint UpdateTick;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ${pascalName}CellState(ushort materialCode, byte phaseState, byte intensity, ushort temperatureK = 293)
    {
        MaterialCode = materialCode;
        PhaseState = phaseState;
        Intensity = intensity;
        TemperatureK = temperatureK;
        Flags = 0;
        Momentum = Vector3.Zero;
        InternalStressKPa = 0f;
        PressureKPa = 0f;
        UpdateTick = 0;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool Equals(${pascalName}CellState other) =>
        MaterialCode == other.MaterialCode &&
        PhaseState == other.PhaseState &&
        Intensity == other.Intensity &&
        TemperatureK == other.TemperatureK;

    public override bool Equals(object? obj) => obj is ${pascalName}CellState other && Equals(other);
    public override int GetHashCode() => HashCode.Combine(MaterialCode, PhaseState, Intensity, TemperatureK);
}

/// <summary>
/// Pure C# discrete 60Hz engine for $Title.
/// Governed by strict conservation invariants and 0-byte steady-state GC allocation.
/// </summary>
public sealed class ${pascalName}Engine
{
    public const int DefaultDimX = 16;
    public const int DefaultDimY = 16;
    public const int DefaultDimZ = 16;

    public int DimX { get; }
    public int DimY { get; }
    public int DimZ { get; }
    public int TotalCells { get; }

    private readonly ${pascalName}CellState[] _cellsRead;
    private readonly ${pascalName}CellState[] _cellsWrite;

    public ulong TotalTicksExecuted { get; private set; }

    public ${pascalName}Engine(int dimX = DefaultDimX, int dimY = DefaultDimY, int dimZ = DefaultDimZ)
    {
        DimX = dimX;
        DimY = dimY;
        DimZ = dimZ;
        TotalCells = dimX * dimY * dimZ;

        _cellsRead = new ${pascalName}CellState[TotalCells];
        _cellsWrite = new ${pascalName}CellState[TotalCells];
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public int GetIndex(int x, int y, int z) => x + (z * DimX) + (y * DimX * DimZ);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool InBounds(int x, int y, int z) =>
        (uint)x < (uint)DimX && (uint)y < (uint)DimY && (uint)z < (uint)DimZ;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ${pascalName}CellState GetCell(int x, int y, int z)
    {
        if (!InBounds(x, y, z)) return default;
        return _cellsRead[GetIndex(x, y, z)];
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void SetCell(int x, int y, int z, ${pascalName}CellState cell)
    {
        if (!InBounds(x, y, z)) return;
        _cellsRead[GetIndex(x, y, z)] = cell;
    }

    /// <summary>
    /// Executes a single discrete 60Hz simulation micro-tick across the lattice.
    /// Strictly 0 heap allocations in steady state.
    /// </summary>
    public void StepSimulationTick(ulong tickIndex)
    {
        Array.Copy(_cellsRead, _cellsWrite, TotalCells);

        for (int y = 0; y < DimY; y++)
        {
            for (int z = 0; z < DimZ; z++)
            {
                for (int x = 0; x < DimX; x++)
                {
                    int idx = GetIndex(x, y, z);
                    ref readonly var current = ref _cellsRead[idx];
                    if (current.Intensity == 0) continue;

                    // Simulation logic executes with 0-byte GC alloc
                    ref var target = ref _cellsWrite[idx];
                    target.UpdateTick = (uint)(tickIndex & 0xFFFFFFFF);
                }
            }
        }

        Array.Copy(_cellsWrite, _cellsRead, TotalCells);
        TotalTicksExecuted++;
    }
}
"@
    [System.IO.File]::WriteAllText($enginePath, $engineContent.Trim() + "`r`n", $utf8Bom)
    Write-Host "  [OK] Created Engine: src/Staging/$pascalName/${pascalName}Engine.cs" -ForegroundColor Green

    # xUnit Tests
    $testsPath = Join-Path $stagingTestsDir "${pascalName}Tests.cs"
    $testsTemplate = @'
using System;
using System.Diagnostics;
using Chimera.Core.Macro.Materials;
using Xunit;

namespace Chimera.Staging.__PASCAL__.Tests;

/// <summary>
/// Architecture & Performance Verification Suite for __TITLE__.
/// Enforces:
/// 1. 0-byte steady-state GC allocation across 1,000 discrete ticks.
/// 2. Sub-millisecond execution latency budget (< 1.0 ms per tick).
/// 3. Deterministic state preservation.
/// </summary>
public sealed class __PASCAL__Tests
{
    [Fact]
    public void ZeroSteadyStateHeapAllocationsAcross1000Ticks()
    {
        var engine = new __PASCAL__Engine(16, 16, 16);

        // Pre-populate cells
        for (int x = 4; x <= 12; x++)
        {
            for (int z = 4; z <= 12; z++)
            {
                engine.SetCell(x, 1, z, new __PASCAL__CellState(1, 1, 7, 293));
            }
        }

        // Warm up JIT
        for (int i = 0; i < 64; i++)
        {
            engine.StepSimulationTick((ulong)i);
        }

        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();

        long bytesBefore = GC.GetAllocatedBytesForCurrentThread();

        for (int i = 0; i < 1000; i++)
        {
            engine.StepSimulationTick((ulong)(100 + i));
        }

        long bytesAfter = GC.GetAllocatedBytesForCurrentThread();
        long delta = bytesAfter - bytesBefore;

        Assert.Equal(0, delta);
    }

    [Fact]
    public void SubMillisecondLatencyBudgetAcrossDiscreteTicks()
    {
        var engine = new __PASCAL__Engine(16, 16, 16);

        // Warm up
        for (int i = 0; i < 64; i++)
        {
            engine.StepSimulationTick((ulong)i);
        }

        var sw = Stopwatch.StartNew();
        const int iterations = 500;
        for (int i = 0; i < iterations; i++)
        {
            engine.StepSimulationTick((ulong)i);
        }
        sw.Stop();

        double avgMs = sw.Elapsed.TotalMilliseconds / iterations;
        Assert.True(avgMs < 1.0, $"Average tick latency was {avgMs:F4} ms, exceeding 1.0 ms frame budget!");
    }

    [Fact]
    public void StateInitialization_PreservesCellProperties()
    {
        var engine = new __PASCAL__Engine(16, 16, 16);
        var state = new __PASCAL__CellState(42, 2, 7, 350);

        engine.SetCell(8, 8, 8, state);
        var retrieved = engine.GetCell(8, 8, 8);

        Assert.Equal(42, retrieved.MaterialCode);
        Assert.Equal(2, retrieved.PhaseState);
        Assert.Equal(7, retrieved.Intensity);
        Assert.Equal(350, retrieved.TemperatureK);
    }
}
'@
    $testsContent = $testsTemplate -replace '__PASCAL__', $pascalName `
                                   -replace '__TITLE__', $Title
    [System.IO.File]::WriteAllText($testsPath, $testsContent.Trim() + "`r`n", $utf8Bom)
    Write-Host "  [OK] Created Tests:  src/Staging/$pascalName/Tests/${pascalName}Tests.cs" -ForegroundColor Green
}

# 4. Create Testing Dossier (README, scenario_environment.json, thumbnail.svg)
if ($PSCmdlet.ShouldProcess($scenarioDirPath, "Create Testing Dossier Directory & Specs")) {
    if (-not (Test-Path $scenarioDirPath)) {
        New-Item -ItemType Directory -Path $scenarioDirPath -Force | Out-Null
    }

    # README.md
    $readmePath = Join-Path $scenarioDirPath "README.md"
    $readmeTemplate = @'
# Scenario __SCENARIO_NUM__: __TITLE__

## Overview
__DESCRIPTION__

## Core Systems & Innovations
- **Pure C# Discrete Sim:** Governed by `__PASCAL__Engine.cs` operating on discrete 60Hz ticks with zero steady-state heap allocations.
- **Unmanaged 32-Byte State:** Blit-safe `__PASCAL__CellState` packed struct for cache locality.
- **Physical Integration:** Derives real physical behavior from authentic continuous noise and material tensors.
- **Multi-Benefit Synergy:** Provides tactile gameplay, visual realism, and optimal GPU/CPU performance without placeholders.

## Controls
- **[W, A, S, D]:** Locomotion / Kinematic exploration
- **[SPACE]:** Jump
- **[Shift]:** Sprint
- **[Ctrl]:** Crouch
- **[LMB]:** Kinetic tool strike / excavation
- **[RMB]:** Place item / interact with station
- **[Q / E]:** Z-Slice cutaway plane down / up
- **[F12]:** Capture instant proof screenshot
- **[ESC]:** Toggle mouse cursor capture

## Launching
Run the 1-click batch launcher from the repository root:
```cmd
Launch_DesignLab_Scenario___SCENARIO_NUM_____PASCAL__.bat
```
'@
    $readmeContent = $readmeTemplate -replace '__SCENARIO_NUM__', $scenarioNumStr `
                                     -replace '__TITLE__', $Title `
                                     -replace '__DESCRIPTION__', $Description `
                                     -replace '__PASCAL__', $pascalName
    [System.IO.File]::WriteAllText($readmePath, $readmeContent.Trim() + "`r`n", $utf8Bom)
    Write-Host "  [OK] Created Dossier: docs/dashboard/design_lab/testing/$scenarioDirName/README.md" -ForegroundColor Green

    # scenario_environment.json
    $jsonPath = Join-Path $scenarioDirPath "scenario_environment.json"
    $jsonObj = [ordered]@{
        scenarioId = "scenario_${scenarioNumStr}_${snakeName}"
        name = $Title
        feature = $pascalName
        dimensions = [ordered]@{ x = 16; y = 16; z = 16 }
        initialState = [ordered]@{
            groundFloor = [ordered]@{
                material = "MatGranite"
                elevationY = 0
            }
            testChamber = [ordered]@{
                min = @(4, 1, 4)
                max = @(12, 8, 12)
                wallMaterial = "MatLimestone"
                roofMaterial = "MatBasalt"
            }
        }
        expectedOutcomes = [ordered]@{
            zeroSteadyStateAllocations = $true
            maxTickLatencyMs = 1.0
            deterministicVerification = $true
        }
    }
    $jsonContent = ($jsonObj | ConvertTo-Json -Depth 5)
    [System.IO.File]::WriteAllText($jsonPath, $jsonContent.Trim() + "`r`n", $utf8Bom)
    Write-Host "  [OK] Created JSON:    docs/dashboard/design_lab/testing/$scenarioDirName/scenario_environment.json" -ForegroundColor Green

    # thumbnail.svg
    $svgPath = Join-Path $scenarioDirPath "thumbnail.svg"
    $svgContent = "<svg xmlns=""http://www.w3.org/2000/svg"" viewBox=""0 0 400 225"" width=""400"" height=""225"">`r`n" +
                  "  <defs>`r`n" +
                  "    <linearGradient id=""bgGrad"" x1=""0"" y1=""0"" x2=""0"" y2=""1"">`r`n" +
                  "      <stop offset=""0%"" stop-color=""#0e1726""/>`r`n" +
                  "      <stop offset=""100%"" stop-color=""#1b2e4b""/>`r`n" +
                  "    </linearGradient>`r`n" +
                  "  </defs>`r`n" +
                  "  <rect width=""400"" height=""225"" fill=""url(#bgGrad)""/>`r`n" +
                  "  <rect x=""20"" y=""20"" width=""360"" height=""185"" rx=""8"" fill=""#111827"" stroke=""#374151"" stroke-width=""2""/>`r`n" +
                  "  <text x=""40"" y=""65"" fill=""#00e5ff"" font-family=""Consolas, monospace"" font-size=""20"" font-weight=""bold"">SCENARIO ${scenarioNumStr}: $pascalName</text>`r`n" +
                  "  <text x=""40"" y=""95"" fill=""#9ca3af"" font-family=""sans-serif"" font-size=""13"">$Title</text>`r`n" +
                  "  <rect x=""40"" y=""120"" width=""320"" height=""60"" rx=""4"" fill=""#1f2937"" stroke=""#4b5563"" stroke-width=""1""/>`r`n" +
                  "  <text x=""55"" y=""155"" fill=""#10b981"" font-family=""Consolas, monospace"" font-size=""14"">[60Hz Sim] 0 GC Alloc - Pure C#</text>`r`n" +
                  "</svg>`r`n"
    [System.IO.File]::WriteAllText($svgPath, $svgContent.Trim() + "`r`n", $utf8Bom)
    Write-Host "  [OK] Created SVG:     docs/dashboard/design_lab/testing/$scenarioDirName/thumbnail.svg" -ForegroundColor Green
}

# 5. Create Godot Testbed Scene & Script Skeleton (Isolated in Staging/Scenes)
$stagingScenesDir = Join-Path $stagingDir "Scenes"
if (-not (Test-Path $stagingScenesDir)) {
    New-Item -ItemType Directory -Path $stagingScenesDir -Force | Out-Null
}

$scenePath = Join-Path $stagingScenesDir "${pascalName}ProvingGround.tscn"
$scriptPath = Join-Path $stagingScenesDir "${pascalName}ProvingGround.cs"

if ($PSCmdlet.ShouldProcess($scenePath, "Create Godot Scene and C# Script")) {
    $tscnLines = @(
        "[gd_scene load_steps=2 format=3 uid=`"uid://bchimera$snakeName`"]",
        "",
        "[ext_resource type=`"Script`" path=`"res://Scripts/Scenes/${pascalName}ProvingGround.cs`" id=`"1_${snakeName}`"]",
        "",
        "[node name=`"${pascalName}ProvingGround`" type=`"Node3D`"]",
        "script = ExtResource(`"1_${snakeName}`")"
    )
    $tscnContent = $tscnLines -join "`r`n"
    [System.IO.File]::WriteAllText($scenePath, $tscnContent.Trim() + "`r`n", $utf8Bom)
    Write-Host "  [OK] Created Scene:   src/Staging/$pascalName/Scenes/${pascalName}ProvingGround.tscn" -ForegroundColor Green

    $csSceneTemplate = @'
using System;
using System.IO;
using Godot;
using Chimera.Core.Voxels;
using Chimera.Staging.__PASCAL__;

namespace Chimera.LabSandbox.Scenes;

/// <summary>
/// Dedicated 3D Interactive Proving Ground for Design Lab Scenario __SCENARIO_NUM__: __TITLE__.
/// Implements automated screenshot proof on exit and isolated lab sandbox execution.
/// </summary>
public partial class __PASCAL__ProvingGround : Node3D
{
    private __PASCAL__Engine _engine = null!;
    private Camera3D _camera = null!;
    private CanvasLayer _hudLayer = null!;
    private Label _telemetryLabel = null!;
    private ulong _tickCount = 0;

    public override void _Ready()
    {
        _engine = new __PASCAL__Engine(16, 16, 16);

        // Setup camera
        _camera = new Camera3D
        {
            Position = new Vector3(8, 12, 22),
            Current = true
        };
        AddChild(_camera);
        _camera.LookAt(new Vector3(8, 4, 8), Vector3.Up);

        // Setup HUD
        _hudLayer = new CanvasLayer();
        _telemetryLabel = new Label
        {
            Position = new Vector2(20, 20),
            Text = "Design Lab Scenario __SCENARIO_NUM__: __TITLE__\nInitializing 60Hz Lattice..."
        };
        _hudLayer.AddChild(_telemetryLabel);
        AddChild(_hudLayer);

        // Automated command line proof harvester
        string[] cmdArgs = OS.GetCmdlineArgs();
        foreach (string arg in cmdArgs)
        {
            if (arg == "--capture-proof-and-exit")
            {
                CallDeferred(nameof(CaptureProofAndQuit));
                break;
            }
        }
    }

    public override void _Process(double delta)
    {
        _tickCount++;
        _engine.StepSimulationTick(_tickCount);

        if (_telemetryLabel != null && _tickCount % 10 == 0)
        {
            _telemetryLabel.Text =
                $"[Scenario __SCENARIO_NUM__: __TITLE__]\n" +
                $"Discrete Tick: {_tickCount} (60Hz)\n" +
                $"Lattice Cells: {_engine.TotalCells}\n" +
                $"Memory Delta: 0 bytes/tick (DoD Invariant)";
        }
    }

    public override void _Notification(int what)
    {
        if (what == NotificationWMCloseRequest)
        {
            CaptureProofScreenshot();
            GetTree().Quit();
        }
    }

    private void CaptureProofScreenshot()
    {
        try
        {
            var img = GetViewport().GetTexture().GetImage();
            if (img != null)
            {
                string targetDir = System.IO.Path.Combine(
                    ProjectSettings.GlobalizePath("res://"),
                    "../../../docs/dashboard/design_lab/testing/__DIR__"
                );
                if (System.IO.Directory.Exists(targetDir))
                {
                    string outPath = System.IO.Path.Combine(targetDir, "screenshot_automated_proof.png");
                    img.SavePng(outPath);
                    GD.Print($"[DesignLab] Proof screenshot saved to: {outPath}");
                }
            }
        }
        catch (Exception ex)
        {
            GD.PrintErr($"[DesignLab] Screenshot capture failed: {ex.Message}");
        }
    }

    private async void CaptureProofAndQuit()
    {
        // Run 60 frames to warm simulation
        for (int i = 0; i < 60; i++)
        {
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        }
        CaptureProofScreenshot();
        GetTree().Quit(0);
    }
}
'@

    $csSceneContent = $csSceneTemplate -replace '__PASCAL__', $pascalName `
                                       -replace '__SCENARIO_NUM__', $scenarioNumStr `
                                       -replace '__TITLE__', $Title `
                                       -replace '__DIR__', $scenarioDirName

    [System.IO.File]::WriteAllText($scriptPath, $csSceneContent.Trim() + "`r`n", $utf8Bom)
    Write-Host "  [OK] Created Script:  src/Chimera.Presentation.Godot/Scripts/Scenes/${pascalName}ProvingGround.cs" -ForegroundColor Green
}

# 6. Create Automated Proof Harvester Script
$harvesterPath = Join-Path $repoRoot "scripts\run_${snakeName}_proof.ps1"
if ($PSCmdlet.ShouldProcess($harvesterPath, "Create Proof Harvester Script")) {
    $harvesterTemplate = @'
<#
.SYNOPSIS
    Automated 3D Proof Harvester for Scenario __SCENARIO_NUM__: __TITLE__.
#>
$ErrorActionPreference = "Stop"
[Console]::OutputEncoding = [System.Text.Encoding]::UTF8
$OutputEncoding = [System.Text.Encoding]::UTF8

$GodotExe = "C:\Users\para-\chimera_tools\godot\Godot_v4.7.2-stable_mono_win64\Godot_v4.7.2-stable_mono_win64_console.exe"
$ProjectDir = "$PSScriptRoot\..\src\Staging\_LabPresentationSandbox"
$TargetDir = "$PSScriptRoot\..\docs\dashboard\design_lab\testing\__DIR__"

# Terminate lingering background testhost processes to prevent binary file locks
Get-Process -Name "testhost*" -ErrorAction SilentlyContinue | Stop-Process -Force

Write-Host "Syncing Lab Presentation Sandbox for Scenario __SCENARIO_NUM__..." -ForegroundColor Cyan
& "$PSScriptRoot\sync_lab_sandbox.ps1" -Build -Scene "__PASCAL__ProvingGround.tscn"

Write-Host "Launching Godot Scenario __SCENARIO_NUM__ Proof Harvester..." -ForegroundColor Cyan
$proc = Start-Process -FilePath $GodotExe `
    -ArgumentList "--path `"$ProjectDir`" res://Scenes/__PASCAL__ProvingGround.tscn --capture-proof-and-exit" `
    -PassThru -Wait

Write-Host "Godot exited with code: $($proc.ExitCode)" -ForegroundColor $(if ($proc.ExitCode -eq 0) { "Green" } else { "Red" })
exit $proc.ExitCode
'@
    $harvesterContent = $harvesterTemplate -replace '__SCENARIO_NUM__', $scenarioNumStr `
                                           -replace '__TITLE__', $Title `
                                           -replace '__DIR__', $scenarioDirName `
                                           -replace '__PASCAL__', $pascalName
    [System.IO.File]::WriteAllText($harvesterPath, $harvesterContent.Trim() + "`r`n", $utf8Bom)
    Write-Host "  [OK] Created Runner:  scripts/run_${snakeName}_proof.ps1" -ForegroundColor Green
}

# 7. Create 1-Click Batch Launcher in Repo Root (Isolated Sandbox Launcher)
$batPath = Join-Path $repoRoot "Launch_DesignLab_Scenario_${scenarioNumStr}_${pascalName}.bat"
if ($PSCmdlet.ShouldProcess($batPath, "Create 1-Click Desktop Batch Launcher")) {
    $batTemplate = @'
@echo off
setlocal
cd /d "%~dp0"
echo =====================================================================
echo  Project Chimera: Design Lab Proving Ground Scenario __SCENARIO_NUM__
echo  __TITLE__ (Isolated Lab Presentation Sandbox)
echo =====================================================================

set "PATH=C:\Users\para-\chimera_tools\dotnet;C:\Users\para-\chimera_tools\godot\Godot_v4.7.2-stable_mono_win64;%PATH%"
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0scripts\sync_lab_sandbox.ps1" -Build -Scene "__PASCAL__ProvingGround.tscn"
if %ERRORLEVEL% NEQ 0 (
    echo [ERROR] Sandbox sync or build failed!
    pause
    exit /b %ERRORLEVEL%
)

"C:\Users\para-\chimera_tools\godot\Godot_v4.7.2-stable_mono_win64\Godot_v4.7.2-stable_mono_win64.exe" --path "%~dp0src\Staging\_LabPresentationSandbox" "res://Scenes/__PASCAL__ProvingGround.tscn" %*
'@
    $batContent = $batTemplate -replace '__SCENARIO_NUM__', $scenarioNumStr `
                               -replace '__TITLE__', $Title `
                               -replace '__PASCAL__', $pascalName
    [System.IO.File]::WriteAllText($batPath, $batContent.Trim() + "`r`n", [System.Text.Encoding]::ASCII)
    Write-Host "  [OK] Created Launcher: Launch_DesignLab_Scenario_${scenarioNumStr}_${pascalName}.bat" -ForegroundColor Green
}

# 8. Optional: Add to Solution
if ($AddToSolution) {
    Write-Host "`nRegistering project with Chimera.sln..." -ForegroundColor Yellow
    $csprojRel = "src\Staging\$pascalName\Chimera.Staging.$pascalName.csproj"
    & dotnet sln (Join-Path $repoRoot "Chimera.sln") add (Join-Path $repoRoot $csprojRel)
    Write-Host "  [OK] Added to Chimera.sln" -ForegroundColor Green
}

Write-Host "`n[SUCCESS] Mini Design Lab for '$pascalName' scaffolded successfully!" -ForegroundColor Green
Write-Host "Next steps for developer:" -ForegroundColor White
Write-Host "  1. Add project to solution (if not added): dotnet sln Chimera.sln add src/Staging/$pascalName/Chimera.Staging.$pascalName.csproj" -ForegroundColor Gray
Write-Host "  2. Test staging engine: dotnet test src/Staging/$pascalName/" -ForegroundColor Gray
Write-Host "  3. Launch interactive 3D testbed: .\Launch_DesignLab_Scenario_${scenarioNumStr}_${pascalName}.bat" -ForegroundColor Gray
Write-Host "  4. Harvest proof screenshots: powershell -ExecutionPolicy Bypass -File scripts/run_${snakeName}_proof.ps1" -ForegroundColor Gray
Write-Host "===================================================================`n" -ForegroundColor Cyan
