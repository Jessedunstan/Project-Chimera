using Godot;
using Chimera.Core.Macro.Acoustics;
using Chimera.Core.Macro.Granular;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Macro.Mechanisms;
using Chimera.Core.Macro.Minecarts;
using Chimera.Core.Macro.Interiors;
using Chimera.Core.Macro.Thermodynamics;
using Chimera.Core.Construction;
using Chimera.Core.Micro.AI;
using Chimera.Core.Micro.Anatomy;
using Chimera.Core.Micro.Mental;
using Chimera.Core.Micro.Needs;
using Chimera.Core.Micro.Psychology;
using Chimera.Core.Navigation;
using Chimera.Core.Physics;
using Chimera.Core.Physics.Hydrology;
using Chimera.Core.Voxels;
using Chimera.Presentation.Godot.Voxel;
using Chimera.Staging.GranularMechanics;
using SVector3 = System.Numerics.Vector3;

namespace Chimera.Presentation.Godot.World;

/// <summary>
/// Game start: the shelter mechanisms, the machinery, the simulation grids, the shafts and the minecart rail circuit.
/// </summary>
public partial class MainWorld
{
    /// <summary>Makes the colonist systems, the timber joints, the mechanical devices, the spore light, the anvil and the track switch.</summary>
    private void InitializeColonistAndShelterMechanisms(int shelterX, int shelterY, int shelterZ)
    {
        // Colonist Humanoid Pawn (RimWorld Micro-Psychology & 3D Voxel Rig)
        _colonistNeeds = new PawnNeedTracker(entityId: 201);
        _colonistHealth = PawnHealthSet.CreateFresh();
        _colonistMental = new AdvancedMentalBreakSystem();
        _colonistJobDriver = new PawnJobDriver3D();
        // The simulation worker steps the job driver, the flora engine and the stockpile: one owner thread.
        _colonistJobDriver.FloraEngine = _cavernFloraEngine;
        // The colonist rests at a stroll or need goal (and backs off after a failed path) before the next request.
        _colonistJobDriver.IdleRestTicks = (ulong)(_commandLineSliderBank.GetSliderValue(Chimera.Core.MathEngine.SliderId.ColonistIdleRestSeconds)
                                                   * Chimera.Core.Common.SimulationConstants.MicroTicksPerSecond);
        _colonistJobDriver.Stockpile = _constructionStockpile;
        _colonistJobDriver.FoodContainer = _shelterStorageCrate;
        _colonistJobDriver.BedPool = _colonistLogistics?.BedPool;
        if (_colonistLogistics != null) _colonistLogistics.FloraEngine = _cavernFloraEngine;
        _colonistVisualThought = ColonistVisualThoughtEngine.CreateDefault(201, new SVector3(shelterX + 2, shelterY + 2.2f, shelterZ + 2));
        _timberCrossBeam = StructuralTimberFramingEngine.CreateJoint(new SVector3(shelterX - 2, shelterY + 3, shelterZ - 2), FramingJointKind.HorizontalCrossBeam, MaterialId.WoodOak, isGrounded: false, spanMeters: 3.0f);
        _kneeBraceJoint = StructuralTimberFramingEngine.CreateJoint(new SVector3(shelterX - 2, shelterY + 2, shelterZ - 2), FramingJointKind.DiagonalKneeBrace, MaterialId.WoodOak, isGrounded: true, spanMeters: 1.4f);
        _keystoneArchJoint = StructuralTimberFramingEngine.CreateJoint(new SVector3(shelterX - 3, shelterY + 4, shelterZ + 2), FramingJointKind.VoussoirArchKeystone, MaterialId.RockGranite, isGrounded: false, spanMeters: 4.0f);
        _entrancePressurePlate = RunicMechanicalNetworkEngine.CreateDevice(new SVector3(shelterX + 2, shelterY, shelterZ + 5), MechanicalDeviceKind.PressurePlate, MaterialId.RockGranite, linkedTargetIndex: 1, thresholdMassKg: 45.0f);
        _perimeterSpikeTrap = RunicMechanicalNetworkEngine.CreateDevice(new SVector3(shelterX + 2, shelterY, shelterZ + 6), MechanicalDeviceKind.SprungSpikeTrap, MaterialId.MetalSteel);
        _defenseLever = RunicMechanicalNetworkEngine.CreateDevice(new SVector3(shelterX + 3, shelterY + 1, shelterZ + 5), MechanicalDeviceKind.LeverActuator, MaterialId.MetalBronze, linkedTargetIndex: 1);
        _activeSporeEmitterCount = 0;
        _sporeLightAnchorPos = new SVector3(shelterX - 1.5f, shelterY + 1.6f, shelterZ + 2.5f);
        _sporeBioluminescentLight = new OmniLight3D
        {
            Name = "SporeBioluminescenceLight",
            Position = new Vector3(_sporeLightAnchorPos.X, _sporeLightAnchorPos.Y, _sporeLightAnchorPos.Z),
            LightColor = new Color(0.12f, 0.58f, 0.72f),
            LightEnergy = 2.8f,
            OmniRange = 5.5f,
            OmniAttenuation = 1.0f,
            ShadowEnabled = false
        };
        AddChild(_sporeBioluminescentLight);
        _anvilInscription = RunicAnvilInscriptionEngine.CreateInscription(301, DwarvenRuneKind.RuneOfCleaving, new SVector3(shelterX + 1, shelterY + 1, shelterZ + 1));
        RunicAnvilInscriptionEngine.DeliverKineticStrike(ref _anvilInscription, 155.0f);
        RunicAnvilInscriptionEngine.DeliverKineticStrike(ref _anvilInscription, 160.0f);
        RunicAnvilInscriptionEngine.DeliverKineticStrike(ref _anvilInscription, 150.0f);
        RunicAnvilInscriptionEngine.DeliverKineticStrike(ref _anvilInscription, 165.0f);
        _shelterTrackSwitch = MinecartTrackSwitchingEngine.CreateSwitch(shelterX + 4, shelterY, shelterZ + 6, TrackSwitchDirection.TurnoutDivergent, BrakeRailKind.FrictionBrakeHeavy, linkedDeviceId: 2);
        var testCart = new DfMinecart(1, 100, emptyMassKg: 250.0f, cargoMassKg: 50.0f, new SVector3(shelterX + 4, shelterY, shelterZ + 6), new SVector3(6.0f, 0.0f, 0.0f));
        MinecartTrackSwitchingEngine.ApplyBrakeRailRetardation(ref _shelterTrackSwitch, ref testCart, 0.4f);
    }

