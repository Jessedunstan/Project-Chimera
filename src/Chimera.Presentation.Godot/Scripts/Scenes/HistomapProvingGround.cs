using System;
using System.Collections.Generic;
using Godot;
using Chimera.Core.Macro.Geology;
using Chimera.Core.Macro.History;

namespace Chimera.Presentation.Godot.Scenes;

/// <summary>
/// Proving Ground for the Sparks (1931) Synoptic Histomap & Chronology Engine.
/// Features:
/// - Horizontal click-and-drag pan across world history (Years 0 .. 500).
/// - Mouse-wheel semantic zoom across 4 LODs (Millennium -> Century -> Year -> Single-Day 60Hz microTicks).
/// - [Ctrl + Wheel]: Dynamic NPC Lifeline opacity fader.
/// - [Alt + Wheel]: Dynamic Civilizational Stream ribbon opacity fader.
/// - 3D Spatial Spotlight: Selecting an event dims timeline HUD and glides 3D camera to exact event coordinates.
/// </summary>
public partial class HistomapProvingGround : Node3D
{
    // Simulation & Sample Data
    private readonly List<SynopticStreamSample> _samples = new();
    private readonly List<HistoricalEvent> _events = new();

    // 3D Presentation & Spotlight
    private WorldEnvironment _environment = null!;
    private DirectionalLight3D _sunLight = null!;
    private SpotLight3D _eventSpotlight = null!;
    private Camera3D _camera = null!;
    private Node3D _duelArea = null!;
    private MeshInstance3D _severedEarVoxel = null!;

    // Camera Glide
    private Vector3 _camStartPos = new(0f, 25f, 60f);
    private Vector3 _camTargetPos = new(0f, 25f, 60f);
    private Vector3 _camTargetLookAt = new(0f, 0f, 0f);
    private float _camGlideAlpha = 1.0f;
    private bool _inFreeCam = false;
    private float _camYaw = 0f;
    private float _camPitch = -0.3f;

    // Timeline Viewport State
    private double _viewCenterTick = 142.0 * 12 * 28 * 1200; // Centered on Year 142 (Battle of Granite Gate)
    private double _ticksPerPixel = 150000.0; // Zoom level
    private const double MinTicksPerPixel = 2.0;       // MicroTick resolution (LOD 3)
    private const double MaxTicksPerPixel = 2000000.0; // Millennial resolution (LOD 0)

    // Opacity Faders (User Modifiers)
    private float _npcLifelineAlpha = 0.85f;
    private float _civStreamAlpha = 0.78f;
    private float _timelineDimAlpha = 1.0f; // Dims when 3D spotlight is engaged

    // MicroTick 60Hz Playback State (LOD 3)
    private bool _microTickPlaying = false;
    private ulong _currentMicroTick = 48162;
    private const ulong BattleStartTick = 48120;
    private const ulong BattleEndTick = 48200;

    // Interaction State
    private bool _isDraggingTimeline = false;
    private Vector2 _lastMousePos;
    private int _hoveredEventIdx = -1;
    private int _selectedEventIdx = 3; // Selected "Battle of Granite Gate" by default

    // UI Nodes
    private CanvasLayer _canvasLayer = null!;
    private Control _timelineControl = null!;
    private Label _headerLabel = null!;
    private Label _statsLabel = null!;
    private Label _controlsLabel = null!;

    public override void _Ready()
    {
        InitializeHistoricalData();
        Setup3DScene();
        SetupHud();

        // Focus default event (Year 142 ear duel)
        TriggerEventFocus(_selectedEventIdx);

        // Capture initial verification screenshot
        GetTree().CreateTimer(1.2).Timeout += () => CaptureProofScreenshot("proof_histomap_initial.png");
    }

