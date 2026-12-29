# Project Chimera — Theory of Everything Blueprint (`M2`)

> **Status:** Architecture Blueprint & Consolidation Contract (`docs/CHIMERA_THEORY_OF_EVERYTHING_BLUEPRINT.md`)  
> **Synthesized By:** `3 - SKILL UP & WATCHDOG` (grounded against [`docs/THEORY_OF_EVERYTHING_AUDIT.md`](THEORY_OF_EVERYTHING_AUDIT.md), [`scripts/audit_theory_of_everything.ps1`](../scripts/audit_theory_of_everything.ps1), and [`docs/ALLOSTATIC_META_BREAKTHROUGH_BLUEPRINT.md`](ALLOSTATIC_META_BREAKTHROUGH_BLUEPRINT.md))  
> **Target Implementer:** `1 - COMMANDER (Mainline & Gameplay)` (via `.agents/inbox/theory_of_everything_unification.md`)

---

## 1. Executive Summary & Architectural Gap

`M1` (`Unified Allostatic Chimera Core`, [`ALLOSTATIC_META_BREAKTHROUGH_BLUEPRINT.md`](ALLOSTATIC_META_BREAKTHROUGH_BLUEPRINT.md)) established the cross-pillar signaling ring (`src/Chimera.Core/Simulation/CausalFluxBus.cs:25-60`), Schmitt-trigger cadence scheduler (`src/Chimera.Core/Simulation/AllostaticPriority.cs:11-57`), and allostatic somatic policy (`src/Chimera.Core/Simulation/SomaticLatentPolicy.cs:15-56`). However, [`docs/THEORY_OF_EVERYTHING_AUDIT.md`](THEORY_OF_EVERYTHING_AUDIT.md) (`lines 1-93`) measures **5/5 conflicting subsystem clusters** and **0/3 unified foundation contracts** (`UnifiedPotentialField`, `UnifiedCellState`, `UnifiedSomaticState` all `MISSING`):

- **Cluster 1 (Thermal & Steam):** 3 incompatible thermal grids (`TemperatureUrist` vs `TemperatureKelvin`), direct `IVoxelVolume.SetVoxel` bypasses in `src/Chimera.Core/Physics/FrostLineBrineConduitEngine.cs:855-885`, and dual steam engines (`MagmaVentPressureWheelEngine.cs:251-555` vs `GeothermalSteamVentEngine.cs:25-61`).
- **Cluster 2 (Structural, Seismic & Acoustics):** 5 disconnected stress/wave/crack/acoustic/joint grids operating without a shared potential field.
- **Cluster 3 (Fluids & Erosion):** 4 separate 3D fluid grids plus an isolated static slurry solver (`src/Chimera.Core/Macro/Hydrology/FluidSlurryErosionEngine.cs:11-40`), ununified with `src/Chimera.Core/Voxels/SubterraneanHydrologyCoupler.cs:14-45`.
- **Cluster 4 (Ecology, FoodWeb & Flora):** 5 disjoint biomass, room-graph, voxel-crop, and mycelium stores (`FoodWebEcosystem.cs` allocates string-keyed `Dictionary<string, TrophicBiomassNode>`).
- **Cluster 5 (Psychology & Somatic):** Conflicting mood baselines (`MoodConstants.BaselineMood = 0.32f` at `src/Chimera.Core/Micro/Psychology/MoodConstants.cs:14` vs `0.55f + rawMoodOffset / 100.0f` and `Mood01 = 0.65f` in `src/Chimera.Core/Micro/Psychology/BrainBubbleClosedLoopEngine.cs:169, 251-252, 265`) and 4 uncoupled somatic/trauma/PK structs.

**`M2` (Chimera Theory of Everything)** resolves all 5 clusters by fusing **8 Latent Space breakthroughs** with **`M1` (`CausalFluxBus` + `AllostaticPriority` + `SomaticLatentPolicy`)** into one discrete-tick gradient-flow law.

---

## 2. Mapping Latent Space Breakthroughs to `M1` & the 5 Clusters

| Latent Space Breakthrough | Core Mechanism | `M1` Substrate Binding | Target Clusters Resolved |
| :--- | :--- | :--- | :--- |
| **Roll-JEPA** | Multi-horizon rolling latent prediction without full voxel/pixel reconstruction | `BotMultiHorizonRingBuffer` (`1s`/`1m`/`1h` surprise) + `AllostaticPriority` (`60/15/4/1Hz` Schmitt hysteresis) | Clusters 2, 3, 5 (anticipatory scheduling & somatic prediction error) |
| **SunyaWM** | Minimal zero-waste state-space transition on conserved physical quantities | Extends `M1` `0 B` GC ring discipline into a single unmanaged `UnifiedCellState` spatial substrate | Clusters 1, 2, 3 (collapses 12+ redundant 3D grids) |
| **Geometry of Action-Induced Change** | Onsager-symmetric mobility tensor $\mathcal{M}(\Phi)$ & tangent-space response to interventions | `CausalFluxBus` (`CausalFluxQuantum`, 32 B unmanaged ring) propagates thermal, fluid, seismic, kinetic, and somatic impulses | Clusters 1, 2, 3, 4 (replaces ad-hoc `SetVoxel` bypasses with conservative flux) |
| **Unity Ontology** | Single canonical unit & type ontology across all domains | Canonicalizes `CausalFluxKind` (`CausalFluxBus.cs:10-19`), `BotGoalId`, and `AllostaticLoadVector` (`SomaticLatentPolicy.cs:15-40`) | Clusters 1–5 (eliminates Urist/Kelvin, 4 fluid grids, 5 eco stores, `0.32f`/`0.55f` split) |
| **WorldRUA / The Harness** | Deterministic action-conditioned rollout operator $H_{\text{RUA}}(a_t)$ on discrete ticks | `AllostaticPriorityState.ShouldStepThisTick(ulong microTickIndex)` (`AllostaticPriority.cs:27-32`) + thin adapter facades | Clusters 1–5 (preserves legacy signatures & `DoubleBufferedSnapshot<T>`) |
| **MimicNow** | Dynamical trajectory-equivalence & contract parity verification | Validates adapter facades against legacy Cluster 1–5 callers & `src/Chimera.Core/Voxels/SubterraneanHydrologyCoupler.cs:14-45` | Clusters 1–5 (zero behavioral regression during consolidation) |
| **Claude Conjectures** | Falsifiable mathematical invariants (`C1`, `C2`, `C3`) enforced by deterministic tests | Builds on `M1` `0 B` GC & `MinHoldTicks = 30` stability gates in `src/Chimera.Tests/Simulation/TheoryOfEverythingTests.cs` | Whole-system gate (`scripts/audit_theory_of_everything.ps1 -Strict` + `dotnet test`) |
| **Agent-Venus** | Closed-loop allostatic agency minimizing internal & environmental surprise | `SomaticLatentPolicy` + `AllostaticLoadVector` (`Circadian`, `Metabolic`, `Fatigue`, `Nociceptive`, `Pharmacokinetic`, `Cognitive`) | Cluster 5 (binds `UnifiedSomaticState` to `CausalFluxBus` `BioElectricSomatic`) |

