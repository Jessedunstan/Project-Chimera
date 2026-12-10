namespace Chimera.Core.MathEngine;

/// <summary>
/// Strongly-typed 16-bit identifier for universal simulation sliders.
/// Guarantees zero heap allocation, fast O(1) array/switch lookups, and deterministic serialization.
/// Grouped in blocks of 100 per domain.
/// </summary>
public enum SliderId : ushort
{
    None = 0,

    // --- Physical Materials (1 - 99) ---
    MaterialDensity = 1,
    MaterialRigidity = 2,
    MaterialBrittleness = 3,
    MaterialMalleability = 4,
    MaterialThermalConductivity = 5,
    MaterialSpecificHeatCapacity = 6,
    MaterialMeltingPoint = 7,
    MaterialBoilingPoint = 8,
    MaterialFrictionCoefficient = 9,
    MaterialTensileYield = 10,

    // --- Biology & Generational Physiology (100 - 199) ---
    BioBodySize = 100,
    BioMetabolicRate = 101,
    BioBioluminescenceIntensity = 102,
    BioChromaticAdaptationRate = 103,
    BioCaloricIntakeRatio = 104,
    BioGenerationalGrowthFactor = 105,
    BioMutationRate = 106,
    BioActivityLevel = 107,
    BioBaseMass = 108,
    BioHypertrophicPenaltyCoeff = 109,

    // --- Thermodynamics & Spell Reaction Matrix (200 - 299) ---
    ThermoTemperatureDelta = 200,
    ThermoForceVectorX = 201,
    ThermoForceVectorY = 202,
    ThermoForceVectorZ = 203,
    ThermoAcousticDamping = 204,
    ThermoNeuralDisruption = 205,
    ThermoPhotonicFlux = 206,
    ThermoAmbientHumidity = 207,
    ThermoFuel = 208,
    ThermoOxidant = 209,
    ThermoThermalInertia = 210,
    ThermoCombustionActivationEnergy = 211,

    // --- Social Opinion & Ideological Math (300 - 399) ---
    SocialReligiousCompatibility = 300,
    SocialClanFeudScore = 301,
    SocialSportsRivalryAlignment = 302,
    SocialNeuroticismEvaluator = 303,
    SocialDevotionEvaluator = 304,
    SocialTribalismEvaluator = 305,
    SocialIronWillEvaluator = 306,
    SocialOpinionBaseline = 307,
    SocialDecayedMemorySum = 308,
    SocialMoodBreakMinorThreshold = 309,
    SocialMoodBreakMajorThreshold = 310,
    SocialMoodBreakExtremeThreshold = 311,
    MicroMoodHungerRate = 312,
    MicroMoodRestExhaustionRate = 313,
    MicroMoodJoyDepletionRate = 314,

    // --- Autonomous Ecology & Environmental Hazards (400 - 499) ---
    EcologyFearScore = 400,
    EcologyAggressionScore = 401,
    EcologyTerritorialDominance = 402,
    EcologyTerritoryFamiliarity = 403,
    EcologyCaloricSatisfaction = 404,
    EcologyPrecycleIntensity = 405,
    EcologyRainCycleHazardIntensity = 406,
    EcologyShelterLockdownRatio = 407,
    EcologySeasonalScarcityFactor = 408,
    EcologyHypothermiaExposure = 409,
    EcologyTrophicBiomassDensity = 410,
    EcologyLineageTier = 411,
    EcologySpineFlexibility = 412,
    EcologySegmentCount = 413,
    EcologyLocomotionAgility = 414,
    EcologyGripFactor = 415,
    EcologyBiteForceMultiplier = 416,
    EcologyScentEmissionRate = 417,
    EcologyAquaticPropulsionForce = 418,
    EcologyBuoyancyFactor = 419,
    EcologySubmersionTolerance = 420,
    EcologyDropbugAmbushRadius = 421,
    EcologyCentipedeShockVoltage = 422,
    EcologyCentipedeCarapaceHardness = 423,
    EcologyVultureWingFlapLift = 424,
    EcologyVultureHarpoonWinchSpeed = 425,
    EcologyScavengerKarmaScore = 426,
    EcologySpearThrowVelocity = 427,

