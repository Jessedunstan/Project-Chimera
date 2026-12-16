# Project Chimera — Master Game Plan: Sim-Synced Smooth Voxels, Grounding, Dirt Town Fracture & AAA Hybrid Meshing

> **Status:** Active Execution Plan (Created 2026-12-16 by `1 - COMMANDER`)  
> **Rule:** Strict dependency-ordered execution (`Phase 0 -> Phase 1 -> Phase 2 -> Phase 3 -> Phase 4 -> Phase 5`). Never skip the simulation layer (`Chimera.Core`); `Chimera.Presentation.Godot` always represents authoritative simulation state.

---

## Phase 0 — Immediate Unblockers, Meshing Speedup & Proof Gate (Current Sprint)
1. **Option 1 Proof Captures & Law XII Eye-Verification:** Capture and visually inspect `--capture-afterlife-proof`, `--capture-economy-round4-proof`, and castle proof inside `TEST SEED 3249654f4f44954`.
2. **Narrator Spam Fix:** Gate/rate-limit the repetitive `"The deep caverns are calm today. Time to check the tools."` greeting in `MainWorld.Colonists.cs` so colonists/narrator do not spam TTS/speech bubbles.
3. **Travel to Sky Scenario Fix:** Fix `FindNearestSkyIslandPoint` / `[F4]` Travel to Sky scenario so activating it spawns/resolves the nearest sky island (prioritizing an island directly overhead when standing under one) and teleports the Hero safely onto the island deck instead of dropping into the sea.
4. **Phase 1 Meshing & Streaming Speedup:**
   - Copy `ChunkNeighborhood` into a pooled flat `18^3` `Span` slab in `DualContourMesher.GenerateMesh` to eliminate virtual `GetVoxel` dispatch and vectorize 27-tap density with `.NET 8 System.Runtime.Intrinsics`.
   - Pool `ChunkMeshData` buffers and parallelize `DualContourMesher` deterministically.
   - Hoist `VoxelChunk.PopulateFromStratigraphy` `(x, z)` column lookups from `16^3` to `16^2`.
   - Reuse `RenderingServer` mesh RIDs in `VoxelChunkNode` instead of allocating `ArrayMesh`/`Variant` per chunk rebuild.
   - Verify 0B steady-state GC, positive frame-time delta, and green `dotnet test Chimera.sln`.

---

## Phase 1 — Top Architecture Priority: Sim <-> Presentation Smooth Geometry Sync
> **Core Invariant:** Smooth geometry lives in `Chimera.Core` first. Collision, mining, placement, and Dual Contouring all query the **exact same** authoritative Core SDF.

- **1A. Authoritative Core Smooth SDF & Collider Parity (`AabbVoxelCollider.Step` <-> `DualContourMesher`):**
  - Expose a deterministic, 0-alloc Core smooth SDF evaluator (matching `DualContourMesher`'s smoothed density field) and drive `AabbVoxelCollider.Step` ground/wall/step resolution from it so the Hero walks on the exact smooth terrain slope rather than invisible 1m stair-step cubes.
- **1B. Micro-Voxel Carving SDF Intersection (`MineVoxelWithStriker`):**
  - When a strike fractures a terrain voxel into a `MicroVoxelBrick8x8x8`, initialize sub-voxel occupancy from the exact smooth SDF (`density >= isoLevel`) instead of a full `8x8x8` solid cube, so mining **subtracts** mass along the smooth surface rather than popping a square Minecraft cube out of the ground.
  - Ensure depleted voxels (`occupancy == 0`) clear cleanly to `Air` and never linger invisibly or refuse to disappear.
- **1C. Architectural vs. Organic SDF Decoupling:**
  - Isolate sculpted/structural materials (bricks, planks, elven canopy bridges, towers, spawn buildings) from organic terrain 27-tap smoothing so mining a cave floor or placing a block near a bridge/building **never** fuses cave ceilings to floors or melts adjacent structures.
- **1D. Natural Digging Depth & Neighbor Ridgeline Contract:**
  - **Digging 1 voxel down:** The excavated cell must guarantee at least one sample point reaching the voxel below it, while the 8 horizontal neighbors smoothly slope inward from that depth.
  - **Placing 1 loose voxel (dirt/gravel/sand):** Guarantees at least one peak point reaching the top of the voxel; adjacent loose voxels join into a continuous ridgeline or flat-topped mound rather than disconnected pimples.

---

## Phase 2 — Grounding & Natural Forest Placement
- **2A. Natural Biome & Soil-Fertility Forest Placement (`.agents/inbox/commander_natural_forest_placement.md`):**
  - Sample `GeologicalStratigraphyGenerator` slope, moisture, and nitrogen (`SoilFertilitySample`) for stratified jittered root placement (`Broadleaf Oak`, `Boreal Pine`, wind-pruned `Krummholz`), deleting the inbox brief upon completion.
- **2B. Zero-Floating Roots, Supports & Foundations:**
  - All trees, elven trunks, castle walls, pillars, and procedural structures must extend root/foundation columns downward until seated firmly in solid ground (displacing surface dirt/soil smoothly so zero bases float).

---

## Phase 3 — "Dirt Town" Material-Specific Micro-Voxel Fracture, Re-Clumping & Persistence
- **3A. Material-Specific Fracture Geometry:**
  - Replace uniform cubic debris with material-driven micro-voxel fracture shapes: mud/clay clumps deform and re-clump together when compressed; wood breaks into anisotropic splinters; stone/ore breaks into angular shards; brittle ceramics/glass shatter into discrete sub-voxels on impact.
- **3B. Persistent Continuity ("Nothing Ever Disappears" at Scale):**
  - Implement a scalable spatial-hash resting-debris & sleeping-chunk compaction system (merge settled micro-clumps back into terrain/piles, sleep distant bodies with 0B tick cost) so every broken shard persists without blowing up physics or memory.

---

## Phase 4 — Refined Materials, Minimal Workstations, Market Bubbles & Legendary Masters
- **4A. Raw -> Refined Material Pipeline:**
  - Realistic structural dimensions (thin brick walls, stone slabs, bent metal brackets/pipes) produced from raw stone/ore/clay/wood via minimal, dead-simple workstations (e.g., **Furnace** + **Grinder/Workbench**: select output -> insert raw input -> retrieve refined material).
- **4B. Market Bubble & NPC Profession Integration:**
  - Wire refined goods and workstation demand into Market Bubbles, opening dedicated craftsman/smith/mason/potter/mage professions.
- **4C. Town Rumors & Legendary Masters:**
  - Townsfolk share location-grounded rumors about regional Legendary Craftsmen and Mages whom the Hero can seek out to learn advanced recipes/techniques.

---

## Phase 5 — Hybrid AAA Sheath Mesh + Underlying Destructible Voxel Grid
- **5A. Tight-Wrapped AAA Polygon Sheaths over Micro-Voxel Grids:**
  - Upgrade Hero tools, weapons, armor, everyday props (candles, wheels, balls, pottery, ornate curved metal taps), workstations, and Crimson Desert / Dwarf Fortress blueprints from blocky cuboids to crisp AAA-meshed exteriors tightly mapped onto an underlying `MicroVoxelBrick` grid.
- **5B. Form-Preserving Breakage & Shatter Physics:**
  - Impacts sever coherent multi-voxel chunks (preserving local curved sheath geometry on broken pieces), while brittle materials (pottery/porcelain) shatter into discrete micro-voxels on high-energy ground impact, unified under Phase 3B persistent spatial compaction.