---

## 3. Three-Round Combinatorial Synthesis (`T1..T4 -> U1, U2 -> M2`)

```mermaid
flowchart TD
    subgraph R1["Round 1: Base TOE Pillars (T1..T4)"]
        T1["T1: Physical Potential Field\n(SunyaWM x Unity Ontology x Clusters 1-3)\nUnifiedCellState + UnifiedPotentialField"]
        T2["T2: Action-Induced Flux Geometry\n(Geometry of Action x WorldRUA x CausalFluxBus)\nConservative H_RUA(a_t) Impulse Operator"]
        T3["T3: Unified Somatic Manifold\n(Agent-Venus x Roll-JEPA x Cluster 5)\nUnifiedSomaticState (0.32/0.55 Resolved)"]
        T4["T4: Trophic & Mycelial Conservation\n(Unity Ontology x WorldRUA x Cluster 4)\nConserved Carbon/Moisture/Spore Flux"]
    end

    subgraph R2["Round 2: Cross-Domain Couplings (U1, U2)"]
        U1["U1: Conservative Multi-Physics & Trophic Flow\n(T1 x T2 x T4)\nOnsager Mobility M_phys(Phi) + AllostaticPriority"]
        U2["U2: Allostatic Somatic-World Coupling\n(T2 x T3)\nSensoryMembrane + BioElectricSomatic Surprise"]
    end

    subgraph R3["Round 3: Chimera Theory of Everything (M2)"]
        M2["M2: Unified Gradient-Flow Law\nDelta Phi = -M(Phi) * grad(mu(Phi)) + H_RUA(a_t)\nVerified by MimicNow + Claude Conjectures (C1, C2, C3)"]
    end

    T1 --> U1
    T2 --> U1
    T4 --> U1
    T2 --> U2
    T3 --> U2
    U1 --> M2
    U2 --> M2
```

### Round 1 — Base TOE Pillars (`T1..T4`)
- **`T1` Physical Potential Unification (`SunyaWM` × `Unity Ontology` × Clusters 1–3):** Introduces unmanaged `UnifiedCellState` (`src/Chimera.Core/Simulation/UnifiedCellState.cs`) and `UnifiedPotentialField` (`src/Chimera.Core/Simulation/UnifiedPotentialField.cs`) storing canonical Kelvin enthalpy, hydrostatic pressure head & slurry packing fraction, elastic/Griffith fracture stress, and acoustic impedance in contiguous `Span<T>` buffers (`0 B` GC).
- **`T2` Action-Induced Flux Geometry (`Geometry of Action-Induced Change` × `WorldRUA` × `M1 CausalFluxBus`):** Replaces uncoupled `SetVoxel` mutations with conservative flux exchange driven by `CausalFluxBus` (`CausalFluxBus.cs:25-60`) and `UnifiedPotentialField` divergence operators.
- **`T3` Unified Somatic Manifold (`Agent-Venus` × `Roll-JEPA` × Cluster 5):** Introduces unmanaged `UnifiedSomaticState` (`src/Chimera.Core/Simulation/UnifiedSomaticState.cs`) resolving the `MoodConstants.BaselineMood = 0.32f` (`MoodConstants.cs:14`) vs `BrainBubbleClosedLoopEngine` `0.55f`/`0.65f` split (`BrainBubbleClosedLoopEngine.cs:169, 251-252, 265`), unifying `BotSomaticSliders`, `SpatialComfortProfile`, `ChronicTraumaRecord`, `PawnAlchemicalState`, and `AllostaticLoadVector` (`SomaticLatentPolicy.cs:31-40`).
- **`T4` Trophic & Mycelial Conservation (`Unity Ontology` × `WorldRUA` × Cluster 4):** Binds `TrophicBiomassRegister`, `FoodWebEcosystem`, `AutonomousOffscreenEcosystem`, `CavernFloraSimEngine`, and `FungalSporeWhisperVineEngine` into conserved nutrient, moisture, and bio-electric fluxes coupled to `UnifiedPotentialField` and `CausalFluxBus`.