    /// <summary>Makes the cable hoist, gears, steam vent and acoustics, and seeds the small physics simulation grids.</summary>
    private void InitializeShelterMachineryAndSimulationGrids(int shelterX, int shelterY, int shelterZ)
    {
        _shelterCableHoist = new CableHoistDescriptor
        {
            HoistId = 1,
            HeadframeSheavePos = new SVector3(shelterX + 4, shelterY + 8, shelterZ + 6),
            DrumRadiusMeters = 0.45f,
            MaxCableLengthMeters = 120.0f,
            CounterweightMassKg = 150.0f,
            CableMaterial = CableMaterialKind.BraidedSteelWire,
            CrossSectionDiameterMm = 18,
            GearRatio = 12
        };
        _shelterCableHoistState = new CableHoistRuntimeState
        {
            HoistId = 1,
            AttachedCartId = 101,
            ActiveCableLengthMeters = 15.0f,
            CurrentSpeedMps = 0.0f,
            CableTensionNewtons = 2450.0f,
            BrakeState = HoistBrakeState.Disengaged,
            SafetyDogsArmed = 1
        };
        _shelterGearAssembly = DwarvenGearAssemblyEngine.CreateAssembly(
            new SVector3(shelterX + 3, shelterY + 1, shelterZ + 3),
            gearRatio: 2.5f,
            material: MaterialId.MetalBronze,
            axleDiameterM: 0.05f,
            efficiency: 0.98f,
            startEngaged: true);
        DwarvenGearAssemblyEngine.StepGearKinetics(ref _shelterGearAssembly, 120.0f, 350.0f);
        _shelterSteamVent = GeothermalSteamVentEngine.CreateVent(
            new SVector3(shelterX + 5, shelterY, shelterZ - 4),
            initialPressureKPa: 1840.0f,
            temperatureKelvin: 480.0f,
            reliefThresholdKPa: 2000.0f,
            material: MaterialId.RockBasalt,
            connectTurbine: true);
        GeothermalSteamVentEngine.StepSteamKinetics(ref _shelterSteamVent, rechargePressureRateKPaPerSec: 60.0f);
        _shelterAcoustics = SubterraneanAcousticResonanceEngine.CreateChamber(
            new SVector3(shelterX, shelterY, shelterZ),
            volumeM3: 1450.0f,
            boundaryAreaM2: 820.0f,
            nearestWallDistanceM: 22.0f,
            throatAreaM2: 5.5f,
            throatNeckLengthM: 3.5f,
            rockMaterial: MaterialId.RockGranite);
        SubterraneanAcousticResonanceEngine.StepAcousticKinetics(ref _shelterAcoustics, 78.0f);
        _volumetricAcoustics = new VolumetricAcousticWaveEngine(16, 16, 16, cellSizeMeters: 1.0f);
        for (int vy = 0; vy < 16; vy++)
        {
            for (int vz = 0; vz < 16; vz++)
            {
                _volumetricAcoustics.SetSolidObstacle(0, vy, vz, mediumType: 1, absorptionCoeff: 0.02f, materialId: (ushort)MaterialId.RockGranite);
                _volumetricAcoustics.SetSolidObstacle(15, vy, vz, mediumType: 1, absorptionCoeff: 0.02f, materialId: (ushort)MaterialId.RockGranite);
            }
        }
        for (int vx = 0; vx < 16; vx++)
        {
            for (int vz = 0; vz < 16; vz++)
            {
                _volumetricAcoustics.SetSolidObstacle(vx, 0, vz, mediumType: 1, absorptionCoeff: 0.02f, materialId: (ushort)MaterialId.RockGranite);
                _volumetricAcoustics.SetSolidObstacle(vx, 15, vz, mediumType: 1, absorptionCoeff: 0.02f, materialId: (ushort)MaterialId.RockGranite);
            }
        }
        _volumetricAcoustics.InjectImpulse(8, 8, 8, amplitudePa: 60.0f);
        for (int gx = 4; gx <= 12; gx++)
        {
            for (int gz = 4; gz <= 12; gz++)
            {
                _geothermalGeyserEngine.SetCell(gx, 1, gz, new GeothermalGeyserCellState((ushort)MaterialId.RockBasalt, 1, 7, 395));
            }
        }
        _thermalThermodynamicsEngine.SetVoxel(8, 1, 8, new ThermodynamicCellState((ushort)MaterialId.LiquidMagma, 1400.0f, isSolid: false, isFluid: true));
        _thermalThermodynamicsEngine.SetVoxel(8, 2, 8, new ThermodynamicCellState((ushort)MaterialId.LiquidWater, 280.0f, isSolid: false, isFluid: true));
        for (int px = 0; px < 16; px++)
        {
            for (int pz = 0; pz < 16; pz++)
            {
                _universalPhysicsEngine.SetCell(px, 0, pz, new UniversalCellState((ushort)MaterialId.RockGranite, UniversalCellPhase.Solid, UniversalCellState.MaxMass, 290));
            }
        }
        _universalPhysicsEngine.SetCell(8, 5, 8, new UniversalCellState((ushort)MaterialId.LiquidWater, UniversalCellPhase.Liquid, UniversalCellState.MaxMass, 293));
        _universalPhysicsEngine.SetCell(8, 4, 8, new UniversalCellState((ushort)MaterialId.LiquidWater, UniversalCellPhase.Liquid, UniversalCellState.MaxMass, 293));
        _microSeismicEngine.AddSensor(new RunicResonatorSensor(new System.Numerics.Vector3(8, 2, 8)));

        InitializeFluvialHydrologyFromWorld(shelterX, shelterY, shelterZ);
    }

