using System;
using System.Numerics;
using Chimera.Core.Macro.Acoustics;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Physics;
using Chimera.Core.Simulation;
using Chimera.Core.Voxels;
using Xunit;

namespace Chimera.Tests.Physics;

public sealed class RunestoneResonanceBellEngineTests
{
    private static VoxelWorld BuildCavernChamber(Vector3 center, int halfExtent, MaterialId wallMat = MaterialId.RockBasalt)
    {
        var world = new VoxelWorld();
        int cx = (int)MathF.Floor(center.X);
        int cy = (int)MathF.Floor(center.Y);
        int cz = (int)MathF.Floor(center.Z);
        var wall = Voxel.CreateSolid(wallMat, 290);

        // Floor plinth support + 6 enclosing walls along cardinal echo rays
        for (int dx = -2; dx <= 2; dx++)
        {
            for (int dz = -2; dz <= 2; dz++)
            {
                world.SetVoxel(cx + dx, cy - 1, cz + dz, wall);
            }
        }

        for (int a = -2; a <= 2; a++)
        {
            for (int b = -2; b <= 2; b++)
            {
                world.SetVoxel(cx + halfExtent, cy + 1 + a, cz + b, wall);
                world.SetVoxel(cx - halfExtent, cy + 1 + a, cz + b, wall);
                world.SetVoxel(cx + a, cy + 1 + halfExtent, cz + b, wall);
                world.SetVoxel(cx + a, cy + 1 - halfExtent, cz + b, wall);
                world.SetVoxel(cx + a, cy + 1 + b, cz + halfExtent, wall);
                world.SetVoxel(cx + a, cy + 1 + b, cz - halfExtent, wall);
            }
        }

        return world;
    }

    [Fact]
    public void RegisterBell_PullRope_AndSnapshot_WorkWithinCapacityAndResetCleanly()
    {
        var engine = new RunestoneResonanceBellEngine();

        Assert.Equal(0, engine.BellCount);
        Assert.Equal(0, engine.EventCount);
        Assert.True(engine.SnapshotBuffer.Current.Initialized);
        Assert.Equal(0, engine.SnapshotBuffer.Current.BellCount);

        // Non-finite positions must be rejected
        Assert.Equal(0u, engine.RegisterBell(new Vector3(float.NaN, 10.0f, 10.0f)));
        Assert.Equal(0u, engine.RegisterBell(new Vector3(10.0f, float.NegativeInfinity, 10.0f)));

        Vector3 bellPos = new(16.5f, 20.0f, 16.5f);
        uint id = engine.RegisterBell(
            bellPos,
            facingYawRad: 0.4f,
            kind: RunestoneBellKind.WardChime,
            bronzeMassKg: 240.0f,
            bellRadiusMeters: 0.44f,
            strikerMassKg: 16.0f,
            pendulumLengthMeters: 0.85f,
            castFlawConcentration: 8.0f);

        Assert.True(id != 0u);
        Assert.Equal(1, engine.BellCount);
        Assert.True(engine.Bells[0].FundamentalHz > 20.0f);
        Assert.True(engine.Bells[0].ShatterEnergyJ > 0.0f);

        // Unknown IDs and non-finite inputs fail cleanly
        Assert.False(engine.PullRope(9999u, 25.0f));
        Assert.False(engine.PullRope(id, float.NaN));
        Assert.False(engine.TuneBell(id, float.PositiveInfinity));
        Assert.False(engine.SetRopeDrive(id, float.NaN));

        // Pull rope -> swings striker and tolls bell within ~20 ticks
        Assert.True(engine.PullRope(id, 42.0f));
        bool sawRopePull = false;
        for (int e = 0; e < engine.RecentEvents.Length; e++)
        {
            if (engine.RecentEvents[e].Kind == RunestoneBellEventKind.RopePull) sawRopePull = true;
        }
        Assert.True(sawRopePull);

        bool tolled = false;
        for (ulong t = 1; t <= 40; t++)
        {
            engine.Step(t);
            if (engine.Bells[0].TollCount >= 1u)
            {
                tolled = true;
                break;
            }
        }

        Assert.True(tolled);
        ref readonly RunestoneBellNode b = ref engine.Bells[0];
        Assert.True(b.IsRinging);
        Assert.True(b.RingEnergyJ > 1.0f);
        Assert.True(b.SplAt1mDb > RunestoneResonanceBellEngine.AudibleSplDb);

        RunestoneResonanceBellSnapshot snap = engine.SnapshotBuffer.Current;
        Assert.True(snap.Initialized);
        Assert.Equal(1, snap.BellCount);
        Assert.Equal(engine.LatestFrame, snap.Frame);
        Assert.Equal(b.RingEnergyJ, snap.Bells[0].RingEnergyJ);

        // Capacity limit: MaxBells = 12
        for (int i = 1; i < RunestoneResonanceBellEngine.MaxBells; i++)
        {
            Assert.True(engine.RegisterBell(new Vector3(20.0f + (i * 4.0f), 20.0f, 16.5f)) != 0u);
        }
        Assert.Equal(RunestoneResonanceBellEngine.MaxBells, engine.BellCount);
        Assert.Equal(0u, engine.RegisterBell(new Vector3(120.0f, 20.0f, 16.5f)));

        engine.Reset();
        Assert.Equal(0, engine.BellCount);
        Assert.Equal(0, engine.SnapshotBuffer.Current.BellCount);
        Assert.Equal(0, engine.SnapshotBuffer.Current.Frame.ActiveBellCount);
    }

