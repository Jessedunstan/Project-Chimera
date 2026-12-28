using System;
using System.Numerics;
using Chimera.Core.Ecology;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Simulation;
using Chimera.Core.Voxels;
using Xunit;

namespace Chimera.Tests.Ecology;

public sealed class BioluminescentSporeLanternEngineTests
{
    private static void PopulateMoistAeratedCavern(VoxelWorld world, Vector3 pos, float moisture01 = 0.90f)
    {
        int cx = (int)MathF.Floor(pos.X);
        int cy = (int)MathF.Floor(pos.Y);
        int cz = (int)MathF.Floor(pos.Z);

        var soilSliders = new VoxelSliderVector(
            moisture01: moisture01,
            floraGrowth01: 0.50f,
            aggregateGravel01: 0.10f,
            strain01: 0.0f,
            siltLevel03: 2);

        Voxel moistSoil = Voxel.CreateSolid(MaterialId.SoilLoam, temperatureK: 293, sliders: soilSliders);

        for (int dz = -1; dz <= 1; dz++)
        {
            for (int dx = -1; dx <= 1; dx++)
            {
                world.SetVoxel(cx + dx, cy - 1, cz + dz, moistSoil);
                world.SetVoxel(cx + dx, cy, cz + dz, Voxel.Air);
                world.SetVoxel(cx + dx, cy + 1, cz + dz, Voxel.Air);
            }
        }
    }

    private static void PopulateDryRockPocket(VoxelWorld world, Vector3 pos, bool entombed)
    {
        int cx = (int)MathF.Floor(pos.X);
        int cy = (int)MathF.Floor(pos.Y);
        int cz = (int)MathF.Floor(pos.Z);

        Voxel dryRock = Voxel.CreateSolid(MaterialId.RockGranite, temperatureK: 293, sliders: VoxelSliderVector.Default);

        for (int dz = -1; dz <= 1; dz++)
        {
            for (int dx = -1; dx <= 1; dx++)
            {
                world.SetVoxel(cx + dx, cy - 1, cz + dz, dryRock);
                world.SetVoxel(cx + dx, cy, cz + dz, entombed ? dryRock : Voxel.Air);
                world.SetVoxel(cx + dx, cy + 1, cz + dz, entombed ? dryRock : Voxel.Air);
            }
        }
    }

    private static void PopulateSubmergedWaterPocket(VoxelWorld world, Vector3 pos)
    {
        int cx = (int)MathF.Floor(pos.X);
        int cy = (int)MathF.Floor(pos.Y);
        int cz = (int)MathF.Floor(pos.Z);

        Voxel water = Voxel.CreateFluid(MaterialId.LiquidWater, temperatureK: 290, fluidDepth: 7);
        Voxel soil = Voxel.CreateSolid(MaterialId.SoilLoam, temperatureK: 290, sliders: new VoxelSliderVector(0.95f, 0.2f, 0.1f, 0f, 2));

        for (int dz = -1; dz <= 1; dz++)
        {
            for (int dx = -1; dx <= 1; dx++)
            {
                world.SetVoxel(cx + dx, cy - 1, cz + dz, soil);
                world.SetVoxel(cx + dx, cy, cz + dz, water);
                world.SetVoxel(cx + dx, cy + 1, cz + dz, water);
            }
        }
    }

