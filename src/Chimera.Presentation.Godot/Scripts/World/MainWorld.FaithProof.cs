using Godot;
using Chimera.Core.Micro.Anatomy;
using Chimera.Core.Micro.Fantasy;
using Chimera.Presentation.Godot.Camera;
using Chimera.Presentation.Godot.UI;

namespace Chimera.Presentation.Godot.World;

/// <summary>
/// Proof capture for the Faith Power Reservoir: <c>--capture-faith-proof</c>. The colonist walks to the shrine for
/// recreation and prays at the altar (the normal job path; the proof only lowers the joy need). The Hero offers the
/// held torch with the right-click altar handler. Then a test wound on the Hero; the Hero prays and the ritual asks for
/// Mending with no /bless. Last, /bless serenity (the debug path).
/// The log shows the reservoir after each step and the state before and after each blessing.
/// </summary>
public partial class MainWorld
{
    private const int FaithProofStableFrames = 240;   // frames with a constant chunk count before the proof starts
    private const int FaithProofSettleFrames = 45;    // drawn frames between two steps, and before a shot
    private const ulong FaithProofTimeoutMs = 180000; // real time for the colonist to reach the altar, or for a prayer to end
    private const float FaithProofJoyNeed = 0.05f;    // a low joy need: the colonist then chooses a recreation walk to the shrine
    private const float FaithProofHeroWoundHp = 15.0f; // the test wound on the Hero torso before the Mending blessing
    private const float FaithProofViewDistance = 6.0f; // camera distance from the altar, m
    private const float FaithProofViewHeight = 3.0f;   // camera height above the altar, m

    private bool _autoCaptureFaithProof;
    private int _faithProofStep = -1;
    private int _faithProofStableFrames;
    private int _faithProofLastLoadedChunks = -1;
    private int _faithProofNextDrawnFrame;
    private ulong _faithProofWaitStartMs;
    private float _faithProofHeroWound; // main thread -> simulation worker (Interlocked)
    private int _faithProofBlessingsBefore;

    /// <summary>Simulation worker: applies the test wound of the faith proof (proof set-up only).</summary>
    private void ServiceFaithProofWound()
    {
        float wound = System.Threading.Interlocked.Exchange(ref _faithProofHeroWound, 0.0f);
        if (wound > 0.0f) _heroHealth.InflictDamage(PawnBodyPartIndex.Torso, wound);
    }

