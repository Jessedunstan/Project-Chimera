using System;
using System.Collections.Generic;
using System.Numerics;
using Chimera.Core.Ecology;
using Chimera.Core.Ecology.Behavior;
using Chimera.Core.Ecology.FoodWeb;
using Chimera.Core.Ecology.Neuro;
using Chimera.Core.Genetics;
using Chimera.Core.Macro.Flora;
using Chimera.Core.Macro.Geology;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Micro.Psychology;
using Chimera.Core.Physics;
using Chimera.Core.Voxels;
using Chimera.Presentation.Godot.World;
using Godot;
using GVector3 = Godot.Vector3;
using SVector2 = System.Numerics.Vector2;
using SVector3 = System.Numerics.Vector3;
using GeneticSpecies = Chimera.Core.Genetics.SpeciesArchetype;
using NeuroSpecies = Chimera.Core.Ecology.Neuro.SpeciesArchetype;

namespace Chimera.Presentation.Godot.Voxel;

/// <summary>
/// Adjacent 49x49x49 Obsidian Cube Bestiary &amp; Playable Creature Arena (`creature_bestiary`)
/// showcasing Dwarf, Elf, Goblin, Uruk, Snaga, Bear, Giant, HillTroll, CaveTroll, FireDrake, &amp; GreatDragon.
/// Uses ForgeCreatureRigLoader (.glb UniRig first, articulated voxel rig fallback).
/// </summary>
public partial class TestSeedCreatureBestiarySite : Node3D
{
    public const int CubeHalfExtent = 24;

    private BiologicalImperativeNeuroEngine? _engine;
    private IVoxelVolume? _voxelWorld;
    private GeologicalStratigraphyGenerator? _stratigraphy;
    private bool _siteBuilt;
    private ulong _tickCounter;
    private SVector3 _hearthPos;
    private SVector3 _cachePos;
    private int _glbCount;
    private readonly KinematicBodyState[] _agentBodies = new KinematicBodyState[24];
    private readonly bool[] _agentBodyInitialized = new bool[24];
    private readonly CreatureSomaticState[] _agentSomatics = new CreatureSomaticState[24];
    private readonly MultiSpeciesGenome[] _agentGenomes = new MultiSpeciesGenome[24];
    private readonly CavernFloraSimEngine _localFloraEngine = new();
    private readonly FoodWebEcosystem _localFoodWeb = new();
    private DwarfGenome _dwarfGenome = DwarfGenome.CreateDefault(0xD4AF001UL);
    private float? _daylight01Override;
    private float _currentDaylight01 = 1.0f;
    private float _pendingCarnivoreKg;
    private float _pendingHerbivoreKg;
    private float _totalConsumedKg;
    private int _floraBaseX;
    private int _floraBaseY;
    private int _floraBaseZ;
    private readonly List<Node3D> _visualNodes = new();
    private readonly List<NeuroSpecies> _spawnedSpecies = new();

    public string TelemetrySummary { get; private set; } = "Creature Bestiary: Idle";

    public void SetEnvironmentContext(float daylight01, in MultiSpeciesGenome predatorGenome, in DwarfGenome dwarfGenome)
    {
        _daylight01Override = Math.Clamp(daylight01, 0.0f, 1.0f);
        if (dwarfGenome.LineageHash != 0)
        {
            _dwarfGenome = dwarfGenome;
            for (int i = 0; i < _spawnedSpecies.Count && i < _agentSomatics.Length; i++)
            {
                if (_spawnedSpecies[i] == NeuroSpecies.Dwarf)
                {
                    _agentSomatics[i].ApplyGenome(in _dwarfGenome);
                }
            }
        }
        if (predatorGenome.Stature > 0.0f)
        {
            for (int i = 0; i < _spawnedSpecies.Count && i < _agentSomatics.Length; i++)
            {
                if (_spawnedSpecies[i] is NeuroSpecies.FireDrake or NeuroSpecies.GreatDragon or NeuroSpecies.CaveTroll or NeuroSpecies.HillTroll)
                {
                    _agentSomatics[i].ApplyGenome(in predatorGenome);
                }
            }
        }
    }

    public void DrainPendingConsumption(out float carnivoreKg, out float herbivoreKg)
    {
        carnivoreKg = _pendingCarnivoreKg;
        herbivoreKg = _pendingHerbivoreKg;
        _pendingCarnivoreKg = 0.0f;
        _pendingHerbivoreKg = 0.0f;
    }