### Round 2 — Cross-Domain Couplings (`U1`, `U2`)
- **`U1` Conservative Multi-Physics & Trophic Flow (`T1 × T2 × T4`):** Thermal, fluid/slurry, structural/seismic/acoustic, and flora/mycelial domains exchange energy and mass through a single Onsager-symmetric mobility operator $\mathcal{M}_{\text{phys}}(\Phi)$ on `UnifiedPotentialField`, dynamically throttled across `60Hz`/`15Hz`/`4Hz`/`1Hz` tiers by `AllostaticPriority` (`AllostaticPriority.cs:41-57`).
- **`U2` Allostatic Somatic-World Coupling (`T2 × T3`):** Organisms (`UnifiedSomaticState`) act as localized homeostatic attractors coupled to the spatial field through `SensoryMembraneInput` and `CausalFluxKind.BioElectricSomatic`, adapting `SomaticLatentPolicy` via Roll-JEPA multi-horizon prediction error (`BotMultiHorizonRingBuffer`).

### Round 3 — Meta-Breakthrough `M2`: Chimera Theory of Everything Gradient-Flow Law

$$\Delta \Phi = -\mathcal{M}(\Phi)\,\nabla \mu(\Phi) + H_{\text{RUA}}(a_t)$$

- **$\Phi = (\Phi_{\text{cell}}, \Phi_{\text{eco}}, \Phi_{\text{soma}})$:** Unified discrete-tick (`ulong microTickIndex`) state vector over `UnifiedCellState`, conserved trophic registers, and `UnifiedSomaticState`.
- **$\mu(\Phi) = \frac{\delta \mathcal{F}}{\delta \Phi}$:** Generalized free-energy & allostatic discomfort potential gradient (combining thermal/pressure/stress potentials, trophic scarcity, and somatic homeostatic error).
- **$\mathcal{M}(\Phi) \succeq 0$:** Positive semi-definite Onsager mobility tensor (**Geometry of Action-Induced Change**) modulated by material permeability/conductance (`src/Chimera.Core/Voxels/SubterraneanHydrologyCoupler.cs:14-45`) and `AllostaticPriority` cadence divisors.
- **$H_{\text{RUA}}(a_t)$:** Deterministic **WorldRUA / The Harness** action-forcing operator encapsulating mining impacts, frost-line conduits, magma-vent pressure wheels, joint detonations, flora harvesting, and agent motor/behavioral acts via `CausalFluxBus`.

---

## 4. Target Files, Unmanaged Contracts, Indexing, CFL Stability & Presentation Plan

### 4.1 Exact Target File Map
| Artifact / Component | Exact Target File Path | Purpose |
| :--- | :--- | :--- |
| Spatial Cell Struct | `src/Chimera.Core/Simulation/UnifiedCellState.cs` | Blittable `[StructLayout(LayoutKind.Sequential, Pack = 4)]` multi-physics + trophic cell state |
| Unified Field Solver | `src/Chimera.Core/Simulation/UnifiedPotentialField.cs` | Contiguous solver, spatial/graph indices, CFL flux clamping, multi-rate accumulators, `StepTick` |
| Somatic Struct & Kernel | `src/Chimera.Core/Simulation/UnifiedSomaticState.cs` | Blittable `[StructLayout(LayoutKind.Sequential, Pack = 4)]` mood/dopamine/trauma/PK state |
| Trophic/Mycelial Flux | `src/Chimera.Core/Ecology/FoodWeb/TrophicBiomassRegister.cs` *(extended)* + `src/Chimera.Core/Simulation/UnifiedPotentialField.cs` | Contiguous room biomass conservation + sparse crop/mycelium nutrient flux |
| Render Snapshot Contract | `src/Chimera.Core/Presentation/WorldRenderSnapshot.cs` | Adds unmanaged `UnifiedFieldTelemetrySnapshot` (`DoubleBufferedSnapshot<WorldRenderSnapshot>`) |
| Godot Worker & HUD | `src/Chimera.Presentation.Godot/Scripts/World/MainWorld.SimulationWorker.cs`, `MainWorld.Process.Hud.cs`, `MainWorld.Process.DebugOverlay.cs`, `MainWorld.MindBridge.cs`, `MainWorld.Colonists.cs` | Steps `UnifiedPotentialField`, projects `UnifiedSomaticState` & field telemetry lock-free |
| Falsifiable xUnit Gate | `src/Chimera.Tests/Simulation/TheoryOfEverythingTests.cs` | `C1` conservation, `C2` Lyapunov stability, `C3` zero-drift + `0 B` GC assertions |

### 4.2 `[StructLayout(LayoutKind.Sequential, Pack = 4)]` Unmanaged Contract Definitions

