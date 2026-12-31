using System;
using System.Collections.Generic;
using System.Numerics;
using Chimera.Core.Macro.Biomes;
using Chimera.Core.Macro.Geology;
using Chimera.Core.Macro.Granular;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Physics;
using Chimera.Core.Physics.Granular;
using Chimera.Core.Voxels;
using Chimera.Core.Voxels.DualContouring;
using Xunit;
using AvalancheCellState = Chimera.Core.Macro.Granular.GranularCellState;
using SievingCellState = Chimera.Core.Physics.Granular.GranularCellState;

namespace Chimera.Tests.Physics;

public sealed class VisualGeologyWaterParityTests
{
    [Fact]
    public void MacroGeomorphologyTileCache_BoundaryAcross768m_IsSmoothAndContinuousWithoutPinchingToBaseElev()
    {
        const ulong seed = 3249654UL;
        float boundaryX = MacroGeomorphologyTileCache.CoreWorldSize; // 768.0m

        // Deterministically find an inland Z transect crossing x=768m where active erosion/uplift occurs
        float chosenZ = float.NaN;
        float maxSignalAtBoundary = 0.0f;
        for (float z = 64.0f; z <= 1408.0f; z += 16.0f)
        {
            MacroGeomorphologyTileCache.Sample(seed, boundaryX - 1.0f, z, out float dLeft, out _, out _, out _);
            MacroGeomorphologyTileCache.Sample(seed, boundaryX, z, out float dMid, out _, out _, out _);
            MacroGeomorphologyTileCache.Sample(seed, boundaryX + 1.0f, z, out float dRight, out _, out _, out _);
            float minMag = MathF.Min(MathF.Abs(dLeft), MathF.Min(MathF.Abs(dMid), MathF.Abs(dRight)));
            if (minMag > maxSignalAtBoundary)
            {
                maxSignalAtBoundary = minMag;
                chosenZ = z;
            }
        }

        Assert.True(float.IsFinite(chosenZ) && maxSignalAtBoundary > 0.5f,
            $"Expected an inland transect across x={boundaryX}m with active geomorphological relief, got maxSignal={maxSignalAtBoundary}.");

        // Sample densely across x = 767..769 (and flanking 765..771)
        const float step = 0.25f;
        var deltas = new List<float>();
        var elevations = new List<float>();
        var xs = new List<float>();

        for (float x = boundaryX - 2.0f; x <= boundaryX + 2.0f + 1e-4f; x += step)
        {
            MacroGeomorphologyTileCache.Sample(seed, x, chosenZ, out float erodedDelta, out float drainageArea, out float sedimentDepth, out _);
            float baseElev = ContinuousBiomeBlender.CalculateTectonicBaseElevation(seed, x, chosenZ, out _);

            Assert.True(float.IsFinite(erodedDelta), $"Non-finite erodedDelta at x={x}");
            Assert.True(float.IsFinite(drainageArea) && drainageArea > 0.0f, $"Invalid drainageArea={drainageArea} at x={x}");
            Assert.True(float.IsFinite(sedimentDepth) && sedimentDepth >= 0.0f, $"Invalid sedimentDepth={sedimentDepth} at x={x}");

            xs.Add(x);
            deltas.Add(erodedDelta);
            elevations.Add(baseElev + erodedDelta);
        }

        // Verify smooth continuity across x = 767..769 without pinching back to BaseElev (erodedDelta -> 0)
        float maxStepDelta = 0.0f;
        float maxStepElev = 0.0f;
        int idx767 = xs.FindIndex(v => MathF.Abs(v - 767.0f) < 1e-3f);
        int idx768 = xs.FindIndex(v => MathF.Abs(v - 768.0f) < 1e-3f);
        int idx769 = xs.FindIndex(v => MathF.Abs(v - 769.0f) < 1e-3f);
        Assert.True(idx767 >= 0 && idx768 > idx767 && idx769 > idx768);

        for (int i = idx767; i < idx769; i++)
        {
            maxStepDelta = MathF.Max(maxStepDelta, MathF.Abs(deltas[i + 1] - deltas[i]));
            maxStepElev = MathF.Max(maxStepElev, MathF.Abs(elevations[i + 1] - elevations[i]));
        }

        Assert.True(maxStepDelta < 0.35f,
            $"Expected smooth erodedDelta across 767..769m seam (0.25m step), got maxStepDelta={maxStepDelta:F4}m.");
        Assert.True(maxStepElev < 0.85f,
            $"Expected smooth final elevation across 767..769m seam, got maxStepElev={maxStepElev:F4}m.");

        // Anti-pinching check: erodedDelta at x=768 must remain consistent with linear midpoint of 767 and 769,
        // rather than pinching back toward 0 (BaseElev).
        float midpointDelta = 0.5f * (deltas[idx767] + deltas[idx769]);
        float pinchDeviation = MathF.Abs(deltas[idx768] - midpointDelta);
        Assert.True(pinchDeviation < 0.30f,
            $"Boundary x=768m pinched away from neighbors: d(767)={deltas[idx767]:F3}, d(768)={deltas[idx768]:F3}, d(769)={deltas[idx769]:F3}");
        Assert.True(MathF.Abs(deltas[idx768]) > 0.45f * MathF.Abs(midpointDelta),
            $"Boundary x=768m collapsed toward BaseElev: d(768)={deltas[idx768]:F3} vs midpoint={midpointDelta:F3}");
    }