    private void InitializeHistoricalData()
    {
        // 500 World Years (1 Year = 12 * 28 * 1200 = 403,200 ticks)
        const long ticksPerYear = 403200;

        // Generate civilizational power shifts across epochs (Sparks Histomap streamgraph)
        _samples.Add(new SynopticStreamSample(0 * ticksPerYear,   50f, 30f, 10f, 10f)); // Dwarven Primacy
        _samples.Add(new SynopticStreamSample(50 * ticksPerYear,  45f, 35f, 12f, 15f));
        _samples.Add(new SynopticStreamSample(100 * ticksPerYear, 35f, 40f, 20f, 20f)); // Goblin Uprising
        _samples.Add(new SynopticStreamSample(142 * ticksPerYear, 28f, 25f, 38f, 22f)); // Battle of Granite Gate
        _samples.Add(new SynopticStreamSample(200 * ticksPerYear, 38f, 22f, 25f, 35f)); // Human Ascendancy
        _samples.Add(new SynopticStreamSample(300 * ticksPerYear, 30f, 30f, 20f, 40f));
        _samples.Add(new SynopticStreamSample(400 * ticksPerYear, 25f, 35f, 15f, 45f));
        _samples.Add(new SynopticStreamSample(500 * ticksPerYear, 32f, 28f, 18f, 42f));

        // Generate key historical event pins
        _events.Add(new HistoricalEvent(1, 0 * ticksPerYear, HistoricalEventType.SiteFounded, 1, 0, 0, 10, 0,
            new FixedString64("World Forged & Deep Spire Sealed")));

        _events.Add(new HistoricalEvent(2, 75 * ticksPerYear, HistoricalEventType.SiteFounded, 1, 0, 60, 12, -40,
            new FixedString64("Granite Gate Fortress Founded")));

        _events.Add(new HistoricalEvent(3, 110 * ticksPerYear, HistoricalEventType.WarDeclared, 3, 1, 80, 15, -20,
            new FixedString64("First Goblin Horde Siege")));

        // Pivotal duel event: Ear bitten off during fortress breach
        _events.Add(new HistoricalEvent(4, 142 * ticksPerYear + 48162, HistoricalEventType.FieldBattle, 1, 3, 142, 24, -58,
            new FixedString64("Battle of Granite Gate: Snaga bites off Urist's Ear")));

        _events.Add(new HistoricalEvent(5, 215 * ticksPerYear, HistoricalEventType.ArtifactCreated, 1, 0, 70, 8, -50,
            new FixedString64("Hammer of Bronze Forged")));

        _events.Add(new HistoricalEvent(6, 320 * ticksPerYear, HistoricalEventType.PeaceTreatySigned, 1, 4, 0, 15, 0,
            new FixedString64("Truce of Three Crowns Signed")));

        _events.Add(new HistoricalEvent(7, 450 * ticksPerYear, HistoricalEventType.MegabeastSlain, 4, 0, 110, 30, -80,
            new FixedString64("Bronze Colossus Toppled")));
    }