```csharp
// src/Chimera.Core/Simulation/UnifiedCellState.cs
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct UnifiedCellState
{
    // Cluster 1: Thermal & Steam (canonical SI Kelvin + enthalpy)
    public float TemperatureKelvin;          // 4B (default 293.15f)
    public float ThermalEnthalpyJ;           // 4B conserved thermal energy
    public float SteamMassKg;                // 4B vapor phase mass

    // Cluster 3: Fluids, Darcy Head & Slurry Rheology
    public float WaterMassKg;                // 4B conserved liquid mass (maps 0..7 DF depth)
    public float HydrostaticHeadMeters;      // 4B fluid-column pressure head
    public float SlurryPackingFraction;      // 4B [0..0.55f] Einstein-Roscoe solid volume fraction
    public float SiltMassKg;                 // 4B suspended/deposited silt mass

    // Cluster 2: Structural, Seismic & Acoustics
    public float ElasticStressPa;            // 4B compressive/cantilever shear stress
    public float FractureDamage01;           // 4B [0..1] Griffith crack damage
    public float AcousticImpedance;          // 4B rayl-scaled impedance
    public float SeismicWaveAmplitude;       // 4B current local wave displacement
    public float SeismicWaveVelocity;        // 4B wave time derivative

    // Cluster 4: Trophic / Moisture / Mycelial Coupling
    public float SubstrateMoisture01;        // 4B [0..1] soil/crop moisture
    public float NutrientCarbonMassKg;       // 4B conserved local carbon/spore pool
    public float MycelialCharge01;           // 4B [0..1] bio-electric potential

    // Material Onsager Mobility Cache & Multi-Rate Flux Accumulators
    public float PermeabilityM2;             // 4B from SubterraneanHydrologyCoupler
    public float ThermalConductivityWmk;     // 4B material thermal diffusivity coefficient
    public float AccumulatedThermalFluxJ;    // 4B integrated boundary flux for throttled tiers
    public float AccumulatedFluidFluxKg;     // 4B integrated mass flux for throttled tiers
    public float AccumulatedStressImpulseNs; // 4B integrated structural/seismic impulse
    public float AccumulatedTrophicFluxKg;   // 4B integrated nutrient/spore flux
    public ushort MaterialIdRaw;             // 2B cached MaterialId
    public ushort Flags;                     // 2B active/solid/saturated bitmask
}

// src/Chimera.Core/Simulation/UnifiedSomaticState.cs
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct UnifiedSomaticState
{
    // Canonical Baseline (MoodConstants.BaselineMood = 0.32f) & Drives
    public float Mood01;                         // 4B authoritative mood [0..1], default 0.32f
    public float TargetMood01;                   // 4B continuous target mood [0..1]
    public float DopamineLevel01;                // 4B tonic/phasic reward [0..1], tonic setpoint 0.30f
    public float LastDopamineDelta;              // 4B
    public float Hunger01;                       // 4B
    public float Fatigue01;                      // 4B
    public float Fear01;                         // 4B
    public float EmpathyDistress01;              // 4B
    public float Pain01;                         // 4B
    public float Discomfort01;                   // 4B
    public float CuriosityDrive01;               // 4B
    public float RitualNeed01;                   // 4B

    // Constituent Unmanaged Manifolds
    public BotSomaticSliders Sliders;            // 20B (Flow, Safety, Novelty, Energy, Openness)
    public AllostaticLoadVector AllostaticLoad;  // 24B (Circadian..Cognitive)
    public float SpatialComfortOffset;           // 4B from SpatialComfortProfile
    public float PoissonBreakHazardRate;         // 4B from SpatialComfortProfile
    public float ChronicTraumaPenalty;           // 4B asymptotic penalty from ChronicTraumaRecord
    public float PharmacokineticLoad;            // 4B from PawnAlchemicalState
    public float PharmacokineticMoveMultiplier;  // 4B motor scale from PawnAlchemicalState
    public AllostaticPriorityState Priority;     // 20B (60/15/4/1Hz cadence state)
    public TriadicInnerSenateState InnerSenate;  // unmanaged TriadicInnerSenate state
    public BrainWantKind DominantWant;           // 1B
    public byte SpeciesRaw;                      // 1B SubterraneanSpeciesKind
    public ushort Flags;                         // 2B
}

// src/Chimera.Core/Simulation/UnifiedPotentialField.cs
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct UnifiedPotentialField
{
    // Unmanaged header/snapshot layout of the field solver (0B GC telemetry & CFL state).
    // Paired with UnifiedPotentialFieldSolver (pre-allocated arrays below) so steady-state
    // ticks perform zero heap allocations while exposing a blittable snapshot header.
    public ulong MicroTickIndex;
    public int ActiveChunkCount;
    public int CrustalWidthX;
    public int CrustalDepthZ;
    public int ActiveCropCount;
    public int ActiveRoomCount;
    public float TotalThermalEnthalpyJ;
    public float TotalFluidAndSiltMassKg;
    public float TotalTrophicBiomassKg;
    public float TotalLyapunovEnergy;
    public float MaxEffectiveMobility;
    public float AppliedCflSubstepDt;
    public int CflSubstepsThisTick;
}
```
> **Implementation Note:** Because C# forbids managed array references (`UnifiedCellState[]`) inside `unmanaged` structs, `src/Chimera.Core/Simulation/UnifiedPotentialField.cs` declares the `[StructLayout(LayoutKind.Sequential, Pack = 4)]` `UnifiedPotentialField` header/telemetry struct (or `UnifiedPotentialFieldHeader` nested inside `sealed class UnifiedPotentialField`) alongside pre-allocated contiguous arrays inside the solver instance so `WorldRenderSnapshot` can embed the blittable summary directly at `0 B` GC.

### 4.3 Spatial & Graph Indexing Strategy (`0 B` Steady-State GC)
1. **3D Chunk Cells (`16×16×16`):** Active `VoxelWorld` chunks map via an open-addressed integer chunk-slot hash (`_chunkKeys` / `_chunkSlots`, `int[]`) into contiguous 4,096-cell blocks (`_cells`, `_scratchCells` of `UnifiedCellState`, `cellIdx = (slot << 12) | ((y & 15) << 8) | ((z & 15) << 4) | (x & 15)`).
2. **2D Crustal Projection:** A contiguous `(x, z)` array (`CrustalProjectionCell[] _crustal2D`, `idx = z * CrustalWidthX + x`) couples `EarthPulseLoomEngine` crustal strain/rupture and `FluvialHydrologyEngine` surface runoff to the underlying 3D chunk columns.
3. **Sparse Crop Hash:** An open-addressed fixed-capacity slot array (`SparseCropSlot[] _cropSlots`, keyed by packed 64-bit `(x, y, z)` voxel coordinate hash) tracks `CavernFloraSimEngine` `PlumpHelmetCrop` and `FungalSporeWhisperVineEngine` relay nodes without `Dictionary<string, ...>` or per-tick allocations.
4. **Room Centroid Graph:** Contiguous `RoomCentroidNode[] _rooms` and `RoomFluxEdge[] _roomEdges` indexed by `int roomId` (`AutonomousOffscreenEcosystem` `MacroRoom` + `TrophicBiomassRegister`), eliminating `FoodWebEcosystem`'s string-keyed `Dictionary<string, TrophicBiomassNode>` and `List<PredationLink>`.