    [Fact]
    public void MacroGeomorphologyTileCache_DrainageArea_IncreasesStrictlyDownstream()
    {
        const ulong seed = 3249654UL;
        var tile = MacroGeomorphologyTileCache.GetOrBakeTileForWorld(seed, 400.0f, 400.0f);

        int chainsVerified = 0;
        int edgesVerified = 0;

        for (int z = 8; z < MacroGeomorphologyTileCache.TileGrid - 8; z += 4)
        {
            for (int x = 8; x < MacroGeomorphologyTileCache.TileGrid - 8; x += 4)
            {
                int cur = (z * MacroGeomorphologyTileCache.TileGrid) + x;
                int steps = 0;
                while (steps < 32)
                {
                    int rec = tile.FlowReceiver[cur];
                    if (rec < 0 || rec == cur)
                    {
                        break;
                    }

                    Assert.True(tile.DrainageArea[rec] > tile.DrainageArea[cur],
                        $"Downstream receiver {rec} DrainageArea ({tile.DrainageArea[rec]}) must exceed upstream {cur} ({tile.DrainageArea[cur]}).");
                    edgesVerified++;
                    cur = rec;
                    steps++;
                }

                if (steps >= 4)
                {
                    chainsVerified++;
                }
            }
        }

        Assert.True(chainsVerified >= 5 && edgesVerified >= 30,
            $"Expected meaningful downstream D8 drainage chains, verified chains={chainsVerified}, edges={edgesVerified}.");
    }

