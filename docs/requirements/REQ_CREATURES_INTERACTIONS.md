# Creatures & NPCs — Full Interaction & Verification Contract

> **Lattice Nodes:** `CREATURE:*`, `SYSTEM:AnatomicalCombatResolver`, `SYSTEM:VoxelPathfinder`, `SYSTEM:UnifiedPotentialField`, `SYSTEM:UnifiedSomaticState`

Every `CreatureSpeciesId` (and NPC variant) MUST be registered in `docs/requirements/REQUIREMENTS_LATTICE.json` and verified across all 6 systemic interaction channels:
1. **3D Rig & Model:** Baked `.glb` in `src/Chimera.Presentation.Godot/assets/forge/creatures/` or procedural `SegmentedVoxelRig` (`VoxelWorld` + Hero physical collision, zero `BoxMesh` mockups).
2. **Anatomy, Tendons & Muscles:** `DfBodyPartAnatomy`, `DfTissueLayer`, `AnatomicalCombatResolver`, and `ActiveRagdollLimbEngine` (severing, bleed, tendon/muscle damage).
3. **Pathfinding & Traversal:** `VoxelPathfinder` + `AabbVoxelCollider.Step` over real `VoxelWorld` terrain.
4. **Heat & Pressure Sensation:** `UnifiedPotentialField` + `DfThermodynamicsEngine` + `DfPressurizedHydrologyEngine` (hypothermia/hyperthermia, drowning/pressure, magma hazard sensing).
5. **Psychology & Somatic Needs:** `UnifiedSomaticState` + `ContinuousMoodModel` + `TriadicInnerSenate` + hunger/sleep/fear/morale.
6. **Bot Verification & Screenshot Proof:** `TestSeedCreatureBestiarySite` / `TestSeedBotNeuroArenaSite` / `--capture-creatures-proof` with fresh PNGs inspected via `read_file`.
