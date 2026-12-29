# Project Chimera — Allostatic Meta-Breakthrough Blueprint (`M1`)

> **Status:** Architecture Blueprint & Acceptance Contract (`docs/ALLOSTATIC_META_BREAKTHROUGH_BLUEPRINT.md`)  
> **Synthesized By:** `3 - SKILL UP & WATCHDOG` (grounded against `scripts/audit_allostatic_synergy.ps1` & `docs/ALLOSTATIC_PERF_AND_SYNERGY_AUDIT.md`)  
> **Target Implementer:** `1 - COMMANDER (Mainline & Gameplay)` (via `.agents/inbox/allostatic_chimera_core_breakthrough.md`)

---

## 1. Executive Summary: 3-Round Recursive Combinatorial Synthesis

Project Chimera's verified codebase baseline spans **627 Core type files** (`625` Godot-reachable + `2` tool/runner-only, `0` Core-orphaned, `0` Staging-only per `docs/UNFINISHED_WORK_TRACKER.md`) and **75 / 75** passing requirements (`45` cachedSkipped, `0` gaps per `docs/requirements/REQUIREMENTS_STATUS.json`). That rapid growth surfaced three structural bottlenecks measured deterministically by `scripts/audit_allostatic_synergy.ps1`:

1. **Siloed & Direct-Pair Multi-Physics (`3/6` Siloed, `3/6` Direct-Pair-Only, `0/6` Bus-Wired, `0` `CausalFluxBus` hits):** `FrostLineBrineConduit`, `FungalSporeWhisperVine`, and `AbyssalSoundingHorn` run in complete isolation, while `EarthPulseLoom`, `SingingQuartzResonator`, and `MagmaVentPressureWheel` rely on brittle 1-to-1 engine references rather than a shared spatial-temporal flux medium.
2. **Open-Loop Bot Reflection (`DEAD_END`):** `BotMultiHorizonRingBuffer` emits `BotReflectionTrigger` records into `_botReflectionTriggers`, which telemetry logs to JSON without feeding back into Core policy or goal selection.
3. **Unconditional 60Hz Worker Sprawl & Per-Tick Allocations (`OPEN`):** `MainWorld.SimulationWorker.cs` executes `41` `Step*` calls in lines `798-844` (beginning with `StepDynamicEcology` at `798`, preceded by `_diluvianHazardEngine?.SyncFromHazardCycle` at `797`, followed by `StepSingingQuartzResonators` at `845`, hydraulic/environment projection at `846-849`, and snapshot projection steps at `850-869`), invokes unbudgeted `VoxelWorld.RemeshDirty` (`726`), allocates heap memory via `new WorldRenderSnapshot(...)` (`871`) and `.ToArray()` (`878-879`), and collapses lines `751-888` under a single `WorkerSection.EvolutionAndPublish` profiler bucket (`MainWorld.FrameProfiler.cs:308`, marked at `MainWorld.SimulationWorker.cs:888` after `MarkWorkerSection(WorkerSection.Remesh, wt)` at `750`).

Applying a **3-round recursive combinatorial synthesis** yields **`M1: Unified Allostatic Chimera Core`**:

```mermaid
flowchart TD
    subgraph R1["Round 1: Base Breakthroughs (B1..B4)"]
        B1["B1: CausalFluxBus\n(0B-GC Cross-Pillar Spatial Flux Ring)"]
        B2["B2: Closed-Loop Somatic Reflection\n(BotReflectionTrigger -> SomaticLatentPolicy)"]
        B3["B3: Multi-Rate Worker & 0B-GC Snapshots\n(60/15/4/1Hz + Budgeted Remesh + Zero ToArray)"]
        B4["B4: Circadian & Somatic Unification\n(WorldDaylightCycle + PK + Somatic Tensors)"]
    end

    subgraph R2["Round 2: Combinatorial Couplings (C1, C2)"]
        C1["C1: Somatic Predictive Homeostasis\n(B2 x B4)"]
        C2["C2: Causal-Flux-Guided Frame Budgeter\n(B1 x B3)"]
    end

    subgraph R3["Round 3: Meta-Breakthrough (M1)"]
        M1["M1: Unified Allostatic Chimera Core\n(C1 x C2)\nEnergy & Compute Scaled by Prediction Error"]
    end

    B2 --> C1
    B4 --> C1
    B1 --> C2
    B3 --> C2
    C1 --> M1
    C2 --> M1
```