    [Fact]
    public void SampleMoraleAura_AttenuatesWithDistanceAndStopsWhenShattered()
    {
        var engine = new RunestoneResonanceBellEngine();
        Vector3 bellPos = new(16.5f, 20.0f, 16.5f);
        uint id = engine.RegisterBell(
            bellPos,
            kind: RunestoneBellKind.WardChime,
            castFlawConcentration: 20.0f);

        Assert.Equal(0.0f, engine.SampleMoraleAura(bellPos));

        Assert.True(engine.PullRope(id, 22.0f));
        ulong tick = 0;
        for (ulong t = 1; t <= 1200; t++)
        {
            tick = t;
            engine.Step(t);
            if (engine.Bells[0].TollCount >= 1u && engine.Bells[0].SplAt1mDb <= 74.0f) break;
        }
        Assert.True(engine.Bells[0].TollCount >= 1u);
        Assert.True(engine.Bells[0].SplAt1mDb > 55.0f);

        float nearMorale = engine.SampleMoraleAura(bellPos + new Vector3(1.5f, 0.0f, 0.0f));
        float midMorale = engine.SampleMoraleAura(bellPos + new Vector3(10.0f, 0.0f, 0.0f));
        float farMorale = engine.SampleMoraleAura(bellPos + new Vector3(200.0f, 0.0f, 0.0f));

        Assert.True(nearMorale > 0.25f, $"Expected near morale > 0.25, got {nearMorale}.");
        Assert.True(midMorale > 0.0f && midMorale < nearMorale, $"Expected attenuation with distance (near={nearMorale}, mid={midMorale}).");
        Assert.Equal(0.0f, farMorale);

        // Shattering the bell zeroes its morale aura immediately
        Assert.True(engine.SetRopeDrive(id, 400.0f));
        for (ulong t = tick + 1; t <= tick + 600; t++)
        {
            engine.Step(t);
            if (engine.Bells[0].IsShattered != 0) break;
        }
        Assert.Equal((byte)1, engine.Bells[0].IsShattered);
        Assert.Equal(0.0f, engine.SampleMoraleAura(bellPos + new Vector3(1.5f, 0.0f, 0.0f)));
    }

    [Fact]
    public void ShatterThreshold_FracturesOverstressedBellAndBrittleVoxels_AndRecastRestores()
    {
        var engine = new RunestoneResonanceBellEngine();
        Vector3 bellPos = new(16.5f, 20.0f, 16.5f);
        var world = new VoxelWorld();
        // Place brittle obsidian crystal close to the bell
        world.SetVoxel(18, 21, 16, Voxel.CreateSolid(MaterialId.RockObsidian, 290));
        world.SetVoxel(16, 19, 16, Voxel.CreateSolid(MaterialId.RockBasalt, 290));

        uint id = engine.RegisterBell(
            bellPos,
            kind: RunestoneBellKind.GreatBeaconBell,
            bronzeMassKg: 140.0f,
            bellRadiusMeters: 0.36f,
            strikerMassKg: 24.0f,
            pendulumLengthMeters: 0.85f,
            castFlawConcentration: 32.0f);

        Assert.True(engine.SetRopeDrive(id, 380.0f));

        bool sawShatter = false;
        bool sawBrittleBreak = false;
        for (ulong t = 1; t <= 480; t++)
        {
            engine.Step(t, world);
            for (int e = 0; e < engine.RecentEvents.Length; e++)
            {
                if (engine.RecentEvents[e].Kind == RunestoneBellEventKind.HarmonicShatter) sawShatter = true;
                if (engine.RecentEvents[e].Kind == RunestoneBellEventKind.BrittleVoxelShatter) sawBrittleBreak = true;
            }
            if (engine.Bells[0].IsShattered != 0) break;
        }

        ref readonly RunestoneBellNode shattered = ref engine.Bells[0];
        Assert.True(sawShatter);
        Assert.True(sawBrittleBreak);
        Assert.Equal((byte)1, shattered.IsShattered);
        Assert.Equal(RunestoneBellState.Shattered, shattered.State);
        Assert.Equal(0.0f, shattered.RingEnergyJ);
        Assert.Equal(0.0f, engine.SampleMoraleAura(bellPos));
        Assert.False(world.GetVoxel(18, 21, 16).IsSolid);

        // Shattered bell refuses rope pulls until recast
        Assert.False(engine.PullRope(id, 30.0f));
        Assert.True(engine.RecastBell(id));
        Assert.Equal((byte)0, engine.Bells[0].IsShattered);
        Assert.Equal(RunestoneBellState.Silent, engine.Bells[0].State);
        Assert.True(engine.PullRope(id, 30.0f));
    }