    [Fact]
    public void MichaelisMentenKinetics_MatchesExactFormula_AndGuardsInvalidInputs()
    {
        const float vMax = BioluminescentSporeLanternEngine.DefaultVMaxMmPerSec;
        const float km = BioluminescentSporeLanternEngine.DefaultKmMm;

        // At [S] == K_m, enzymatic velocity must equal V_max / 2
        float halfMax = BioluminescentSporeLanternEngine.ComputeMichaelisMentenRate(km, vMax, km);
        Assert.Equal(vMax * 0.5f, halfMax, precision: 5);

        float lowS = BioluminescentSporeLanternEngine.ComputeMichaelisMentenRate(0.25f * km, vMax, km);
        float highS = BioluminescentSporeLanternEngine.ComputeMichaelisMentenRate(4.0f * km, vMax, km);
        float saturatingS = BioluminescentSporeLanternEngine.ComputeMichaelisMentenRate(100.0f * km, vMax, km);

        Assert.True(lowS > 0.0f && lowS < halfMax);
        Assert.True(halfMax < highS && highS < saturatingS);
        Assert.True(saturatingS < vMax && saturatingS > 0.98f * vMax);

        // Zero, negative, or non-finite parameters fail safely to 0
        Assert.Equal(0.0f, BioluminescentSporeLanternEngine.ComputeMichaelisMentenRate(0.0f, vMax, km));
        Assert.Equal(0.0f, BioluminescentSporeLanternEngine.ComputeMichaelisMentenRate(-1.0f, vMax, km));
        Assert.Equal(0.0f, BioluminescentSporeLanternEngine.ComputeMichaelisMentenRate(1.0f, 0.0f, km));
        Assert.Equal(0.0f, BioluminescentSporeLanternEngine.ComputeMichaelisMentenRate(1.0f, vMax, 0.0f));
        Assert.Equal(0.0f, BioluminescentSporeLanternEngine.ComputeMichaelisMentenRate(float.NaN, vMax, km));
        Assert.Equal(0.0f, BioluminescentSporeLanternEngine.ComputeMichaelisMentenRate(1.0f, float.PositiveInfinity, km));
    }

    [Fact]
    public void HypoxicQuenching_MoistureCoupling_AndFeedLuciferin_GateLuminanceInVoxelWorld()
    {
        var engine = new BioluminescentSporeLanternEngine();
        var world = new VoxelWorld();

        Vector3 moistAirPos = new(10.5f, 30.5f, 10.5f);
        Vector3 dryAirPos = new(26.5f, 30.5f, 10.5f);
        Vector3 submergedPos = new(42.5f, 30.5f, 10.5f);
        Vector3 entombedPos = new(58.5f, 30.5f, 10.5f);

        PopulateMoistAeratedCavern(world, moistAirPos, moisture01: 0.92f);
        PopulateDryRockPocket(world, dryAirPos, entombed: false);
        PopulateSubmergedWaterPocket(world, submergedPos);
        PopulateDryRockPocket(world, entombedPos, entombed: true);

        uint moistId = engine.RegisterLantern(moistAirPos, initialLuciferinMm: 0.25f, initialMoisture01: 0.50f);
        uint dryId = engine.RegisterLantern(dryAirPos, initialLuciferinMm: 1.50f, initialMoisture01: 0.50f);
        uint submergedId = engine.RegisterLantern(submergedPos, initialLuciferinMm: 3.00f, initialMoisture01: 0.80f);
        uint entombedId = engine.RegisterLantern(entombedPos, initialLuciferinMm: 3.00f, initialMoisture01: 0.50f);

        for (ulong t = 1; t <= 120; t++)
        {
            engine.Step(t, world);
        }

        Assert.True(engine.TryGetNode(moistId, out BioluminescentSporeLanternNode moistNode));
        Assert.True(engine.TryGetNode(dryId, out BioluminescentSporeLanternNode dryNode));
        Assert.True(engine.TryGetNode(submergedId, out BioluminescentSporeLanternNode submergedNode));
        Assert.True(engine.TryGetNode(entombedId, out BioluminescentSporeLanternNode entombedNode));

        // Aerated moist soil vs dry rock moisture coupling
        Assert.True(moistNode.Moisture01 > 0.70f, $"Expected moist soil moisture > 0.70, got {moistNode.Moisture01}.");
        Assert.True(dryNode.Moisture01 < 0.25f, $"Expected dry rock moisture < 0.25, got {dryNode.Moisture01}.");
        Assert.Equal((byte)0, moistNode.OxygenQuenched);
        Assert.True(moistNode.LuminanceLux > BioluminescentSporeLanternEngine.MinFogRevealLux);
        Assert.True(moistNode.EffectiveLightRadiusMeters > 1.5f);

        // Submerged and entombed lanterns must both quench via oxygen gating
        Assert.Equal((byte)1, submergedNode.OxygenQuenched);
        Assert.True(submergedNode.OxygenFraction01 < BioluminescentSporeLanternEngine.OxygenQuenchThreshold);
        Assert.Equal(0.0f, submergedNode.ReactionRateMmPerSec);
        Assert.Equal(0.0f, submergedNode.LuminanceLux);
        Assert.Equal(0.0f, submergedNode.EffectiveLightRadiusMeters);

        Assert.Equal((byte)1, entombedNode.OxygenQuenched);
        Assert.True(entombedNode.OxygenFraction01 < BioluminescentSporeLanternEngine.OxygenQuenchThreshold);
        Assert.Equal(0.0f, entombedNode.ReactionRateMmPerSec);
        Assert.Equal(0.0f, entombedNode.LuminanceLux);

        // FeedLuciferin validation and kinetic boost
        float preFeedLux = moistNode.LuminanceLux;
        float preFeedRate = moistNode.ReactionRateMmPerSec;
        Assert.False(engine.FeedLuciferin(moistId, 0.0f));
        Assert.False(engine.FeedLuciferin(moistId, float.NaN));
        Assert.False(engine.FeedLuciferin(99999u, 1.0f));
        Assert.True(engine.FeedLuciferin(moistId, 5.0f));

        engine.Step(121UL, world);
        Assert.True(engine.TryGetNode(moistId, out BioluminescentSporeLanternNode fedNode));
        Assert.True(fedNode.ReactionRateMmPerSec > preFeedRate,
            $"Expected luciferin feeding to raise reaction rate from {preFeedRate} to {fedNode.ReactionRateMmPerSec}.");
        Assert.True(fedNode.LuminanceLux > preFeedLux,
            $"Expected luciferin feeding to raise luminance from {preFeedLux} to {fedNode.LuminanceLux}.");

        BioluminescentSporeLanternSnapshotFrame snap = engine.GetSnapshot();
        Assert.Equal(4, snap.ActiveLanternCount);
        Assert.Equal(2, snap.OxygenQuenchedCount);
        Assert.Equal(2, snap.GlowingLanternCount);
    }