    /// <summary>Registers the chunk portals and the vertical shafts below the shelter.</summary>
    private void InitializeNavigationPortalsAndShafts(int shelterY)
    {
        _chunkPortalGraph.RegisterPortal(
            portalId: 1,
            source: new ChunkCoord(0, 0, 0),
            adjacent: new ChunkCoord(0, -1, 0),
            localX: 8, localY: 0, localZ: 8,
            flags: PortalTraversabilityFlags.Walkable | PortalTraversabilityFlags.VerticalShaftOrLadder,
            passageWidth: 2,
            internalCost: 16);
        _chunkPortalGraph.RegisterPortal(
            portalId: 2,
            source: new ChunkCoord(0, -1, 0),
            adjacent: new ChunkCoord(1, -1, 0),
            localX: 15, localY: 4, localZ: 8,
            flags: PortalTraversabilityFlags.Walkable,
            passageWidth: 3,
            internalCost: 14);
        var shelterShaft = VerticalShaftDescriptor.Create(
            shaftId: 1,
            bottomY: (int)shelterY - 16,
            topY: (int)shelterY,
            centerX: 8,
            centerZ: 8,
            width: 2,
            modality: VerticalShaftModality.Ladder,
            atmosphere: ShaftAtmosphereState.ClearAir);
        _verticalShaftRouter.RegisterShaft(in shelterShaft);
        var cavernChute = VerticalShaftDescriptor.Create(
            shaftId: 2,
            bottomY: (int)shelterY - 48,
            topY: (int)shelterY - 16,
            centerX: 8,
            centerZ: 8,
            width: 2,
            modality: VerticalShaftModality.GravityChuteWaterBrake,
            atmosphere: ShaftAtmosphereState.ClearAir,
            waterCushionDepth: 2);
        _verticalShaftRouter.RegisterShaft(in cavernChute);
        var deepCavernHoist = VerticalShaftDescriptor.Create(
            shaftId: 3,
            bottomY: (int)shelterY - 80,
            topY: (int)shelterY - 48,
            centerX: 8,
            centerZ: 8,
            width: 3,
            modality: VerticalShaftModality.MechanicalHoist,
            atmosphere: ShaftAtmosphereState.ClearAir,
            hoistSpeed: 4.5f);
        _verticalShaftRouter.RegisterShaft(in deepCavernHoist);
        VerticalShaftTransitEngine.EvaluateTransit(
            in shelterShaft, VerticalTransitDirection.Ascending, 80.0f, out _shelterShaftTransit);
    }