    [Fact]
    public void SympatheticRinging_ExcitesMatchedFrequencyBellMoreThanDetunedBell()
    {
        var engine = new RunestoneResonanceBellEngine();
        uint sourceId = engine.RegisterBell(new Vector3(0.0f, 20.0f, 0.0f), castFlawConcentration: 3.0f);
        uint matchedId = engine.RegisterBell(new Vector3(12.0f, 20.0f, 0.0f), castFlawConcentration: 3.0f);
        uint detunedId = engine.RegisterBell(new Vector3(-12.0f, 20.0f, 0.0f), castFlawConcentration: 3.0f);

        Assert.True(engine.TuneBell(sourceId, 240.0f));
        Assert.True(engine.TuneBell(matchedId, 240.0f));
        Assert.True(engine.TuneBell(detunedId, 960.0f));

        Assert.True(engine.PullRope(sourceId, 55.0f));

        bool sawSympatheticMatched = false;
        for (ulong t = 1; t <= 120; t++)
        {
            engine.Step(t);
            for (int e = 0; e < engine.RecentEvents.Length; e++)
            {
                if (engine.RecentEvents[e].BellId == matchedId &&
                    engine.RecentEvents[e].Kind == RunestoneBellEventKind.SympatheticRing)
                {
                    sawSympatheticMatched = true;
                }
            }
        }

        Assert.True(sawSympatheticMatched);
        Assert.True(engine.Bells[1].RingEnergyJ > 0.0f);
        Assert.True(engine.Bells[1].RingEnergyJ > engine.Bells[2].RingEnergyJ * 10.0f);
    }

    [Fact]
    public void EchoDamping_ComputesCavernReflectionsRt60AndEchoReturnEvents()
    {
        var smallEngine = new RunestoneResonanceBellEngine();
        var largeEngine = new RunestoneResonanceBellEngine();
        Vector3 pos = new(24.5f, 24.5f, 24.5f);

        var smallCavern = BuildCavernChamber(pos, halfExtent: 5);
        var largeCavern = BuildCavernChamber(pos, halfExtent: 14);

        uint sId = smallEngine.RegisterBell(pos, castFlawConcentration: 4.0f);
        uint lId = largeEngine.RegisterBell(pos, castFlawConcentration: 4.0f);

        Assert.True(smallEngine.PullRope(sId, 48.0f));
        Assert.True(largeEngine.PullRope(lId, 48.0f));

        bool sawEchoSmall = false;
        bool sawEchoLarge = false;
        for (ulong t = 1; t <= 90; t++)
        {
            smallEngine.Step(t, smallCavern);
            largeEngine.Step(t, largeCavern);

            for (int e = 0; e < smallEngine.RecentEvents.Length; e++)
            {
                if (smallEngine.RecentEvents[e].Kind == RunestoneBellEventKind.EchoReturn) sawEchoSmall = true;
            }
            for (int e = 0; e < largeEngine.RecentEvents.Length; e++)
            {
                if (largeEngine.RecentEvents[e].Kind == RunestoneBellEventKind.EchoReturn) sawEchoLarge = true;
            }
        }

        ref readonly RunestoneBellNode sb = ref smallEngine.Bells[0];
        ref readonly RunestoneBellNode lb = ref largeEngine.Bells[0];

        Assert.True(sawEchoSmall);
        Assert.True(sawEchoLarge);
        Assert.Equal(6, sb.EchoReturnsLastStrike);
        Assert.Equal(6, lb.EchoReturnsLastStrike);
        Assert.True(sb.EchoDampingDb > 0.0f);
        Assert.True(lb.EchoDampingDb > sb.EchoDampingDb);
        Assert.True(lb.ReverbRt60Sec > sb.ReverbRt60Sec);
    }