    // --- Macro Geology, Stratigraphy & Subterranean Hydrology (500 - 540) ---
    GeologyAge = 500,
    GeologyTectonicActivity = 501,
    HydrologyAquiferPermeability = 502,
    GeologyGeothermalGradient = 503,
    MaterialMetalTensileMultiplier = 504,
    GeologyMineralVeinAbundance = 505,
    GeologyCavernFrequency = 506,
    HydrologyFlowRate = 507,
    ThermodynamicsAtmosphericConduction = 508,

    // Advanced Anatomy & Engineering Sliders (509 - 514)
    TissueThicknessMultiplier = 509,
    BoneMineralization = 510,
    BleedingRateMultiplier = 511,
    PainTolerance = 512,
    MechanicalFriction = 513,
    FluidPumpCapacity = 514,

    // Minecarts & Subterranean Ecology Sliders (515 - 518)
    RailFrictionCoefficient = 515,
    DerailmentSpeedThreshold = 516,
    FungalGrowthRate = 517,
    NetherCapChillFactor = 518,

    // Syndromes, Moods & Siege Sliders (519 - 526)
    SyndromeIncubationRate = 519,
    SyndromeSeverityMultiplier = 520,
    MetabolicClearanceRate = 521,
    StrangeMoodFrequency = 522,
    ArtifactValueMultiplier = 523,
    MoodInsanityBerserkRatio = 524,
    SiegeEngineTensionForce = 525,
    BallistaPiercingMomentumLoss = 526,

    // Atmospheric Weather, Fluvial Hydrology & Engineering (527 - 533)
    PrecipitationDensity = 527,
    EvilWeatherFrequency = 528,
    FluvialErosionRate = 529,
    DrainageBasinThreshold = 530,
    BridgeOperationSpeed = 531,
    PressurePlateSensitivity = 532,
    StrikerDullingRateModifier = 533,

    // Metallurgy, Brewing, Diplomacy & Procedural Beasts (534 - 540)
    SmeltingReactionRate = 534,
    FluxCatalysisEfficiency = 535,
    FermentationKinetics = 536,
    DwarvenAlcoholDependency = 537,
    CaravanWagonCapacity = 538,
    DiplomaticFrictionRate = 539,
    ProceduralBeastThreat = 540,

    // --- Universal Kinetic Striker & Material Stress (541 - 547) ---
    StrikerMassMultiplier = 541,
    StrikerVelocityMultiplier = 542,
    StrikerSharpnessMultiplier = 543,
    ExcavationShearThresholdModifier = 544,
    AnatomicalShearToughnessModifier = 545,
    StrikerDragMultiplier = 546,
    ShrapnelDispersionMultiplier = 547,

    // --- Physical Combat, Grappling & Fracture (548 - 551) ---
    CombatGrappleStiffness = 548,
    CombatGrappleDamping = 549,
    CombatBiteTorqueMultiplier = 550,
    CombatTwistShearFractureMultiplier = 551,

    // --- Continuous Latent Locomotion & Embodied Tensors (552 - 560) ---
    LocomotionMass = 552,
    LocomotionStrideFrequency = 553,
    LocomotionGroundContactYield = 554,
    LocomotionLatentPhase = 555,
    LocomotionInertialDamping = 556,

