using System;
using System.Numerics;
using Chimera.Core.Abyssal;
using Chimera.Core.Macro.Biomes;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Voxels;
using Chimera.Core.HollowEarthRadial;
using Xunit;

namespace Chimera.Tests.HollowEarthRadial;

public sealed class HollowEarthPortalBridgeTests
{
    private static readonly Vector3[] SixCardinalDirs =
    {
        Vector3.UnitX,
        -Vector3.UnitX,
        Vector3.UnitY,
        -Vector3.UnitY,
        Vector3.UnitZ,
        -Vector3.UnitZ
    };

    [Fact]
    public void PortalBridge_OverworldNearOrigin_AndHollowEarthTwin_AreMassiveBrightAndBidirectional()
    {
        HollowEarthPortalBeacon beacon = HollowEarthPortalBeacon.CreateFullScale(
            seed: HollowEarthSeedMirror.CanonicalTestSeed);

        float expectedSurfaceY = ContinuousBiomeBlender.CalculateContinuousSurfaceElevation(
            HollowEarthSeedMirror.CanonicalTestSeed, 0.0f, 0.0f);

        Assert.Equal(expectedSurfaceY, beacon.OverworldSurfaceY);
        Assert.Equal(0.0f, beacon.OverworldAnchor.Position.X);
        Assert.Equal(expectedSurfaceY, beacon.OverworldAnchor.Position.Y);
        Assert.Equal(0.0f, beacon.OverworldAnchor.Position.Z);
        Assert.Equal(Vector3.UnitY, beacon.OverworldAnchor.LocalUp);

        // Massive & high-luminance beacon bounds on both anchors.
        Assert.True(beacon.OverworldAnchor.PortalRadiusMeters >= 8.0f);
        Assert.True(beacon.OverworldAnchor.BeaconHeightMeters >= 24.0f);
        Assert.True(beacon.OverworldAnchor.EmissiveIntensity >= 12.0f);

        Assert.True(beacon.HollowEarthAnchor.PortalRadiusMeters >= 8.0f);
        Assert.True(beacon.HollowEarthAnchor.BeaconHeightMeters >= 24.0f);
        Assert.True(beacon.HollowEarthAnchor.EmissiveIntensity >= 12.0f);

        // Twin portal sits inside the 420m inner shell oriented to localUp = -gDir.
        float hollowAnchorDist = Vector3.Distance(beacon.HollowEarthAnchor.Position, beacon.HollowConfig.SphereCenter);
        Assert.InRange(hollowAnchorDist, 100.0f, beacon.HollowConfig.InnerRadius - 1.5f);
        Vector3 expectedGDir = Vector3.Normalize(beacon.HollowEarthAnchor.Position - beacon.HollowConfig.SphereCenter);
        Assert.True(Vector3.Dot(beacon.HollowEarthAnchor.LocalUp, -expectedGDir) > 0.9999f);

        // Also verify configurable radial direction twin (e.g. +X equator).
        HollowEarthPortalBeacon eqBeacon = HollowEarthPortalBeacon.CreateFullScale(
            seed: HollowEarthSeedMirror.CanonicalTestSeed,
            hollowPortalRadialDir: Vector3.UnitX);
        Vector3 eqGDir = Vector3.Normalize(eqBeacon.HollowEarthAnchor.Position - eqBeacon.HollowConfig.SphereCenter);
        Assert.True(Vector3.Dot(eqBeacon.HollowEarthAnchor.LocalUp, -eqGDir) > 0.9999f);
        Assert.True(Vector3.Dot(eqBeacon.HollowEarthAnchor.LocalUp, -Vector3.UnitX) > 0.9999f);

        // 1. Overworld (0, surfaceY, 0) Portal -> Hollow Earth twin Portal with 2-block inward (-gDir) clearance.
        var traveler = HollowEarthPortalTravelerState.CreateInOverworld();
        var body = new RadialBodyState(
            beacon.OverworldAnchor.Position,
            beacon.HollowConfig.SphereCenter,
            gravitySign: 1.0f);

        bool enteredHollow = HollowEarthPortalBridge.TryEvaluatePortalCrossing(
            in beacon,
            microTickIndex: 100UL,
            ref traveler,
            ref body,
            out HollowEarthPortalTransition toHollow);

        Assert.True(enteredHollow);
        Assert.True(toHollow.Teleported);
        Assert.Equal(HollowEarthCrossingKind.OverworldToHollowPortal, toHollow.Kind);
        Assert.Equal(HollowEarthRealmDomain.HollowEarthInterior, traveler.Domain);
        Assert.Equal(1.0f, toHollow.GravitySign);
        Assert.Equal(1.0f, traveler.GravitySign);
        Assert.Equal(2.0f, toHollow.ClearanceMeters, precision: 4);

        Vector3 destDelta = body.Position - beacon.HollowEarthAnchor.Position;
        Assert.Equal(2.0f, Vector3.Dot(destDelta, beacon.HollowEarthAnchor.LocalUp), precision: 4);
        Assert.True(Vector3.Dot(body.Up, beacon.HollowEarthAnchor.LocalUp) > 0.9999f);

        // Verify Hollow Earth destination voxel is inside open cavity (not buried in solid crust).
        Voxel hollowDestVoxel = HollowSphereGenerator.SampleHollowSphereVoxel(
            in beacon.HollowConfig,
            (int)MathF.Floor(body.Position.X),
            (int)MathF.Floor(body.Position.Y),
            (int)MathF.Floor(body.Position.Z),
            out bool isInnerCavity,
            out _);
        Assert.True(isInnerCavity);
        Assert.False(hollowDestVoxel.IsSolid);

        // Immediate tick must NOT ping-pong back due to CooldownTicks.
        bool immediatePingPong = HollowEarthPortalBridge.TryEvaluatePortalCrossing(
            in beacon,
            microTickIndex: 101UL,
            ref traveler,
            ref body,
            out _);
        Assert.False(immediatePingPong);
        Assert.Equal(HollowEarthRealmDomain.HollowEarthInterior, traveler.Domain);

        // 2. After cooldown expires, Hollow Earth twin Portal -> Overworld (0, surfaceY + 2, 0) with 2-block +Y clearance.
        ulong afterCooldownTick = 100UL + beacon.CooldownTicks;
        bool returnedToOverworld = HollowEarthPortalBridge.TryEvaluatePortalCrossing(
            in beacon,
            microTickIndex: afterCooldownTick,
            ref traveler,
            ref body,
            out HollowEarthPortalTransition toOverworld);

        Assert.True(returnedToOverworld);
        Assert.True(toOverworld.Teleported);
        Assert.Equal(HollowEarthCrossingKind.HollowToOverworldPortal, toOverworld.Kind);
        Assert.Equal(HollowEarthRealmDomain.Overworld, traveler.Domain);
        Assert.Equal(2.0f, toOverworld.ClearanceMeters, precision: 4);
        Assert.Equal(beacon.OverworldAnchor.Position.X, body.Position.X, precision: 4);
        Assert.Equal(beacon.OverworldAnchor.Position.Y + 2.0f, body.Position.Y, precision: 4);
        Assert.Equal(beacon.OverworldAnchor.Position.Z, body.Position.Z, precision: 4);
        Assert.Equal(Vector3.UnitY, body.Up);
    }