---

## 2. Round 1 — Base Breakthroughs (`B1..B4`) & Verified `file:line` Targets

### B1. Cross-Pillar `CausalFluxBus` (Eliminating Multi-Physics Silos)
- **Measured Baseline (`docs/ALLOSTATIC_PERF_AND_SYNERGY_AUDIT.md:42-52`):**
  - **SILOED (`0` cross-impulses):**
    - `src/Chimera.Core/Physics/FrostLineBrineConduitEngine.cs` ↔ `src/Chimera.Presentation.Godot/Scripts/World/MainWorld.FrostLineBrineConduits.cs`
    - `src/Chimera.Core/Ecology/FungalSporeWhisperVineEngine.cs` ↔ `src/Chimera.Presentation.Godot/Scripts/World/MainWorld.SporeWhisperVine.cs`
    - `src/Chimera.Core/Navigation/AbyssalSoundingHornCartographyEngine.cs` ↔ `src/Chimera.Presentation.Godot/Scripts/World/MainWorld.AbyssalSoundingHorn.cs`
  - **DIRECT_PAIR_ONLY (`0` `CausalFluxBus` hits):**
    - `EarthPulseLoomEngine.cs:608` couples directly to `DfStructuralIntegrityScanner.ScanAndExecuteCaveIns` (`MainWorld.EarthPulseLoom.cs:145`).
    - `SingingQuartzResonatorEngine.cs:394,652,684,697` and `MainWorld.SingingQuartzResonators.cs:72,118` couple directly to `EarthPulseLoomEngine`.
    - `MagmaVentPressureWheelEngine.cs:248,549` couples directly to `DfThermodynamicsEngine` via `InjectExhaustHeat` (`MainWorld.MagmaVentPressureWheels.cs:103`).
- **B1 Contract & Struct Layout (`src/Chimera.Core/Simulation/CausalFluxBus.cs`):**
  - Unmanaged flux categories (`public enum CausalFluxKind : byte`): `None = 0`, `Thermal = 1`, `HydrologyPressure = 2`, `StructuralCaveIn = 3`, `KineticShockwave = 4`, `SeismicStrain = 5`, `BioElectricSomatic = 6`.
  - Fixed 32-byte unmanaged quantum struct (`[StructLayout(LayoutKind.Sequential, Pack = 4)] public struct CausalFluxQuantum`):
    - `public Vector3 WorldPosition;` (12 B)
    - `public float Magnitude;` (4 B)
    - `public float RadiusMeters;` (4 B)
    - `public ulong EmittedTick;` (8 B)
    - `public CausalFluxKind Kind;` (1 B)
    - `public byte SourcePillarId;` (1 B)
    - `public ushort Reserved;` (2 B)
  - Fixed-capacity ring (`public const int Capacity = 256;`, pre-allocated `CausalFluxQuantum[Capacity]` or `[InlineArray(Capacity)]`, `0 B` steady-state GC):
    - `Emit(in CausalFluxQuantum quantum)`: O(1) ring write at `_head = (_head + 1) & (Capacity - 1)`.
    - `Sample(Vector3 queryPos, CausalFluxKind kindFilter, ulong currentTick, float halfLifeTicks = 120.0f)`: bounded ring scan with spatial falloff and deterministic exponential tick decay `MathF.Exp(-(currentTick - q.EmittedTick) / halfLifeTicks)`.
  - Each of the 6 multi-physics systems must **both** emit/enqueue and sample/consume via `CausalFluxBus` (enforced by `scripts/audit_allostatic_synergy.ps1` anti-gaming check).