    // --- Elven Race, Canopy Culture & Song-Shaped Settlements (600 - 625) ---
    ElvenStature = 600,
    ElvenBodyMassIndex = 601,
    ElvenLegLengthRatio = 602,
    ElvenStrideFroude = 603,
    ElvenGripStrength = 604,
    ElvenLifespanYears = 605,
    ElvenCanopyAffinity = 606,
    ElvenSkyNeed = 607,
    ElvenNatureSanctity = 608,
    ElvenSongShapingPower = 609,
    ElvenBridgeSpanLimit = 610,
    ElvenDwellingSpacing = 611,
    ElvenForageRange = 612,
    ElvenVigilance = 613,
    ElvenGriefSensitivity = 614,
    ElvenTraitVariation = 615,
    ElvenSettlementPopulation = 616,
    ElvenNeedCycleSeconds = 617,
    ElvenNeedRecoveryRatio = 618,
    ElvenTalanWidth = 619,
    ElvenBridgeSagRatio = 620,
    ElvenLanternsPerTalan = 621,
    ElvenLanternGlow = 622,
    ElvenRitualAnthropophagy = 623,
    ElvenMercantileHonesty = 624,
    ElvenSlaveryTolerance = 625,

    // --- Surface Climate: Frost, Snow Line & Alpine Grass (630 - 636) ---
    ClimateSeaLevelMeanTemperature = 630,
    ClimateTemperatureAmplitude = 631,
    ClimateAltitudeExaggeration = 632,
    ClimateFrostOnsetAboveFreezing = 633,
    ClimateDeepFrostBelowFreezing = 634,
    ClimateSnowHoldSlope = 635,
    ClimateSnowShedSlope = 636,

    // --- Anatomical Combat: Natural Weapons, Bleeding, Respawn (640 - 645) ---
    CombatNaturalWeaponMassFraction = 640,
    CombatNaturalStrikeSpeed = 641,
    CombatClottingTime = 642,
    CombatBloodVolumePerBodyMass = 643,
    CombatHumanoidBodyMass = 644,
    CombatHeroRespawnDelay = 645,

    // --- Faith Power Reservoir: Devotion, Prayer, Sacrifice, Blessings, Ritual (740 - 758) ---
    FaithDevotionPowerRate = 740,
    FaithPrayerPowerRate = 741,
    FaithDecayHalfLife = 742,
    FaithSacrificePowerCeiling = 743,
    FaithSacrificeValueScale = 744,
    FaithSacrificeValuePerKg = 745,
    FaithBlessingMinimumSpend = 746,
    FaithBlessingSpendFraction = 747,
    FaithBlessingStrengthScale = 748,
    FaithSerenityMaxMoodPoints = 749,
    FaithSerenityHalfLife = 750,
    FaithSerenityDuration = 751,
    FaithMendingMaxFraction = 752,
    FaithPrayerSessionDuration = 753,
    FaithAltarReach = 754,
    FaithBelieverDevotionMin = 755,
    FaithBelieverDevotionMax = 756,
    FaithRitualAskThreshold = 757,
    FaithSerenityMoodNeed = 758,

    // --- Voice-to-Sim: Synonym & Entity Resolver, Colonist Talk (720 - 726) ---
    VoiceAmbiguityMargin = 720,
    VoiceMinimumConfidence = 721,
    VoiceTypoPenaltyPerEdit = 722,
    VoiceCharactersPerTypoEdit = 723,
    VoiceQueryCoverageWeight = 724,
    VoiceColonistTalkDistance = 725,
    VoiceHumanizerTimeout = 726,

    // --- World Generation & Chunk Streaming (700 - 719) ---
    SoilBareRockBelowFreezing = 700,
    StreamingChunkLoadsPerTick = 701,
    StreamingChunkUnloadsPerTick = 702,
    StreamingSurfaceBandMargin = 703,
    StreamingOffBandVerticalWeight = 704,
    TeleportPrewarmRadiusChunks = 705,
    TeleportPrewarmMaxFrameWaitMs = 706,

