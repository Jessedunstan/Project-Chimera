using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Chimera.Core.Macro.Diplomacy;
using Chimera.Core.Macro.Geology;
using Chimera.Core.Macro.History;
using Chimera.Core.Voxels;
using Godot;

namespace Chimera.Presentation.Godot.UI;

/// <summary>
/// Tactical In-Game Radar Mini-Map HUD Overlay for Project Chimera.
/// Follows Law I (Zero Godot dependencies in Core; presentation consumes via pure C# MiniMapElevationSampler),
/// Law VIII (Standard Keybindings: [M] toggles MiniMap, [N] cycles zoom, [B] toggles Diplomacy/Borders), and
/// Law X (Pixel-Theory aesthetic: circular radar bezel, cardinal points, heading chevron, elevation badge).
/// Multi-Benefit Synergy: Tracks surface biomes, subterranean 3-tier cavern sonar, Fog-of-War discovery state,
/// and civilizational territorial skirmishes / diplomacy radar.
/// </summary>
public partial class MiniMapHudNode2D : Control
{
    public const int Resolution = 64;

    private readonly int[] _zoomRadii = new[] { 32, 64, 128 };
    private int _zoomIndex = 1; // Default 64m radius
    private readonly Vector2[] _arrowPolygon = new Vector2[4];
    private readonly Vector2[] _panelPolygon = new Vector2[4];

    // Diplomacy Radar & Territorial Skirmishes (0-allocation steady state)
    private readonly List<DiplomacyRadarBeacon> _beacons = new(16);
    private readonly RadarProjectedBlip[] _projectedBlips = new RadarProjectedBlip[DiplomacyRadarProjector.MaxProjectedBlips];
    private readonly DiplomacyRadarBeacon[] _beaconBuffer = new DiplomacyRadarBeacon[DiplomacyRadarProjector.MaxProjectedBlips];
    private int _projectedBlipCount;
    private readonly HistoricalCivilizationRecord[] _civilizations = new HistoricalCivilizationRecord[4];
    private int _civCount;
    private bool _hasDiplomacyData;
    private byte _dominantCivId;
    private float _borderFriction;
    private string _territoryName = "Wilderness Frontier";

    public bool IsDiplomacyOverlayEnabled { get; set; } = true;
    public bool IsColonyVisionOverlayEnabled { get; set; } = true;

    // Colony Exploration Bitmask & Unit Vision Circles (0-allocation steady state)
    private ColonyExplorationBitmask? _colonyExploration;
    private int _lastDiscoveredColumnCount = -1;
    private readonly UnitVisionCircle[] _visionCircles = new UnitVisionCircle[16];
    private int _visionCircleCount;

    private GeologicalStratigraphyGenerator? _stratigraphy;
    private DfCavernStratigraphyGenerator? _cavernGen;
    private SubterraneanFogOfWarEngine? _fogOfWar;
    private byte[] _radarBytes = null!;
    private Image _radarImage = null!;
    private ImageTexture _radarTexture = null!;

    private Vector3 _lastSamplePos = new(float.MaxValue, float.MaxValue, float.MaxValue);
    private int _lastDiscoveredChunkCount = -1;
    private float _cameraYawRad = 0f;
    private int _playerWorldX = 0;
    private int _playerWorldY = 0;
    private int _playerWorldZ = 0;
    private bool _isSubterraneanMode = false;
    private float _exploredPercentage = 100.0f;

    // Orb Familiar Tunnel Map & Return-Path Wayfinding overlay (0-alloc steady state)
    private readonly Vector2[] _returnRouteScreenPoints = new Vector2[128];
    private readonly System.Numerics.Vector3[] _returnRouteWorldWaypoints = new System.Numerics.Vector3[128];
    private int _returnRouteCount;
    private bool _forceTunnelMapMode;

    public bool IsMiniMapVisible { get; set; } = true;
    public bool EnforceFogOfWar { get; set; } = true;
    public int RadiusMeters => _zoomRadii[_zoomIndex];

