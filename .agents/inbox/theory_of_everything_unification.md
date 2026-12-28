# Commander Inbox Brief: Project Chimera Theory of Everything Unification (`M2`)

**From:** 3 - SKILL UP & WATCHDOG (Meta, Wiki & Audit)  
**Target Chat:** 1 - COMMANDER (Mainline & Gameplay)  
**Blueprint Authority:** `docs/CHIMERA_THEORY_OF_EVERYTHING_BLUEPRINT.md`  
**Audit Gate:** `scripts/audit_theory_of_everything.ps1 -Strict` + `scripts/verify_all.ps1`  
**Lifecycle Rule:** **Self-Cleaning Inbox** — execute Phases 1–4 in `1 - COMMANDER`, verify all gates green in `TEST SEED 3249654f4f44954`, and **delete `.agents/inbox/theory_of_everything_unification.md` on completion**.

---

## Objective

Unify Chimera's fragmented physical PDEs, somatic/psychological baselines, and trophic/mycelial ecology into the **`M2` Theory of Everything** (`UnifiedCellState`, `UnifiedPotentialField`, `UnifiedSomaticState`, and Unified Trophic/Mycelial Flux) while preserving Law I (pure C# `Chimera.Core`, 0-byte steady-state GC, `ulong microTickIndex`, lock-free `DoubleBufferedSnapshot<T>`), Law III (backwards-compatible adapters + real presentation parity), and Law XIII (Sim-First Visual Goal).

---

## Phased Implementation Steps (`M2`)

### Phase 1: `UnifiedCellState` + `UnifiedPotentialField` (Physical PDE Consolidation — Clusters 1–3)
- **Goal:** Consolidate duplicate Thermal, Structural/Seismic/Acoustic, and Fluid/Erosion PDE grids into an unmanaged `UnifiedCellState` struct (`[StructLayout(LayoutKind.Sequential, Pack = 4)]` in `src/Chimera.Core/Simulation/UnifiedCellState.cs`) stepped by `UnifiedPotentialField` (`src/Chimera.Core/Simulation/UnifiedPotentialField.cs`), eliminating redundant cell buffers, direct `SetVoxel` bypasses, and cross-domain drift.
- **Verified Cluster 1–3 Files to Consolidate Behind Thin Adapter Facades:**
  - **Cluster 1 — Thermal & Steam PDEs:**
    - `src/Chimera.Core/Macro/Thermodynamics/DfThermodynamicsEngine.cs` (`:17-18, 40, 202` — Urist ↔ Kelvin bijection, deprecate `_cells` / `_newTemps`)
    - `src/Chimera.Core/Macro/Thermodynamics/GeothermalThermodynamicsEngine.cs` (`:30-31, 80, 234, 240, 254` — deprecate `_cells` / `_nextCells`)
    - `src/Chimera.Core/Macro/Thermodynamics/ThermalThermodynamicsEngine.cs` (`:37, 99-100, 107-108` — deprecate `_cells` / `_scratch`)
    - `src/Chimera.Core/Physics/CryogenicBrinePipeEngine.cs` (`:140, 275, 409, 855-885` — replace direct `voxelVolume.SetVoxel` bypasses with conservative `UnifiedPotentialField` flux)
    - `src/Chimera.Core/Physics/GeothermalSteamTurbineEngine.cs` (`:18-30, 76, 80, 98, 251-546, 608-622` — canonical Rankine turbine + exhaust heat routing into `UnifiedPotentialField`)
    - `src/Chimera.Core/Macro/Mechanisms/GeothermalSteamVentEngine.cs` (`:25-61, 69, 113` — deprecate duplicate `StepSteamKinetics`, delegate to `GeothermalSteamTurbineEngine` + `UnifiedPotentialField`)
  - **Cluster 2 — Structural, Seismic & Acoustic PDEs:**
    - `src/Chimera.Core/Macro/Geology/DfStructuralIntegrityScanner.cs` (`:49-63, 508, 521` — read/write `UnifiedCellState` stress, emit `CausalFluxKind.StructuralCaveIn`)
    - `src/Chimera.Core/Physics/TectonicSeismicGridEngine.cs` (`:190-196` — couple crustal `_cells` into `UnifiedPotentialField` 2D crustal projection + `CausalFluxKind.SeismicStrain`)
    - `src/Chimera.Core/Macro/Structural/StructuralCrackPropagationEngine.cs` (`:145, 235-236` — pure `Span<CrackLatticeNode>` kernel updating `UnifiedCellState.FractureDamage01`)
    - `src/Chimera.Core/Macro/Acoustics/MicroSeismicAcousticsEngine.cs` (`:113-117` — retain `_sensors`, deprecate separate `_gridA`/`_gridB`)
    - `src/Chimera.Core/Physics/DetonateStructuralJointEngine.cs` (`:155-162, 1785, 1854, 1983` — route blast/joint detachment via `UnifiedPotentialField` + `CausalFluxKind.KineticShockwave`)
  - **Cluster 3 — Fluid, Hydrology & Slurry Erosion PDEs:**
    - `src/Chimera.Core/Voxels/SubterraneanHydrologyCoupler.cs` (`:14-45` — canonical `DarcyFluxTensor` advection contract)
    - `src/Chimera.Core/Physics/Hydrology/DfPressurizedHydrologyEngine.cs` (`:26-32` — thin 0–7 adapter, deprecate `_cells`/`_scratch`)
    - `src/Chimera.Core/Macro/Hydrology/DfSubterraneanHydrologyEngine.cs` (`:17-23, 397` — thin silt/lateral adapter, deprecate `_cells`/`_scratch`)
    - `src/Chimera.Core/Physics/Hydrology/ContinuousHydrologyEngine.cs` (`:81-82, 283, 294, 342, 348` — thin continuous adapter, route `SetVoxel` through `UnifiedPotentialField`)
    - `src/Chimera.Core/Physics/Hydrology/FluvialHydrologyEngine.cs` (`:135-140` — retain `_waterwheels`, deprecate `_gridA`/`_gridB`)
    - `src/Chimera.Core/Macro/Hydrology/FluidSlurryErosionEngine.cs` (`:11-17, 24-40, 73` — promote Einstein-Roscoe / Stokes rheology into `UnifiedPotentialField`)