    // --- Combat 2: Tissue Thickness, Wound Healing (646 - 659) ---
    CombatSkinThicknessFraction = 646,
    CombatFatThicknessFraction = 647,
    CombatMuscleThicknessFraction = 648,
    CombatBoneThicknessFraction = 649,
    CombatWoundHealTime = 650,
    CombatBloodRecoveryTime = 651,
    CombatCardiacOutput = 652,
    CombatJointMassCoupling = 653,
    CombatHeroStartBandages = 654,
    CombatStrikeSpeedSpread = 655,
    CombatMaxGlancingAngle = 656,
    CombatExertionCardiacFactor = 657,
    CombatExertionSeconds = 658,

    // --- Cavern Ecology: Lizard Camouflage Concealment & Hazard Den Trips (790 - 798) ---

    // --- Cavern Ecology: Lizard Camouflage Concealment & Hazard Den Trips (790 - 805) ---

    // --- Cavern Ecology: Lizard Camouflage Concealment & Hazard Den Trips, Storm Water (790 - 805) ---

    // --- Cavern Ecology: Lizard Camouflage Concealment & Hazard Den Trips, Storm Water (790 - 807) ---

    // --- Cavern Ecology: Lizard Camouflage Concealment & Hazard Den Trips, Storm Water (790 - 808) ---
    EcologyCamouflageConcealThreshold = 790,
    EcologyCamouflageStillSpeed = 791,
    EcologyDenMoveSpeed = 792,
    EcologyDenArrivalRadius = 793,
    EcologyDenMinimumUrgency = 794,
    EcologyDenRepathTicks = 795,
    EcologyDenSearchRadius = 796,
    EcologyDenMaxRoofHeight = 797,
    EcologyDenMinEnclosedSides = 798,

    // --- Surface Look: Rock, Exposed Ore, Grass Detail, Clouds, Water (680 - 694) ---

    // --- Surface Look: Rock, Exposed Ore, Grass Detail, Clouds, Water, Ground Tone, Shade Light (680 - 697) ---

    // --- Surface Look: Rock, Exposed Ore, Grass Detail, Clouds, Water, Ground Tone, Shade Light, Haze (680 - 699) ---
    TerrainRockPatinaRed = 680,
    TerrainRockPatinaGreen = 681,
    TerrainRockPatinaBlue = 682,
    TerrainRockPatinaCoverage = 683,
    TerrainRockBrightness = 684,
    TerrainRockStrataContrast = 685,
    TerrainRockCreviceShade = 686,
    TerrainRockReliefStrength = 687,
    TerrainOreSurfaceWeathering = 688,
    TerrainGrassDetailStrength = 689,
    TerrainGrassDetailRange = 690,
    TerrainGrassBladeFrequency = 691,
    CloudHorizonFadeLowElevation = 692,
    CloudHorizonFadeHighElevation = 693,
    WaterSkyReflectionStrength = 694,

    // --- Elves part 2: Stair, Births and Deaths, Speech (660 - 679) ---
    ElvenStairTreadLength = 660,
    ElvenYearsPerHour = 661,
    ElvenStarvationDeathHours = 662,
    ElvenBirthIntervalYears = 663,
    ElvenBirthMinSatiety = 664,
    ElvenSpeechRange = 665,
    ElvenGroundForageYield = 667,
    ElvenMaturityYears = 668,
    ElvenNewbornStatureFraction = 669,

    // --- Colonist Jobs: Idle Rest (760 - 769) ---
    ColonistIdleRestSeconds = 760,

    TerrainSurfaceToneVariation = 695,
    TerrainDampPatchShade = 696,
    SurfaceShadeSkyLightShare = 697,


    EcologyStormBuildUpRate = 799,
    EcologyStormDrainRate = 800,
    EcologyStormCloudThreshold = 801,
    EcologyStormStartBudget = 802,
    EcologyStormMaxBudget = 803,
    EcologyHomeReturnTimeoutTicks = 804,
    EcologyDenSearchMaxCells = 805,

