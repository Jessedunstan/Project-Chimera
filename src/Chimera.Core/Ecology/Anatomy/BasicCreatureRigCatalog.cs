using System;
using System.Numerics;
using Chimera.Core.Macro.Anatomy;
using Chimera.Core.Macro.Biomes;

namespace Chimera.Core.Ecology.Anatomy;

/// <summary>
/// Canonical catalog of 6 foundational rigged creature archetypes satisfying all 12 Studio Creature Criteria:
/// hierarchical acyclic bones, explicit tendons, rigging sockets, decapitation &amp; limb sever points,
/// DF concentric tissue layers, continuous SliderId bindings, and reference sheet paths.
/// </summary>
public static class BasicCreatureRigCatalog
{
    private static readonly CreatureRigBlueprint[] Blueprints =
    {
        // 1. Canonical Humanoid Biped (Dwarf / Human / HighElf / Goblin base)
        new CreatureRigBlueprint(
            AssetId: "cre_humanoid_universal_biped_standard_v1",
            Category: "creatures",
            SpeciesId: CreatureSpeciesId.Dwarf,
            DisplayName: "Canonical Humanoid Biped (Dwarf / Human / Elf / Goblin)",
            BaseMassKg: 75.0f,
            AdultStatureMeters: 1.35f,
            KinematicsBinding: CreatureKinematicsBinding.AabbVoxelCollider,
            BiomeEnvelope: new CreatureBiomeEnvelope(BiomeId.Plains, -120f, 220f, 0.45f),
            ReferenceImageRelativePath: "docs/assets/creatures/references/cre_humanoid_universal_biped_standard_v1.png",
            Bones: new[]
            {
                new BoneJointDef(0, -1, new Vector3(0f, 0.72f, 0f), 0.45f, 0.22f, 32f, DfTissueType.Muscle, true),  // Torso
                new BoneJointDef(1, 0,  new Vector3(0f, 0.48f, 0f), 0.14f, 0.09f, 2.2f, DfTissueType.Muscle, true), // Neck
                new BoneJointDef(2, 1,  new Vector3(0f, 0.18f, 0f), 0.26f, 0.14f, 5.2f, DfTissueType.Bone, true),         // Head/Skull
                new BoneJointDef(3, 0,  new Vector3(-0.26f, 0.35f, 0f), 0.55f, 0.08f, 5.0f, DfTissueType.Muscle, false), // LeftArm
                new BoneJointDef(4, 0,  new Vector3(0.26f, 0.35f, 0f), 0.55f, 0.08f, 5.0f, DfTissueType.Muscle, false),  // RightArm
                new BoneJointDef(5, 0,  new Vector3(-0.12f, -0.35f, 0f), 0.65f, 0.11f, 12.8f, DfTissueType.Muscle, false), // LeftLeg
                new BoneJointDef(6, 0,  new Vector3(0.12f, -0.35f, 0f), 0.65f, 0.11f, 12.8f, DfTissueType.Muscle, false)  // RightLeg
            },
            Tendons: new[]
            {
                new TendonConnectorDef(0, 0, 1, 24000f, 6200f, 0.15f), // Cervical flexor
                new TendonConnectorDef(1, 1, 2, 22000f, 5800f, 0.16f), // Atlanto-occipital ligament
                new TendonConnectorDef(2, 0, 3, 19500f, 5400f, 0.28f), // Left rotator cuff
                new TendonConnectorDef(3, 0, 4, 19500f, 5400f, 0.28f), // Right rotator cuff
                new TendonConnectorDef(4, 0, 5, 31000f, 7500f, 0.36f), // Left Achilles/patellar chain
                new TendonConnectorDef(5, 0, 6, 31000f, 7500f, 0.36f)  // Right Achilles/patellar chain
            },
            Sockets: new[]
            {
                new RigSocketDef(0, 4, RigSocketKind.WeaponHand, new Vector3(0.02f, -0.45f, 0.05f), 0f),
                new RigSocketDef(1, 3, RigSocketKind.WeaponHand, new Vector3(-0.02f, -0.45f, 0.05f), 0f),
                new RigSocketDef(2, 0, RigSocketKind.BackpackCargo, new Vector3(0f, 0.10f, -0.18f), 32000f),
                new RigSocketDef(3, 2, RigSocketKind.Jaw, new Vector3(0f, -0.06f, 0.11f), 0f)
            },
            SeverPoints: new[]
            {
                new SeverDecapitationPointDef(0, 1, IsDecapitation: true,  IsFatalOnSever: true,  ShearFractureKPa: 7200f, ArterialBleedMlPerTick: 4.5f, GibVolumeCm3: 5200f),
                new SeverDecapitationPointDef(1, 3, IsDecapitation: false, IsFatalOnSever: false, ShearFractureKPa: 5100f, ArterialBleedMlPerTick: 1.8f, GibVolumeCm3: 4100f),
                new SeverDecapitationPointDef(2, 4, IsDecapitation: false, IsFatalOnSever: false, ShearFractureKPa: 5100f, ArterialBleedMlPerTick: 1.8f, GibVolumeCm3: 4100f)
            },
            HasConcentricDfTissueStack: true),

        // 2. Terrestrial / Subterranean Quadruped Stalker
        new CreatureRigBlueprint(
            AssetId: "cre_terrestrial_subterranean_cavern_stalker_v1",
            Category: "creatures",
            SpeciesId: CreatureSpeciesId.CavernQuadruped,
            DisplayName: "Subterranean Quadruped & Lizard Stalker",
            BaseMassKg: 180.0f,
            AdultStatureMeters: 1.45f,
            KinematicsBinding: CreatureKinematicsBinding.VertebralSpineKinematicEngine,
            BiomeEnvelope: new CreatureBiomeEnvelope(BiomeId.DfTowerCapForest, -220f, 180f, 0.65f),
            ReferenceImageRelativePath: "docs/assets/creatures/references/cre_terrestrial_subterranean_cavern_stalker_v1.png",
            Bones: new[]
            {
                new BoneJointDef(0, -1, Vector3.Zero, 0.85f, 0.30f, 76f, DfTissueType.Muscle, true),        // Thoracic spine
                new BoneJointDef(1, 0,  new Vector3(0f, 0.12f, 0.55f), 0.35f, 0.14f, 12f, DfTissueType.Muscle, true), // Cervical neck
                new BoneJointDef(2, 1,  new Vector3(0f, 0.05f, 0.38f), 0.42f, 0.18f, 18f, DfTissueType.Bone, true),         // Armored skull & jaws
                new BoneJointDef(3, 0,  new Vector3(0f, -0.05f, -0.70f), 1.10f, 0.12f, 16f, DfTissueType.Muscle, false), // Whip tail
                new BoneJointDef(4, 0,  new Vector3(-0.32f, -0.22f, 0.32f), 0.65f, 0.10f, 14.5f, DfTissueType.Muscle, false),
                new BoneJointDef(5, 0,  new Vector3(0.32f, -0.22f, 0.32f), 0.65f, 0.10f, 14.5f, DfTissueType.Muscle, false),
                new BoneJointDef(6, 0,  new Vector3(-0.32f, -0.22f, -0.35f), 0.68f, 0.11f, 14.5f, DfTissueType.Muscle, false),
                new BoneJointDef(7, 0,  new Vector3(0.32f, -0.22f, -0.35f), 0.68f, 0.11f, 14.5f, DfTissueType.Muscle, false)
            },
            Tendons: new[]
            {
                new TendonConnectorDef(0, 0, 1, 28000f, 7200f, 0.35f),
                new TendonConnectorDef(1, 1, 2, 34000f, 8400f, 0.30f),
                new TendonConnectorDef(2, 0, 3, 21000f, 5200f, 0.70f),
                new TendonConnectorDef(3, 0, 4, 26000f, 6800f, 0.38f),
                new TendonConnectorDef(4, 0, 5, 26000f, 6800f, 0.38f),
                new TendonConnectorDef(5, 0, 6, 28000f, 7000f, 0.40f),
                new TendonConnectorDef(6, 0, 7, 28000f, 7000f, 0.40f)
            },
            Sockets: new[]
            {
                new RigSocketDef(0, 2, RigSocketKind.Jaw, new Vector3(0f, -0.05f, 0.28f), 0f),
                new RigSocketDef(1, 0, RigSocketKind.MountSaddle, new Vector3(0f, 0.30f, 0f), 45000f)
            },
            SeverPoints: new[]
            {
                new SeverDecapitationPointDef(0, 1, IsDecapitation: true,  IsFatalOnSever: true,  ShearFractureKPa: 8800f, ArterialBleedMlPerTick: 6.0f, GibVolumeCm3: 16500f),
                new SeverDecapitationPointDef(1, 3, IsDecapitation: false, IsFatalOnSever: false, ShearFractureKPa: 4800f, ArterialBleedMlPerTick: 1.4f, GibVolumeCm3: 9800f)
            },
            HasConcentricDfTissueStack: true),

        // 3. Marine Epipelagic Reef Manta Ray
        new CreatureRigBlueprint(
            AssetId: "cre_marine_epipelagic_reef_manta_ray_v1",
            Category: "creatures",
            SpeciesId: CreatureSpeciesId.ReefMantaRay,
            DisplayName: "Epipelagic Reef Manta Ray",
            BaseMassKg: 420.0f,
            AdultStatureMeters: 2.40f,
            KinematicsBinding: CreatureKinematicsBinding.AquaticCreatureKinematicsEngine,
            BiomeEnvelope: new CreatureBiomeEnvelope(BiomeId.Ocean, 0f, 140f, 1.80f),
            ReferenceImageRelativePath: "docs/assets/creatures/references/cre_marine_epipelagic_reef_manta_ray_v1.png",
            Bones: new[]
            {
                new BoneJointDef(0, -1, Vector3.Zero, 1.35f, 0.38f, 210f, DfTissueType.Muscle, true),
                new BoneJointDef(1, 0,  new Vector3(0f, 0.02f, 0.72f), 0.52f, 0.24f, 48f, DfTissueType.Bone, true),
                new BoneJointDef(2, 0,  new Vector3(-0.95f, 0f, 0.05f), 1.45f, 0.14f, 68f, DfTissueType.Muscle, false),
                new BoneJointDef(3, 0,  new Vector3(0.95f, 0f, 0.05f), 1.45f, 0.14f, 68f, DfTissueType.Muscle, false),
                new BoneJointDef(4, 0,  new Vector3(0f, -0.02f, -0.95f), 1.25f, 0.06f, 26f, DfTissueType.Muscle, false)
            },
            Tendons: new[]
            {
                new TendonConnectorDef(0, 0, 1, 18000f, 4800f, 0.55f),
                new TendonConnectorDef(1, 0, 2, 22000f, 5200f, 0.85f),
                new TendonConnectorDef(2, 0, 3, 22000f, 5200f, 0.85f),
                new TendonConnectorDef(3, 0, 4, 15000f, 3600f, 0.80f)
            },
            Sockets: new[]
            {
                new RigSocketDef(0, 0, RigSocketKind.MountSaddle, new Vector3(0f, 0.24f, 0f), 25000f),
                new RigSocketDef(1, 1, RigSocketKind.Jaw, new Vector3(0f, -0.05f, 0.30f), 0f),
                new RigSocketDef(2, 2, RigSocketKind.FinPropulsor, new Vector3(-0.5f, 0f, 0f), 0f)
            },
            SeverPoints: new[]
            {
                new SeverDecapitationPointDef(0, 1, IsDecapitation: true,  IsFatalOnSever: true,  ShearFractureKPa: 6400f, ArterialBleedMlPerTick: 7.5f, GibVolumeCm3: 24000f),
                new SeverDecapitationPointDef(1, 2, IsDecapitation: false, IsFatalOnSever: false, ShearFractureKPa: 4200f, ArterialBleedMlPerTick: 3.1f, GibVolumeCm3: 32000f),
                new SeverDecapitationPointDef(2, 4, IsDecapitation: false, IsFatalOnSever: false, ShearFractureKPa: 3100f, ArterialBleedMlPerTick: 1.0f, GibVolumeCm3: 8500f)
            },
            HasConcentricDfTissueStack: true),

        // 4. Bathypelagic Bioluminescent Abyssal Angler
        new CreatureRigBlueprint(
            AssetId: "cre_marine_bathypelagic_abyssal_angler_v1",
            Category: "creatures",
            SpeciesId: CreatureSpeciesId.AbyssalAngler,
            DisplayName: "Bathypelagic Bioluminescent Angler",
            BaseMassKg: 68.0f,
            AdultStatureMeters: 1.15f,
            KinematicsBinding: CreatureKinematicsBinding.AquaticCreatureKinematicsEngine,
            BiomeEnvelope: new CreatureBiomeEnvelope(BiomeId.DeepOcean, 60f, 320f, 4.50f),
            ReferenceImageRelativePath: "docs/assets/creatures/references/cre_marine_bathypelagic_abyssal_angler_v1.png",
            Bones: new[]
            {
                new BoneJointDef(0, -1, Vector3.Zero, 0.65f, 0.28f, 32f, DfTissueType.Muscle, true),
                new BoneJointDef(1, 0,  new Vector3(0f, 0.04f, 0.42f), 0.42f, 0.24f, 18f, DfTissueType.Bone, true),
                new BoneJointDef(2, 1,  new Vector3(0f, -0.14f, 0.18f), 0.36f, 0.12f, 8f, DfTissueType.Bone, false), // Hinged jaw
                new BoneJointDef(3, 1,  new Vector3(0f, 0.28f, 0.26f), 0.48f, 0.03f, 1.5f, DfTissueType.Muscle, false), // Illicium esca lure
                new BoneJointDef(4, 0,  new Vector3(0f, 0f, -0.52f), 0.55f, 0.11f, 8.5f, DfTissueType.Muscle, false)   // Caudal tail
            },
            Tendons: new[]
            {
                new TendonConnectorDef(0, 0, 1, 21000f, 5400f, 0.32f),
                new TendonConnectorDef(1, 1, 2, 32000f, 7800f, 0.22f), // Snap-jaw masseter tendon
                new TendonConnectorDef(2, 1, 3, 9500f,  2100f, 0.42f), // Bioluminescent stalk tendon
                new TendonConnectorDef(3, 0, 4, 18500f, 4600f, 0.45f)
            },
            Sockets: new[]
            {
                new RigSocketDef(0, 2, RigSocketKind.Jaw, new Vector3(0f, 0.04f, 0.22f), 0f),
                new RigSocketDef(1, 3, RigSocketKind.SensoryLure, new Vector3(0f, 0.16f, 0.24f), 0f)
            },
            SeverPoints: new[]
            {
                new SeverDecapitationPointDef(0, 1, IsDecapitation: true,  IsFatalOnSever: true,  ShearFractureKPa: 5900f, ArterialBleedMlPerTick: 3.8f, GibVolumeCm3: 11000f),
                new SeverDecapitationPointDef(1, 3, IsDecapitation: false, IsFatalOnSever: false, ShearFractureKPa: 1800f, ArterialBleedMlPerTick: 0.4f, GibVolumeCm3: 800f)
            },
            HasConcentricDfTissueStack: true),

        // 5. Colossal Abyssal Leviathan
        new CreatureRigBlueprint(
            AssetId: "cre_marine_abyssal_leviathan_v1",
            Category: "creatures",
            SpeciesId: CreatureSpeciesId.AbyssalLeviathan,
            DisplayName: "Colossal Abyssal Trench Leviathan",
            BaseMassKg: 14500.0f,
            AdultStatureMeters: 14.0f,
            KinematicsBinding: CreatureKinematicsBinding.AquaticCreatureKinematicsEngine,
            BiomeEnvelope: new CreatureBiomeEnvelope(BiomeId.DeepOcean, 100f, 450f, 12.0f),
            ReferenceImageRelativePath: "docs/assets/creatures/references/cre_marine_abyssal_leviathan_v1.png",
            Bones: new[]
            {
                new BoneJointDef(0, -1, Vector3.Zero, 3.60f, 1.35f, 4800f, DfTissueType.Muscle, true),
                new BoneJointDef(1, 0,  new Vector3(0f, 0.15f, 2.80f), 1.40f, 0.95f, 1800f, DfTissueType.Muscle, true), // Cervical trunk
                new BoneJointDef(2, 1,  new Vector3(0f, 0.05f, 2.20f), 2.80f, 1.15f, 2400f, DfTissueType.Bone, true),         // Armored cranium
                new BoneJointDef(3, 2,  new Vector3(0f, -0.55f, 0.90f), 2.10f, 0.70f, 950f, DfTissueType.Bone, false),        // Lower mandible
                new BoneJointDef(4, 0,  new Vector3(0f, 0f, -3.20f), 3.40f, 1.05f, 2400f, DfTissueType.Muscle, false),  // Mid spine
                new BoneJointDef(5, 4,  new Vector3(0f, 0f, -3.40f), 3.80f, 0.65f, 1350f, DfTissueType.Muscle, false),  // Caudal fluke
                new BoneJointDef(6, 0,  new Vector3(-1.4f, -0.4f, 0.9f), 2.20f, 0.35f, 400f, DfTissueType.Muscle, false),
                new BoneJointDef(7, 0,  new Vector3(1.4f, -0.4f, 0.9f), 2.20f, 0.35f, 400f, DfTissueType.Muscle, false)
            },
            Tendons: new[]
            {
                new TendonConnectorDef(0, 0, 1, 145000f, 22000f, 2.1f),
                new TendonConnectorDef(1, 1, 2, 160000f, 26000f, 1.8f),
                new TendonConnectorDef(2, 2, 3, 210000f, 31000f, 1.4f),
                new TendonConnectorDef(3, 0, 4, 155000f, 24000f, 2.8f),
                new TendonConnectorDef(4, 4, 5, 130000f, 19500f, 3.0f),
                new TendonConnectorDef(5, 0, 6, 85000f,  14000f, 1.5f),
                new TendonConnectorDef(6, 0, 7, 85000f,  14000f, 1.5f)
            },
            Sockets: new[]
            {
                new RigSocketDef(0, 3, RigSocketKind.Jaw, new Vector3(0f, 0.25f, 1.4f), 0f),
                new RigSocketDef(1, 0, RigSocketKind.MountSaddle, new Vector3(0f, 1.35f, 0f), 120000f),
                new RigSocketDef(2, 2, RigSocketKind.SensoryLure, new Vector3(0f, 0.85f, 1.6f), 0f)
            },
            SeverPoints: new[]
            {
                new SeverDecapitationPointDef(0, 1, IsDecapitation: true,  IsFatalOnSever: true,  ShearFractureKPa: 38000f, ArterialBleedMlPerTick: 42.0f, GibVolumeCm3: 950000f),
                new SeverDecapitationPointDef(1, 5, IsDecapitation: false, IsFatalOnSever: false, ShearFractureKPa: 22000f, ArterialBleedMlPerTick: 11.5f, GibVolumeCm3: 480000f)
            },
            HasConcentricDfTissueStack: true),

        // 6. Armored Benthic Trench Crab
        new CreatureRigBlueprint(
            AssetId: "cre_marine_benthic_trench_crab_v1",
            Category: "creatures",
            SpeciesId: CreatureSpeciesId.ArmoredTrenchCrab,
            DisplayName: "Armored Benthic Trench Crab",
            BaseMassKg: 185.0f,
            AdultStatureMeters: 1.35f,
            KinematicsBinding: CreatureKinematicsBinding.AabbVoxelCollider,
            BiomeEnvelope: new CreatureBiomeEnvelope(BiomeId.DeepOcean, 20f, 420f, 10.5f),
            ReferenceImageRelativePath: "docs/assets/creatures/references/cre_marine_benthic_trench_crab_v1.png",
            Bones: new[]
            {
                new BoneJointDef(0, -1, Vector3.Zero, 1.10f, 0.45f, 105f, DfTissueType.Bone, true),        // Chitin carapace
                new BoneJointDef(1, 0,  new Vector3(0f, 0.05f, 0.52f), 0.30f, 0.18f, 16f, DfTissueType.Bone, true), // Cranial eyestalk cluster
                new BoneJointDef(2, 0,  new Vector3(-0.62f, -0.05f, 0.45f), 0.78f, 0.14f, 16f, DfTissueType.Bone, false), // Left crusher claw
                new BoneJointDef(3, 0,  new Vector3(0.62f, -0.05f, 0.45f), 0.78f, 0.14f, 16f, DfTissueType.Bone, false),  // Right cutter claw
                new BoneJointDef(4, 0,  new Vector3(-0.65f, -0.25f, 0.0f), 0.72f, 0.07f, 8f, DfTissueType.Bone, false),
                new BoneJointDef(5, 0,  new Vector3(0.65f, -0.25f, 0.0f), 0.72f, 0.07f, 8f, DfTissueType.Bone, false),
                new BoneJointDef(6, 0,  new Vector3(-0.58f, -0.25f, -0.38f), 0.72f, 0.07f, 8f, DfTissueType.Bone, false),
                new BoneJointDef(7, 0,  new Vector3(0.58f, -0.25f, -0.38f), 0.72f, 0.07f, 8f, DfTissueType.Bone, false)
            },
            Tendons: new[]
            {
                new TendonConnectorDef(0, 0, 1, 24000f, 6500f, 0.25f),
                new TendonConnectorDef(1, 0, 2, 42000f, 11500f, 0.48f), // Hydraulic closer apodeme
                new TendonConnectorDef(2, 0, 3, 42000f, 11500f, 0.48f),
                new TendonConnectorDef(3, 0, 4, 26000f, 7200f, 0.45f),
                new TendonConnectorDef(4, 0, 5, 26000f, 7200f, 0.45f),
                new TendonConnectorDef(5, 0, 6, 26000f, 7200f, 0.45f),
                new TendonConnectorDef(6, 0, 7, 26000f, 7200f, 0.45f)
            },
            Sockets: new[]
            {
                new RigSocketDef(0, 2, RigSocketKind.ClawPincer, new Vector3(-0.25f, 0f, 0.45f), 0f),
                new RigSocketDef(1, 3, RigSocketKind.ClawPincer, new Vector3(0.25f, 0f, 0.45f), 0f),
                new RigSocketDef(2, 0, RigSocketKind.BackpackCargo, new Vector3(0f, 0.46f, 0f), 60000f)
            },
            SeverPoints: new[]
            {
                new SeverDecapitationPointDef(0, 1, IsDecapitation: true,  IsFatalOnSever: true,  ShearFractureKPa: 12500f, ArterialBleedMlPerTick: 2.8f, GibVolumeCm3: 9500f),
                new SeverDecapitationPointDef(1, 2, IsDecapitation: false, IsFatalOnSever: false, ShearFractureKPa: 9800f,  ArterialBleedMlPerTick: 1.9f, GibVolumeCm3: 14000f),
                new SeverDecapitationPointDef(2, 3, IsDecapitation: false, IsFatalOnSever: false, ShearFractureKPa: 9800f,  ArterialBleedMlPerTick: 1.9f, GibVolumeCm3: 14000f)
            },
            HasConcentricDfTissueStack: true)
    };

    public static ReadOnlySpan<CreatureRigBlueprint> AllBlueprints => Blueprints;

    public static bool TryGetByAssetId(string assetId, out CreatureRigBlueprint blueprint)
    {
        for (int i = 0; i < Blueprints.Length; i++)
        {
            if (string.Equals(Blueprints[i].AssetId, assetId, StringComparison.OrdinalIgnoreCase))
            {
                blueprint = Blueprints[i];
                return true;
            }
        }
        blueprint = null!;
        return false;
    }
}
