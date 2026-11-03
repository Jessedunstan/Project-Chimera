---
title: "Sparse Voxel Engine, Raycasting & Swept AABB Physics"
category: "simulation"
status: "stable"
last_updated: "2026-10-27"
owner_role: "df-simulation"
source_files:
  - "src/Chimera.Core/Voxels/VoxelWorld.cs"
  - "src/Chimera.Core/Voxels/VoxelChunk.cs"
  - "src/Chimera.Core/Voxels/VoxelRaycast.cs"
  - "src/Chimera.Core/Physics/AabbVoxelCollider.cs"
  - "src/Chimera.Core/Navigation/VoxelPathfinder.cs"
depends_on:
  - "wiki/architecture/application_block_diagram.md"
  - "wiki/architecture/model_view_isolation.md"
---

# Sparse Voxel Engine, Raycasting & Swept AABB Physics (Minecraft Core)

[Wiki Home](../README.md) > Simulation > Voxels & Kinematics

---

## 1. Overview & Minecraft Java Core Lineage

Project Chimera implements a high-performance 3D voxel sandbox engine designed as an extensible, pure C# evolution of **Minecraft Java Core**:
- **Sparse Chunk Management:** Unbounded worlds divided into $16 \times 16 \times 16$ voxel chunks.
- **Fast 3D DDA Raycasting:** Zero-allocation Amanatides & Woo ray traverser.
- **Swept AABB Kinematics:** Fixed 60 Hz physics with integer-cell collision stepping, 1-block auto-step-up, and anti-tunneling guarantees.
- **3D Voxel Pathfinder:** A* pathfinding with Euclidean heuristics, multi-level step-ups, and gravity drops.

---

## 2. Coordinate System & Floor Division

Chunks are indexed by [`ChunkCoord`](../../src/Chimera.Core/Voxels/ChunkCoord.cs) $(X, Y, Z)$.  
To correctly handle negative world coordinates without off-by-one errors, bitwise arithmetic with floor division is used:

```csharp
public static ChunkCoord WorldToChunk(int worldX, int worldY, int worldZ, out int localX, out int localY, out int localZ)
{
    int cx = worldX >> 4;
    int cy = worldY >> 4;
    int cz = worldZ >> 4;
    localX = worldX & 15;
    localY = worldY & 15;
    localZ = worldZ & 15;
    return new ChunkCoord(cx, cy, cz);
}
```

```
World X:  -17  -16  -15  ...   -1    0    1   ...   15   16   17
Chunk X:   -2   -1   -1  ...   -1    0    0   ...    0    1    1
Local X:   15    0    1  ...   15    0    1   ...   15    0    1
```

---

## 3. Amanatides & Woo 3D DDA Raycasting (`VoxelRaycast.cs`)

Voxel raycasting for mining, placement, and line-of-sight is solved using the canonical Amanatides & Woo Fast Voxel Traversal algorithm:
- Operates in $O(\Delta x + \Delta y + \Delta z)$ discrete voxel steps.
- Guarantees zero heap allocation.
- Computes both the target voxel (`HitVoxel`) and the preceding empty voxel (`PlacementVoxel`) for instant block placement.

---

## 4. Swept AABB Physics & Anti-Tunneling (`AabbVoxelCollider.cs`)

Entities step at fixed $\Delta t = \frac{1}{60}\text{ s}$ through [`AabbVoxelCollider`](../../src/Chimera.Core/Physics/AabbVoxelCollider.cs):

```mermaid
flowchart TD
    Step["Fixed Micro-Tick (dt = 1/60s)"] --> SweepX["1. Sweep X-Axis Velocity"]
    SweepX --> CollideX{"Voxel Collision?"}
    CollideX -->|Yes| ResolveX["Snap to Cell Boundary\nVx = 0"]
    CollideX -->|No| AdvanceX["X += Vx * dt"]

    AdvanceX --> SweepZ["2. Sweep Z-Axis Velocity"]
    SweepZ --> CollideZ{"Voxel Collision?"}
    CollideZ -->|Yes| ResolveZ["Snap to Cell Boundary\nVz = 0"]
    CollideZ -->|No| AdvanceZ["Z += Vz * dt"]

    AdvanceZ --> SweepY["3. Sweep Y-Axis Velocity (Gravity)"]
    SweepY --> CollideY{"Floor / Ceiling Hit?"}
    CollideY -->|Floor| Ground["Snap to Top of Voxel\nVy = 0, IsGrounded = true"]
    CollideY -->|Ceiling| Ceil["Snap to Bottom of Voxel\nVy = 0"]
    CollideY -->|Air| Fall["Y += Vy * dt\nIsGrounded = false"]
```