    // --- Lineage Evolution: population genetics over centuries (830 - 845) ---
    EvolutionSpanYears = 830,
    EvolutionSelectionStrength = 831,
    EvolutionSelectionWidth = 832,
    EvolutionOptimumShift = 833,
    EvolutionNeutralTemperatureK = 834,
    EvolutionTemperatureSpanK = 835,
    EvolutionAltitudeSpanM = 836,
    EvolutionGenerationLifespanFraction = 837,
    EvolutionDwarfLifespanYears = 838,
    EvolutionEffectivePopulation = 839,
    EvolutionMigrationRate = 840,
    EvolutionContactDistanceM = 841,
    EvolutionAtavismReactivationRate = 842,
    EvolutionAtavismCost = 843,
    EvolutionDwarfHoldCount = 844,
    EvolutionDwarfHoldRingRadiusM = 845,

    // --- Pre-Play History: rise and fall of realms over 2,000+ years (810 - 826) ---

    // --- Pre-Play History: rise and fall of realms over 2,000+ years (810 - 829) ---
    HistorySpanYears = 810,
    HistoryDetailWindowYears = 811,
    HistoryGrowthRate = 812,
    HistoryCarryingCapacity = 813,
    HistoryFoundingPopulationFraction = 814,
    HistoryFamineChance = 815,
    HistoryFamineLossFraction = 816,
    HistoryPlagueChanceAtCapacity = 817,
    HistoryPlagueLossFraction = 818,
    HistoryWarLossFraction = 819,
    HistoryCollapsePopulationFraction = 820,
    HistoryStabilityShockFactor = 821,
    HistoryStabilityRecovery = 822,
    HistorySchismStabilityFloor = 823,
    HistoryMeanReignYears = 824,
    HistoryMeanRuinsYears = 825,
    HistorySuccessorCapitalDrift = 826,

    // --- Pledged Companions: Oath, Opinion Events & Settlement Habitation (890 - 909) ---
    CompanionRosterCapacity = 890,
    CompanionsPledgedAtStart = 891,
    CompanionOpinionBaseline = 892,
    CompanionPledgeBaseThreshold = 893,
    CompanionPledgePersonalityWeight = 894,
    CompanionPledgeTraitWeight = 895,
    CompanionOathBreakThreshold = 896,
    CompanionOathBreakSeconds = 897,
    CompanionOpinionChitchat = 898,
    CompanionOpinionDeepTalk = 899,
    CompanionOpinionKindWords = 900,
    CompanionOpinionSlighted = 901,
    CompanionOpinionInsulted = 902,
    CompanionOpinionSocialFight = 903,
    CompanionOpinionBlessed = 904,
    CompanionOpinionMended = 905,
    CompanionOpinionHeroDefended = 906,
    CompanionOpinionWitnessedDeath = 907,
    CompanionNeedSeekThreshold = 908,
    CompanionWalkSpeed = 909,

    // --- Foveated Detail: gaze-cone and angular-velocity mesh detail priority (910 - 925) ---

    // --- Foveated Detail: gaze-cone and angular-velocity mesh detail priority (910 - 926) ---
    FoveaDetailEnabled = 910,
    FoveaConeHalfAngle = 911,
    FoveaAcuityHalfEccentricity = 912,
    FoveaLevel1MinAcuity = 913,
    FoveaHysteresisMarginAngle = 914,
    FoveaHysteresisPixelMargin = 915,
    FoveaSaccadeSpeed = 916,
    FoveaFastTravelSpeed = 917,
    FoveaSettleTime = 918,
    FoveaLevel0Budget = 919,
    FoveaLevel1Budget = 920,
    FoveaLevel0MinPixelsPerVoxel = 921,
    FoveaLevel1MinPixelsPerVoxel = 922,
    FoveaCoarseResidualScale = 923,
    FoveaReselectInterval = 924,
    FoveaMaxRemeshPerSelect = 925,