    [Fact]
    public void GranularAvalanchePhysicsEngine_SoilSandNextToWater_SlumpsIntoWaterConservingSolidMass()
    {
        var world = new VoxelWorld();
        world.GetOrCreateChunk(new ChunkCoord(0, 0, 0));

        // Granite floor at y=2
        for (int x = 1; x <= 10; x++)
        {
            for (int z = 1; z <= 10; z++)
            {
                world.SetVoxel(x, 2, z, new Voxel(MaterialId.RockGranite));
            }
        }

        // Steep SoilSand bank at (5, 3..5, 5) adjacent to LiquidWater basin at y=3
        world.SetVoxel(5, 3, 5, new Voxel(MaterialId.SoilSand));
        world.SetVoxel(5, 4, 5, new Voxel(MaterialId.SoilSand));
        world.SetVoxel(5, 5, 5, new Voxel(MaterialId.SoilSand));

        var water = Voxel.CreateFluid(MaterialId.LiquidWater, Voxel.StandardRoomTemperatureK, 0, 7);
        (int X, int Y, int Z)[] waterCells =
        {
            (6, 3, 5), (7, 3, 5),
            (4, 3, 5), (3, 3, 5),
            (5, 3, 6), (5, 3, 4),
            (6, 3, 6), (6, 3, 4)
        };
        foreach (var wc in waterCells)
        {
            world.SetVoxel(wc.X, wc.Y, wc.Z, water);
        }

        int sandBefore = CountMaterial(world, MaterialId.SoilSand, 1, 10, 1, 8, 1, 10);
        Assert.Equal(3, sandBefore);

        Span<AvalancheCellState> profile = stackalloc AvalancheCellState[5];
        Span<TalusSlopeApronDescriptor> aprons = stackalloc TalusSlopeApronDescriptor[4];

        bool slumpingOccurred = GranularAvalanchePhysicsEngine.StepSlopeAwareMultiDirectionalVoxelCascade(
            world, 5, 3, 5, MaterialId.SoilSand,
            profile, aprons, out int _, out AvalancheTelemetry _, out int displacedCount);

        int sandAfter = CountMaterial(world, MaterialId.SoilSand, 1, 10, 1, 8, 1, 10);
        int sandInWaterCells = 0;
        foreach (var wc in waterCells)
        {
            if (world.GetVoxel(wc.X, wc.Y, wc.Z).Material == MaterialId.SoilSand)
            {
                sandInWaterCells++;
            }
        }

        Assert.True(slumpingOccurred && displacedCount > 0,
            $"Expected SoilSand bank to slump into adjacent LiquidWater, displacedCount={displacedCount}.");
        Assert.True(sandInWaterCells > 0,
            "Expected at least one SoilSand voxel to displace into previously LiquidWater cells.");
        Assert.True(world.GetVoxel(5, 5, 5).IsAir,
            "Expected upper SoilSand bank crest at (5,5,5) to slump downward.");
        Assert.Equal(sandBefore, sandAfter);
    }