### 1-Block Auto-Step-Up:
When moving horizontally against a 1-block voxel wall, if the clearance above the block is at least entity height ($\ge 2\text{ voxels}$), the collider smoothly elevates the kinematic body onto the upper ledge without stopping.

Verified by integration test suite [`AabbVoxelWorldIntegrationTests.cs`](../../src/Chimera.Tests/Physics/AabbVoxelWorldIntegrationTests.cs) directly against sparse chunk [`VoxelWorld.cs`](../../src/Chimera.Core/Voxels/VoxelWorld.cs).

---

## 5. 3D Voxel Pathfinder (`VoxelPathfinder.cs`)

The pathfinder runs a 3D A* search over the voxel grid:
- **Heuristic:** 3D Euclidean distance $h = \sqrt{\Delta x^2 + \Delta y^2 + \Delta z^2}$.
- **Movement Capabilities:**
  * 4-directional horizontal traversal.
  * 1-block upward step-up (requires $2\text{ blocks}$ vertical clearance).
  * 1 to 3 block gravity drops.
- **Zero-Allocation Pools:** Uses pre-allocated static node and heap pools for up to 1024 search nodes.

---

## 6. Physical Grappling, Twisting Shear Fracture & Voxel Gibs

Unified integration of Rain World physics, Dwarf Fortress tissue mechanics, and Minecraft voxel kinematics:
- **`PhysicalGrappleJoint.cs`:** 3D unmanaged distance-spring Verlet damper modeling physical grapples between pawn body chunks and anatomical sockets (rest length $d_0$, stiffness $k$, damping $c$). Displacements scale by inverse mass ratio:
  $$\Delta \vec{x}_D = \vec{F} \cdot \frac{m_A}{m_A + m_D} \cdot \frac{(\Delta t)^2}{m_D}, \quad \Delta \vec{x}_A = -\vec{F} \cdot \frac{m_D}{m_A + m_D} \cdot \frac{(\Delta t)^2}{m_A}$$
- **`DfTwistingBiteEvaluator.cs`:** Evaluates twisting torque $\vec{\tau}$ and bite force $F_{\text{bite}}$ against polar moment of inertia $J = \frac{\pi R^4}{2}$. Traverses concentric layers (Skin $\rightarrow$ Fat $\rightarrow$ Muscle $\rightarrow$ Cartilage/Bone). When combined shear stress exceeds material fracture limit ($\tau \ge S_f$), limb detachment (`SeveredLimb = true`) occurs.
- **`SeveredVoxelGibEntity.cs`:** Unmanaged swept AABB gib physics entity stepping at 60Hz. Bounces off solid voxels with restitution ($e = 0.35$), applies surface friction, drains blood droplets, and settles on terrain.
- **`TerritoryGrid.cs`:** Blood shed by severed tissue diffuses through 3D cells via `DepositBloodScent` and guides carnivores via `EvaluateScentGradient` ($\nabla C$). Verified by [`PhysicalWrestlingAndFractureTests.cs`](../../src/Chimera.Tests/Physics/PhysicalWrestlingAndFractureTests.cs).

---

## 8. Subterranean Cavern Generation & Interactive Fort Construction