### B2. Closed-Loop Somatic Reflection (`BotReflectionTrigger` → `SomaticLatentPolicy`)
- **Measured Baseline (`docs/ALLOSTATIC_PERF_AND_SYNERGY_AUDIT.md:21-40`):**
  - `BotMultiHorizonRingBuffer.RecordTick` (`src/Chimera.Core/Simulation/BotMultiHorizonRingBuffer.cs:119-174`) computes `FlagStagnation1m` (`L154`), `FlagDiscomfortSpike1m` (`L158`), and `FlagDegradation1h` (`L162`), outputting `BotReflectionTrigger` (`L64-78`).
  - `BotHorizonSnapshot` (`L46-60`) currently stores raw `public byte ActiveGoalId;` (`L58`), populated inline at `ChimeraObservatoryEngine.cs:1020` as `(byte)(_botSleepingInBed[i] ? 0 : 1)`.
  - `ChimeraObservatoryEngine` allocates `_botReflectionTriggers` (`src/Chimera.Core/Simulation/ChimeraObservatoryEngine.cs:166`), clears it (`L392`), and overwrites it via `_botHorizons[i].RecordTick(in hSnap, out _botReflectionTriggers[i])` (`L1022`), exposing `TryGetBotHorizons` (`L1057-1076`).
  - Only `src/Chimera.Presentation.Godot/Scripts/World/SimBotPersistentMemorySidecar.cs:78,129` reads `LastReflectionTrigger` (`TelemetryOnly`); **0** non-telemetry simulation/AI consumers act on it (`DEAD_END`).
- **B2 Contract (`BotMultiHorizonRingBuffer.cs` + `SomaticLatentPolicy.cs`):**
  - Add **`public const byte FlagDiscomfortSpike1s = 8;`** and **`public float DeltaDiscomfort1s;`** to `BotReflectionTrigger` (`BotMultiHorizonRingBuffer.cs:64-78`, keeping `Pack = 4` unmanaged layout), triggered in `RecordTick` when `snap.TickIndex >= 60UL && _secCount >= 60 && (snap.Discomfort - sec1Ago.Discomfort) > 0.25f` (`0 B` GC).
  - Replace the magic `0/1` integer at `ChimeraObservatoryEngine.cs:1020` with a typed **`public enum BotGoalId : byte`** (`IdleSleep = 0, ForageOrPatrol = 1, SeekFood = 2, FleeHazard = 3, SocializeOrTeach = 4, InvestigateFlux = 5`) stored in `BotHorizonSnapshot.ActiveGoalId` (`byte` ABI preserved).
  - Add `SomaticLatentPolicy` in `src/Chimera.Core/Simulation/` and wire `_botReflectionTriggers[slot]` consumption inside `ChimeraObservatorySubsystems.StepBotSubsystemLoops` (`src/Chimera.Core/Simulation/ChimeraObservatorySubsystems.cs:594`, alongside `_botPolicies[slot]` at `L726,741`) so prediction-error spikes immediately adapt goal weights, policy exploration bias, and `CausalFluxBus` `BioElectricSomatic` alarms.

### B3. Multi-Rate Worker Scheduler, Budgeted Remesh & Zero-Allocation Snapshots
- **Measured Baseline (`docs/ALLOSTATIC_PERF_AND_SYNERGY_AUDIT.md:14-19`):**
  - `src/Chimera.Presentation.Godot/Scripts/World/MainWorld.SimulationWorker.cs:726`: unbudgeted `_voxelWorld.RemeshDirty(_mesher, dirtyMeshes, _fogOfWar, _streamer, ChunkMeshDataPool.Shared)` (`src/Chimera.Core/Voxels/VoxelWorld.cs:1318`).
  - `MainWorld.SimulationWorker.cs:798-844`: `41` unconditional 60Hz `Step*` subsystem calls (beginning with `StepDynamicEcology` at `798`, preceded by `_diluvianHazardEngine?.SyncFromHazardCycle` at `797`, followed by `StepSingingQuartzResonators` at `845`), hydraulic crush force / environment projection (`846-849`), and sky/colonist/siege/marine snapshot steps (`850-869`).
  - `MainWorld.SimulationWorker.cs:871,878-879`: per-tick heap allocations via `new WorldRenderSnapshot(...)` (`L871`, `WorldRenderSnapshot.cs:138-193`), `_workerSeveredLimbsScratch.ToArray()` (`L878`), and `activeCaveIns.ToArray()` (`L879`).
  - `MainWorld.SimulationWorker.cs:751-888` & `MainWorld.FrameProfiler.cs:288-311`: lines `751-888` are collapsed into a single `WorkerSection.EvolutionAndPublish` timing bucket (`L308`), marked at `MainWorld.SimulationWorker.cs:888` after `MarkWorkerSection(WorkerSection.Remesh, wt)` (`L750`).
