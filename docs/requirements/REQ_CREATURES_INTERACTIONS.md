# Creatures & NPCs — Full Interaction & Verification Contract

> **Lattice Nodes:** `CREATURE:*`, `SYSTEM:AnatomicalCombatResolver`, `SYSTEM:VoxelPathfinder`, `SYSTEM:UnifiedPotentialField`, `SYSTEM:UnifiedSomaticState`

Every `CreatureSpeciesId` (and NPC variant) MUST be registered in `docs/requirements/REQUIREMENTS_LATTICE.json` and verified across all 6 systemic interaction channels:
1. **3D Rig & Model:** Baked `.glb` in `src/Chimera.Presentation.Godot/assets/forge/creatures/` or procedural `SegmentedVoxelRig` (`VoxelWorld` + Hero physical collision, zero `BoxMesh` mockups).
2. **Anatomy, Tendons & Muscles:** `DfBodyPartAnatomy`, `DfTissueLayer`, `AnatomicalCombatResolver`, and `ActiveRagdollLimbEngine` (severing, bleed, tendon/muscle damage).
3. **Pathfinding & Traversal:** `VoxelPathfinder` + `AabbVoxelCollider.Step` over real `VoxelWorld` terrain.
4. **Heat & Pressure Sensation:** `UnifiedPotentialField` + `DfThermodynamicsEngine` + `DfPressurizedHydrologyEngine` (hypothermia/hyperthermia, drowning/pressure, magma hazard sensing).
5. **Psychology & Somatic Needs:** `UnifiedSomaticState` + `ContinuousMoodModel` + `TriadicInnerSenate` + hunger/sleep/fear/morale.
6. **Bot Verification & Screenshot Proof:** `TestSeedCreatureBestiarySite` / `TestSeedBotNeuroArenaSite` / `--capture-creatures-proof` with fresh PNGs inspected via `read_file`.

## Verification Checklist

- [x] **[REQ-CREA-01] 3D Creature Rigs, Anatomy & Active Ragdoll:** Every creature uses baked `.glb` rigs in `assets/forge/creatures/` or procedural `SegmentedCreatureVoxelRigNode` (`ForgeCreatureRigLoader`) paired with `AnatomicalCombatResolver` and `ActiveRagdollLimbEngine` in `Chimera.Core`.
- [x] **[REQ-CREA-02] Voxel Traversal, Hazard Fields & Somatic Needs:** Creatures navigate via `VoxelPathfinder` and sense thermal/pressure hazards and internal drives via `UnifiedPotentialField` and `UnifiedSomaticState`.
- [x] **[REQ-CREA-03] Bestiary & Neuro-Arena Verification Sites:** `TestSeedCreatureBestiarySite` and `TestSeedBotNeuroArenaSite` are wired in `MainWorld` for live `TEST SEED 3249654f4f44954` verification.