    [Fact]
    public void GranularAvalanchePhysicsEngine_GraniteCliff_HoldsSteeperSlopeThanSoilSand()
    {
        // Construct identical 35.26-degree diagonal geometry (deltaH = 1 over dist = sqrt(2)):
        // 35.26 deg lies strictly between SoilSand repose (33 deg) and RockGranite repose (38 deg).
        VoxelWorld BuildSlopeWorld(MaterialId mat)
        {
            var w = new VoxelWorld();
            w.GetOrCreateChunk(new ChunkCoord(0, 0, 0));
            for (int x = 1; x <= 9; x++)
            {
                for (int z = 1; z <= 9; z++)
                {
                    w.SetVoxel(x, 2, z, new Voxel(MaterialId.RockGranite));
                }
            }
            w.SetVoxel(6, 3, 6, new Voxel(mat));
            w.SetVoxel(6, 4, 6, new Voxel(mat));
            return w;
        }

        var sandWorld = BuildSlopeWorld(MaterialId.SoilSand);
        var graniteWorld = BuildSlopeWorld(MaterialId.RockGranite);

        Span<AvalancheCellState> sandProfile = stackalloc AvalancheCellState[5];
        Span<AvalancheCellState> graniteProfile = stackalloc AvalancheCellState[5];
        Span<TalusSlopeApronDescriptor> sandAprons = stackalloc TalusSlopeApronDescriptor[4];
        Span<TalusSlopeApronDescriptor> graniteAprons = stackalloc TalusSlopeApronDescriptor[4];

        bool sandSlumped = GranularAvalanchePhysicsEngine.StepSlopeAwareMultiDirectionalVoxelCascade(
            sandWorld, 5, 3, 5, MaterialId.SoilSand,
            sandProfile, sandAprons, out _, out _, out int sandDisplaced);

        bool graniteSlumped = GranularAvalanchePhysicsEngine.StepSlopeAwareMultiDirectionalVoxelCascade(
            graniteWorld, 5, 3, 5, MaterialId.RockGranite,
            graniteProfile, graniteAprons, out _, out _, out int graniteDisplaced);

        Assert.True(sandSlumped && sandDisplaced > 0,
            $"Expected SoilSand on 35.26 deg slope to slump, got displaced={sandDisplaced}.");
        Assert.Equal(MaterialId.SoilSand, sandWorld.GetVoxel(5, 3, 5).Material);

        Assert.False(graniteSlumped);
        Assert.Equal(0, graniteDisplaced);
        Assert.Equal(MaterialId.RockGranite, graniteWorld.GetVoxel(6, 4, 6).Material);
        Assert.True(graniteWorld.GetVoxel(5, 3, 5).IsAir);

        // Also verify continuum 1D cascade settles RockGranite at a steeper angle than SoilSand
        float graniteRepose = GranularAvalanchePhysicsEngine.GetMaterialReposeAngleDeg(MaterialId.RockGranite);
        float sandRepose = GranularAvalanchePhysicsEngine.GetMaterialReposeAngleDeg(MaterialId.SoilSand);
        Assert.True(graniteRepose > sandRepose);

        Span<AvalancheCellState> graniteSlope = stackalloc AvalancheCellState[4];
        Span<AvalancheCellState> sandSlope = stackalloc AvalancheCellState[4];
        for (int i = 0; i < 4; i++)
        {
            float elev = 4.0f - (i * 0.90f);
            graniteSlope[i] = new AvalancheCellState
            {
                SurfaceElevationMeters = elev,
                GranularVolumeM3 = 2.0f,
                InternalFrictionDeg = graniteRepose,
                CellId = (uint)i
            };
            sandSlope[i] = new AvalancheCellState
            {
                SurfaceElevationMeters = elev,
                GranularVolumeM3 = 2.0f,
                InternalFrictionDeg = sandRepose,
                CellId = (uint)i
            };
        }

        for (int step = 0; step < 30; step++)
        {
            GranularAvalanchePhysicsEngine.SimulateGranularCascade(graniteSlope, 1.0f / 60.0f, graniteAprons, out _, out _);
            GranularAvalanchePhysicsEngine.SimulateGranularCascade(sandSlope, 1.0f / 60.0f, sandAprons, out _, out _);
        }

        float graniteRelief = graniteSlope[0].SurfaceElevationMeters - graniteSlope[3].SurfaceElevationMeters;
        float sandRelief = sandSlope[0].SurfaceElevationMeters - sandSlope[3].SurfaceElevationMeters;
        Assert.True(graniteRelief > sandRelief + 0.10f,
            $"Expected Granite cliff relief ({graniteRelief:F3}m) to stay steeper than SoilSand ({sandRelief:F3}m).");
    }

