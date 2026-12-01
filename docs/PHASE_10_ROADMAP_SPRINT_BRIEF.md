# 🗺️ PROJECT CHIMERA: PHASE 10 ROADMAP SPRINT BRIEF
## Smooth Dual Contouring Geometry, Multi-Biome Cavern World Generation & Advanced Colonist Logistics

> **Target Horizon:** Phase 10 Mainline Convergence  
> **Author:** `3 - SKILL UP & WATCHDOG (Meta, Wiki & Audit)`  
> **Review Authority:** `1 - COMMANDER (Mainline & Gameplay)`  
> **Compliance Standard:** Law I (Pure C# Core, 60Hz Discrete Ticks, 0-Byte Steady-State GC Allocation), Law IV (Voxel Primacy), Law V (Zero Hardcoding), Law XI (DF Simulation Depth)

---

## Executive Summary

Phase 10 elevates Project Chimera from discrete cubic voxel terrain and isolated staging mechanics into a **seamless, high-fidelity living subterranean world**. It unifies three core engineering pillars:
1. **Pillar I — Dual Contouring Smooth Geometry Engine**: Replaces stair-stepped cubic voxels with Hermite-driven, feature-preserving Dual Contouring, delivering natural organic cavern slopes while retaining razor-sharp cliff facets and crystalline cleavage planes.
2. **Pillar II — Multi-Biome Cavern World Generation**: Procedurally drives infinite subterranean caverns using continuous multi-frequency 3D Simplex noise tensors, generating authentic depth-stratified ecological biomes (Upper Silt, Abyssal Fungi, Hydrothermal Vents, Adamantine Geodes).
3. **Pillar III — Advanced Colonist Logistics & Needs (DF Standard)**: Implements continuous somatic need tensors and lock-free physical hauling logistics, eradicating brittle state-machine AI in favor of continuous utility gradient descent.

---

## Pillar I: Dual Contouring Smooth Geometry Engine

### 1.1 Architectural Rationale & Industry Baseline
Traditional Marching Cubes produces faceted, spongy approximations that cannot reproduce sharp corners or crystalline geometry. PROJECT CHIMERA adopts **Dual Contouring** (Ju et al., 2002) hybridized with **Greedy Quad Reduction** and **Continuous Laplacian Smoothing**:
- Evaluates Hermite data (exact surface intersection points and surface normal vectors) across active dual cells.
- Solves for the optimal interior vertex position per cell via Quadric Error Function (QEF) minimization:
  $$\min_{\mathbf{x}} \sum_{i} \left( \mathbf{n}_i \cdot (\mathbf{x} - \mathbf{p}_i) \right)^2$$
- Smooths organic soil and shale surfaces via adaptive Laplacian displacement while locking high-curvature mineral boundaries (hardness slider > 0.85).

```
   [Marching Cubes]                  [Standard Voxel]                [Chimera Dual Contouring]
      /----------\                     +---+---+---+                  /------------------------\
     /            \                    |   |   |   |                 /     Sharp Adamantine     \
    /   Spongy     \                   +---+---+---+                |       Facet Preserved      |
   /  Curvature     \                  |   |   |   |                \      Organic Cavern Floor   \
  /   Only           \                 +---+---+---+                 \________________________/
```

### 1.2 Mathematical Formulation & Data Structures

#### 1.2.1 Unmanaged Hermite Cell Representation
```csharp
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public readonly struct HermiteIntersection
{
    public readonly System.Numerics.Vector3 Point;   // Exact world-space surface cross (12 bytes)
    public readonly System.Numerics.Vector3 Normal;  // Normal gradient from continuous density (12 bytes)
    public readonly MaterialId Material;             // Authoritative substrate material (2 bytes)
    public readonly ushort HardnessSlider;           // Feature preservation threshold (2 bytes)
}
```

#### 1.2.2 Fast Particle-Based QEF Solver (0-Byte GC Alloc)
To maintain strict 60Hz tick budgets (<1.5ms per meshed chunk), Chimera bypasses heavy iterative SVD decomposition on the heap. Instead, an unmanaged, stack-allocated Particle Descent QEF solver evaluates candidate intersections inside the unit cell:
```csharp
public static Vector3 SolveCellVertex(ReadOnlySpan<HermiteIntersection> crosses, Vector3 cellCenter, float stepSize = 0.05f)
{
    // Compute Mass Point (initial centroid seed)
    Vector3 massPoint = Vector3.Zero;
    for (int i = 0; i < crosses.Length; i++)
        massPoint += crosses[i].Point;
    massPoint /= crosses.Length;

    Vector3 current = massPoint;
    for (int iter = 0; iter < 8; iter++)
    {
        Vector3 force = Vector3.Zero;
        for (int i = 0; i < crosses.Length; i++)
        {
            Vector3 diff = current - crosses[i].Point;
            float projection = Vector3.Dot(crosses[i].Normal, diff);
            force -= crosses[i].Normal * projection;
        }
        current += force * stepSize;
    }
    // Clamp to cell bounding volume to prevent inverted manifolds
    return Vector3.Clamp(current, cellCenter - new Vector3(0.5f), cellCenter + new Vector3(0.5f));
}
```

### 1.3 Seam-Free Chunk Boundary Invariant
- **Shared Boundary Hermite Data**: Bordering voxels along chunk planes ($X = 0, 16$ or $Z = 0, 16$) query neighbor chunk boundary margins.
- **Zero Seam Tearing**: Vertices on shared edges resolve identical QEF seeds through deterministic seed hashing ($Hash(x, y, z, seed)$).
- **Presentation Integration**: Enforces strict Godot CW front-facing winding, solid backface culling (`cull_back`), and DF cutaway cap darkening on Z-slice (`u_slice_y`).

---

## Pillar II: Multi-Biome Cavern World Generation

### 2.1 Depth Stratification & Continuous Noise Tensors
Subterranean world generation is formulated as a continuous multi-dimensional field tensor:
$$\mathbf{T}_{\text{world}}(\mathbf{x}) = \Big\langle \rho_{\text{density}}(\mathbf{x}), \; T_{\text{temperature}}(\mathbf{x}), \; H_{\text{humidity}}(\mathbf{x}), \; V_{\text{volcanic}}(\mathbf{x}) \Big\rangle$$
Where every point $\mathbf{x} = (x, y, z)$ in the infinite world maps deterministically to physical geology without discrete coordinate branch ladders.

```
Elevation (Y)
+250m  ┌─────────────────────────────────────────────────────────────┐
       │ Surface Biomes (Forests, Meadows, Stony Shore, Glaciers)   │
  0m   ├─────────────────────────────────────────────────────────────┤
       │ Upper Silt Caverns: Alluvial loam, root ceilings, fungus    │
-150m  ├─────────────────────────────────────────────────────────────┤
       │ Abyssal Fungal Forests: Spore drifts, phosphorescent moss   │
-400m  ├─────────────────────────────────────────────────────────────┤
       │ Crystalline Geodes & Adamantine Seams: Quartz, cleavage      │
-800m  ├─────────────────────────────────────────────────────────────┤
       │ Hydrothermal Magma Sinks: Superheated steam, basalt, magma  │
       └─────────────────────────────────────────────────────────────┘
```

### 2.2 Deep Cavern Biome Taxonomy

| Biome Identifier | Depth Band | Dominant Substrates | Hydrodynamic & Thermal Conditions | Unique Emergent Hazards |
|---|---|---|---|---|
| **Upper Silt Caverns** | $0\text{m} \text{ to } -150\text{m}$ | `SoilLoam`, `Limestone`, `Silt` | High capillary moisture, ceiling water drips | Cantilever overhang shear collapse, mud avalanches |
| **Abyssal Fungi Forest** | $-150\text{m} \text{ to } -400\text{m}$ | `Basalt`, `Peat`, `MyceliumTurf` | Humid, constant $14^\circ\text{C}$, pressurized aquifer seepage | Spore cloud toxicity, asphyxiating spore clouds |
| **Crystalline Geodes** | $-400\text{m} \text{ to } -800\text{m}$ | `Granite`, `Quartz`, `Adamantine` | Arid, resonant acoustic echo, high structural integrity | Brittle quartz projectile shrapnel upon impact |
| **Hydrothermal Magma Sinks** | $-800\text{m} \text{ to } -1200\text{m}$ | `Basalt`, `Obsidian`, `MagmaFluid` | Hyperthermic $>1200^\circ\text{C}$, superheated steam vents | Violent steam quenching explosions, instant vaporization |

### 2.3 Continuous Biome Blending (Zero Hard Boundaries)
Biomes do not hard-switch with `if (depth < -150)`. Instead, every chunk samples biome affinity weights $W_k(\mathbf{x}) \in [0, 1]$ computed via normalized Gaussian kernels:
$$W_k(\mathbf{x}) = \frac{\exp\left(-\frac{\|\mathbf{T}(\mathbf{x}) - \mathbf{C}_k\|^2}{2\sigma_k^2}\right)}{\sum_{j} \exp\left(-\frac{\|\mathbf{T}(\mathbf{x}) - \mathbf{C}_j\|^2}{2\sigma_j^2}\right)}$$
Substrate selection, vegetation density, and ambient audio reverbs emerge smoothly from this continuous interpolation vector.

---

## Pillar III: Advanced Colonist Logistics & Needs (DF Standard)

### 3.1 Somatic Need Tensors & Continuous Utility Action Selection
Dwarves and colonists do not use brittle hierarchical finite state machines (HFSM) or bloated behavior tree nodes. Every colonist maintains an unmanaged 32-byte somatic tensor:

```csharp
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct ColonistSomaticTensor
{
    public float Hunger;          // [0, 1]: 0 = Sated, 1 = Starving
    public float Thirst;          // [0, 1]: 0 = Quenched, 1 = Dehydrated
    public float Fatigue;         // [0, 1]: 0 = Energized, 1 = Exhausted
    public float CognitiveStress; // [0, 1]: 0 = Joyous, 1 = Tantrum / Meltdown
    public float CraftAffiliation;// [0, 1]: Yearning for smithing / sculpting
    public float SocialBonding;   // [0, 1]: Desire for tavern storytelling
    public ushort CurrentJobId;   // Active reservation ID
    public ushort ReservedBinId;  // Reserved stockpile slot
}
```

#### Utility Action Gradient Descent
At every decision epoch (every 60 ticks / 1 second), the colonist evaluates the continuous utility gradient:
$$U_{\text{action}} = \sum_{k} w_k \cdot (S_k)^2 - \lambda \cdot D_{\text{travel}}(\mathbf{x}_{\text{target}})$$
- **Urgency Squaring**: As somatic needs approach 1.0 (starvation/dehydration), the square $(S_k)^2$ rapidly outcompetes routine hauling or mining tasks.
- **Physical Effort Friction**: $\lambda \cdot D_{\text{travel}}$ penalizes distant stockpiles, naturally prioritizing local rations and nearby beds.

### 3.2 Physical Hauling Network & Mass Conservation
- **No Teleporting Inventory**: Colonists physically pick up items, storing them in unmanaged carried payload buffers (`HaulPayloadRecord`).
- **Kinematic Mass Burden**: Carried mass reduces movement speed continuously via `SliderId.LocomotionMass`:
  $$v_{\text{walk}} = v_{\text{base}} \cdot \frac{m_{\text{body}}}{m_{\text{body}} + m_{\text{carried}}}$$
- **Tool Assisted Hauling**: Wheelbarrows and minecarts decouple mass burden using wheel friction coefficients ($\mu_{\text{roll}} \approx 0.05$ vs $\mu_{\text{drag}} \approx 0.60$).
- **Lock-Free Stockpile Reservation**: Stockpile slots are indexed via atomic bitmasks (`ulong StockpileOccupancyMask`), preventing two colonists from claiming the same ration or ore chunk.

---

## Technical Verification Gates & Acceptance Criteria

| Vector | Metric / Verification Gate | Target Budget | Verification Tool |
|---|---|---|---|
| **$V_1$ (Physics & Sim)** | Discrete 60Hz tick determinism; pure C# Core (`System.Numerics` only) | Zero Godot refs in Core | `ContractsAndArchitectureTests.cs` |
| **$V_2$ (Allocations)** | Steady-state GC heap allocation delta per tick | $0\text{ bytes GC}$ | `chimera-benchmark-guard` / xUnit |
| **$V_3$ (Meshing Budget)** | 3D Dual Contouring mesh generation per $16^3$ chunk | $< 1.50\text{ ms}$ | `Chimera.SpatialProfiler` |
| **$V_4$ (Visual Integrity)**| CW front-facing winding, `cull_back`, solid top cap on Z-slice | Zero see-through terrain | Headless SubViewport Capture |
| **$V_5$ (Logistics Scale)** | 256 concurrent colonists evaluated for somatic utility | $< 0.40\text{ ms}$ per frame | SIMD Benchmark Harness |
| **$V_6$ (Test Coverage)** | Mainline test suite pass rate across all projects | 100% Pass (0 Failed) | `dotnet test Chimera.sln` |

---

## Action Plan & Phased Implementation Relays (TEST SEED `3249654f4f44954` Exclusive)

> **Single-Test-Seed Sovereignty (Incident #067):** All Design Labs are permanently eradicated. Every Phase 10 verification milestone runs directly inside the authentic **TEST SEED (`3249654f4f44954`)** world via `TESTS/Launch_TestGame_Seed_3249654f4f44954.bat`, `MainWorld.cs` `/test <id>` waypoints, and pure C# Core/SimBot unit tests.

### Sprint Relay 1: Dual Contouring Verification (TEST SEED `3249654f4f44954`)
- [ ] Verify watertight 17×17×17 chunk-boundary seam bridging and `ParticleQefSolver` feature preservation ($H > 0.85$) directly inside `MainWorld.cs` on TEST SEED `3249654f4f44954`.
- [ ] Verify continuous Laplacian smoothing and FBM terrain shading with zero 1m checkerboard artifacts.

### Sprint Relay 2: Multi-Biome Cavern WorldGen (TEST SEED `3249654f4f44954`)
- [ ] Implement 3D Simplex noise tensor pipeline for depth-zonated cavern topology in `Chimera.Core`.
- [ ] Author continuous Gaussian biome blending weights ($W_k$) and register `/test caverns` waypoint in `MainWorld.cs` on TEST SEED `3249654f4f44954`.
- [ ] Verify hydrodynamic equilibrium: subterranean rivers carving downward into bottomless sinks.

### Sprint Relay 3: Dwarf Fortress Colonist Logistics & Autonomous SimBots (TEST SEED `3249654f4f44954`)
- [ ] Implement unmanaged 32-byte `ColonistSomaticTensor` and continuous utility evaluation in `Chimera.Core`.
- [ ] Wire `SimBotPotentialNavigator` + `LatentBotHarness` + `tools/Chimera.SimRunner/` to traverse and stress-test TEST SEED `3249654f4f44954` terrain at 1,000+ ticks/sec with 0-byte GC allocation.
- [ ] Register `/test logistics` waypoint in `MainWorld.cs` verifying 256 concurrent simulated colonists under 0-byte GC steady-state budget.

### Sprint Relay 4: Mainline Verification & Commander Archive
- [ ] Execute `scripts/verify_seed_3249654f4f44954.ps1` (non-incremental build, 180-tick Godot headless boot on Seed `3249654f4f44954`, 1,000-tick chaos fuzzer & 0-byte GC benchmarks).
- [ ] Synchronize Living Wiki (`wiki/`) and update `docs/STUDIO_RADAR.json`.
- [ ] Commit cleanly with path-scoped atomic staging.