    private void ProcessMainWorldFaithProofCapture()
    {
        const int done = 12;
        if (_cameraController == null || _faithProofStep >= done) return;

        if (_faithProofStep < 0)
        {
            if (_hudCanvas != null) _hudCanvas.Visible = false;
            _commandChat.Visible = false;
            if (_beaconManager != null) _beaconManager.BeaconsVisible = false;
            if (_heroArm != null) _heroArm.Visible = false;
            if (_cameraController.Mode != CameraMode.HeroFirstPerson) _cameraController.Mode = CameraMode.HeroFirstPerson;
            _faithProofStep = 0;
            return;
        }

        if (_faithProofStep == 0)
        {
            if (_faithProofWaitStartMs == 0) _faithProofWaitStartMs = Time.GetTicksMsec();
            bool streamingTimedOut = Time.GetTicksMsec() - _faithProofWaitStartMs > FaithProofTimeoutMs;
            if (!streamingTimedOut && (_pendingChunkLoadCount > 0 || _needsRemesh || _loadedChunkCount != _faithProofLastLoadedChunks))
            {
                _faithProofLastLoadedChunks = _loadedChunkCount;
                _faithProofStableFrames = 0;
                return;
            }
            if (!streamingTimedOut && ++_faithProofStableFrames < FaithProofStableFrames) return;
            if (streamingTimedOut) GD.Print($"[MainWorld] Faith proof: chunk streaming did not settle in {FaithProofTimeoutMs / 1000} s ({_pendingChunkLoadCount} pending, {_loadedChunkCount} loaded). The proof goes on.");
        }
        if (Engine.GetFramesDrawn() < _faithProofNextDrawnFrame) return;
        _faithProofNextDrawnFrame = Engine.GetFramesDrawn() + FaithProofSettleFrames;
        ulong now = Time.GetTicksMsec();

        switch (_faithProofStep)
        {
            case 0:
            {
                if (!_faithAltarPlaced)
                {
                    GD.PrintErr("[MainWorld] Faith proof: no altar was built.");
                    _faithProofStep = done;
                    SafeQuitAutomatedCapture("[MainWorld] Automated faith proof capture failed. Quitting.");
                    break;
                }
                int heroX = _faithAltarX + 2;
                int heroZ = _faithAltarZ + 1;
                TeleportHero(new Vector3(heroX + 0.5f, _stratigraphy.GetSurfaceElevation(heroX, heroZ) + 1.0f, heroZ + 0.5f));
                GD.Print($"[MainWorld] Faith proof start: {PublishedColonyFaith.Meme} power {PublishedColonyFaith.Power:F2} (devotion only so far, {PublishedColonyFaith.LastBelieverCount} believers). Hero {HeroDistanceToAltar():F1} m from the altar. Colonist job {_colonistJobDriver.CurrentJob}, joy {_colonistNeeds.JoyLevel:F2} -> {FaithProofJoyNeed:F2}.");
                _colonistNeeds.JoyLevel = FaithProofJoyNeed;
                _faithProofWaitStartMs = now;
                _faithProofStep = 1;
                break;
            }
            case 1:
                if (!IsColonistPraying)
                {
                    if (now - _faithProofWaitStartMs < FaithProofTimeoutMs) break;
                    GD.PrintErr($"[MainWorld] Faith proof: the colonist did not pray in time (job {_colonistJobDriver.CurrentJob}, at {_creatureAgents[4].Position}). The Hero prays instead.");
                    TriggerHeroPrayer();
                }
                AimFaithProofView();
                GD.Print($"[MainWorld] Faith proof: prayer starts. Power {PublishedColonyFaith.Power:F2}, inflow {PublishedColonyFaith.LastInflowPerSecond:F3}/s, colonist at {_creatureAgents[4].Position}, {System.Numerics.Vector3.Distance(_creatureAgents[4].Position, _faithAltarCenter):F1} m from the altar.");
                _faithProofWaitStartMs = now;
                _faithProofStep = 2;
                break;
            case 2:
                SaveFaithProofScreenshot("1_altar_colonist_prays.png");
                GD.Print($"[MainWorld] Faith proof: while praying, power {PublishedColonyFaith.Power:F2}, inflow {PublishedColonyFaith.LastInflowPerSecond:F3}/s, praying {PublishedColonyFaith.LastPrayingCount} of {PublishedColonyFaith.LastBelieverCount}.");
                _faithProofStep = 3;
                break;
            case 3:
                if ((IsColonistPraying || IsHeroPraying) && now - _faithProofWaitStartMs < FaithProofTimeoutMs) break;
                GD.Print($"[MainWorld] Faith proof: prayer ended. Power {PublishedColonyFaith.Power:F2} (from prayer in total {PublishedColonyFaith.TotalPrayerInflow:F2}, from devotion {PublishedColonyFaith.TotalDevotionInflow:F2}, decay {PublishedColonyFaith.TotalDecay:F3}).");
                _faithProofStep = 4;
                break;
            case 4:
                TriggerFaithProofSacrificeAtAltar();
                _faithProofStep = 5;
                break;
            case 5:
                GD.Print($"[MainWorld] Faith proof: after the sacrifice, power {PublishedColonyFaith.Power:F2} (from sacrifice {PublishedColonyFaith.TotalSacrificeInflow:F2}, {PublishedColonyFaith.SacrificeCount} sacrifices). Backpack items {_heroBackpack?.ItemCount}.");
                System.Threading.Interlocked.Exchange(ref _faithProofHeroWound, FaithProofHeroWoundHp);
                _faithProofStep = 6;
                break;
            case 6:
                GD.Print($"[MainWorld] Faith proof: test wound of {FaithProofHeroWoundHp:F0} HP on the Hero torso. Hero health {_heroHealth.GetOverallHealthFraction():P0}, pain {_heroHealth.Pain:P0}, Mending urgency {FaithPowerEngine.MendingUrgency(in _heroHealth):P0}. The Hero prays (no /bless).");
                _faithProofBlessingsBefore = PublishedColonyFaith.BlessingCount;
                if (_hudCanvas != null) _hudCanvas.Visible = true;
                _commandChat.Visible = true;
                TriggerHeroPrayer();
                _faithProofWaitStartMs = now;
                _faithProofStep = 7;
                break;
            case 7:
                if (PublishedColonyFaith.BlessingCount == _faithProofBlessingsBefore && IsHeroPraying && now - _faithProofWaitStartMs < FaithProofTimeoutMs) break;
                GD.Print($"[MainWorld] Faith proof: ritual result: blessings {_faithProofBlessingsBefore} -> {PublishedColonyFaith.BlessingCount}, power {PublishedColonyFaith.Power:F2}, Hero health {_heroHealth.GetOverallHealthFraction():P0}, pain {_heroHealth.Pain:P0}, Hero still praying {IsHeroPraying}.");
                _faithProofStep = 8;
                break;
            case 8:
                SaveFaithProofScreenshot("3_ritual_mending_without_bless.png");
                _faithProofStep = 9;
                break;
            case 9:
                HandleChatCommand("/bless serenity"); // the debug path still works
                _faithProofStep = 10;
                break;
            case 10:
                SaveFaithProofScreenshot("2_blessing_banner.png");
                _faithProofStep = 11;
                break;
            case 11:
                GD.Print($"[MainWorld] Faith proof end: {FaithOverlayLine()} | in {PublishedColonyFaith.TotalInflow:F2}, out {PublishedColonyFaith.TotalOutflow:F2} (spent {PublishedColonyFaith.TotalSpent:F2}). Colonist mood {_colonistCurrentMood * 100f:F0}%.");
                _faithProofStep = done;
                SafeQuitAutomatedCapture("[MainWorld] Automated faith proof capture complete. Quitting.");
                break;
        }
    }