    private void Setup3DScene()
    {
        _environment = new WorldEnvironment
        {
            Environment = new global::Godot.Environment
            {
                BackgroundMode = global::Godot.Environment.BGMode.Sky,
                Sky = new Sky
                {
                    SkyMaterial = new ProceduralSkyMaterial
                    {
                        SkyTopColor = new Color(0.12f, 0.28f, 0.55f),
                        SkyHorizonColor = new Color(0.55f, 0.65f, 0.78f),
                        GroundBottomColor = new Color(0.10f, 0.12f, 0.16f),
                        GroundHorizonColor = new Color(0.32f, 0.38f, 0.42f)
                    }
                },
                AmbientLightSource = global::Godot.Environment.AmbientSource.Sky,
                AmbientLightEnergy = 0.55f,
                TonemapMode = global::Godot.Environment.ToneMapper.Aces,
                GlowEnabled = true,
                GlowIntensity = 0.4f
            }
        };
        AddChild(_environment);

        _sunLight = new DirectionalLight3D
        {
            RotationDegrees = new Vector3(-45.0f, 40.0f, 0.0f),
            LightColor = new Color(1.0f, 0.95f, 0.88f),
            LightEnergy = 1.25f,
            ShadowEnabled = true
        };
        AddChild(_sunLight);

        // Ground stone terrain
        var terrain = new MeshInstance3D
        {
            Mesh = new PlaneMesh { Size = new Vector2(400, 400) },
            MaterialOverride = new StandardMaterial3D
            {
                AlbedoColor = new Color(0.20f, 0.22f, 0.24f),
                Roughness = 0.92f
            }
        };
        AddChild(terrain);

        // Duel Area & Fortress Gate at (142, 24, -58)
        // Evaluates authentic GeologicalStratigraphyGenerator (Law IV & Law XI)
        var stratigraphy = new GeologicalStratigraphyGenerator(worldSeed: 1337UL);
        int surfaceY = stratigraphy.GetSurfaceElevation(142, -58);
        _duelArea = new Node3D { Position = new Vector3(142, 24, -58) };
        AddChild(_duelArea);

        // Granite Gate Archway (Discrete blocks)
        var archLeft = new MeshInstance3D
        {
            Mesh = new BoxMesh { Size = new Vector3(4f, 16f, 4f) },
            Position = new Vector3(-8f, 8f, 0f),
            MaterialOverride = new StandardMaterial3D { AlbedoColor = new Color(0.35f, 0.36f, 0.38f), Roughness = 0.9f }
        };
        _duelArea.AddChild(archLeft);

        var archRight = new MeshInstance3D
        {
            Mesh = new BoxMesh { Size = new Vector3(4f, 16f, 4f) },
            Position = new Vector3(8f, 8f, 0f),
            MaterialOverride = new StandardMaterial3D { AlbedoColor = new Color(0.35f, 0.36f, 0.38f), Roughness = 0.9f }
        };
        _duelArea.AddChild(archRight);

        var archTop = new MeshInstance3D
        {
            Mesh = new BoxMesh { Size = new Vector3(20f, 4f, 5f) },
            Position = new Vector3(0f, 18f, 0f),
            MaterialOverride = new StandardMaterial3D { AlbedoColor = new Color(0.28f, 0.30f, 0.32f), Roughness = 0.85f }
        };
        _duelArea.AddChild(archTop);

        // Combatants
        // Urist McDrill (Dwarf)
        var dwarf = new MeshInstance3D
        {
            Mesh = new BoxMesh { Size = new Vector3(1.2f, 1.8f, 1.0f) },
            Position = new Vector3(-1.8f, 0.9f, 0f),
            MaterialOverride = new StandardMaterial3D { AlbedoColor = new Color(0.85f, 0.65f, 0.25f), Roughness = 0.6f }
        };
        _duelArea.AddChild(dwarf);

        // Snaga (Goblin)
        var goblin = new MeshInstance3D
        {
            Mesh = new BoxMesh { Size = new Vector3(1.1f, 1.9f, 0.9f) },
            Position = new Vector3(1.6f, 0.95f, 0.2f),
            MaterialOverride = new StandardMaterial3D { AlbedoColor = new Color(0.25f, 0.55f, 0.20f), Roughness = 0.7f }
        };
        _duelArea.AddChild(goblin);

        // Severed Voxel Ear on the cobblestone!
        _severedEarVoxel = new MeshInstance3D
        {
            Mesh = new BoxMesh { Size = new Vector3(0.25f, 0.35f, 0.15f) },
            Position = new Vector3(-0.2f, 0.18f, 0.4f),
            MaterialOverride = new StandardMaterial3D
            {
                AlbedoColor = new Color(0.92f, 0.40f, 0.35f), // Flesh pink-red
                Roughness = 0.4f
            }
        };
        _duelArea.AddChild(_severedEarVoxel);

        // 3D Spatial Spotlight illuminating the duel
        _eventSpotlight = new SpotLight3D
        {
            Position = new Vector3(0f, 12f, 6f),
            RotationDegrees = new Vector3(-62f, 0f, 0f),
            LightColor = new Color(1.0f, 0.92f, 0.75f),
            LightEnergy = 4.5f,
            SpotRange = 35f,
            SpotAngle = 38f,
            ShadowEnabled = true
        };
        _duelArea.AddChild(_eventSpotlight);

        // Setup Main Camera
        _camera = new Camera3D
        {
            Fov = 65.0f,
            Near = 0.1f,
            Far = 500.0f,
            Current = true
        };
        AddChild(_camera);
        _camera.GlobalPosition = _camStartPos;
        _camera.LookAt(_duelArea.GlobalPosition, Vector3.Up);
    }

