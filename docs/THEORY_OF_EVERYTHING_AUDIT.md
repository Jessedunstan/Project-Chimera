# Theory of Everything (TOE) Architecture Audit

- **Status:** `DIAGNOSTIC (pending Commander M2)`
- **Scanner:** [scripts/audit_theory_of_everything.ps1](file:///C:/Users/para-/Documents/antigravity/Project%20Chimera/scripts/audit_theory_of_everything.ps1) (via [CsScanUtils.ps1](file:///C:/Users/para-/Documents/antigravity/Project%20Chimera/scripts/lib/CsScanUtils.ps1) `Strip-CsCommentsAndStrings`)
- **Scope:** `src/Chimera.Core/` (636 C# files), `src/Chimera.Tests/` (366 C# files), `src/Chimera.Presentation.Godot/Scripts/World/` (196 C# files)
- **Conflicting Clusters:** `5 / 5` | **Missing Core Files:** `0`

## 0. Unified Foundation Contracts (External References Only)

| Contract Symbol | Declarations | External References | Status |
| :--- | :---: | :---: | :--- |
| `UnifiedPotentialField` | 0 | 0 | **MISSING** |
| `UnifiedCellState` | 0 | 0 | **MISSING** |
| `UnifiedSomaticState` | 0 | 0 | **MISSING** |

> Self-references inside a declaring file are excluded (`$relPath -ne $declFile`) so unconsumed types never register as `WIRED`.

---

## 1. Cluster 1 — Thermal & Steam Duplication

- **Urist vs Kelvin Unit Check:** uncoupled Urist hits = `4`, Kelvin hits = `21`, Unit Mismatch = `True`.

- **[UNCONSOLIDATED]** `DfThermodynamicsEngine.cs:17, 18` ([DfThermodynamicsEngine.cs](file:///C:/Users/para-/Documents/antigravity/Project%20Chimera/src/Chimera.Core/Macro/Thermodynamics/DfThermodynamicsEngine.cs#L17-L18)): `_cells` / `_newTemps` operating in DF Urist units (`10080.0f` at `:40`, `/ 1.8f` at `:202`); `TemperatureUrist` public API/adapter mapping allowed once delegating to `UnifiedPotentialField`/`UnifiedCellState`.
- **[UNCONSOLIDATED]** `GeothermalThermodynamicsEngine.cs:30, 31` ([GeothermalThermodynamicsEngine.cs](file:///C:/Users/para-/Documents/antigravity/Project%20Chimera/src/Chimera.Core/Macro/Thermodynamics/GeothermalThermodynamicsEngine.cs#L30-L31)): `_cells` / `_nextCells` (`VoxelThermalState[]`) in Kelvin (`293.15f` at `:65`).
- **[UNCONSOLIDATED]** `ThermalThermodynamicsEngine.cs:107, 108` ([ThermalThermodynamicsEngine.cs](file:///C:/Users/para-/Documents/antigravity/Project%20Chimera/src/Chimera.Core/Macro/Thermodynamics/ThermalThermodynamicsEngine.cs#L107-L108)): `_cells` / `_scratch` (`ThermodynamicCellState[]`) in Kelvin (`RoomTempKelvin = 293.15f` at `:37`).
- **[UNCONSOLIDATED]** `CryogenicBrinePipeEngine.cs:855, 865, 881, 885` ([CryogenicBrinePipeEngine.cs](file:///C:/Users/para-/Documents/antigravity/Project%20Chimera/src/Chimera.Core/Physics/CryogenicBrinePipeEngine.cs#L855)): direct `voxelVolume.SetVoxel(...)` mutations bypassing thermal grids.
- **[UNCONSOLIDATED]** `GeothermalSteamTurbineEngine.cs:251-555` ([GeothermalSteamTurbineEngine.cs](file:///C:/Users/para-/Documents/antigravity/Project%20Chimera/src/Chimera.Core/Physics/GeothermalSteamTurbineEngine.cs#L251-L555)): Rankine `Tick(...)` + `SampleStrataEnvironment` magma coupling, injecting exhaust directly into `DfThermodynamicsEngine` (`InjectExhaustHeat` at `:606`).
- **[UNCONSOLIDATED]** `GeothermalSteamVentEngine.cs:25, 113` ([GeothermalSteamVentEngine.cs](file:///C:/Users/para-/Documents/antigravity/Project%20Chimera/src/Chimera.Core/Macro/Mechanisms/GeothermalSteamVentEngine.cs#L25-L113)): thin-adapter candidate (role=`ThinAdapter`) currently lacks `UnifiedPotentialField` / `CausalFluxBus` delegation and duplicates steam kinetics.

---

## 2. Cluster 2 — Structural, Seismic & Acoustic Fragmentation

- **[UNCONSOLIDATED]** `DfStructuralIntegrityScanner.cs:55, 59, 60, 61, 62, 63` ([DfStructuralIntegrityScanner.cs](file:///C:/Users/para-/Documents/antigravity/Project%20Chimera/src/Chimera.Core/Macro/Geology/DfStructuralIntegrityScanner.cs#L55)): siloHits=6, UnifiedField/CellRefs=0.
- **[UNCONSOLIDATED]** `TectonicSeismicGridEngine.cs:190, 191, 193` ([TectonicSeismicGridEngine.cs](file:///C:/Users/para-/Documents/antigravity/Project%20Chimera/src/Chimera.Core/Physics/TectonicSeismicGridEngine.cs#L190)): siloHits=3, UnifiedField/CellRefs=0.
- **[UNCONSOLIDATED]** `StructuralCrackPropagationEngine.cs:236` ([StructuralCrackPropagationEngine.cs](file:///C:/Users/para-/Documents/antigravity/Project%20Chimera/src/Chimera.Core/Macro/Structural/StructuralCrackPropagationEngine.cs#L236)): siloHits=1, UnifiedField/CellRefs=0.
- **[UNCONSOLIDATED]** `MicroSeismicAcousticsEngine.cs:113, 114` ([MicroSeismicAcousticsEngine.cs](file:///C:/Users/para-/Documents/antigravity/Project%20Chimera/src/Chimera.Core/Macro/Acoustics/MicroSeismicAcousticsEngine.cs#L113)): siloHits=2, UnifiedField/CellRefs=0.
- **[UNCONSOLIDATED]** `DetonateStructuralJointEngine.cs:155, 156, 1785, 1854, 1983` ([DetonateStructuralJointEngine.cs](file:///C:/Users/para-/Documents/antigravity/Project%20Chimera/src/Chimera.Core/Physics/DetonateStructuralJointEngine.cs#L155)): siloHits=5, UnifiedField/CellRefs=0.

---

## 3. Cluster 3 — Fluids & Erosion Duplication

- **[UNCONSOLIDATED]** `DfPressurizedHydrologyEngine.cs:26, 27` ([DfPressurizedHydrologyEngine.cs](file:///C:/Users/para-/Documents/antigravity/Project%20Chimera/src/Chimera.Core/Physics/Hydrology/DfPressurizedHydrologyEngine.cs#L26)): siloHits=2, UnifiedField/CellRefs=0.
- **[UNCONSOLIDATED]** `DfSubterraneanHydrologyEngine.cs:17, 18, 397` ([DfSubterraneanHydrologyEngine.cs](file:///C:/Users/para-/Documents/antigravity/Project%20Chimera/src/Chimera.Core/Macro/Hydrology/DfSubterraneanHydrologyEngine.cs#L17)): siloHits=3, UnifiedField/CellRefs=0.
- **[UNCONSOLIDATED]** `ContinuousHydrologyEngine.cs:81, 82, 283, 294, 342, 348` ([ContinuousHydrologyEngine.cs](file:///C:/Users/para-/Documents/antigravity/Project%20Chimera/src/Chimera.Core/Physics/Hydrology/ContinuousHydrologyEngine.cs#L81)): siloHits=6, UnifiedField/CellRefs=0.
- **[UNCONSOLIDATED]** `FluvialHydrologyEngine.cs:135, 136` ([FluvialHydrologyEngine.cs](file:///C:/Users/para-/Documents/antigravity/Project%20Chimera/src/Chimera.Core/Physics/Hydrology/FluvialHydrologyEngine.cs#L135)): siloHits=2, UnifiedField/CellRefs=0.
- **[UNCONSOLIDATED]** `FluidSlurryErosionEngine.cs:76` ([FluidSlurryErosionEngine.cs](file:///C:/Users/para-/Documents/antigravity/Project%20Chimera/src/Chimera.Core/Macro/Hydrology/FluidSlurryErosionEngine.cs#L76)): `StepCellErosionDeposition` (`MaximumPackingFraction` at `:17`); role=`ThinAdapter`, `UnifiedPotentialField` / `CausalFluxBus` refs=0.

---

## 4. Cluster 4 — Ecology, FoodWeb & Flora Silos

- **[UNCONSOLIDATED]** `FoodWebEcosystem.cs:12` ([FoodWebEcosystem.cs](file:///C:/Users/para-/Documents/antigravity/Project%20Chimera/src/Chimera.Core/Ecology/FoodWeb/FoodWebEcosystem.cs#L12)): siloHits=1, UnifiedField/CellRefs=0.
- **[UNCONSOLIDATED]** `AutonomousOffscreenEcosystem.cs:57, 104` ([AutonomousOffscreenEcosystem.cs](file:///C:/Users/para-/Documents/antigravity/Project%20Chimera/src/Chimera.Core/Ecology/FoodWeb/AutonomousOffscreenEcosystem.cs#L57)): siloHits=2, UnifiedField/CellRefs=0.
- **[UNCONSOLIDATED]** `TrophicBiomassRegister.cs:11` ([TrophicBiomassRegister.cs](file:///C:/Users/para-/Documents/antigravity/Project%20Chimera/src/Chimera.Core/Ecology/FoodWeb/TrophicBiomassRegister.cs#L11)): role=`ThinAdapter`, `UnifiedPotentialField` / `UnifiedCellState` / `CausalFluxBus` refs=0.
- **[UNCONSOLIDATED]** `CavernFloraSimEngine.cs:15, 124, 144, 167, 194, 199` ([CavernFloraSimEngine.cs](file:///C:/Users/para-/Documents/antigravity/Project%20Chimera/src/Chimera.Core/Macro/Flora/CavernFloraSimEngine.cs#L15)): siloHits=6, UnifiedField/CellRefs=0.
- **[UNCONSOLIDATED]** `FungalMyceliumTelegraphEngine.cs:134, 135, 302, 602` ([FungalMyceliumTelegraphEngine.cs](file:///C:/Users/para-/Documents/antigravity/Project%20Chimera/src/Chimera.Core/Ecology/FungalMyceliumTelegraphEngine.cs#L134)): siloHits=4, UnifiedField/CellRefs=0.

---

## 5. Cluster 5 — Psychology & Somatic Baseline Conflicts

- **Baseline Conflict:** `True` | **UnifiedSomaticState Adoption:** `0 / 7` modules.

- **[UNADOPTED]** `ContinuousMoodModel.cs:172,183` ([ContinuousMoodModel.cs](file:///C:/Users/para-/Documents/antigravity/Project%20Chimera/src/Chimera.Core/Micro/Psychology/ContinuousMoodModel.cs#L172)): `UnifiedSomaticState` refs=0, patternHits=2.
- **[UNADOPTED]** `BrainBubbleClosedLoopEngine.cs:169,265` ([BrainBubbleClosedLoopEngine.cs](file:///C:/Users/para-/Documents/antigravity/Project%20Chimera/src/Chimera.Core/Micro/Psychology/BrainBubbleClosedLoopEngine.cs#L169)): `UnifiedSomaticState` refs=0, patternHits=2.
- **[UNADOPTED]** `UnifiedMindBreakBridge.cs:77` ([UnifiedMindBreakBridge.cs](file:///C:/Users/para-/Documents/antigravity/Project%20Chimera/src/Chimera.Core/Psychology/UnifiedMindBreakBridge.cs#L77)): `UnifiedSomaticState` refs=0, patternHits=1.
- **[UNADOPTED]** `BotMultiHorizonRingBuffer.cs:12,93` ([BotMultiHorizonRingBuffer.cs](file:///C:/Users/para-/Documents/antigravity/Project%20Chimera/src/Chimera.Core/Simulation/BotMultiHorizonRingBuffer.cs#L12)): `UnifiedSomaticState` refs=0, patternHits=2.
- **[UNADOPTED]** `SubterraneanPsychologyEngine.cs:34,38` ([SubterraneanPsychologyEngine.cs](file:///C:/Users/para-/Documents/antigravity/Project%20Chimera/src/Chimera.Core/Micro/Psychology/SubterraneanPsychologyEngine.cs#L34-L38)): `SpatialComfortProfile` (`:34`) & `PoissonBreakHazardRate` (`:38`); `UnifiedSomaticState` refs=0.
- **[UNADOPTED]** `TraumaAndCatharsisSystem.cs:28,55,149,175` ([TraumaAndCatharsisSystem.cs](file:///C:/Users/para-/Documents/antigravity/Project%20Chimera/src/Chimera.Core/Micro/Psychology/TraumaAndCatharsisSystem.cs#L28)): `UnifiedSomaticState` refs=0, patternHits=4.
- **[UNADOPTED]** `AlchemicalPharmacokineticsEngine.cs:12,141,149,170,177` ([AlchemicalPharmacokineticsEngine.cs](file:///C:/Users/para-/Documents/antigravity/Project%20Chimera/src/Chimera.Core/Psychology/AlchemicalPharmacokineticsEngine.cs#L12)): `UnifiedSomaticState` refs=0, patternHits=5.

---

## 6. Conjecture Test Coverage (`src/Chimera.Tests/`)

| Conjecture | Criterion | Matching Test Files |
| :--- | :--- | :---: |
| **C1 (Unified Field)** | References `UnifiedPotentialField` / `UnifiedCellState` | 0 |
| **C2 (Unified Somatic)** | References `UnifiedSomaticState` | 0 |
| **C3 (0-GC Coupled)** | `GC.GetAllocatedBytesForCurrentThread` + TOE types | 0 |

- **Baseline 0-GC Allocation Test Files:** `239` files in `src/Chimera.Tests/` invoke `GC.GetAllocatedBytesForCurrentThread` (none yet target TOE contracts).

---

## 7. Presentation Wiring (`src/Chimera.Presentation.Godot/Scripts/World/`)

- **TOE Contract Consumers (`UnifiedPotentialField` / `UnifiedCellState` / `UnifiedSomaticState`):** `0` files.
- **Legacy/Interim Core Subsystem Consumers in `MainWorld*.cs`:** `10` files (e.g. `CausalFluxBus`, `GeothermalThermodynamicsEngine`, `CryogenicBrinePipeEngine`, `GeothermalSteamTurbineEngine`, `TectonicSeismicGridEngine`, `FungalMyceliumTelegraphEngine`).
- **Sample Interim Presentation Bindings:** [`MainWorld.Colonists.cs:88`](file:///C:/Users/para-/Documents/antigravity/Project%20Chimera/src/Chimera.Presentation.Godot/Scripts/World/MainWorld.Colonists.cs#L88), [`MainWorld.CryoBrinePipes.cs:45`](file:///C:/Users/para-/Documents/antigravity/Project%20Chimera/src/Chimera.Presentation.Godot/Scripts/World/MainWorld.CryoBrinePipes.cs#L45), [`MainWorld.GeothermalTurbines.cs:36`](file:///C:/Users/para-/Documents/antigravity/Project%20Chimera/src/Chimera.Presentation.Godot/Scripts/World/MainWorld.GeothermalTurbines.cs#L36), [`MainWorld.HeroPhysics.cs:311`](file:///C:/Users/para-/Documents/antigravity/Project%20Chimera/src/Chimera.Presentation.Godot/Scripts/World/MainWorld.HeroPhysics.cs#L311), [`MainWorld.MyceliumTelegraph.cs:21`](file:///C:/Users/para-/Documents/antigravity/Project%20Chimera/src/Chimera.Presentation.Godot/Scripts/World/MainWorld.MyceliumTelegraph.cs#L21), [`MainWorld.SimulationWorker.Allostatic.cs:18`](file:///C:/Users/para-/Documents/antigravity/Project%20Chimera/src/Chimera.Presentation.Godot/Scripts/World/MainWorld.SimulationWorker.Allostatic.cs#L18), [`MainWorld.SimulationWorker.cs:1399`](file:///C:/Users/para-/Documents/antigravity/Project%20Chimera/src/Chimera.Presentation.Godot/Scripts/World/MainWorld.SimulationWorker.cs#L1399), [`MainWorld.TectonicSeismicGrid.cs:36`](file:///C:/Users/para-/Documents/antigravity/Project%20Chimera/src/Chimera.Presentation.Godot/Scripts/World/MainWorld.TectonicSeismicGrid.cs#L36)
