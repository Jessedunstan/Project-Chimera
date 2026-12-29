using System;
using System.Collections.Concurrent;
using System.Globalization;
using Godot;
using Chimera.Core.Ecology;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Presentation;
using Chimera.Presentation.Godot.Voxel;
using CoreSporeLanternSnapshot = Chimera.Core.Ecology.BioluminescentSporeLanternSnapshotFrame;
using GColor = Godot.Color;
using GVector3 = Godot.Vector3;
using SVector3 = System.Numerics.Vector3;

namespace Chimera.Presentation.Godot.World;

/// <summary>
/// Presentation &amp; 60 Hz simulation bridge for <see cref="BioluminescentSporeLanternEngine"/>.
/// Consumes lock-free <see cref="DoubleBufferedSnapshot{T}"/> telemetry, renders a procedural
/// <see cref="VoxelToolMeshBuilder"/> stalk + CW-wound <see cref="ArrayMesh"/> bioluminescent fungal
/// bell cap (<see cref="BaseMaterial3D.CullModeEnum.Back"/>, zero BoxMesh/SphereMesh/CylinderMesh),
/// pooled throttled <see cref="OmniLight3D"/> emitters, swirling spore aerosol motes, and
/// <see cref="Label3D"/> Michaelis-Menten kinetics telemetry. Exposes <see cref="GetBioluminescentSporeLanternsDebugLine"/>
/// for <c>F3</c> and handles <c>/sporelantern [status|place|feed|pulse|inspect]</c>.
/// </summary>
public partial class MainWorld
{
    private const int MaxSporeLanternVisuals = BioluminescentSporeLanternEngine.MaxLanternNodes;
    private const int MaxSporeLanternOmniLights = 6;
    private const int MaxSporeLanternMotes = 32;
    private const int SporeLanternOmniThrottleFrames = 4;

    private enum SporeLanternCommandKind : byte
    {
        Place = 0,
        Feed = 1,
        Pulse = 2
    }

    private readonly record struct SporeLanternCommandRequest(
        SporeLanternCommandKind Kind,
        uint NodeId,
        SVector3 Position,
        float FloatValue,
        bool HasExplicitPosition);

    private readonly object _bioluminescentSporeLanternLock = new();
    private BioluminescentSporeLanternEngine? _bioluminescentSporeLanternEngine;
    private readonly BioluminescentSporeLanternSnapshotBuffer _bioluminescentSporeLanternFallbackSnapshot = new();
    private readonly ConcurrentQueue<SporeLanternCommandRequest> _pendingSporeLanternRequests = new();
    private bool _bioluminescentSporeLanternInitialized;
    private uint _inspectedSporeLanternId;

    private Node3D? _sporeLanternRoot;
    private ArrayMesh? _sporeLanternStalkMesh;
    private ArrayMesh? _sporeLanternCapMesh;
    private ArrayMesh? _sporeLanternMoteMesh;
    private StandardMaterial3D? _sporeLanternMoteMaterial;

    private readonly Node3D?[] _sporeLanternNodeRoots = new Node3D?[MaxSporeLanternVisuals];
    private readonly MeshInstance3D?[] _sporeLanternStalkMeshes = new MeshInstance3D?[MaxSporeLanternVisuals];
    private readonly MeshInstance3D?[] _sporeLanternCapMeshes = new MeshInstance3D?[MaxSporeLanternVisuals];
    private readonly StandardMaterial3D?[] _sporeLanternCapMaterials = new StandardMaterial3D?[MaxSporeLanternVisuals];
    private readonly Label3D?[] _sporeLanternLabels = new Label3D?[MaxSporeLanternVisuals];
    private readonly OmniLight3D?[] _sporeLanternOmniLights = new OmniLight3D?[MaxSporeLanternOmniLights];
    private readonly MeshInstance3D?[] _sporeLanternMotes = new MeshInstance3D?[MaxSporeLanternMotes];
    private Label3D? _sporeLanternSummaryLabel;

    private ulong _lastSporeLanternLabelBucket = ulong.MaxValue;
    private uint _lastSporeLanternInspectedRenderId = uint.MaxValue;
    private int _sporeLanternOmniFrameCounter;
    private int _lastSporeLanternLightNodeCount = -1;

    /// <summary>Latest lock-free double-buffered snapshot of the bioluminescent spore lantern colony.</summary>
    public BioluminescentSporeLanternSnapshotBuffer LatestBioluminescentSporeLanternSnapshot =>
        _bioluminescentSporeLanternEngine?.SnapshotBuffer.Current ?? _bioluminescentSporeLanternFallbackSnapshot;

    /// <summary>
    /// Initializes <see cref="BioluminescentSporeLanternEngine"/> with procedurally grounded lanterns
    /// near the shelter/cavern threshold and publishes the baseline snapshot.
    /// Hook for <c>MainWorld.Startup.cs</c>.
    /// </summary>
    public void InitBioluminescentSporeLanterns()
    {
        SVector3 anchor = ResolveSporeLanternAnchor(_shelterCenterPos.X + 5.5f, _shelterCenterPos.Z + 5.5f);

        lock (_bioluminescentSporeLanternLock)
        {
            _bioluminescentSporeLanternEngine ??= new BioluminescentSporeLanternEngine();
            _bioluminescentSporeLanternEngine.Reset();
            _bioluminescentSporeLanternEngine.AttachFluxBus(_causalFluxBus);

            ulong rng = _config.Seed ^ 0xA5A5F0F012345679UL;
            if (rng == 0) rng = 0x517CC1B727220A95UL;

            const int initialLanternCount = 4;
            for (int i = 0; i < initialLanternCount; i++)
            {
                rng ^= rng << 13;
                rng ^= rng >> 7;
                rng ^= rng << 17;

                float angle = (i / (float)initialLanternCount) * MathF.Tau + ((rng & 0xFF) / 255.0f) * 0.45f;
                float radius = 3.2f + (((rng >> 8) & 0xFF) / 255.0f) * 3.8f;
                float wx = anchor.X + MathF.Cos(angle) * radius;
                float wz = anchor.Z + MathF.Sin(angle) * radius;
                SVector3 grounded = ResolveSporeLanternAnchor(wx, wz);

                float luciferin = 1.8f + (((rng >> 16) & 0xFF) / 255.0f) * 2.2f;
                float moisture = 0.55f + (((rng >> 24) & 0xFF) / 255.0f) * 0.30f;
                uint id = _bioluminescentSporeLanternEngine.RegisterLantern(grounded, luciferin, moisture);
                if (i == 0 && id != 0u)
                {
                    _inspectedSporeLanternId = id;
                }
            }

            _bioluminescentSporeLanternEngine.Step(0UL, _voxelWorld, _fogOfWar, _causalFluxBus);
            _bioluminescentSporeLanternInitialized = true;
        }

        if (System.Environment.CurrentManagedThreadId == _mainThreadId)
        {
            EnsureSporeLanternVisuals();
        }
        else if (IsInsideTree())
        {
            Callable.From(EnsureSporeLanternVisuals).CallDeferred();
        }
    }

