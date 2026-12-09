using System;
using System.Numerics;
using Chimera.Core.Ecology;
using Chimera.Core.Ecology.Agents;
using Chimera.Core.Ecology.Appearance;
using Chimera.Core.Ecology.Kinematics;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Physics;
using Chimera.Core.Presentation;
using Chimera.Core.Voxels;
using Xunit;

namespace Chimera.Tests.Ecology;

public sealed class CamouflageAndCyanJetIntegrationTests
{
    [Fact]
    public void PaletteAndCamouflageParity_UsesVoxelColorPalette_ForWallAndUndergroundOres()
    {
        var world = new VoxelWorld();
        // Solid granite wall adjacent to air cell (4, 5, 4) -> cardinal neighbor (5, 5, 4)
        world.SetVoxel(5, 5, 4, new Voxel(MaterialId.OreCinnabar));

        Vector3 sladeColor = VoxelColorPalette.GetBaseColor(MaterialId.RockSlade);
        Vector3 sphaleriteColor = VoxelColorPalette.GetBaseColor(MaterialId.OreSphalerite);
        Vector3 cinnabarColor = VoxelColorPalette.GetBaseColor(MaterialId.OreCinnabar);
        Vector3 slagColor = VoxelColorPalette.GetBaseColor(MaterialId.MineralSlag);

        Assert.NotEqual(new Vector3(0.55f, 0.55f, 0.55f), sladeColor);
        Assert.NotEqual(new Vector3(0.55f, 0.55f, 0.55f), sphaleriteColor);
        Assert.NotEqual(new Vector3(0.55f, 0.55f, 0.55f), cinnabarColor);
        Assert.NotEqual(new Vector3(0.55f, 0.55f, 0.55f), slagColor);
        Assert.Equal(cinnabarColor, VoxelChromaticCamouflageEngine.GetMaterialColorRgb(MaterialId.OreCinnabar));

        var camo = new VoxelChromaticCamouflageEngine { AdaptationRateSlider = 3.0f };
        for (ulong t = 0; t < 180; t++)
        {
            camo.StepCamouflage(t, new Vector3(4.5f, 5.5f, 4.5f), Vector3.Zero, world);
        }

        Assert.True(Vector3.Distance(camo.CurrentSkinTintRgb, cinnabarColor) < 0.05f,
            $"Expected wall-clinging White Lizard tint {camo.CurrentSkinTintRgb} to converge to OreCinnabar {cinnabarColor}.");
        Assert.True(camo.CamouflageStealthFactor > 0.85f);
    }

    [Fact]
    public void CamouflageStealth_ProjectsToBaseColorAlpha_WithoutMutatingBioluminescence()
    {
        Span<CreatureAgent> agents = stackalloc CreatureAgent[1];
        agents[0] = new CreatureAgent
        {
            EntityId = 110,
            SpeciesId = (byte)CreatureSpeciesId.WhiteLizard,
            Position = new Vector3(4.5f, 5.5f, 4.5f),
            BodySizeSlider = 0.72f,
            BaseColorRgb = new Vector3(0.76f, 0.22f, 0.18f),
            BioluminescenceSlider = 0.0f,
            CamouflageStealth01 = 1.0f,
            IsPawn = false,
            IsAlive = true
        };

        var projected = new PawnRenderState[1];
        CreatureRenderProjector.Project(agents, projected, out int count);

        Assert.Equal(1, count);
        Assert.InRange(projected[0].BaseColor.W, 0.149f, 0.151f);
        Assert.Equal(0.0f, projected[0].BioluminescenceIntensity);
    }

    [Fact]
    public void CyanLizardJetLeap_CollidesWithSolidVoxelWall_ViaAabbVoxelCollider()
    {
        var world = new VoxelWorld();
        for (int x = 0; x <= 14; x++)
        {
            for (int z = 0; z <= 6; z++)
            {
                world.SetVoxel(x, 0, z, new Voxel(MaterialId.RockGranite));
            }
        }
        // Solid granite wall at x = 8 blocking the jet leap path
        for (int y = 1; y <= 8; y++)
        {
            for (int z = 0; z <= 6; z++)
            {
                world.SetVoxel(8, y, z, new Voxel(MaterialId.RockGranite));
            }
        }

        var jet = new CyanLizardJetImpulseEngine();
        var body = new KinematicBodyState
        {
            Position = new Vector3(2.5f, 1.0f, 3.5f),
            HalfExtents = new Vector3(0.35f, 0.30f, 0.35f)
        };

        Assert.True(jet.TryInitiateLeap(body.Position, new Vector3(12.0f, 1.5f, 3.5f), 0));

        float maxX = body.Position.X;
        for (ulong t = 1; t <= 120; t++)
        {
            jet.StepJetTick(t, ref body.Velocity, body.IsGrounded, out _);
            if (jet.State != JetLeapState.Leaping && body.IsGrounded)
            {
                body.Velocity.X *= 0.7f;
                body.Velocity.Z *= 0.7f;
            }
            var horiz = new Vector2(body.Velocity.X, body.Velocity.Z);
            var input = new KinematicInput(horiz, jump: false, moveSpeed: horiz.Length(), gravity: KinematicInput.DefaultGravity);
            AabbVoxelCollider.Step(world, ref body, in input, bodyDryMassKg: 20.0f);
            if (body.Position.X > maxX) maxX = body.Position.X;
        }

        // Body center + half-extent (0.35) must not penetrate x = 8 wall face
        Assert.True(maxX <= 8.0f - body.HalfExtents.X + 0.01f,
            $"Cyan Lizard tunneled through x=8 wall! maxX={maxX}");
        Assert.True(maxX > 4.0f, $"Cyan Lizard did not leap forward (maxX={maxX}).");
    }

    [Fact]
    public void CamouflageAndCyanJet_ZeroSteadyStateGcAllocations()
    {
        var world = new VoxelWorld();
        for (int x = 0; x <= 10; x++)
        {
            for (int z = 0; z <= 10; z++)
            {
                world.SetVoxel(x, 0, z, new Voxel(MaterialId.RockBasalt));
            }
        }

        var camo = new VoxelChromaticCamouflageEngine();
        var jet = new CyanLizardJetImpulseEngine();
        var body = new KinematicBodyState
        {
            Position = new Vector3(5.0f, 1.0f, 5.0f),
            HalfExtents = new Vector3(0.35f, 0.30f, 0.35f)
        };

        // Warmup
        for (ulong t = 0; t < 20; t++)
        {
            camo.StepCamouflage(t, body.Position, body.Velocity, world);
            jet.StepJetTick(t, ref body.Velocity, body.IsGrounded, out _);
            AabbVoxelCollider.Step(world, ref body, default, bodyDryMassKg: 20.0f);
        }

        long before = GC.GetAllocatedBytesForCurrentThread();
        for (ulong t = 20; t < 260; t++)
        {
            camo.StepCamouflage(t, body.Position, body.Velocity, world);
            jet.StepJetTick(t, ref body.Velocity, body.IsGrounded, out _);
            AabbVoxelCollider.Step(world, ref body, default, bodyDryMassKg: 20.0f);
        }
        long after = GC.GetAllocatedBytesForCurrentThread();

        Assert.Equal(0L, after - before);
    }
}
