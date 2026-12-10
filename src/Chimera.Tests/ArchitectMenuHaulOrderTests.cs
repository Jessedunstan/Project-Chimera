using System;
using System.IO;
using System.Numerics;
using Chimera.Core.Macro.Architecture;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Micro.AI;
using Chimera.Core.Micro.Anatomy;
using Chimera.Core.Micro.Needs;
using Chimera.Core.Navigation;
using Chimera.Core.Voxels;
using Xunit;

namespace Chimera.Tests;

/// <summary>The player makes HaulToStockpile orders through the Architect menu, as for the other designations.</summary>
public class ArchitectMenuHaulOrderTests
{
    private static string ReadGodotScript(params string[] relative)
    {
        string? dir = AppDomain.CurrentDomain.BaseDirectory;
        while (dir != null && !File.Exists(Path.Combine(dir, "Chimera.sln")))
            dir = Directory.GetParent(dir)?.FullName;
        Assert.NotNull(dir);
        return File.ReadAllText(Path.Combine(dir, "src", "Chimera.Presentation.Godot", "Scripts", Path.Combine(relative)));
    }

    [Fact]
    public void ArchitectMenu_OrdersCategory_HasAHaulToStockpileEntry()
    {
        // The box and click designation paths (MainWorld.Input.Mouse.cs) make an order from the selected job kind.
        string menu = ReadGodotScript("UI", "ArchitectMenu.cs");
        Assert.Contains("isOrder: true, jobKind: PawnJobKind.HaulToStockpile)", menu);
    }

    [Fact]
    public void HaulOrder_OnATerrainBlock_IsRefused_BecauseAHaulNeverDigs()
    {
        // A haul takes a loose block only (air above and on the 4 sides). Terrain needs a mining strike (Law IX).
        var world = new VoxelWorld();
        for (int x = -2; x <= 12; x++)
            for (int z = -2; z <= 12; z++)
                world.SetVoxel(x, 4, z, Voxel.CreateSolid(MaterialId.RockGranite));
        var stockpile = new ConstructionMaterialStockpile { Position = new Vector3(2.5f, 5.0f, 9.5f) };
        var driver = new PawnJobDriver3D { Stockpile = stockpile };
        var needs = new PawnNeedTracker(201);
        var health = PawnHealthSet.CreateFresh();
        Assert.True(driver.EnqueueDesignation(ArchitectDesignationOrder.CreateHaulToStockpile(6, 4, 2)));
        Vector3 pawnPos = new(1.5f, 5.0f, 2.5f);
        Vector3 velocity = Vector3.Zero;
        Assert.True(driver.TryStartNextQueuedDesignation(new VoxelPathfinder(), world, pawnPos, 1, out _));

        for (ulong tick = 1; tick <= 600 && driver.CurrentJob != PawnJobKind.Idle; tick++)
        {
            driver.StepJobMicroTick(tick, world, in health, needs, ref pawnPos, ref velocity, out _, out _, out _);
        }

        Assert.Equal(PawnJobKind.Idle, driver.CurrentJob);
        Assert.Equal(HaulRefusal.NoItem, driver.LastHaulRefusal);
        Assert.Equal(MaterialId.RockGranite, world.GetVoxel(6, 4, 2).Material);
        Assert.Equal(0, stockpile.TotalUnits);
    }
}
