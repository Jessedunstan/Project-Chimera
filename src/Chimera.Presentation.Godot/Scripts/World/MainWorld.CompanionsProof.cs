using System.Threading;
using Godot;
using Chimera.Core.Micro.Society;
using Chimera.Presentation.Godot.Camera;

namespace Chimera.Presentation.Godot.World;

/// <summary>
/// Proof capture for the pledged companions: <c>--capture-companions-proof</c>. At the colony stockpile: /companions and
/// a talk by name; then the proof lowers the rest need of companion 0 and gives it one resting place near the stockpile
/// (a proof place: no building is finished at the start). The companion walks there on a pathfinder path and sleeps.
/// Pictures: the labels over the crew, the walk, the companion at its place. Each shot logs state, position and needs,
/// and checks: each label is shown, no companion is inside a solid voxel or below the terrain. The last line is
/// "Companions proof RESULT: PASS" or "RESULT: FAIL (...)".
/// </summary>
public partial class MainWorld
{
    private const int CompanionsProofStableFrames = 240;    // frames with a constant chunk count before the proof starts
    private const int CompanionsProofSettleFrames = 45;     // drawn frames between two steps
    private const ulong CompanionsProofTimeoutMs = 240000;  // real time for the crew muster or for the walk
    private const float CompanionsProofLowRest = 0.05f;     // the rest need that sends companion 0 to its place
    private const int CompanionsProofBedOffset = 6;         // voxels from the stockpile to the proof resting place
    private const float CompanionsProofViewDistance = 7.0f; // camera distance, m
    private const float CompanionsProofViewHeight = 4.0f;   // camera height, m

    private bool _autoCaptureCompanionsProof;
    private int _companionsProofStep = -1;
    private int _companionsProofStableFrames;
    private int _companionsProofLastLoadedChunks = -1;
    private int _companionsProofNextDrawnFrame;
    private ulong _companionsProofWaitStartMs;
    private int _companionsProofSendToBed;  // main thread -> simulation worker (Interlocked)
    private int _companionsProofFailures;

    /// <summary>Simulation worker: proof set-up only. Adds the proof resting place and lowers the rest need of companion 0.</summary>
    private void ServiceCompanionsProof(PledgedCompanionRoster roster)
    {
        if (Interlocked.Exchange(ref _companionsProofSendToBed, 0) == 0) return;
        var stock = _constructionStockpile.Position;
        for (int dx = CompanionsProofBedOffset; dx <= CompanionsProofBedOffset + 6; dx++)
        {
            int x = (int)Mathf.Floor(stock.X) + dx, z = (int)Mathf.Floor(stock.Z);
            int y = _stratigraphy.GetSurfaceElevation(x, z) + 1;
            int building = _companionPlaces.AddBuilding("Proof sleeping place");
            int place = _companionPlaces.AddPlace(CompanionPlaceKind.Rest, new System.Numerics.Vector3(x + 0.5f, y, z + 0.5f), building);
            if (place < 0 || !_companionPlaces.IsUsable(_voxelWorld, place)) continue;
            roster.GetNeeds(0).RestEnergy = CompanionsProofLowRest;
            GD.Print($"[MainWorld] Companions proof: resting place {place} at ({x + 0.5f}, {y}, {z + 0.5f}), {dx} m from the stockpile; {roster.GetName(0)} rest -> {CompanionsProofLowRest:F2}.");
            return;
        }
        GD.PrintErr("[MainWorld] Companions proof: no usable resting place near the stockpile.");
    }