    private void SetupHud()
    {
        _canvasLayer = new CanvasLayer();
        AddChild(_canvasLayer);

        // Custom drawn interactive Histomap Control
        _timelineControl = new HistomapCanvasControl(this)
        {
            AnchorRight = 1.0f,
            AnchorBottom = 1.0f
        };
        _canvasLayer.AddChild(_timelineControl);

        // Top Header
        _headerLabel = new Label
        {
            Position = new Vector2(25, 18),
            Size = new Vector2(700, 36),
            Text = "SYNOPTIC HISTOMAP & CHRONOLOGY ENGINE  |  SPARKS (1931) STREAMGRAPH"
        };
        _headerLabel.AddThemeColorOverride("font_color", new Color(1.0f, 0.88f, 0.30f));
        _headerLabel.AddThemeFontSizeOverride("font_size", 16);
        _canvasLayer.AddChild(_headerLabel);

        // Stats & LOD Banner
        _statsLabel = new Label
        {
            Position = new Vector2(25, 52),
            Size = new Vector2(900, 50)
        };
        _statsLabel.AddThemeColorOverride("font_color", new Color(0.85f, 0.92f, 1.0f));
        _statsLabel.AddThemeFontSizeOverride("font_size", 12);
        _canvasLayer.AddChild(_statsLabel);

        // Controls Footer
        _controlsLabel = new Label
        {
            Position = new Vector2(25, 660),
            Size = new Vector2(1150, 50),
            Text = "[Drag Left-Click] Pan Timeline  |  [Wheel] Zoom LODs  |  [Ctrl+Wheel] Fade NPC Lifelines  |  [Alt+Wheel] Fade Civ Streams\n[Click Pin / Key 1-7] Spotlight 3D Event  |  [V] Toggle Free Cam  |  [Space] 60Hz Play/Pause  |  [F12] Screenshot"
        };
        _controlsLabel.AddThemeColorOverride("font_color", new Color(0.70f, 0.82f, 0.95f));
        _controlsLabel.AddThemeFontSizeOverride("font_size", 11);
        _canvasLayer.AddChild(_controlsLabel);

        UpdateHudText();
    }

    public override void _Process(double delta)
    {
        float dt = (float)delta;

        // Camera Smooth Glide
        if (_camGlideAlpha < 1.0f)
        {
            _camGlideAlpha = Math.Min(1.0f, _camGlideAlpha + dt * 2.8f);
            float smooth = Mathf.SmoothStep(0.0f, 1.0f, _camGlideAlpha);
            _camera.GlobalPosition = _camStartPos.Lerp(_camTargetPos, smooth);
            Vector3 currentLook = _camStartPos.Lerp(_camTargetLookAt, smooth);
            _camera.LookAt(currentLook, Vector3.Up);
        }

        // 60Hz MicroTick Playback
        if (_microTickPlaying)
        {
            _currentMicroTick += (ulong)(dt * 60.0f);
            if (_currentMicroTick > BattleEndTick)
                _currentMicroTick = BattleStartTick;

            // Micro-animation of the severed ear jittering upon impact
            float t = (_currentMicroTick - BattleStartTick) / (float)(BattleEndTick - BattleStartTick);
            if (t > 0.5f)
            {
                _severedEarVoxel.RotationDegrees = new Vector3(MathF.Sin(t * 30f) * 15f, t * 180f, 0f);
            }
        }

        _timelineControl.QueueRedraw();
        UpdateHudText();
    }

    public override void _UnhandledInput(InputEvent @event)
    {
        if (@event is InputEventKey keyEvent && keyEvent.Pressed && !keyEvent.Echo)
        {
            switch (keyEvent.Keycode)
            {
                case Key.Key1: TriggerEventFocus(0); break;
                case Key.Key2: TriggerEventFocus(1); break;
                case Key.Key3: TriggerEventFocus(2); break;
                case Key.Key4: TriggerEventFocus(3); break; // Ear duel
                case Key.Key5: TriggerEventFocus(4); break;
                case Key.Key6: TriggerEventFocus(5); break;
                case Key.Key7: TriggerEventFocus(6); break;
                case Key.Space:
                    _microTickPlaying = !_microTickPlaying;
                    break;
                case Key.V:
                    _inFreeCam = !_inFreeCam;
                    _timelineDimAlpha = _inFreeCam ? 0.15f : 1.0f;
                    break;
                case Key.F12:
                    CaptureProofScreenshot($"proof_histomap_{DateTime.Now:yyyyMMdd_HHmmss}.png");
                    break;
            }
        }

        HandleTimelineInput(@event);
    }