- **B3 Contract:**
  - Eliminate `.ToArray()` at `MainWorld.SimulationWorker.cs:878-879` and per-tick `new WorldRenderSnapshot(...)` heap allocation at `L871` via pre-allocated double-buffered snapshot containers/arrays matching `skyBuf` / `colBuf` / `siegeBuf` (`L853-866`).
  - Add a per-tick `maxChunks` / `budget` parameter to `VoxelWorld.RemeshDirty` (`VoxelWorld.cs:1318`, `MainWorld.SimulationWorker.cs:726`), preserving `_needsRemesh = true` when `DeferredDirtyCount > 0`.
  - Partition `MainWorld.SimulationWorker.cs:797-844` across phase-staggered `60Hz`, `15Hz` (`RateDivisor = 4`), `4Hz` (`RateDivisor = 15`), and `1Hz` (`RateDivisor = 60`) tiers driven by `AllostaticPriority`.
  - Split `WorkerSection.EvolutionAndPublish` (`MainWorld.FrameProfiler.cs:308`) into granular buckets: `EvolutionAndPawns`, `GraduatedCoreSims`, `PhaseEAndProving`, `WorldDimensionsAndRelays`, and `SnapshotCopyAndPublish`.

### B4. Circadian, Pharmacokinetic & Somatic Drive Unification
- **Follow-On Status:** **Design & Target Inventory Complete — Follow-On Implementation Pending in Commander `M1` Phase 1/2.** All 6 constituent Core engines are already live and independently verified; unifying them through a dimensionless `[0..1]` `AllostaticLoadVector` adapter is scheduled as a follow-on step paired with `C1` (`B2 × B4`).
- **Verified Live Targets:**
  - `src/Chimera.Core/Ecology/WorldDaylightCycle.cs:12-37` & `src/Chimera.Core/WorldGen/CavernBiomes/CavernAtmosphereBlender.cs:55-125` (`EvaluateDayNight`, `CelestialDayNightState`) feed `MainWorld.Process.Atmosphere.cs:34,166,212` (`SyncDeterministicDayNight`), `UnifiedEcologyRealizationBridge.cs:83-94` (`CurrentDaylight01`), and `MainWorld.SimulationWorker.cs:854-868`.
  - `src/Chimera.Core/Micro/Psychology/BrainBubbleClosedLoopEngine.cs:25-315` (`SensoryMembraneInput` at `L25`, `BrainBubbleState` at `L112`, `BrainBubbleClosedLoopEngine.StepTick` at `L198-276`, `SelectDominantWant` at `L296-315`) enforces sensory-membrane-only coupling into `ContinuousMoodModel` and `TriadicInnerSenateState`.
  - `src/Chimera.Core/Logistics/ColonistLogisticsEngine.cs:33-60` (`ColonistSomaticTensor` unmanaged 32B struct at `L33-58`) and `src/Chimera.Core/Psychology/AlchemicalPharmacokineticsEngine.cs:12-129` (`PawnAlchemicalState`, `Step`) track somatic strain, tolerance, and withdrawal.
  - `src/Chimera.Core/Possession/BiologicalImperativeTraceEngine.cs:262-289` (`TryGetLatestTraceForEntity` and `TryGetTraceById`, with trace structs at `L55-136`) exports causal roots across the one-way `GoalToJustification` boundary.

---

## 3. Round 2 — Combinatorial Couplings (`C1`, `C2`)