    private void ProcessMainWorldCompanionsProofCapture()
    {
        const int done = 9;
        if (_cameraController == null || _companionsProofStep >= done) return;

        if (_companionsProofStep < 0)
        {
            if (_hudCanvas != null) _hudCanvas.Visible = false;
            if (_beaconManager != null) _beaconManager.BeaconsVisible = false;
            if (_heroArm != null) _heroArm.Visible = false;
            if (_cameraController.Mode != CameraMode.HeroFirstPerson) _cameraController.Mode = CameraMode.HeroFirstPerson;
            _companionsProofStep = 0;
            return;
        }

        if (_companionsProofStep == 0)
        {
            if (_companionsProofWaitStartMs == 0) _companionsProofWaitStartMs = Time.GetTicksMsec();
            bool timedOut = Time.GetTicksMsec() - _companionsProofWaitStartMs > CompanionsProofTimeoutMs;
            if (!timedOut && (_pendingChunkLoadCount > 0 || _needsRemesh || _loadedChunkCount != _companionsProofLastLoadedChunks || !_builderCrewReady || !_companionStatus[0].TryRead(out _)))
            {
                _companionsProofLastLoadedChunks = _loadedChunkCount;
                _companionsProofStableFrames = 0;
                return;
            }
            if (!timedOut && ++_companionsProofStableFrames < CompanionsProofStableFrames) return;
            if (!_builderCrewReady || !_companionStatus[0].TryRead(out _))
            {
                FinishCompanionsProof("the crew did not muster in time");
                return;
            }
        }
        if (Engine.GetFramesDrawn() < _companionsProofNextDrawnFrame) return;
        _companionsProofNextDrawnFrame = Engine.GetFramesDrawn() + CompanionsProofSettleFrames;
        ulong now = Time.GetTicksMsec();
        var roster = _companionRoster!;

        switch (_companionsProofStep)
        {
            case 0:
            {
                var stock = _constructionStockpile.Position;
                int hx = (int)Mathf.Floor(stock.X) - 3, hz = (int)Mathf.Floor(stock.Z) - 3;
                TeleportHero(new Vector3(hx + 0.5f, _stratigraphy.GetSurfaceElevation(hx, hz) + 1.0f, hz + 0.5f));
                HandleChatCommand("/companions");
                HandleChatCommand($"{roster.GetName(1)}, how are you?");
                _companionsProofStep = 1;
                break;
            }
            case 1:
                AimCompanionsProofView(_constructionStockpile.Position);
                _companionsProofStep = 2;
                break;
            case 2:
                CheckAndShootCompanions("1_labels_at_stockpile.png");
                Interlocked.Exchange(ref _companionsProofSendToBed, 1);
                _companionsProofWaitStartMs = now;
                _companionsProofStep = 3;
                break;
            case 3:
                if (!_companionStatus[0].TryRead(out var walking) || walking.Activity != CompanionActivity.WalkingToRest)
                {
                    if (walking.Activity == CompanionActivity.Resting) { _companionsProofStep = 5; break; }
                    if (now - _companionsProofWaitStartMs < CompanionsProofTimeoutMs) break;
                    FinishCompanionsProof($"companion 0 did not start to walk (activity {walking.Activity})");
                    return;
                }
                AimCompanionsProofView(walking.Position);
                _companionsProofStep = 4;
                break;
            case 4:
                CheckAndShootCompanions("2_companion_walks_to_bed.png");
                _companionsProofStep = 5;
                break;
            case 5:
                if (!_companionStatus[0].TryRead(out var resting) || resting.Activity != CompanionActivity.Resting)
                {
                    if (now - _companionsProofWaitStartMs < CompanionsProofTimeoutMs) break;
                    FinishCompanionsProof($"companion 0 did not reach its place (activity {resting.Activity}, at {resting.Position})");
                    return;
                }
                AimCompanionsProofView(resting.Position);
                _companionsProofStep = 6;
                break;
            case 6:
                CheckAndShootCompanions("3_companion_rests_at_its_place.png");
                HandleChatCommand("/companions");
                _companionsProofStep = 7;
                break;
            case 7:
                FinishCompanionsProof(null);
                return;
        }
    }

    private void FinishCompanionsProof(string? failure)
    {
        if (failure != null) _companionsProofFailures++;
        string result = _companionsProofFailures == 0 ? "PASS" : $"FAIL ({_companionsProofFailures} failed checks{(failure != null ? $"; last: {failure}" : "")})";
        GD.Print($"[MainWorld] Companions proof RESULT: {result}");
        _companionsProofStep = 9;
        SafeQuitAutomatedCapture($"[MainWorld] Automated companions proof capture finished: {result}. Quitting.");
    }

