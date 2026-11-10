# Scenario 09: Subterranean Troglodyte Wildlife & Arboreal Canopy Ecosystem

## Overview
Demonstrates autonomous subterranean troglodyte wildlife inhabiting Dwarf Fortress **Cavern Layer 1 (Spore Forest)** with Rain World-style dynamic physical kinematics and emergent hazard-sensing.

Unlike naive mob models that only pathfind along 2D navmeshes, Chimera troglodytes possess full 3D arboreal climbing kinematics and fluid swimming mechanics:
1. **Tower Cap Woody Stem Climbing:** When seeking refuge, nesting perches, or fleeing rising floodwaters, troglodytes grip vertical trunks (`MaterialId.WoodTowerCap`), adhere radially to the bark, and ascend vertically at 2.4 m/s.
2. **Glowing Spore Cap Canopy Nesting:** Upon reaching the umbrella fungal canopy (`MaterialId.FloraSporeCap`), troglodytes perch atop the glowing shelf, surveying the cavern floor and bioluminescent shelf fungi below.
3. **Buoyant Water Swimming & Bank Climbing:** In subterranean flooded channels (`MaterialId.LiquidWater`), Archimedes buoyancy ($\rho_{\text{troglodyte}} \approx 880\text{ kg/m}^3 < \rho_{\text{water}} = 1000\text{ kg/m}^3$) keeps creatures afloat with viscous water drag ($C_{\text{drag}} = 3.8$). Upon reaching solid mud silt shores, troglodytes initiate bank-climbing traction to emerge onto dry land.
4. **Dynamic Hazard Sensing (Anti-Den Parity):** Zero cyclic rain timers, zero script-locked bunker dens. Rising cavern floodwaters trigger dynamic hazard urgency ($U_{\text{hazard}} \to 1.0$), prompting troglodytes to evacuate submerged banks and climb Tower Cap trunks to arboreal canopy refuge.

---

## Technical Architecture
- **Pure C# 60Hz Kinematics:** `src/Staging/SubterraneanFauna/` (`TroglodyteState.cs`, `TroglodyteSensoryEvaluator.cs`, `TroglodyteKinematics.cs`).
- **DoD Compliance:** 64-byte unmanaged struct (`TroglodyteState`), cache-line aligned, zero-allocation stack execution.
- **Unit Test Coverage:** 4/4 passing xUnit tests in `SubterraneanTroglodyteTests.cs` (stem climbing, buoyant water swimming, hazard evasion, and 0-byte steady-state GC allocation across 1,000 ticks).
- **3D Interactive Proving Ground:** `Scenes/TroglodyteProvingGround.tscn` and `TroglodyteProvingGround.cs` in real procedural cavern terrain (`seed: 1337UL`) with hero avatar kinematics, live wildlife agents, and HUD telemetry.
- **1-Click Batch Launcher:** `Launch_DesignLab_Scenario_09_Troglodytes.bat`.

---

## Interactive Controls
- `[F]`: Trigger Subterranean Flood Surge (water rises in cavern channel, troglodytes ascend Tower Caps).
- `[C]`: Force Stem Climbing (commands troglodytes to scale nearest Tower Cap trunk).
- `[W]`: Channel Swim Exercise (demonstrates buoyant swimming and bank climbing).
- `[R]`: Reset Troglodytes & Flood Waters.
- `[TAB]`: Cycle Scenarios (01 -> 02 -> 03 -> 04 -> 05).
- `[F12]`: Capture In-Game Proof Screenshot.
- `[1-6]`: Voxel Palette (Granite, Limestone, Tower Cap Wood, Spore Cap, Shelf Fungus, Water).

---

## Visual Proof Evidence
Captured autonomously from the GPU framebuffer:
- `screenshot_troglodytes_01_initial.png`: Ambient Cavern Layer 1 overview with flooded channel and Tower Cap mushroom trees.
- `screenshot_troglodytes_02_climbing.png`: Troglodytes gripping and ascending Tower Cap woody stems into glowing canopies.
- `screenshot_troglodytes_03_swimming.png`: Archimedes buoyant water swimming across channel and bank-climbing traction onto dry silt.
- `screenshot_troglodyte_proof.png`: Comprehensive multi-agent telemetry overview.