- **`GenerateCavernRegion(DfCavernStratigraphyGenerator, minChunk, maxChunk)`:**
  Integrates Dwarf Fortress 3-tier cavern stratigraphy from Y: -4 to Y: 4. Chunks sample procedural 3D noise voids, hollow chambers, and biomes:
  * **Cavern Layer 1 (y 75..95):** Spore Forest (mud silt floors, giant spore tree cap chambers, Plump Helmets).
  * **Cavern Layer 2 (y 45..70):** Sunken Sea (subterranean fluid basins, heavy aquifers, water bodies).
  * **Cavern Layer 3 (y 16..40):** Adamantine Abyss (magma fissures, basalt shores, Raw Adamantine spires).
- **Greedy Meshing of Hollow Caverns:**
  `GreedyVoxelMesher` seamlessly evaluates solid/air boundaries across voxel faces in all 3 axes ($X, Y, Z$). Voids between cavern floors and overhead stone strata generate boundary faces with outward-pointing normals, correctly meshing interior cavern ceilings, stalactites, and hollow chambers.
- **Interactive Voxel Placement (`VoxelRaycast.PlacementVoxel`):**
  Right-click mouse input in both Commander Orbit and Hero modes samples `VoxelRaycastHit.PlacementVoxel` (the adjacent face neighbor in the direction of the hit normal) and places solid stone blocks mapped from the active tool hotbar slot:
  * **Slot 1 (Pickaxe):** RockLimestone
  * **Slot 2 (Chisel):** RockSandstone
  * **Slot 3 (Warhammer):** RockGranite
  * **Slot 4 (Battleaxe):** RockBasalt
  Enables tactical fortification construction, sealing aquifer breeches, and building subterranean outposts. Verified by unit tests in [`DfCavernBiomeAndHydrologyTests.cs`](../../src/Chimera.Tests/Macro/DfCavernBiomeAndHydrologyTests.cs).

To adhere to the Data-Oriented Design (DoD) zero-heap allocation invariant, [`Voxel`](../../src/Chimera.Core/Voxels/Voxel.cs) is strictly packed into 8 unmanaged bytes (`[StructLayout(LayoutKind.Sequential, Pack = 1)]`):

| Offset | Field | Type | Size | Description |
|---|---|---|---|---|
| 0 | `Material` | `MaterialId` | 2 bytes | Dwarf Fortress geological rock, soil, or metal identifier |
| 2 | `TemperatureK` | `ushort` | 2 bytes | Ambient thermodynamic temperature in Kelvin |
| 4 | `Bioluminescence` | `byte` | 1 byte | Native biological light emission (Rain World glow) |
| 5 | `Flags` | `VoxelFlags` | 1 byte | Bitmask (`Solid`, `Transparent`, `Fluid`, `Emissive`) |
| 6 | `LightLevel` | `byte` | 1 byte | Ambient daylight / synthetic lighting (0..15) |
| 7 | `CustomData` | `VoxelCustomData` | 1 byte | Unmanaged 1-byte bit-packed auxiliary state |

### `VoxelCustomData` Bitfield Layout:
[`VoxelCustomData`](../../src/Chimera.Core/Voxels/VoxelCustomData.cs) packs two orthogonal physical properties into a single byte with absolute zero bit collisions:

```
 Bit:   7     6     5     4     3     2     1     0
      [ Silt ][ Silt ][ Strain  ][ Strain  ][ Strain  ][ Strain  ][ Strain  ][ Strain  ]
      <-- Mud Silt --> <----------------- Micro-Fissure Plastic Strain ----------------->
         (Bits 6..7)                                 (Bits 0..5)
```

1. **Bits 0..5 (`0x3F`, range 0..63):** Residual micro-fissure plastic strain ($1/63 \approx 1.587\%$ per quantum). Quantizes accumulated sub-fracture work-hardening fatigue from kinetic striker impacts.
2. **Bits 6..7 (`0xC0`, shift 6, range 0..3):** Subterranean mud silt depth from hydrology simulation:
   - `0 = CleanBedrock`
   - `1 = LightDust`
   - `2 = MoistSilt`
   - `3 = ArableSporeSoil` (required for subterranean flora farming, e.g. Plump Helmets).
3. **Orthogonal Mutators:**
   - `WithStrainQuantum(byte)` preserves bits 6..7 while updating strain.
   - `WithMudSiltLevel(byte)` preserves bits 0..5 while updating mud silt.