    public bool EnsureSiteBuilt(TestSiteDescriptor site, VoxelWorld world, GeologicalStratigraphyGenerator stratigraphy)
    {
        if (_siteBuilt) return false;
        _siteBuilt = true;
        _voxelWorld = world;
        _stratigraphy = stratigraphy;

        int cx = site.WorldX;
        int cz = site.WorldZ;
        int surfY = stratigraphy.GetSurfaceElevation(cx, cz);
        int floorY = surfY - 5; // Partially sink the arena 5m into real TEST SEED terrain
        int wallTopY = surfY + 6;
        float floorTopY = floorY + 1.0f;
        const int wallThickness = 3;

        // Open-top sunk 49x49 obsidian arena with 3m-thick walls embedded in real TEST SEED terrain
        for (int dx = -CubeHalfExtent; dx <= CubeHalfExtent; dx++)
        {
            for (int dz = -CubeHalfExtent; dz <= CubeHalfExtent; dz++)
            {
                int wx = cx + dx;
                int wz = cz + dz;
                bool isWall = Math.Abs(dx) >= CubeHalfExtent - (wallThickness - 1) || Math.Abs(dz) >= CubeHalfExtent - (wallThickness - 1);

                world.SetVoxel(wx, floorY, wz, Chimera.Core.Voxels.Voxel.CreateSolid(MaterialId.RockObsidian));
                for (int wy = floorY + 1; wy <= wallTopY + 8; wy++)
                {
                    if (isWall && wy <= wallTopY)
                    {
                        world.SetVoxel(wx, wy, wz, Chimera.Core.Voxels.Voxel.CreateSolid(MaterialId.RockObsidian));
                    }
                    else
                    {
                        world.SetVoxel(wx, wy, wz, Chimera.Core.Voxels.Voxel.Air);
                    }
                }
            }
        }

        for (int lx = -12; lx <= 12; lx += 24)
        {
            for (int lz = -12; lz <= 12; lz += 24)
            {
                AddChild(new OmniLight3D
                {
                    LightEnergy = 2.8f,
                    OmniRange = 44.0f,
                    LightColor = new Color(0.95f, 0.96f, 1.0f),
                    Position = new GVector3(cx + lx + 0.5f, floorY + 22.0f, cz + lz + 0.5f)
                });
            }
        }

        float hearthY = TryProbeGroundSurfaceY(_voxelWorld, cx - 10.5f, floorTopY, cz - 10.5f, 1, out float hY) ? hY : floorTopY;
        float cacheY = TryProbeGroundSurfaceY(_voxelWorld, cx + 10.5f, floorTopY, cz - 10.5f, 1, out float cY) ? cY : floorTopY;
        _hearthPos = new SVector3(cx - 10.5f, hearthY, cz - 10.5f);
        _cachePos = new SVector3(cx + 10.5f, cacheY, cz - 10.5f);
        _floraBaseX = cx + 10;
        _floraBaseY = floorY + 1;
        _floraBaseZ = cz - 10;
        world.SetVoxel(cx - 10, floorY + 1, cz - 10, Chimera.Core.Voxels.Voxel.CreateSolid(MaterialId.LiquidMagma));

        _localFloraEngine.Clear();
        _localFoodWeb.Clear();
        _localFoodWeb.AddNode(new TrophicBiomassNode("GlowShroom", TrophicLevel.PrimaryProducer, 180f, 400f, 0.5f, 400f, 0.08f));
        _localFoodWeb.AddNode(new TrophicBiomassNode("CaveBeetle", TrophicLevel.PrimaryConsumer, 120f, 300f, 2.0f, 1200f, 0.04f));
        _localFoodWeb.AddPredationLink("CaveBeetle", "GlowShroom", 1.0f, 0.06f);
        for (int fx = 0; fx <= 1; fx++)
        {
            for (int fz = 0; fz <= 1; fz++)
            {
                _localFloraEngine.PlantCrop(_floraBaseX + fx, _floraBaseY, _floraBaseZ + fz, world, initialProgress: 0.92f, isWild: true);
            }
        }

        _engine = new BiologicalImperativeNeuroEngine(maxAgents: 24, maxObjects: 4);
        _engine.SetArenaBounds(cx - (CubeHalfExtent - 4f), cx + (CubeHalfExtent - 4f), cz - (CubeHalfExtent - 4f), cz + (CubeHalfExtent - 4f));

        NeuroSpecies[] roster =
        {
            NeuroSpecies.Dwarf,
            NeuroSpecies.Elf,
            NeuroSpecies.Goblin,
            NeuroSpecies.Uruk,
            NeuroSpecies.Snaga,
            NeuroSpecies.Bear,
            NeuroSpecies.Giant,
            NeuroSpecies.HillTroll,
            NeuroSpecies.CaveTroll,
            NeuroSpecies.FireDrake,
            NeuroSpecies.GreatDragon
        };

        ulong seed = TestSeedSiteRegistry.CanonicalTestSeedHash ^ 0xBEE57UL;
        _dwarfGenome = DwarfGenome.CreateDefault(seed ^ 0xD4AF001UL);
        _currentDaylight01 = _daylight01Override ?? WorldDaylightCycle.ComputeDaylight01(_tickCounter);
        for (int i = 0; i < roster.Length; i++)
        {
            float ox = ((i % 4) - 1.5f) * 6.5f;
            float oz = ((i / 4) - 1.0f) * 6.5f;
            var sp = roster[i];
            int headroom = GetRequiredHeadroomVoxels(sp);
            float spawnY = TryProbeGroundSurfaceY(_voxelWorld, cx + ox, floorTopY, cz + oz, headroom, out float groundY) ? groundY : floorTopY;
            int idx = _engine.SpawnAgent(sp, (i & 1) == 0 ? BiologicalSex.Male : BiologicalSex.Female, 25f, new SVector3(cx + ox, spawnY, cz + oz), seed + (ulong)i, familyId: (uint)(i + 1));
            if (idx >= 0)
            {
                _spawnedSpecies.Add(sp);
                var gSp = MapToGeneticsSpecies(sp);
                _agentGenomes[idx] = MultiSpeciesGenome.CreateDefault(gSp, seed ^ ((ulong)(i + 1) * 0x9E3779B97F4A7C15UL));
                bool isNocturnal = IsNocturnalSpecies(sp);
                bool isCarnivore = IsCarnivoreSpecies(sp);
                _agentSomatics[idx] = sp == NeuroSpecies.Dwarf
                    ? CreatureSomaticState.FromDwarfGenome(in _dwarfGenome, isNocturnal, isCarnivore, initialHunger01: 0.30f, initialDaylight01: _currentDaylight01)
                    : CreatureSomaticState.FromMultiSpeciesGenome(in _agentGenomes[idx], isNocturnal, isCarnivore, initialHunger01: 0.32f, initialDaylight01: _currentDaylight01);
            }
        }

        for (int k = 0; k < 15; k++) StepTick();
        return true;
    }