    [Fact]
    public void ChaosFuzzing1000Ticks_SnapshotParityAndZeroHeapAllocation()
    {
        var engine = new RunestoneResonanceBellEngine();
        Vector3 b1Pos = new(16.5f, 20.0f, 16.5f);
        Vector3 b2Pos = new(24.5f, 20.0f, 16.5f);
        var world = BuildCavernChamber(b1Pos, halfExtent: 10);
        var fluxBus = new CausalFluxBus();
        var acoustics = new VolumetricAcousticWaveEngine(16, 16, 16);

        engine.AttachFluxBus(fluxBus);
        engine.AttachAcoustics(acoustics, b1Pos);

        uint b1 = engine.RegisterBell(b1Pos, kind: RunestoneBellKind.WardChime, castFlawConcentration: 4.0f);
        uint b2 = engine.RegisterBell(b2Pos, kind: RunestoneBellKind.EchoWardChime, castFlawConcentration: 4.0f);
        Assert.True(b1 != 0u && b2 != 0u);
        Assert.True(engine.TuneBell(b1, 220.0f));
        Assert.True(engine.TuneBell(b2, 220.0f));

        Vector3 heroPos = b1Pos + new Vector3(1.5f, 0.2f, 0.0f);
        Vector3 heroVel = new(-0.2f, -0.1f, 0.0f);
        bool heroGrounded = false;

        for (ulong t = 1; t <= 120; t++)
        {
            if (t == 5) engine.PullRope(b1, 35.0f);
            engine.Step(t, world, fluxBus);
            _ = engine.SampleMoraleAura(heroPos);
            _ = engine.SnapshotBuffer.Current;
        }

        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();

        long allocBefore = GC.GetAllocatedBytesForCurrentThread();
        long allocStep = 0L;
        long allocAssert = 0L;

        uint rng = 0xB311F022u;
        for (ulong t = 121; t <= 1120; t++)
        {
            rng = (rng * 1664525u) + 1013904223u;

            if ((t % 67UL) == 0UL)
            {
                engine.PullRope(b1, 18.0f + ((rng & 31u) * 0.8f));
                engine.SetMuffled(b2, (rng & 1u) != 0u);
            }
            if ((t % 125UL) == 0UL)
            {
                engine.SetRopeDrive(b2, ((rng >> 4) & 63u) - 32.0f);
                if (engine.Bells[0].IsShattered != 0) engine.RecastBell(b1);
                if (engine.Bells[1].IsShattered != 0) engine.RecastBell(b2);
            }

            heroPos = b1Pos + new Vector3(0.5f + ((rng & 7u) * 0.2f), 0.3f, 0.0f);
            heroVel = new Vector3(-0.3f, 0.0f, 0.0f);
            _ = engine.ResolveHeroCollision(ref heroPos, ref heroVel, ref heroGrounded, microTickIndex: t);

            long s0 = GC.GetAllocatedBytesForCurrentThread();
            engine.Step(t, world, fluxBus);
            long s1 = GC.GetAllocatedBytesForCurrentThread();

            float morale = engine.SampleMoraleAura(heroPos);
            RunestoneResonanceBellSnapshot published = engine.SnapshotBuffer.Current;
            ref readonly RunestoneResonanceBellSnapshotFrame latest = ref engine.LatestFrame;

            Assert.True(float.IsFinite(morale));
            Assert.True(published.Initialized);
            Assert.True(published.Frame.MicroTickIndex == t);
            Assert.True(latest.MicroTickIndex == published.Frame.MicroTickIndex);
            Assert.True(latest.ActiveBellCount == published.Frame.ActiveBellCount);
            Assert.True(latest.TotalTolls == published.Frame.TotalTolls);
            Assert.True(latest.TotalRingEnergyJ == published.Frame.TotalRingEnergyJ);
            Assert.True(published.BellCount == 2);

            for (int i = 0; i < published.BellCount; i++)
            {
                ref readonly RunestoneBellNode bn = ref published.Bells[i];
                Assert.True(float.IsFinite(bn.FundamentalHz));
                Assert.True(float.IsFinite(bn.PendulumAngleRad));
                Assert.True(float.IsFinite(bn.PendulumAngularVelRadPerSec));
                Assert.True(float.IsFinite(bn.RingEnergyJ));
                Assert.True(float.IsFinite(bn.SplAt1mDb));
                Assert.True(float.IsFinite(bn.EchoDampingDb));
                Assert.True(float.IsFinite(bn.WardMorale01));
                Assert.True(float.IsFinite(bn.PeakStressPa));
            }
            long s2 = GC.GetAllocatedBytesForCurrentThread();

            allocStep += (s1 - s0);
            allocAssert += (s2 - s1);
        }

        long allocAfter = GC.GetAllocatedBytesForCurrentThread();
        long delta = allocAfter - allocBefore;
        Assert.True(delta == 0L, $"RunestoneResonanceBell 1,000-tick GC delta={delta} (Step={allocStep}, Assert={allocAssert}).");
    }
}
