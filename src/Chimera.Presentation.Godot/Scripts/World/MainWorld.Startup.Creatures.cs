using Godot;
using Chimera.Core.Ecology;
using Chimera.Core.Ecology.Agents;
using Chimera.Core.Ecology.FoodWeb;
using Chimera.Core.Ecology.Realization;
using Chimera.Core.Macro.Anatomy;
using Chimera.Core.Micro.Thoughts;
using Chimera.Core.Physics;
using Chimera.Presentation.Godot.Voxel;
using Chimera.Staging.HypergraphGenetics;
using SVector3 = System.Numerics.Vector3;

namespace Chimera.Presentation.Godot.World;

/// <summary>
/// Game start: the creature agents, the colonist pawn, the troglodytes and the apex cavern ecology.
/// </summary>
public partial class MainWorld
{
    /// <summary>Makes the creature agent array and the lizards and prey creatures around the spawn.</summary>
    private void InitializeCavernFauna(int playerBaseX, int playerBaseZ)
    {
        _creatureAgents = new CreatureAgent[10];
        _agentStates = new RealizedBehaviorState[4];

        // Apex Predator: Red, large, aggressive, hungry
        _creatureAgents[0] = new CreatureAgent
        {
            EntityId = 101,
            SpeciesId = (byte)CreatureSpeciesId.RedLizardApex,
            Trophic = TrophicLevel.ApexPredator,
            Position = new SVector3(playerBaseX + 16, _stratigraphy.GetSurfaceElevation(playerBaseX + 16, playerBaseZ + 16) + 1, playerBaseZ + 16),
            HeadingRadians = 0.0f,
            BodySizeSlider = 1.6f,
            BaseMassKg = 75.0f,
            BioluminescenceSlider = 0.8f,
            ChromaticAdaptationRate = 0.05f,
            BaseColorRgb = new SVector3(0.95f, 0.2f, 0.2f),
            Hunger = 0.8f,
            Fear = 0.0f,
            Aggression = 0.9f,
            IsPawn = false,
            Mood = 0.5f,
            IsAlive = true
        };

        _redApexLizard = CavernLizardEcologyEngine.CreateLizard(101, CavernLizardKind.RedApex, _creatureAgents[0].Position, _creatureAgents[0].HeadingRadians);
        _pinkClimberLizard = CavernLizardEcologyEngine.CreateLizard(109, CavernLizardKind.PinkClimber, new SVector3(playerBaseX + 8, _stratigraphy.GetSurfaceElevation(playerBaseX + 8, playerBaseZ + 10) + 1, playerBaseZ + 10), 1.57f);
        _redLizardBody = new KinematicBodyState { Position = _redApexLizard.Position, HalfExtents = new SVector3(0.35f, 0.30f, 0.35f) };
        _pinkLizardBody = new KinematicBodyState { Position = _pinkClimberLizard.Position, HalfExtents = new SVector3(0.35f, 0.30f, 0.35f) };

        var whiteLizardPos = new SVector3(playerBaseX + 14, _stratigraphy.GetSurfaceElevation(playerBaseX + 14, playerBaseZ + 8) + 1, playerBaseZ + 8);
        _creatureAgents[8] = new CreatureAgent
        {
            EntityId = 110,
            SpeciesId = (byte)CreatureSpeciesId.WhiteLizard,
            Trophic = TrophicLevel.ApexPredator,
            Position = whiteLizardPos,
            HeadingRadians = 0.6f,
            BodySizeSlider = 0.72f,
            BaseMassKg = 22.0f,
            BioluminescenceSlider = 0.0f,
            ChromaticAdaptationRate = 1.0f,
            BaseColorRgb = new SVector3(0.85f, 0.85f, 0.85f),
            Hunger = 0.4f,
            Fear = 0.1f,
            Aggression = 0.75f,
            IsPawn = false,
            Mood = 0.5f,
            IsAlive = true
        };
        _whiteLizardBody = new KinematicBodyState { Position = whiteLizardPos, HalfExtents = new SVector3(0.35f, 0.30f, 0.35f) };

        var cyanLizardPos = new SVector3(playerBaseX + 10, _stratigraphy.GetSurfaceElevation(playerBaseX + 10, playerBaseZ + 14) + 1, playerBaseZ + 14);
        _creatureAgents[9] = new CreatureAgent
        {
            EntityId = 111,
            SpeciesId = (byte)CreatureSpeciesId.CyanLizard,
            Trophic = TrophicLevel.ApexPredator,
            Position = cyanLizardPos,
            HeadingRadians = -0.8f,
            BodySizeSlider = 0.70f,
            BaseMassKg = 20.0f,
            BioluminescenceSlider = 0.45f,
            ChromaticAdaptationRate = 0.0f,
            BaseColorRgb = new SVector3(0.0f, 0.90f, 1.0f),
            Hunger = 0.5f,
            Fear = 0.05f,
            Aggression = 0.85f,
            IsPawn = false,
            Mood = 0.6f,
            IsAlive = true
        };
        _cyanLizardBody = new KinematicBodyState { Position = cyanLizardPos, HalfExtents = new SVector3(0.35f, 0.30f, 0.35f) };

        // Primary Consumer 1 (Prey): Green, herbivore, agile
        _creatureAgents[1] = new CreatureAgent
        {
            EntityId = 102,
            SpeciesId = (byte)CreatureSpeciesId.GreenLizard,
            Trophic = TrophicLevel.PrimaryConsumer,
            Position = new SVector3(playerBaseX + 12, _stratigraphy.GetSurfaceElevation(playerBaseX + 12, playerBaseZ + 6) + 1, playerBaseZ + 6),
            HeadingRadians = 1.0f,
            BodySizeSlider = 0.6f,
            BaseMassKg = 12.0f,
            BioluminescenceSlider = 0.3f,
            ChromaticAdaptationRate = 0.02f,
            BaseColorRgb = new SVector3(0.2f, 0.85f, 0.3f),
            Hunger = 0.1f,
            Fear = 0.2f,
            Aggression = 0.0f,
            IsPawn = false,
            Mood = 0.8f,
            IsAlive = true
        };

        // Primary Consumer 2 (Prey): Cyan, herbivore
        _creatureAgents[2] = new CreatureAgent
        {
            EntityId = 103,
            SpeciesId = (byte)CreatureSpeciesId.Batfly,
            Trophic = TrophicLevel.PrimaryConsumer,
            Position = new SVector3(playerBaseX + 5, _stratigraphy.GetSurfaceElevation(playerBaseX + 5, playerBaseZ + 13) + 1, playerBaseZ + 13),
            HeadingRadians = 2.2f,
            BodySizeSlider = 0.5f,
            BaseMassKg = 9.0f,
            BioluminescenceSlider = 0.4f,
            ChromaticAdaptationRate = 0.02f,
            BaseColorRgb = new SVector3(0.2f, 0.7f, 0.95f),
            Hunger = 0.2f,
            Fear = 0.15f,
            Aggression = 0.0f,
            IsPawn = false,
            Mood = 0.75f,
            IsAlive = true
        };

        // Secondary Consumer / Scavenger: Yellow/Amber
        _creatureAgents[3] = new CreatureAgent
        {
            EntityId = 104,
            SpeciesId = (byte)CreatureSpeciesId.CavernQuadruped,
            Trophic = TrophicLevel.SecondaryConsumer,
            Position = new SVector3(playerBaseX + 3, _stratigraphy.GetSurfaceElevation(playerBaseX + 3, playerBaseZ + 3) + 1, playerBaseZ + 3),
            HeadingRadians = -1.2f,
            BodySizeSlider = 0.9f,
            BaseMassKg = 28.0f,
            BioluminescenceSlider = 0.5f,
            ChromaticAdaptationRate = 0.03f,
            BaseColorRgb = new SVector3(0.95f, 0.75f, 0.15f),
            Hunger = 0.4f,
            Fear = 0.3f,
            Aggression = 0.2f,
            IsPawn = false,
            Mood = 0.6f,
            IsAlive = true
        };
    }

