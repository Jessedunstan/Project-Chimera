# Scenario 11: 12-Byte Continuous Voxel Slider Architecture & Isolated Lab Sandbox

## Overview
Demonstrates and validates the 12-Byte Continuous Voxel Slider Architecture, Smooth Hydrology, and the Isolated Lab Presentation Sandbox in `src/Staging/ContinuousVoxelSliders/`.

## Core Systems & Innovations
- **Option A — 12-Byte Per-Voxel Packed Slider Vector:**
  - `MoistureSlider` (`0.0` Bone Dry <-> `1.0` Saturated Mud): Governs soil darkening, specular wetness, and continuous movement drag in `AabbVoxelCollider`.
  - `FloraTurfGrowthSlider` (`0.0` Bare Soil <-> `0.3` Sprouts <-> `1.0` Lush Turf): Grows continuously from moisture and sunlight; wears down smoothly under repeated pawn footsteps into emergent worn dirt footpaths.
  - `AggregateGravelSlider` (`0.0` Pure Loam <-> `1.0` Coarse Gravel): Dynamically scoured by fast hydrological water flows, shifting fine loam into coarse pebble aggregate and governing abrasive tool dulling in `UniversalKineticStrikerEngine`.
  - `StructuralStrainAndSiltByte`: Continuous 6-bit micro-fissure strain (0..63) and 2-bit organic silt depth (0..3).
- **Continuous 1-Byte Fluid Volume Slider (`0..255` = `0.0..1.0` depth at 3.9mm precision):**
  - Replaces rigid discrete 1..7 steps with continuous fluid transfers, thin rain puddles, and smooth corner-height interpolation (`GetFluidCornerElevation`).
  - 100% Backwards compatible with Dwarf Fortress discrete hydrology via ceiling mapping: `FluidDepth1To7 => FluidVolume == 0 ? 0 : (byte)Math.Clamp((int)Math.Ceiling(FluidSlider * 7.0f), 1, 7)`.
- **Isolated Lab Presentation Sandbox (`src/Staging/_LabPresentationSandbox/`):**
  - Fully sandboxed Godot Mono testbed driven by `scripts/sync_lab_sandbox.ps1`.
  - Compiles and runs staging proving grounds without ever modifying or risking `src/Chimera.Presentation.Godot/Chimera.Presentation.Godot.csproj` or `run_game.bat`.
- **Automated Slider Law Guard:**
  - xUnit architecture tests verifying that voxel surface/material transitions are driven by continuous `[0.0..1.0]` sliders with ZERO binary booleans.
  - 0-byte steady-state GC allocation across 1,000 discrete 60Hz ticks.
  - Sub-millisecond tick frame latency budget (< 1.0 ms).

## Controls
- **[W, A, S, D]:** Camera locomotion
- **[F12]:** Save instant proof screenshot
- **[ESC]:** Toggle mouse cursor capture

## Launching
Run the 1-click batch launcher from the repository root:
```cmd
Launch_DesignLab_Scenario_11_ContinuousVoxelSliders.bat
```
Or via PowerShell:
```powershell
.\scripts\run_continuous_voxel_sliders_proof.ps1
```
