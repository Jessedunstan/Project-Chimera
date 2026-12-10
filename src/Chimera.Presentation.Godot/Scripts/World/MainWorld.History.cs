using System;
using Chimera.Core.Macro.History;
using Chimera.Core.Macro.Settlements;
using Godot;

namespace Chimera.Presentation.Godot.World;

/// <summary>
/// Command Chat: /history prints the chronicle of the 2,000+ years before play from the era summaries of the generator.
/// </summary>
public partial class MainWorld
{
    private HistoricalRuinRegistry? _historicalRuins;

    /// <summary>
    /// Builds the voxel ruins of the fallen realms and attaches them to the voxel world, before the simulation worker starts.
    /// Chunk generation applies them to each chunk it makes (on the worker later), so a ruin survives streaming.
    /// The chunks that exist now (the first region) get them here.
    /// </summary>
    private void PlaceHistoricalRuins(int shelterX, int shelterZ, Vector3 spawnPos)
    {
        var watch = System.Diagnostics.Stopwatch.StartNew();
        var settings = HistoricalRuinSettings.Default;
        var terrain = new ChronicleTerrainQuery(_stratigraphy.GetSurfaceElevation, _stratigraphy.SeaLevelY);
        var sites = _chronicleGenerator.RuinSites;
        var civs = _chronicleGenerator.Civilizations;

        // Keep-out zones: the shelter, the Hero spawn, the elven grove settlement and every living capital (radius + the margin slider).
        Span<RuinKeepOutZone> zones = stackalloc RuinKeepOutZone[3 + civs.Length]; // buffer capacity: 3 fixed zones + one for each realm
        int zoneCount = 0;
        zones[zoneCount++] = new RuinKeepOutZone(shelterX, shelterZ, 0);
        zones[zoneCount++] = new RuinKeepOutZone((int)spawnPos.X, (int)spawnPos.Z, 0);
        if (_elvenSettlement != null) zones[zoneCount++] = new RuinKeepOutZone((int)_elvenHeartTalanPos.X, (int)_elvenHeartTalanPos.Z, GiantRedwoodLocator.CandidateCellSpacingVoxels);
        for (int i = 0; i < civs.Length; i++)
        {
            if (civs[i].IsActive != 0) zones[zoneCount++] = new RuinKeepOutZone(civs[i].CapitalX, civs[i].CapitalZ, 0);
        }

        _historicalRuins = new HistoricalRuinRegistry(Math.Min(settings.RuinsPerWorldCap, sites.Length), settings.MaxVoxels);
        int water = 0, bounds = 0, keepOut = 0, capped = 0, overlap = 0;
        for (int r = sites.Length - 1; r >= 0; r--) // the newest ruins first: they have the most to see
        {
            ref readonly var site = ref sites[r];
            var reason = HistoricalRuinPlan.CheckSite(site, terrain, zones[..zoneCount], settings, worldBound: 500); // project rule: +/-500 m
            var plan = reason == RuinSkipReason.None ? _historicalRuins.NextFreePlan() : null;
            if (reason == RuinSkipReason.None && plan == null) reason = RuinSkipReason.WorldCapReached;
            switch (reason)
            {
                case RuinSkipReason.UnderWater: water++; continue;
                case RuinSkipReason.OutsideWorldBounds: bounds++; continue;
                case RuinSkipReason.NearKeepOutZone: keepOut++; continue;
                case RuinSkipReason.WorldCapReached: capped++; continue;
            }

            // A war ruin is breached on the side toward the nearest other capital (the enemy).
            int bx = 0, bz = 0;
            long best = long.MaxValue;
            for (int i = 0; i < civs.Length - 1; i++) // the last realm is the Sky Nomads: their capital is in the sky and they fight no ground wars
            {
                if (civs[i].CivilizationId == site.LineageId) continue;
                long dx = civs[i].CapitalX - site.X, dz = civs[i].CapitalZ - site.Z;
                if ((dx * dx) + (dz * dz) < best) { best = (dx * dx) + (dz * dz); bx = (int)dx; bz = (int)dz; }
            }
            plan!.Build(site, _chronicleGenerator.SpanYears, _config.Seed, terrain, settings, bx, bz);
            // Not committed: the slot is built again for the next site.
            if (plan.WetColumns > 0) { water++; continue; } // a shore ruin: its walls and rubble would not go into the water
            if (_historicalRuins.OverlapsPlacedRuin(plan)) { overlap++; continue; } // its foundation would replace the other ruin's walls
            _historicalRuins.CommitPlan();
        }

        _historicalRuins.AttachTo(_voxelWorld);
        _historicalRuins.ApplyToExistingChunks(_voxelWorld);
        watch.Stop();
        if (Array.IndexOf(OS.GetCmdlineUserArgs(), "--capture-ruins-proof") >= 0 && _historicalRuins.Count > 0)
        {
            RunRuinProofCaptureAsync(shelterX, shelterZ);
        }
        GD.Print($"[Chimera.History] Placed {_historicalRuins.Count} voxel ruins of {sites.Length} ruin sites in {watch.Elapsed.TotalMilliseconds:F1} ms. Skipped: {water} under water, {bounds} outside the world bounds, {keepOut} near the shelter, spawn, grove or a living capital, {overlap} on a ruin already placed, {capped} over the cap.");
    }