### 4.4 Discrete Explicit-Euler CFL Stability & Multi-Rate Flux Accumulators
- **Explicit-Euler CFL Stability Bound:** For discrete stencil spacing $\Delta x = 1.0\text{ m}$ and effective diffusivity/mobility $M = \max(\mathcal{M}(\Phi))$, the explicit-Euler stability limit is:
  $$\Delta t_{\max} \le \frac{0.5\,\Delta x^2}{\max(M)} \quad\text{(1D edge flux)}, \qquad \Delta t_{\max,3\text{D}} \le \frac{\Delta x^2}{2d\,\max(M)} \;\; (d=3)$$
  At `FixedMicroDeltaTime = 1.0f / 60.0f`, `UnifiedPotentialField` computes `substeps = clamp(ceil(dt / dt_max), 1, MaxSubsteps)` and clamps per-face conductance so effective Courant/Fourier number stays $\le 0.5 / d$, guaranteeing monotone Lyapunov dissipation (`C2`) with zero `NaN`/`Infinity` overshoot.
- **Multi-Rate Flux Accumulators (`AllostaticPriority`):** Regions/rooms throttled by `AllostaticPriority` (`60Hz` divisor `1`, `15Hz` divisor `4`, `4Hz` divisor `15`, `1Hz` divisor `60`, `MinHoldTicks = 30`) do **not** drop boundary transfers during skipped ticks. Incoming fluxes and `CausalFluxBus` impulses integrate into `AccumulatedThermalFluxJ`, `AccumulatedFluidFluxKg`, `AccumulatedStressImpulseNs`, and `AccumulatedTrophicFluxKg`, and flush conservatively when `AllostaticPriorityState.ShouldStepThisTick(microTickIndex)` fires (`dt_eff = RateDivisor * FixedMicroDeltaTime`), preserving `C1` exact conservation across tier transitions.

### 4.5 `MainWorld*.cs` & `DoubleBufferedSnapshot<T>` Presentation Plan
- **`WorldRenderSnapshot` (`src/Chimera.Core/Presentation/WorldRenderSnapshot.cs`):** Embed `UnifiedPotentialField` telemetry summary (total enthalpy, fluid/silt mass, peak seismic strain, trophic biomass, mean colony `Mood01` / allostatic load) inside the ping-pong `WorldRenderSnapshot` frames (`_workerSnapshotA`/`_workerSnapshotB`) published via `DoubleBufferedSnapshot<WorldRenderSnapshot>` (`src/Chimera.Core/Presentation/DoubleBufferedSnapshot.cs`).
- **Simulation Worker (`src/Chimera.Presentation.Godot/Scripts/World/MainWorld.SimulationWorker.cs`):** Step `UnifiedPotentialField` inside `StepGraduatedCoreSimsAllostatic(microTick)` alongside `EmitWorkerCausalFlux` / `EvaluateAllostaticWorkerCadence`, feeding legacy presenter buffers (`MainWorld.FrostLineBrineConduits.cs`, `MainWorld.MagmaVentPressureWheels.cs`, `MainWorld.EarthPulseLoom.cs`, `MainWorld.SporeWhisperVine.cs`, `MainWorld.Colonists.cs`, `MainWorld.MindBridge.cs`) from the unified state.
- **Godot Main Thread (`MainWorld.Process.Hud.cs`, `MainWorld.Process.DebugOverlay.cs`, `MainWorld.Process.Atmosphere.cs`):** Read `DoubleBufferedSnapshot<WorldRenderSnapshot>.Current` lock-free to drive F3 telemetry, HUD mood/allostatic indicators, and terrain/atmosphere shader uniforms while keeping every `MainWorld*.cs` file below the 1,500-line ceiling (`docs/MAINWORLD_FILE_MAP.md`).

### 4.6 xUnit Test-Impact Migration (`0.55f`/`0.65f -> 0.32f`)
Unifying `MoodConstants.BaselineMood = 0.32f` (`MoodConstants.cs:14`) across `BrainBubbleClosedLoopEngine` (`:169` `0.65f`, `:265` `0.55f`) and `UnifiedMindBreakBridge` (`UnifiedMindBreakBridge.cs:77` `initialMood01 = 0.65f`) impacts the following Core/Test sites:
- `src/Chimera.Core/Micro/Psychology/BrainBubbleClosedLoopEngine.cs:169, 265`: Migrate `CreateDefault` `Mood01` and `StepTick` baseline from `0.65f`/`0.55f` to `MoodConstants.BaselineMood` (`0.32f`) plus `ContinuousMoodModel.CalculateTargetMood(...)` offsets.
- `src/Chimera.Core/Psychology/UnifiedMindBreakBridge.cs:77`: Default `initialMood01 = MoodConstants.BaselineMood` (`0.32f`).
- `src/Chimera.Tests/Micro/BrainBubbleClosedLoopTests.cs:18, 78`: Exercises `BrainBubbleState.CreateDefault` & `StepTick` (currently asserts `Hunger01`, `WantEat01`, `DopamineLevel01`, and `0L` GC; add explicit baseline parity assertion at `0.32f`).
- `src/Chimera.Tests/Logistics/WorkOrdersClimateEcologyMindTests.cs:328-430`: Explicitly sets `brainBubble.Mood01 = 0.80f`, `initialMood01: 0.75f`, and `externalMood01 = 0.70f` for Strange Mood testing (remains valid; keep explicit high-mood setup for Strange Mood trigger while verifying default constructor convergence at `0.32f`).
- `src/Chimera.Tests/Simulation/AllostaticCoreBreakthroughTests.cs:293, 498` & `src/Chimera.Tests/Micro/PsychologyStorytellerIntegrationTests.cs:123, 149`: Audit `CreateDefault` consumers and distinguish explicit storyteller test inputs (`0.65f`) from resting baseline (`0.32f`).