    /// <summary>
    /// 60 Hz simulation worker hook: drains queued commands, steps Michaelis-Menten luciferin-luciferase
    /// kinetics, oxygen gating, moisture &amp; causal flux coupling, spore dispersal, and Fog-of-War reveal,
    /// publishing the lock-free <see cref="DoubleBufferedSnapshot{T}"/>.
    /// Hook for <c>MainWorld.SimulationWorker.cs</c>.
    /// </summary>
    public void StepBioluminescentSporeLanterns(ulong microTick)
    {
        lock (_bioluminescentSporeLanternLock)
        {
            if (!_bioluminescentSporeLanternInitialized || _bioluminescentSporeLanternEngine == null)
            {
                InitBioluminescentSporeLanterns();
            }

            BioluminescentSporeLanternEngine engine = _bioluminescentSporeLanternEngine!;
            DrainSporeLanternRequestsLocked(engine, microTick);
            engine.Step(microTick, _voxelWorld, _fogOfWar, _causalFluxBus);
        }
    }

    /// <summary>
    /// Main-thread render hook: consumes <see cref="LatestBioluminescentSporeLanternSnapshot"/> lock-free,
    /// animates the sculpted <see cref="VoxelToolMeshBuilder"/> stalk + CW <see cref="ArrayMesh"/> fungal cap,
    /// updates throttled <see cref="OmniLight3D"/> emitters, swirls spore motes, and updates <see cref="Label3D"/>
    /// telemetry. Hook for <c>MainWorld.Process.cs</c>.
    /// </summary>
    public void RenderBioluminescentSporeLanterns()
    {
        BioluminescentSporeLanternSnapshotBuffer snap = LatestBioluminescentSporeLanternSnapshot;
        if (!snap.Initialized) return;

        EnsureSporeLanternVisuals();
        if (_sporeLanternRoot == null) return;

        bool visible = !_isPaused && snap.NodeCount > 0;
        _sporeLanternRoot.Visible = visible;
        if (!visible)
        {
            DisableSporeLanternOmniLights();
            return;
        }

        ulong labelBucket = snap.Summary.MicroTickIndex / 15UL;
        bool refreshLabels = _lastSporeLanternLabelBucket != labelBucket ||
                             _lastSporeLanternInspectedRenderId != _inspectedSporeLanternId;
        if (refreshLabels)
        {
            _lastSporeLanternLabelBucket = labelBucket;
            _lastSporeLanternInspectedRenderId = _inspectedSporeLanternId;
        }

        int nodeCount = Math.Min(snap.NodeCount, MaxSporeLanternVisuals);
        float timeSec = snap.Summary.MicroTickIndex * BioluminescentSporeLanternEngine.FixedDt;

        for (int i = 0; i < nodeCount; i++)
        {
            ref readonly BioluminescentSporeLanternNode node = ref snap.Nodes[i];
            Node3D? unitRoot = _sporeLanternNodeRoots[i];
            MeshInstance3D? capMesh = _sporeLanternCapMeshes[i];
            StandardMaterial3D? capMat = _sporeLanternCapMaterials[i];
            Label3D? label = _sporeLanternLabels[i];
            if (unitRoot == null || capMesh == null || capMat == null || label == null) continue;

            if (node.IsActive == 0)
            {
                unitRoot.Visible = false;
                continue;
            }

            unitRoot.Visible = true;
            unitRoot.Position = new GVector3(node.Position.X, node.Position.Y, node.Position.Z);

            float luxNorm = Math.Clamp(node.LuminanceLux / BioluminescentSporeLanternEngine.MaxLuminanceLux, 0.0f, 1.0f);
            float pulse = Math.Clamp(node.PulseBoost01, 0.0f, 1.5f);
            float breathe = 1.0f + 0.05f * MathF.Sin((timeSec * 2.4f) + (node.NodeId * 1.3f)) + 0.14f * pulse;

            capMesh.Scale = new GVector3(breathe, 0.94f + 0.16f * luxNorm + 0.10f * pulse, breathe);

            if (node.OxygenQuenched != 0)
            {
                capMat.AlbedoColor = new GColor(0.28f, 0.34f, 0.38f);
                capMat.Emission = new GColor(0.06f, 0.10f, 0.12f);
                capMat.EmissionEnergyMultiplier = 0.05f;
            }
            else
            {
                float r = 0.14f + 0.32f * pulse;
                float g = 0.78f + 0.18f * luxNorm;
                float b = 0.68f + 0.28f * (1.0f - pulse * 0.4f);
                capMat.AlbedoColor = new GColor(0.24f, 0.86f, 0.76f);
                capMat.Emission = new GColor(Math.Clamp(r, 0.0f, 1.0f), Math.Clamp(g, 0.0f, 1.0f), Math.Clamp(b, 0.0f, 1.0f));
                capMat.EmissionEnergyMultiplier = 0.20f + 2.65f * luxNorm + 1.10f * pulse;
            }

            label.Visible = true;
            if (refreshLabels)
            {
                bool isInspected = node.NodeId == _inspectedSporeLanternId;
                label.Modulate = node.OxygenQuenched != 0
                    ? new GColor(0.95f, 0.45f, 0.38f)
                    : (isInspected ? new GColor(1.0f, 0.92f, 0.40f) : new GColor(0.45f, 1.0f, 0.86f));
                label.Text = string.Format(
                    CultureInfo.InvariantCulture,
                    "{0}LANTERN #{1} | {2:F1} Lux ({3:F1}m)\nSpore-Nectar={4:F2} Rate={5:F3}/s | Breath-Air={6:P0}{7}",
                    isInspected ? "[INSPECT] " : string.Empty,
                    node.NodeId,
                    node.LuminanceLux,
                    node.EffectiveLightRadiusMeters,
                    node.LuciferinConcentrationMm,
                    node.ReactionRateMmPerSec,
                    node.OxygenFraction01,
                    node.OxygenQuenched != 0 ? " [AIR QUENCHED]" : string.Empty);
            }
        }

        for (int i = nodeCount; i < MaxSporeLanternVisuals; i++)
        {
            if (_sporeLanternNodeRoots[i] != null) _sporeLanternNodeRoots[i]!.Visible = false;
        }

        UpdateThrottledSporeLanternOmniLights(snap, nodeCount);
        RenderSporeLanternAerosolMotes(snap, nodeCount, timeSec);
        UpdateSporeLanternSummaryLabel(snap, refreshLabels);
    }

