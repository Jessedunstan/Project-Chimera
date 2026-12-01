using System;
using System.Collections.Generic;
using System.Numerics;
using System.Runtime.InteropServices;
using Chimera.Core.Ecology;
using Chimera.Core.Logistics;
using Chimera.Core.Macro.Geology;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Voxels;
using Chimera.Core.Voxels.DualContouring;
using Chimera.Core.WorldGen.CavernBiomes;

namespace Chimera.Core.Navigation;

/// <summary>
/// Unmanaged aggregate report from a multi-pillar 16-SimBot + 256-Colonist + 256-SIMD Ecology chaos run.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct MultiBotChaosReport
{
    public ulong TicksExecuted;
    public int BotCount;
    public int TotalWaypointsReached;
    public int TotalJumps;
    public int TotalFluidEscapes;
    public int TotalChunksRemeshed;
    public int TotalVoxelsExcavated;
    public int TotalFluidVoxelsInjected;
    public int TotalNormalsSampled;
    public int TotalSeamViolations;
    public int TotalHeadroomViolations;
    public int NanPositionCount;
    public float AggregateDistanceMeters;
    public float LeadCavernTempKelvin;
    public int ReservedStockpileBins;
    public byte GeometricBlindnessFlag;

    public readonly bool PassedAllChaosInvariants =>
        NanPositionCount == 0 &&
        TotalSeamViolations == 0 &&
        TotalHeadroomViolations == 0 &&
        GeometricBlindnessFlag == 0 &&
        AggregateDistanceMeters > 200.0f &&
        TotalNormalsSampled >= 1000;
}

/// <summary>
/// Phase 11 Sprint 3: Multi-Pillar Autonomous SimBot Chaos & Stress Orchestrator.
/// Simultaneously executes N concurrent embodied SimBots (AabbVoxelCollider + SimBotPotentialNavigator),
/// 256 Dwarf Fortress colonists (ColonistLogisticsEngine), 4D Gaussian Cavern Biomes (CavernBiomeTensorEngine),
/// Recipe 5 SIMD Ecosystem Kernels (256 SoA lanes), live terrain excavation, pressurized water flooding,
/// and watertight 17x17x17 DualContourMesher remeshing on canonical TEST SEED 0x03249654F4F44954UL.
/// Steady-state tick loop executes with strictly 0-byte GC allocation.
/// </summary>
public sealed class MultiBotChaosOrchestrator
{
    public const ulong CanonicalTestSeed = 0x03249654F4F44954UL;
    private const int SimdLaneCount = 256;

    private readonly VoxelWorld _world;
    private readonly GeologicalStratigraphyGenerator _stratigraphy;
    private readonly DfCavernStratigraphyGenerator _cavernGen;
    private readonly DualContourMesher _mesher;
    private readonly CavernBiomeTensorEngine _cavernBiomeTensor;
    private readonly ColonistLogisticsEngine _colonistLogistics;
    private readonly SimBotPlaytestHarness[] _bots;
    private readonly List<ChunkMeshData> _remeshScratch = new(128);

    // Preallocated Recipe 5 SIMD SoA buffers (0-byte steady-state GC)
    private readonly float[] _anchorX = new float[SimdLaneCount];
    private readonly float[] _anchorY = new float[SimdLaneCount];
    private readonly float[] _anchorZ = new float[SimdLaneCount];
    private readonly float[] _decayRates = new float[SimdLaneCount];
    private readonly float[] _scentStrengths = new float[SimdLaneCount];
    private readonly float[] _distSqOut = new float[SimdLaneCount];
    private readonly float[] _targetAngles = new float[SimdLaneCount];
    private readonly float[] _rotInertia = new float[SimdLaneCount];
    private readonly float[] _currAngles = new float[SimdLaneCount];
    private readonly float[] _angVels = new float[SimdLaneCount];
    private readonly float[] _baseFear = new float[SimdLaneCount];
    private readonly float[] _obsMass = new float[SimdLaneCount];
    private readonly float[] _tgtMass = new float[SimdLaneCount];
    private readonly float[] _health01 = new float[SimdLaneCount];
    private readonly float[] _memFear = new float[SimdLaneCount];
    private readonly float[] _outFear = new float[SimdLaneCount];

    private ulong _ticksExecuted;
    private int _totalChunksRemeshed;
    private int _totalVoxelsExcavated;
    private int _totalFluidVoxelsInjected;
    private float _leadCavernTempK;

    public int BotCount => _bots.Length;
    public VoxelWorld World => _world;