- **Execution Rules:**
  1. Implement `UnifiedCellState` and `UnifiedPotentialField` (`Span<T>` / pre-allocated `16×16×16` 3D chunk cells + 2D `(x, z)` crustal projection + sparse crop hash + room centroid graph, `0 B` steady-state GC).
  2. Enforce the discrete explicit-Euler CFL bound (`dt_max <= 0.5 * dx^2 / max(M)`, `dx^2 / (6 * max(M))` in 3D) and `AllostaticPriority` multi-rate flux accumulators (`AccumulatedThermalFluxJ`, `AccumulatedFluidFluxKg`, `AccumulatedStressImpulseNs`, `AccumulatedTrophicFluxKg`) so throttled `60/15/4/1Hz` regions conserve mass/energy identically across cadence transitions.
  3. Replace duplicate internal PDE steppers with **thin adapter facades** on the legacy classes so zero external signatures break.
  4. Wire `UnifiedPotentialField` into `src/Chimera.Presentation.Godot/Scripts/World/MainWorld.SimulationWorker.cs` (`StepGraduatedCoreSimsAllostatic`), publish telemetry via `WorldRenderSnapshot` (`src/Chimera.Core/Presentation/WorldRenderSnapshot.cs`) + `DoubleBufferedSnapshot<WorldRenderSnapshot>` (`src/Chimera.Core/Presentation/DoubleBufferedSnapshot.cs`), and consume in `MainWorld.Process.Hud.cs` / `MainWorld.Process.DebugOverlay.cs`.