    public void UpdateFrame(float delta)
    {
        if (!_siteBuilt || _engine == null) return;
        StepTick();

        while (_visualNodes.Count < _engine.AgentCount)
        {
            int idx = _visualNodes.Count;
            var sp = idx < _spawnedSpecies.Count ? _spawnedSpecies[idx] : NeuroSpecies.Humanoid;
            var node = ForgeCreatureRigLoader.CreateCreatureVisualNode(sp, $"BestiaryRig_{sp}_{idx}", out bool glb);
            if (glb) _glbCount++;
            AddChild(node);
            _visualNodes.Add(node);
        }

        int sleeping = 0;
        int hunting = 0;
        int fleeing = 0;
        for (int i = 0; i < _engine.AgentCount; i++)
        {
            var ag = _engine.GetAgent(i);
            var sp = i < _spawnedSpecies.Count ? _spawnedSpecies[i] : ag.Genome.Species;
            ref readonly var somatic = ref _agentSomatics[i];
            ref readonly var genome = ref _agentGenomes[i];
            ForgeCreatureRigLoader.UpdateCreatureNode(_visualNodes[i], sp, in ag, in somatic, in genome, _tickCounter, i);
            if (somatic.IsSleeping != 0 || somatic.BehaviorMode == CreatureBehaviorMode.Resting) sleeping++;
            else if (somatic.BehaviorMode == CreatureBehaviorMode.Hunting) hunting++;
            else if (somatic.BehaviorMode == CreatureBehaviorMode.Fleeing) fleeing++;
        }

        TelemetrySummary = $"Creature Bestiary: {_engine.AgentCount} Species | Day={_currentDaylight01:F2} | Sleep={sleeping} Hunt={hunting} Flee={fleeing} | Fed={_totalConsumedKg:F1}kg | GLB={_glbCount}";
    }