    // --- Mobile Voxel Platforms: Giant Crabs, Ships, Airships (850 - 869) ---
    MobilePlatformGravity = 850,
    MobileHullWaterDrag = 851,
    MobileBuoyancySampleCount = 852,
    MobileHullContactSpacing = 853,
    CrabLegCount = 854,
    CrabLegLengthRatio = 855,
    CrabStrideRatio = 856,
    CrabFroudeNumber = 857,
    CrabDutyFactor = 858,
    CrabBodyClearanceRatio = 859,
    CrabMaxDeckTilt = 860,
    NomadWaypointCount = 861,
    NomadLegDistanceStrides = 862,
    NomadFatiguePerSecond = 863,
    NomadRecoveryPerSecond = 864,
    NomadRestThreshold = 865,
    NomadResumeThreshold = 866,

    CombatPinnedWallGap = 659,

    // --- Builder Crew: Scaffolds and Quarry Supply Loop (870 - 874) ---
    BuilderReachAboveFeet = 870,
    BuilderScaffoldsEnabled = 871,
    BuilderQuarryEnabled = 872,
    BuilderQuarrySearchRadius = 873,
    BuilderNoSourceRetryCycles = 874,

    // --- Grapple Hook and Surface-Friction Climbing (950 - 969) ---
    GrappleHookMass = 950,
    GrappleLaunchSpeed = 951,
    GrappleMaxRopeLength = 952,
    GrappleRopeBreakingStrength = 953,
    GrappleTineWidth = 954,
    GrappleTineWedgeSlope = 955,
    GrappleTineLength = 956,
    GrappleTineCount = 957,
    GrappleMinBiteDepth = 958,
    GrappleBounceRestitution = 959,
    GrappleArmPower = 960,
    GrappleMaxHandSpeed = 961,
    GrappleHookDragArea = 962,
    ClimbGripNormalForce = 963,
    ClimbMaxSpeed = 964,
    ClimbFallGripRatio = 965,
    ClimbStaminaSeconds = 966,
    ClimbStaminaRecoverySeconds = 967,

    HistoryCapitalMinSpacing = 827,
    HistoryWarChance = 828,
    HistorySurvivorFraction = 829,

    EvolutionTemperatureWeight = 846,
    EvolutionAltitudeWeight = 847,
    EvolutionHazardWeight = 848,
    EvolutionFoodWeight = 849,

    // --- Lineage Evolution: creature lineage (970 - 979) ---
    EvolutionLizardLifespanYears = 970,
    EvolutionLizardGeneRange = 971,
    EvolutionEffectiveToCensusRatio = 972,

    ElvenCanopyFoodPerTree = 670,
    ElvenCanopyFoodRegrowHours = 671,
    ElvenGroundFoodRatio = 672,
    ElvenGroundFoodRegrowHours = 673,

    // --- Human Castles: site, plan and builders (930 - 949) ---
    HumanCastleEnabled = 930,
    HumanCastlePopulation = 931,
    HumanCastleWardAreaPerPerson = 932,
    HumanCastleKeepAreaPerPerson = 933,
    HumanCastleKeepFloors = 934,
    HumanCastleKeepFloorHeight = 935,
    HumanCastleWallHeight = 936,
    HumanCastleWallThickness = 937,
    HumanCastleMerlonWidth = 938,
    HumanCastleCrenelGapWidth = 939,
    HumanCastleTowerSize = 940,
    HumanCastleTowerExtraHeight = 941,
    HumanCastleGateWidth = 942,
    HumanCastleGateHeight = 943,
    HumanCastleSiteMinDistance = 944,
    HumanCastleDefensibilityWeight = 945,
    HumanCastleWaterWeight = 946,
    HumanCastleWalkSpeed = 947,
    HumanCastleCarryCapacity = 948,
    HumanCastleMasonSecondsPerVoxel = 949,

    TerrainAerialHazeMax = 698,
    TerrainAerialHazeDensity = 699,

    GrappleRopeStretchAtBreak = 968,

    StreamingGenerationThreads = 707,