    /// <summary>Makes the troglodyte genetics simulator and the colonist and hero psychology profiles.</summary>
    private void InitializeGeneticsAndPsychologyProfiles()
    {
        // HypergraphGenetics: CavernGeneticDriftSimulator setup for troglodyte speciation
        _cavernGeneticsSim = CavernGeneticDriftSimulator.Create(
            SpeciesArchetype.Troglodyte,
            initialCount: 16,
            seed: _config.Seed,
            ambientRadiation: 0.05f,
            mutagenicSilt: 0.10f,
            ambientTempK: 288.15f);

        // AssetStudio: AnatomicalContracts verification on pawn baseline
        var rootTorsoPart = AnatomicalContracts.GetPart(AnatomicalPartId.Torso);
        var morphedHeadV = ContinuousMorphEvaluator.DeformVertex(new SVector3(0, 0.1f, 0), AnatomicalPartId.Head, 0.5f, 0.5f, 0.5f, 0.5f, 0.5f);

        _colonistProfile = new TraitPsychologyProfile
        {
            Traits = ((_config.Seed >> 3) & 1) == 1 ? PawnTraitFlags.Kind : PawnTraitFlags.None,
            Neuroticism = 0.25f + (DeterministicUnitFloat(_config.Seed, 901) * 0.45f),
            Agreeableness = 0.40f + (DeterministicUnitFloat(_config.Seed, 902) * 0.45f),
            Conscientiousness = 0.50f + (DeterministicUnitFloat(_config.Seed, 903) * 0.40f),
            Extraversion = 0.35f + (DeterministicUnitFloat(_config.Seed, 904) * 0.50f),
            Openness = 0.35f + (DeterministicUnitFloat(_config.Seed, 905) * 0.50f)
        };
        _heroProfile = new TraitPsychologyProfile
        {
            Traits = PawnTraitFlags.None,
            Neuroticism = 0.20f + (DeterministicUnitFloat(_config.Seed, 911) * 0.35f),
            Agreeableness = 0.45f + (DeterministicUnitFloat(_config.Seed, 912) * 0.40f),
            Conscientiousness = 0.55f + (DeterministicUnitFloat(_config.Seed, 913) * 0.35f),
            Extraversion = 0.45f + (DeterministicUnitFloat(_config.Seed, 914) * 0.40f),
            Openness = 0.45f + (DeterministicUnitFloat(_config.Seed, 915) * 0.40f)
        };
        _colonistSocialMatrix.GetOrCreateRecord(1).BaseOpinion = 25.0f;
        _heroSocialMatrix.GetOrCreateRecord(201).BaseOpinion = 25.0f;
        _colonistOpinionOfHero = _colonistSocialMatrix.EvaluateOpinion(1, 0, _colonistMemoryPool, in _colonistProfile);
        _colonistMental.UpdateThresholds(in _colonistProfile);
    }