4. **Zero Heap Allocation:** Fully blittable, unmanaged, with implicit conversions to/from `byte` for backwards compatibility with fluid depth buffers. Verified by [`VoxelCustomDataTests.cs`](../../src/Chimera.Tests/Voxels/VoxelCustomDataTests.cs).
5. **Coupled Subsystem Behaviors:**
   - **Subterranean Farming:** `DfSubterraneanEcosystemEngine.StepGrowth` checks floor `MudSiltLevel >= LightDust` for Plump Helmet and spore tree viability.
   - **Stress-Corrosion Cracking:** Damp silt (`MudSiltLevel >= 2`) reduces rock shear fracture threshold by 10% to 15% via micro-fissure water absorption.
   - **Kinetic Mud Dispersal:** Blunt kinetic strikes ($p \ge 0.5\text{ N}\cdot\text{s}$) blast away surface mud silt by 1 level while accumulating fatigue.
   - **Greedy Meshing Silt Patina:** `GreedyVoxelMesher` and `VoxelColorPalette` render upward-facing floor quads with rich subterranean silt and spore patinas without extra draw calls.

---

## 7. Infinite Chunk Streaming & Zero-Allocation Chunk Pooling

### `WorldConfig`: Procedural Seed Determinism
[`WorldConfig`](../../src/Chimera.Core/Voxels/WorldConfig.cs) is an immutable readonly struct governing world generation parameters:
- `Seed`: 64-bit unsigned integer seed.
- `SeedString`: Original human-readable string seed.
- `HashSeed(string)`: Deterministic SHA-256 seed hasher converting alphanumeric input (e.g. `"Chimera-Genesis"`, `"DwarfFortress40d"`) into 64-bit unsigned integers.
- `RenderDistanceChunks`: Active chunk radius around the player (e.g. 4 to 12 chunks).
- `UnloadDistanceChunks`: Retirement threshold (`RenderDistanceChunks + 2`) creating an anti-thrashing hysteresis buffer.
- `CavernScale` / `CavernDensity`: Procedural void frequency multiplier modulating subterranean chamber size.
- `WaterSeaLevelY`: Horizon elevation for cavern water basins and magma pools.

### `VoxelChunkStreamer`: Zero Steady-State Allocation Ring Streaming
[`VoxelChunkStreamer`](../../src/Chimera.Core/Voxels/VoxelChunkStreamer.cs) manages radial chunk streaming rings around player coordinates $(cx, cz)$:
1. **Pre-Sorted Radial Offsets:** Relative $(dx, dy, dz)$ offsets within render radius are precomputed and sorted nearest-first once at instantiation.
2. **Zero-Allocation Center Transitions:** Updating the player center executes without any delegate closures, lambda allocations, or sorting overhead.
3. **Chunk Recycling Pools:**
   - [`VoxelWorld`](../../src/Chimera.Core/Voxels/VoxelWorld.cs) recycles retired 32 KB chunk instances into an internal `_chunkPool` Stack. Subsequent `GetOrCreateChunk` requests reuse pooled instances via `chunk.Reset(coord)`, achieving 0-byte steady-state GC allocations during continuous traversal.
   - [`VoxelWorldPresentation`](../../src/Chimera.Presentation.Godot/Scripts/Voxel/VoxelWorldPresentation.cs) recycles `VoxelChunkNode` mesh instances into an internal node queue, eliminating Godot scene-graph churn.


---

## 8. Procedural Surface Spawning & Voxel Primacy Invariants

### `SpawnPointResolver`: Safe Headroom Spawning (±500m)
[`SpawnPointResolver`](../../src/Chimera.Core/Voxels/SpawnPointResolver.cs) ensures player spawning adheres strictly to Minecraft/voxel standards:
- **Search Radius:** Probes candidate $(X, Z)$ coordinates within a $\pm 500\text{m}$ radius around the $(0, 0)$ origin derived deterministically from the 64-bit world seed.
- **Solid Footing:** Queries `GeologicalStratigraphyGenerator.GetSurfaceElevation(x, z)` to ensure ground voxel at surface $Y$ is solid rock or soil (never water, magma, or air).
- **Clear Open-Air Headroom:** Validates that $(X, Y + 1, Z)$ and $(X, Y + 2, Z)$ are open Air voxels so the player never spawns entombed or inside solid matter.