    public void HandleTimelineInput(InputEvent @event)
    {
        if (@event is InputEventMouseButton mouseBtn)
        {
            if (mouseBtn.ButtonIndex == MouseButton.Left)
            {
                if (mouseBtn.Pressed)
                {
                    _isDraggingTimeline = true;
                    _lastMousePos = mouseBtn.Position;

                    // Check if clicked an event pin
                    if (_hoveredEventIdx >= 0)
                    {
                        TriggerEventFocus(_hoveredEventIdx);
                    }
                }
                else
                {
                    _isDraggingTimeline = false;
                }
            }

            // Mouse Wheel Zoom & Modifiers
            if (mouseBtn.Pressed)
            {
                float zoomFactor = (mouseBtn.ButtonIndex == MouseButton.WheelUp) ? 0.78f :
                                   (mouseBtn.ButtonIndex == MouseButton.WheelDown) ? 1.28f : 1.0f;

                if (zoomFactor != 1.0f)
                {
                    // Modifier: Ctrl + Wheel fades NPC lifelines
                    if (Input.IsKeyPressed(Key.Ctrl))
                    {
                        float deltaAlpha = (mouseBtn.ButtonIndex == MouseButton.WheelUp) ? 0.08f : -0.08f;
                        _npcLifelineAlpha = Math.Clamp(_npcLifelineAlpha + deltaAlpha, 0.0f, 1.0f);
                    }
                    // Modifier: Alt + Wheel fades Civilizational stream ribbons
                    else if (Input.IsKeyPressed(Key.Alt))
                    {
                        float deltaAlpha = (mouseBtn.ButtonIndex == MouseButton.WheelUp) ? 0.08f : -0.08f;
                        _civStreamAlpha = Math.Clamp(_civStreamAlpha + deltaAlpha, 0.0f, 1.0f);
                    }
                    // Normal Semantic Zoom
                    else
                    {
                        _ticksPerPixel = Math.Clamp(_ticksPerPixel * zoomFactor, MinTicksPerPixel, MaxTicksPerPixel);
                    }

                    _timelineControl?.QueueRedraw();
                    UpdateHudText();
                }
            }
        }

        if (@event is InputEventMouseMotion mouseMotion)
        {
            if (_isDraggingTimeline)
            {
                float dx = mouseMotion.Position.X - _lastMousePos.X;
                _viewCenterTick -= dx * _ticksPerPixel;
                _lastMousePos = mouseMotion.Position;
                _timelineControl?.QueueRedraw();
                UpdateHudText();
            }

            UpdateHoveredPin(mouseMotion.Position);
        }
    }

    public void TriggerEventFocus(int eventIdx)
    {
        if (eventIdx < 0 || eventIdx >= _events.Count) return;
        _selectedEventIdx = eventIdx;
        var ev = _events[eventIdx];

        _viewCenterTick = ev.WorldTick;
        _camStartPos = _camera.GlobalPosition;

        // Spotlight camera position offsets relative to event 3D coordinates
        Vector3 eventWorldPos = new Vector3(ev.LocationX, ev.LocationY, ev.LocationZ);
        _camTargetPos = eventWorldPos + new Vector3(0f, 4.5f, 9.5f);
        _camTargetLookAt = eventWorldPos + new Vector3(0f, 1.0f, 0f);
        _camGlideAlpha = 0.0f;

        // Dim timeline to focus on the 3D event spotlight
        _timelineDimAlpha = 0.65f;
        _eventSpotlight.LightEnergy = 5.0f;

        GD.Print($"[Histomap] Focused Event #{ev.EventId}: {ev.Summary} at ({ev.LocationX}, {ev.LocationY}, {ev.LocationZ})");
    }

    private void UpdateHoveredPin(Vector2 mousePos)
    {
        _hoveredEventIdx = -1;
        float screenW = GetViewport().GetVisibleRect().Size.X;
        float ribbonTop = 130f;
        float ribbonBottom = 540f;

        for (int i = 0; i < _events.Count; i++)
        {
            var ev = _events[i];
            float pinX = (float)((ev.WorldTick - _viewCenterTick) / _ticksPerPixel) + screenW * 0.5f;
            float pinY = (ribbonTop + ribbonBottom) * 0.5f;

            if (mousePos.DistanceTo(new Vector2(pinX, pinY)) < 18f)
            {
                _hoveredEventIdx = i;
                break;
            }
        }
    }