    /// <summary>
    /// Builds the single-line <c>F3</c> diagnostics overlay string.
    /// Hook for <c>MainWorld.Process.DebugOverlay.cs</c>.
    /// </summary>
    public string GetBioluminescentSporeLanternsDebugLine()
    {
        BioluminescentSporeLanternSnapshotBuffer snap = LatestBioluminescentSporeLanternSnapshot;
        if (!snap.Initialized)
        {
            return "Spore Lanterns: Offline";
        }

        CoreSporeLanternSnapshot s = snap.Summary;
        return string.Format(
            CultureInfo.InvariantCulture,
            "Spore Lanterns: Active={0}/{1} | Glow={2} | Quenched={3} | Lux={4:F1} (Peak {5:F1}) | Spore-Nectar={6:F2} Rate={7:F3}/s | Breath-Air={8:P0} Dew={9:P0} | Spores={10} | Fog={11} [/sporelantern]",
            s.ActiveLanternCount,
            BioluminescentSporeLanternEngine.MaxLanternNodes,
            s.GlowingLanternCount,
            s.OxygenQuenchedCount,
            s.TotalLuminanceLux,
            s.PeakLuminanceLux,
            s.MeanLuciferinMm,
            s.MeanReactionRateMmPerSec,
            s.MeanOxygenFraction01,
            s.MeanMoisture01,
            s.TotalSporesDispersedCount,
            s.FogCellsRevealed);
    }

