# Scenario 22: Dwarven Forge, In-World Anvil & Kinetic Striker Proving Ground

## 1. Overview & Mechanical Invariants
- **Domain:** In-World Physical Tooling, Striker Kinetic Yield Tensors, Sharpening Wear & In-World Workstations.
- **Law I (Model-View Invariants):** Pure C# `Chimera.Core` simulation (`System.Numerics` only, 0-byte steady-state GC alloc, discrete 60Hz ticks, 100% deterministic).
- **Law IV & X (Voxel Primacy & Asset Artistry):** Workstations (Granite pedestal, polished steel anvil, basalt forge hearth, water trough, grindstone) sculpted from real voxels in `VoxelWorld`. Zero fake primitive `BoxMesh` mockups.
- **Law VIII & IX (Embodied Agency & Anti-Ghost-Action):** Crafting and shaping metal occurs physically in 3D. Striking the anvil with a hammer deforms hot austenite into tool blanks. Dipping in water quenches to 62 HRC Martensite. Sharpening on grindstone hones $A_{\text{tip}}$ from $50\text{mm}^2$ down to $12\text{mm}^2$ razor edge with mass conservation.

## 2. In-Engine Geological Coordinates (Canonical Seed)
- **World Seed:** `237483ft5v57684` (`4608385116701242168UL`)
- **Hub Spawn Location:** `(79.0, 44.0, -43.0)` at Landmark Hub Chunk `[4, -3]`
- **Vista:** Mountain Lake & Canyon Spillway overlooking active Dwarven Forge patio.

## 3. Workstation Stations
1. **Forge Hearth (cx - 2, cz - 2):** Basalt firebox with 1450K magma crucible and bituminous coal.
2. **Dwarven Anvil (cx, cz):** Heavy polished steel anvil mounted on carved granite block.
3. **Quenching Basin (cx + 2, cz - 1):** Granite trough filled with fluvial liquid water.
4. **Grindstone (cx + 2, cz + 1):** Oak timber axle with limestone/sandstone abrasive disk.
5. **Granite Strike Face (cx - 3, dy = 0..3):** Quarry test wall for kinetic striker evaluation.
