# Scenario 09: Subterranean Troglodyte Wildlife & Arboreal Canopy Ecosystem

## Overview
Demonstrates autonomous subterranean troglodyte wildlife inhabiting authentic Dwarf Fortress **Cavern Layer 1 (Spore Forest)** with Rain World-style dynamic physical kinematics, emergent hazard-sensing, and Dwarf Fortress continuous 0–7 pressurized hydrology.

The lab provides two complete interactive testing environments:
- **Test 2 (Real-World Cavern Biosphere — Seed 1337UL):** Continuous 5×5 chunk procedural cavern generated via `GeologicalStratigraphyGenerator` and `CavernRegionCarver`. Zero artificial perimeter boundary walls! Organic undulating limestone/granite stone floor, natural groundwater aquifer lake, wild Tower Cap groves, bioluminescent shelf fungi, and Plump Helmet colonies.
- **Test 1 (Hydro-Dam Kinetic Stress Chamber):** Controlled 33×33 hydro-mechanical proving ground with an elevated water reservoir held back by an earthen limestone dam ($Z = 10$) with an embedded 3-second fuse TNT breaker block, continuous 20Hz `DfPressurizedHydrologyEngine`, and downstream river drainage.

You can switch between **Test 1** and **Test 2** at any moment in-game with **`[F2]`** or by typing `/test 1` or `/test 2` in the Minecraft-style Command Chat (`[T]`).

---

## 📜 Lab Evolution & Breakthrough Timeline (Latest at Top)

### 🔹 Iteration 5 (Latest — 2026-11-11) — Real-World Cavern Biosphere & Elimination of Synthetic Boundary Boxes
- **User Directive & Anti-Mockup Mandate:** The user observed that Scenario 09 was previously confined inside an artificial $33 \times 33$ carved rectangular box with boundary walls (`Math.Abs(x) == 16 || Math.Abs(z) == 16`) and flat floors. A separate authentic test was mandated to prove troglodyte kinematics inside genuine procedural terrain.
- **Multi-Test Architecture:** Refactored the proving ground to support dual hot-swappable test modes:
  - `Test 2: Real-World Cavern Biosphere` (Primary default)
  - `Test 1: Hydro-Dam Kinetic Stress Chamber` (Controlled dam-break stress test)
- **Continuous Multi-Chunk Cavern 1 Generation:** Implemented `GenerateRealWorldCavernBiosphere()` spanning 5×5 chunks ($X \in [-32, 47], Z \in [-32, 47], Y \in [-16, 31]$) using `GeologicalStratigraphyGenerator` and `CavernRegionCarver` with `DfCavernStratigraphyGenerator(worldSeed: 1337UL)`.
- **Zero Perimeter Boundary Walls:** Removed all artificial boundary walls. The cavern space is bounded organically by natural granite and limestone strata, with solid rock ceilings of at least 15 voxels extending to the surface mantle.
- **Natural Groundwater Aquifer Lake:** Formed an organic groundwater basin ($X \in [-8, 4], Z \in [-6, 6]$) filled with true `MaterialId.LiquidWater` fluid voxels (depth: 7) and lined with basalt beds and moist spore silt shorelines.
- **Wild Tower Cap Groves & Native Flora:** Planted wild Tower Cap trees growing organically out of natural cavern floor soil with 16m bioluminescent canopy illumination, wild Plump Helmets, and hanging ceiling shelf fungi.
- **Instant Test Toggle [F2] & Chat Commands:** Added `[F2]` hotkey toggle, `/test 1` and `/test 2` chat commands, and quick-action command pills in the `[T]` overlay for seamless real-time switching without restarting.
- **Automated Multi-Test GPU Harvesting:** Upgraded the automated CLI test harness (`--auto-capture`) to sequentially execute and capture framebuffer proof across both Test 2 and Test 1 in a single run.

### 🔹 Iteration 4 (2026-11-11) — Viewport Immersion Cleanup, F3 Telemetry & Continuous River Drainage
- **Viewport Minimalism & Immersion Mandate:** Removed all intrusive text banners, control hint bars, and 7 persistent buttons that were blocking first-person sightlines across the center of the screen.
- **Minecraft-Style Command Chat Overlay [T] / [/]:** Relocated the dynamic status feedback line and all clickable quick-action pills (`🌊 /flood`, `🧨 /tnt`, `🧗 /climb`, `🏊 /swim`, `⏸️ /pause`, `🎥 /camera`, `🔄 /reset`, `🔬 /switch`, `📸 /proof`) into a collapsible bottom overlay opened with `[T]` or `[/]`.
- **F3 Diagnostic Telemetry Toggle:** Placed the top-left technical telemetry (FPS, discrete ticks, troglodyte positions) behind `[F3]`, preserving cinematic playtesting by default.
- **Natural River Trench & Downstream Drainage:** Carved a 1-block channel trench freeboard ($Y_{\text{bed}}=8, Y_{\text{water}}=9, Y_{\text{bank}}=10$) and added an active southern drainage sink ($Z = -15$) so water flows naturally downstream rather than pooling into an artificial room-swamping bathtub.

### 🔹 Iteration 3 (2026-11-10) — Continuous Dwarf Fortress Pressurized Hydrology & Bedrock Footers
- **Forensic Root-Cause Fix:** Replaced static mid-air water voxels with continuous 20Hz `DfPressurizedHydrologyEngine` coupling ($33 \times 8 \times 33$ simulation grid).
- **Physical Dam Bedrock Footer Invariant:** Anchored the limestone retaining dam down to bedrock layer ($Y = 9$) and lined channel banks with basalt riprap to eliminate premature hydrostatic uplift blowouts at rest.
- **Explosion & Mining Coupling:** Linked TNT detonations (`DetonateTnt()`) and Left-Click pickaxe strikes directly to `_hydrologyEngine.SetAir(sx, sy, sz)`, unleashing genuine physical fluid cascades.
- **Dynamic Voxel Fluid Hazard Evacuation:** Grounded troglodyte hazard sensing in real voxel fluid submersion (`inWater && submersion > 0.15f`). Added automated test `Troglodyte_RisingVoxelWater_TriggersHazardEscape` (5/5 tests green).