    /// <summary>
    /// Handles <c>/sporelantern [status|place [x y z]|feed [nectar] [id]|pulse [intensity] [id]|inspect [id]]</c>
    /// Command Chat directives. Hook for <c>MainWorld.Commands.cs</c>.
    /// </summary>
    public bool HandleBioluminescentSporeLanternsCommand(string[] parts)
    {
        if (parts == null || parts.Length == 0) return false;
        string verb = parts[0].ToLowerInvariant();
        if (verb != "/sporelantern" && verb != "sporelantern" &&
            verb != "/sporelanterns" && verb != "sporelanterns")
        {
            return false;
        }

        string sub = parts.Length >= 2 ? parts[1].ToLowerInvariant() : "status";
        switch (sub)
        {
            case "place":
            case "plant":
            {
                SVector3 targetPos = default;
                bool hasCoords = false;
                if (parts.Length >= 5 &&
                    float.TryParse(parts[2], NumberStyles.Float, CultureInfo.InvariantCulture, out float px) &&
                    float.TryParse(parts[3], NumberStyles.Float, CultureInfo.InvariantCulture, out float py) &&
                    float.TryParse(parts[4], NumberStyles.Float, CultureInfo.InvariantCulture, out float pz) &&
                    float.IsFinite(px) && float.IsFinite(py) && float.IsFinite(pz))
                {
                    targetPos = new SVector3(px, py, pz);
                    hasCoords = true;
                }

                _pendingSporeLanternRequests.Enqueue(new SporeLanternCommandRequest(
                    SporeLanternCommandKind.Place,
                    0u,
                    targetPos,
                    BioluminescentSporeLanternEngine.DefaultLuciferinMm,
                    hasCoords));
                _commandChat?.AddLogMessage("[color=#64ffda]🍄 Spore Lantern:[/color] Queued bioluminescent fungal lantern placement.");
                TriggerAlertBanner("🍄 Spore Lantern Placed", 2.0f, new GColor(0.28f, 0.96f, 0.80f));
                return true;
            }

            case "feed":
            {
                float feedMm = 2.0f;
                uint nodeId = 0u;
                if (parts.Length >= 3 &&
                    float.TryParse(parts[2], NumberStyles.Float, CultureInfo.InvariantCulture, out float parsedMm) &&
                    float.IsFinite(parsedMm))
                {
                    feedMm = Math.Clamp(parsedMm, 0.1f, BioluminescentSporeLanternEngine.MaxLuciferinMm);
                }
                if (parts.Length >= 4 &&
                    uint.TryParse(parts[3], NumberStyles.Integer, CultureInfo.InvariantCulture, out uint parsedId))
                {
                    nodeId = parsedId;
                }

                _pendingSporeLanternRequests.Enqueue(new SporeLanternCommandRequest(
                    SporeLanternCommandKind.Feed,
                    nodeId,
                    default,
                    feedMm,
                    HasExplicitPosition: false));
                _commandChat?.AddLogMessage(string.Format(
                    CultureInfo.InvariantCulture,
                    "[color=#64ffda]🧪 Spore Lantern Feed:[/color] Queued +{0:F2} Glow-Sap nectar{1}.",
                    feedMm,
                    nodeId != 0u ? $" on Lantern #{nodeId}" : " across all active lanterns"));
                TriggerAlertBanner($"🧪 Glow-Sap Fed (+{feedMm:F1})", 2.0f, new GColor(0.30f, 0.95f, 0.72f));
                return true;
            }

            case "pulse":
            {
                float intensity = 1.0f;
                uint nodeId = 0u;
                if (parts.Length >= 3 &&
                    float.TryParse(parts[2], NumberStyles.Float, CultureInfo.InvariantCulture, out float parsedIntensity) &&
                    float.IsFinite(parsedIntensity))
                {
                    intensity = Math.Clamp(parsedIntensity, 0.1f, 2.0f);
                }
                if (parts.Length >= 4 &&
                    uint.TryParse(parts[3], NumberStyles.Integer, CultureInfo.InvariantCulture, out uint parsedId))
                {
                    nodeId = parsedId;
                }

                _pendingSporeLanternRequests.Enqueue(new SporeLanternCommandRequest(
                    SporeLanternCommandKind.Pulse,
                    nodeId,
                    default,
                    intensity,
                    HasExplicitPosition: false));
                _commandChat?.AddLogMessage(string.Format(
                    CultureInfo.InvariantCulture,
                    "[color=#40e0d0]✨ Spore Lantern Pulse:[/color] Queued bio-luminescent spore burst (intensity {0:F2}x{1}).",
                    intensity,
                    nodeId != 0u ? $", Lantern #{nodeId}" : " across colony"));
                TriggerAlertBanner("✨ Spore Lantern Pulse", 2.0f, new GColor(0.32f, 1.00f, 0.88f));
                return true;
            }

            case "inspect":
            {
                BioluminescentSporeLanternSnapshotBuffer snap = LatestBioluminescentSporeLanternSnapshot;
                if (!snap.Initialized || snap.NodeCount == 0)
                {
                    _commandChat?.AddLogMessage("[color=#b0bec5]🍄 Spore Lantern Inspect:[/color] No active lanterns in snapshot.");
                    return true;
                }

                uint requestedId = 0u;
                if (parts.Length >= 3 &&
                    uint.TryParse(parts[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out uint parsedId))
                {
                    requestedId = parsedId;
                }

                int chosenIdx = -1;
                if (requestedId != 0u)
                {
                    for (int i = 0; i < snap.NodeCount; i++)
                    {
                        if (snap.Nodes[i].NodeId == requestedId && snap.Nodes[i].IsActive != 0)
                        {
                            chosenIdx = i;
                            break;
                        }
                    }
                }
                else
                {
                    SVector3 heroPos = ResolveSporeHeroPosition();
                    float bestDistSq = float.MaxValue;
                    for (int i = 0; i < snap.NodeCount; i++)
                    {
                        if (snap.Nodes[i].IsActive == 0) continue;
                        float dSq = SVector3.DistanceSquared(snap.Nodes[i].Position, heroPos);
                        if (dSq < bestDistSq)
                        {
                            bestDistSq = dSq;
                            chosenIdx = i;
                        }
                    }
                }

                if (chosenIdx < 0)
                {
                    _commandChat?.AddLogMessage($"[color=#ffeb3b]🍄 Spore Lantern Inspect:[/color] Lantern #{requestedId} not found.");
                    return true;
                }

                ref readonly BioluminescentSporeLanternNode n = ref snap.Nodes[chosenIdx];
                _inspectedSporeLanternId = n.NodeId;
                _lastSporeLanternInspectedRenderId = uint.MaxValue;

                _commandChat?.AddLogMessage(string.Format(
                    CultureInfo.InvariantCulture,
                    "[color=#ffe082]🔬 Lantern #{0} @ ({1:F1},{2:F1},{3:F1}):[/color] " +
                    "Lux={4:F2} (R={5:F1}m) | Spore-Nectar={6:F2} (Half={7:F2}) | Rate={8:F3}/s | " +
                    "Breath-Air={9:P0}{10} | Dew={11:P0} | T={12:F1}K | Spores={13:F0}/m³ (Res={14:P0}) | Fog={15}",
                    n.NodeId, n.Position.X, n.Position.Y, n.Position.Z,
                    n.LuminanceLux, n.EffectiveLightRadiusMeters,
                    n.LuciferinConcentrationMm, BioluminescentSporeLanternEngine.DefaultKmMm, n.ReactionRateMmPerSec,
                    n.OxygenFraction01, n.OxygenQuenched != 0 ? " [QUENCHED]" : string.Empty,
                    n.Moisture01, n.TemperatureK,
                    n.SporeCloudDensityPerM3, n.SporeReservoir01,
                    n.FogCellsRevealedByNode));
                return true;
            }

            case "status":
            default:
            {
                BioluminescentSporeLanternSnapshotBuffer snap = LatestBioluminescentSporeLanternSnapshot;
                if (!snap.Initialized)
                {
                    _commandChat?.AddLogMessage("[color=#b0bec5]🍄 Spore Lanterns:[/color] Not yet initialized.");
                    return true;
                }

                CoreSporeLanternSnapshot s = snap.Summary;
                _commandChat?.AddLogMessage(string.Format(
                    CultureInfo.InvariantCulture,
                    "[color=#64ffda]🍄 Bioluminescent Spore Lanterns ({0}/{1} active, {2} glowing, {3} air-quenched):[/color] " +
                    "TotalLux={4:F1} (Peak {5:F1}) | Mean Spore-Nectar={6:F2} | Rate={7:F3}/s | Breath-Air={8:P0} | Dew={9:P0} | " +
                    "Aerosol={10:F0}/m³ | SporesDispersed={11} | FogRevealed={12}",
                    s.ActiveLanternCount,
                    BioluminescentSporeLanternEngine.MaxLanternNodes,
                    s.GlowingLanternCount,
                    s.OxygenQuenchedCount,
                    s.TotalLuminanceLux,
                    s.PeakLuminanceLux,
                    s.MeanLuciferinMm,
                    s.MeanReactionRateMmPerSec,
                    s.MeanOxygenFraction01,
                    s.MeanMoisture01,
                    s.MeanSporeCloudDensityPerM3,
                    s.TotalSporesDispersedCount,
                    s.FogCellsRevealed));
                return true;
            }
        }
    }

    private SVector3 ResolveSporeHeroPosition()
    {
        SVector3 pos;
        lock (_heroInputLock) { pos = _heroKinematicBody.Position; }
        if (pos.LengthSquared() < 1e-4f)
        {
            pos = new SVector3(_shelterCenterPos.X, _shelterCenterPos.Y, _shelterCenterPos.Z);
        }
        return pos;
    }

    private SVector3 ResolveSporeLanternAnchor(float targetX, float targetZ)
    {
        int wx = (int)MathF.Floor(targetX);
        int wz = (int)MathF.Floor(targetZ);
        float surfaceY = _stratigraphy != null ? _stratigraphy.GetSurfaceElevation(wx, wz) : _shelterCenterPos.Y;

        if (_voxelWorld != null)
        {
            int scanStartY = (int)MathF.Floor(surfaceY) + 4;
            int scanEndY = Math.Max(4, scanStartY - 24);
            for (int y = scanStartY; y >= scanEndY; y--)
            {
                if (_voxelWorld.GetVoxel(wx, y, wz).IsSolid &&
                    _voxelWorld.GetVoxel(wx, y + 1, wz).IsAir &&
                    _voxelWorld.GetVoxel(wx, y + 2, wz).IsAir)
                {
                    return new SVector3(wx + 0.5f, y + 1.0f, wz + 0.5f);
                }
            }
        }

        return new SVector3(wx + 0.5f, surfaceY + 1.0f, wz + 0.5f);
    }

    private void DrainSporeLanternRequestsLocked(BioluminescentSporeLanternEngine engine, ulong microTick)
    {
        while (_pendingSporeLanternRequests.TryDequeue(out SporeLanternCommandRequest req))
        {
            switch (req.Kind)
            {
                case SporeLanternCommandKind.Place:
                {
                    SVector3 placePos;
                    if (req.HasExplicitPosition)
                    {
                        placePos = req.Position;
                    }
                    else
                    {
                        SVector3 heroPos = ResolveSporeHeroPosition();
                        placePos = ResolveSporeLanternAnchor(heroPos.X + 2.0f, heroPos.Z + 2.0f);
                    }

                    uint id = engine.RegisterLantern(placePos, req.FloatValue, initialMoisture01: 0.72f);
                    if (id != 0u)
                    {
                        _inspectedSporeLanternId = id;
                    }
                    break;
                }

                case SporeLanternCommandKind.Feed:
                    if (req.NodeId != 0u)
                    {
                        engine.FeedLuciferin(req.NodeId, req.FloatValue);
                    }
                    else
                    {
                        engine.FeedAll(req.FloatValue);
                    }
                    break;

                case SporeLanternCommandKind.Pulse:
                    if (req.NodeId != 0u)
                    {
                        engine.TriggerPulse(req.NodeId, req.FloatValue, microTick, _causalFluxBus);
                    }
                    else
                    {
                        engine.TriggerPulseAll(req.FloatValue, microTick, _causalFluxBus);
                    }
                    break;
            }
        }
    }

    private void UpdateThrottledSporeLanternOmniLights(BioluminescentSporeLanternSnapshotBuffer snap, int nodeCount)
    {
        _sporeLanternOmniFrameCounter++;
        if ((_sporeLanternOmniFrameCounter % SporeLanternOmniThrottleFrames) != 0 &&
            _lastSporeLanternLightNodeCount == nodeCount)
        {
            return;
        }
        _lastSporeLanternLightNodeCount = nodeCount;

        // Select up to MaxSporeLanternOmniLights brightest non-quenched lanterns without heap allocations.
        Span<int> topIndices = stackalloc int[MaxSporeLanternOmniLights];
        Span<float> topLux = stackalloc float[MaxSporeLanternOmniLights];
        for (int k = 0; k < MaxSporeLanternOmniLights; k++)
        {
            topIndices[k] = -1;
            topLux[k] = 0.0f;
        }

        for (int i = 0; i < nodeCount; i++)
        {
            ref readonly BioluminescentSporeLanternNode node = ref snap.Nodes[i];
            if (node.IsActive == 0 || node.OxygenQuenched != 0 ||
                node.LuminanceLux < BioluminescentSporeLanternEngine.MinFogRevealLux)
            {
                continue;
            }

            float lux = node.LuminanceLux;
            int minSlot = 0;
            for (int k = 1; k < MaxSporeLanternOmniLights; k++)
            {
                if (topLux[k] < topLux[minSlot])
                {
                    minSlot = k;
                }
            }

            if (lux > topLux[minSlot])
            {
                topLux[minSlot] = lux;
                topIndices[minSlot] = i;
            }
        }

        for (int k = 0; k < MaxSporeLanternOmniLights; k++)
        {
            OmniLight3D? light = _sporeLanternOmniLights[k];
            if (light == null) continue;

            int idx = topIndices[k];
            if (idx < 0)
            {
                light.Visible = false;
                light.LightEnergy = 0.0f;
                continue;
            }

            ref readonly BioluminescentSporeLanternNode n = ref snap.Nodes[idx];
            float pulse = Math.Clamp(n.PulseBoost01, 0.0f, 1.5f);
            light.Visible = true;
            light.Position = new GVector3(n.Position.X, n.Position.Y + 0.65f, n.Position.Z);
            light.OmniRange = Math.Clamp(n.EffectiveLightRadiusMeters, 2.0f, BioluminescentSporeLanternEngine.MaxLightRadiusMeters);
            light.LightEnergy = Math.Clamp(0.45f + (n.LuminanceLux / 16.0f) + 0.75f * pulse, 0.25f, 4.5f);
            light.LightColor = new GColor(
                Math.Clamp(0.18f + 0.30f * pulse, 0.0f, 1.0f),
                0.88f,
                Math.Clamp(0.76f - 0.12f * pulse, 0.0f, 1.0f));
        }
    }

    private void DisableSporeLanternOmniLights()
    {
        for (int k = 0; k < MaxSporeLanternOmniLights; k++)
        {
            OmniLight3D? light = _sporeLanternOmniLights[k];
            if (light != null)
            {
                light.Visible = false;
                light.LightEnergy = 0.0f;
            }
        }
    }

    private void RenderSporeLanternAerosolMotes(BioluminescentSporeLanternSnapshotBuffer snap, int nodeCount, float timeSec)
    {
        int moteSlot = 0;
        for (int i = 0; i < nodeCount && moteSlot < MaxSporeLanternMotes; i++)
        {
            ref readonly BioluminescentSporeLanternNode node = ref snap.Nodes[i];
            if (node.IsActive == 0 || node.SporeCloudDensityPerM3 < 20.0f) continue;

            int motesForNode = node.SporeCloudDensityPerM3 >= 220.0f ? 3 : 2;
            for (int m = 0; m < motesForNode && moteSlot < MaxSporeLanternMotes; m++)
            {
                MeshInstance3D? mote = _sporeLanternMotes[moteSlot++];
                if (mote == null) continue;

                float phase = (timeSec * (1.15f + 0.25f * m)) + (node.NodeId * 1.7f) + (m * 2.1f);
                float orbitR = 0.28f + 0.32f * MathF.Abs(MathF.Sin(phase * 0.6f));
                float liftY = 0.72f + ((phase * 0.45f) % 1.35f);
                float scale = node.OxygenQuenched != 0 ? 0.45f : 0.70f + 0.40f * MathF.Sin(phase * 1.8f);

                mote.Visible = true;
                mote.Position = new GVector3(
                    node.Position.X + MathF.Cos(phase) * orbitR,
                    node.Position.Y + liftY,
                    node.Position.Z + MathF.Sin(phase) * orbitR);
                mote.Scale = new GVector3(scale, scale, scale);
            }
        }

        for (int s = moteSlot; s < MaxSporeLanternMotes; s++)
        {
            if (_sporeLanternMotes[s] != null) _sporeLanternMotes[s]!.Visible = false;
        }
    }

    private void UpdateSporeLanternSummaryLabel(BioluminescentSporeLanternSnapshotBuffer snap, bool refreshText)
    {
        if (_sporeLanternSummaryLabel == null) return;

        int anchorIdx = -1;
        for (int i = 0; i < snap.NodeCount; i++)
        {
            if (snap.Nodes[i].IsActive == 0) continue;
            if (anchorIdx < 0 || snap.Nodes[i].NodeId == _inspectedSporeLanternId)
            {
                anchorIdx = i;
                if (snap.Nodes[i].NodeId == _inspectedSporeLanternId) break;
            }
        }

        if (anchorIdx < 0)
        {
            _sporeLanternSummaryLabel.Visible = false;
            return;
        }

        ref readonly BioluminescentSporeLanternNode anchor = ref snap.Nodes[anchorIdx];
        _sporeLanternSummaryLabel.Visible = true;
        _sporeLanternSummaryLabel.Position = new GVector3(anchor.Position.X, anchor.Position.Y + 1.85f, anchor.Position.Z);

        if (refreshText)
        {
            CoreSporeLanternSnapshot s = snap.Summary;
            _sporeLanternSummaryLabel.Text = string.Format(
                CultureInfo.InvariantCulture,
                "SPORE LANTERNS | Active={0} Glow={1} Quenched={2} | Total={3:F1} Lux | Spores={4} | Fog={5}",
                s.ActiveLanternCount,
                s.GlowingLanternCount,
                s.OxygenQuenchedCount,
                s.TotalLuminanceLux,
                s.TotalSporesDispersedCount,
                s.FogCellsRevealed);
        }
    }

    private void EnsureSporeLanternVisuals()
    {
        if (_sporeLanternRoot != null && IsInstanceValid(_sporeLanternRoot)) return;
        if (!IsInsideTree()) return;

        _sporeLanternRoot = new Node3D { Name = "BioluminescentSporeLanternsRoot", Visible = false };
        AddChild(_sporeLanternRoot);

        _sporeLanternStalkMesh ??= BuildSculptedSporeLanternStalkMesh();
        _sporeLanternCapMesh ??= BuildProceduralSporeLanternCapMesh();
        _sporeLanternMoteMesh ??= BuildProceduralSporeMoteMesh();

        _sporeLanternMoteMaterial ??= new StandardMaterial3D
        {
            AlbedoColor = new GColor(0.40f, 1.00f, 0.86f),
            VertexColorUseAsAlbedo = true,
            EmissionEnabled = true,
            Emission = new GColor(0.32f, 0.96f, 0.80f),
            EmissionEnergyMultiplier = 1.80f,
            CullMode = BaseMaterial3D.CullModeEnum.Back,
            DepthDrawMode = BaseMaterial3D.DepthDrawModeEnum.OpaqueOnly
        };

        for (int i = 0; i < MaxSporeLanternVisuals; i++)
        {
            var unitRoot = new Node3D { Name = $"SporeLanternNode_{i}", Visible = false };

            var stalkMesh = new MeshInstance3D
            {
                Name = $"SporeLanternStalk_{i}",
                Mesh = _sporeLanternStalkMesh
            };

            var capMat = new StandardMaterial3D
            {
                AlbedoColor = new GColor(0.24f, 0.86f, 0.76f),
                VertexColorUseAsAlbedo = true,
                EmissionEnabled = true,
                Emission = new GColor(0.18f, 0.85f, 0.76f),
                EmissionEnergyMultiplier = 1.25f,
                Roughness = 0.35f,
                CullMode = BaseMaterial3D.CullModeEnum.Back,
                DepthDrawMode = BaseMaterial3D.DepthDrawModeEnum.OpaqueOnly
            };

            var capMesh = new MeshInstance3D
            {
                Name = $"SporeLanternCap_{i}",
                Mesh = _sporeLanternCapMesh,
                MaterialOverride = capMat
            };

            var label = new Label3D
            {
                Name = $"SporeLanternLabel_{i}",
                Billboard = BaseMaterial3D.BillboardModeEnum.Enabled,
                Position = new GVector3(0.0f, 1.32f, 0.0f),
                FontSize = 24,
                PixelSize = 0.0068f,
                OutlineSize = 6,
                NoDepthTest = false,
                Modulate = new GColor(0.45f, 1.0f, 0.86f)
            };

            unitRoot.AddChild(stalkMesh);
            unitRoot.AddChild(capMesh);
            unitRoot.AddChild(label);
            _sporeLanternRoot.AddChild(unitRoot);

            _sporeLanternNodeRoots[i] = unitRoot;
            _sporeLanternStalkMeshes[i] = stalkMesh;
            _sporeLanternCapMeshes[i] = capMesh;
            _sporeLanternCapMaterials[i] = capMat;
            _sporeLanternLabels[i] = label;
        }

        for (int k = 0; k < MaxSporeLanternOmniLights; k++)
        {
            var light = new OmniLight3D
            {
                Name = $"SporeLanternOmniLight_{k}",
                LightColor = new GColor(0.22f, 0.88f, 0.76f),
                LightEnergy = 0.0f,
                OmniRange = 6.0f,
                ShadowEnabled = false,
                Visible = false
            };
            _sporeLanternRoot.AddChild(light);
            _sporeLanternOmniLights[k] = light;
        }

        for (int m = 0; m < MaxSporeLanternMotes; m++)
        {
            var mote = new MeshInstance3D
            {
                Name = $"SporeAerosolMote_{m}",
                Mesh = _sporeLanternMoteMesh,
                MaterialOverride = _sporeLanternMoteMaterial,
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
                Visible = false
            };
            _sporeLanternRoot.AddChild(mote);
            _sporeLanternMotes[m] = mote;
        }

        _sporeLanternSummaryLabel = new Label3D
        {
            Name = "SporeLanternSummaryLabel",
            Billboard = BaseMaterial3D.BillboardModeEnum.Enabled,
            FontSize = 28,
            PixelSize = 0.0072f,
            OutlineSize = 8,
            NoDepthTest = true,
            Modulate = new GColor(0.35f, 1.00f, 0.88f),
            Visible = false
        };
        _sporeLanternRoot.AddChild(_sporeLanternSummaryLabel);
    }

    /// <summary>
    /// Builds a sculpted micro-voxel mycelial root mound and grooved fungal spore-lantern stalk via
    /// <see cref="VoxelToolMeshBuilder"/> (strict CW winding, <see cref="BaseMaterial3D.CullModeEnum.Back"/>).
    /// </summary>
    private static ArrayMesh BuildSculptedSporeLanternStalkMesh()
    {
        const uint humusRoot = 0xFF3A352E;
        const uint stalkBase = 0xFF5D7A6E;
        const uint stalkRing = 0xFF7FD4BE;
        const uint glandNode = 0xFF3CE8C2;

        var voxels = new ToolMicroVoxel[]
        {
            new(new SVector3(0.0f, 0.05f, 0.0f), new SVector3(0.46f, 0.10f, 0.46f), humusRoot, MaterialId.SoilHumus),
            new(new SVector3(0.0f, 0.18f, 0.0f), new SVector3(0.24f, 0.16f, 0.24f), stalkBase, MaterialId.FloraSporeCap),
            new(new SVector3(0.0f, 0.36f, 0.0f), new SVector3(0.16f, 0.22f, 0.16f), stalkBase, MaterialId.FloraSporeCap),
            new(new SVector3(0.0f, 0.52f, 0.0f), new SVector3(0.22f, 0.08f, 0.22f), stalkRing, MaterialId.FloraBioluminescentFungus),
            new(new SVector3(0.0f, 0.64f, 0.0f), new SVector3(0.13f, 0.18f, 0.13f), glandNode, MaterialId.FloraBioluminescentFungus),
            // Lateral root hyphae
            new(new SVector3( 0.20f, 0.06f,  0.14f), new SVector3(0.12f, 0.08f, 0.12f), stalkRing, MaterialId.FloraSporeCap),
            new(new SVector3(-0.20f, 0.06f, -0.14f), new SVector3(0.12f, 0.08f, 0.12f), stalkRing, MaterialId.FloraSporeCap),
            new(new SVector3(-0.14f, 0.06f,  0.20f), new SVector3(0.12f, 0.08f, 0.12f), stalkRing, MaterialId.FloraSporeCap)
        };

        return VoxelToolMeshBuilder.BuildMesh(voxels);
    }

    /// <summary>
    /// Procedurally constructs a CW-wound <see cref="ArrayMesh"/> bioluminescent fungal lantern bell cap
    /// with glowing underside spore lamellae and raised crown spire (<see cref="BaseMaterial3D.CullModeEnum.Back"/>).
    /// Zero BoxMesh/SphereMesh/CylinderMesh mockups.
    /// </summary>
    private static ArrayMesh BuildProceduralSporeLanternCapMesh()
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);