    public int CopyColliderCapsules(Span<(SVector3 FeetPos, float Radius, float Height)> destination)
    {
        if (!_siteBuilt || _engine == null) return 0;
        int count = 0;
        for (int i = 0; i < _engine.AgentCount && count < destination.Length; i++)
        {
            var ag = _engine.GetAgent(i);
            var sp = i < _spawnedSpecies.Count ? _spawnedSpecies[i] : ag.Genome.Species;
            SVector3 half = (i < _agentBodies.Length && _agentBodyInitialized[i])
                ? _agentBodies[i].HalfExtents
                : GetColliderHalfExtents(sp);
            SVector3 feet = (i < _agentBodies.Length && _agentBodyInitialized[i])
                ? _agentBodies[i].Position
                : ag.Position;
            destination[count++] = (feet, half.X, half.Y * 2.0f);
        }
        return count;
    }

    private void StepTick()
    {
        if (_engine == null) return;
        _tickCounter++;
        _currentDaylight01 = _daylight01Override ?? WorldDaylightCycle.ComputeDaylight01(_tickCounter);

        if (_voxelWorld is VoxelWorld vw)
        {
            _localFloraEngine.StepTick(vw, _tickCounter, 1.0f / 60.0f);
            if ((_tickCounter % 3600UL) == 0UL)
            {
                _localFoodWeb.StepMacroCycle(seasonalScarcityFactor: 0.05f);
            }
        }

        // Preserve real somatic Hunger01 & Fatigue01 across BiologicalImperativeNeuroEngine (no fake infinite stockpile refill)
        for (int i = 0; i < _engine.AgentCount && i < _agentSomatics.Length; i++)
        {
            var ag = _engine.GetAgent(i);
            ag.Psych.FoodSaturation = 1.0f - _agentSomatics[i].Hunger01;
            ag.Psych.RestEnergy = 1.0f - _agentSomatics[i].Fatigue01;
        }

        _engine.StepMicroTick(_tickCounter, _hearthPos, 950.0f, _cachePos, TestSeedSiteRegistry.CanonicalTestSeedHash);
        for (int i = 0; i < _engine.AgentCount; i++)
        {
            var ag = _engine.GetAgent(i);
            var sp = i < _spawnedSpecies.Count ? _spawnedSpecies[i] : ag.Genome.Species;
            if (i < _agentSomatics.Length)
            {
                ref var somatic = ref _agentSomatics[i];
                float fearThreat = MathF.Max(ag.Somatic.PainSlider, ag.Somatic.HeatDamageSlider);
                if (SVector3.DistanceSquared(ag.Position, _hearthPos) < 16.0f)
                {
                    fearThreat = MathF.Max(fearThreat, 0.35f);
                }
                if (somatic.IsCarnivore == 0)
                {
                    for (int j = 0; j < _engine.AgentCount; j++)
                    {
                        if (i == j || _agentSomatics[j].IsCarnivore == 0 || _agentSomatics[j].IsSleeping != 0) continue;
                        float d2 = SVector3.DistanceSquared(ag.Position, _engine.GetAgent(j).Position);
                        if (d2 < 64.0f)
                        {
                            fearThreat = MathF.Max(fearThreat, Math.Clamp(1.0f - (MathF.Sqrt(d2) / 8.0f), 0.15f, 0.90f));
                        }
                    }
                }

                float horizSpeed = MathF.Sqrt(ag.Velocity.X * ag.Velocity.X + ag.Velocity.Z * ag.Velocity.Z);
                bool isExerting = horizSpeed > 0.55f ||
                                  ag.BehaviorMode == EmergentBehaviorMode.DefendTerritoryOrYoung ||
                                  ag.BehaviorMode == EmergentBehaviorMode.FleePainOrFire;
                somatic.StepSomatic(
                    _tickCounter,
                    1.0f / 60.0f,
                    _currentDaylight01,
                    isExerting,
                    hasTarget: somatic.Hunger01 > 0.40f,
                    threatLevel01: fearThreat);

                // Real flora / prey eating on 1Hz staggered cadence (zero infinite energy)
                if (somatic.IsSleeping == 0 && somatic.Hunger01 > 0.35f && (_tickCounter % 60UL) == (ulong)(i % 60))
                {
                    float massKg = MathF.Max(12.0f, ag.BodyMassKg * somatic.SizeScale);
                    if (somatic.IsCarnivore == 0)
                    {
                        float eaten = 0.0f;
                        if (_voxelWorld is VoxelWorld floraWorld && SVector3.DistanceSquared(ag.Position, _cachePos) <= 25.0f)
                        {
                            for (int fx = 0; fx <= 1 && eaten <= 0.0f; fx++)
                            {
                                for (int fz = 0; fz <= 1 && eaten <= 0.0f; fz++)
                                {
                                    if (_localFloraEngine.HarvestCrop(_floraBaseX + fx, _floraBaseY, _floraBaseZ + fz, floraWorld, out var yield) && yield.PlumpHelmets > 0)
                                    {
                                        eaten = yield.PlumpHelmets * 2.5f;
                                        somatic.ConsumePreyBiomass(eaten, massKg, foodWeb: null, microTickIndex: _tickCounter);
                                        // Re-seed wild spore at 0.05 progress so next meal requires real growth
                                        _localFloraEngine.PlantCrop(_floraBaseX + fx, _floraBaseY, _floraBaseZ + fz, floraWorld, initialProgress: 0.05f, isWild: true);
                                    }
                                }
                            }
                        }
                        if (eaten <= 0.0f)
                        {
                            eaten = somatic.ConsumePreyBiomass(
                                MathF.Max(0.25f, massKg * 0.02f),
                                massKg,
                                _localFoodWeb,
                                null,
                                "GlowShroom",
                                TrophicLevel.PrimaryProducer,
                                _tickCounter);
                        }
                        if (eaten > 0.0f)
                        {
                            _pendingHerbivoreKg += eaten;
                            _totalConsumedKg += eaten;
                        }
                    }
                    else
                    {
                        float preyKg = somatic.ConsumePreyBiomass(
                            MathF.Max(0.40f, massKg * 0.03f),
                            massKg,
                            _localFoodWeb,
                            null,
                            "CaveBeetle",
                            TrophicLevel.PrimaryConsumer,
                            _tickCounter);
                        if (preyKg > 0.0f)
                        {
                            _pendingCarnivoreKg += preyKg;
                            _totalConsumedKg += preyKg;
                        }
                    }
                }

                ag.Psych.FoodSaturation = 1.0f - somatic.Hunger01;
                ag.Psych.RestEnergy = 1.0f - somatic.Fatigue01;
            }

            if (_voxelWorld == null || i >= _agentBodies.Length)
                continue;

            int headroom = GetRequiredHeadroomVoxels(sp);

            if (!_agentBodyInitialized[i])
            {
                float initY = TryProbeGroundSurfaceY(_voxelWorld, ag.Position.X, ag.Position.Y, ag.Position.Z, headroom, out float groundY)
                    ? groundY
                    : ag.Position.Y;
                _agentBodies[i] = new KinematicBodyState(
                    feetPosition: new SVector3(ag.Position.X, initY, ag.Position.Z),
                    halfExtents: GetColliderHalfExtents(sp));
                _agentBodyInitialized[i] = true;
            }
            else if (_agentSomatics[i].IsSleeping != 0 || _agentSomatics[i].Stamina01 < 0.08f)
            {
                // Sleeping or exhausted creatures rest in place rather than burning infinite energy
                StepBodyAgainstVoxelWorld(_voxelWorld, _stratigraphy, ref _agentBodies[i], _agentBodies[i].Position.X, _agentBodies[i].Position.Z, headroom);
            }
            else
            {
                StepBodyAgainstVoxelWorld(_voxelWorld, _stratigraphy, ref _agentBodies[i], ag.Position.X, ag.Position.Z, headroom);
            }
        }

        if (_voxelWorld != null)
        {
            ResolveAgentPairwiseSeparations(_voxelWorld, _engine.AgentCount);
        }

        for (int i = 0; i < _engine.AgentCount && i < _agentBodies.Length; i++)
        {
            if (!_agentBodyInitialized[i]) continue;
            var ag = _engine.GetAgent(i);
            ag.Position = _agentBodies[i].Position;
            ag.Velocity = new SVector3(_agentBodies[i].Velocity.X, _agentBodies[i].Velocity.Y, _agentBodies[i].Velocity.Z);
        }
    }

