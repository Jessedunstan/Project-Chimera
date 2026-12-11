using System;
using Chimera.Core.Macro.Geology;
using Chimera.Core.MathEngine;
using Chimera.Core.Voxels;

namespace Chimera.Core.Simulation;

/// <summary>Auto-save parameters from the slider bank (sliders 1104 - 1109).</summary>
public readonly struct AutoSaveSettings
{
    public long IntervalSeconds { get; }
    public int BackupCount { get; }
    public long BackupSpacingSeconds { get; }
    public int OfferDeaths { get; }
    public long OfferWindowSeconds { get; }
    public long TrappedSeconds { get; }

    public AutoSaveSettings(float intervalSeconds, float backupCount, float backupSpacingSeconds, float offerDeaths, float offerWindowSeconds, float trappedSeconds)
    {
        IntervalSeconds = Math.Max(1L, (long)MathF.Round(intervalSeconds));
        BackupCount = Math.Clamp((int)MathF.Round(backupCount), 1, AutoSaveBackupRing.MaxBackups);
        BackupSpacingSeconds = Math.Max(0L, (long)MathF.Round(backupSpacingSeconds));
        OfferDeaths = Math.Clamp((int)MathF.Round(offerDeaths), 1, AutoSaveBackupRing.MaxRememberedDeaths);
        OfferWindowSeconds = Math.Max(1L, (long)MathF.Round(offerWindowSeconds));
        TrappedSeconds = Math.Max(1L, (long)MathF.Round(trappedSeconds));
    }

    public static AutoSaveSettings FromBank(ContinuousParameterBank bank)
    {
        ArgumentNullException.ThrowIfNull(bank);
        return new AutoSaveSettings(
            bank.GetSliderValue(SliderId.AutoSaveIntervalSeconds),
            bank.GetSliderValue(SliderId.AutoSaveBackupCount),
            bank.GetSliderValue(SliderId.AutoSaveBackupSpacingSeconds),
            bank.GetSliderValue(SliderId.AutoSaveOfferDeaths),
            bank.GetSliderValue(SliderId.AutoSaveOfferWindowSeconds),
            bank.GetSliderValue(SliderId.AutoSaveTrappedSeconds));
    }
}

/// <summary>Why a backup is offered.</summary>
public enum BackupOfferReason : byte { None = 0, QuickDeaths = 1, Trapped = 2 }

/// <summary>
/// The auto-save rule. There is no manual save: the game saves at an interval and after some events, and keeps a small
/// ring of backups (a backup at most once in the spacing time; the oldest backup rotates out). A backup is offered only
/// when the Hero died for good several times in a short window, or is trapped in a sealed air pocket for some time.
/// The offered backup is the newest one that is older than the start of the trouble. Time is in seconds of a clock that
/// the caller gives (it must not go back). File I/O is not here: the caller copies the save file into the slot.
/// </summary>
public sealed class AutoSaveBackupRing
{
    public const int MaxBackups = 8;            // buffer capacity of the ring (slider AutoSaveBackupCount is at most this)
    public const int MaxRememberedDeaths = 16;  // buffer capacity of the death times

    private readonly AutoSaveSettings _settings;
    private readonly long[] _backupTimes = new long[MaxBackups];
    private readonly bool[] _backupUsed = new bool[MaxBackups];
    private readonly long[] _deathTimes = new long[MaxRememberedDeaths];
    private int _nextBackupSlot;
    private int _deathCount;
    private long _lastSave = long.MinValue;
    private long _lastBackup = long.MinValue;
    private long _trappedSince = -1;

    public AutoSaveBackupRing(in AutoSaveSettings settings) => _settings = settings;

    public AutoSaveSettings Settings => _settings;
    public long LastSaveTime => _lastSave;

    /// <summary>True when an auto-save is due: the interval has passed since the last save, or a save event came.</summary>
    public bool IsSaveDue(long now, bool saveEvent) => saveEvent || _lastSave == long.MinValue || now - _lastSave >= _settings.IntervalSeconds;

    /// <summary>
    /// Records a save at <paramref name="now"/>. Returns the backup slot that must get a copy of this save, or -1 when
    /// the last backup is younger than the spacing. The ring reuses the oldest slot when all slots are full.
    /// </summary>
    public int RecordSave(long now)
    {
        _lastSave = now;
        if (_lastBackup != long.MinValue && now - _lastBackup < _settings.BackupSpacingSeconds) return -1;
        int slot = _nextBackupSlot;
        _backupTimes[slot] = now;
        _backupUsed[slot] = true;
        _lastBackup = now;
        _nextBackupSlot = (slot + 1) % _settings.BackupCount;
        return slot;
    }

    /// <summary>A backup that exists on disk from an earlier session (startup).</summary>
    public void RestoreSlot(int slot, long savedTime)
    {
        if ((uint)slot >= (uint)_settings.BackupCount) return;
        _backupTimes[slot] = savedTime;
        _backupUsed[slot] = true;
        if (_lastBackup == long.MinValue || savedTime > _lastBackup)
        {
            _lastBackup = savedTime;
            _nextBackupSlot = (slot + 1) % _settings.BackupCount;
        }
    }

    public bool TryGetBackupTime(int slot, out long time)
    {
        bool used = (uint)slot < (uint)_settings.BackupCount && _backupUsed[slot];
        time = used ? _backupTimes[slot] : 0;
        return used;
    }