    /// <summary>Sets the talus slope, the avalanche telemetry and the granular physics baselines.</summary>
    private void InitializeTalusAndGranularPhysics(int shelterY)
    {
        _shelterTalusSlope = new TalusSlopeApronDescriptor
        {
            ApronIdentifier = 1337u,
            ApexCellIndex = 0,
            ToeCellIndex = 5,
            ToeElevationMeters = shelterY,
            TotalStoredVolumeM3 = 18.5f,
            ApronLengthMeters = 5.0f,
            SettledReposeAngleDeg = 36.5f
        };
        _shelterAvalancheTelemetry = new AvalancheTelemetry
        {
            TotalDisplacedVolumeM3 = 4.2f,
            PeakKineticImpactForceN = 1240.0f,
            MeanSlumpVelocityMps = 1.85f,
            ActiveAvalancheCells = 2,
            TalusApronCount = 1
        };

        // GranularAvalanchePhysicsEngine evaluation & MohrCoulombSolver baseline
        float critAngleDelta = GranularAvalanchePhysicsEngine.CalculateCriticalReposeElevationDelta(36.5f);
        float baselineImpactForce = GranularAvalanchePhysicsEngine.CalculateKineticImpactForceNewtons(1.85f);
        _shelterAvalancheTelemetry.PeakKineticImpactForceN = baselineImpactForce;

        // KineticSievingKernel: initial Brazil Nut segregation rate for quarry rubble
        float initialSieveRate = KineticSievingKernel.ComputeVerticalSegregationVelocity(
            particleDiameterMm: 80.0f,
            meanBedDiameterMm: 12.0f,
            vibrationalAccelerationMs2: 12.0f,
            bedPackingFraction01: 0.60f);
    }

