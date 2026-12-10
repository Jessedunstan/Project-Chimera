using Godot;
using System;
using System.Threading;
using Chimera.Core.Macro.Materials;
using Chimera.Presentation.Godot.Camera;

namespace Chimera.Presentation.Godot.World;

/// <summary>
/// Proof capture for Voice-to-Sim: <c>--capture-voice-proof</c>. Sends 6 typed sentences through the real Command Chat path
/// (the same path as the Enter key), prints the game state before and after each sentence, and takes one picture
/// with the chat log visible.
/// </summary>
public partial class MainWorld
{
    private const int VoiceProofStableFrames = 180; // frames with a constant chunk count before the first sentence
    private const int VoiceProofSentenceFrames = 45; // drawn frames between two sentences (the worker applies queued changes)
    private const int VoiceProofShotFrames = 120;   // drawn frames after the last sentence (teleport chunk load) before the picture
    private const int VoiceProofMaxWaitFrames = 3600; // frames: start the sentences even if chunk streaming never stops
    private const int VoiceProofReportFrames = 600;   // frames between two wait reports in the log

    private const int VoiceProofHumanizerWaitFrames = 900; // frames: the longest wait for the Ollama answers (offline: about 0 s)

    // A line that starts with "#" is a proof step, not a sentence. "{name}" becomes the name of the colonist.
    private static readonly string[] VoiceProofSentences =
    {
        "how hurt am I",
        "equip the lantern",
        "give the stockpile 20 granite",
        "give me some rock",
        "build a dining hall",
        "tell the colonists to build a siphon aqueduct",
        "#hero-view",
        "dig granite",
        "ask the elves how they are",
        "how is the forgotten beast",
        "is my left ear severed",
        "hello {name}",
        "ask the colonist how they feel",
        "take me to the forge",
        "#shot 1_voice_chat_log.png",
        "#go-to-colonist",
        "hello",
        "#wait-humanizer",
        "#aim-at-colonist",
        "{name}, what do you need", // just before the picture (the bubble shows for a short time); the name works at any distance
        "#shot 2_colonist_speech_bubble.png"
    };

    private bool _autoCaptureVoiceProof;
    private int _voiceProofStep = -1;
    private int _voiceProofStableFrames;
    private int _voiceProofLastLoadedChunks = -1;
    private int _voiceProofNextDrawnFrame;
    private int _voiceProofWaitFrames;
    private int _voiceProofHumanizerWait;

    private void ProcessMainWorldVoiceProofCapture()
    {
        int done = VoiceProofSentences.Length + 3;
        if (_cameraController == null || _commandChat == null || _voiceProofStep >= done) return;
        try
        {
            RunVoiceProofStep(done);
        }
        catch (Exception ex)
        {
            // One failed step must not repeat on every frame: stop the proof and quit with the cause.
            GD.PushError($"[MainWorld] Voice proof step {_voiceProofStep} failed: {ex}");
            _voiceProofStep = done;
            SafeQuitAutomatedCapture("[MainWorld] Voice proof capture FAILED. Read the error above. Quitting.");
        }
    }

    private void RunVoiceProofStep(int done)
    {

        if (_voiceProofStep < 0)
        {
            if (_cameraController.Mode != CameraMode.HeroFirstPerson) _cameraController.Mode = CameraMode.HeroFirstPerson;
            _voiceProofStep = 0;
            return;
        }

        if (_voiceProofStep == 0)
        {
            if (++_voiceProofWaitFrames % VoiceProofReportFrames == 0)
            {
                GD.Print($"[MainWorld] Voice proof waits for the terrain: {_voiceProofWaitFrames} frames, {Engine.GetFramesDrawn()} drawn, {_loadedChunkCount} chunks loaded, {_pendingChunkLoadCount} pending, stable {_voiceProofStableFrames}.");
            }
            bool waitedTooLong = _voiceProofWaitFrames >= VoiceProofMaxWaitFrames;
            if (!waitedTooLong && (_pendingChunkLoadCount > 0 || _needsRemesh || _loadedChunkCount != _voiceProofLastLoadedChunks))
            {
                _voiceProofLastLoadedChunks = _loadedChunkCount;
                _voiceProofStableFrames = 0;
                return;
            }
            if (++_voiceProofStableFrames < VoiceProofStableFrames && !waitedTooLong) return;
            _voiceProofStep = 1;
            _voiceProofNextDrawnFrame = Engine.GetFramesDrawn();
        }

        if (Engine.GetFramesDrawn() < _voiceProofNextDrawnFrame) return;

        int index = _voiceProofStep - 1;
        if (index > 0 && index <= VoiceProofSentences.Length && !VoiceProofSentences[index - 1].StartsWith('#'))
        {
            PrintVoiceProofState($"after '{ExpandVoiceProofLine(VoiceProofSentences[index - 1])}'");
        }
        if (index >= VoiceProofSentences.Length)
        {
            _voiceProofStep = done;
            SafeQuitAutomatedCapture("[MainWorld] Automated voice proof capture complete. Quitting.");
            return;
        }

        string line = ExpandVoiceProofLine(VoiceProofSentences[index]);
        int waitFrames = VoiceProofSentenceFrames;
        if (!line.StartsWith('#'))
        {
            PrintVoiceProofState($"before '{line}'");
            _commandChat.ExecuteDirectly(line);
        }
        else if (line == "#hero-view")
        {
            // "build ..." selects a blueprint and shows the Commander view; go back to the Hero view for the next sentences.
            _architectMenu?.ClearSelection();
            _cameraController.Mode = CameraMode.HeroFirstPerson;
        }
        else if (line == "#go-to-colonist")
        {
            var c = _creatureAgents[TalkingColonistSlot].Position;
            TeleportHero(new Vector3(c.X, c.Y + 0.5f, c.Z));
            waitFrames = VoiceProofShotFrames;
        }
        else if (line == "#wait-humanizer")
        {
            if (Volatile.Read(ref _colonistHumanizerResults) < _colonistAnswersSent && ++_voiceProofHumanizerWait < VoiceProofHumanizerWaitFrames) return;
            GD.Print($"[MainWorld] Voice proof: {Volatile.Read(ref _colonistHumanizerResults)} of {_colonistAnswersSent} humanizer requests finished after {_voiceProofHumanizerWait} frames.");
        }
        else if (line == "#aim-at-colonist")
        {
            AimVoiceProofAtColonist();
            waitFrames = VoiceProofSentenceFrames;
        }
        else if (line.StartsWith("#shot "))
        {
            SaveVoiceProofScreenshot(line["#shot ".Length..]);
        }
        _voiceProofNextDrawnFrame = Engine.GetFramesDrawn() + waitFrames;
        _voiceProofStep++;
    }

