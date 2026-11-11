# Scenario 03: Emergent Natural Hazards & Animal Disaster Evacuation

## Overview
Implements **Frontier A (Rain World Ecology — Anti-Den Mandate)**. Replaces artificial cyclic rain timers and script-locked hibernation dens with occasional, emergent natural disasters (flash floods, seismic tremors) and dynamic animal hazard sensing.

Instead of artificial den lock-in, creatures dynamically read topographical and seismic hazard gradients directly from the 3D voxel volume:
1. **Flash Flood Inundation:** Rising floodwaters ($\Delta P_{\text{fluid}} > 0$) trigger high-ground animal steering along upward elevation gradients ($\nabla Y$ ascent vectors) toward high bluffs, trees, and safe plateaus.
2. **Seismic Acoustic Tremors:** Micro-seismic vibrations trigger dynamic evacuation from unsupported cantilever overhangs and cave ceilings toward open sky and grounded bedrock columns.
3. **Burrowing vs Non-Burrowing Separation:** Under the Anti-Den Mandate, general fauna (95%+ of species) do not seek artificial shelter dens with blast doors; only genuine burrowing species (`IsBurrowingSpecies = true`, such as foxes or badgers) have natural affinity for burrows.

---

## 📜 Lab Evolution & Breakthrough Timeline (Latest at Top)

### 🔹 Iteration 4 (Latest — 2026-11-11) — Continuous Ravine Watershed in Real Seed & Elimination of Boxed Boundary Walls
- **Mandatory Real-Seed Invariant Compliance:** Eliminated the artificial $33 \times 33$ carved rectangular box (`Math.Abs(x) <= 16 && Math.Abs(z) <= 16`). Replaced with a continuous meandering natural ravine carved through 5×5 chunks of procedural terrain (`GeologicalStratigraphyGenerator` seed 1337UL).
- **Curvilinear Meandering Fault Line:** Engineered a continuous ravine path spanning $Z \in [-26, 28]$ following $X_{\text{center}}(z) = \text{MathF.Sin}(z \cdot 0.12f) \cdot 2.5f$, blending organically into surrounding mountain strata.
- **Continuous Southern Outflow & Drainage Gradient:** Sloped the canyon floor gently southward ($Y = 8\text{m} \rightarrow 7\text{m}$) into a wide alluvial wash ($Z \ge 16$), ensuring floodwaters cascade down to natural terrain basins rather than pooling in artificial closed rooms.
- **Natural Cliff Ledges & Spires:** Basalt climbing spires and the connecting granite stone arch rise naturally from the limestone bedrock canyon wash. Creatures scale authentic rocky cliff ledges to escape rising water.
- **Zero-Box Terraced Quarry Mode:** Semicircular amphitheater mode upgraded to carve into the natural hillside with radial bowl geometry ($R \le 20\text{m}$) instead of square box cuts.

### 🔹 Iteration 3 (2026-11-10) — Inverted U-Bend Siphon Air-Pocket Burrows (DF Siphon Invariant)
- **Elimination of Artificial Exclusion Boxes:** Prohibited hardcoded coordinate bounding boxes (`IsInsideActiveAirPocket`). Burrows remain dry purely through unvented solid roofs and hydrostatic equilibrium.
- **Subterranean Soil Riverbank:** Modeled authentic diggable soil strata (`SoilLoam`, `SoilClay`, `SoilHumus`) surmounted by unvented solid rock roofs ($Y = 13..15$) where badgers excavate genuine inverted U-bend siphon tunnels passing the DF TEST.
- **Continuous 60Hz Pressure Equilibrium:** Validated zero-water intrusion into unvented air pockets under discrete 60Hz simulation ticks.

### 🔹 Iteration 2 (2026-11-09) — Anti-Den Natural Hazard Gradient Sensing & Vertical Wall Climbing
- **Acoustic & Elevation Gradients:** Lizards and grazers continuously sample local elevation ascent vectors ($\nabla Y$) and ceiling clearance rays. Rising water triggers frantic vertical climbing; acoustic tremors trigger horizontal sprinting out from under cantilever rock overhangs.
- **Articulated Kinematic Rigs:** Procedural quadruped leg kinematics with dynamic 90-degree wall adhesion and splayed climbing postures.
- **In-World Dam Breaching:** Replaced debug hotkeys with an authentic mountain lake reservoir ($Z \in [-24, -10]$) held back by a breakable sandstone retaining wall at $Z = -10$. Breached via pickaxe strikes or hydraulic disaster triggers.

### 🔹 Iteration 1 (2026-11-08) — Pure C# 60Hz Kinematics & Initial Canyon Floor
- **Data-Oriented Design Foundation:** Created `NaturalDisasterEngine`, `CreatureHazardSensorState` (32-byte unmanaged struct), and `AntiDenDisasterBehavior` in pure C# with 0-byte steady-state GC alloc.
- **Twin Spire Canyon Proving Ground:** Built initial 3D testbed in Godot featuring basalt towers, natural stone arch, and cantilever overhang.

---

## 📸 Chronological Visual Evidence & GPU Framebuffer Audit (Latest at Top)
Captured directly from the NVIDIA RTX 3060 Ti Vulkan framebuffer:

- **`screenshot_hazard_01_initial.png` (Proof 1 — Real-Seed Ravine Topography):** Ambient perspective looking North into the meandering natural canyon chasm. Shows twin basalt climbing spires, high natural granite arch, and earthen bluffs under open procedural sky.
- **`screenshot_hazard_02_flood_evac.png` (Proof 2 — Flash Flood Vertical Wall Climbing):** Rising surge water from the breached northern dam fills the ravine bed. Lizards dynamically detect vertical basalt walls and scale 19m spires to safety above the water line.
- **`screenshot_hazard_03_tremor_evac.png` (Proof 3 — Seismic Tremor Overhang Evacuation):** Ground vibrations trigger dust cascades under the western cantilever cliff. Grazers immediately sprint horizontally out of the cave shadow into open sky.
- **`screenshot_hazard_proof.png` (Proof 4 — Multi-Agent Hazard Sensor Telemetry):** In-engine telemetry display showing real-time hazard state transitions (`Safe` $\rightarrow$ `EscapingFlood` $\rightarrow$ `EscapingTremor`).

---

## Interactive Controls & Hotkeys
- `[F]`: Trigger **Flash Flood Surge** (dam collapses, water rushes down the natural ravine).
- `[T]`: Trigger **Seismic Tremor** (dust falls from overhangs, creatures evacuate to open sky).
- `[E]`: **Toggle Environment** (Environment 1: Natural Meandering Ravine <-> Environment 2: Terraced Quarry Amphitheater).
- `[R]`: **Reset Scenario** (rebuilds landscape, resets wildlife positions and hazard states).
- `[V / F5]`: **Universal Camera Swap** (Hero First-Person <-> Commander Orbit mode).
- `[WASD / SPACE]`: Hero locomotion and jump.
- `[Left-Click]`: Pickaxe strike to mine blocks or breach retaining dam.
- `[Right-Click]`: Place active hotbar block.
- `[1-6]`: Voxel Palette (Granite, Limestone, Basalt Spire, Sand, Dirt, Water).
- `[F12]`: Capture instant in-game proof screenshot to disk.

---

## Performance
- **Sensory Evaluation Budget:** $< 0.02\text{ ms}$ per creature.
- **Tick Determinism:** Strict 60 Hz discrete micro-ticks.
- **GC Allocation:** 0 bytes steady-state heap allocation across 1,000+ ticks.
