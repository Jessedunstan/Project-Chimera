using Godot;
using Chimera.Core.Micro.Fantasy;
using Chimera.Core.Simulation;
using Chimera.Core.Voxels;
using Chimera.Presentation.Godot.Game;

namespace Chimera.Presentation.Godot.World;

/// <summary>
/// Auto-save only: there is no manual save and no free reload. The session saves at a slider interval and on fate
/// events (wake, leave a host). Every save goes through <see cref="SavePlayerSession"/>, so a capture run or the
/// self-test never writes the player's files. A small ring of backups (count and spacing from sliders) is kept. A backup
/// is offered only after the slider count of true deaths within the slider window, or when the Hero is trapped (sealed in
/// an air pocket with no air path to the surface) for the slider time. Chat: /fate backup takes the offer.
/// </summary>
public partial class MainWorld
{
    private AutoSaveBackupRing? _autoSaveRing;
    private readonly SealedAirPocketProbe _trappedProbe = new();
    private long _autoSaveClockStart;
    private volatile bool _heroSealedIn;   // worker -> main thread: the last trapped probe result
    private int _autoSaveSeenTrueDeaths;
    private BackupOfferReason _autoSaveOfferShown;

    /// <summary>The auto-save clock (seconds): the start time plus the simulated time, so a pause stops it.</summary>
    private long AutoSaveNow => _autoSaveClockStart + (long)(_currentSimMicroTick / (ulong)HeroFateSettings.TicksPerSecond);

    /// <summary>_Ready: the ring, and the backups that exist from earlier sessions (not in a capture run).</summary>
    private void SetupAutoSave()
    {
        _autoSaveClockStart = System.DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        _autoSaveRing = new AutoSaveBackupRing(AutoSaveSettings.FromBank(_commandLineSliderBank));
        for (int slot = 0; slot < _autoSaveRing.Settings.BackupCount; slot++)
        {
            if (!_isAutomatedCaptureRun && PlayerSessionPersistence.TryLoadBackup(_config.Seed, slot, out PlayerSessionState backup))
            {
                _autoSaveRing.RestoreSlot(slot, backup.SavedUnixSeconds);
            }
        }
    }

    /// <summary>Simulation worker, once a second while the Hero lives: is the Hero sealed in?</summary>
    private void StepTrappedProbe(ulong microTick)
    {
        if (microTick % (ulong)HeroFateSettings.TicksPerSecond != 0UL || _heroHealth.IsDead || _fate.State != HeroFateState.Alive) return;
        if (IsRadialHollowEarthActive)
        {
            if (_radialHollowLoop == null) return;
            lock (_radialHollowLock)
            {
                var rp = _radialHollowLoop.PlayerBody.Position + (_radialHollowLoop.PlayerBody.Up * 1.0f);
                _heroSealedIn = _trappedProbe.IsSealed(
                    _radialHollowLoop.World,
                    static (_, _) => int.MaxValue,
                    (int)System.MathF.Floor(rp.X),
                    (int)System.MathF.Floor(rp.Y),
                    (int)System.MathF.Floor(rp.Z));
            }
            return;
        }
        System.Numerics.Vector3 p;
        lock (_heroInputLock) p = _heroKinematicBody.Position;
        _heroSealedIn = _trappedProbe.IsSealed(_voxelWorld, _stratigraphy, (int)System.MathF.Floor(p.X), (int)System.MathF.Floor(p.Y + 1.0f), (int)System.MathF.Floor(p.Z));
    }

