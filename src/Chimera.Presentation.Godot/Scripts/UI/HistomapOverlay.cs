using System;
using System.Collections.Generic;
using Chimera.Core.Macro.Anatomy;
using Chimera.Core.Macro.History;
using Chimera.Presentation.Godot.Voxel;
using Godot;

namespace Chimera.Presentation.Godot.UI;

/// <summary>
/// Interactive Post-Seed Giant Timeline (Sparks Synoptic Histomap) + Person Picker
/// + Live 3D Oblivion/Cyberpunk-Style Character Creator Turntable.
/// </summary>
public partial class HistomapOverlay : CanvasLayer
{
    public event Action<HistoricalPersonCandidate>? PossessHistoricalFigureRequested;
    public event Action<CustomCharacterProfile>? CreateCustomCharacterRequested;
    public event Action? QuickJumpTestSeedRequested;

    public readonly record struct CustomCharacterProfile(
        string Name,
        string Race,
        string Sex,
        float BrowRidge,
        float NoseBridge,
        float JawWidth,
        float Cheekbones,
        float EarPoint,
        float Stature,
        float Muscularity,
        float Age);

    private PanelContainer _rootPanel = null!;
    private Label _lodLabel = null!;
    private Label _statusLabel = null!;
    private HistomapCanvas _canvas = null!;
    private ItemList _peopleList = null!;
    private Label _selectedBioLabel = null!;
    private Button _possessBtn = null!;

    // Live 3D Character Turntable Preview
    private CharacterPreviewControl _previewControl = null!;

    // Custom Character Creator controls
    private LineEdit _nameEdit = null!;
    private OptionButton _raceOption = null!;
    private OptionButton _sexOption = null!;
    private readonly Dictionary<string, HSlider> _morphSliders = new();

    private SynopticStreamSample[] _samples = Array.Empty<SynopticStreamSample>();
    private HistoricalPersonCandidate[] _candidates = Array.Empty<HistoricalPersonCandidate>();
    private ProceduralHistoricalChronicleGenerator? _generator;
    private int _selectedIndex = -1;
    private int _spanYears = 2000;
    private ulong _worldSeed = 3249654UL;
    private bool _suppressPreviewUpdate;

    public bool IsOpen => _rootPanel != null && _rootPanel.Visible;

    public override void _Ready()
    {
        Layer = 40;
        ProcessMode = ProcessModeEnum.Always;
        BuildUi();
        _rootPanel.Visible = false;
    }

    public void Populate(
        ProceduralHistoricalChronicleGenerator generator,
        ulong worldSeed,
        int spanYears)
    {
        _generator = generator;
        _worldSeed = worldSeed;
        _spanYears = Math.Max(1, spanYears);

        var sampleBuf = new SynopticStreamSample[Math.Max(16, generator.CenturiesPerLineage)];
        int sCount = SynopticHistomapProjector.BuildStreamSamples(generator, sampleBuf);
        _samples = sampleBuf[..sCount];

        var candBuf = new HistoricalPersonCandidate[64];
        int cCount = SynopticHistomapProjector.ExtractPersonCandidates(generator, worldSeed, candBuf);
        _candidates = candBuf[..cCount];

        _canvas?.SetData(_samples, _candidates, _spanYears);
        RefreshPeopleList();
        UpdateLivePreviewFromSliders();

        var forecast = SynopticHistomapProjector.LookaheadQuery(generator, 0);
        if (_statusLabel != null)
            _statusLabel.Text = $"Seed {worldSeed} | {_spanYears} Years | {_candidates.Length} Historical Figures | Forecast: {forecast.Summary}";
    }

    public void ShowOverlay()
    {
        if (_rootPanel == null) return;
        _rootPanel.Visible = true;
        Input.MouseMode = Input.MouseModeEnum.Visible;
        _canvas?.QueueRedraw();
        UpdateLivePreviewFromSliders();
    }

    public void HideOverlay()
    {
        if (_rootPanel == null) return;
        _rootPanel.Visible = false;
    }