    /// <summary>Places the colonist furniture, the colonist pawn and the cavern troglodytes.</summary>
    private void InitializeColonistHomeAndTroglodytes(int playerBaseX, int playerBaseZ)
    {
        int tableX = playerBaseX + 4;
        int tableZ = playerBaseZ + 2;
        int bedX = playerBaseX - 4;
        int bedZ = playerBaseZ - 2;
        int shrineX = playerBaseX + 2;
        int shrineZ = playerBaseZ - 4;
        int colX = playerBaseX + 2;
        int colZ = playerBaseZ + 2;

        _diningTablePos = new SVector3(tableX + 0.5f, _stratigraphy.GetSurfaceElevation(tableX, tableZ) + 1.0f, tableZ + 0.5f);
        _strawBedPos = _shelterCenterPos != Vector3.Zero
            ? new SVector3(_shelterCenterPos.X + 1.5f, _shelterCenterPos.Y + 1.0f, _shelterCenterPos.Z + 1.5f)
            : new SVector3(bedX + 0.5f, _stratigraphy.GetSurfaceElevation(bedX, bedZ) + 1.0f, bedZ + 0.5f);
        _shrinePos = new SVector3(shrineX + 0.5f, _stratigraphy.GetSurfaceElevation(shrineX, shrineZ) + 1.0f, shrineZ + 0.5f);

        _creatureAgents[4] = new CreatureAgent
        {
            EntityId = 201,
            SpeciesId = (byte)CreatureSpeciesId.Dwarf,
            Trophic = TrophicLevel.SecondaryConsumer,
            Position = new SVector3(colX + 0.5f, _stratigraphy.GetSurfaceElevation(colX, colZ) + 1.0f, colZ + 0.5f),
            HeadingRadians = 0.0f,
            BodySizeSlider = 1.0f,
            BaseMassKg = 70.0f,
            BioluminescenceSlider = 0.0f,
            ChromaticAdaptationRate = 0.0f,
            BaseColorRgb = new SVector3(0.25f, 0.45f, 0.85f), // Blue colonist tunic
            Hunger = 0.2f,
            Fear = 0.0f,
            Aggression = 0.0f,
            IsPawn = true,
            Mood = 0.75f,
            IsAlive = true
        };

        // Subterranean Troglodytes in Cavern Layer 1 (Spore Forest)
        _creatureAgents[5] = new CreatureAgent
        {
            EntityId = 301,
            SpeciesId = (byte)CreatureSpeciesId.SubterraneanTroglodyte,
            Trophic = TrophicLevel.SecondaryConsumer,
            Position = new SVector3(playerBaseX - 10, 14, playerBaseZ - 10),
            HeadingRadians = 0.0f,
            BodySizeSlider = 0.95f,
            BaseMassKg = 48.0f,
            BioluminescenceSlider = 0.70f,
            ChromaticAdaptationRate = 0.05f,
            BaseColorRgb = new SVector3(0.35f, 0.80f, 0.90f), // Pale bioluminescent teal
            Hunger = 0.3f,
            Fear = 0.1f,
            Aggression = 0.4f,
            IsPawn = false,
            Mood = 0.6f,
            IsAlive = true
        };
        _creatureAgents[6] = new CreatureAgent
        {
            EntityId = 302,
            SpeciesId = (byte)CreatureSpeciesId.SubterraneanTroglodyte,
            Trophic = TrophicLevel.SecondaryConsumer,
            Position = new SVector3(playerBaseX - 16, 12, playerBaseZ - 6),
            HeadingRadians = 1.2f,
            BodySizeSlider = 0.90f,
            BaseMassKg = 44.0f,
            BioluminescenceSlider = 0.65f,
            ChromaticAdaptationRate = 0.05f,
            BaseColorRgb = new SVector3(0.40f, 0.85f, 0.80f),
            Hunger = 0.4f,
            Fear = 0.2f,
            Aggression = 0.3f,
            IsPawn = false,
            Mood = 0.7f,
            IsAlive = true
        };
        _creatureAgents[7] = new CreatureAgent
        {
            EntityId = 303,
            SpeciesId = (byte)CreatureSpeciesId.SubterraneanTroglodyte,
            Trophic = TrophicLevel.SecondaryConsumer,
            Position = new SVector3(playerBaseX - 4, 13, playerBaseZ - 18),
            HeadingRadians = 2.4f,
            BodySizeSlider = 1.05f,
            BaseMassKg = 52.0f,
            BioluminescenceSlider = 0.75f,
            ChromaticAdaptationRate = 0.05f,
            BaseColorRgb = new SVector3(0.30f, 0.75f, 0.95f),
            Hunger = 0.2f,
            Fear = 0.0f,
            Aggression = 0.5f,
            IsPawn = false,
            Mood = 0.8f,
            IsAlive = true
        };
    }