---

## 5. Verified Consolidation Targets Across All 5 Clusters

All file paths and line numbers below are verified against [`docs/THEORY_OF_EVERYTHING_AUDIT.md`](THEORY_OF_EVERYTHING_AUDIT.md) (`lines 18-78`) and direct source inspection.

### Cluster 1 — Thermal & Steam (`THEORY_OF_EVERYTHING_AUDIT.md:18-28`)
| Symbol & Verified Location | Role Under `M2` | Consolidation Action |
| :--- | :--- | :--- |
| `src/Chimera.Core/Macro/Thermodynamics/DfThermodynamicsEngine.cs:17-18, 40, 202` | **Thin Adapter Facade** | Preserve public API; map canonical Kelvin enthalpy ↔ legacy `TemperatureUrist = 10080.0f` (`:40`) & exchange divisor `1.8f` (`:202`); **deprecate** private `_cells` (`DfThermalCell[]`) & `_newTemps`. |
| `src/Chimera.Core/Macro/Thermodynamics/GeothermalThermodynamicsEngine.cs:30-31, 80, 234, 240, 254` | **Thin Adapter Facade** | Delegate Kelvin thermal state, magma quenching, and steam flash to `UnifiedPotentialField`; **deprecate** duplicate `_cells` / `_nextCells` (`VoxelThermalState[]`). |
| `src/Chimera.Core/Macro/Thermodynamics/ThermalThermodynamicsEngine.cs:37, 99-100, 107-108` | **Thin Adapter Facade** | Route Kelvin (`RoomTempKelvin = 293.15f` at `:37`) & ice hoop stress (`:99-100`) through `UnifiedPotentialField`; **deprecate** private `_cells` / `_scratch`. |
| `src/Chimera.Core/Physics/FrostLineBrineConduitEngine.cs:140, 275, 409, 855-885` | **Pipe Network + Flux Facade** | Keep `CausalFluxBus` attachment (`:140, 275, 409`); replace direct `voxelVolume.SetVoxel(...)` bypasses (`:855, 865, 881, 885`) with conservative `UnifiedPotentialField` enthalpy extraction + phase-change commits. |
| `src/Chimera.Core/Physics/MagmaVentPressureWheelEngine.cs:18-30, 76, 80, 98, 251-555, 606-622` | **Canonical Steam Engine** | Retain `MagmaVentPressureWheelUnit` Rankine-cycle `Tick(...)` (`:251-555`) & `CausalFluxBus` wiring (`:80, 98`); route `InjectExhaustHeat` (`:606-622`) into `UnifiedPotentialField`. |
| `src/Chimera.Core/Macro/Mechanisms/GeothermalSteamVentEngine.cs:25-61, 69, 113` | **Deprecated Duplicate** | **Deprecate** standalone `StepSteamKinetics(...)` & `GeothermalSteamVentState`; delegate vent nozzle thermodynamics as a thin emitter facade over `MagmaVentPressureWheelEngine` + `UnifiedPotentialField`. |

### Cluster 2 — Structural, Seismic & Acoustics (`THEORY_OF_EVERYTHING_AUDIT.md:31-39`)
| Symbol & Verified Location | Role Under `M2` | Consolidation Action |
| :--- | :--- | :--- |
| `src/Chimera.Core/Macro/Geology/StonewrightIntegrityCheck.cs:49-63, 508, 521` | **Thin Adapter Facade** | Retain BFS support/cave-in signature & `StructuralScanBuffers`; read/write stress in `UnifiedCellState` and emit `CausalFluxKind.StructuralCaveIn` impulses instead of uncoupled `world.SetVoxel` (`:508, 521`). |
| `src/Chimera.Core/Physics/EarthPulseLoomEngine.cs:190-196` | **Macro Crustal Facade** | Couple `_cells` (`CrustalStressCell[]`) boundary strain and rupture waves (`:190-196`) into `UnifiedPotentialField` 2D crustal projection + `CausalFluxKind.SeismicStrain`. |
| `src/Chimera.Core/Macro/Structural/StructuralCrackPropagationEngine.cs:145, 235-236` | **Stateless Fracture Kernel** | Keep `SimulateCrackLattice` & `PropagateMiningImpactCracks` as pure `Span<CrackLatticeNode>` kernels reading/updating `UnifiedCellState.FractureDamage01`. |
| `src/Chimera.Core/Macro/Acoustics/MicroSeismicAcousticsEngine.cs:113-117` | **Sensor Facade / Deprecate Grid** | Retain `RunicResonatorSensor[]` (`_sensors`); **deprecate** separate 3D `_gridA` / `_gridB` (`AcousticVoxelState[]`) in favor of `UnifiedCellState.AcousticImpedance`. |
| `src/Chimera.Core/Physics/DetonateStructuralJointEngine.cs:155-162, 1785, 1854, 1983` | **Joint Graph Facade** | Keep discrete `_bodies` / `_joints` / `_debris` solver; route blast load & wood/joint detachment through `UnifiedPotentialField` + `CausalFluxKind.KineticShockwave` rather than direct `world.SetVoxel(..., Voxel.Air)` (`:1785, 1854, 1983`). |