    [Fact]
    public void PortalBridge_OverworldPureBlueManaLake_UnderMagma_TeleportsToHollowEarthOuterManaSea()
    {
        HollowEarthPortalBeacon beacon = HollowEarthPortalBeacon.CreateFullScale(
            seed: HollowEarthSeedMirror.CanonicalTestSeed);

        int surfaceY = (int)MathF.Round(beacon.OverworldSurfaceY);
        var abyssalEngine = new AbyssalManaLayerEngine();
        abyssalEngine.Reset(beacon.Seed);

        // 1. Verify full 360-degree Outer Blue Mana Sea coverage in HollowSphereConfig.CreateFullScale (500m..540m).
        HollowSphereConfig fullCfg = beacon.HollowConfig;
        Assert.Equal(420.0f, fullCfg.InnerRadius);
        Assert.Equal(500.0f, fullCfg.OuterRadius);
        Assert.Equal(540.0f, fullCfg.ManaSeaOuterRadius);

        foreach (Vector3 dir in SixCardinalDirs)
        {
            foreach (float r in new[] { 505.0f, 520.0f, 535.0f })
            {
                Vector3 samplePos = fullCfg.SphereCenter + (dir * r);
                Voxel seaVoxel = HollowSphereGenerator.SampleHollowSphereVoxel(
                    in fullCfg,
                    (int)MathF.Floor(samplePos.X),
                    (int)MathF.Floor(samplePos.Y),
                    (int)MathF.Floor(samplePos.Z),
                    out bool isInnerCavity,
                    out bool isMantleCavern);

                Assert.False(isInnerCavity);
                Assert.False(isMantleCavern);
                Assert.True(seaVoxel.IsFluid, $"Expected outer Blue Mana Sea fluid at dir={dir}, r={r}.");
                Assert.Equal(MaterialId.LiquidWater, seaVoxel.Material);
                Assert.Equal((byte)220, seaVoxel.Bioluminescence);
                Assert.Equal((byte)255, seaVoxel.FluidVolume);
            }
        }

        // 2. Find an Overworld (x, z) column that has AbyssalMagma at surfaceY - 3220m (per AbyssalManaLayerEngine).
        int magmaX = 0;
        int magmaZ = 0;
        int magmaTestY = (int)MathF.Floor(AbyssalManaLayerEngine.GetAbyssalMagmaHorizonWorldY(surfaceY, in beacon.AbyssalSettings));
        bool foundMagma = false;
        for (int probeX = -64; probeX <= 64 && !foundMagma; probeX += 4)
        {
            for (int probeZ = -64; probeZ <= 64 && !foundMagma; probeZ += 4)
            {
                AbyssalStratumSample s = abyssalEngine.SampleStratum(probeX, magmaTestY, probeZ, surfaceY, in beacon.AbyssalSettings);
                if (s.Zone == AbyssalStratumZone.AbyssalMagma)
                {
                    magmaX = probeX;
                    magmaZ = probeZ;
                    foundMagma = true;
                }
            }
        }
        Assert.True(foundMagma, "Expected AbyssalMagma pool at surfaceY - 3220m.");

        // Swimming in AbyssalMagma MUST NOT trigger the PureManaLake crossing.
        var traveler = HollowEarthPortalTravelerState.CreateInOverworld();
        var body = new RadialBodyState(
            new Vector3(magmaX + 0.5f, magmaTestY + 0.5f, magmaZ + 0.5f),
            beacon.HollowConfig.SphereCenter,
            gravitySign: 1.0f);

        bool crossedInMagma = HollowEarthPortalBridge.TryEvaluateManaLakeCrossing(
            in beacon,
            microTickIndex: 50UL,
            ref traveler,
            ref body,
            out _);

        Assert.False(crossedInMagma);
        Assert.Equal(HollowEarthRealmDomain.Overworld, traveler.Domain);

        // 3. Swimming down into PureManaLake (surfaceY - 3234m .. surfaceY - 3320m) directly underneath AbyssalMagma MUST teleport
        //    into the outer Blue Sea of Mana Lake (512m..528m in CreateFullScale) with GravitySign = +1f.
        float lakeTopY = AbyssalManaLayerEngine.GetPureManaLakeTopWorldY(surfaceY, in beacon.AbyssalSettings);
        float barrierTopY = AbyssalManaLayerEngine.GetTripleBarrierTopWorldY(surfaceY, in beacon.AbyssalSettings);
        Assert.Equal(surfaceY - 3234.0f, lakeTopY, precision: 3);
        Assert.Equal(surfaceY - 3320.0f, barrierTopY, precision: 3);

        int lakeY = (int)MathF.Floor((lakeTopY + barrierTopY) * 0.5f);
        AbyssalStratumSample lakeSample = abyssalEngine.SampleStratum(magmaX, lakeY, magmaZ, surfaceY, in beacon.AbyssalSettings);
        Assert.Equal(AbyssalStratumZone.PureManaLake, lakeSample.Zone);

        body.Position = new Vector3(magmaX + 0.5f, lakeY + 0.5f, magmaZ + 0.5f);
        bool crossedInManaLake = HollowEarthPortalBridge.TryEvaluateManaLakeCrossing(
            in beacon,
            microTickIndex: 60UL,
            ref traveler,
            ref body,
            out HollowEarthPortalTransition toManaSea);

        Assert.True(crossedInManaLake);
        Assert.True(toManaSea.Teleported);
        Assert.Equal(HollowEarthCrossingKind.AbyssalManaLakeToOuterManaSea, toManaSea.Kind);
        Assert.Equal(HollowEarthRealmDomain.HollowEarthOuterManaSea, traveler.Domain);
        Assert.Equal(1.0f, toManaSea.GravitySign);
        Assert.Equal(1.0f, traveler.GravitySign);

        float arrivalR = (body.Position - fullCfg.SphereCenter).Length();
        Assert.InRange(arrivalR, fullCfg.OuterRadius + 12.0f, fullCfg.ManaSeaOuterRadius - 12.0f);
        Assert.InRange(arrivalR, 512.0f, 528.0f);

        Vector3 arrivalGDir = Vector3.Normalize(body.Position - fullCfg.SphereCenter);
        Assert.True(Vector3.Dot(body.Up, -arrivalGDir) > 0.9999f);

        Voxel arrivedVoxel = HollowSphereGenerator.SampleHollowSphereVoxel(
            in fullCfg,
            (int)MathF.Floor(body.Position.X),
            (int)MathF.Floor(body.Position.Y),
            (int)MathF.Floor(body.Position.Z),
            out _,
            out _);
        Assert.True(arrivedVoxel.IsFluid);
        Assert.Equal(MaterialId.LiquidWater, arrivedVoxel.Material);
        Assert.Equal((byte)220, arrivedVoxel.Bioluminescence);
        Assert.Equal((byte)255, arrivedVoxel.FluidVolume);

        // 4. Cooldown blocks immediate ping-pong AND staying at arrival radius after cooldown also does not ping-pong.
        Assert.False(HollowEarthPortalBridge.TryEvaluateManaLakeCrossing(
            in beacon,
            microTickIndex: 61UL,
            ref traveler,
            ref body,
            out _));

        ulong afterCooldown = 60UL + beacon.CooldownTicks;
        Assert.False(HollowEarthPortalBridge.TryEvaluateManaLakeCrossing(
            in beacon,
            microTickIndex: afterCooldown,
            ref traveler,
            ref body,
            out _));
        Assert.Equal(HollowEarthRealmDomain.HollowEarthOuterManaSea, traveler.Domain);

        // 5. Swimming outward to the outer Blue Sea of Mana rim exits cleanly back to the Overworld portal.
        body.Position = fullCfg.SphereCenter + (arrivalGDir * (fullCfg.ManaSeaOuterRadius - 2.0f));
        bool exitedToOverworld = HollowEarthPortalBridge.TryEvaluateManaLakeCrossing(
            in beacon,
            microTickIndex: afterCooldown + 1UL,
            ref traveler,
            ref body,
            out HollowEarthPortalTransition exitTransition);

        Assert.True(exitedToOverworld);
        Assert.Equal(HollowEarthCrossingKind.OuterManaSeaToOverworldExit, exitTransition.Kind);
        Assert.Equal(HollowEarthRealmDomain.Overworld, traveler.Domain);
        Assert.Equal(beacon.OverworldAnchor.Position.Y + 2.0f, body.Position.Y, precision: 4);
    }

