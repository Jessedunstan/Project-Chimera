using Xunit;
using Chimera.Core.Macro.Materials;
using Chimera.Core.MathEngine;
using Chimera.Core.Simulation;
using Chimera.Core.Voxels;

namespace Chimera.Tests;

/// <summary>Auto-save only: the save interval, the backup ring and its rotation, and the rule that offers a backup.</summary>
public class AutoSaveBackupRingTests
{
    private static AutoSaveSettings Small => new(intervalSeconds: 60, backupCount: 3, backupSpacingSeconds: 300, offerDeaths: 2, offerWindowSeconds: 600, trappedSeconds: 120);

    [Fact]
    public void Defaults_ComeFromTheSliders()
    {
        var s = AutoSaveSettings.FromBank(new ContinuousParameterBank());
        Assert.Equal(120, s.IntervalSeconds);
        Assert.Equal(3, s.BackupCount);
        Assert.Equal(300, s.BackupSpacingSeconds);
        Assert.Equal(2, s.OfferDeaths);
    }

    [Fact]
    public void Save_IsDueAtTheInterval_OrOnAnEvent()
    {
        var ring = new AutoSaveBackupRing(Small);
        Assert.True(ring.IsSaveDue(0, false)); // no save yet
        ring.RecordSave(0);
        Assert.False(ring.IsSaveDue(59, false));
        Assert.True(ring.IsSaveDue(59, true));
        Assert.True(ring.IsSaveDue(60, false));
    }

    [Fact]
    public void Backups_KeepTheSpacing_AndTheOldestRotatesOut()
    {
        var ring = new AutoSaveBackupRing(Small);
        Assert.Equal(0, ring.RecordSave(0));
        Assert.Equal(-1, ring.RecordSave(60));   // younger than the spacing: no backup
        Assert.Equal(1, ring.RecordSave(300));
        Assert.Equal(2, ring.RecordSave(600));
        Assert.Equal(0, ring.RecordSave(900));   // the ring is full: slot 0 (the oldest, time 0) is reused
        Assert.True(ring.TryGetBackupTime(0, out long t0));
        Assert.Equal(900, t0);
        Assert.False(ring.TryGetBackupTime(3, out _)); // slider count 3: no fourth slot
    }

    [Fact]
    public void NoOffer_ForOneTrueDeath_OrDeathsFarApart()
    {
        var ring = new AutoSaveBackupRing(Small);
        ring.RecordTrueDeath(1000);
        Assert.Equal(BackupOfferReason.None, ring.GetOfferReason(1001, out _));
        ring.RecordTrueDeath(1700); // 700 s later: outside the 600 s window
        Assert.Equal(BackupOfferReason.None, ring.GetOfferReason(1701, out _));
    }

    [Fact]
    public void QuickDeaths_OfferTheNewestBackupFromBeforeTheFirstDeath()
    {
        var ring = new AutoSaveBackupRing(Small);
        ring.RecordSave(0);
        ring.RecordSave(300);
        ring.RecordSave(600);    // after the first death: not offered
        ring.RecordTrueDeath(500);
        ring.RecordTrueDeath(700);
        Assert.Equal(BackupOfferReason.QuickDeaths, ring.GetOfferReason(710, out long start));
        Assert.Equal(500, start);
        Assert.Equal(1, ring.NewestBackupBefore(start)); // the backup of time 300
        ring.ClearTrouble();
        Assert.Equal(BackupOfferReason.None, ring.GetOfferReason(711, out _));
    }

    [Fact]
    public void Trapped_OffersABackup_OnlyAfterTheSliderTime()
    {
        var ring = new AutoSaveBackupRing(Small);
        ring.RecordSave(0);
        ring.RecordTrapped(true, 1000);
        Assert.Equal(BackupOfferReason.None, ring.GetOfferReason(1119, out _));
        ring.RecordTrapped(true, 1119);
        Assert.Equal(BackupOfferReason.Trapped, ring.GetOfferReason(1120, out long start));
        Assert.Equal(1000, start);
        Assert.Equal(0, ring.NewestBackupBefore(start));
        ring.RecordTrapped(false, 1121);
        Assert.Equal(BackupOfferReason.None, ring.GetOfferReason(1122, out _));
    }

    [Fact]
    public void BackupFromAnEarlierSession_IsKnownAfterRestore()
    {
        var ring = new AutoSaveBackupRing(Small);
        ring.RestoreSlot(1, 5000);
        Assert.Equal(1, ring.NewestBackupBefore(6000));
        Assert.Equal(-1, ring.RecordSave(5100)); // the restored backup keeps the spacing
        Assert.Equal(2, ring.RecordSave(5300));  // the next slot after the restored one
    }

    // --- The sealed air pocket probe ---

    private static int Flat(int x, int z) => 100; // ground surface at y = 100

    [Fact]
    public void Probe_SealedRoomUnderground_IsTrapped()
    {
        var world = new VoxelWorld();
        var rock = Voxel.CreateArchitectural(MaterialId.RockGranite);
        // A 3 x 3 x 3 air room at y 50..52, closed by rock on all sides.
        for (int x = -1; x <= 5; x++)
        for (int y = 48; y <= 54; y++)
        for (int z = -1; z <= 5; z++)
        {
            bool inside = x >= 1 && x <= 3 && y >= 50 && y <= 52 && z >= 1 && z <= 3;
            world.SetVoxel(x, y, z, inside ? Voxel.Air : rock);
        }
        var probe = new SealedAirPocketProbe();
        Assert.True(probe.IsSealed(world, Flat, 2, 50, 2));

        // Open a shaft from the room up to the surface: no longer trapped.
        for (int y = 53; y <= 100 + 1; y++) world.SetVoxel(2, y, 2, Voxel.Air);
        Assert.False(probe.IsSealed(world, Flat, 2, 50, 2));
    }

    [Fact]
    public void Probe_HeroAboveTheSurface_IsNotTrapped()
    {
        var world = new VoxelWorld();
        Assert.False(new SealedAirPocketProbe().IsSealed(world, Flat, 0, 101, 0));
    }
}