    private void UpdateHudText()
    {
        double currentYear = _viewCenterTick / (12.0 * 28 * 1200);
        string lodName = _ticksPerPixel switch
        {
            > 800000.0 => "LOD 0: Millennium View (Sparks Macro-Streams)",
            > 80000.0  => "LOD 1: Century View (Wars & Dynasties)",
            > 2000.0   => "LOD 2: Annual / Seasonal View (NPC Lifelines & Masterpieces)",
            _          => "LOD 3: Single-Day Micro-View (60Hz microTicks / Physics Duel)"
        };

        _statsLabel.Text =
            $"Temporal Center: Year {currentYear:0.0} (Tick {_viewCenterTick:N0})  |  Zoom: {_ticksPerPixel:0.0} ticks/px\n" +
            $"Semantic Tier:   {lodName}\n" +
            $"Layer Opacity:   NPC Lifelines: {_npcLifelineAlpha:0.00} (Ctrl+Wheel)  |  Civ Streams: {_civStreamAlpha:0.00} (Alt+Wheel)";
    }

    public void CaptureProofScreenshot(string filename)
    {
        try
        {
            string outputDir = "c:\\Users\\para-\\Documents\\antigravity\\Project Chimera\\docs\\dashboard\\design_lab\\testing\\histomap";
            System.IO.Directory.CreateDirectory(outputDir);
            string fullPath = System.IO.Path.Combine(outputDir, filename);

            var img = GetViewport().GetTexture().GetImage();
            if (img != null)
            {
                img.SavePng(fullPath);
                GD.Print($"[Histomap] Proof screenshot saved: {fullPath}");
            }
        }
        catch (Exception ex)
        {
            GD.PrintErr($"[Histomap] Screenshot failed: {ex.Message}");
        }
    }

    // Inner Control for drawing streamgraph ribbons & lifelines
    private sealed partial class HistomapCanvasControl : Control
    {
        private readonly HistomapProvingGround _parent;

        // Faction Palette
        private readonly Color _colorDwarves = new(0.85f, 0.45f, 0.15f); // Amber Gold
        private readonly Color _colorElves   = new(0.18f, 0.68f, 0.32f); // Emerald
        private readonly Color _colorGoblins = new(0.60f, 0.20f, 0.78f); // Violet Purple
        private readonly Color _colorHumans  = new(0.22f, 0.52f, 0.90f); // Royal Azure

        public HistomapCanvasControl(HistomapProvingGround parent)
        {
            _parent = parent;
            MouseFilter = MouseFilterEnum.Stop; // Capture mouse clicks and drags
        }

        public override void _GuiInput(InputEvent @event)
        {
            _parent.HandleTimelineInput(@event);
        }