### Cluster 3 — Fluids & Erosion (`THEORY_OF_EVERYTHING_AUDIT.md:43-50`)
| Symbol & Verified Location | Role Under `M2` | Consolidation Action |
| :--- | :--- | :--- |
| `src/Chimera.Core/Voxels/SubterraneanHydrologyCoupler.cs:14-45` | **Canonical Darcy Flux Tensor** | Use `DarcyFluxTensor` (`FluxVelocityMps`, `HydrostaticPressurePa`, `PermeabilityM2`, `DynamicViscosityPaS`) as the core advection contract inside `UnifiedPotentialField`. |
| `src/Chimera.Core/Physics/Hydrology/DfPressurizedHydrologyEngine.cs:26-32` | **Thin 0–7 Fluid Adapter** | Map discrete `0–7` pressurized water depth/capillary state onto `UnifiedCellState`; **deprecate** duplicate `_cells` / `_scratch` (`DfPressurizedFluidCell[]`). |
| `src/Chimera.Core/Macro/Hydrology/DfSubterraneanHydrologyEngine.cs:17-23, 397` | **Thin Silt/Lateral Adapter** | **Deprecate** second DF `_cells` / `_scratch` (`DfHydrologyCell[]`); route mud silt sync (`:397`) through `UnifiedPotentialField` deposition operator. |
| `src/Chimera.Core/Physics/Hydrology/ContinuousHydrologyEngine.cs:81-82, 283, 294, 342, 348` | **Thin Continuous Adapter** | **Deprecate** third fluid grid (`_cells` / `_scratch`); replace direct `SetVoxel` mutations (`:283, 294, 342, 348`) with `UnifiedPotentialField` phase/erosion flux. |
| `src/Chimera.Core/Physics/Hydrology/FluvialHydrologyEngine.cs:135-140` | **Waterwheel Facade / Deprecate Grid** | Retain `MechanicalWaterwheel[]` (`_waterwheels`) torque interface; **deprecate** fourth 3D fluid grid `_gridA` / `_gridB` (`FluvialVoxelState[]`). |
| `src/Chimera.Core/Macro/Hydrology/FluidSlurryErosionEngine.cs:11-17, 24-40, 76-78` | **Rheology Operator Promotion** | Promote Einstein-Roscoe / Stokes slurry viscosity (`MaximumPackingFraction = 0.55f`) into `UnifiedPotentialField`; **deprecate** standalone uncoupled `SlurryCellState` solver. |

### Cluster 4 — Ecology, FoodWeb & Flora (`THEORY_OF_EVERYTHING_AUDIT.md:54-61`)
| Symbol & Verified Location | Role Under `M2` | Consolidation Action |
| :--- | :--- | :--- |
| `src/Chimera.Core/Ecology/FoodWeb/TrophicBiomassRegister.cs:11` | **Canonical Biomass Struct** | Keep unmanaged `TrophicBiomassRegister` struct as the conserved mass/energy register per room centroid. |
| `src/Chimera.Core/Ecology/FoodWeb/FoodWebEcosystem.cs:12-13, 51` | **Thin Adapter Facade** | **Deprecate** string-keyed `Dictionary<string, TrophicBiomassNode>` & `List<PredationLink>` hot-path allocation; delegate trophic transfers to contiguous `TrophicBiomassRegister` spans. |
| `src/Chimera.Core/Ecology/FoodWeb/AutonomousOffscreenEcosystem.cs:15, 30, 57-59, 104` | **Deterministic Macro Facade** | Replace `StepMacroTick(..., Random rng)` (`System.Random`) with deterministic `ulong microTickIndex` hashing; bind `MacroRoom.BiomassRegisters` to `UnifiedPotentialField` room-centroid fluxes. |
| `src/Chimera.Core/Macro/Flora/CavernFloraSimEngine.cs:15, 124, 144, 167, 194-212, 354` | **Thin Flora Facade** | Couple `_crops` (`PlumpHelmetCrop[]`) via the sparse crop hash, moisture uptake, and spore harvest to `UnifiedPotentialField` + `TrophicBiomassRegister` instead of isolated `SetVoxel` mutations. |
| `src/Chimera.Core/Ecology/FungalSporeWhisperVineEngine.cs:134-135, 144, 162, 288, 302, 602` | **Canonical Bio-Electric Relay** | Retain `ContiguousBuffer<MyceliumRelayNode>` & `CausalFluxBus` attachment (`:144, 162, 288`); switch `SampleLocalSubstrateMoisture` (`:602`) from direct `IVoxelVolume` polling to `UnifiedCellState`. |

