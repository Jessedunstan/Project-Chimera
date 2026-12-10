namespace Chimera.Presentation.Godot.World;

/// <summary>
/// The frame update (_Process): applies simulation results to the scene, updates the HUD and runs the proof captures.
/// </summary>
public partial class MainWorld
{
    public override void _Process(double delta)
    {
        UpdateStreamingCenter();
        UpdateWaypointBeacons(delta);
        ProcessDetonateSync();
        UpdateCavernAtmosphere();
        UpdateCloudAtmosphere(delta);
        UpdateSnapshotPresenters();
        UpdateSimBotRigs();
        UpdateSporeLight();
        UpdateCrabPresentation();
        long handoffStart = System.Diagnostics.Stopwatch.GetTimestamp();
        ProcessChunkMeshHandoff();
        _lastMeshHandoffMs = (System.Diagnostics.Stopwatch.GetTimestamp() - handoffStart) * 1000.0 / System.Diagnostics.Stopwatch.Frequency;
        UpdateTeleportStreamingWatch();
        UpdateRemeshWriterLog();
        UpdatePawnRendersAndSpeechBubbles();
        ProcessHeroInputIntent();
        ProcessMinecartRiding(delta);
        ProcessHeroFluidAndCaveInEvents();
        UpdateCutawayAndSlice();
        UpdateWeatherParticles();
        UpdateHazardLighting();
        ProcessDiluvianCrush(delta);
        UpdateHazardAlertBanner(delta);
        UpdateMusicContext();
        UpdateRumbleAudio();
        UpdateCrosshairAndArchitectMenu();

        UpdatePlacementPreview();
        if (_designationOverlayDirty)
        {
            _designationOverlayDirty = false;
            _designationOverlay?.Redraw();
        }
        ApplyPendingHeroLimbLoss();
        ApplyPendingHeroRespawn();
        ApplyHeroDeathPose();
        ApplyHeroFloraResults();
        UpdateBuildingMode();

        _heroHealth.CalculateCapacities(out float cons, out _, out float manip, out _, out _, out _, out _, out _);
        float workSpeed = GetHeroWorkSpeedMultiplier();
        var (activeName, activeStriker, condPct, pristineSharpness, massPct, pristineMass) = GetActiveStriker(workSpeed);

        UpdateInventoryTelemetry(activeName, activeStriker, condPct, pristineSharpness, massPct, cons, manip);
        UpdateMinimalHotbarLabel(activeName);
        UpdateDebugOverlay(activeName, activeStriker, condPct, pristineSharpness, massPct, pristineMass);
        UpdateLandmarkCompass();
        UpdateMiniMapVision();
        ProcessCavernEcologyFrame();
        ProcessEarlyProofCaptures();
        ProcessLateProofCaptures();
        ProcessAutoQuitCountdown();
    }
}