    public MultiBotChaosOrchestrator(
        ulong worldSeed = CanonicalTestSeed,
        int botCount = 16,
        int anchorWorldX = 16,
        int anchorWorldZ = 16)
    {
        int clampedBots = Math.Clamp(botCount, 1, 64);
        _stratigraphy = new GeologicalStratigraphyGenerator(worldSeed);
        _cavernGen = new DfCavernStratigraphyGenerator(worldSeed);
        _world = new VoxelWorld();
        _mesher = new DualContourMesher();
        _cavernBiomeTensor = new CavernBiomeTensorEngine(worldSeed);
        _colonistLogistics = new ColonistLogisticsEngine(colonistCount: 256, stockpileCapacity: 256);

        int centerSurfY = _stratigraphy.GetSurfaceElevation(anchorWorldX, anchorWorldZ);
        int baseChunkX = (int)MathF.Floor(anchorWorldX / 16.0f);
        int baseChunkY = (int)MathF.Floor(centerSurfY / 16.0f);
        int baseChunkZ = (int)MathF.Floor(anchorWorldZ / 16.0f);

        // Generate authentic 5x3x5 TEST SEED chunk patch (75 real chunks, zero synthetic walls)
        for (int cy = baseChunkY - 1; cy <= baseChunkY + 1; cy++)
        {
            for (int cz = baseChunkZ - 2; cz <= baseChunkZ + 2; cz++)
            {
                for (int cx = baseChunkX - 2; cx <= baseChunkX + 2; cx++)
                {
                    _world.GenerateSingleChunk(_stratigraphy, _cavernGen, new ChunkCoord(cx, cy, cz));
                }
            }
        }

        // Initial watertight 17x17x17 DualContour mesh pass
        _remeshScratch.Clear();
        _totalChunksRemeshed += _world.RemeshDirty(_mesher, _remeshScratch);

        // Spawn N embodied SimBots in a deterministic golden-angle ring on verified surface footing
        _bots = new SimBotPlaytestHarness[clampedBots];
        for (int i = 0; i < clampedBots; i++)
        {
            float angle = i * 2.3999632f;
            float ringR = 3.0f + (i % 5) * 3.2f;
            float bx = anchorWorldX + MathF.Cos(angle) * ringR;
            float bz = anchorWorldZ + MathF.Sin(angle) * ringR;
            int ix = (int)MathF.Floor(bx);
            int iz = (int)MathF.Floor(bz);
            int by = _stratigraphy.GetSurfaceElevation(ix, iz);

            // Guarantee 2-block open-air spawn clearance (Law IV)
            _world.SetVoxel(ix, by + 1, iz, Voxel.Air);
            _world.SetVoxel(ix, by + 2, iz, Voxel.Air);

            _bots[i] = new SimBotPlaytestHarness(
                new Vector3(ix + 0.5f, by + 1.2f, iz + 0.5f),
                _stratigraphy,
                patrolRadiusMeters: 14.0f + (i % 4) * 3.0f);
        }

        // Baseline Teleological Anti-Beetle Audit over initial TEST SEED meshes
        _bots[0].AuditMeshesTeleologically(_remeshScratch, _world);

        // Initialize preallocated SIMD ecology buffers deterministically
        for (int i = 0; i < SimdLaneCount; i++)
        {
            _anchorX[i] = anchorWorldX + ((i % 16) - 8) * 4.0f;
            _anchorY[i] = centerSurfY;
            _anchorZ[i] = anchorWorldZ + ((i / 16) - 8) * 4.0f;
            _decayRates[i] = 0.03f + (i % 8) * 0.005f;
            _scentStrengths[i] = 0.85f;
            _targetAngles[i] = 0.25f * MathF.Sin(i * 0.17f);
            _rotInertia[i] = 1.1f;
            _baseFear[i] = 0.30f;
            _obsMass[i] = 45.0f + (i % 40);
            _tgtMass[i] = 110.0f + (i % 60);
            _health01[i] = 0.85f;
            _memFear[i] = 0.05f;
        }
    }

    public Vector3 GetBotPosition(int index) => _bots[index].Position;

    /// <summary>
    /// Executes one full combined 60Hz multi-pillar tick across:
    /// - N concurrent embodied SimBots (AabbVoxelCollider + SimBotPotentialNavigator)
    /// - 256 DF colonists (ColonistLogisticsEngine)
    /// - 4D Gaussian cavern biome sampling (CavernBiomeTensorEngine)
    /// - 256-lane Recipe 5 SIMD ecosystem dynamics (SimdEcosystemKernels)
    /// Strictly 0-byte steady-state GC allocation.
    /// </summary>
    public void StepCombinedTick(ulong microTickIndex)
    {
        _ticksExecuted++;

        for (int i = 0; i < _bots.Length; i++)
        {
            _bots[i].StepMicroTick(microTickIndex, _world);
        }

        _colonistLogistics.StepMicroTick(microTickIndex);

        Vector3 lead = _bots[0].Position;
        var biomeSample = _cavernBiomeTensor.SampleBiomeBlend(lead.X, lead.Y, lead.Z);
        _leadCavernTempK = biomeSample.AmbientTemperatureK;

        const float dt = 1.0f / 60.0f;
        SimdEcosystemKernels.EvaluateTerritoryScentAndIntrusionSimd(
            _anchorX, _anchorY, _anchorZ, _decayRates, _scentStrengths, _distSqOut,
            lead.X, lead.Y, lead.Z, dt);
        SimdEcosystemKernels.StepVertebralChainSimd(
            _targetAngles, _rotInertia, _currAngles, _angVels,
            stiffnessK: 22.0f, dampingC: 9.0f, dt: dt);
        SimdEcosystemKernels.EvaluateAllometricFearSimd(
            _baseFear, _obsMass, _tgtMass, _health01, _memFear, _outFear);
    }

