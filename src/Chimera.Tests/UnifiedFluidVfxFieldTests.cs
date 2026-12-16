using System;
using System.Numerics;
using Chimera.Core.Physics;
using Xunit;

namespace Chimera.Tests;

public class UnifiedFluidVfxFieldTests
{
    [Fact]
    public void UnifiedFluidVfx_HeatColdAndWater_StackNaturallyIntoFrostAndSteam()
    {
        var engine = new UnifiedFluidVfxFieldEngine(gridSize: 32, cellSpacingMeters: 0.5f);
        engine.ConfigureOrigin(0.0f, 0.0f);

        // Cold spell projectile + RimeLance vs PyreBolt on a shared wet basin
        var spells = new PhysicalSpellEngine();
        spells.CastSpell(SpellCastKind.RimeLance, new Vector3(-3.0f, 2.0f, 0.0f), new Vector3(0.0f, -1.0f, 0.0f));
        spells.CastSpell(SpellCastKind.PyreBolt, new Vector3(3.0f, 2.0f, 0.0f), new Vector3(0.0f, -1.0f, 0.0f));
        spells.CastSpell(SpellCastKind.CloudburstCall, new Vector3(3.0f, 2.0f, 0.0f), new Vector3(0.0f, -1.0f, 0.0f));

        for (int i = 0; i < 45; i++)
        {
            spells.Step(1.0f / 60.0f, (vx, vy, vz) => vy <= 0, engine);
            engine.Step(1.0f / 60.0f, ambientWindX: 0.0f, ambientWindZ: 0.0f, rainRateMPerSec: 0.0f);
        }

        var snap = engine.ComputeTelemetry();
        Assert.True(snap.FrostCells > 0, "RimeLance cold + moisture should crystallize frost naturally.");
        Assert.True(snap.SteamCells > 0, "PyreBolt heat + Cloudburst water should boil into active SteamIntensity.");
    }

    [Fact]
    public void UnifiedFluidVfx_RainOnBareSlope_DrivesSiltRunoffWhileGrassLocksSoil()
    {
        var engine = new UnifiedFluidVfxFieldEngine(gridSize: 32, cellSpacingMeters: 0.5f);
        engine.ConfigureOrigin(0.0f, 0.0f);

        for (int z = 0; z < 32; z++)
        {
            bool hasGrass = z >= 16;
            for (int x = 0; x < 32; x++)
            {
                ref var cell = ref engine.GetCellRef(x, z);
                cell.TerrainHeightY = 10.0f + (31 - x) * 0.25f;
                cell.LooseSedimentS = 0.85f;
                cell.TurfRootLock01 = hasGrass ? 0.95f : 0.0f;
            }
        }

        for (int t = 0; t < 180; t++)
        {
            engine.Step(1.0f / 60.0f, ambientWindX: 0.0f, ambientWindZ: 0.0f, rainRateMPerSec: 0.12f);
        }

        float bareSiltSum = 0.0f;
        float grassSiltSum = 0.0f;
        for (int z = 2; z < 14; z++)
            for (int x = 2; x < 30; x++)
                bareSiltSum += engine.GetCellRef(x, z).SuspendedSilt;

        for (int z = 18; z < 30; z++)
            for (int x = 2; x < 30; x++)
                grassSiltSum += engine.GetCellRef(x, z).SuspendedSilt;

        Assert.True(bareSiltSum > 0.5f, $"Bare dirt slope under rain should produce visual silt runoff, got {bareSiltSum:F3}");
        Assert.True(bareSiltSum > grassSiltSum * 4.0f,
            $"Grass root lock should strongly prevent silt erosion compared to bare dirt (bare={bareSiltSum:F3}, grass={grassSiltSum:F3}).");
    }

    [Fact]
    public void UnifiedFluidVfx_PhysicalBearingPressure_DifferentiatesLightVsHeavyMassAndZeroGc()
    {
        var engine = new UnifiedFluidVfxFieldEngine(gridSize: 32, cellSpacingMeters: 0.5f);
        engine.ConfigureOrigin(0.0f, 0.0f);

        for (int z = 0; z < 32; z++)
        {
            for (int x = 0; x < 32; x++)
            {
                ref var cell = ref engine.GetCellRef(x, z);
                cell.LooseSedimentS = 0.90f;
                cell.MoistureM = 0.02f;
                cell.TurfRootLock01 = 0.0f;
            }
        }

        // 1. Light 2kg snowshoe hare (NormalForce ~ 19.6N over 0.025 m^2 => 0.78 kPa < 23.8 kPa soil bearing yield) -> 0 sand track!
        engine.ApplyPhysicalGroundContact(-4.0f, 0.0f, contactAreaM2: 0.025f, normalForceNewtons: 19.6f, tangentVelX: 2.0f, tangentVelZ: 0.0f);
        Assert.Equal(0.0f, engine.GetCellRef(8, 16).DeformationD, 3);

        // 2. Heavy armored dwarf landing with warhammer (105 kg -> NormalForce ~ 1800N over 0.028 m^2 => 64.3 kPa > yield)
        Span<byte> fieldBuf = stackalloc byte[32 * 32 * 4];
        Span<byte> thermalBuf = stackalloc byte[32 * 32 * 4];
        engine.ApplyPhysicalGroundContact(4.0f, 0.0f, contactAreaM2: 0.028f, normalForceNewtons: 1800.0f, tangentVelX: 4.5f, tangentVelZ: 0.5f);
        engine.Step(1.0f / 60.0f, ambientWindX: 3.5f, ambientWindZ: 0.5f);
        engine.PackGpuTextures(fieldBuf, thermalBuf);

        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 500; i++)
        {
            engine.ApplyPhysicalGroundContact(4.0f, 0.0f, contactAreaM2: 0.028f, normalForceNewtons: 1200.0f, tangentVelX: 4.5f, tangentVelZ: 0.5f);
            engine.Step(1.0f / 60.0f, ambientWindX: 3.5f, ambientWindZ: 0.5f);
            engine.PackGpuTextures(fieldBuf, thermalBuf);
            _ = engine.ComputeTelemetry();
        }
        long after = GC.GetAllocatedBytesForCurrentThread();

        var snap = engine.ComputeTelemetry();
        Assert.Equal(0L, after - before);
        Assert.True(snap.DeformedCells > 0, "Exceeding soil bearing pressure must carve real physical DeformationD impressions.");
        Assert.True(snap.DustCells > 0, "Tangential shear work over dry sand must lift AirborneDust.");
    }
}
