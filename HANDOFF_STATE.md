# Project Chimera — Handoff State

- **From:** `1 - COMMANDER (Mainline & Gameplay)` (Overnight Relay Complete)
- **Target Chat:** `1 - COMMANDER (Mainline & Gameplay)` (Successor)
- **Archive:** Older sprint handoffs are stored in `docs/archive/`.

## Next Thing To Do
1. **Next Backlog / Branch Integration:**
   - All 6 previously open/locked branches (`branch_shaun_hospital`, `branch_shaun_workorders`, `branch_shaun_ecology_orphans`, `branch_shaun_bionics_surgery`, `branch_shaun_hvac_spoilage`, `branch_shaun_mental_breaks_and_senate`) plus the new Brickadia/Stormforge/Fez-MV/Multiverse/Planetary-Collision systems are integrated on `main` (`verify_all.ps1` `15/15` green, 2-seat Read-Only Tribunal `SATISFIED`).
   - Two new `OPEN_FOR_SHAUN` tracks (`branch_shaun_coop_airship_crew`, `branch_shaun_multiverse_gate_sync`) are ready in `docs/architecture/BRANCH_ROADMAP_BOARD.json`.

## Latest Completed Integration
- **Overnight Relay — Open Branches + Brickadia/Stormforge/Fez-MV/Multiverse/Planetary-Collision:**
  - **Hospital & Bionics (`HospitalTriageEngine`, `BionicsSurgeryEngine`, `PawnHealthSet`):** Continuous infection-vs-immunity race, bed hygiene, splints/sutures/crutches, skill-gated surgery installing `RunicAugmentationKind` into `PawnHealthSet.CalculateCapacities`, wired via `MainWorld.HospitalAndBionics.cs` (`/triage`, `/hospital`, `/surgery`).
  - **WorkOrders & Room HVAC (`ConditionalWorkOrderEngine`, `RoomHvacAndSpoilageEngine`):** `DoUntilX`/`DoXTimes`/`DoForever` rules, nested bins/barrels, RimWorld 1–4 priorities + 24h schedule, cooler/heater/vent zones + Arrhenius food spoilage wired via `MainWorld.WorkOrdersAndHvac.cs` (`/workorder`, `/schedule`, `/hvac`, `/freezer`).
  - **Ecology & Mind Unification (`UnifiedEcologyRealizationBridge`, `UnifiedMindBreakBridge`):** Syncs `FoodWebEcosystem`/`TrophicBiomassRegister`/`AutonomousOffscreenEcosystem`/`ShelterDenRefugeController` and `BrainBubbleState`/`MentalBreakStateMachine`/`TriadicInnerSenateState`/`DfArtifactWorkshopEngine` via `MainWorld.EcologyBridge.cs` (`/ecobridge`) & `MainWorld.MindBridge.cs` (`/mindbridge`).
  - **Brickadia Destruction & Stormforge Auto-Convert (`DynamicClusterCollapseEngine`, `VoxelAutoConverter`):** Connectivity-split `DynamicVoxelCluster` rigid bodies, breakable `PhysicsJointConstraint`s, buoyant `DebrisParticlePool`, SAT mesh-to-voxel blueprint + PCA `AutoRigVoxelVolume`, wired via `MainWorld.ClusterCollapseAndAutoConvert.cs` (`/collapse`, `/autoconvert`).
  - **Fez / Monument Valley Perspectives & Grounded World (`DynamicPerspectivePlaneEngine`, `GroundedLivingWorldEngine`):** 90° cardinal depth-collapse + screen-space visual bridging, anti-fast-travel milestone gating, and per-seed `SeedContextualMystery`, wired via `MainWorld.DynamicPerspectiveAndGroundedWorld.cs` (`/perspective`, `/rotateview`, `/grounded`, `/mystery`).
  - **Multiverse Adaptive Economy & Planetary Collision (`MultiverseMarketLedgerEngine`, `PlanetaryCollisionAndDragonHeartEngine`):** Cross-seed scarcity spike, sell glut decay, `BaselineCostFloor` anti-nerf invariant, public server gates, tribe-unity mirror-planet anchor strike -> Asteroid Belt + Second-Sun Dragon Egg, wired via `MainWorld.MultiverseEconomy.cs` & `MainWorld.PlanetaryCollision.cs`.
  - **Verification:** `HospitalAndBionicsBehavioralTests` + `WorkOrdersHvacEcologyMindTests` + `BrickadiaStormforgePerspectiveTests` + `MultiverseAndPlanetaryCollisionTests` (`26/26` passing, 0B steady-state GC), `BlueprintBuilderCrew` (`37/37` passing), `verify_all.ps1` (`15/15` gates green), 2-seat Read-Only Tribunal `SATISFIED`.
- **`8d14ad2` — Bot Persistent Memory & 1s/1m/1h Horizon Ring Buffers:** `BotMultiHorizonRingBuffer` (`1s=60t`, `1m=3600t`, `1h=216000t`, 0B GC) + `SimBotPersistentMemorySidecar` (`chimera-bot-mind`).