        public override void _Draw()
        {
            Vector2 size = GetViewportRect().Size;
            float ribbonTop = 130.0f;
            float ribbonBottom = 540.0f;
            float ribbonHeight = ribbonBottom - ribbonTop;

            // 1. Semi-transparent Backdrop Vignette
            float bgAlpha = 0.55f * _parent._timelineDimAlpha;
            DrawRect(new Rect2(0, ribbonTop - 25, size.X, ribbonHeight + 50), new Color(0.04f, 0.06f, 0.10f, bgAlpha));

            // Sparks (1931) Historical Century & Year Tick Ruler
            const long ticksPerYear = 403200;
            long minTick = (long)(_parent._viewCenterTick - (size.X * 0.5f) * _parent._ticksPerPixel);
            long maxTick = (long)(_parent._viewCenterTick + (size.X * 0.5f) * _parent._ticksPerPixel);
            long yearStep = _parent._ticksPerPixel > 400000.0 ? 50 : (_parent._ticksPerPixel > 40000.0 ? 10 : 1);
            long startYear = Math.Max(0, (minTick / ticksPerYear / yearStep) * yearStep);
            long endYear = (maxTick / ticksPerYear / yearStep + 1) * yearStep;

            for (long y = startYear; y <= endYear; y += yearStep)
            {
                float x = (float)((y * ticksPerYear - _parent._viewCenterTick) / _parent._ticksPerPixel) + size.X * 0.5f;
                if (x >= 0 && x <= size.X)
                {
                    bool isMajor = (y % (yearStep * 5) == 0);
                    float tickLen = isMajor ? 12f : 6f;
                    DrawLine(new Vector2(x, ribbonTop - 25), new Vector2(x, ribbonTop - 25 + tickLen), new Color(1f, 1f, 1f, isMajor ? 0.65f : 0.35f), 1f);
                    if (isMajor || _parent._ticksPerPixel <= 80000.0)
                    {
                        DrawString(ThemeDB.FallbackFont, new Vector2(x - 18, ribbonTop - 28), $"Y{y}", HorizontalAlignment.Left, -1, 10, new Color(1f, 0.9f, 0.4f, 0.85f));
                    }
                }
            }

            // 2. Render Sparks Civilizational Streamgraph Ribbons
            if (_parent._civStreamAlpha > 0.01f)
            {
                int slices = 70;
                float stepX = size.X / slices;
                var samplesSpan = System.Runtime.InteropServices.CollectionsMarshal.AsSpan(_parent._samples);

                for (int i = 0; i < slices; i++)
                {
                    float x0 = i * stepX;
                    float x1 = (i + 1) * stepX;

                    long tick0 = (long)(_parent._viewCenterTick + (x0 - size.X * 0.5f) * _parent._ticksPerPixel);
                    long tick1 = (long)(_parent._viewCenterTick + (x1 - size.X * 0.5f) * _parent._ticksPerPixel);

                    SynopticStreamgraphSampler.SampleRibbonBands(tick0, samplesSpan,
                        out float dw0_a, out float dw1_a, out float el0_a, out float el1_a,
                        out float gb0_a, out float gb1_a, out float hm0_a, out float hm1_a);

                    SynopticStreamgraphSampler.SampleRibbonBands(tick1, samplesSpan,
                        out float dw0_b, out float dw1_b, out float el0_b, out float el1_b,
                        out float gb0_b, out float gb1_b, out float hm0_b, out float hm1_b);

                    float centerY = ribbonTop + ribbonHeight * 0.5f;
                    float scaleY = ribbonHeight;

                    // Draw Dwarven Band
                    DrawQuad(x0, x1, centerY + dw0_a * scaleY, centerY + dw1_a * scaleY, centerY + dw0_b * scaleY, centerY + dw1_b * scaleY,
                        _colorDwarves, _parent._civStreamAlpha * _parent._timelineDimAlpha);

                    // Draw Elven Band
                    DrawQuad(x0, x1, centerY + el0_a * scaleY, centerY + el1_a * scaleY, centerY + el0_b * scaleY, centerY + el1_b * scaleY,
                        _colorElves, _parent._civStreamAlpha * _parent._timelineDimAlpha);

                    // Draw Goblin Band
                    DrawQuad(x0, x1, centerY + gb0_a * scaleY, centerY + gb1_a * scaleY, centerY + gb0_b * scaleY, centerY + gb1_b * scaleY,
                        _colorGoblins, _parent._civStreamAlpha * _parent._timelineDimAlpha);

                    // Draw Human Band
                    DrawQuad(x0, x1, centerY + hm0_a * scaleY, centerY + hm1_a * scaleY, centerY + hm0_b * scaleY, centerY + hm1_b * scaleY,
                        _colorHumans, _parent._civStreamAlpha * _parent._timelineDimAlpha);
                }
            }

            // 3. Render NPC Lifelines Layer
            if (_parent._npcLifelineAlpha > 0.01f)
            {
                float lifeAlpha = _parent._npcLifelineAlpha * _parent._timelineDimAlpha;
                // Urist McDrill Lifeline (Year 70 .. 180)
                DrawLifeline(70, 180, ribbonTop + ribbonHeight * 0.25f, new Color(1.0f, 0.85f, 0.3f, lifeAlpha), "Urist McDrill (Dwarf Hero)", size);
                // Snaga Warlord Lifeline (Year 95 .. 155)
                DrawLifeline(95, 155, ribbonTop + ribbonHeight * 0.70f, new Color(0.95f, 0.35f, 0.4f, lifeAlpha), "Snaga Ironjaw (Goblin Champion)", size);
                // Queen Domas Lifeline (Year 120 .. 210)
                DrawLifeline(120, 210, ribbonTop + ribbonHeight * 0.85f, new Color(0.4f, 0.8f, 1.0f, lifeAlpha), "Queen Domas III (Human Sovereign)", size);
            }

            // 4. Render Historical Event Pins & Labels
            for (int i = 0; i < _parent._events.Count; i++)
            {
                var ev = _parent._events[i];
                float pinX = (float)((ev.WorldTick - _parent._viewCenterTick) / _parent._ticksPerPixel) + size.X * 0.5f;

                if (pinX < -50 || pinX > size.X + 50) continue;

                float pinY = (ribbonTop + ribbonBottom) * 0.5f;
                bool isSelected = (i == _parent._selectedEventIdx);
                bool isHovered = (i == _parent._hoveredEventIdx);

                Color pinColor = isSelected ? new Color(1.0f, 0.95f, 0.2f) :
                                 isHovered  ? new Color(0.2f, 1.0f, 0.9f) :
                                              new Color(1.0f, 1.0f, 1.0f, 0.9f);

                float radius = isSelected ? 8f : isHovered ? 7f : 5f;

                // Pin line & diamond
                DrawLine(new Vector2(pinX, ribbonTop - 15), new Vector2(pinX, ribbonBottom + 15), new Color(pinColor.R, pinColor.G, pinColor.B, 0.45f), 1.5f);
                DrawCircle(new Vector2(pinX, pinY), radius, pinColor);

                // Pin Summary Tag
                string tag = $"{ev.Summary}";
                DrawString(ThemeDB.FallbackFont, new Vector2(pinX - 40, ribbonBottom + 35 + (i % 2) * 16), tag, HorizontalAlignment.Left, -1, 11, pinColor);
            }

            // 5. 60Hz MicroTick Duel Sub-Bar (When focused on Ear Duel)
            if (_parent._selectedEventIdx == 3)
            {
                float barY = ribbonBottom + 70;
                DrawRect(new Rect2(size.X * 0.25f, barY, size.X * 0.5f, 26), new Color(0.08f, 0.12f, 0.18f, 0.92f));
                var rMin = new Vector2(size.X * 0.25f, barY);
                var rMax = new Vector2(size.X * 0.75f, barY + 26);
                var borderPts = new Vector2[]
                {
                    rMin,
                    new Vector2(rMax.X, rMin.Y),
                    rMax,
                    new Vector2(rMin.X, rMax.Y),
                    rMin
                };
                DrawPolyline(borderPts, new Color(1.0f, 0.85f, 0.0f, 0.8f), 1.5f);

                float t = (_parent._currentMicroTick - BattleStartTick) / (float)(BattleEndTick - BattleStartTick);
                float progressX = size.X * 0.25f + (size.X * 0.5f) * t;
                DrawLine(new Vector2(progressX, barY), new Vector2(progressX, barY + 26), new Color(1f, 0.2f, 0.2f), 3f);

                string microStr = $"60Hz BATTLE MICRO-TICK: {_parent._currentMicroTick:N0} / {BattleEndTick:N0}  [Pivotal Action: Snaga severs Urist's Ear]";
                DrawString(ThemeDB.FallbackFont, new Vector2(size.X * 0.25f + 15, barY + 18), microStr, HorizontalAlignment.Left, -1, 11, new Color(1f, 1f, 1f));
            }
        }

