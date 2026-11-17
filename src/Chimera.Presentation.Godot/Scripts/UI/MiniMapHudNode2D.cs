using System;
using Chimera.Core.Macro.Geology;
using Chimera.Core.Voxels;
using Godot;

namespace Chimera.Presentation.Godot.UI;

/// <summary>
/// Tactical In-Game Radar Mini-Map HUD Overlay for Project Chimera.
/// Follows Law I (Zero Godot dependencies in Core; presentation consumes via pure C# MiniMapElevationSampler),
/// Law VIII (Standard Keybindings: [M] toggles MiniMap, [N] cycles zoom), and
/// Law X (Pixel-Theory aesthetic: circular radar bezel, cardinal points, heading chevron, elevation badge).
/// Multi-Benefit Synergy: Tracks surface biomes, subterranean 3-tier cavern sonar, and Fog-of-War discovery state.
/// </summary>
public partial class MiniMapHudNode2D : Control
{
    public const int Resolution = 64;

    private readonly int[] _zoomRadii = new[] { 32, 64, 128 };
    private int _zoomIndex = 1; // Default 64m radius
    private readonly Vector2[] _arrowPolygon = new Vector2[4];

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
        OffsetBottom = 212.0f;

        CustomMinimumSize = new Vector2(160.0f, 196.0f);
        MouseFilter = MouseFilterEnum.Ignore;

        _radarBytes = new byte[Resolution * Resolution * 4];
        _radarImage = Image.CreateFromData(Resolution, Resolution, false, Image.Format.Rgba8, _radarBytes);
        _radarTexture = ImageTexture.CreateFromImage(_radarImage);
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
        QueueRedraw();
    }

    /// <summary>
    /// Updates player tracking coordinates and camera yaw heading.
    /// Re-samples procedural terrain only when player moves >= 2.0m or new Fog-of-War chunks are discovered.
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
        float distSq = (_lastSamplePos - playerPosition).LengthSquared();

        if (distSq >= 4.0f ||
            _lastSamplePos.X == float.MaxValue ||
            currentDiscoveredChunks != _lastDiscoveredChunkCount)
        {
            _lastSamplePos = playerPosition;
            _lastDiscoveredChunkCount = currentDiscoveredChunks;

            MiniMapElevationSampler.SampleMultiBiomeFogOfWarBuffer(
                _stratigraphy,
                _cavernGen,
                _fogOfWar,
                _playerWorldX,
                _playerWorldY,
                _playerWorldZ,
                RadiusMeters,
                Resolution,
                EnforceFogOfWar && _fogOfWar != null,
                _radarBytes.AsSpan(),
                out _isSubterraneanMode,
                out _exploredPercentage);

            _radarImage.SetData(Resolution, Resolution, false, Image.Format.Rgba8, _radarBytes);
            _radarTexture.Update(_radarImage);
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
        }
    }

    public override void _Draw()
    {
        if (!IsMiniMapVisible || _radarTexture == null) return;

        var font = ThemeDB.FallbackFont;
        int fontSize = 10;

        Vector2 center = new(80.0f, 76.0f);
        float radius = 64.0f;

        // 1. Dark circular backing bezel
        Color bezelBorderColor = _isSubterraneanMode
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

        // 5. Player Heading Chevron Arrow (Centered, pointing along camera yaw, 0-alloc array)
        float headingAngle = _cameraYawRad;
        Vector2 dir = new(Mathf.Sin(headingAngle), -Mathf.Cos(headingAngle));
        Vector2 normal = new(-dir.Y, dir.X);

        _arrowPolygon[0] = center + dir * 9.0f;
        _arrowPolygon[1] = center - dir * 5.0f + normal * 4.5f;
        _arrowPolygon[2] = center - dir * 2.0f;
        _arrowPolygon[3] = center - dir * 5.0f - normal * 4.5f;

        DrawColoredPolygon(_arrowPolygon, new Color(1.0f, 0.82f, 0.18f, 0.95f));
        DrawCircle(center, 2.0f, new Color(1.0f, 1.0f, 1.0f, 1.0f));

        // 6. Tactical Coordinate, Mode & Fog-of-War Badge Panel
        DrawRect(new Rect2(6.0f, 145.0f, 148.0f, 44.0f), new Color(0.08f, 0.12f, 0.18f, 0.88f), filled: true);

        string coordText = $"X:{_playerWorldX} Z:{_playerWorldZ} | Y:{_playerWorldY}m";
        DrawString(font, new Vector2(12.0f, 157.0f), coordText, HorizontalAlignment.Left, -1, 9, new Color(0.90f, 0.95f, 1.0f));

        string modeLabel = _isSubterraneanMode ? "Sonar: Cavern" : "Topo: Surface";
        string fowText = $"{modeLabel} ({_exploredPercentage:F0}% FoW)";
        DrawString(font, new Vector2(12.0f, 170.0f), fowText, HorizontalAlignment.Left, -1, 9, bezelBorderColor);

        string zoomText = $"R:{RadiusMeters}m [N] | [M: Toggle]";
        DrawString(font, new Vector2(12.0f, 183.0f), zoomText, HorizontalAlignment.Left, -1, 9, new Color(0.58f, 0.72f, 0.86f));
    }
}
