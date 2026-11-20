using System;
using Chimera.Core.Macro.Diplomacy;
using Chimera.Core.Macro.History;
using Xunit;

namespace Chimera.Tests.Macro;

public sealed class DiplomacyRadarProjectorTests
{
    private static HistoricalCivilizationRecord[] CreateTestCivilizations()
    {
        return new[]
        {
            new HistoricalCivilizationRecord(1, speciesId: 1, foundedYear: 1, new FixedString64("The Iron Bastion"), new FixedString64("King Urist"), -180, 52, 220),
            new HistoricalCivilizationRecord(2, speciesId: 2, foundedYear: 1, new FixedString64("The Emerald Canopy"), new FixedString64("Queen Caerwen"), 310, 68, -140),
            new HistoricalCivilizationRecord(3, speciesId: 3, foundedYear: 5, new FixedString64("The Golden Plains"), new FixedString64("Regent Brandon"), 0, 56, 0),
            new HistoricalCivilizationRecord(4, speciesId: 4, foundedYear: 12, new FixedString64("The Ash Pit Legion"), new FixedString64("Warlord Snagtooth"), -280, 24, -320)
        };
    }

    [Fact]
    public void ProjectBeacons_InsideRadius_ProjectsNormalizedCoordinates()
    {
        var beacons = new[]
        {
            new DiplomacyRadarBeacon(RadarBeaconKind.CivilizationCapital, civId: 3, worldX: 16, worldY: 56, worldZ: -32, new FixedString64("Settlement Alpha"))
        };

        var blips = new RadarProjectedBlip[4];
        DiplomacyRadarProjector.ProjectBeacons(playerX: 0, playerZ: 0, radiusMeters: 64f, beacons, blips, out int count);

        Assert.Equal(1, count);
        Assert.False(blips[0].IsPerimeter);
        Assert.Equal(0.25f, blips[0].NormalizedX, 0.01f);  // 16 / 64
        Assert.Equal(-0.50f, blips[0].NormalizedY, 0.01f); // -32 / 64
        Assert.Equal(35.77f, blips[0].DistanceMeters, 0.1f);
    }

    [Fact]
    public void ProjectBeacons_OutsideRadius_ClampsToPerimeterUnitCircle()
    {
        var beacons = new[]
        {
            new DiplomacyRadarBeacon(RadarBeaconKind.CivilizationCapital, civId: 1, worldX: -180, worldY: 52, worldZ: 220, new FixedString64("Iron Bastion"))
        };

        var blips = new RadarProjectedBlip[4];
        DiplomacyRadarProjector.ProjectBeacons(playerX: 0, playerZ: 0, radiusMeters: 64f, beacons, blips, out int count);

        Assert.Equal(1, count);
        Assert.True(blips[0].IsPerimeter);

        // Distance from (0,0) to (-180, 220) is ~284.25m
        Assert.True(blips[0].DistanceMeters > 280f);

        // Clamped coordinates must lie on unit circle: normX^2 + normY^2 == 1.0
        float rSq = (blips[0].NormalizedX * blips[0].NormalizedX) + (blips[0].NormalizedY * blips[0].NormalizedY);
        Assert.Equal(1.0f, rSq, 0.01f);
    }

    [Fact]
    public void EvaluateTerritorialSovereignty_NearCapital_ReturnsDominantTerritory()
    {
        var civs = CreateTestCivilizations();

        DiplomacyRadarProjector.EvaluateTerritorialSovereignty(
            playerX: -175, playerZ: 215, civs,
            out byte dominantCivId, out float borderFriction, out string territoryName);

        Assert.Equal(1, dominantCivId); // Dwarves
        Assert.Equal("Dwarven Bastion Domain", territoryName);
        Assert.True(borderFriction < 0.2f);
    }

    [Fact]
    public void EvaluateTerritorialSovereignty_BetweenFactions_IdentifiesFrontierBorder()
    {
        var civs = CreateTestCivilizations();

        // Coordinates halfway between Humans (0, 0) and Goblins (-280, -320)
        DiplomacyRadarProjector.EvaluateTerritorialSovereignty(
            playerX: -140, playerZ: -160, civs,
            out byte dominantCivId, out float borderFriction, out string territoryName);

        Assert.True(borderFriction > 0.5f);
        Assert.Contains("Goblin", territoryName);
    }

    [Fact]
    public void ProjectBeacons_SteadyState_ZeroGCAllocations()
    {
        var beacons = new[]
        {
            new DiplomacyRadarBeacon(RadarBeaconKind.CivilizationCapital, civId: 1, worldX: -180, worldY: 52, worldZ: 220, new FixedString64("Iron Bastion")),
            new DiplomacyRadarBeacon(RadarBeaconKind.CivilizationCapital, civId: 2, worldX: 310, worldY: 68, worldZ: -140, new FixedString64("Emerald Canopy")),
            new DiplomacyRadarBeacon(RadarBeaconKind.FrontierBattlefield, civId: 4, worldX: -100, worldY: 55, worldZ: -80, new FixedString64("Bloody Crossing")),
            new DiplomacyRadarBeacon(RadarBeaconKind.NecromancerSpire, civId: 5, worldX: 60, worldY: 64, worldZ: -60, new FixedString64("Obsidian Spire"))
        };

        var blips = new RadarProjectedBlip[16];

        // Warm up
        DiplomacyRadarProjector.ProjectBeacons(0, 0, 64f, beacons, blips, out _);

        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 100; i++)
        {
            DiplomacyRadarProjector.ProjectBeacons(i, -i, 64f, beacons, blips, out _);
        }
        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;

        Assert.Equal(0L, allocated);
    }
}