    private string ExpandVoiceProofLine(string line) => line.Replace("{name}", ColonistName);

    /// <summary>A camera beside the colonist, on the side with the most free air, looking at their head.</summary>
    private void AimVoiceProofAtColonist()
    {
        var c = _creatureAgents[TalkingColonistSlot].Position;
        var head = new Vector3(c.X, c.Y + CameraController.PlayerEyeHeight, c.Z);
        float distance = CameraController.PlayerEyeHeight * CombatProofViewDistanceInEyeHeights;
        const int compassDirections = 8;
        Vector3 bestDir = Vector3.Back;
        float bestFree = -1.0f;
        for (int d = 0; d < compassDirections; d++)
        {
            float angle = d * Mathf.Tau / compassDirections;
            var dir = new Vector3(Mathf.Sin(angle), 0.0f, Mathf.Cos(angle));
            float free = 0.0f;
            while (free < distance)
            {
                Vector3 p = head + (dir * (free + 1.0f));
                if (_voxelWorld == null || !_voxelWorld.GetVoxel(Mathf.FloorToInt(p.X), Mathf.FloorToInt(p.Y), Mathf.FloorToInt(p.Z)).IsAir) break;
                free += 1.0f;
            }
            if (free > bestFree)
            {
                bestFree = free;
                bestDir = dir;
            }
        }
        _cameraController.HeroAvatar.Visible = true;
        _cameraController.SetExplicitCameraView(head + (bestDir * Mathf.Max(bestFree, 1.0f)), head);
        GD.Print($"[MainWorld] Voice proof view of colonist {_creatureAgents[TalkingColonistSlot].EntityId} at ({c.X:F1}, {c.Y:F1}, {c.Z:F1}), free air {bestFree:F0} m.");
    }

    private void PrintVoiceProofState(string when)
    {
        var hero = _cameraController.HeroPosition;
        GD.Print($"[MainWorld] Voice proof state {when}: hotbar [{_activeHotbarSlot}] {_tactileHotbarHud.ActiveItem.Name} | stockpile RockGranite {_constructionStockpile.GetUnits(MaterialId.RockGranite)} units | Hero at ({hero.X:F1}, {hero.Y:F1}, {hero.Z:F1}), {hero.DistanceTo(_shelterCenterPos):F1} m from the shelter centre, forge {(ResolveTestScenarioSpawn("forge") is { } forge ? hero.DistanceTo(forge).ToString("F1") : "?")} m | colonist {_creatureAgents[TalkingColonistSlot].Position.X:F0},{_creatureAgents[TalkingColonistSlot].Position.Z:F0} job {_colonistJobDriver?.CurrentJob} | blueprint selected {_architectMenu?.CurrentSelection.BlueprintId ?? "none"} | camera {_cameraController.Mode} | Hero health {_heroHealth.GetOverallHealthFraction():P0}");
    }

    private void SaveVoiceProofScreenshot(string fileName)
    {
        var img = GetViewport()?.GetTexture()?.GetImage();
        if (img == null || img.IsEmpty())
        {
            GD.PrintErr($"[MainWorld] Voice proof: no viewport image for {fileName}.");
            return;
        }

        string targetDir = ResolveProofOutputDirectory("51_voice_to_sim");
        System.IO.Directory.CreateDirectory(targetDir);
        string targetFile = System.IO.Path.Combine(targetDir, fileName);
        Error result = img.SavePng(targetFile);
        GD.Print($"[MainWorld] Voice proof screenshot {targetFile}: {result}");
    }
}
