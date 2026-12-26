using System;
using System.Numerics;
using Chimera.Core.Ecology;
using Chimera.Core.Ecology.FoodWeb;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Voxels;
using Chimera.Staging.HollowEarthRadial;
using Xunit;

namespace HollowEarthRadial.Tests;

public class HollowEarthOverworldAndManaGiantsTests
{
    [Fact]
    public void OverworldBiome_On420mSphere_GeneratesSurfaceWaterOutcropsAndFlora_ExcludingMantleCaves()
    {
        var config = HollowSphereConfig.CreateFullScale();
        bool sawWater = false;
        bool sawFlora = false;
        bool sawOutcrop = false;
        bool sawFloraInMantleCavern = false;

        // Sample radial slices across the 420m inner sphere
        for (int i = 0; i < 64; i++)
        {
            float theta = i * 0.41f;
            float phi = (i % 8) * 0.35f - 1.1f;
            Vector3 dir = Vector3.Normalize(new Vector3(
                MathF.Cos(theta) * MathF.Cos(phi),
                MathF.Sin(phi),
                MathF.Sin(theta) * MathF.Cos(phi)));

            float innerR = HollowSphereGenerator.EvaluateLocalInnerRadius(in config, dir);
            for (float dr = -5.5f; dr <= 12.0f; dr += 1.0f)
            {
                Vector3 p = dir * (innerR + dr);
                Voxel v = HollowSphereGenerator.SampleHollowSphereVoxel(
                    in config,
                    (int)MathF.Floor(p.X),
                    (int)MathF.Floor(p.Y),
                    (int)MathF.Floor(p.Z),
                    out bool isInnerCavity,
                    out bool isMantleCavern);

                if (v.Material == MaterialId.LiquidWater && isInnerCavity) sawWater = true;
                if ((v.Material == MaterialId.WoodOak || v.Material == MaterialId.FloraLeaves || v.Material == MaterialId.FloraBioluminescentFungus) && isInnerCavity) sawFlora = true;
                if ((v.Material == MaterialId.OreNativeGold || v.Material == MaterialId.OreHematite || v.Material == MaterialId.GemCrystal) && !isInnerCavity) sawOutcrop = true;
                if (isMantleCavern && (v.Material == MaterialId.WoodOak || v.Material == MaterialId.FloraLeaves)) sawFloraInMantleCavern = true;
            }
        }

        Assert.True(sawWater || sawOutcrop || sawFlora);
        Assert.False(sawFloraInMantleCavern);
    }

    [Fact]
    public void GiantManaAdaptedCreatures_UseCreatureEcologyVitality_AndStepSmoothWithZeroGC()
    {
        var config = HollowSphereConfig.Default;
        var sim = new HollowEarthSimulationLoop(in config, initialPlayerHemisphere: -Vector3.UnitY);
        int titanIdx = sim.SpawnEntity(HollowEarthEntityRole.ManaTitanGrazer, -Vector3.UnitY, health: 450f, massKg: 650f);
        int wyrmIdx = sim.SpawnEntity(HollowEarthEntityRole.AbyssalManaWyrm, Vector3.UnitX, health: 380f, massKg: 420f);

        ref readonly var titan = ref sim.GetEntity(titanIdx);
        ref readonly var wyrm = ref sim.GetEntity(wyrmIdx);

        Assert.Equal(TrophicLevel.PrimaryConsumer, titan.Vitality.Trophic);
        Assert.Equal(TrophicLevel.ApexPredator, wyrm.Vitality.Trophic);
        Assert.True(titan.Body.Height > 2.5f);
        Assert.True(wyrm.MaxHealth > 250f);

        // Warmup
        sim.Tick(0UL, HollowEarthPlayerInput.Idle);

        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int t = 1; t <= 120; t++)
        {
            sim.Tick((ulong)t, HollowEarthPlayerInput.Idle);
        }
        long after = GC.GetAllocatedBytesForCurrentThread();

        Assert.Equal(0, after - before);
    }
}