    public override void _Ready()
    {
        // Anchor to top-right corner
        AnchorLeft = 1.0f;
        AnchorRight = 1.0f;
        AnchorTop = 0.0f;
        AnchorBottom = 0.0f;

        OffsetLeft = -176.0f;
        OffsetRight = -16.0f;
        OffsetTop = 16.0f;
        OffsetBottom = 224.0f;

        CustomMinimumSize = new Vector2(160.0f, 208.0f);
        MouseFilter = MouseFilterEnum.Ignore;

        _radarBytes = new byte[Resolution * Resolution * 4];
        _radarImage = Image.CreateFromData(Resolution, Resolution, false, Image.Format.Rgba8, _radarBytes);
        _radarTexture = ImageTexture.CreateFromImage(_radarImage);
    }

    /// <summary>
    /// Configures diplomacy beacons from the procedural historical chronicle generator and historical ledger.
    /// </summary>
    public void ConfigureDiplomacyRadar(
        ReadOnlySpan<HistoricalCivilizationRecord> civs,
        ReadOnlySpan<NecromancerSpireRecord> spires,
        HistoricalLedger? ledger = null,
        ReadOnlySpan<HistoricalRuinSite> ruins = default)
    {
        // Living realms define the territory; a realm in ruins is drawn as a ruin marker, not as a capital.
        _civCount = 0;
        for (int i = 0; i < civs.Length && _civCount < _civilizations.Length; i++)
        {
            if (civs[i].IsActive != 0) _civilizations[_civCount++] = civs[i];
        }

        int count = DiplomacyRadarProjector.BuildHistoryBeacons(civs, spires, ruins, ledger, battleLimit: 16, _beaconBuffer);
        _beacons.Clear();
        for (int i = 0; i < count; i++) _beacons.Add(_beaconBuffer[i]);

        _hasDiplomacyData = true;
        QueueRedraw();
    }

    /// <summary>
    /// Configures the 2D Colony Cartographic Exploration Bitmask.
    /// </summary>
    public void ConfigureColonyExploration(ColonyExplorationBitmask bitmask)
    {
        _colonyExploration = bitmask;
        _lastDiscoveredColumnCount = -1;
        QueueRedraw();
    }

    /// <summary>
    /// Updates unit vision circles (Hero, colonist pawns, stationary torches) for top-down radar rendering.
    /// Guarantees 0-byte steady-state GC allocations.
    /// </summary>
    public void UpdateUnitVisionCircles(ReadOnlySpan<UnitVisionCircle> circles)
    {
        _visionCircleCount = Math.Min(circles.Length, _visionCircles.Length);
        for (int i = 0; i < _visionCircleCount; i++)
        {
            _visionCircles[i] = circles[i];
        }
        QueueRedraw();
    }

    /// <summary>
    /// Initializes procedural geological stratigraphy, subterranean cavern generator, and Fog-of-War reference.
    /// </summary>
    public void Initialize(
        ulong seed,
        DfCavernStratigraphyGenerator? cavernGen = null,
        SubterraneanFogOfWarEngine? fogOfWar = null)
    {
        _stratigraphy = new GeologicalStratigraphyGenerator(seed);
        _cavernGen = cavernGen ?? new DfCavernStratigraphyGenerator(seed);
        _fogOfWar = fogOfWar;
        _lastSamplePos = new Vector3(float.MaxValue, float.MaxValue, float.MaxValue);
        _lastDiscoveredChunkCount = -1;
        _lastDiscoveredColumnCount = -1;
        QueueRedraw();
    }