### Phase 2: `UnifiedSomaticState` (Mood/Dopamine Baseline Resolution & Somatic Unification — Cluster 5)
- **Goal:** Resolve the verified **`0.32f` vs `0.55f`/`0.65f` mood baseline split** and unify all somatic, psychological, trauma, and pharmacokinetic state into an unmanaged `UnifiedSomaticState` struct (`[StructLayout(LayoutKind.Sequential, Pack = 4)]` in `src/Chimera.Core/Simulation/UnifiedSomaticState.cs`).
- **Verified Baseline Split & Constituent Systems (Cluster 5):**
  - `src/Chimera.Core/Micro/Psychology/MoodConstants.cs:14`: `public const float BaselineMood = 0.32f;`
  - `src/Chimera.Core/Micro/Psychology/ContinuousMoodModel.cs:172-191`: `CalculateTargetMood` defaults `baselineMood = MoodConstants.BaselineMood` (`:183`) and computes `baselineMood + (totalOffsetPoints / 100.0f)` (`:189`).
  - `src/Chimera.Core/Micro/Psychology/BrainBubbleClosedLoopEngine.cs:167-169, 251-252, 265`: initializes `DopamineLevel01 = 0.35f` (`:167`), `Mood01 = 0.65f` (`:169`), decays tonic dopamine toward `0.30f` (`:251-252`), and bypasses `ContinuousMoodModel.CalculateTargetMood` via `state.Mood01 = Math.Clamp(0.55f + rawMoodOffset / 100.0f, 0.0f, 1.0f);` (`:265`).
  - `src/Chimera.Core/Psychology/UnifiedMindBreakBridge.cs:77, 225-236`: defaults `UnifiedMindBridgeState.CreateDefault(float initialMood01 = 0.65f)` (`:77`) and syncs `BrainBubbleState.Mood01`.
  - `src/Chimera.Core/Simulation/BotMultiHorizonRingBuffer.cs:12, 93` (`BotSomaticSliders`, `BotMultiHorizonRingBuffer`)
  - `src/Chimera.Core/Simulation/SomaticLatentPolicy.cs:31-40` (`AllostaticLoadVector`)
  - `src/Chimera.Core/Micro/Psychology/SubterraneanPsychologyEngine.cs:34, 37` (`SpatialComfortProfile`)
  - `src/Chimera.Core/Micro/Psychology/TraumaAndCatharsisSystem.cs:28, 55, 166` (`ChronicTraumaRecord`)
  - `src/Chimera.Core/Psychology/AlchemicalPharmacokineticsEngine.cs:12, 141, 170` (`PawnAlchemicalState`)
- **Execution Rules:**
  1. Anchor `UnifiedSomaticState`, `BrainBubbleClosedLoopEngine`, and `UnifiedMindBreakBridge` on `MoodConstants.BaselineMood = 0.32f`, eliminating the `0.55f`/`0.65f` split while preserving satiation-gated dopamine and `AllostaticLoadVector` weights.
  2. Audit & migrate xUnit assertions impacted by `0.55f`/`0.65f -> 0.32f` (`src/Chimera.Tests/Micro/BrainBubbleClosedLoopTests.cs`, `src/Chimera.Tests/Logistics/WorkOrdersHvacEcologyMindTests.cs`, `src/Chimera.Tests/Simulation/AllostaticCoreBreakthroughTests.cs`, `src/Chimera.Tests/Micro/PsychologyStorytellerIntegrationTests.cs`).
  3. Update `MainWorld.Colonists.cs`, `MainWorld.MindBridge.cs`, and `ChimeraObservatoryEngine.cs` (`:595, 1028`) to read/project `UnifiedSomaticState` via `DoubleBufferedSnapshot<WorldRenderSnapshot>`.