    /// <summary>Main thread, each frame: save when due, count true deaths, watch the trap, and show an offer once.</summary>
    private void UpdateAutoSave()
    {
        if (_autoSaveRing == null) return;
        var fate = ReadFateView();
        long now = AutoSaveNow;
        if (fate.TrueDeaths > _autoSaveSeenTrueDeaths)
        {
            _autoSaveSeenTrueDeaths = fate.TrueDeaths;
            _autoSaveRing.RecordTrueDeath(now);
        }
        _autoSaveRing.RecordTrapped(_heroSealedIn && fate.State == HeroFateState.Alive, now);

        bool saveEvent = _autoSaveEventPending;
        if (fate.State == HeroFateState.Alive && !HeroHealthView().IsDead && _autoSaveRing.IsSaveDue(now, saveEvent))
        {
            _autoSaveEventPending = false;
            if (IsRadialHollowEarthActive)
            {
                SaveRadialHollowEarthSession();
            }
            else
            {
                SavePlayerSession();
            }
            if (_isAutomatedCaptureRun) _autoSaveRing.RecordSave(now); // the run keeps its clock; the player files stay untouched
        }

        BackupOfferReason offer = _autoSaveRing.GetOfferReason(now, out _);
        if (offer != _autoSaveOfferShown)
        {
            _autoSaveOfferShown = offer;
            if (offer != BackupOfferReason.None) FateLog($"⟲ {DescribeBackupOffer()}", new Color(0.7f, 0.85f, 1.0f));
        }
    }

    /// <summary>Delegates Radial Hollow Earth auto-saves through the unified <see cref="SavePlayerSession"/> capture gate.</summary>
    private void SaveRadialHollowEarthSession() => SavePlayerSession();

    /// <summary>One line: the backups, and the offer (or why there is none).</summary>
    private string DescribeBackupOffer()
    {
        if (_autoSaveRing == null) return "auto-save off";
        long now = AutoSaveNow;
        int count = 0;
        for (int slot = 0; slot < _autoSaveRing.Settings.BackupCount; slot++) if (_autoSaveRing.TryGetBackupTime(slot, out _)) count++;
        BackupOfferReason offer = _autoSaveRing.GetOfferReason(now, out long troubleStart);
        string saves = $"auto-save every {_autoSaveRing.Settings.IntervalSeconds} s, {count} of {_autoSaveRing.Settings.BackupCount} backups";
        if (offer == BackupOfferReason.None)
        {
            return $"{saves}; no backup offered (only after {_autoSaveRing.Settings.OfferDeaths} true deaths in {_autoSaveRing.Settings.OfferWindowSeconds} s, or {_autoSaveRing.Settings.TrappedSeconds} s sealed in)";
        }
        int slotBefore = _autoSaveRing.NewestBackupBefore(troubleStart);
        string why = offer == BackupOfferReason.QuickDeaths ? "you died again and again" : "you are sealed in with no way to the surface";
        if (slotBefore < 0) return $"{saves}; {why}, but no backup is older than the trouble";
        _autoSaveRing.TryGetBackupTime(slotBefore, out long time);
        return $"{saves}; {why}: a backup from {System.Math.Max(0, now - time)} s ago is offered. /fate backup takes it";
    }

    /// <summary>
    /// /fate backup: go back to the offered backup (the position and the hotbar of that save). The backup file holds the backpack
    /// too, but a restore does not take it: the world and the backpack keep what happened since (no item copies from a backup).
    /// </summary>
    private void RequestBackupRestore()
    {
        if (_autoSaveRing == null) return;
        BackupOfferReason offer = _autoSaveRing.GetOfferReason(AutoSaveNow, out long troubleStart);
        int slot = offer == BackupOfferReason.None ? -1 : _autoSaveRing.NewestBackupBefore(troubleStart);
        if (slot < 0)
        {
            _commandChat?.AddLogMessage($"[color=#b0bec5]⟲ {DescribeBackupOffer()}.[/color]");
            return;
        }
        if (!_isAutomatedCaptureRun && PlayerSessionPersistence.TryLoadBackup(_config.Seed, slot, out PlayerSessionState backup))
        {
            TeleportHero(new Vector3(backup.PositionX, backup.PositionY, backup.PositionZ));
            _activeHotbarSlot = backup.ActiveHotbarSlot;
            _tactileHotbarHud.SelectSlot(_activeHotbarSlot - 1);
            _autoSaveRing.ClearTrouble();
            FateLog($"⟲ You go back to backup {slot}. The world keeps what happened since; only your place returns.", new Color(0.7f, 0.85f, 1.0f));
            return;
        }
        _autoSaveRing.ClearTrouble();
        FateLog(_isAutomatedCaptureRun
            ? $"⟲ Backup {slot} is offered ({offer}). A capture run does not read player files, so the run stays where it is."
            : $"⟲ Backup {slot} is missing on disk.", new Color(0.7f, 0.85f, 1.0f));
    }
}