        const int sides = 8;
        const float collarY = 0.68f;
        const float rimY = 0.62f;
        const float shoulderY = 0.86f;
        const float apexY = 1.06f;

        const float collarRadius = 0.09f;
        const float rimRadius = 0.36f;
        const float shoulderRadius = 0.24f;

        GColor gillGlow = new(0.65f, 1.00f, 0.92f);
        GColor bellMid = new(0.28f, 0.90f, 0.80f);
        GColor bellRim = new(0.45f, 0.98f, 0.88f);
        GColor crownApex = new(0.88f, 1.00f, 0.96f);

        GVector3 apex = new(0.0f, apexY, 0.0f);

        for (int i = 0; i < sides; i++)
        {
            float a0 = i * (MathF.Tau / sides);
            float a1 = (i + 1) * (MathF.Tau / sides);
            float midA = (a0 + a1) * 0.5f;

            float c0 = MathF.Cos(a0), s0 = MathF.Sin(a0);
            float c1 = MathF.Cos(a1), s1 = MathF.Sin(a1);
            GVector3 radialOut = new GVector3(MathF.Cos(midA), 0.25f, MathF.Sin(midA)).Normalized();
            GVector3 crownNormal = new GVector3(MathF.Cos(midA), 0.85f, MathF.Sin(midA)).Normalized();
            GVector3 gillNormal = new GVector3(-MathF.Cos(midA) * 0.2f, -1.0f, -MathF.Sin(midA) * 0.2f).Normalized();

            GVector3 col0 = new(c0 * collarRadius, collarY, s0 * collarRadius);
            GVector3 col1 = new(c1 * collarRadius, collarY, s1 * collarRadius);
            GVector3 r0 = new(c0 * rimRadius, rimY, s0 * rimRadius);
            GVector3 r1 = new(c1 * rimRadius, rimY, s1 * rimRadius);
            GVector3 sh0 = new(c0 * shoulderRadius, shoulderY, s0 * shoulderRadius);
            GVector3 sh1 = new(c1 * shoulderRadius, shoulderY, s1 * shoulderRadius);

            // Outer bell skirt (rim -> shoulder)
            EmitSporeLanternTriCw(st, r0, sh0, sh1, radialOut, bellRim);
            EmitSporeLanternTriCw(st, r0, sh1, r1, radialOut, bellMid);

            // Upper crown spire (shoulder -> apex)
            EmitSporeLanternTriCw(st, sh0, apex, sh1, crownNormal, crownApex);

            // Underside glowing spore lamellae/gills (collar -> rim)
            EmitSporeLanternTriCw(st, col0, r1, r0, gillNormal, gillGlow);
            EmitSporeLanternTriCw(st, col0, col1, r1, gillNormal, gillGlow);
        }