    // --- Pre-Play History: voxel ruins of fallen realms (980 - 988) ---
    RuinAreaPerPerson = 980,
    RuinMinHalfSize = 981,
    RuinMaxHalfSize = 982,
    RuinOriginalWallHeight = 983,
    RuinWallLossPerCentury = 984,
    RuinMaxVoxels = 985,
    RuinTimberLifetimeYears = 986,
    RuinSiteMargin = 987,
    RuinsPerWorldCap = 988,

    EcologyDenStartRetryTicks = 806,
    EcologyDenSearchCellsPerTick = 807,

    CrabDeckWidth = 867,
    CrabDeckLength = 868,
    CrabSpawnAtStart = 869,

    BuilderQuarryGiveUpFactor = 876,
    BuilderStockpileDrySearchRadius = 877,

    ElvenNeedUrgencyFloor = 674,
    ElvenNightSongDrainRatio = 675,
    ElvenBirthFoodMealsPerElf = 676,

    EcologyStormStaticWindowSeconds = 808,

    FoveaBudgetHoldMargin = 926,

    // --- NPC economy: markets, merchants, plots (1030 - 1049) ---
    MarketProductionValuePerPerson = 1030,
    MarketConsumptionValuePerPerson = 1031,
    MarketPriceElasticity = 1032,
    MarketPriceFloorFactor = 1033,
    MarketPriceCeilingFactor = 1034,
    MarketSpoilagePerYear = 1035,
    MarketCoinPerPerson = 1036,
    MarketPeoplePerMerchant = 1037,
    MarketTradeRadius = 1038,
    MarketLandSampleRadius = 1039,
    MarketMineSampleDepth = 1040,
    MerchantStartCapital = 1041,
    MerchantCarryCapacityKg = 1042,
    MerchantTravelSpeed = 1043,
    MerchantTransportCostPerKgKm = 1044,
    MerchantUpkeepPerYear = 1045,
    MerchantPlotPrice = 1046,
    MerchantCloseAfterLossYears = 1047,
    MarketHistoryStepsPerYear = 1048,
    MarketCoastPostPopulationShare = 1049,

    // --- Tree felling: chop notches, structural fall, push by big bodies, fluid displacement (1010 - 1016) ---
    TreeFellMaxBodyVoxels = 1010,
    TreeCanopyReachCells = 1011,
    TreePileSearchCells = 1012,
    TreeFallMaxSeconds = 1013,
    TreeFluidDisplaceSearchCells = 1014,
    TreeSectionMaxCells = 1015,
    TreeSplashFullEnergyJoules = 1016,

    // --- Sailing sky island: free Malachor V island, sail, helm, collision (1070 - 1088) ---
    SkyIslandMaxRadius = 1070,
    SkyIslandMaxKeelDepth = 1071,
    SkyIslandSailWidth = 1072,
    SkyIslandSailHeight = 1073,
    SkyIslandSailDragCoefficient = 1074,
    SkyIslandHullDragCoefficient = 1075,
    SkyIslandFieldDragAlong = 1076,
    SkyIslandFieldDragAcross = 1077,
    SkyIslandVerticalDamping = 1078,
    SkyIslandMaxRudderDegrees = 1079,
    SkyIslandAnchorDragFactor = 1080,
    SkyIslandSkyCurrentSpeed = 1081,
    SkyIslandGroundClearance = 1082,
    SkyIslandSpawnSearchRings = 1083,
    SkyIslandHelmReach = 1084,
    SkyIslandHelmSailRate = 1085,
    SkyIslandHelmRudderRate = 1086,
    SkyIslandRideDriftBound = 1087,
    SkyIslandSailHeadroom = 1088,

    // --- Voxel block face look: built blocks, leaves, bark (1110 - 1129) ---
    VoxelLookFaceVariation = 1110,
    VoxelLookEdgeDarkening = 1111,
    VoxelLookEdgeWidth = 1112,
    VoxelLookFoliageGapShade = 1113,
    VoxelLookBarkGrainStrength = 1114,
    VoxelLookMicroCellsPerMetre = 1115,
    VoxelLookDetailRange = 1116,
}