    [Fact]
    public void SubterraneanFogOfWar_RayOccludedReveal_AndCausalFluxBus_EmitAndSample()
    {
        var engine = new BioluminescentSporeLanternEngine();
        var world = new VoxelWorld();
        var fogOfWar = new SubterraneanFogOfWarEngine(world);
        var fluxBus = new CausalFluxBus();

        engine.AttachFluxBus(fluxBus);

        // Open chamber around (20.5, 20.5, 20.5) with a tall solid granite occluder wall at x = 24
        Vector3 lanternPos = new(20.5f, 20.5f, 20.5f);
        PopulateMoistAeratedCavern(world, lanternPos, moisture01: 0.90f);

        Voxel granite = Voxel.CreateSolid(MaterialId.RockGranite, temperatureK: 293);
        for (int y = 14; y <= 26; y++)
        {
            for (int z = 14; z <= 26; z++)
            {
                world.SetVoxel(24, y, z, granite);
                world.SetVoxel(25, y, z, granite);
            }
        }

        // Second lantern at far side for thermal/hydrology CausalFluxBus sampling test
        Vector3 fluxReceiverPos = new(60.5f, 20.5f, 20.5f);
        PopulateDryRockPocket(world, fluxReceiverPos, entombed: false);

        uint lanternId = engine.RegisterLantern(lanternPos, initialLuciferinMm: 4.0f, initialMoisture01: 0.85f);
        uint hydroReceiverId = engine.RegisterLantern(fluxReceiverPos, initialLuciferinMm: 2.0f, initialMoisture01: 0.40f);

        // Run ticks so FogRevealIntervalTicks and FluxEmitIntervalTicks both execute
        for (ulong t = 1; t <= 60; t++)
        {
            if (t % 4 == 0)
            {
                fluxBus.Emit(CausalFluxQuantum.Create(
                    fluxReceiverPos,
                    magnitude: 4.5f,
                    radiusMeters: 5.0f,
                    emittedTick: t,
                    CausalFluxKind.HydrologyPressure,
                    sourcePillarId: 10));
            }

            engine.Step(t, world, fogOfWar, fluxBus);
        }

        // Trigger explicit pulse and verify somatic flux emission
        Assert.True(engine.TriggerPulse(lanternId, intensity01: 1.5f, microTickIndex: 61UL, fluxBus));
        engine.Step(61UL, world, fogOfWar, fluxBus);

        // Fog-of-War ray-occlusion assertions:
        // Open air before wall & front face of wall at x=24 must be revealed
        Assert.NotEqual(DiscoveryState.Undiscovered, fogOfWar.GetDiscoveryState(22, 20, 20));
        Assert.NotEqual(DiscoveryState.Undiscovered, fogOfWar.GetDiscoveryState(23, 20, 20));
        Assert.NotEqual(DiscoveryState.Undiscovered, fogOfWar.GetDiscoveryState(24, 20, 20));

        // Shadowed space strictly behind the thick granite wall (x=27..29, y=20, z=20) must remain Undiscovered
        Assert.Equal(DiscoveryState.Undiscovered, fogOfWar.GetDiscoveryState(27, 20, 20));
        Assert.Equal(DiscoveryState.Undiscovered, fogOfWar.GetDiscoveryState(28, 20, 20));

        Assert.True(engine.TryGetNode(lanternId, out BioluminescentSporeLanternNode lantern));
        Assert.True(lantern.FogCellsRevealedByNode > 0);
        Assert.True(engine.FogCellsRevealed > 0);
        Assert.True(engine.TotalPulsesTriggered >= 1UL);
        Assert.True(engine.TotalSporesDispersedCount >= 1UL);

        // CausalFluxBus Emit verification
        float somaticFlux = fluxBus.Sample(lanternPos, CausalFluxKind.BioElectricSomatic, 61UL);
        Assert.True(somaticFlux > 0.0f, $"Expected BioElectricSomatic flux > 0 around pulsing lantern, got {somaticFlux}.");

        // CausalFluxBus Sample verification (hydrology keeps receiver more hydrated than dry-rock baseline)
        Assert.True(engine.TryGetNode(hydroReceiverId, out BioluminescentSporeLanternNode hydroNode));
        float hydratedMoisture = hydroNode.Moisture01;

        // Now inject strong Thermal flux to verify temperature rise and desiccation
        for (ulong t = 62; t <= 120; t++)
        {
            fluxBus.Emit(CausalFluxQuantum.Create(
                fluxReceiverPos,
                magnitude: 8.0f,
                radiusMeters: 5.0f,
                emittedTick: t,
                CausalFluxKind.Thermal,
                sourcePillarId: 12));
            engine.Step(t, world, fogOfWar, fluxBus);
        }

        Assert.True(engine.TryGetNode(hydroReceiverId, out BioluminescentSporeLanternNode heatedNode));
        Assert.True(heatedNode.TemperatureK > 294.0f,
            $"Expected Thermal flux to warm lantern above 294 K, got {heatedNode.TemperatureK} K.");
        Assert.True(heatedNode.Moisture01 < hydratedMoisture,
            $"Expected Thermal desiccation to lower moisture from {hydratedMoisture} to {heatedNode.Moisture01}.");
    }