### C1. Somatic Predictive Homeostasis (`B2 × B4`)
- **Coupling:** Connects `B2` (`BotMultiHorizonRingBuffer` `1s`/`1m`/`1h` surprise & `BotReflectionTrigger` incl. `FlagDiscomfortSpike1s`) with `B4` (`WorldDaylightCycle`, `BrainBubbleClosedLoopEngine`, `AlchemicalPharmacokineticsEngine`, `ColonistSomaticTensor`).
- **Mechanism:**
  - Agents maintain an expected homeostatic trajectory across `1s`, `1m`, and `1h` horizons (`BotMultiHorizonRingBuffer.cs:82-197`).
  - Whenever circadian transition (`WorldDaylightCycle`), substance withdrawal (`AlchemicalPharmacokineticsEngine.cs:12-129`), or sensory threat (`BrainBubbleClosedLoopEngine.cs:25-315`) creates sustained prediction error (`BotReflectionTrigger.IsTriggered`), `SomaticLatentPolicy` shifts `BotSomaticSliders` (`BotMultiHorizonRingBuffer.cs:12`) and updates `_botPolicies[slot]` (`ChimeraObservatoryEngine.cs:169`) in-place with `0 B` allocation.
  - All causal decisions remain traceable via `BiologicalImperativeTraceEngine` (`BiologicalImperativeTraceEngine.cs:262-289`) without any prose or LLM state inside `Chimera.Core`.

### C2. Causal-Flux-Guided Frame Budgeter & Hysteresis Rule (`B1 × B3`)
- **Coupling:** Connects `B1` (`CausalFluxBus`) with `B3` (`MainWorld.SimulationWorker.cs` multi-rate scheduler + budgeted `VoxelWorld.RemeshDirty`) through a pure C# evaluator **`AllostaticPriority`** (`src/Chimera.Core/Simulation/`).
- **Continuous Priority & `RateDivisor` Schmitt-Trigger Hysteresis:**
  - `AllostaticPriority` maps `CausalFluxBus` local flux density, Hero/SimBot proximity, and active multi-horizon prediction error into a smooth scalar $P \in [0.0, 1.0]$.
  - To prevent oscillatory cadence thrashing between `60Hz` (`RateDivisor = 1`), `15Hz` (`RateDivisor = 4`), `4Hz` (`RateDivisor = 15`), and `1Hz` (`RateDivisor = 60`), enforce **Schmitt-trigger hysteresis with `MinHoldTicks = 30` (0.5s)**:
    - **Immediate upward promotion:** $P \ge 0.70 \rightarrow \text{60Hz}$ (`RateDivisor = 1`), $P \ge 0.45 \rightarrow \text{15Hz}$ (`RateDivisor = 4`), $P \ge 0.20 \rightarrow \text{4Hz}$ (`RateDivisor = 15`), else `1Hz` (`RateDivisor = 60`).
    - **Gated downward demotion (`TicksSinceLastPromotion >= 30` AND $\Delta_{\text{band}} = 0.12$):** only demote out of `60Hz` when $P < 0.58$, out of `15Hz` when $P < 0.33$, and out of `4Hz` when $P < 0.08$.

---

## 4. Round 3 — Meta-Breakthrough `M1`: Unified Allostatic Chimera Core (`C1 ⊗ C2`)

> **Core Principle:** Biological cognition (`C1`) and simulation compute scheduling (`C2`) obey the exact same allostatic law: **allocate metabolic/cognitive effort and 60Hz CPU budget strictly in proportion to local prediction error and causal flux density, converging to minimal steady-state quiescence (`0 B` GC) when homeostasis holds.**

```mermaid
flowchart LR
    Flux["CausalFluxBus (0B Ring)\nThermal | Fluid | Seismic | Kinetic | Somatic"] --> Priority["AllostaticPriority\nP in [0, 1] + Hysteresis"]
    Horizons["BotMultiHorizonRingBuffer (1s/1m/1h)\n+ BotReflectionTrigger"] --> Policy["SomaticLatentPolicy\nGoal & Slider Modulation"]
    DayPK["WorldDaylightCycle +\nBrainBubble + Pharmacokinetics"] --> Policy
    Policy -->|Somatic Alarm Flux| Flux
    Policy -->|Adapted Weights| Obs["ChimeraObservatoryEngine\n& Subsystems"]
    Priority -->|Dynamic 60/15/4/1Hz Promotion| Worker["MainWorld.SimulationWorker\n+ Budgeted RemeshDirty\n+ 0B DoubleBufferedSnapshot"]
    Worker -->|"60Hz WorldRenderSnapshot"| Godot["Godot 4.7.2 Presentation\n& Split WorkerSection Profiler"]
```