    /// <summary>Prepares the rail trench, adds the mechanical presenter and builds the minecart rail circuit.</summary>
    private void InitializeMechanicalPowerAndRailCircuit(int playerBaseX, int playerBaseZ)
    {
        // 8b. Initialize DF Mechanical Power Grid & Minecart Circuit + Apex Ecology Multi-Limb Rigs + Runic Grafts
        int mechY = _stratigraphy.GetSurfaceElevation(playerBaseX - 8, playerBaseZ + 4) + 1;

        // Level & excavate solid stone ballast trench for the 8x8 railway circuit (headroom clearance = 3 voxels)
        int trackMinX = playerBaseX - 8 - 1;
        int trackMaxX = playerBaseX - 8 + 7;
        int trackMinZ = playerBaseZ + 4 - 1;
        int trackMaxZ = playerBaseZ + 4 + 7;
        for (int tx = trackMinX; tx <= trackMaxX; tx++)
        {
            for (int tz = trackMinZ; tz <= trackMaxZ; tz++)
            {
                // Solid stone foundation beneath tracks + auto-grounded stone plinth down to sloped hillside (Hook #1)
                _voxelWorld.SetVoxel(tx, mechY - 1, tz, Chimera.Core.Voxels.Voxel.CreateArchitectural(MaterialId.RockGranite));
                VoxelShelterBuilder.GroundFoundationColumn(_voxelWorld, tx, mechY - 1, tz, MaterialId.RockGranite, maxDepth: 12);
                // Excavate 3 open-air clearance voxels above ballast bed
                for (int ty = mechY; ty <= mechY + 3; ty++)
                {
                    _voxelWorld.SetVoxel(tx, ty, tz, default(Chimera.Core.Voxels.Voxel));
                }
            }
        }

        _mechanicalPresenter = new MechanicalAndMinecartPresenter { Name = "MechanicalAndMinecartPresenter" };
        _mechanicalPresenter.VoxelWorld = _voxelWorld;
        AddChild(_mechanicalPresenter);
        _mechanicalPresenter.InitializeAtPosition(new Vector3(playerBaseX - 8, mechY, playerBaseZ + 4));

        int pumpHx = (playerBaseX - 8 + 3) - _hydrologyOffsetX;
        int pumpHy = mechY - _hydrologyOffsetY;
        int pumpHz = (playerBaseZ + 4) - _hydrologyOffsetZ;
        _mechanicalPresenter.ConfigureHydrologyCoordinates(pumpHx, pumpHy, pumpHz);

        // Fill intake canal with water for authentic screw pump fluid lifting
        _voxelWorld.SetVoxel(playerBaseX - 8 + 3, mechY, playerBaseZ + 4, Chimera.Core.Voxels.Voxel.CreateFluid(MaterialId.LiquidWater, temperatureK: 285, fluidDepth: 7));

        // Initialize authoritative 60Hz Minecart Rail Physics Engine
        _railPhysicsEngine.ClearTracks();
        int baseTrackX = playerBaseX - 8;
        int baseTrackZ = playerBaseZ + 4;
        for (int rtx = 0; rtx <= 6; rtx++)
        {
            _railPhysicsEngine.AddTrack(RailTrackPiece.CreateRoller(baseTrackX + rtx, mechY, baseTrackZ, TrackDirection.EastWest, maxSpeed: 12f, accel: 6f));
            _railPhysicsEngine.AddTrack(RailTrackPiece.CreateStandard(baseTrackX + rtx, mechY, baseTrackZ + 6, TrackDirection.EastWest));
        }
        for (int rtz = 0; rtz <= 6; rtz++)
        {
            _railPhysicsEngine.AddTrack(RailTrackPiece.CreateStandard(baseTrackX, mechY, baseTrackZ + rtz, TrackDirection.NorthSouth));
            _railPhysicsEngine.AddTrack(RailTrackPiece.CreateStandard(baseTrackX + 6, mechY, baseTrackZ + rtz, TrackDirection.NorthSouth));
        }
        _railPhysicsEngine.AddTrack(RailTrackPiece.CreateStandard(baseTrackX, mechY, baseTrackZ, TrackDirection.CurveNorthEast));
        _railPhysicsEngine.AddTrack(RailTrackPiece.CreateStandard(baseTrackX + 6, mechY, baseTrackZ, TrackDirection.CurveNorthWest));
        _railPhysicsEngine.AddTrack(RailTrackPiece.CreateStandard(baseTrackX + 6, mechY, baseTrackZ + 6, TrackDirection.CurveSouthWest));
        _railPhysicsEngine.AddTrack(RailTrackPiece.CreateStandard(baseTrackX, mechY, baseTrackZ + 6, TrackDirection.CurveSouthEast));
        // Auto-resolved +1 incline spur connected via DynamicTrackConnectionEngine
        _railPhysicsEngine.AddTrack(RailTrackPiece.CreateStandard(baseTrackX + 8, mechY + 1, baseTrackZ, TrackDirection.EastWest));
        _railPhysicsEngine.ResolveAndAddTrack(baseTrackX + 7, mechY, baseTrackZ);

        _activeRailCartIndex = _railPhysicsEngine.RegisterCart(new System.Numerics.Vector3(baseTrackX + 1.5f, mechY + 0.5f, baseTrackZ + 0.5f), baseMassKg: 150.0f);
        if (_activeRailCartIndex >= 0)
        {
            _railPhysicsEngine.LoadCargo(_activeRailCartIndex, MaterialId.RockGranite, 25, 2650.0f);
        }
    }
}