### 🔹 Iteration 2 (2026-11-10) — In-World Dam & TNT Breaker, Universal [V] Camera Swap & Command Chat
- **Anti-Fake-Control Mandate (Law VIII):** Eliminated temporary debug keys (`[F]`, `[G]`, `[V]`). Created an in-world physical retaining dam at $Z = 10$ with an embedded 3-second fuse TNT block.
- **Universal Camera Mode Swap [V]:** Codified `[V]` (and alternate `[F5]`) as the permanent universal hotkey to toggle between Hero First-Person and Commander Orbit mode, freeing `[Tab]` strictly for scenario switching.
- **Interactive Command Console:** Implemented the initial command chat overlay to isolate out-of-game simulation overrides from locomotion keys.

### 🔹 Iteration 1 (2026-11-09) — Foundational Kinematics & Cavern Layer 1 Proving Ground
- **Pure C# 60Hz Kinematics:** Implemented `src/Staging/SubterraneanFauna/` (`TroglodyteState.cs`, `TroglodyteSensoryEvaluator.cs`, `TroglodyteKinematics.cs`).
- **Tower Cap Arboreal Mechanics:** Developed radial trunk grip adherence, 2.4 m/s vertical stem ascent, and Spore Cap canopy nesting.
- **Archimedes Fluid Mechanics:** Implemented buoyant flotation ($\rho = 880\text{ kg/m}^3$), viscous water drag ($C_{\text{drag}} = 3.8$), and bank-climbing traction.
- **DoD & Zero-Allocation Verification:** Achieved 0-byte steady-state GC allocation across 1,000 discrete ticks. Built initial 3D testbed `Scenes/TroglodyteProvingGround.tscn`.

---

## 📸 Chronological Visual Evidence & GPU Framebuffer Audit (Latest at Top)
Captured directly from the NVIDIA RTX 3060 Ti Vulkan framebuffer:

### 🌟 Latest Test 2 (Real-World Cavern Biosphere) Evidence:
- **`screenshot_troglodytes_04_realworld_cavern.png` (Proof 5 — Real-World Cavern Biosphere):** Panoramic first-person view of the multi-chunk procedural cavern (Seed: 1337UL). Zero artificial boundary walls. Natural undulating stone contours, wild Tower Cap forest with bioluminescent canopies, hanging shelf fungi, and roaming troglodyte herd.
- **`screenshot_troglodytes_05_procedural_lake.png` (Proof 6 — Natural Groundwater Aquifer Lake):** Ground-level shoreline perspective showing troglodyte `Vex` actively swimming in the organic subterranean aquifer pool lined with basalt and spore silt.

### 🏛️ Historical Test 1 (Hydro-Dam Kinetic Stress Chamber) Evidence:
- **`screenshot_troglodytes_manual.png` (Proof 4 — Clean Minimalist Viewport):** Uncluttered first-person hero perspective with discrete crosshair, 6-slot hotbar, and active troglodytes.
- **`screenshot_troglodytes_01_initial.png` (Proof 1 — Ambient Dam Basin):** Flooded river channel, mud silt banks, Tower Cap trees, and the northern reservoir retaining dam with embedded TNT block.
- **`screenshot_troglodytes_02_climbing.png` (Proof 2 — Vertical Stem Climbing):** Troglodyte `Skar` gripping Tower Cap woody stem and climbing upward to canopy safety.
- **`screenshot_troglodytes_03_swimming.png` (Proof 3 — Buoyant Channel Swimming):** Troglodyte `Vex` floating via Archimedes buoyancy and demonstrating bank-climbing traction.
- **`screenshot_troglodyte_proof.png` (Multi-Agent Telemetry Summary):** Framebuffer capture with active kinematic vectors and state transitions.

---

## Interactive Controls & Hotkeys
- `[F2]`: **Toggle Test Mode** (Test 2: Real-World Cavern Biosphere <-> Test 1: Hydro-Dam Stress Box).
- `[WASD / SPACE]`: Hero locomotion and jump (~1.33 block clearance).
- `[V / F5]`: Universal Camera Swap (Hero First-Person <-> Commander Orbit mode).
- `[T / /]`: Open Command Chat console (`/test 1`, `/test 2`, `/flood`, `/tnt`, `/climb`, `/swim`, `/pause`, `/camera`, `/reset`, `/proof`).
- `[F3]`: Toggle technical debug telemetry overlay.
- `[P]`: Pause / Unpause 60Hz discrete simulation.
- `[Left-Click]`: Pickaxe mine stone, breach dam wall, or ignite 3-second fuse TNT block.
- `[Right-Click]`: Place active hotbar block.
- `[1-6]`: Voxel Palette (Granite, Limestone, Tower Cap Wood, Spore Cap, Shelf Fungus, Water).
- `[F12]`: Capture instant in-game proof screenshot to disk.

---

## 1-Click Launchers
- **`Launch_DesignLab_Scenario_09_Troglodytes_RealWorld.bat`:** Boots directly into Test 2 (Real-World Cavern Biosphere).
- **`Launch_DesignLab_Scenario_09_Troglodytes_HydroDam.bat`:** Boots directly into Test 1 (Hydro-Dam Stress Box).
- **`Launch_DesignLab_Scenario_09_Troglodytes.bat`:** Master launcher (defaults to Test 2).