### `VoxelShelterBuilder`: Voxel Primacy & No-Mockup Invariant
[`VoxelShelterBuilder`](../../src/Chimera.Core/Voxels/VoxelShelterBuilder.cs) constructs buildings directly into `VoxelWorld`:
- **Discrete Voxel Architecture:** Structures (shelters, walls, roofs) are placed as authentic `Voxel` structs with genuine `MaterialId` (e.g. `RockLimestone` foundation, `RockGranite` perimeter walls, `WoodOak` roof beams).
- **No Primitive Mesh Mockups:** Prohibits cosmetic Godot `BoxMesh` props pretending to be physical architecture. All structures are mineable by pickaxes, have real mechanical yield tensors, and generate physical collisions via `AabbVoxelCollider`.

### `PlayerSessionPersistence`: Session Resume Guarantee
[`PlayerSessionPersistence`](../../src/Chimera.Presentation.Godot/Scripts/Game/PlayerSessionPersistence.cs) saves coordinates $(X, Y, Z)$, camera angles, and hotbar slots to `user://player_session_{seed}.json` on exit, restoring the player to the exact spot they left.

---

## 9. Fluid Kinematics, Submersion Hazards & Deep Cavern Streaming

### `FluidSubmersionState`: Physiological Respiratory & Thermal Hazard Simulation
[`FluidSubmersionState`](../../src/Chimera.Core/Physics/FluidSubmersionState.cs) tracks discrete 60Hz respiratory and thermal hazards for bodies interacting with fluid voxels:
- **Breath Capacity & Depletion:** Standard 15.0-second breath capacity (`MaxBreathSeconds`). When `HeadSubmerged` is active, breath depletes at 1.0 s/s.
- **Rapid Open-Air Recovery:** When resurfaced (head in air), breath recovers at 3.0 s/s ($3\times$ speed), requiring 5.0 seconds to fully replenish from empty.
- **Continuous Drowning Damage:** When breath reaches 0.0 seconds while submerged, accumulates drowning damage at 10.0 HP/s (`DrowningDamageAccumulator`).
- **Magma Thermal Burn Hazards:** Molten magma contact (`InMagma`) deals severe continuous thermal damage at 40.0 HP/s (`BurnDamageAccumulator`), escalating by 50% (60.0 HP/s) upon complete head submersion.
- **Zero Steady-State Allocations:** Implemented as an unmanaged blittable struct (`[StructLayout(LayoutKind.Sequential)]`), passed across the lock-free `DoubleBufferedSnapshot` to presentation with 0 byte GC impact. Verified by [`FluidKinematicsTests.cs`](../../src/Chimera.Tests/Physics/FluidKinematicsTests.cs).

### Deep Cavern Stratigraphy & Vertical Chunk Streaming Expansion
- **Vertical Chunk Streaming:** `VoxelChunkStreamer` and `MainWorld` expand vertical chunk bounds from `cy = -6` (elevation $-96\text{m}$) to `cy = 8` ($+143\text{m}$), fully streaming the complete subterranean stratigraphy:
  * **Cavern Layer 1 (Spore Forest):** World $Y = -9\text{m} \dots 11\text{m}$.
  * **Cavern Layer 2 (Sunken Sea):** World $Y = -39\text{m} \dots -14\text{m}$.
  * **Cavern Layer 3 (Adamantine Abyss):** World $Y = -68\text{m} \dots -44\text{m}$.
  * **The Magma Sea:** World $Y \le -69\text{m}$ down to $-96\text{m}$.
- **Tactile Presentation Bridge:** `FluidImmersionPresenter` and `MainWorld` display real-time animated breath bubbles (`🫧 Breath: [●●●●●○○○○○]`), flashing drowning alarms, magma warning banners, and subterranean stratum/depth HUD telemetry. Verified by `ContractsAndArchitectureTests`.