    /// <summary>
    /// Updates player tracking coordinates and camera yaw heading.
    /// Re-samples procedural terrain only when player moves >= 2.0m or new Fog-of-War / Colony columns are discovered.
    /// Guarantees 0-byte steady-state GC allocation.
    /// </summary>
    public void UpdatePlayerTracking(Vector3 playerPosition, float cameraYawRad)
    {
        if (_stratigraphy == null || _radarBytes == null) return;

        _playerWorldX = (int)playerPosition.X;
        _playerWorldY = (int)playerPosition.Y;
        _playerWorldZ = (int)playerPosition.Z;
        _cameraYawRad = cameraYawRad;

        int currentDiscoveredChunks = _fogOfWar?.DiscoveredChunkCount ?? 0;
        int currentDiscoveredColumns = _colonyExploration?.DiscoveredColumnCount ?? 0;
        float distSq = (_lastSamplePos - playerPosition).LengthSquared();

        if (distSq >= 4.0f ||
            _lastSamplePos.X == float.MaxValue ||
            currentDiscoveredChunks != _lastDiscoveredChunkCount ||
            currentDiscoveredColumns != _lastDiscoveredColumnCount)
        {
            _lastSamplePos = playerPosition;
            _lastDiscoveredChunkCount = currentDiscoveredChunks;
            _lastDiscoveredColumnCount = currentDiscoveredColumns;

            MiniMapElevationSampler.SampleMultiBiomeFogOfWarBuffer(
                _stratigraphy,
                _cavernGen,
                _fogOfWar,
                _colonyExploration,
                _playerWorldX,
                _playerWorldY,
                _playerWorldZ,
                RadiusMeters,
                Resolution,
                EnforceFogOfWar && (_fogOfWar != null || _colonyExploration != null),
                _radarBytes.AsSpan(),
                out _isSubterraneanMode,
                out _exploredPercentage);

            _radarImage.SetData(Resolution, Resolution, false, Image.Format.Rgba8, _radarBytes);
            _radarTexture.Update(_radarImage);
        }

        if (_hasDiplomacyData)
        {
            DiplomacyRadarProjector.ProjectBeacons(
                _playerWorldX, _playerWorldZ, RadiusMeters,
                CollectionsMarshal.AsSpan(_beacons),
                _projectedBlips.AsSpan(),
                out _projectedBlipCount);

            DiplomacyRadarProjector.EvaluateTerritorialSovereignty(
                _playerWorldX, _playerWorldZ,
                _civilizations.AsSpan(0, _civCount),
                out _dominantCivId, out _borderFriction, out _territoryName);
        }

        QueueRedraw();
    }

    /// <summary>
    /// Toggles Mini-Map visibility on/off ([M] key).
    /// </summary>
    public void ToggleVisibility()
    {
        IsMiniMapVisible = !IsMiniMapVisible;
        QueueRedraw();
    }

    /// <summary>
    /// Cycles zoom radius (32m -> 64m -> 128m) ([N] key).
    /// </summary>
    public void CycleZoom()
    {
        _zoomIndex = (_zoomIndex + 1) % _zoomRadii.Length;
        _lastSamplePos = new Vector3(float.MaxValue, float.MaxValue, float.MaxValue);
        QueueRedraw();
    }

    public override void _UnhandledInput(InputEvent @event)
    {
        if (@event is InputEventKey keyEvent && keyEvent.Pressed && !keyEvent.Echo)
        {
            if (keyEvent.Keycode == Key.M)
            {
                ToggleVisibility();
                GetViewport().SetInputAsHandled();
            }
            else if (keyEvent.Keycode == Key.N)
            {
                CycleZoom();
                GetViewport().SetInputAsHandled();
            }
            else if (keyEvent.Keycode == Key.B)
            {
                IsDiplomacyOverlayEnabled = !IsDiplomacyOverlayEnabled;
                QueueRedraw();
                GetViewport().SetInputAsHandled();
            }
            else if (keyEvent.Keycode == Key.C)
            {
                IsColonyVisionOverlayEnabled = !IsColonyVisionOverlayEnabled;
                QueueRedraw();
                GetViewport().SetInputAsHandled();
            }
        }
    }

    /// <summary>
    /// Displays or clears the Orb Familiar's tunnel-map and return-path route on the radar.
    /// </summary>
    public void SetTunnelReturnRoute(ReadOnlySpan<System.Numerics.Vector3> waypoints, bool showTunnelMap)
    {
        _forceTunnelMapMode = showTunnelMap;
        _returnRouteCount = Math.Min(waypoints.Length, _returnRouteWorldWaypoints.Length);
        if (_returnRouteCount > 0)
        {
            waypoints.Slice(0, _returnRouteCount).CopyTo(_returnRouteWorldWaypoints);
        }
        IsMiniMapVisible = true;
        QueueRedraw();
    }