        private void DrawLifeline(long startYear, long endYear, float y, Color col, string label, Vector2 size)
        {
            const long ticksPerYear = 403200;
            long startTick = startYear * ticksPerYear;
            long endTick = endYear * ticksPerYear;

            float x0 = (float)((startTick - _parent._viewCenterTick) / _parent._ticksPerPixel) + size.X * 0.5f;
            float x1 = (float)((endTick   - _parent._viewCenterTick) / _parent._ticksPerPixel) + size.X * 0.5f;

            if (x1 < 0 || x0 > size.X) return;

            DrawLine(new Vector2(x0, y), new Vector2(x1, y), col, 3.0f);
            DrawCircle(new Vector2(x0, y), 3.5f, col);
            DrawCircle(new Vector2(x1, y), 3.5f, col);
            DrawString(ThemeDB.FallbackFont, new Vector2(x0 + 8, y - 4), label, HorizontalAlignment.Left, -1, 10, col);
        }

        private void DrawQuad(float x0, float x1, float y0_a, float y1_a, float y0_b, float y1_b, Color col, float alpha)
        {
            var poly = new Vector2[]
            {
                new(x0, y0_a),
                new(x1, y0_b),
                new(x1, y1_b),
                new(x0, y1_a)
            };
            DrawColoredPolygon(poly, new Color(col.R, col.G, col.B, col.A * alpha));
        }
    }
}
