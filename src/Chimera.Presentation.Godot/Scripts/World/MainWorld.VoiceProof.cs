using Godot;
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

    private static readonly string[] VoiceProofSentences =
    {
        "how hurt am I",
        "equip the lantern",
        "give the stockpile 20 granite",
        "give me some rock",
        "what are the colonists doing",
        "take me to the forge"
    };

    private bool _autoCaptureVoiceProof;
    private int _voiceProofStep = -1;
    private int _voiceProofStableFrames;
    private int _voiceProofLastLoadedChunks = -1;
    private int _voiceProofNextDrawnFrame;
    private int _voiceProofWaitFrames;

    private void ProcessMainWorldVoiceProofCapture()
    {
        int done = VoiceProofSentences.Length + 3;
        if (_cameraController == null || _commandChat == null || _voiceProofStep >= done) return;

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

        int sentence = _voiceProofStep - 1;
        if (sentence > 0 && sentence <= VoiceProofSentences.Length) PrintVoiceProofState($"after '{VoiceProofSentences[sentence - 1]}'");

        if (sentence < VoiceProofSentences.Length)
        {
            PrintVoiceProofState($"before '{VoiceProofSentences[sentence]}'");
            _commandChat.ExecuteDirectly(VoiceProofSentences[sentence]);
            _voiceProofNextDrawnFrame = Engine.GetFramesDrawn() + (sentence == VoiceProofSentences.Length - 1 ? VoiceProofShotFrames : VoiceProofSentenceFrames);
            _voiceProofStep++;
            return;
        }

        if (sentence == VoiceProofSentences.Length)
        {
            _voiceProofStep++;
            return;
        }

        SaveVoiceProofScreenshot("1_voice_chat_log.png");
        _voiceProofStep = done;
        SafeQuitAutomatedCapture("[MainWorld] Automated voice proof capture complete. Quitting.");
    }

    private void PrintVoiceProofState(string when)
    {
        var hero = _cameraController.HeroPosition;
        GD.Print($"[MainWorld] Voice proof state {when}: hotbar [{_activeHotbarSlot}] {_tactileHotbarHud.ActiveItem.Name} | stockpile RockGranite {_constructionStockpile.GetUnits(MaterialId.RockGranite)} units | Hero at ({hero.X:F1}, {hero.Y:F1}, {hero.Z:F1}), {hero.DistanceTo(_shelterCenterPos):F1} m from the shelter centre, forge {(ResolveTestScenarioSpawn("forge") is { } forge ? hero.DistanceTo(forge).ToString("F1") : "?")} m | Hero health {_heroHealth.GetOverallHealthFraction():P0}");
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