    public void ToggleOverlay()
    {
        if (IsOpen) HideOverlay();
        else ShowOverlay();
    }

    private void RefreshPeopleList()
    {
        if (_peopleList == null) return;
        _peopleList.Clear();
        for (int i = 0; i < _candidates.Length; i++)
        {
            ref readonly var c = ref _candidates[i];
            string race = SpeciesName(c.SpeciesId);
            string tag = c.IsLiving != 0 ? "LIVE" : $"Yr {c.ActiveYear}";
            _peopleList.AddItem($"[{tag}] {c.Name} ({race}) — {c.RoleTitle}");
        }
        if (_candidates.Length > 0)
        {
            _peopleList.Select(0);
            OnPersonSelected(0);
        }
    }

    private void OnPersonSelected(long index)
    {
        int idx = (int)index;
        if (idx < 0 || idx >= _candidates.Length) return;
        _selectedIndex = idx;
        ref readonly var c = ref _candidates[idx];
        var era = _generator != null
            ? SynopticHistomapProjector.ReconstructEraAtYear(_generator, _worldSeed, c.ActiveYear)
            : default;
        _selectedBioLabel.Text =
            $"Name: {c.Name}\n" +
            $"Race: {SpeciesName(c.SpeciesId)} | {c.RoleTitle}\n" +
            $"Active Year: {c.ActiveYear} ({era.EraAgeLabel}) | Dominant: {era.DominantCivName}\n" +
            $"Era State: {era.ActiveCivilizations} Civs, {era.LivingSpires} Spires, {era.ForgedArtifacts} Artifacts | Realm Pos: ({c.LocationX}, {c.LocationY}, {c.LocationZ})";
        _possessBtn.Disabled = false;
        _canvas?.SetSelectedIndex(idx);

        // Preview the selected historical figure in the 3D turntable!
        var race = c.SpeciesId switch
        {
            0 => HumanoidRace.Dwarf,
            1 => HumanoidRace.Elf,
            2 => HumanoidRace.Goblin,
            3 => HumanoidRace.Human,
            _ => HumanoidRace.Giant
        };
        var sex = (c.GenomeSeed & 1UL) == 0 ? BiologicalSex.Male : BiologicalSex.Female;
        var w = HumanoidAppearanceProjector.ProjectFromSeed(_worldSeed, c.GenomeSeed, race, sex);
        _previewControl?.ApplyMorphs(in w);
    }

    private void OnRaceOrSexChanged(long _)
    {
        if (_suppressPreviewUpdate || _raceOption == null || _sexOption == null) return;
        var race = HumanoidAppearanceProjector.ParseRace(_raceOption.GetItemText(_raceOption.Selected));
        var sex = HumanoidAppearanceProjector.ParseSex(_sexOption.GetItemText(_sexOption.Selected));
        var baseW = HumanoidAppearanceProjector.ProjectFromSeed(_worldSeed, (ulong)(_nameEdit?.Text?.GetHashCode() ?? 1), race, sex);

        _suppressPreviewUpdate = true;
        if (_morphSliders.TryGetValue("BrowRidge", out var s0)) s0.Value = baseW.BrowRidge;
        if (_morphSliders.TryGetValue("NoseBridge", out var s1)) s1.Value = baseW.NoseBridge;
        if (_morphSliders.TryGetValue("JawWidth", out var s2)) s2.Value = baseW.JawWidth;
        if (_morphSliders.TryGetValue("Cheekbones", out var s3)) s3.Value = baseW.Cheekbones;
        if (_morphSliders.TryGetValue("EarPoint", out var s4)) s4.Value = baseW.EarPoint;
        if (_morphSliders.TryGetValue("Stature", out var s5)) s5.Value = baseW.Stature;
        if (_morphSliders.TryGetValue("Muscularity", out var s6)) s6.Value = baseW.Muscularity;
        if (_morphSliders.TryGetValue("Age", out var s7)) s7.Value = baseW.Age;
        _suppressPreviewUpdate = false;

        UpdateLivePreviewFromSliders();
    }