    [Fact]
    public void KineticSievingKernel_And_DetonateStructuralJointEngine_CoarseRockSegregatesUpwardInLiquefiedSoil_ZeroGc()
    {
        // Part A: Direct KineticSievingKernel Brazil-nut segregation of coarse rock clast under fine sand
        Span<SievingCellState> column = stackalloc SievingCellState[5];
        column[0] = new SievingCellState
        {
            MaterialId = (ushort)MaterialId.RockGranite,
            InternalFrictionAngleDeg = 38,
            GrainPackingFraction = 160,
            MeanGrainDiameterMm = 240.0f,
            Flags = GranularCellFlags.Liquefied
        };
        for (int y = 1; y < 5; y++)
        {
            column[y] = new SievingCellState
            {
                MaterialId = (ushort)MaterialId.SoilSand,
                InternalFrictionAngleDeg = 33,
                GrainPackingFraction = 160,
                MeanGrainDiameterMm = 6.0f,
                Flags = GranularCellFlags.Liquefied
            };
        }

        for (int tick = 0; tick < 20; tick++)
        {
            KineticSievingKernel.StepColumnSegregation(column, vibrationalAccelMs2: 18.5f, dtSeconds: 1.0f / 60.0f);
        }

        Assert.Equal((ushort)MaterialId.RockGranite, column[4].MaterialId);
        Assert.True(column[4].SegregationDisplacement >= 4,
            $"Expected coarse rock clast to segregate upward to top of column, displacement={column[4].SegregationDisplacement}.");

        // Part B: Full DetonateStructuralJointEngine liquefied debris column Brazil-nut segregation + 1,000-tick 0B GC
        var world = new VoxelWorld();
        world.GetOrCreateChunk(new ChunkCoord(0, 0, 0));
        for (int x = 2; x <= 6; x++)
        {
            for (int z = 2; z <= 6; z++)
            {
                world.SetVoxel(x, 2, z, new Voxel(MaterialId.RockGranite));
                if (x != 4 || z != 4)
                {
                    for (int y = 3; y <= 6; y++)
                    {
                        world.SetVoxel(x, y, z, new Voxel(MaterialId.RockGranite));
                    }
                }
            }
        }
        var water = Voxel.CreateFluid(MaterialId.LiquidWater, Voxel.StandardRoomTemperatureK, 0, 7);
        world.SetVoxel(4, 3, 4, water);
        world.SetVoxel(4, 4, 4, water);

        var engine = new DetonateStructuralJointEngine(maxBodies: 32, maxJoints: 32, maxDebris: 64, groundPlaneY: 0.0f);
        // Emit RockGranite LOWER than SoilLoam at the exact same column (x=4.50, z=4.50)
        engine.EmitTerrainMicroDebris(new Vector3(4.25f, 3.15f, 4.5f), Vector3.Zero, MaterialId.RockGranite, count: 1);
        engine.EmitTerrainMicroDebris(new Vector3(4.25f, 3.85f, 4.5f), Vector3.Zero, MaterialId.SoilLoam, count: 1);

        bool rockRoseAboveSoil = false;
        for (ulong t = 1; t <= 45; t++)
        {
            engine.StepMicroTick(t, world);

            float rockY = float.NegativeInfinity;
            float soilY = float.PositiveInfinity;
            var debrisSpan = engine.Debris;
            for (int i = 0; i < debrisSpan.Length; i++)
            {
                ref readonly var p = ref debrisSpan[i];
                if (!p.IsActive) continue;
                if (p.Material == MaterialId.RockGranite) rockY = MathF.Max(rockY, p.Position.Y);
                if (p.Material == MaterialId.SoilLoam) soilY = MathF.Min(soilY, p.Position.Y);
            }

            if (float.IsFinite(rockY) && float.IsFinite(soilY) && rockY > soilY)
            {
                rockRoseAboveSoil = true;
                break;
            }
        }

        Assert.True(rockRoseAboveSoil,
            "Expected DetonateStructuralJointEngine Brazil-nut sieving to segregate buried RockGranite clast above finer SoilLoam in liquefied water pit.");

        // Warm up remaining thread-local/JIT paths before strict 1,000-tick 0B GC measurement
        for (ulong t = 46; t < 100; t++)
        {
            engine.StepMicroTick(t, world);
            KineticSievingKernel.StepColumnSegregation(column, 18.5f, 1.0f / 60.0f);
        }

        long allocBefore = GC.GetAllocatedBytesForCurrentThread();
        for (ulong t = 100; t < 1100; t++)
        {
            engine.StepMicroTick(t, world);
            KineticSievingKernel.StepColumnSegregation(column, 18.5f, 1.0f / 60.0f);
        }
        long allocAfter = GC.GetAllocatedBytesForCurrentThread();

        Assert.Equal(0L, allocAfter - allocBefore);
    }

