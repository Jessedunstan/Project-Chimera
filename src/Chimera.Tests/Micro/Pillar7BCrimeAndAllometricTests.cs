using System;
using Chimera.Core.Ecology;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Micro.Crime;
using Chimera.Core.Physics;
using Chimera.Core.Voxels;
using Xunit;

namespace Chimera.Tests.Micro;

/// <summary>
/// Behavioral tests for Pillar 7B (CD-5 &amp; CD-6):
/// - Pickpocket -> Bounty -> Rope Hogtie -> Voxel Jail enclosure validation.
/// - Allometric Kleiber (M^0.75) wyvern/mount growth from hatchling to rideable adult.
/// - Dwarven Gear-Train &amp; Runic Soul-Stone Torque Automaton (0-byte GC).
/// </summary>
public sealed class Pillar7BCrimeAndAllometricTests
{
    private static VoxelWorld BuildSolidJailCell(int cx, int floorY, int cz, bool leaveHoleInWall = false)
    {
        var world = new VoxelWorld();
        for (int dy = 0; dy <= 3; dy++)
        {
            int y = floorY + dy;
            bool cap = dy == 0 || dy == 3;
            for (int dz = -2; dz <= 2; dz++)
            {
                for (int dx = -2; dx <= 2; dx++)
                {
                    bool wall = Math.Abs(dx) == 2 || Math.Abs(dz) == 2;
                    if (cap || wall)
                    {
                        if (leaveHoleInWall && dy == 1 && dx == 2 && dz == 0)
                        {
                            continue;
                        }
                        world.SetVoxel(cx + dx, y, cz + dz, Voxel.CreateSolid(MaterialId.RockGranite));
                    }
                }
            }
        }
        return world;
    }

    [Fact]
    public void BountyAndVoxelJail_RejectsBreachedCell_And_PaysOutEnclosedHogtiedDelivery()
    {
        var breachedWorld = BuildSolidJailCell(10, 20, 10, leaveHoleInWall: true);
        var enclosedWorld = BuildSolidJailCell(10, 20, 10, leaveHoleInWall: false);

        var record = new CrimeBountyRecord { EntityId = 55 };
        bool clean = BountyAndVoxelJailEngine.TryPickpocketAndTriggerBounty(ref record, stealthRoll01: 0.2f, witnessPerception01: 0.8f, stolenValueGold: 100.0f);
        Assert.False(clean);
        Assert.True(record.BountyGold >= 150.0f);

        var joint = new PhysicalGrappleJoint(1, 55, 0, 1);
        BountyAndVoxelJailEngine.HogtieWithGrappleJoint(ref joint, ref record);
        Assert.Equal((byte)1, record.IsHogtied);

        // Breached cell rejects delivery
        float rejectedPayout = BountyAndVoxelJailEngine.DeliverToVoxelJail(breachedWorld, ref record, 10, 20, 10);
        Assert.Equal(0.0f, rejectedPayout);
        Assert.Equal((byte)0, record.IsJailed);

        // Enclosed cell pays out bounty
        float payout = BountyAndVoxelJailEngine.DeliverToVoxelJail(enclosedWorld, ref record, 10, 20, 10);
        Assert.True(payout >= 150.0f);
        Assert.Equal((byte)1, record.IsJailed);
        Assert.Equal(0.0f, record.BountyGold);
    }

    [Fact]
    public void AllometricMountAndAutomaton_ScaleAndConsumeSoulStoneWithZeroGc()
    {
        var wyvern = new AllometricMountGrowthState
        {
            CreatureId = 9,
            BaseHatchlingMassKg = 15.0f,
            BiomassKg = 15.0f,
        };

        AllometricMountAndAutomataEngine.FeedAndGrowAllometricMount(ref wyvern, 0.0f);
        Assert.False(wyvern.IsRideable);

        AllometricMountAndAutomataEngine.FeedAndGrowAllometricMount(ref wyvern, 420.0f);
        Assert.True(wyvern.IsRideable);
        Assert.Equal((byte)3, wyvern.GrowthStage);
        Assert.True(wyvern.WingspanMeters > 4.0f);

        var automaton = new DwarvenClockworkAutomatonState
        {
            AutomatonId = 3,
            GearRatio = 4.0f,
            SoulStoneCharge01 = 1.0f,
            MaxSoulStoneEnergyJ = 5000.0f,
            IsActive = 1,
        };

        AllometricMountAndAutomataEngine.StepDwarvenClockworkAutomaton(ref automaton, 400.0f, 1.0f / 60.0f);
        Assert.Equal((byte)1, automaton.IsActive);
        Assert.True(automaton.SoulStoneCharge01 < 1.0f);
        Assert.True(automaton.OutputTorqueNm > 0.0f);

        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 500; i++)
        {
            AllometricMountAndAutomataEngine.StepDwarvenClockworkAutomaton(ref automaton, 400.0f, 1.0f / 60.0f);
        }
        Assert.Equal(0L, GC.GetAllocatedBytesForCurrentThread() - before);
    }
}