    private void UpdateLivePreviewFromSliders()
    {
        if (_suppressPreviewUpdate || _previewControl == null || _raceOption == null || _sexOption == null) return;
        var race = HumanoidAppearanceProjector.ParseRace(_raceOption.GetItemText(_raceOption.Selected));
        var sex = HumanoidAppearanceProjector.ParseSex(_sexOption.GetItemText(_sexOption.Selected));
        var baseW = HumanoidAppearanceProjector.ProjectFromSeed(_worldSeed, 1UL, race, sex);

        float stature = (float)_morphSliders["Stature"].Value;
        var weights = new HumanoidMorphWeights(
            race, sex,
            browRidge: (float)_morphSliders["BrowRidge"].Value,
            noseBridge: (float)_morphSliders["NoseBridge"].Value,
            jawWidth: (float)_morphSliders["JawWidth"].Value,
            cheekbones: (float)_morphSliders["Cheekbones"].Value,
            earPoint: (float)_morphSliders["EarPoint"].Value,
            stature: stature,
            muscularity: (float)_morphSliders["Muscularity"].Value,
            age: (float)_morphSliders["Age"].Value,
            heightMeters: baseW.HeightMeters + stature * 0.25f,
            shoulderScale: baseW.ShoulderScale,
            hipScale: baseW.HipScale);

        _previewControl.ApplyMorphs(in weights);
    }

    private void BuildUi()
    {
        _rootPanel = new PanelContainer
        {
            AnchorLeft = 0.0f,
            AnchorRight = 1.0f,
            AnchorTop = 0.0f,
            AnchorBottom = 1.0f,
            OffsetLeft = 0.0f,
            OffsetRight = 0.0f,
            OffsetTop = 0.0f,
            OffsetBottom = 0.0f,
            MouseFilter = Control.MouseFilterEnum.Stop
        };
        var style = new StyleBoxFlat
        {
            BgColor = new Color(0.06f, 0.07f, 0.09f, 1.0f),
            BorderColor = new Color(0.75f, 0.60f, 0.28f, 1.0f),
            BorderWidthLeft = 2,
            BorderWidthRight = 2,
            BorderWidthTop = 2,
            BorderWidthBottom = 2,
            ContentMarginLeft = 14,
            ContentMarginRight = 14,
            ContentMarginTop = 10,
            ContentMarginBottom = 10
        };
        _rootPanel.AddThemeStyleboxOverride("panel", style);
        AddChild(_rootPanel);

        var outerVbox = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, SizeFlagsVertical = Control.SizeFlags.ExpandFill };
        _rootPanel.AddChild(outerVbox);

        // Header
        var header = new HBoxContainer();
        outerVbox.AddChild(header);

        var title = new Label
        {
            Text = "SYNOPTIC HISTOMAP — 2,000+ YEAR GIANT TIMELINE & CHARACTER STUDIO",
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill
        };
        title.AddThemeColorOverride("font_color", new Color(0.95f, 0.82f, 0.45f));
        header.AddChild(title);

        _lodLabel = new Label { Text = "[LOD 0: Millennium | Wheel: Zoom | Drag: Pan]" };
        _lodLabel.AddThemeColorOverride("font_color", new Color(0.65f, 0.85f, 1.0f));
        header.AddChild(_lodLabel);

        var closeBtn = new Button { Text = "Quick Jump: Test Seed Default [H]" };
        closeBtn.Pressed += () =>
        {
            HideOverlay();
            QuickJumpTestSeedRequested?.Invoke();
        };
        header.AddChild(closeBtn);

        _statusLabel = new Label { Text = "Generating timeline..." };
        _statusLabel.AddThemeColorOverride("font_color", new Color(0.75f, 0.78f, 0.82f));
        outerVbox.AddChild(_statusLabel);