    /// <summary>A true death of the Hero at <paramref name="now"/>.</summary>
    public void RecordTrueDeath(long now)
    {
        if (_deathCount == MaxRememberedDeaths)
        {
            Array.Copy(_deathTimes, 1, _deathTimes, 0, MaxRememberedDeaths - 1);
            _deathCount--;
        }
        _deathTimes[_deathCount++] = now;
    }

    /// <summary>The trapped probe result at <paramref name="now"/> (the caller runs the probe at its own rate).</summary>
    public void RecordTrapped(bool trapped, long now)
    {
        if (!trapped) _trappedSince = -1;
        else if (_trappedSince < 0) _trappedSince = now;
    }

    /// <summary>A backup was used (or declined): the trouble is over, the offer ends.</summary>
    public void ClearTrouble()
    {
        _deathCount = 0;
        _trappedSince = -1;
    }

    /// <summary>
    /// The offer rule: QuickDeaths when at least the slider count of true deaths happened within the window, Trapped when
    /// the Hero has been trapped for the slider time. <paramref name="troubleStart"/> is the first death of the streak or
    /// the start of the trap.
    /// </summary>
    public BackupOfferReason GetOfferReason(long now, out long troubleStart)
    {
        int inWindow = 0;
        troubleStart = now;
        for (int i = _deathCount - 1; i >= 0; i--)
        {
            if (now - _deathTimes[i] > _settings.OfferWindowSeconds) break;
            inWindow++;
            troubleStart = _deathTimes[i];
        }
        if (inWindow >= _settings.OfferDeaths) return BackupOfferReason.QuickDeaths;
        if (_trappedSince >= 0 && now - _trappedSince >= _settings.TrappedSeconds)
        {
            troubleStart = _trappedSince;
            return BackupOfferReason.Trapped;
        }
        troubleStart = now;
        return BackupOfferReason.None;
    }

    /// <summary>The newest backup slot saved before <paramref name="before"/>, or -1 when no backup is that old.</summary>
    public int NewestBackupBefore(long before)
    {
        int best = -1;
        long bestTime = long.MinValue;
        for (int i = 0; i < _settings.BackupCount; i++)
        {
            if (!_backupUsed[i] || _backupTimes[i] >= before || _backupTimes[i] <= bestTime) continue;
            best = i;
            bestTime = _backupTimes[i];
        }
        return best;
    }
}

/// <summary>
/// "Trapped", first honest version: the Hero is in a sealed air pocket below the surface. A flood fill goes through the
/// air cells from the Hero cell (6 neighbours) inside a box around the Hero. It ends as soon as it reaches a cell at
/// or above the ground surface of its column (open to the surface), or the box border (the result is not known there, so
/// it counts as not trapped). Only when the fill runs out of cells inside the box is the Hero trapped. It does not
/// look ahead at a route that the Hero could dig or climb: that is future work.
/// </summary>
public sealed class SealedAirPocketProbe
{
    public const int BoxRadius = 16; // buffer capacity: the box is (2 x 16 + 1)^3 cells
    private const int Side = (2 * BoxRadius) + 1;
    private readonly bool[] _visited = new bool[Side * Side * Side];
    private readonly int[] _queue = new int[Side * Side * Side];

    /// <summary>True when the air pocket around the cell is sealed (no air path to the surface within the box).</summary>
    public bool IsSealed(IVoxelVolume world, GeologicalStratigraphyGenerator stratigraphy, int x, int y, int z)
    {
        ArgumentNullException.ThrowIfNull(world);
        ArgumentNullException.ThrowIfNull(stratigraphy);
        return IsSealed(world, stratigraphy.GetSurfaceElevation, x, y, z);
    }

    /// <summary>The same rule with any surface function (tests).</summary>
    public bool IsSealed(IVoxelVolume world, Func<int, int, int> surfaceElevation, int x, int y, int z)
    {
        Array.Clear(_visited);
        int head = 0, tail = 0;
        if (world.GetVoxel(x, y, z).IsSolid) return false; // the Hero stands in a solid cell: no pocket to judge
        _queue[tail++] = Index(BoxRadius, BoxRadius, BoxRadius);
        _visited[_queue[0]] = true;
        while (head < tail)
        {
            int cell = _queue[head++];
            int lx = cell % Side, ly = (cell / Side) % Side, lz = cell / (Side * Side);
            int wx = x + lx - BoxRadius, wy = y + ly - BoxRadius, wz = z + lz - BoxRadius;
            if (wy > surfaceElevation(wx, wz)) return false; // open to the surface
            for (int n = 0; n < 6; n++)
            {
                int nx = lx + (n == 0 ? 1 : n == 1 ? -1 : 0);
                int ny = ly + (n == 2 ? 1 : n == 3 ? -1 : 0);
                int nz = lz + (n == 4 ? 1 : n == 5 ? -1 : 0);
                bool solid = world.GetVoxel(x + nx - BoxRadius, y + ny - BoxRadius, z + nz - BoxRadius).IsSolid;
                if (nx < 0 || ny < 0 || nz < 0 || nx >= Side || ny >= Side || nz >= Side)
                {
                    if (solid) continue;
                    return false; // air at the box border: the pocket goes on, the result is not known
                }
                int next = Index(nx, ny, nz);
                if (_visited[next]) continue;
                _visited[next] = true;
                if (solid) continue;
                _queue[tail++] = next;
            }
        }
        return true;
    }

    private static int Index(int lx, int ly, int lz) => lx + (ly * Side) + (lz * Side * Side);
}