    public override void _Draw()
    {
        if (!IsMiniMapVisible || _radarTexture == null) return;

        var font = ThemeDB.FallbackFont;
        int fontSize = 10;

        Vector2 center = new(80.0f, 76.0f);
        float radius = 64.0f;

        // 1. Dark circular backing bezel
        bool tunnelActive = _isSubterraneanMode || _forceTunnelMapMode;
        Color bezelBorderColor = tunnelActive
            ? new Color(0.20f, 0.85f, 0.68f, 0.90f) // Phosphorescent Cavern Sonar Teal
            : new Color(0.22f, 0.65f, 0.95f, 0.85f); // Topographical Sky Blue

        DrawCircle(center, radius + 4.0f, new Color(0.06f, 0.09f, 0.14f, 0.88f));

        // 2. Procedural terrain / cavern sonar texture
        DrawTextureRect(
            _radarTexture,
            new Rect2(center.X - radius, center.Y - radius, radius * 2.0f, radius * 2.0f),
            false);

        // 3. Radar crosshairs and range rings
        DrawArc(center, radius * 0.5f, 0f, Mathf.Tau, 32, new Color(1.0f, 1.0f, 1.0f, 0.15f), 1.0f);
        DrawArc(center, radius, 0f, Mathf.Tau, 48, bezelBorderColor, 2.0f);

        // Thin reticle crosshairs
        DrawLine(new Vector2(center.X - radius, center.Y), new Vector2(center.X + radius, center.Y), new Color(1.0f, 1.0f, 1.0f, 0.15f), 1.0f);
        DrawLine(new Vector2(center.X, center.Y - radius), new Vector2(center.X, center.Y + radius), new Color(1.0f, 1.0f, 1.0f, 0.15f), 1.0f);

        // 4. Cardinal Compass Points
        // North (-Z in Godot 3D space) -> Top of 2D screen
        DrawString(font, new Vector2(center.X - 4f, center.Y - radius + 11f), "N", HorizontalAlignment.Center, -1, fontSize, new Color(0.38f, 0.88f, 1.0f));
        // South (+Z) -> Bottom
        DrawString(font, new Vector2(center.X - 3f, center.Y + radius - 3f), "S", HorizontalAlignment.Center, -1, fontSize, new Color(0.80f, 0.85f, 0.90f));
        // West (-X) -> Left
        DrawString(font, new Vector2(center.X - radius + 3f, center.Y + 4f), "W", HorizontalAlignment.Center, -1, fontSize, new Color(0.80f, 0.85f, 0.90f));
        // East (+X) -> Right
        DrawString(font, new Vector2(center.X + radius - 10f, center.Y + 4f), "E", HorizontalAlignment.Center, -1, fontSize, new Color(0.80f, 0.85f, 0.90f));

        // 5. Civilizational Diplomacy & Territorial Skirmish Radar Overlay
        if (IsDiplomacyOverlayEnabled && _hasDiplomacyData)
        {
            // If near frontier skirmish zone, display pulsing alert border
            if (_borderFriction > 0.45f)
            {
                Color skirmishAlert = new Color(0.95f, 0.35f, 0.15f, 0.85f);
                DrawArc(center, radius + 2.0f, 0f, Mathf.Tau, 32, skirmishAlert, 2.0f);
            }

            for (int i = 0; i < _projectedBlipCount; i++)
            {
                ref readonly var blip = ref _projectedBlips[i];

                float blipR = blip.IsPerimeter ? (radius - 2.5f) : (blip.DistanceMeters / RadiusMeters) * (radius - 4.0f);
                Vector2 blipPos = new(center.X + (blip.NormalizedX * blipR), center.Y + (blip.NormalizedY * blipR));

                Color blipColor = blip.CivId switch
                {
                    1 => new Color(1.0f, 0.78f, 0.20f),  // Dwarven Gold
                    2 => new Color(0.20f, 0.88f, 0.40f),  // Elven Emerald
                    3 => new Color(0.35f, 0.70f, 1.0f),   // Human Azure
                    4 => new Color(0.95f, 0.25f, 0.20f),  // Goblin Crimson
                    _ => new Color(0.85f, 0.35f, 0.95f)   // Necromancer Violet
                };

                if (blip.Kind == RadarBeaconKind.RuinSite)
                {
                    // Ruins show only inside the disc, as a grey hollow square with the colour of their people, so the bezel stays clear.
                    if (blip.IsPerimeter) continue;
                    DrawRect(new Rect2(blipPos - new Vector2(3f, 3f), new Vector2(6f, 6f)), new Color(0.55f, 0.55f, 0.55f, 0.9f), false, 1.5f);
                    DrawString(font, blipPos + new Vector2(4f, 3f), "R", HorizontalAlignment.Left, -1, 8, new Color(blipColor, 0.7f));
                }
                else if (blip.Kind == RadarBeaconKind.FrontierBattlefield)
                {
                    DrawCircle(blipPos, 3.5f, new Color(1.0f, 0.35f, 0.15f, 0.95f));
                    DrawCircle(blipPos, 1.5f, new Color(1.0f, 1.0f, 1.0f, 1.0f));
                }
                else if (blip.Kind == RadarBeaconKind.NecromancerSpire)
                {
                    DrawCircle(blipPos, 4.0f, new Color(0.85f, 0.35f, 0.95f, 0.95f));
                    DrawCircle(blipPos, 2.0f, new Color(0.12f, 0.05f, 0.20f, 1.0f));
                    DrawString(font, blipPos + new Vector2(4f, 3f), "S", HorizontalAlignment.Left, -1, 8, blipColor);
                }
                else
                {
                    DrawCircle(blipPos, 3.5f, blipColor);
                    DrawCircle(blipPos, 1.5f, new Color(0.08f, 0.12f, 0.18f, 0.95f));
                    string glyph = blip.CivId switch { 1 => "D", 2 => "E", 3 => "H", 4 => "G", _ => "?" };
                    DrawString(font, blipPos + new Vector2(4f, 3f), glyph, HorizontalAlignment.Left, -1, 8, blipColor);
                }
            }
        }

        // 5b. Colony Cartographic Unit Vision Circles & Colonist Pawn Blips
        if (IsColonyVisionOverlayEnabled && _visionCircleCount > 0)
        {
            float radarPixelsPerMeter = radius / RadiusMeters;

            for (int i = 0; i < _visionCircleCount; i++)
            {
                ref readonly var circle = ref _visionCircles[i];
                float dx = circle.CenterWorldX - _playerWorldX;
                float dz = circle.CenterWorldZ - _playerWorldZ;
                float distFromPlayerMeters = MathF.Sqrt(dx * dx + dz * dz);

                // Check if within radar view
                if (distFromPlayerMeters <= RadiusMeters + circle.RadiusMeters)
                {
                    Vector2 blipCenter = new(center.X + (dx * radarPixelsPerMeter), center.Y + (dz * radarPixelsPerMeter));
                    float visualSightRadius = circle.RadiusMeters * radarPixelsPerMeter;

                    Color circleColor;
                    Color blipFillColor;
                    string unitGlyph;

                    switch (circle.UnitKind)
                    {
                        case 0: // Hero
                            circleColor = new Color(0.22f, 0.78f, 1.0f, 0.40f); // Soft Sky Cyan
                            blipFillColor = new Color(0.22f, 0.78f, 1.0f, 0.95f);
                            unitGlyph = "H";
                            break;
                        case 1: // Colonist Pawn
                            circleColor = new Color(0.20f, 0.90f, 0.45f, 0.45f); // Colonist Emerald
                            blipFillColor = new Color(0.20f, 0.90f, 0.45f, 0.95f);
                            unitGlyph = "P";
                            break;
                        case 2: // Torch
                            circleColor = new Color(1.0f, 0.72f, 0.20f, 0.45f); // Torch Amber
                            blipFillColor = new Color(1.0f, 0.72f, 0.20f, 0.95f);
                            unitGlyph = "T";
                            break;
                        default: // Wildlife / NPC
                            circleColor = new Color(0.85f, 0.40f, 0.95f, 0.40f); // NPC Violet
                            blipFillColor = new Color(0.85f, 0.40f, 0.95f, 0.90f);
                            unitGlyph = "?";
                            break;
                    }

                    // Draw unit vision circle boundary ring
                    if (blipCenter.DistanceTo(center) + visualSightRadius <= radius + 4.0f)
                    {
                        DrawArc(blipCenter, visualSightRadius, 0f, Mathf.Tau, 24, circleColor, 1.0f);
                    }

                    // If not the hero (hero is drawn as the center chevron), draw unit blip & glyph
                    if (circle.UnitKind != 0 && blipCenter.DistanceTo(center) <= radius - 2.0f)
                    {
                        DrawCircle(blipCenter, 3.5f, blipFillColor);
                        DrawCircle(blipCenter, 1.5f, new Color(0.08f, 0.12f, 0.18f, 0.95f));
                        DrawString(font, blipCenter + new Vector2(4f, 3f), unitGlyph, HorizontalAlignment.Left, -1, 8, blipFillColor);
                    }
                }
            }
        }

        // 5c. Orb Familiar Tunnel-Map & Return-Path Route Overlay
        if (_returnRouteCount > 0)
        {
            float pxPerMeter = radius / RadiusMeters;
            for (int i = 0; i < _returnRouteCount; i++)
            {
                float dx = _returnRouteWorldWaypoints[i].X - _playerWorldX;
                float dz = _returnRouteWorldWaypoints[i].Z - _playerWorldZ;
                Vector2 pt = new(center.X + (dx * pxPerMeter), center.Y + (dz * pxPerMeter));
                Vector2 offset = pt - center;
                if (offset.Length() > radius - 3.0f)
                {
                    pt = center + offset.Normalized() * (radius - 3.0f);
                }
                _returnRouteScreenPoints[i] = pt;
            }
            for (int i = 1; i < _returnRouteCount; i++)
            {
                DrawLine(_returnRouteScreenPoints[i - 1], _returnRouteScreenPoints[i], new Color(0.22f, 0.96f, 0.72f, 0.92f), 2.0f);
            }
            Vector2 exitPt = _returnRouteScreenPoints[_returnRouteCount - 1];
            DrawCircle(exitPt, 4.5f, new Color(0.22f, 0.96f, 0.72f, 0.95f));
            DrawString(font, exitPt + new Vector2(5f, 3f), "EXIT", HorizontalAlignment.Left, -1, 8, new Color(0.75f, 1.0f, 0.88f));
        }

        // 6. Player Heading Chevron Arrow (Centered, pointing along camera yaw, 0-alloc array)
        float headingAngle = _cameraYawRad;
        Vector2 dir = new(Mathf.Sin(headingAngle), -Mathf.Cos(headingAngle));
        Vector2 normal = new(-dir.Y, dir.X);

        _arrowPolygon[0] = center + dir * 9.0f;
        _arrowPolygon[1] = center - dir * 5.0f + normal * 4.5f;
        _arrowPolygon[2] = center - dir * 2.0f;
        _arrowPolygon[3] = center - dir * 5.0f - normal * 4.5f;

        DrawColoredPolygon(_arrowPolygon, new Color(1.0f, 0.82f, 0.18f, 0.95f));
        DrawCircle(center, 2.0f, new Color(1.0f, 1.0f, 1.0f, 1.0f));

        // 7. Tactical Coordinate, Mode & Diplomacy Badge Panel
        _panelPolygon[0] = new Vector2(6.0f, 145.0f);
        _panelPolygon[1] = new Vector2(154.0f, 145.0f);
        _panelPolygon[2] = new Vector2(154.0f, 203.0f);
        _panelPolygon[3] = new Vector2(6.0f, 203.0f);
        DrawColoredPolygon(_panelPolygon, new Color(0.08f, 0.12f, 0.18f, 0.88f));

        string coordText = $"X:{_playerWorldX} Z:{_playerWorldZ} | Y:{_playerWorldY}m";
        DrawString(font, new Vector2(12.0f, 157.0f), coordText, HorizontalAlignment.Left, -1, 9, new Color(0.90f, 0.95f, 1.0f));

        string territoryLine = IsDiplomacyOverlayEnabled && _hasDiplomacyData
            ? _territoryName
            : (_isSubterraneanMode ? "Sonar: Cavern" : "Topo: Surface");
        Color territoryColor = _borderFriction > 0.45f
            ? new Color(1.0f, 0.40f, 0.20f)
            : bezelBorderColor;
        DrawString(font, new Vector2(12.0f, 170.0f), territoryLine, HorizontalAlignment.Left, -1, 8, territoryColor);

        string fowText = $"{_exploredPercentage:F0}% Fog | {(_borderFriction > 0.45f ? "⚡ SKIRMISH" : "PEACE")}";
        DrawString(font, new Vector2(12.0f, 183.0f), fowText, HorizontalAlignment.Left, -1, 8, new Color(0.70f, 0.80f, 0.90f));

        string zoomText = $"R:{RadiusMeters}m [N] | [B: Dipl] | [C: Vis]";
        DrawString(font, new Vector2(12.0f, 196.0f), zoomText, HorizontalAlignment.Left, -1, 8, new Color(0.58f, 0.72f, 0.86f));
    }
}