    /// <summary>
    /// Chaos Perturbation 1: Carves a real hemispherical crater directly across a chunk boundary,
    /// remeshes all dirty chunks via watertight 17x17x17 DualContourMesher, and re-audits seams & normals.
    /// </summary>
    public void ExcavateCraterAndRemesh(int centerX, int centerZ, int radius = 4)
    {
        int surfY = _stratigraphy.GetSurfaceElevation(centerX, centerZ);
        int rSq = radius * radius;

        for (int dz = -radius; dz <= radius; dz++)
        {
            for (int dx = -radius; dx <= radius; dx++)
            {
                for (int dy = -radius; dy <= 1; dy++)
                {
                    if ((dx * dx + dy * dy + dz * dz) <= rSq)
                    {
                        int wx = centerX + dx;
                        int wy = surfY + dy;
                        int wz = centerZ + dz;
                        if (_world.GetVoxel(wx, wy, wz).IsSolid)
                        {
                            _world.SetVoxel(wx, wy, wz, Voxel.Air);
                            _totalVoxelsExcavated++;
                        }
                    }
                }
            }
        }

        _remeshScratch.Clear();
        _totalChunksRemeshed += _world.RemeshDirty(_mesher, _remeshScratch);
        _bots[0].AuditMeshesTeleologically(_remeshScratch, _world);
    }

    /// <summary>
    /// Chaos Perturbation 2: Injects pressurized water flood surge into a surface basin so
    /// SimBots encounter real fluid buoyancy & hydrostatic hazard repulsion gradients.
    /// </summary>
    public void InjectFloodSurge(int centerX, int centerZ, int radius = 4)
    {
        int surfY = _stratigraphy.GetSurfaceElevation(centerX, centerZ);
        int rSq = radius * radius;

        for (int dz = -radius; dz <= radius; dz++)
        {
            for (int dx = -radius; dx <= radius; dx++)
            {
                if ((dx * dx + dz * dz) > rSq) continue;
                int wx = centerX + dx;
                int wz = centerZ + dz;
                for (int dy = -2; dy <= 1; dy++)
                {
                    int wy = surfY + dy;
                    if (_world.GetVoxel(wx, wy, wz).IsAir)
                    {
                        _world.SetVoxel(wx, wy, wz, Voxel.CreateFluid(MaterialId.LiquidWater, fluidVolume: 255));
                        _totalFluidVoxelsInjected++;
                    }
                }
            }
        }
    }

    public MultiBotChaosReport BuildReport()
    {
        float aggDist = 0f;
        int totalWp = 0;
        int totalJumps = 0;
        int totalFluidEscapes = 0;
        int totalNormals = 0;
        int totalSeamViolations = 0;
        int totalHeadroomViolations = 0;
        int nanCount = 0;
        byte geomDefect = 0;

        for (int i = 0; i < _bots.Length; i++)
        {
            var r = _bots[i].BuildReport();
            aggDist += r.TotalDistanceMeters;
            totalWp += r.WaypointsReached;
            totalJumps += r.JumpCount;
            totalFluidEscapes += r.FluidEscapeCount;
            totalNormals += r.Telemetry.TotalSamples;
            totalSeamViolations += r.Telemetry.SeamCrackViolations;
            totalHeadroomViolations += r.Telemetry.TrappedHeadroomViolations;
            if (r.Telemetry.HasGeometricBlindnessDefect) geomDefect = 1;
            if (float.IsNaN(r.FinalPosition.X) || float.IsNaN(r.FinalPosition.Y) || float.IsNaN(r.FinalPosition.Z))
            {
                nanCount++;
            }
        }

        return new MultiBotChaosReport
        {
            TicksExecuted = _ticksExecuted,
            BotCount = _bots.Length,
            TotalWaypointsReached = totalWp,
            TotalJumps = totalJumps,
            TotalFluidEscapes = totalFluidEscapes,
            TotalChunksRemeshed = _totalChunksRemeshed,
            TotalVoxelsExcavated = _totalVoxelsExcavated,
            TotalFluidVoxelsInjected = _totalFluidVoxelsInjected,
            TotalNormalsSampled = totalNormals,
            TotalSeamViolations = totalSeamViolations,
            TotalHeadroomViolations = totalHeadroomViolations,
            NanPositionCount = nanCount,
            AggregateDistanceMeters = aggDist,
            LeadCavernTempKelvin = _leadCavernTempK,
            ReservedStockpileBins = _colonistLogistics.StockpilePool.CountReserved(),
            GeometricBlindnessFlag = geomDefect
        };
    }
}
