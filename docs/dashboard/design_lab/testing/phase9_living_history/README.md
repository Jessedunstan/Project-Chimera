# Feature Dossier: Phase 9 Living History Chronicle & Necromancer Spire

**Module:** `src/Chimera.Core/Macro/History/` & `src/Chimera.Presentation.Godot/Scripts/World/MainWorld.cs`  
**Test Suite:** `src/Chimera.Tests/Macro/ProceduralHistoricalChronicleTests.cs` (8/8 Passing)  
**Status:** Ingested & Verified on Mainline  
**Date:** 2026-11-21  

---

## 1. What It Does & Why It Matters
Integrates 250 years of deterministic world history across 4 canonical civilizations into Project Chimera's infinite 3D voxel sandbox:
- **Procedural Historical Chronicle Generator:** Simulates civilization founding, territorial wars, artifact forging, and the rise of necromancy.
- **Physical Necromancer Spire World Gen:** Constructs a 28-meter tall cylindrical obsidian spire tower (`RockObsidian`) with interior basalt spiral stairs, subterranean bone charnel crypt, and library level at $Y = \text{surfaceY} + 10$.
- **In-World Readable Dark Slabs:** Grounded obsidian lectern pedestal bearing 'The Black Slab of Undeath'. Right-clicking with standard controls deciphers the slab, prints occult lore to command chat, and triggers offline SAPI/TTS speech narration.
- **Automated 4-Waypoint Camera Tour:** Executes automated hardware GPU frame captures across Surface Colony, Cavern Layer 1, Magma Caldera, and Necromancer Spire.

---

## 2. Invariants & Performance
- **Law I (Model-View Invariants):** Pure C# Core chronicle engine, 0 steady-state GC allocations in query loops.
- **Law IV (Voxel Primacy):** The tower, stairs, and lectern are authentic discrete voxels in `VoxelWorld`. Zero primitive `BoxMesh` mockups.
- **Law VIII (Standard Controls):** Right-click deciphers lore with physical arm swing and reticle HUD telemetry.
- **Law XII (Eye-Verification):** Evaluated with multimodal vision tools confirming 86 FPS, solid backface culling, and zero polygon clipping.

---

## 3. Pre-Built Proving Ground Waypoints
1. **Surface Settlement & Shelter:** Position $(0, 54, 0)$, elevated overview of colonist lodge and terrain.
2. **Cavern Layer 1 Spore Forest:** Subterranean level $(0, -18, 0)$, bioluminescent canopy.
3. **Magma Caldera & Geothermal Depths:** Deep magma reservoir $(8, -48, 8)$.
4. **Necromancer Spire & Dark Slab:** Towering obsidian spire at $(60, 64, -60)$ with inscribed dark slab.

---

## 4. Visual Proof & Thumbnail
- **Configuration File:** `scenario_spec.json`
- **Thumbnail:** `thumbnail.png`
- **Proof Screenshots:**
  - `screenshot_surface_colony.png`
  - `screenshot_cavern_layer1.png`
  - `screenshot_magma_caldera.png`
  - `screenshot_necromancer_spire.png`