    private void ResolveAgentPairwiseSeparations(IVoxelVolume world, int count)
    {
        int n = Math.Min(count, _agentBodies.Length);
        for (int i = 0; i < n; i++)
        {
            if (!_agentBodyInitialized[i]) continue;
            for (int j = i + 1; j < n; j++)
            {
                if (!_agentBodyInitialized[j]) continue;

                float aBottom = _agentBodies[i].Position.Y;
                float aTop = aBottom + (_agentBodies[i].HalfExtents.Y * 2.0f);
                float bBottom = _agentBodies[j].Position.Y;
                float bTop = bBottom + (_agentBodies[j].HalfExtents.Y * 2.0f);
                if (aTop <= bBottom + 0.05f || aBottom >= bTop - 0.05f) continue;

                float dx = _agentBodies[j].Position.X - _agentBodies[i].Position.X;
                float dz = _agentBodies[j].Position.Z - _agentBodies[i].Position.Z;
                float minDist = _agentBodies[i].HalfExtents.X + _agentBodies[j].HalfExtents.X;
                float distSq = dx * dx + dz * dz;
                if (distSq >= minDist * minDist) continue;

                float nx, nz, overlap;
                if (distSq > 1e-6f)
                {
                    float dist = MathF.Sqrt(distSq);
                    nx = dx / dist;
                    nz = dz / dist;
                    overlap = (minDist - dist) * 0.5f;
                }
                else
                {
                    nx = 1.0f;
                    nz = 0.0f;
                    overlap = minDist * 0.5f;
                }

                SVector3 nextI = new(_agentBodies[i].Position.X - nx * overlap, _agentBodies[i].Position.Y, _agentBodies[i].Position.Z - nz * overlap);
                SVector3 nextJ = new(_agentBodies[j].Position.X + nx * overlap, _agentBodies[j].Position.Y, _agentBodies[j].Position.Z + nz * overlap);
                if (!AabbVoxelCollider.Overlaps(world, Chimera.Core.Physics.Aabb.FromFeetCenter(nextI, _agentBodies[i].HalfExtents)))
                {
                    _agentBodies[i].Position = nextI;
                }
                if (!AabbVoxelCollider.Overlaps(world, Chimera.Core.Physics.Aabb.FromFeetCenter(nextJ, _agentBodies[j].HalfExtents)))
                {
                    _agentBodies[j].Position = nextJ;
                }
            }
        }
    }