    /// <summary>
    /// /history prints the span, the realms that rose and fell, and up to 8 era lines. /history &lt;realm name&gt; prints the eras of that realm's line.
    /// /history near prints the 3 ruin sites nearest to the Hero, with compass direction and distance.
    /// The /history wars, artifacts, necromancer and spire subcommands stay with the dialogue handler.
    /// The generator data is built one time in _Ready on the main thread and never changes after, so the main thread can read it.
    /// </summary>
    private bool TryHandleHistoryCommand(string verb, string[] parts)
    {
        if (verb != "/history") return false;
        if (parts.Length > 1 && IsDialogueHistorySubcommand(parts[1])) return false;

        bool near = parts.Length == 2 && parts[1].Equals("near", StringComparison.OrdinalIgnoreCase);
        var hero = _cameraController?.HeroPosition ?? global::Godot.Vector3.Zero;
        var lines = near
            ? ChronicleHistoryText.BuildNearestRuins(_chronicleGenerator, hero.X, hero.Z, isStanding: id => _historicalRuins?.HasPolity(id) ?? false)
            : parts.Length > 1
                ? ChronicleHistoryText.BuildCivilizationChronicle(_chronicleGenerator, string.Join(' ', parts, 1, parts.Length - 1))
                : ChronicleHistoryText.BuildWorldChronicle(_chronicleGenerator);

        for (int i = 0; i < lines.Count; i++)
        {
            _commandChat?.AddLogMessage(i == 0 ? $"[color=#00e676]📜 {lines[i]}[/color]" : $"  {lines[i]}");
        }
        if (parts.Length == 1)
        {
            _commandChat?.AddLogMessage("[color=#80d8ff]Type /history <realm name> for the eras of one realm line, or /history near for the nearest ruins.[/color]");
        }
        return true;
    }

    /// <summary>
    /// Proof capture (--capture-ruins-proof): teleports the Hero next to the placed ruin nearest the shelter, waits for the terrain,
    /// takes a picture of the ruin, logs how many plan voxels are really in the voxel world, and quits. Runs on the main thread.
    /// </summary>
    private async void RunRuinProofCaptureAsync(int shelterX, int shelterZ)
    {
        const double settleSeconds = 8.0; // wait for the first frames before the teleport
        const double streamSeconds = 30.0; // wait for the streamer to load the chunks around the ruin
        var ruins = _historicalRuins!;
        int best = 0;
        long bestDist = long.MaxValue;
        for (int i = 0; i < ruins.Count; i++)
        {
            long dx = ((ruins[i].MinX + ruins[i].MaxX) / 2) - shelterX, dz = ((ruins[i].MinZ + ruins[i].MaxZ) / 2) - shelterZ;
            if ((dx * dx) + (dz * dz) < bestDist) { bestDist = (dx * dx) + (dz * dz); best = i; }
        }
        var plan = ruins[best];
        int cx = (plan.MinX + plan.MaxX) / 2, cz = (plan.MinZ + plan.MaxZ) / 2;
        int ground = _stratigraphy.GetSurfaceElevation(cx, cz);

        await ToSignal(GetTree().CreateTimer(settleSeconds), SceneTreeTimer.SignalName.Timeout);
        if (_hudCanvas != null) _hudCanvas.Visible = false;
        _commandChat.Visible = false;
        if (_beaconManager != null) _beaconManager.BeaconsVisible = false;
        int stand = plan.HalfSize + 6; // stand outside the rubble ring
        TeleportHero(new Vector3(cx + stand, _stratigraphy.GetSurfaceElevation(cx + stand, cz + stand) + 1, cz + stand));
        await ToSignal(GetTree().CreateTimer(streamSeconds), SceneTreeTimer.SignalName.Timeout);

        int present = CountRuinVoxelsInWorld(plan);
        var eye = new Vector3(cx + stand, ground + plan.HalfSize + 8, cz + stand);
        _cameraController?.SetExplicitCameraView(eye, new Vector3(cx, ground + 1, cz));
        GD.Print($"[MainWorld] Ruin proof: polity {plan.PolityId} at ({cx}, {ground}, {cz}), half size {plan.HalfSize} m, wall {plan.StandingHeight} m, {plan.Voxels.Length} plan voxels, {present} in the voxel world, {plan.RubbleVoxels} rubble = {plan.RemovedWallVoxels} removed.");
        await ToSignal(GetTree().CreateTimer(2.0), SceneTreeTimer.SignalName.Timeout); // two seconds of drawn frames after the camera move

        var img = GetViewport()?.GetTexture()?.GetImage();
        if (img != null && !img.IsEmpty())
        {
            string dir = ResolveProofOutputDirectory("55_history_ruins");
            System.IO.Directory.CreateDirectory(dir);
            string file = System.IO.Path.Combine(dir, "ruin_nearest_shelter.png");
            GD.Print($"[MainWorld] Ruin proof screenshot {file}: {img.SavePng(file)}");
        }
        SafeQuitAutomatedCapture("[MainWorld] Automated ruin proof capture complete. Quitting.");
    }

    private int CountRuinVoxelsInWorld(HistoricalRuinPlan plan)
    {
        int present = 0;
        foreach (var v in plan.Voxels)
        {
            if (_voxelWorld.GetVoxel(v.X, v.Y, v.Z).Material == v.Material) present++;
        }
        return present;
    }

    private static bool IsDialogueHistorySubcommand(string word) =>
        word.Equals("wars", StringComparison.OrdinalIgnoreCase) ||
        word.Equals("artifacts", StringComparison.OrdinalIgnoreCase) ||
        word.Equals("necromancer", StringComparison.OrdinalIgnoreCase) ||
        word.Equals("spire", StringComparison.OrdinalIgnoreCase);
}