    /// <summary>Makes the sunken sea predator, the apex ecology presenter and the hero rune graft.</summary>
    private void InitializeSunkenSeaAndApexEcology(int playerBaseX, int playerBaseZ)
    {
        // Initialize Cavern Layer 2 (Sunken Sea) Aquatic Predator AI (Giant Axolotl / Cave Olm)
        _sunkenSeaPredator = SunkenSeaAquaticPredator.Create(
            entityId: 801,
            spawnPos: new System.Numerics.Vector3(playerBaseX - 24, 52.0f, playerBaseZ - 24));

        int ecoY = _stratigraphy.GetSurfaceElevation(playerBaseX + 10, playerBaseZ - 6) + 1;
        _apexEcologyPresenter = new ApexCavernEcologyPresenter { Name = "ApexCavernEcologyPresenter" };
        AddChild(_apexEcologyPresenter);
        _apexEcologyPresenter.InitializeAtPosition(new Vector3(playerBaseX + 10, ecoY, playerBaseZ - 6));
        InitializeDynamicEcology(playerBaseX, playerBaseZ);
        InitializeEcosystemFoodWeb(playerBaseX, playerBaseZ);
        InitializePawnMind(playerBaseX, playerBaseZ);
        InitializePhysicsAndMath(playerBaseX, playerBaseZ);
        InitializeHospitalAndRunicProsthetics();
        InitializeWorkOrdersAndClimate();
        InitializeEcologyBridge();
        InitializeMindBridge();
        InitializeClusterCollapseAndAutoConvert();
        InitializeDynamicPerspectiveAndGroundedWorld();
        InitializeMultiverseEconomy();
        InitializePlanetaryCollision();

        _cameraController.HeroRig?.ApplyRunicGraftAndAlchemy(
            Chimera.Core.Micro.Anatomy.RunicAugmentationKind.DwarvenClockworkArm,
            Chimera.Core.Micro.Fantasy.FantasySubstanceKind.CinderTincture,
            0.85f);
    }
}