    /// <summary>Logs each companion and checks the labels and the positions, then saves the picture.</summary>
    private void CheckAndShootCompanions(string fileName)
    {
        int count = _companionRoster?.Count ?? 0;
        for (int i = 0; i < count; i++)
        {
            if (!_companionStatus[i].TryRead(out var s)) { CompanionsProofFail($"no published state for companion {i}"); continue; }
            var p = s.Position;
            int x = Mathf.FloorToInt(p.X), y = Mathf.FloorToInt(p.Y + 0.5f), z = Mathf.FloorToInt(p.Z);
            bool inSolid = _voxelWorld.GetVoxel(x, y, z).IsSolid;
            int surface = _stratigraphy.GetSurfaceElevation(x, z);
            bool label = _companionLabels != null && i < _companionLabels.Length && _companionLabels[i].Visible && _companionLabels[i].Text.Length > 0;
            GD.Print($"[MainWorld] Companions proof {fileName}: {s.Name} {s.Oath} {s.Activity} at ({p.X:F1}, {p.Y:F1}, {p.Z:F1}) surface {surface}, rest {s.Rest:F2}, food {s.Food:F2}, home {s.Home}, label '{(label ? _companionLabels![i].Text.Replace('\n', '|') : "MISSING")}', in solid {inSolid}.");
            if (!label) CompanionsProofFail($"label of {s.Name} missing");
            if (inSolid) CompanionsProofFail($"{s.Name} is inside a solid voxel");
            if (p.Y < surface - 0.5f) CompanionsProofFail($"{s.Name} is below the terrain ({p.Y:F1} < {surface})");
        }
        var img = GetViewport()?.GetTexture()?.GetImage();
        if (img == null || img.IsEmpty()) { CompanionsProofFail($"no viewport image for {fileName}"); return; }
        string dir = ResolveProofOutputDirectory("55_pledged_companions");
        System.IO.Directory.CreateDirectory(dir);
        string file = System.IO.Path.Combine(dir, fileName);
        GD.Print($"[MainWorld] Companions proof screenshot {file}: {img.SavePng(file)}");
    }

    private void CompanionsProofFail(string reason)
    {
        _companionsProofFailures++;
        GD.PrintErr($"[MainWorld] Companions proof check FAILED: {reason}");
    }

    /// <summary>Puts the camera above and beside the target, on the side with the most free air.</summary>
    private void AimCompanionsProofView(System.Numerics.Vector3 target)
    {
        var t = new Vector3(target.X, target.Y + 1.0f, target.Z);
        const int compassDirections = 8;
        Vector3 bestEye = t + new Vector3(0.0f, CompanionsProofViewHeight, CompanionsProofViewDistance);
        int bestFree = -1;
        for (int d = 0; d < compassDirections; d++)
        {
            float angle = d * Mathf.Tau / compassDirections;
            Vector3 eye = t + new Vector3(Mathf.Sin(angle), 0.0f, Mathf.Cos(angle)) * CompanionsProofViewDistance + new Vector3(0.0f, CompanionsProofViewHeight, 0.0f);
            int free = 0;
            for (float s = 1.0f; s <= CompanionsProofViewDistance; s += 1.0f)
            {
                Vector3 p = t.Lerp(eye, s / CompanionsProofViewDistance);
                if (!_voxelWorld.GetVoxel(Mathf.FloorToInt(p.X), Mathf.FloorToInt(p.Y), Mathf.FloorToInt(p.Z)).IsAir) break;
                free++;
            }
            if (free > bestFree) { bestFree = free; bestEye = eye; }
        }
        _cameraController.SetExplicitCameraView(bestEye, t);
        GD.Print($"[MainWorld] Companions proof view: eye {bestEye}, target {t}, free air {bestFree} m.");
    }
}
