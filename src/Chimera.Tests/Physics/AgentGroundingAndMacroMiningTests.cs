using System;
using System.Numerics;
using Chimera.Core.Ecology.Agents;
using Chimera.Core.Ecology.Cycle;
using Chimera.Core.Ecology.FoodWeb;
using Chimera.Core.Ecology.Realization;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Physics;
using Chimera.Core.Voxels;
using Xunit;

namespace Chimera.Tests.Physics;

public class AgentGroundingAndMacroMiningTests
{
    private static VoxelWorld BuildFloor(int floorY, int half = 6)
    {
        var world = new VoxelWorld();
        for (int x = -half; x <= half; x++)
        for (int z = -half; z <= half; z++)
            world.PlaceVoxel(x, floorY, z, MaterialId.RockGranite);
        return world;
    }

    [Fact]
    public void Agent_FallsUnderGravity_WhenSupportVoxelIsMined()
    {
        var world = BuildFloor(10);
        world.PlaceVoxel(0, 5, 0, MaterialId.RockGranite); // lower ledge
        var feet = new Vector3(0.5f, 11f, 0.5f);
        float vy = 0f;

        Assert.True(AgentGravityGrounding.Step(world, ref feet, ref vy));
        Assert.Equal(11f, feet.Y, 3);

        world.SetVoxel(0, 10, 0, Voxel.Air); // mine ground out from under agent
        bool grounded = false;
        int ticks = 0;
        while (!grounded && ticks < 600) { grounded = AgentGravityGrounding.Step(world, ref feet, ref vy); ticks++; }

        Assert.True(grounded, "Agent must land on the lower ledge");
        Assert.Equal(6f, feet.Y, 3);
        // Free-fall 5 m at g=9.81 takes ~1.01 s (~60 ticks); must be gravitational, not instant teleport.
        Assert.InRange(ticks, 45, 80);
    }

    [Fact]
    public void Agent_NeverRisesIntoSky_OverOpenAir()
    {
        var world = BuildFloor(0);
        var feet = new Vector3(0.5f, 40f, 0.5f);
        float vy = 0f;
        float lastY = feet.Y;
        for (int i = 0; i < 300; i++)
        {
            AgentGravityGrounding.Step(world, ref feet, ref vy);
            Assert.True(feet.Y <= lastY + 1e-4f, "Agents must never gain altitude without support");
            lastY = feet.Y;
        }
        Assert.Equal(1f, feet.Y, 3);
    }

    [Fact]
    public void EcologyRealizer_FleeingPreyFromElevatedPredator_StaysGrounded()
    {
        var world = BuildFloor(0, 60);
        var realizer = new EcologyRealizer();
        var cycle = new EnvironmentalHazardCycle();
        var agents = new CreatureAgent[2];
        agents[0] = new CreatureAgent { EntityId = 1, Trophic = TrophicLevel.ApexPredator, Position = new Vector3(0.5f, 1f, 0.5f), BodySizeSlider = 2f, BaseMassKg = 80f, Hunger = 0.9f, Aggression = 0.9f, IsAlive = true };
        agents[1] = new CreatureAgent { EntityId = 2, Trophic = TrophicLevel.PrimaryConsumer, Position = new Vector3(3.5f, 1f, 0.5f), BodySizeSlider = 0.5f, BaseMassKg = 5f, Fear = 0.8f, IsAlive = true };

        for (ulong t = 0; t < 240; t++)
        {
            realizer.StepMicroTick(agents, cycle, null, default, t, world, null);
        }

        Assert.InRange(agents[1].Position.Y, 0.99f, 1.01f);
        Assert.InRange(agents[0].Position.Y, 0.99f, 1.01f);
    }

    [Theory]
    [InlineData(MaterialId.SoilLoam)]
    [InlineData(MaterialId.RockGranite)]
    public void Pickaxe_RequiresMultipleCrackStages_ToExcavateFullVoxel(MaterialId material)
    {
        var world = new VoxelWorld();
        world.PlaceVoxel(0, 0, 0, material);
        var pick = StrikerGeometry.CreatePickaxe();
        var props = MaterialRegistry.GetProperties(material);
        float mod = UniversalKineticStrikerEngine.CalculateMacroVoxelFractureModifier(in pick, in props);
        float expected = UniversalKineticStrikerEngine.CalculateMacroVoxelStrikeCount(in props);

        float damage = 0f;
        int strikes = 0;
        while (strikes < 50)
        {
            strikes++;
            bool mined = world.MineVoxelWithStriker(0, 0, 0, in pick, out _, out var outcome, damage, macroWorkScale: mod);
            if (mined) break;
            Assert.Equal(DfStrikeResultType.PlasticDeformation, outcome.StrikeType);
            damage += outcome.DamageDealt;
        }

        Assert.True(world.GetVoxel(0, 0, 0).IsAir);
        Assert.True(strikes >= 2, "A full 1 m^3 voxel must never break in a single strike");
        Assert.InRange(strikes, (int)MathF.Floor(expected), (int)MathF.Ceiling(expected) + 1);
    }

    [Fact]
    public void MacroStrikeCount_ScalesWithMaterialStrength()
    {
        float soil = UniversalKineticStrikerEngine.CalculateMacroVoxelStrikeCount(MaterialRegistry.GetProperties(MaterialId.SoilLoam));
        float granite = UniversalKineticStrikerEngine.CalculateMacroVoxelStrikeCount(MaterialRegistry.GetProperties(MaterialId.RockGranite));
        Assert.True(granite > soil * 2f);
    }

    [Fact]
    public void SharperPickaxe_ExcavatesGraniteInFewerStrikes_ThanDulledPickaxe()
    {
        var props = MaterialRegistry.GetProperties(MaterialId.RockGranite);
        var sharpPick = StrikerGeometry.CreatePickaxe(sharpnessRatio: 1.20f);
        var dullPick = StrikerGeometry.CreatePickaxe(sharpnessRatio: 0.35f);
        float mod = UniversalKineticStrikerEngine.CalculateMacroVoxelFractureModifier(in sharpPick, in props);

        int CountStrikes(in StrikerGeometry striker)
        {
            var world = new VoxelWorld();
            world.PlaceVoxel(0, 0, 0, MaterialId.RockGranite);
            float dmg = 0f;
            int n = 0;
            while (n < 60)
            {
                n++;
                if (world.MineVoxelWithStriker(0, 0, 0, in striker, out _, out var o, dmg, macroWorkScale: mod))
                    break;
                dmg += o.DamageDealt;
            }
            return n;
        }

        int sharpStrikes = CountStrikes(in sharpPick);
        int dullStrikes = CountStrikes(in dullPick);
        Assert.True(sharpStrikes < dullStrikes, $"Sharp pick ({sharpStrikes}) must excavate faster than dull pick ({dullStrikes})");
    }
}