### Unbreakable Invariants Enforced by `M1`
1. **Zero-Allocation Hot Loop:** `CausalFluxBus`, `AllostaticPriority`, `SomaticLatentPolicy`, `BotMultiHorizonRingBuffer`, and `WorldRenderSnapshot` publication (`MainWorld.SimulationWorker.cs:871-888`) allocate `0 B` steady-state GC across 1,000+ ticks.
2. **Pure C# Model-View Isolation:** All new simulation types live strictly in `src/Chimera.Core/Simulation/` with zero `Godot.*` or audio references (`System.Numerics` + `ulong microTickIndex` only).
3. **Frame & Sub-Sim Budgets:** Total worker frame `<16.66ms`, individual sub-sim `<2.0ms`, verifiable via `--log-frame-sections` with split `WorkerSection` buckets (`MainWorld.FrameProfiler.cs:288-311`).
4. **No Siloed Multi-Physics:** All 6 multi-physics systems audited by `scripts/audit_allostatic_synergy.ps1` must BOTH emit/enqueue AND sample/consume via `CausalFluxBus` (`WIRED_BUS`).

---

## 5. Implementation Sequence & Verification Gates

| Phase | Target Files (`file:line`) | Acceptance Verification |
|---|---|---|
| **Phase 1: Core `M1` Primitives** | `src/Chimera.Core/Simulation/{CausalFluxBus,AllostaticPriority,SomaticLatentPolicy}.cs` (new); `BotMultiHorizonRingBuffer.cs:46-174`; `ChimeraObservatoryEngine.cs:166,1020-1022`; `ChimeraObservatorySubsystems.cs:594,726,741` | Independent xUnit tests (`src/Chimera.Tests/`): bounded `CausalFluxBus` decay, `AllostaticPriority` Schmitt hysteresis (`MinHoldTicks = 30`), closed-loop `BotReflectionTrigger` policy adaptation (`FlagDiscomfortSpike1s = 8`, `BotGoalId`), `GC.GetAllocatedBytesForCurrentThread() == 0` over 1,000 ticks |
| **Phase 2: Worker Budget & Zero-GC Snapshots** | `MainWorld.SimulationWorker.cs:726,750-888`; `VoxelWorld.cs:1318`; `MainWorld.FrameProfiler.cs:288-311` | Zero `.ToArray()`/`.ToList()`/`new WorldRenderSnapshot()` allocations in `MainWorld.SimulationWorker.cs`; budgeted `RemeshDirty`; split `WorkerSection` buckets (`EvolutionAndPawns`, `GraduatedCoreSims`, `PhaseEAndProving`, `WorldDimensionsAndRelays`, `SnapshotCopyAndPublish`); `--log-frame-sections` pass on `TEST SEED 3249654f4f44954` |
| **Phase 3: Cross-Pillar Bus Wiring & `B4` Follow-On** | `EarthPulseLoomEngine.cs`, `SingingQuartzResonatorEngine.cs:394,652,684,697`, `FrostLineBrineConduitEngine.cs`, `MagmaVentPressureWheelEngine.cs:248,549`, `FungalSporeWhisperVineEngine.cs`, `AbyssalSoundingHornCartographyEngine.cs` + `MainWorld.*.cs` bridges + `B4` `AllostaticLoadVector` | `powershell -ExecutionPolicy Bypass -File scripts/audit_allostatic_synergy.ps1 -Strict` exits `0` (`SimWorker=RESOLVED`, `BotTrigger=WIRED`, `MultiPhysics=WIRED` `6/6`, `AllostaticPriority=WIRED`, `WorkerSection=SPLIT`) |
| **Phase 4: Full Studio Gate** | `scripts/verify_all.ps1`, `scripts/audit_wiki_integrity.ps1`, `.agents/inbox/allostatic_chimera_core_breakthrough.md` (delete on completion) | `dotnet test Chimera.sln` green, Godot headless boot green, 2-seat Read-Only Tribunal `SATISFIED` |