### Phase 3: Unified Trophic / Mycelial Flux (Cluster 4)
- **Goal:** Couple ecological biomass, offscreen room dynamics, flora growth, and bio-electric mycelial signaling into a single mass-and-energy-conserving flux loop.
- **Verified Cluster 4 Files:**
  - `src/Chimera.Core/Ecology/FoodWeb/TrophicBiomassRegister.cs:11` (canonical unmanaged per-room register)
  - `src/Chimera.Core/Ecology/FoodWeb/FoodWebEcosystem.cs:12-13, 51` (deprecate string-keyed `Dictionary<string, TrophicBiomassNode>` & `List<PredationLink>`)
  - `src/Chimera.Core/Ecology/FoodWeb/AutonomousOffscreenEcosystem.cs:15, 30, 57-59, 104` (replace `Random rng` with deterministic `ulong microTickIndex` hashing; bind `MacroRoom.BiomassRegisters` to `UnifiedPotentialField` room-centroid fluxes)
  - `src/Chimera.Core/Macro/Flora/CavernFloraSimEngine.cs:15, 124, 144, 167, 194-212, 354` (index crops via sparse crop hash; couple moisture & harvest biomass to `UnifiedPotentialField`)
  - `src/Chimera.Core/Ecology/FungalMyceliumTelegraphEngine.cs:134-135, 144, 162, 288, 302, 602` (sample `UnifiedCellState.SubstrateMoisture01` & emit `CausalFluxKind.BioElectricSomatic`)
- **Execution Rules:**
  1. Route nutrient, moisture, and carbon/caloric transfers across `AutonomousOffscreenEcosystem`, `CavernFloraSimEngine`, `TrophicBiomassRegister`, `FoodWebEcosystem`, and `FungalMyceliumTelegraphEngine` through `UnifiedPotentialField` + `CausalFluxBus`.
  2. Keep `MainWorld.MyceliumTelegraph.cs` and `wiki/presentation/presentation_coverage_matrix.md` synchronized with live unified trophic/mycelial state in `TEST SEED 3249654f4f44954`.

### Phase 4: Falsifiable MimicNow "Claude Conjecture" xUnit Tests & Full Gate
- **Goal:** Prove `M2` invariants in `src/Chimera.Tests/Simulation/TheoryOfEverythingTests.cs` and pass all static + runtime gates.
- **Required xUnit Tests (`C1`, `C2`, `C3`):**
  1. **`C1` Conservation:** Verify thermal enthalpy, fluid/slurry mass, elastic/fracture energy, and trophic biomass conservation across coupled 1,000+ tick runs including `AllostaticPriority` multi-rate accumulators.
  2. **`C2` Lyapunov Stability:** Verify `UnifiedPotentialField` and `UnifiedSomaticState` Lyapunov functionals remain monotone non-increasing under unforced relaxation and bounded with zero `NaN`/`Infinity` under forced CFL-bounded perturbations across 1,000+ discrete 60Hz ticks.
  3. **`C3` Zero-Drift & 0B GC:** Verify `0.0f` mood baseline drift (`0.32f` unified), `TemperatureUrist` ↔ Kelvin bijection parity, and `GC.GetAllocatedBytesForCurrentThread() == 0` across 1,000+ steady-state ticks.
- **Verification Split & Final Cleanup Checklist:**
  1. Run `powershell -ExecutionPolicy Bypass -File scripts/audit_theory_of_everything.ps1 -Strict` (checks static Core wiring of `UnifiedPotentialField`, `UnifiedCellState`, `UnifiedSomaticState`, Cluster 1–5 consolidation, and presence of `C1`/`C2`/`C3` xUnit tests).
  2. Run `powershell -ExecutionPolicy Bypass -File scripts/verify_all.ps1` (executes `dotnet test Chimera.sln` runtime `C1`/`C2`/`C3` assertions, Godot headless boot in `TEST SEED 3249654f4f44954`, and all Watchdog gates).
  3. Update `wiki/` coverage matrices if new Core/Presentation types were added and run `scripts/audit_wiki_integrity.ps1`.
  4. **Delete `.agents/inbox/theory_of_everything_unification.md` on completion.**
