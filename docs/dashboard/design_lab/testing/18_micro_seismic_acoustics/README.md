# Scenario 18: Subterranean Micro-Seismic Acoustics, Cave-In Resonance & Canary Warnings

## Overview
Dedicated 3D Design Lab Proving Ground for pure C# Subterranean Micro-Seismic Acoustics, Cave-In Resonance & Canary Warnings mechanics, 60Hz discrete tick simulation, and real-seed voxel presentation.

## Core Systems & Innovations
- **Pure C# Discrete Sim:** Governed by `MicroSeismicAcousticsEngine.cs` operating on discrete 60Hz ticks with zero steady-state heap allocations.
- **Unmanaged 32-Byte State:** Blit-safe `MicroSeismicAcousticsCellState` packed struct for cache locality.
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
Launch_DesignLab_Scenario_18_MicroSeismicAcoustics.bat
```
