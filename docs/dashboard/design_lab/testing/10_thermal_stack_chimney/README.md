# Scenario 10: Thermal Stack Chimney & Subterranean Airway Proving Ground

## Overview
Authentic 3D Voxel Proving Ground for Dwarf Fortress thermal stack effect ventilation, subterranean airway aerodynamics, and mine gas hazard flushing.
Simulates natural draft driven by chimney pressure differentials $\Delta P = \Delta \rho \cdot g \cdot H$, sweeping fresh surface air through deep drifts and flushing toxic Choke Damp (CO2) from low sump pits.

## Core Systems & Physical Models
- **Pure C# 10Hz Stack Solver:** Governed by `ThermalStackAirwaySolver.cs` in `src/Staging/DwarfFortress/Atmosphere/` operating with zero steady-state heap allocations (verified by xUnit regression).
- **Physical Atmospheric Draft Math:** Derives air density dynamically from ideal gas law $\rho(T) = \frac{P_0}{R \cdot T}$. At $T_{ambient} = 293.15\text{ K}$ ($\rho \approx 1.204\text{ kg/m}^3$) and $T_{hearth} = 750\text{ K}$ ($\rho \approx 0.471\text{ kg/m}^3$), a 54m chimney stack generates $\Delta P \approx 395.5\text{ Pa}$ driving draft velocity $v_{draft} \approx 3.28\text{ m/s}$.
- **Choke Damp Entrainment & Purging:** When draft velocity exceeds the critical entrainment threshold $2.0\text{ m/s}$, dense Choke Damp (CO2) trapped in the subterranean sump pit is entrained and flushed out the top flue, turning lethal mine corridors breathable.
- **Flue Breach Dynamics:** Pickaxe mining into the basalt chimney walls breaches the flue seal, allowing ambient air to short-circuit. Stack pressure drops, subterranean draft collapses ($v_{draft} < 2.0\text{ m/s}$), and toxic Choke Damp re-accumulates. Patching the breach with basalt blocks restores the seal and re-establishes airflow.
- **Law VIII Tactile Hotbar Arsenal:**
  - **Slot 1: Iron Pickaxe:** LMB mines and breaches chimney flue blocks to observe draft collapse in real time.
  - **Slot 2: Basalt Voxel Block:** RMB places basalt blocks to patch breaches and restore flue seal.
  - **Slot 3: Miner's Safety Torch:** Flame tilts horizontally with high draft velocity; snuffs out completely when submerged in suffocating Choke Damp ($CO_2 > 35\%$).
  - **Slot 4: Caged Canary:** Sings merrily in clean thermal draft; wobbles when the chimney is breached; shows acute distress in Choke Damp.

## Controls
- **[WASD]:** Locomotion / Kinematic exploration (swept collision via `AabbVoxelCollider`)
- **[SPACE]:** Jump (strictly jump, no fake triggers)
- **[Shift]:** Sprint
- **[Ctrl]:** Crouch
- **[1 - 4 / Wheel]:** Hotbar slot selection
- **[LMB]:** Mine / Strike voxel (Pickaxe)
- **[RMB]:** Place Basalt Voxel Block (when Slot 2 selected)
- **[V] or [F5]:** Toggle Camera Mode (Hero First-Person <-> Commander Orbit Cutaway)
- **[F12]:** Capture instant proof screenshot
- **[ESC]:** Toggle mouse cursor capture

## Launching
Run the 1-click batch launcher from the repository root:
```cmd
Launch_DesignLab_Scenario_10_Chimney.bat
```