### Cluster 5 — Psychology & Somatic (`THEORY_OF_EVERYTHING_AUDIT.md:65-78`)
| Symbol & Verified Location | Role Under `M2` | Consolidation Action |
| :--- | :--- | :--- |
| `src/Chimera.Core/Micro/Psychology/MoodConstants.cs:14` & `src/Chimera.Core/Micro/Psychology/ContinuousMoodModel.cs:172-191` | **Canonical Baseline Anchor** | Align `MoodConstants.BaselineMood = 0.32f` (`MoodConstants.cs:14`) and `CalculateTargetMood` (`ContinuousMoodModel.cs:172-191`) to the authoritative `UnifiedSomaticState` homeostatic setpoint. |
| `src/Chimera.Core/Micro/Psychology/BrainBubbleClosedLoopEngine.cs:167-169, 251-252, 265` | **Remove Split / Project `UnifiedSomaticState`** | Remove divergent `Mood01 = 0.65f` (`:169`), `0.30f` tonic dopamine (`:252`), and `0.55f + rawMoodOffset / 100.0f` (`:265`) bypass; read/write `Mood01` & `DopamineLevel01` via `UnifiedSomaticState` (`0.32f` baseline). |
| `src/Chimera.Core/Simulation/BotMultiHorizonRingBuffer.cs:12, 93` & `src/Chimera.Core/Simulation/SomaticLatentPolicy.cs:31-40` | **Unified Somatic Bindings** | Bind `BotSomaticSliders` (`[-1, +1]`), `BotMultiHorizonRingBuffer` surprise flags, and `AllostaticLoadVector` (`SomaticLatentPolicy.cs:31-40`) directly into `UnifiedSomaticState`. |
| `src/Chimera.Core/Micro/Psychology/SubterraneanPsychologyEngine.cs:34, 38` | **Thin Spatial Contributor** | Convert `SpatialComfortProfile` (`ContinuousMoodOffset`, `PoissonBreakHazardRate`) into a pure input contributor to `UnifiedSomaticState`. |
| `src/Chimera.Core/Micro/Psychology/TraumaAndCatharsisSystem.cs:28, 55, 166` | **Thin Trauma Contributor** | Bind `ChronicTraumaRecord` asymptotic trauma load into `UnifiedSomaticState.ChronicTraumaPenalty`. |
| `src/Chimera.Core/Psychology/AlchemicalPharmacokineticsEngine.cs:12, 141, 170` | **Thin PK Contributor** | Feed `PawnAlchemicalState` (`withdrawalMoodPenalty` & motor multipliers) directly into `UnifiedSomaticState.PharmacokineticLoad` (`0 B` GC). |
| `src/Chimera.Core/Psychology/UnifiedMindBreakBridge.cs:77, 225-236` | **Bridge Alignment** | Default `UnifiedMindBridgeState.CreateDefault` from `0.65f` to `MoodConstants.BaselineMood` (`0.32f`). |

---

## 6. Falsifiable Claude Conjectures (`C1`, `C2`, `C3`) & Verification Split

Verification is strictly split between static auditing and runtime xUnit execution:
- **`scripts/audit_theory_of_everything.ps1 -Strict`** verifies **static wiring** (`UnifiedPotentialField`, `UnifiedCellState`, `UnifiedSomaticState` declared and wired in `src/Chimera.Core/`, zero unresolved Cluster 1–5 conflicts) plus the **presence of `C1`/`C2`/`C3` xUnit tests** in `src/Chimera.Tests/`.
- **`dotnet test Chimera.sln`** executes the actual deterministic runtime assertions for `C1` conservation, `C2` Lyapunov stability, and `C3` zero-drift + `0 B` steady-state GC.

1. **`C1` — Mass-Energy & Trophic Conservation:**  
   Across any closed control volume in `UnifiedPotentialField` (thermal enthalpy, fluid volume + slurry/silt mass, elastic/fracture energy, and trophic biomass across `TrophicBiomassRegister`, including throttled `AllostaticPriority` accumulators), total conserved stock $Q_{\text{total}}(t)$ satisfies:
   $$\left| Q_{\text{total}}(t_0 + N) - Q_{\text{total}}(t_0) - \sum_{k=0}^{N-1} \Phi_{\text{boundary}, k} \right| \le \epsilon_{\text{tol}} \quad \forall N \ge 1{,}000 \text{ ticks}$$
   *(Zero silent creation or destruction across adapter boundaries, `FrostLineBrineConduitEngine`, or flora/mycelial transfers.)*

2. **`C2` — Lyapunov Stability & Monotone Dissipation:**  
   For the composite Lyapunov functional $V(\Phi) = \mathcal{F}_{\text{field}}(\Phi_{\text{cell}}) + \mathcal{L}_{\text{soma}}(\Phi_{\text{soma}})$ under CFL-bounded explicit steps ($\Delta t \le 0.5\,\Delta x^2 / \max(M)$):
   - Under unforced relaxation ($H_{\text{RUA}}(a_t) = 0$), $\Delta V = V(\Phi_{t+1}) - V(\Phi_t) \le 0$ across $N \ge 1{,}000$ discrete 60Hz ticks.
   - Under bounded perturbations ($H_{\text{RUA}}(a_t)$ bounded + `AllostaticPriority` cadence switching), $\sup_t V(\Phi_t) < \infty$, with strictly zero `NaN`, `Infinity`, or unbounded oscillatory divergence.

3. **`C3` — Zero-Drift Adapter Equivalence & 0B Steady-State GC:**  
   - **Zero Baseline Drift:** `ContinuousMoodModel` (`MoodConstants.BaselineMood = 0.32f`), `BrainBubbleClosedLoopEngine`, and `UnifiedMindBreakBridge` converge to identical steady-state baselines (`0.0f` split), and `DfThermodynamicsEngine` (`TemperatureUrist`) maintains an exact invertible bijection with `UnifiedCellState` Kelvin enthalpy (`MimicNow` parity).
   - **Zero-Allocation Hot Loop:** Stepping `UnifiedPotentialField`, `UnifiedSomaticState`, `CausalFluxBus`, `AllostaticPriority`, and unified trophic/mycelial flux for `1,000+` ticks produces `GC.GetAllocatedBytesForCurrentThread() == 0` in `dotnet test Chimera.sln`.
