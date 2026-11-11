# Scenario 12: Geothermal Geysers & High-Pressure Steam Eruption

## Overview
3D Proving Ground for geothermal pressure buildup, boiling chamber phase change, explosive steam venting, and mineral travertine deposition.

## Core Systems & Innovations
- **Pure C# Discrete Sim:** Governed by `GeothermalGeyserEngine.cs` operating on discrete 60Hz ticks with zero steady-state heap allocations.
- **Unmanaged 32-Byte State:** Blit-safe `GeothermalGeyserCellState` packed struct for cache locality.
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
Launch_DesignLab_Scenario_12_GeothermalGeyser.bat
```