    private static bool IsNocturnalSpecies(NeuroSpecies sp) => sp switch
    {
        NeuroSpecies.Goblin or NeuroSpecies.Uruk or NeuroSpecies.Snaga
            or NeuroSpecies.HillTroll or NeuroSpecies.CaveTroll
            or NeuroSpecies.FireDrake or NeuroSpecies.GreatDragon => true,
        _ => false
    };

    private static bool IsCarnivoreSpecies(NeuroSpecies sp) => sp switch
    {
        NeuroSpecies.Goblin or NeuroSpecies.Uruk or NeuroSpecies.Snaga
            or NeuroSpecies.HillTroll or NeuroSpecies.CaveTroll
            or NeuroSpecies.FireDrake or NeuroSpecies.GreatDragon => true,
        _ => false
    };

    private static GeneticSpecies MapToGeneticsSpecies(NeuroSpecies sp) => sp switch
    {
        NeuroSpecies.Dwarf => GeneticSpecies.Dwarf,
        NeuroSpecies.Elf => GeneticSpecies.Elf,
        NeuroSpecies.CaveLizard => GeneticSpecies.SubterraneanLizard,
        _ => GeneticSpecies.Troglodyte
    };

    private static int GetRequiredHeadroomVoxels(NeuroSpecies sp) => sp switch
    {
        NeuroSpecies.Giant => 4,
        NeuroSpecies.GreatDragon or NeuroSpecies.HillTroll or NeuroSpecies.CaveTroll or NeuroSpecies.FireDrake => 3,
        _ => 2
    };