    [Fact]
    public void PortalBridge_EvaluateCrossing_AllocatesZeroBytesOver1000Calls()
    {
        HollowEarthPortalBeacon beacon = HollowEarthPortalBeacon.CreateFullScale(
            seed: HollowEarthSeedMirror.CanonicalTestSeed);

        var traveler = HollowEarthPortalTravelerState.CreateInOverworld();
        var body = new RadialBodyState(
            beacon.OverworldAnchor.Position,
            beacon.HollowConfig.SphereCenter,
            gravitySign: 1.0f);

        // Warm up JIT for all crossing code paths.
        HollowEarthPortalBridge.TryEvaluateCrossing(in beacon, 0UL, ref traveler, ref body, out _);
        HollowEarthPortalBridge.TryEvaluateCrossing(in beacon, beacon.CooldownTicks + 1UL, ref traveler, ref body, out _);

        int surfaceY = (int)MathF.Round(beacon.OverworldSurfaceY);
        float lakeMidY = (AbyssalManaLayerEngine.GetPureManaLakeTopWorldY(surfaceY, in beacon.AbyssalSettings) +
                          AbyssalManaLayerEngine.GetTripleBarrierTopWorldY(surfaceY, in beacon.AbyssalSettings)) * 0.5f;

        traveler = HollowEarthPortalTravelerState.CreateInOverworld();
        body.Position = new Vector3(12.5f, lakeMidY, -8.5f);
        HollowEarthPortalBridge.TryEvaluateManaLakeCrossing(in beacon, 0UL, ref traveler, ref body, out _);

        // Reset state for measured loop across portal crossings, mana lake crossings, and no-op ticks.
        traveler = HollowEarthPortalTravelerState.CreateInOverworld();
        body = new RadialBodyState(
            beacon.OverworldAnchor.Position + new Vector3(100.0f, 0.0f, 0.0f),
            beacon.HollowConfig.SphereCenter,
            gravitySign: 1.0f);

        long before = GC.GetAllocatedBytesForCurrentThread();
        for (ulong t = 1; t <= 1200; t++)
        {
            if (t % 200 == 0)
            {
                // Trigger Overworld <-> Hollow Earth portal round trip
                body.Position = traveler.Domain == HollowEarthRealmDomain.Overworld
                    ? beacon.OverworldAnchor.Position
                    : beacon.HollowEarthAnchor.Position;
            }
            else if (t % 200 == 100 && traveler.Domain == HollowEarthRealmDomain.Overworld)
            {
                // Trigger Abyssal PureManaLake -> Outer Mana Sea
                body.Position = new Vector3(4.5f, lakeMidY, -4.5f);
            }
            else if (traveler.Domain == HollowEarthRealmDomain.HollowEarthOuterManaSea && (t % 200 == 195))
            {
                // Trigger Outer Mana Sea rim -> Overworld exit
                Vector3 gDir = Vector3.Normalize(body.Position - beacon.HollowConfig.SphereCenter);
                body.Position = beacon.HollowConfig.SphereCenter + (gDir * (beacon.HollowConfig.ManaSeaOuterRadius - 2.0f));
            }

            HollowEarthPortalBridge.TryEvaluateCrossing(in beacon, t, ref traveler, ref body, out _);
        }
        long after = GC.GetAllocatedBytesForCurrentThread();

        Assert.Equal(0L, after - before);
    }
}