    [Fact]
    public void GreedyVoxelMesher_CurvedShorelineFluid_EmitsSmoothFluidNormalsAndContinuousCornersWithoutSpikes()
    {
        var world = new VoxelWorld();
        var chunk = world.GetOrCreateChunk(new ChunkCoord(0, 0, 0));

        // Solid floor at y=1
        for (int x = 1; x <= 14; x++)
        {
            for (int z = 1; z <= 14; z++)
            {
                chunk.SetVoxel(x, 1, z, new Voxel(MaterialId.RockGranite));
            }
        }

        // Raised granite bank along one arc (meniscus contact) + open dry floor along the rest (shoreline taper)
        chunk.SetVoxel(4, 2, 7, new Voxel(MaterialId.RockGranite));
        chunk.SetVoxel(4, 2, 8, new Voxel(MaterialId.RockGranite));
        chunk.SetVoxel(5, 2, 9, new Voxel(MaterialId.RockGranite));

        // Curved circular shoreline fluid pool at y=2
        var water = Voxel.CreateFluid(MaterialId.LiquidWater, Voxel.StandardRoomTemperatureK, 0, 7).WithFluidVolume(255);
        for (int x = 5; x <= 10; x++)
        {
            for (int z = 4; z <= 10; z++)
            {
                int dx = x - 7;
                int dz = z - 7;
                if ((dx * dx) + (dz * dz) <= 7 && !chunk.GetVoxel(x, 2, z).IsSolid)
                {
                    chunk.SetVoxel(x, 2, z, water);
                }
            }
        }

        var mesher = new GreedyVoxelMesher();
        var meshData = new ChunkMeshData();
        try
        {
            mesher.GenerateMesh(chunk, meshData, world);
            Assert.True(meshData.FluidVertexCount > 0 && meshData.FluidIndexCount > 0);

            int nonFlatNormalCount = 0;
            var cornerElevations = new Dictionary<(int X, int Z), List<float>>();
            var cornerNormals = new Dictionary<(int X, int Z), List<Vector3>>();

            // Walk emitted fluid triangles (2 triangles = 1 quad, 4 vertices per quad)
            for (int q = 0; q < meshData.FluidQuadCount; q++)
            {
                int baseV = q * 4;
                float minQuadY = float.MaxValue;
                float maxQuadY = float.MinValue;
                bool isTopSurfaceQuad = true;

                for (int k = 0; k < 4; k++)
                {
                    Vector3 v = meshData.FluidVertices[baseV + k];
                    Vector3 n = meshData.FluidNormals[baseV + k];

                    Assert.True(float.IsFinite(v.X) && float.IsFinite(v.Y) && float.IsFinite(v.Z));
                    Assert.True(float.IsFinite(n.X) && float.IsFinite(n.Y) && float.IsFinite(n.Z));
                    Assert.InRange(n.Length(), 0.99f, 1.01f);

                    if (n.Y <= 0.1f)
                    {
                        isTopSurfaceQuad = false;
                    }
                    minQuadY = MathF.Min(minQuadY, v.Y);
                    maxQuadY = MathF.Max(maxQuadY, v.Y);
                }

                if (!isTopSurfaceQuad) continue;

                // Top fluid surface must stay within valid fractional/meniscus bounds [2.03m .. 3.08m]
                Assert.True(minQuadY >= 2.03f && maxQuadY <= 3.08f,
                    $"Fluid quad elevation [{minQuadY:F3}, {maxQuadY:F3}] outside physical meniscus/shoreline bounds.");

                bool isSlopedQuad = (maxQuadY - minQuadY) > 1e-3f;
                bool quadHasSlopedNormal = false;

                for (int k = 0; k < 4; k++)
                {
                    Vector3 v = meshData.FluidVertices[baseV + k];
                    Vector3 n = meshData.FluidNormals[baseV + k];

                    if (MathF.Abs(n.X) > 0.02f || MathF.Abs(n.Z) > 0.02f)
                    {
                        nonFlatNormalCount++;
                        quadHasSlopedNormal = true;
                    }

                    var key = ((int)MathF.Round(v.X), (int)MathF.Round(v.Z));
                    if (!cornerElevations.TryGetValue(key, out var yList))
                    {
                        yList = new List<float>();
                        cornerElevations[key] = yList;
                    }
                    yList.Add(v.Y);

                    if (isSlopedQuad)
                    {
                        if (!cornerNormals.TryGetValue(key, out var nList))
                        {
                            nList = new List<Vector3>();
                            cornerNormals[key] = nList;
                        }
                        nList.Add(n);
                    }
                }

                if (isSlopedQuad)
                {
                    Assert.True(quadHasSlopedNormal,
                        $"Sloped/shoreline fluid quad [{minQuadY:F3}, {maxQuadY:F3}] emitted flat unit-Y normals instead of smooth FluidNormals.");
                }
            }

            Assert.True(nonFlatNormalCount >= 8,
                $"Expected curved/shoreline fluid transitions to emit smooth sloped FluidNormals (non-UnitY), got {nonFlatNormalCount}.");

            // Every shared grid corner across adjacent fluid quads must have identical elevation
            foreach (var kvp in cornerElevations)
            {
                List<float> ys = kvp.Value;
                for (int i = 1; i < ys.Count; i++)
                {
                    Assert.True(MathF.Abs(ys[i] - ys[0]) < 1e-4f,
                        $"Shared fluid corner {kvp.Key} had discontinuous elevation seam: {ys[0]:F4} vs {ys[i]:F4}.");
                }
            }

            // Every shared grid corner across sloped/shoreline fluid quads must have matching smooth FluidNormals
            foreach (var kvp in cornerNormals)
            {
                List<Vector3> ns = kvp.Value;
                for (int i = 1; i < ns.Count; i++)
                {
                    Assert.True(Vector3.Distance(ns[i], ns[0]) < 1e-3f,
                        $"Shared sloped fluid corner {kvp.Key} had discontinuous normal: {ns[0]} vs {ns[i]}.");
                }
            }

            // Verify curved shoreline corners feather smoothly without isolated 1m spikes or interior drop-out holes
            foreach (var kvp in cornerElevations)
            {
                (int cx, int cz) = kvp.Key;
                float cy = kvp.Value[0];

                bool touchesDryAir = false;
                for (int dz = -1; dz <= 0; dz++)
                {
                    for (int dx = -1; dx <= 0; dx++)
                    {
                        Voxel v = world.GetVoxel(cx + dx, 2, cz + dz);
                        if (v.IsAir) touchesDryAir = true;
                    }
                }
                if (touchesDryAir)
                {
                    Assert.True(cy < 2.85f,
                        $"Shoreline corner ({cx},{cz}) touching dry air spiked to {cy:F3}m instead of feathering smoothly.");
                }
                else
                {
                    Assert.InRange(cy, 2.95f, 3.08f);
                }
            }
        }
        finally
        {
            meshData.ReturnToPool();
        }
    }