    private static SVector3 GetColliderHalfExtents(NeuroSpecies sp) => sp switch
    {
        NeuroSpecies.Giant => new SVector3(0.65f, 1.95f, 0.65f),
        NeuroSpecies.GreatDragon => new SVector3(0.85f, 1.25f, 0.85f),
        NeuroSpecies.HillTroll or NeuroSpecies.CaveTroll => new SVector3(0.55f, 1.40f, 0.55f),
        NeuroSpecies.FireDrake => new SVector3(0.55f, 1.15f, 0.55f),
        NeuroSpecies.Bear => new SVector3(0.52f, 0.85f, 0.52f),
        NeuroSpecies.Wolf or NeuroSpecies.CaveLizard => new SVector3(0.40f, 0.45f, 0.40f),
        NeuroSpecies.Dwarf or NeuroSpecies.Goblin or NeuroSpecies.Snaga => new SVector3(0.32f, 0.62f, 0.32f),
        _ => new SVector3(0.35f, 0.85f, 0.35f)
    };

    private static void StepBodyAgainstVoxelWorld(
        IVoxelVolume world,
        GeologicalStratigraphyGenerator? stratigraphy,
        ref KinematicBodyState body,
        float targetX,
        float targetZ,
        int headroomVoxels)
    {
        float dx = targetX - body.Position.X;
        float dz = targetZ - body.Position.Z;
        float horizDistSq = dx * dx + dz * dz;

        float horizDist = MathF.Sqrt(horizDistSq);
        var moveDir = horizDist > 1e-5f ? new SVector2(dx / horizDist, dz / horizDist) : SVector2.Zero;
        float moveSpeed = MathF.Min(12.0f, horizDist / AabbVoxelCollider.Dt);
        var input = new KinematicInput(
            moveDirection: moveDir,
            jump: false,
            dive: false,
            moveSpeed: moveSpeed,
            jumpVelocity: 0.0f,
            gravity: 9.81f);
        AabbVoxelCollider.Step(world, ref body, in input, stratigraphy);

        int bx = (int)MathF.Floor(body.Position.X);
        int by = (int)MathF.Floor(body.Position.Y + 0.1f);
        int bz = (int)MathF.Floor(body.Position.Z);
        if (world.GetVoxel(bx, by, bz).IsSolid &&
            TryProbeGroundSurfaceY(world, body.Position.X, body.Position.Y, body.Position.Z, headroomVoxels, out float rescueY))
        {
            body.Position = new SVector3(body.Position.X, rescueY, body.Position.Z);
            body.Velocity = new SVector3(body.Velocity.X, 0.0f, body.Velocity.Z);
        }
    }

    private static bool TryProbeGroundSurfaceY(
        IVoxelVolume? volume,
        float x,
        float hintY,
        float z,
        int headroomVoxels,
        out float surfaceY,
        int searchUp = 8,
        int searchDown = 16)
    {
        surfaceY = hintY;
        if (volume == null) return false;

        int vx = (int)MathF.Floor(x);
        int vz = (int)MathF.Floor(z);
        int baseY = (int)MathF.Floor(hintY);
        int maxY = baseY + searchUp;
        int minY = baseY - searchDown;

        bool found = false;
        float bestDist = float.MaxValue;
        for (int y = maxY; y >= minY; y--)
        {
            if (!volume.GetVoxel(vx, y, vz).IsSolid)
                continue;

            bool hasHeadroom = true;
            for (int h = 1; h <= headroomVoxels; h++)
            {
                if (volume.GetVoxel(vx, y + h, vz).IsSolid)
                {
                    hasHeadroom = false;
                    break;
                }
            }
            if (!hasHeadroom) continue;

            float candidateY = y + 1.0f;
            float dist = MathF.Abs(candidateY - hintY);
            if (!found || dist < bestDist)
            {
                found = true;
                bestDist = dist;
                surfaceY = candidateY;
            }
        }
        if (found) return true;

        // Fall back to downward VoxelRaycast.Cast if floor was excavated/raised outside local window
        if (VoxelRaycast.Cast(volume, new SVector3(x, hintY + 24.0f, z), -SVector3.UnitY, 64.0f, out var hit))
        {
            int hy = hit.VoxelY;
            bool hasHeadroom = true;
            for (int h = 1; h <= headroomVoxels; h++)
            {
                if (volume.GetVoxel(hit.VoxelX, hy + h, hit.VoxelZ).IsSolid)
                {
                    hasHeadroom = false;
                    break;
                }
            }
            if (hasHeadroom)
            {
                surfaceY = hy + 1.0f;
                return true;
            }
        }
        return false;
    }
}