        return st.Commit();
    }

    /// <summary>
    /// Builds a procedural CW-wound octahedron spore aerosol mote mesh (<see cref="BaseMaterial3D.CullModeEnum.Back"/>).
    /// </summary>
    private static ArrayMesh BuildProceduralSporeMoteMesh()
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);

        const float r = 0.045f;
        const float h = 0.065f;
        GVector3 top = new(0.0f, h, 0.0f);
        GVector3 bot = new(0.0f, -h, 0.0f);
        GVector3 p0 = new(r, 0.0f, 0.0f);
        GVector3 p1 = new(0.0f, 0.0f, r);
        GVector3 p2 = new(-r, 0.0f, 0.0f);
        GVector3 p3 = new(0.0f, 0.0f, -r);

        GColor topCol = new(0.85f, 1.00f, 0.94f);
        GColor botCol = new(0.35f, 0.92f, 0.80f);

        EmitSporeLanternTriCw(st, top, p0, p1, new GVector3(1.0f, 1.0f, 1.0f).Normalized(), topCol);
        EmitSporeLanternTriCw(st, top, p1, p2, new GVector3(-1.0f, 1.0f, 1.0f).Normalized(), topCol);
        EmitSporeLanternTriCw(st, top, p2, p3, new GVector3(-1.0f, 1.0f, -1.0f).Normalized(), topCol);
        EmitSporeLanternTriCw(st, top, p3, p0, new GVector3(1.0f, 1.0f, -1.0f).Normalized(), topCol);

        EmitSporeLanternTriCw(st, bot, p1, p0, new GVector3(1.0f, -1.0f, 1.0f).Normalized(), botCol);
        EmitSporeLanternTriCw(st, bot, p2, p1, new GVector3(-1.0f, -1.0f, 1.0f).Normalized(), botCol);
        EmitSporeLanternTriCw(st, bot, p3, p2, new GVector3(-1.0f, -1.0f, -1.0f).Normalized(), botCol);
        EmitSporeLanternTriCw(st, bot, p0, p3, new GVector3(1.0f, -1.0f, -1.0f).Normalized(), botCol);

        return st.Commit();
    }

    private static void EmitSporeLanternTriCw(
        SurfaceTool st,
        GVector3 a,
        GVector3 b,
        GVector3 c,
        GVector3 outwardNormal,
        GColor col)
    {
        // Strict Godot 4 Clockwise (CW) front-facing winding: (b - a) x (c - a) points opposite outwardNormal
        GVector3 cross = (b - a).Cross(c - a);
        if (cross.Dot(outwardNormal) > 0.0f)
        {
            (b, c) = (c, b);
        }

        st.SetColor(col); st.SetNormal(outwardNormal); st.AddVertex(a);
        st.SetColor(col); st.SetNormal(outwardNormal); st.AddVertex(b);
        st.SetColor(col); st.SetNormal(outwardNormal); st.AddVertex(c);
    }
}