    [Fact]
    public void SteadyState1000Ticks_WithVoxelWorldFogOfWarFluxBusAndDoubleBufferedSnapshot_ZeroHeapAllocation()
    {
        var engine = new BioluminescentSporeLanternEngine();
        var world = new VoxelWorld();
        var fogOfWar = new SubterraneanFogOfWarEngine(world);
        var fluxBus = new CausalFluxBus();

        engine.AttachFluxBus(fluxBus);

        Vector3 p1 = new(16.5f, 20.5f, 16.5f);
        Vector3 p2 = new(21.5f, 20.5f, 16.5f);

        PopulateMoistAeratedCavern(world, p1, moisture01: 0.90f);
        PopulateMoistAeratedCavern(world, p2, moisture01: 0.85f);

        uint id1 = engine.RegisterLantern(p1, initialLuciferinMm: 3.0f, initialMoisture01: 0.85f);
        uint id2 = engine.RegisterLantern(p2, initialLuciferinMm: 2.5f, initialMoisture01: 0.80f);

        Span<BioluminescentSporeLanternNode> nodeScratch = stackalloc BioluminescentSporeLanternNode[BioluminescentSporeLanternEngine.MaxLanternNodes];

        // Warmup ticks so all reachable FogOfWar chunk masks, VoxelWorld chunks, and JIT paths settle
        for (ulong t = 1; t <= 120; t++)
        {
            if (t % 30 == 0)
            {
                fluxBus.Emit(CausalFluxQuantum.Create(p1, 1.2f, 6.0f, t, CausalFluxKind.HydrologyPressure, sourcePillarId: 10));
            }

            _ = engine.Step(t, world, fogOfWar, fluxBus);
            _ = fluxBus.Sample(p1, CausalFluxKind.BioElectricSomatic, t);
            _ = engine.GetSnapshot();
            _ = engine.SnapshotBuffer.Current;
            _ = engine.TryGetNode(id1, out _);
            _ = engine.CopyNodesTo(nodeScratch);
        }

        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();

        long allocBefore = GC.GetAllocatedBytesForCurrentThread();

        for (ulong t = 121; t <= 1120; t++)
        {
            if (t % 30 == 0)
            {
                fluxBus.Emit(CausalFluxQuantum.Create(p1, 1.2f, 6.0f, t, CausalFluxKind.HydrologyPressure, sourcePillarId: 10));
            }

            BioluminescentSporeLanternSnapshotFrame snap = engine.Step(t, world, fogOfWar, fluxBus);
            float somaticFlux = fluxBus.Sample(p1, CausalFluxKind.BioElectricSomatic, t);
            BioluminescentSporeLanternSnapshotBuffer doubleBuf = engine.SnapshotBuffer.Current;

            Assert.True(doubleBuf.Initialized);
            Assert.True(doubleBuf.NodeCount == 2);
            Assert.True(snap.MicroTickIndex == t);
            Assert.True(doubleBuf.Summary.MicroTickIndex == t);
            Assert.True(snap.ActiveLanternCount == 2);
            Assert.True(float.IsFinite(somaticFlux));
            Assert.True(float.IsFinite(snap.TotalLuminanceLux));
            Assert.True(float.IsFinite(snap.PeakLuminanceLux));
            Assert.True(float.IsFinite(snap.MeanLuciferinMm));
            Assert.True(float.IsFinite(snap.MeanReactionRateMmPerSec));
            Assert.True(float.IsFinite(snap.MeanOxygenFraction01));
            Assert.True(float.IsFinite(snap.MeanMoisture01));
            Assert.True(float.IsFinite(snap.MeanSporeCloudDensityPerM3));

            int copied = engine.CopyNodesTo(nodeScratch);
            Assert.True(copied == 2);

            for (int i = 0; i < copied; i++)
            {
                ref readonly BioluminescentSporeLanternNode n = ref nodeScratch[i];
                Assert.True(float.IsFinite(n.LuciferinConcentrationMm));
                Assert.True(float.IsFinite(n.ReactionRateMmPerSec));
                Assert.True(float.IsFinite(n.LuminanceLux));
                Assert.True(float.IsFinite(n.EffectiveLightRadiusMeters));
                Assert.True(float.IsFinite(n.SporeCloudDensityPerM3));
                Assert.True(float.IsFinite(n.TemperatureK));
            }

            Assert.True(engine.TryGetNode(id2, out BioluminescentSporeLanternNode n2));
            Assert.True(n2.IsActive != 0);
        }

        long allocAfter = GC.GetAllocatedBytesForCurrentThread();
        Assert.Equal(0L, allocAfter - allocBefore);
    }
}
