using System;
using System.Numerics;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Macro.Settlements;
using Chimera.Core.Physics.Vehicles;
using Xunit;

namespace Chimera.Tests.Physics;

/// <summary>
/// Behavioral tests for Pillar 7C (CD-7..CD-9 OBB Vehicles) and Pillar 7D (CD-10 Stronghold Businesses &amp; Romance).
/// </summary>
public sealed class Pillar7CDVehiclesAndEnterpriseTests
{
    [Fact]
    public void ObbShip_FloatsIntactAndSinksOnWaterlineBreaches_ZeroGc()
    {
        var hull = new ObbVehicleHullGrid(6, 4, 10, MaterialId.WoodOak);
        var ship = new ObbVehicleState
        {
            VehicleId = 1,
            Kind = ObbVoxelVehicleKind.Ship,
            Center = new Vector3(0.0f, 56.0f, 0.0f),
            Orientation = Quaternion.Identity,
            HalfExtents = new Vector3(3.0f, 2.0f, 5.0f),
            TotalMassKg = 4500.0f,
            IntactVoxelCount = hull.CountIntactVoxels(),
            InitialVoxelCount = hull.CountIntactVoxels(),
        };

        for (int i = 0; i < 60; i++)
        {
            ObbVoxelVehicleEngine.StepObbVehicleTick(ref ship, null, 56.0f, Vector3.Zero, (ulong)i, 1.0f / 60.0f);
        }
        Assert.Equal((byte)0, ship.IsSinking);
        Assert.True(ship.Center.Y > 54.0f);

        // Breach waterline voxels across port/starboard
        for (int z = 1; z <= 7; z++)
        {
            ObbVoxelVehicleEngine.ApplyHullBreach(ref ship, hull, 0, 1, z);
        }
        ObbVoxelVehicleEngine.StepObbVehicleTick(ref ship, null, 56.0f, Vector3.Zero, 61, 1.0f / 60.0f);
        Assert.Equal((byte)1, ship.IsSinking);

        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 300; i++)
        {
            ObbVoxelVehicleEngine.StepObbVehicleTick(ref ship, null, 56.0f, Vector3.Zero, (ulong)(62 + i), 1.0f / 60.0f);
        }
        Assert.Equal(0L, GC.GetAllocatedBytesForCurrentThread() - before);
    }

    [Fact]
    public void ObbSkyAirship_LevitatesWithSkyStoneAndSailsWithWind()
    {
        var airship = new ObbVehicleState
        {
            VehicleId = 2,
            Kind = ObbVoxelVehicleKind.SkyAirship,
            Center = new Vector3(0.0f, 110.0f, 0.0f),
            Orientation = Quaternion.Identity,
            HalfExtents = new Vector3(4.0f, 3.0f, 8.0f),
            TotalMassKg = 2000.0f,
            SkyStoneBallastKg = 450.0f,
            SailTrim01 = 1.0f,
        };

        for (int i = 0; i < 120; i++)
        {
            ObbVoxelVehicleEngine.StepObbVehicleTick(ref airship, null, 56.0f, new Vector3(0.0f, 0.0f, 8.0f), (ulong)i, 1.0f / 60.0f);
        }

        Assert.True(airship.Center.Y > 110.0f);
        Assert.True(airship.Center.Z > 0.5f);
    }

    [Fact]
    public void StrongholdEnterprise_RequiresRealIngredients_And_SocialBondProgressesToMarriage()
    {
        var tavern = new StrongholdEnterpriseState
        {
            EnterpriseId = 1,
            Kind = EnterpriseKind.Restaurant,
            RoomBeauty01 = 0.85f,
            RoomWarmthK = 296.0f,
            IngredientStockUnits = 4,
            IsOpen = 1,
        };

        float rev1 = StrongholdEnterpriseAndSocialEngine.FulfillCustomerOrder(ref tavern, 4, 0.90f);
        Assert.True(rev1 > 20.0f);
        Assert.True(tavern.RenownStars >= 4.0f);
        Assert.Equal(0, tavern.IngredientStockUnits);

        // Zero fake orders when out of ingredients
        float revEmpty = StrongholdEnterpriseAndSocialEngine.FulfillCustomerOrder(ref tavern, 2, 0.90f);
        Assert.Equal(0.0f, revEmpty);

        var bond = new SocialBondRecord { EntityA = 1, EntityB = 2, Affinity01 = 0.5f };
        StrongholdEnterpriseAndSocialEngine.StepSocialInteraction(ref bond, 0.40f, weddingCeremonyPerformed: true);
        Assert.Equal((byte)1, bond.IsCourting);
        Assert.Equal((byte)1, bond.IsMarried);
    }
}
