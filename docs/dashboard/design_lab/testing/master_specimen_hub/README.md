# Master Specimen Hub & Living Menagerie (All Creations Online)

> **Scenario Identifier:** `master_specimen_hub`  
> **Environment:** Cavern Layer 1 ($Y = 12\text{ to }25$) excavated from procedural seed `1337UL`  
> **Presentation Scene:** `src/Chimera.Presentation.Godot/Scenes/MasterSpecimenHub.tscn`  
> **Launcher Script:** `Launch_Master_Specimen_Hub.bat` / `scripts/run_master_specimen_hub_proof.ps1`  
> **Direct Protocol URI:** `chimera://launch/specimen_hub`

---

## 1. Architectural Concept & Purpose
The **Master Specimen Hub & Living Menagerie** is Chimera's premier biological observation facility. Built in response to the architectural requirement for all procedural creations to live *online and alive side-by-side in real-time continuous 60Hz physics*, the facility features an elevated steel catwalk overlooking four tempered-glass containment terrariums:

- **Tank 1 (Fauna — Subterranean Troglodyte Eco):** Houses an active Rain World-style hazard-sensing troglodyte climbing a micro-voxel Tower Cap fungal trunk, wading and swimming through a flooded silt canal with authentic buoyancy.
- **Tank 2 (Anatomy — Humanoid Phenotypes):** Displays four live humanoid specimens (Human, High Elf, Dwarf, Goblin) sculpted from discrete micro-voxels. Features continuous breathing kinematics, real-time facial morphing (ear elongation, jaw prognathism, nose hook), 5-digit articulated hands with Two-Bone analytical IK, and wearable pockets.
- **Tank 3 (Flora — Cavern Vivarium):** A cluster of micro-voxel Plump Helmets rooted in moist alluvial silt with pulsating bioluminescent spore cloud emitters.
- **Tank 4 (Thermal — Geothermal Caldera):** A boiling basalt magma pool emitting dynamic volcanic glow and periodic high-pressure steam geyser eruptions.

---

## 2. Invariant Compliance & Zero Hardcoding
- **Law I (Model-View Separation):** Unmanaged state structures evaluated in pure C# with 0-byte steady-state GC allocation; Godot consumes via discrete 60Hz double-buffered snapshots.
- **Law IV & X (Voxel Primacy & Pixel Theory):** Zero primitive `BoxMesh` or `CylinderMesh` mockups. All entities, trees, and pedestals are discrete micro-voxel meshes built via `SurfaceTool` with CCW winding and hue-shifted palettes.
- **Law V (Zero Hardcoding):** Surrounding cavern geology generated dynamically from `GeologicalStratigraphyGenerator` using seed `1337UL`.
- **Law VIII (Standard Controls):** Standard WASD locomotion, Space jump, Shift sprint, [V]/[F5] first-person/orbit swap, and hotbar 1-4.

---

## 3. Hardware GPU Visual Proofs

| Image | Description |
| :--- | :--- |
| ![Central Catwalk](screenshot_01_master_hub_central_catwalk.png) | **Central Catwalk:** Elevated observation platform overlooking all four glass containment terrariums. |
| ![Troglodyte Containment](screenshot_02_troglodyte_glass_containment.png) | **Tank 1 (Troglodyte):** Subterranean fauna climbing Tower Cap in water basin. |
| ![Humanoid Phenotypes](screenshot_03_humanoid_phenotype_containment.png) | **Tank 2 (Humanoid):** Side-by-side Human, Elf, Dwarf, and Goblin live breathing specimens. |
| ![Geothermal Caldera](screenshot_04_geothermal_magma_and_steam.png) | **Tank 4 (Geothermal):** Boiling magma pool and high-pressure steam geyser venting. |