        // Main Split: Left = Streamgraph + People List, Center = Live 3D Turntable, Right = Sliders
        var bodyHbox = new HBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, SizeFlagsVertical = Control.SizeFlags.ExpandFill };
        outerVbox.AddChild(bodyHbox);

        var leftVbox = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, SizeFlagsVertical = Control.SizeFlags.ExpandFill, SizeFlagsStretchRatio = 1.35f };
        bodyHbox.AddChild(leftVbox);

        _canvas = new HistomapCanvas
        {
            CustomMinimumSize = new Vector2(460, 260),
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            SizeFlagsVertical = Control.SizeFlags.ExpandFill,
            SizeFlagsStretchRatio = 1.25f
        };
        _canvas.LodChanged += text => { if (_lodLabel != null) _lodLabel.Text = text; };
        _canvas.CandidateClicked += idx => { _peopleList.Select(idx); OnPersonSelected(idx); };
        leftVbox.AddChild(_canvas);

        leftVbox.AddChild(new Label { Text = "Historical Figures & Lineages (Click to Inspect / Possess):" });

        _peopleList = new ItemList { CustomMinimumSize = new Vector2(360, 150), SizeFlagsVertical = Control.SizeFlags.ExpandFill };
        _peopleList.ItemSelected += OnPersonSelected;
        leftVbox.AddChild(_peopleList);

        _selectedBioLabel = new Label { Text = "Select a figure on the timeline...", AutowrapMode = TextServer.AutowrapMode.Word };
        leftVbox.AddChild(_selectedBioLabel);

        _possessBtn = new Button { Text = "Possess Selected Figure & Enter World", Disabled = true };
        _possessBtn.Pressed += () =>
        {
            if (_selectedIndex >= 0 && _selectedIndex < _candidates.Length)
            {
                PossessHistoricalFigureRequested?.Invoke(_candidates[_selectedIndex]);
                HideOverlay();
            }
        };
        leftVbox.AddChild(_possessBtn);

        // Center Column: Oblivion/Cyberpunk-Style Live 3D Character Turntable
        var centerVbox = new VBoxContainer { CustomMinimumSize = new Vector2(300, 0), SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, SizeFlagsVertical = Control.SizeFlags.ExpandFill, SizeFlagsStretchRatio = 1.0f };
        bodyHbox.AddChild(centerVbox);

        var previewHeader = new Label { Text = "3D CHARACTER PREVIEW (Drag: Orbit | Wheel: Zoom Face/Body)" };
        previewHeader.AddThemeColorOverride("font_color", new Color(0.65f, 0.85f, 1.0f));
        centerVbox.AddChild(previewHeader);

        _previewControl = new CharacterPreviewControl
        {
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            SizeFlagsVertical = Control.SizeFlags.ExpandFill
        };
        centerVbox.AddChild(_previewControl);

        // Right Column: Custom Character Creator Sliders
        var rightVbox = new VBoxContainer { CustomMinimumSize = new Vector2(320, 0), SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, SizeFlagsVertical = Control.SizeFlags.ExpandFill, SizeFlagsStretchRatio = 0.95f };
        bodyHbox.AddChild(rightVbox);

        var creatorTitle = new Label { Text = "CUSTOM CHARACTER CREATOR" };
        creatorTitle.AddThemeColorOverride("font_color", new Color(0.95f, 0.82f, 0.45f));
        rightVbox.AddChild(creatorTitle);

        var nameRow = new HBoxContainer();
        nameRow.AddChild(new Label { Text = "Name:", CustomMinimumSize = new Vector2(85, 0) });
        _nameEdit = new LineEdit { Text = "Urist Chimera", SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        nameRow.AddChild(_nameEdit);
        rightVbox.AddChild(nameRow);

        var raceRow = new HBoxContainer();
        raceRow.AddChild(new Label { Text = "Race:", CustomMinimumSize = new Vector2(85, 0) });
        _raceOption = new OptionButton { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        foreach (var r in new[] { "Human", "Elf", "Dwarf", "Goblin", "Giant" }) _raceOption.AddItem(r);
        _raceOption.ItemSelected += OnRaceOrSexChanged;
        raceRow.AddChild(_raceOption);
        rightVbox.AddChild(raceRow);

        var sexRow = new HBoxContainer();
        sexRow.AddChild(new Label { Text = "Sex:", CustomMinimumSize = new Vector2(85, 0) });
        _sexOption = new OptionButton { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        _sexOption.AddItem("Male");
        _sexOption.AddItem("Female");
        _sexOption.ItemSelected += OnRaceOrSexChanged;
        sexRow.AddChild(_sexOption);
        rightVbox.AddChild(sexRow);

        foreach (var morph in new[] { "BrowRidge", "NoseBridge", "JawWidth", "Cheekbones", "EarPoint", "Stature", "Muscularity", "Age" })
        {
            var row = new HBoxContainer();
            row.AddChild(new Label { Text = morph, CustomMinimumSize = new Vector2(95, 0) });
            var slider = new HSlider { MinValue = -1.0, MaxValue = 1.0, Step = 0.05, Value = 0.0, SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
            slider.ValueChanged += _ => UpdateLivePreviewFromSliders();
            row.AddChild(slider);
            rightVbox.AddChild(row);
            _morphSliders[morph] = slider;
        }

        var createBtn = new Button { Text = "Create Character & Enter World" };
        createBtn.Pressed += () =>
        {
            var profile = new CustomCharacterProfile(
                Name: string.IsNullOrWhiteSpace(_nameEdit.Text) ? "Wanderer" : _nameEdit.Text.Trim(),
                Race: _raceOption.GetItemText(_raceOption.Selected),
                Sex: _sexOption.GetItemText(_sexOption.Selected),
                BrowRidge: (float)_morphSliders["BrowRidge"].Value,
                NoseBridge: (float)_morphSliders["NoseBridge"].Value,
                JawWidth: (float)_morphSliders["JawWidth"].Value,
                Cheekbones: (float)_morphSliders["Cheekbones"].Value,
                EarPoint: (float)_morphSliders["EarPoint"].Value,
                Stature: (float)_morphSliders["Stature"].Value,
                Muscularity: (float)_morphSliders["Muscularity"].Value,
                Age: (float)_morphSliders["Age"].Value);
            CreateCustomCharacterRequested?.Invoke(profile);
            HideOverlay();
        };
        rightVbox.AddChild(createBtn);
    }

    private static string SpeciesName(byte speciesId) => speciesId switch
    {
        0 => "Dwarf",
        1 => "Elf",
        2 => "Goblin",
        3 => "Human",
        _ => "Giant"
    };

    /// <summary>
    /// Live 3D Studio SubViewport Turntable for Oblivion/Cyberpunk-style character editing.
    /// </summary>
    private partial class CharacterPreviewControl : SubViewportContainer
    {
        private SubViewport _viewport = null!;
        private Camera3D _cam = null!;
        private Node3D _rigRoot = null!;
        private MeshInstance3D? _humanoidMesh;
        private StandardMaterial3D _skinMat = null!;
        private MeshInstance3D? _pedestalMesh;

        private float _yaw = 0.28f;
        private float _pitch = -0.08f;
        private float _dist = 2.25f;
        private float _targetY = 1.05f;
        private bool _orbiting;

        public override void _Ready()
        {
            Stretch = true;
            _viewport = new SubViewport { OwnWorld3D = true, TransparentBg = false, RenderTargetUpdateMode = SubViewport.UpdateMode.Always };
            AddChild(_viewport);

            var env = new WorldEnvironment
            {
                Environment = new global::Godot.Environment
                {
                    BackgroundMode = global::Godot.Environment.BGMode.Color,
                    BackgroundColor = new Color(0.06f, 0.08f, 0.12f),
                    AmbientLightSource = global::Godot.Environment.AmbientSource.Color,
                    AmbientLightColor = new Color(0.45f, 0.48f, 0.54f),
                    AmbientLightEnergy = 1.1f
                }
            };
            _viewport.AddChild(env);

            var keyLight = new DirectionalLight3D { LightEnergy = 1.8f, RotationDegrees = new Vector3(-35, 35, 0) };
            var rimLight = new DirectionalLight3D { LightEnergy = 0.9f, LightColor = new Color(0.65f, 0.82f, 1.0f), RotationDegrees = new Vector3(15, -145, 0) };
            _viewport.AddChild(keyLight);
            _viewport.AddChild(rimLight);

            _cam = new Camera3D { Fov = 38f };
            _viewport.AddChild(_cam);

            _rigRoot = new Node3D();
            _viewport.AddChild(_rigRoot);

            var humanoidNode = Cc0PbrAssetLibrary.InstantiateHumanoid(out _humanoidMesh, out _skinMat);
            if (humanoidNode != null)
            {
                _rigRoot.AddChild(humanoidNode);
            }

            // AmbientCG Wood066 PBR turntable pedestal
            var pedestalMat = Cc0PbrAssetLibrary.LoadAmbientCgMaterial("Wood066", new Color(0.55f, 0.42f, 0.30f), 0.0f, 0.78f);
            _pedestalMesh = new MeshInstance3D
            {
                Mesh = BuildProceduralTurntableDiscMesh(topRadius: 0.55f, bottomRadius: 0.62f, height: 0.08f, radialSegments: 24),
                Position = new Vector3(0, -0.04f, 0),
                MaterialOverride = pedestalMat
            };
            _viewport.AddChild(_pedestalMesh);

            UpdateCamera();
        }

        public void ApplyMorphs(in HumanoidMorphWeights w)
        {
            if (_rigRoot == null) return;

            _skinMat.AlbedoColor = w.Race switch
            {
                HumanoidRace.Elf => new Color(0.92f, 0.85f, 0.76f),
                HumanoidRace.Dwarf => new Color(0.84f, 0.64f, 0.50f),
                HumanoidRace.Goblin => new Color(0.45f, 0.64f, 0.36f),
                HumanoidRace.Giant => new Color(0.70f, 0.68f, 0.72f),
                _ => new Color(0.86f, 0.69f, 0.56f)
            };

            if (_humanoidMesh != null)
            {
                HumanoidMorphPresenter.ApplyToMesh(_humanoidMesh, _rigRoot, in w);
            }

            float yScale = w.HeightMeters / 1.75f;
            _targetY = 1.05f * yScale;
            UpdateCamera();
        }

        public override void _GuiInput(InputEvent @event)
        {
            if (@event is InputEventMouseButton mb)
            {
                if (mb.ButtonIndex == MouseButton.Left) _orbiting = mb.Pressed;
                else if (mb.ButtonIndex == MouseButton.WheelUp && mb.Pressed) { _dist = Math.Clamp(_dist - 0.18f, 0.75f, 4.0f); UpdateCamera(); }
                else if (mb.ButtonIndex == MouseButton.WheelDown && mb.Pressed) { _dist = Math.Clamp(_dist + 0.18f, 0.75f, 4.0f); UpdateCamera(); }
            }
            else if (@event is InputEventMouseMotion mm && _orbiting)
            {
                _yaw -= mm.Relative.X * 0.012f;
                _pitch = Math.Clamp(_pitch - mm.Relative.Y * 0.012f, -0.7f, 0.6f);
                UpdateCamera();
            }
        }

        private void UpdateCamera()
        {
            if (_cam == null) return;
            var target = new Vector3(0, _targetY, 0);
            var offset = new Vector3(
                MathF.Sin(_yaw) * MathF.Cos(_pitch),
                MathF.Sin(_pitch),
                MathF.Cos(_yaw) * MathF.Cos(_pitch)) * _dist;
            _cam.Position = target + offset;
            _cam.LookAt(target, Vector3.Up);
        }

        private static ArrayMesh BuildProceduralTurntableDiscMesh(float topRadius, float bottomRadius, float height, int radialSegments)
        {
            var st = new SurfaceTool();
            st.Begin(Mesh.PrimitiveType.Triangles);
            float halfH = height * 0.5f;
            var topCenter = new Vector3(0f, halfH, 0f);
            var botCenter = new Vector3(0f, -halfH, 0f);

            for (int i = 0; i < radialSegments; i++)
            {
                float a0 = 2.0f * MathF.PI * i / radialSegments;
                float a1 = 2.0f * MathF.PI * (i + 1) / radialSegments;
                float c0 = MathF.Cos(a0), s0 = MathF.Sin(a0);
                float c1 = MathF.Cos(a1), s1 = MathF.Sin(a1);

                var t0 = new Vector3(c0 * topRadius, halfH, s0 * topRadius);
                var t1 = new Vector3(c1 * topRadius, halfH, s1 * topRadius);
                var b0 = new Vector3(c0 * bottomRadius, -halfH, s0 * bottomRadius);
                var b1 = new Vector3(c1 * bottomRadius, -halfH, s1 * bottomRadius);

                // Top cap (CW viewed from +Y)
                st.SetNormal(Vector3.Up); st.AddVertex(topCenter);
                st.SetNormal(Vector3.Up); st.AddVertex(t0);
                st.SetNormal(Vector3.Up); st.AddVertex(t1);

                // Bottom cap (CW viewed from -Y)
                st.SetNormal(Vector3.Down); st.AddVertex(botCenter);
                st.SetNormal(Vector3.Down); st.AddVertex(b1);
                st.SetNormal(Vector3.Down); st.AddVertex(b0);

                // Side wall (CW outward)
                Vector3 n0 = new Vector3(c0, 0f, s0).Normalized();
                Vector3 n1 = new Vector3(c1, 0f, s1).Normalized();
                st.SetNormal(n0); st.AddVertex(t0);
                st.SetNormal(n0); st.AddVertex(b0);
                st.SetNormal(n1); st.AddVertex(b1);

                st.SetNormal(n0); st.AddVertex(t0);
                st.SetNormal(n1); st.AddVertex(b1);
                st.SetNormal(n1); st.AddVertex(t1);
            }

            return st.Commit();
        }
    }

    private partial class HistomapCanvas : Control
    {
        public event Action<string>? LodChanged;
        public event Action<int>? CandidateClicked;

        private SynopticStreamSample[] _samples = Array.Empty<SynopticStreamSample>();
        private HistoricalPersonCandidate[] _candidates = Array.Empty<HistoricalPersonCandidate>();
        private int _spanYears = 2000;
        private int _selectedIndex = -1;
        private float _zoom = 1.0f;
        private float _panNorm = 0.0f;
        private bool _dragging;

        public void SetData(SynopticStreamSample[] samples, HistoricalPersonCandidate[] candidates, int spanYears)
        {
            _samples = samples;
            _candidates = candidates;
            _spanYears = Math.Max(1, spanYears);
            QueueRedraw();
        }

        public void SetSelectedIndex(int idx)
        {
            _selectedIndex = idx;
            QueueRedraw();
        }

        public override void _GuiInput(InputEvent @event)
        {
            if (@event is InputEventMouseButton mb)
            {
                if (mb.ButtonIndex == MouseButton.WheelUp && mb.Pressed)
                {
                    _zoom = Math.Clamp(_zoom * 1.25f, 1.0f, 32.0f);
                    EmitLod();
                    QueueRedraw();
                }
                else if (mb.ButtonIndex == MouseButton.WheelDown && mb.Pressed)
                {
                    _zoom = Math.Clamp(_zoom / 1.25f, 1.0f, 32.0f);
                    EmitLod();
                    QueueRedraw();
                }
                else if (mb.ButtonIndex == MouseButton.Left)
                {
                    _dragging = mb.Pressed;
                    if (mb.Pressed) TryPickCandidate(mb.Position);
                }
            }
            else if (@event is InputEventMouseMotion mm && _dragging && Size.X > 1f)
            {
                _panNorm = Math.Clamp(_panNorm - (mm.Relative.X / Size.X) / _zoom, 0.0f, Math.Max(0.0f, 1.0f - 1.0f / _zoom));
                QueueRedraw();
            }
        }

        private void EmitLod()
        {
            string lod = _zoom switch
            {
                < 2.0f => "[LOD 0: Millennium | Wheel: Zoom | Drag: Pan]",
                < 6.0f => "[LOD 1: Century / Dynastic | Wheel: Zoom | Drag: Pan]",
                < 16.0f => "[LOD 2: Annual / Lifelines | Wheel: Zoom | Drag: Pan]",
                _ => "[LOD 3: Single-Day 60Hz Micro-View | Wheel: Zoom | Drag: Pan]"
            };
            LodChanged?.Invoke(lod);
        }

        private void TryPickCandidate(Vector2 pos)
        {
            if (_candidates.Length == 0 || Size.X <= 1f) return;
            float bestDist = 18.0f;
            int bestIdx = -1;
            for (int i = 0; i < _candidates.Length; i++)
            {
                float normX = ((float)_candidates[i].ActiveYear / _spanYears - _panNorm) * _zoom;
                float px = normX * Size.X;
                float py = 40f + (i % 5) * ((Size.Y - 80f) / 5f);
                float d = pos.DistanceTo(new Vector2(px, py));
                if (d < bestDist) { bestDist = d; bestIdx = i; }
            }
            if (bestIdx >= 0) CandidateClicked?.Invoke(bestIdx);
        }

        public override void _Draw()
        {
            DrawRect(new Rect2(Vector2.Zero, Size), new Color(0.04f, 0.05f, 0.07f));
            if (_samples.Length == 0 || Size.X <= 4f || Size.Y <= 4f) return;

            const int segments = 64;
            long maxTick = _samples[^1].WorldTick;
            float midY = Size.Y * 0.5f;
            float amp = Size.Y * 0.85f;

            var dwPts = new Vector2[(segments + 1) * 2];
            var elPts = new Vector2[(segments + 1) * 2];
            var gbPts = new Vector2[(segments + 1) * 2];
            var hmPts = new Vector2[(segments + 1) * 2];

            for (int i = 0; i <= segments; i++)
            {
                float u = (float)i / segments;
                float worldNorm = Math.Clamp(_panNorm + u / _zoom, 0.0f, 1.0f);
                long tick = (long)(worldNorm * maxTick);
                SynopticStreamgraphSampler.SampleRibbonBands(
                    tick, _samples,
                    out float dw0, out float dw1,
                    out float el0, out float el1,
                    out float gb0, out float gb1,
                    out float hm0, out float hm1);

                float x = u * Size.X;
                int top = i;
                int bot = (segments + 1) * 2 - 1 - i;

                dwPts[top] = new Vector2(x, midY + dw0 * amp); dwPts[bot] = new Vector2(x, midY + dw1 * amp);
                elPts[top] = new Vector2(x, midY + el0 * amp); elPts[bot] = new Vector2(x, midY + el1 * amp);
                gbPts[top] = new Vector2(x, midY + gb0 * amp); gbPts[bot] = new Vector2(x, midY + gb1 * amp);
                hmPts[top] = new Vector2(x, midY + hm0 * amp); hmPts[bot] = new Vector2(x, midY + hm1 * amp);
            }

            DrawColoredPolygon(dwPts, new Color(0.76f, 0.52f, 0.18f, 0.78f)); // Dwarven Amber
            DrawColoredPolygon(elPts, new Color(0.20f, 0.65f, 0.38f, 0.78f)); // Elven Emerald
            DrawColoredPolygon(gbPts, new Color(0.72f, 0.22f, 0.24f, 0.78f)); // Goblin Crimson
            DrawColoredPolygon(hmPts, new Color(0.25f, 0.48f, 0.80f, 0.78f)); // Human Cobalt

            for (int i = 0; i < _candidates.Length; i++)
            {
                float normX = ((float)_candidates[i].ActiveYear / _spanYears - _panNorm) * _zoom;
                if (normX < 0f || normX > 1f) continue;
                float px = normX * Size.X;
                float py = 40f + (i % 5) * ((Size.Y - 80f) / 5f);
                bool sel = i == _selectedIndex;
                DrawCircle(new Vector2(px, py), sel ? 7f : 4.5f, sel ? new Color(1f, 0.95f, 0.4f) : Colors.White);
            }
        }
    }
}