    [Fact]
    public void DualContourMesher_ThinRockOverhang_PreservesValidNonDegenerateUndersideQuads()
    {
        var world = new VoxelWorld();
        var chunk = world.GetOrCreateChunk(new ChunkCoord(0, 0, 0));

        // Solid natural sandstone floor y=1..2
        for (int x = 1; x <= 14; x++)
        {
            for (int z = 1; z <= 14; z++)
            {
                chunk.SetVoxel(x, 1, z, new Voxel(MaterialId.RockSandstone));
                chunk.SetVoxel(x, 2, z, new Voxel(MaterialId.RockSandstone));
            }
        }

        // Rock pillar at x=2..4, y=3..9, z=4..8
        for (int x = 2; x <= 4; x++)
        {
            for (int y = 3; y <= 9; y++)
            {
                for (int z = 4; z <= 8; z++)
                {
                    chunk.SetVoxel(x, y, z, new Voxel(MaterialId.RockSandstone));
                }
            }
        }

        // Thin 2-voxel-thick horizontal rock overhang jutting out at x=5..11, y=8..9, z=4..8 over open air y=3..7
        for (int x = 5; x <= 11; x++)
        {
            for (int y = 8; y <= 9; y++)
            {
                for (int z = 4; z <= 8; z++)
                {
                    chunk.SetVoxel(x, y, z, new Voxel(MaterialId.RockSandstone));
                }
            }
        }

        var mesher = new DualContourMesher();
        var meshData = new ChunkMeshData();
        try
        {
            mesher.GenerateMesh(chunk, meshData, world);

            Assert.True(meshData.VertexCount > 0 && meshData.TriangleCount > 0,
                "Expected DualContourMesher to generate valid solid geometry for rock overhang.");
            Assert.Equal(0, meshData.IndexCount % 3);

            var undersideCentroids = new List<Vector3>();
            int topOverhangTriangles = 0;

            for (int t = 0; t < meshData.TriangleCount; t++)
            {
                int i0 = meshData.Indices[(t * 3) + 0];
                int i1 = meshData.Indices[(t * 3) + 1];
                int i2 = meshData.Indices[(t * 3) + 2];

                Assert.InRange(i0, 0, meshData.VertexCount - 1);
                Assert.InRange(i1, 0, meshData.VertexCount - 1);
                Assert.InRange(i2, 0, meshData.VertexCount - 1);
                Assert.True(i0 != i1 && i1 != i2 && i2 != i0, "Triangle must reference 3 distinct vertices.");

                Vector3 p0 = meshData.Vertices[i0];
                Vector3 p1 = meshData.Vertices[i1];
                Vector3 p2 = meshData.Vertices[i2];
                Vector3 n0 = meshData.Normals[i0];
                Vector3 n1 = meshData.Normals[i1];
                Vector3 n2 = meshData.Normals[i2];

                Assert.True(float.IsFinite(p0.X) && float.IsFinite(p0.Y) && float.IsFinite(p0.Z));
                Assert.True(float.IsFinite(p1.X) && float.IsFinite(p1.Y) && float.IsFinite(p1.Z));
                Assert.True(float.IsFinite(p2.X) && float.IsFinite(p2.Y) && float.IsFinite(p2.Z));

                float twiceArea = Vector3.Cross(p1 - p0, p2 - p0).Length();
                Assert.True(twiceArea > 1e-4f,
                    $"Degenerate zero-area triangle emitted at t={t}: twiceArea={twiceArea}");

                Vector3 centroid = (p0 + p1 + p2) / 3.0f;
                Vector3 avgNormal = Vector3.Normalize(n0 + n1 + n2);

                if (centroid.X >= 5.5f && centroid.X <= 10.5f && centroid.Z >= 4.5f && centroid.Z <= 7.5f)
                {
                    if (centroid.Y >= 6.5f && centroid.Y <= 8.8f && avgNormal.Y < -0.35f)
                    {
                        undersideCentroids.Add(centroid);
                    }
                    else if (centroid.Y >= 8.8f && centroid.Y <= 10.8f && avgNormal.Y > 0.35f)
                    {
                        topOverhangTriangles++;
                    }
                }
            }

            Assert.True(topOverhangTriangles >= 8,
                $"Expected valid top overhang surface triangles, got {topOverhangTriangles}.");
            Assert.True(undersideCentroids.Count >= 8,
                $"Expected valid underside overhang triangles to be preserved (not dropped), got {undersideCentroids.Count}.");

            // Ensure continuous underside quad coverage across the interior overhang span (no holes/dropped underside quads)
            for (int x = 6; x <= 9; x++)
            {
                for (int z = 5; z <= 7; z++)
                {
                    float px = x + 0.5f;
                    float pz = z + 0.5f;
                    bool covered = false;
                    foreach (Vector3 c in undersideCentroids)
                    {
                        float dx = c.X - px;
                        float dz = c.Z - pz;
                        if ((dx * dx) + (dz * dz) <= 1.25f * 1.25f)
                        {
                            covered = true;
                            break;
                        }
                    }
                    Assert.True(covered, $"Missing underside overhang triangle coverage beneath ({px}, {pz}).");
                }
            }
        }
        finally
        {
            meshData.ReturnToPool();
        }
    }

    private static int CountMaterial(VoxelWorld world, MaterialId mat, int minX, int maxX, int minY, int maxY, int minZ, int maxZ)
    {
        int count = 0;
        for (int x = minX; x <= maxX; x++)
        {
            for (int y = minY; y <= maxY; y++)
            {
                for (int z = minZ; z <= maxZ; z++)
                {
                    if (world.GetVoxel(x, y, z).Material == mat)
                    {
                        count++;
                    }
                }
            }
        }
        return count;
    }
}