    /// <summary>Selects the torch (it is in the backpack) and offers it with /sacrifice (a right click on the altar only prays).</summary>
    private void TriggerFaithProofSacrificeAtAltar()
    {
        for (int i = 0; i < TactileHotbarHud.SlotCount && _tactileHotbarHud != null; i++)
        {
            if (_tactileHotbarHud.GetSlotItem(i).Key == "torch")
            {
                _tactileHotbarHud.SelectSlot(i);
                break;
            }
        }
        // A right click on the altar from the Hero eye (the player handler) must pray and keep the held torch.
        var eye = _heroKinematicBody.Position + new System.Numerics.Vector3(0.0f, CameraController.PlayerEyeHeight, 0.0f);
        var altarTop = new System.Numerics.Vector3(_faithAltarX + 0.5f, _faithAltarMaxY + 0.5f, _faithAltarZ + 0.5f);
        var toAltar = altarTop - eye;
        int itemsBefore = _heroBackpack?.ItemCount ?? -1;
        bool clicked = Chimera.Core.Voxels.VoxelRaycast.Cast(_voxelWorld, eye, System.Numerics.Vector3.Normalize(toAltar), toAltar.Length() + 1.0f, out var hit) && TryHandleFaithAltarInput(hit);
        GD.Print($"[MainWorld] Faith proof: right click on the altar (hit {clicked}) with {GetActiveHeldSimItemArchetype()}: Hero praying {IsHeroPraying}, backpack items {itemsBefore} -> {_heroBackpack?.ItemCount ?? -1}.");
        System.Threading.Interlocked.Exchange(ref _heroPrayerTicksLeft, 0); // end this prayer: the ritual step below must start from its own prayer
        // Eating in open air: the worker refuses when the backpack holds no Plump Helmet (the same request as the right click).
        _pendingHeroFoodRequests.Enqueue(new HeroFoodRequest(Chimera.Core.Macro.Items.SimItemArchetypeId.PlumpHelmetMushroom, 20.0f, "proof"));
        GD.Print($"[MainWorld] Faith proof: /sacrifice with {GetActiveHeldSimItemArchetype()}. Power before {PublishedColonyFaith.Power:F2}, backpack items {_heroBackpack?.ItemCount ?? -1}.");
        HandleChatCommand("/sacrifice");
    }

    /// <summary>Puts the camera above and beside the altar, on the side with the most free air, and looks at the altar.</summary>
    private void AimFaithProofView()
    {
        var altar = new Vector3(_faithAltarCenter.X, _faithAltarCenter.Y, _faithAltarCenter.Z);
        const int compassDirections = 8;
        Vector3 bestEye = altar + new Vector3(0.0f, FaithProofViewHeight, FaithProofViewDistance);
        int bestFree = -1;
        for (int d = 0; d < compassDirections; d++)
        {
            float angle = d * Mathf.Tau / compassDirections;
            var dir = new Vector3(Mathf.Sin(angle), 0.0f, Mathf.Cos(angle));
            Vector3 eye = altar + (dir * FaithProofViewDistance) + new Vector3(0.0f, FaithProofViewHeight, 0.0f);
            int free = 0;
            for (float s = 1.0f; s <= FaithProofViewDistance; s += 1.0f)
            {
                Vector3 p = altar.Lerp(eye, s / FaithProofViewDistance);
                if (!_voxelWorld.GetVoxel(Mathf.FloorToInt(p.X), Mathf.FloorToInt(p.Y), Mathf.FloorToInt(p.Z)).IsAir) break;
                free++;
            }
            if (free > bestFree)
            {
                bestFree = free;
                bestEye = eye;
            }
        }
        _cameraController.SetExplicitCameraView(bestEye, altar);
        GD.Print($"[MainWorld] Faith proof view: eye {bestEye}, altar {altar}, free air {bestFree} m.");
    }

    private void SaveFaithProofScreenshot(string fileName)
    {
        var img = GetViewport()?.GetTexture()?.GetImage();
        if (img == null || img.IsEmpty())
        {
            GD.PrintErr($"[MainWorld] Faith proof: no viewport image for {fileName}.");
            return;
        }

        string targetDir = ResolveProofOutputDirectory("52_faith_power");
        System.IO.Directory.CreateDirectory(targetDir);
        string targetFile = System.IO.Path.Combine(targetDir, fileName);
        Error result = img.SavePng(targetFile);
        GD.Print($"[MainWorld] Faith proof screenshot {targetFile}: {result}");
    }
}
