using System;
using Godot;
using Chimera.Staging.MagicSliders;

namespace Chimera.Presentation.Godot.Magic;

/// <summary>
/// Interactive Vector-Lattice Spellcrafting Matrix UI with Live GPU SubViewport Proof.
/// Provides continuous physical dials for Source, Substance Core, Vector Dynamics,
/// Thermodynamic Enthalpy, Area of Effect, and Voxel Invariant Modulations.
/// Evaluates authentic 0-byte GC tensor physics with real-time in-UI 3D preview.
/// </summary>
public partial class SpellcraftingMatrixModal : Control
{
    private SpellTensorDescriptor _workingTensor;
    private ArcaneHotbarController? _arcaneController;

    // UI Nodes
    private PanelContainer _backgroundPanel = null!;
    private OptionButton _sourceOption = null!;
    private OptionButton _substanceOption = null!;
    private OptionButton _vectorShapeOption = null!;

    private HSlider _massFlowSlider = null!;
    private Label _massFlowValLabel = null!;

    private HSlider _velocitySlider = null!;
    private Label _velocityValLabel = null!;

    private HSlider _dispersionSlider = null!;
    private Label _dispersionValLabel = null!;

    private HSlider _aoeSlider = null!;
    private Label _aoeValLabel = null!;

    private HSlider _temperatureSlider = null!;
    private Label _temperatureValLabel = null!;

    private HSlider _frictionSlider = null!;
    private Label _frictionValLabel = null!;

    private HSlider _brittlenessSlider = null!;
    private Label _brittlenessValLabel = null!;

    private HSlider _gravitySlider = null!;
    private Label _gravityValLabel = null!;

    private HSlider _cascadeSlider = null!;
    private Label _cascadeValLabel = null!;

    private HSlider _overpressureSlider = null!;
    private Label _overpressureValLabel = null!;

    private OptionButton _targetHotbarSlotOption = null!;
    private LineEdit _spellNameInput = null!;
    private Label _telemetryReadoutLabel = null!;

    // 3D Preview SubViewport
    private SubViewport _subViewport = null!;
    private SubViewportContainer _viewportContainer = null!;
    private Node3D _previewWorld = null!;
    private MeshInstance3D _previewBeamMesh = null!;
    private StandardMaterial3D _previewMaterial = null!;
    private OmniLight3D _previewLight = null!;
    private UniversalArcaneParticleEmitter? _previewParticles;

    public event Action<int, string, SpellTensorDescriptor>? OnSpellSavedToSlot;

    public override void _Ready()
    {
        _workingTensor = SpellTensorDescriptor.CreateDefaultWaterJet();
        BuildModalUI();
        BuildSubViewportPreview();
        UpdateAllValuesFromTensor();
        Visible = false;
    }

    public void ConnectArcaneController(ArcaneHotbarController controller)
    {
        _arcaneController = controller;
    }

    public void OpenForSlot(int slotIndex, in SpellTensorDescriptor currentTensor, string spellName)
    {
        _workingTensor = currentTensor;
        _spellNameInput.Text = spellName;
        _targetHotbarSlotOption.Selected = Math.Clamp(slotIndex, 0, 8);
        UpdateAllValuesFromTensor();
        Visible = true;
    }

    public void CloseModal()
    {
        Visible = false;
    }

    private void BuildModalUI()
    {
        AnchorLeft = 0f;
        AnchorRight = 1f;
        AnchorTop = 0f;
        AnchorBottom = 1f;

        // Modal darkening backdrop
        var backdrop = new ColorRect
        {
            AnchorLeft = 0f, AnchorRight = 1f,
            AnchorTop = 0f, AnchorBottom = 1f,
            Color = new Color(0.02f, 0.02f, 0.05f, 0.75f)
        };
        AddChild(backdrop);

        _backgroundPanel = new PanelContainer
        {
            AnchorLeft = 0.5f, AnchorRight = 0.5f,
            AnchorTop = 0.5f, AnchorBottom = 0.5f,
            OffsetLeft = -460f, OffsetRight = 460f,
            OffsetTop = -300f, OffsetBottom = 300f
        };

        var panelStyle = new StyleBoxFlat
        {
            BgColor = new Color(0.07f, 0.06f, 0.14f, 0.98f),
            BorderWidthBottom = 2, BorderWidthLeft = 2,
            BorderWidthRight = 2, BorderWidthTop = 2,
            BorderColor = new Color(0.70f, 0.40f, 1.0f, 0.95f),
            CornerRadiusBottomLeft = 8, CornerRadiusBottomRight = 8,
            CornerRadiusTopLeft = 8, CornerRadiusTopRight = 8
        };
        _backgroundPanel.AddThemeStyleboxOverride("panel", panelStyle);
        AddChild(_backgroundPanel);

        var mainHBox = new HBoxContainer
        {
            AnchorLeft = 0f, AnchorRight = 1f,
            AnchorTop = 0f, AnchorBottom = 1f
        };
        mainHBox.AddThemeConstantOverride("separation", 16);
        _backgroundPanel.AddChild(mainHBox);

        // Left Controls Column (Sliders & Dials)
        var leftCol = new VBoxContainer
        {
            CustomMinimumSize = new Vector2(480, 0),
            SizeFlagsHorizontal = SizeFlags.ExpandFill
        };
        mainHBox.AddChild(leftCol);

        var titleLabel = new Label
        {
            Text = "⚡ UNIVERSAL ARCANE SPELLCRAFTING MATRIX",
            HorizontalAlignment = HorizontalAlignment.Left
        };
        titleLabel.AddThemeColorOverride("font_color", new Color(0.90f, 0.75f, 1.0f));
        titleLabel.AddThemeFontSizeOverride("font_size", 14);
        leftCol.AddChild(titleLabel);

        var nameRow = new HBoxContainer();
        nameRow.AddChild(new Label { Text = "Spell Name:" });
        _spellNameInput = new LineEdit { Text = "Custom Runic Ray", SizeFlagsHorizontal = SizeFlags.ExpandFill };
        nameRow.AddChild(_spellNameInput);
        leftCol.AddChild(nameRow);

        // Dropdown rows
        var dropRow = new HBoxContainer();
        dropRow.AddChild(new Label { Text = "Discipline:" });
        _sourceOption = new OptionButton();
        _sourceOption.AddItem("0.0 Ambient Environmental Extraction", 0);
        _sourceOption.AddItem("0.5 Substrate Transmutation", 1);
        _sourceOption.AddItem("1.0 Planar Conjuration", 2);
        _sourceOption.ItemSelected += (idx) => { _workingTensor.SourceDiscipline = (MagicSourceDiscipline)idx; RefreshPhysics(); };
        dropRow.AddChild(_sourceOption);

        dropRow.AddChild(new Label { Text = "Core Substance:" });
        _substanceOption = new OptionButton();
        _substanceOption.AddItem("Water (Hydromancy)", 1);
        _substanceOption.AddItem("Magma (Pyromancy)", 2);
        _substanceOption.AddItem("Granite (Geomancy)", 3);
        _substanceOption.AddItem("Steam (Thermodynamics)", 4);
        _substanceOption.AddItem("Lightning (Aeromancy)", 5);
        _substanceOption.AddItem("Void (Acoustic Silence)", 6);
        _substanceOption.AddItem("Force (Concussion)", 7);
        _substanceOption.AddItem("Plasma (Solar Fusion)", 8);
        _substanceOption.ItemSelected += (idx) => { _workingTensor.SubstanceCore = (MagicSubstanceCore)(idx + 1); RefreshPhysics(); };
        dropRow.AddChild(_substanceOption);

        dropRow.AddChild(new Label { Text = "Form/Vector:" });
        _vectorShapeOption = new OptionButton();
        _vectorShapeOption.AddItem("Collimated Beam / Ray", 0);
        _vectorShapeOption.AddItem("Ballistic Orb / Bolt", 1);
        _vectorShapeOption.AddItem("Conical Wave / Breath", 2);
        _vectorShapeOption.AddItem("Radial Shockwave / Nova", 3);
        _vectorShapeOption.AddItem("Celestial Meteor Cascade", 4);
        _vectorShapeOption.AddItem("Vortex Singularity", 5);
        _vectorShapeOption.ItemSelected += (idx) => { _workingTensor.VectorShape = (MagicVectorShape)idx; RefreshPhysics(); };
        dropRow.AddChild(_vectorShapeOption);
        leftCol.AddChild(dropRow);

        // Continuous Sliders
        _massFlowSlider = AddSliderRow(leftCol, "Mass Flow (kg/s):", 0.1f, 100.0f, 0.1f, out _massFlowValLabel, (v) => { _workingTensor.MassFlowRateKgPerSec = (float)v; RefreshPhysics(); });
        _velocitySlider = AddSliderRow(leftCol, "Muzzle Velocity (m/s):", 1.0f, 65.0f, 0.5f, out _velocityValLabel, (v) => { _workingTensor.MuzzleVelocityMps = (float)v; RefreshPhysics(); });
        _temperatureSlider = AddSliderRow(leftCol, "Thermal Enthalpy (Kelvin):", 150.0f, 3000.0f, 5.0f, out _temperatureValLabel, (v) => { _workingTensor.TemperatureKelvin = (float)v; RefreshPhysics(); });
        _aoeSlider = AddSliderRow(leftCol, "Area of Effect (meters):", 0.5f, 16.0f, 0.25f, out _aoeValLabel, (v) => { _workingTensor.AreaOfEffectRadiusM = (float)v; RefreshPhysics(); });
        _dispersionSlider = AddSliderRow(leftCol, "Stream Dispersion Ratio:", 0.0f, 1.0f, 0.02f, out _dispersionValLabel, (v) => { _workingTensor.DispersionRatio = (float)v; RefreshPhysics(); });
        _cascadeSlider = AddSliderRow(leftCol, "Cascade Count (Meteors):", 1.0f, 16.0f, 1.0f, out _cascadeValLabel, (v) => { _workingTensor.CascadeCount = (byte)v; RefreshPhysics(); });
        _overpressureSlider = AddSliderRow(leftCol, "Blast Overpressure (kPa):", 0.0f, 25000.0f, 250.0f, out _overpressureValLabel, (v) => { _workingTensor.DestructiveYieldOverpressureKpa = (float)v; RefreshPhysics(); });
        _frictionSlider = AddSliderRow(leftCol, "Ground Friction Mod:", 0.0f, 1.0f, 0.02f, out _frictionValLabel, (v) => { _workingTensor.FrictionModifier = (float)v; RefreshPhysics(); });
        _brittlenessSlider = AddSliderRow(leftCol, "Rock Brittleness Mod:", 0.01f, 3.0f, 0.05f, out _brittlenessValLabel, (v) => { _workingTensor.BrittlenessModifier = (float)v; RefreshPhysics(); });
        _gravitySlider = AddSliderRow(leftCol, "AoE Gravity Tensor:", -2.0f, 3.0f, 0.1f, out _gravityValLabel, (v) => { _workingTensor.GravityTensorFactor = (float)v; RefreshPhysics(); });

        // Action Buttons Row
        var btnRow = new HBoxContainer();
        btnRow.AddChild(new Label { Text = "Save to Slot:" });
        _targetHotbarSlotOption = new OptionButton();
        for (int i = 1; i <= 9; i++) _targetHotbarSlotOption.AddItem($"Slot [{i}]", i - 1);
        btnRow.AddChild(_targetHotbarSlotOption);

        var saveBtn = new Button { Text = "💾 Inscribe to Hotbar", Modulate = new Color(0.4f, 1.0f, 0.6f) };
        saveBtn.Pressed += OnSaveButtonPressed;
        btnRow.AddChild(saveBtn);

        var newSpellBtn = new Button { Text = "✨ + Create New Spell", Modulate = new Color(0.85f, 0.65f, 1.0f) };
        newSpellBtn.Pressed += OnCreateNewSpellPressed;
        btnRow.AddChild(newSpellBtn);

        var closeBtn = new Button { Text = "✖ Close" };
        closeBtn.Pressed += CloseModal;
        btnRow.AddChild(closeBtn);
        leftCol.AddChild(btnRow);

        // Right Preview Column (3D SubViewport & Telemetry)
        var rightCol = new VBoxContainer
        {
            CustomMinimumSize = new Vector2(380, 0),
            SizeFlagsHorizontal = SizeFlags.ExpandFill
        };
        mainHBox.AddChild(rightCol);

        var previewHeader = new Label
        {
            Text = "🔬 REAL-TIME GPU SUBVIEWPORT PROOF",
            HorizontalAlignment = HorizontalAlignment.Center
        };
        previewHeader.AddThemeColorOverride("font_color", new Color(0.70f, 0.85f, 1.0f));
        rightCol.AddChild(previewHeader);

        _viewportContainer = new SubViewportContainer
        {
            CustomMinimumSize = new Vector2(360, 280),
            Stretch = true
        };
        rightCol.AddChild(_viewportContainer);

        _telemetryReadoutLabel = new Label
        {
            Text = "Telemetry Initializing...",
            AutowrapMode = TextServer.AutowrapMode.Word
        };
        _telemetryReadoutLabel.AddThemeColorOverride("font_color", new Color(0.80f, 0.90f, 1.0f));
        _telemetryReadoutLabel.AddThemeFontSizeOverride("font_size", 11);
        rightCol.AddChild(_telemetryReadoutLabel);
    }

    private HSlider AddSliderRow(VBoxContainer parent, string labelText, float min, float max, float step, out Label valLabel, Action<double> onChanged)
    {
        var row = new HBoxContainer();
        var lbl = new Label { Text = labelText, CustomMinimumSize = new Vector2(170, 0) };
        lbl.AddThemeFontSizeOverride("font_size", 10);
        row.AddChild(lbl);

        var slider = new HSlider
        {
            MinValue = min,
            MaxValue = max,
            Step = step,
            SizeFlagsHorizontal = SizeFlags.ExpandFill
        };
        row.AddChild(slider);

        var vLbl = new Label { Text = "0.0", CustomMinimumSize = new Vector2(50, 0), HorizontalAlignment = HorizontalAlignment.Right };
        vLbl.AddThemeFontSizeOverride("font_size", 10);
        row.AddChild(vLbl);
        valLabel = vLbl;

        var capturedValLbl = vLbl;
        slider.ValueChanged += (v) =>
        {
            capturedValLbl.Text = $"{v:F2}";
            onChanged(v);
        };

        parent.AddChild(row);
        return slider;
    }

    private void BuildSubViewportPreview()
    {
        _subViewport = new SubViewport
        {
            Size = new Vector2I(360, 280),
            OwnWorld3D = true,
            TransparentBg = false
        };
        _viewportContainer.AddChild(_subViewport);

        _previewWorld = new Node3D();
        _subViewport.AddChild(_previewWorld);

        // Preview Camera
        var cam = new Camera3D();
        cam.LookAtFromPosition(new Vector3(0.0f, 0.5f, 3.2f), Vector3.Zero, Vector3.Up);
        _previewWorld.AddChild(cam);

        // Preview Environment Light
        var envLight = new DirectionalLight3D
        {
            RotationDegrees = new Vector3(-35, 45, 0),
            LightEnergy = 0.8f
        };
        _previewWorld.AddChild(envLight);

        // Animated Spell Beam / Orb Mesh
        _previewBeamMesh = new MeshInstance3D
        {
            Mesh = new CylinderMesh
            {
                TopRadius = 0.06f,
                BottomRadius = 0.02f,
                Height = 2.4f
            },
            RotationDegrees = new Vector3(90, 0, 0)
        };

        _previewMaterial = new StandardMaterial3D
        {
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            AlbedoColor = new Color(0.2f, 0.7f, 1.0f, 0.85f),
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha
        };
        _previewBeamMesh.MaterialOverride = _previewMaterial;
        _previewWorld.AddChild(_previewBeamMesh);

        _previewLight = new OmniLight3D
        {
            LightColor = new Color(0.3f, 0.75f, 1.0f),
            LightEnergy = 2.0f,
            OmniRange = 4.0f
        };
        _previewWorld.AddChild(_previewLight);

        // Background ground plane
        var floor = new MeshInstance3D
        {
            Mesh = new PlaneMesh { Size = new Vector2(6, 6) },
            Position = new Vector3(0, -0.6f, 0)
        };
        floor.MaterialOverride = new StandardMaterial3D { AlbedoColor = new Color(0.12f, 0.14f, 0.18f) };
        _previewWorld.AddChild(floor);

        // Universal Slider-Driven GPU Particle System inside Preview
        _previewParticles = new UniversalArcaneParticleEmitter();
        _previewWorld.AddChild(_previewParticles);
    }

    private void UpdateAllValuesFromTensor()
    {
        _sourceOption.Selected = (int)_workingTensor.SourceDiscipline;
        _substanceOption.Selected = Math.Clamp((int)_workingTensor.SubstanceCore - 1, 0, 7);
        _vectorShapeOption.Selected = (int)_workingTensor.VectorShape;

        _massFlowSlider.Value = _workingTensor.MassFlowRateKgPerSec;
        _massFlowValLabel.Text = $"{_workingTensor.MassFlowRateKgPerSec:F1}";

        _velocitySlider.Value = _workingTensor.MuzzleVelocityMps;
        _velocityValLabel.Text = $"{_workingTensor.MuzzleVelocityMps:F1}";

        _temperatureSlider.Value = _workingTensor.TemperatureKelvin;
        _temperatureValLabel.Text = $"{_workingTensor.TemperatureKelvin:F0}";

        _aoeSlider.Value = _workingTensor.AreaOfEffectRadiusM;
        _aoeValLabel.Text = $"{_workingTensor.AreaOfEffectRadiusM:F1}";

        _dispersionSlider.Value = _workingTensor.DispersionRatio;
        _dispersionValLabel.Text = $"{_workingTensor.DispersionRatio:F2}";

        _cascadeSlider.Value = _workingTensor.CascadeCount;
        _cascadeValLabel.Text = $"{_workingTensor.CascadeCount}";

        _overpressureSlider.Value = _workingTensor.DestructiveYieldOverpressureKpa;
        _overpressureValLabel.Text = $"{_workingTensor.DestructiveYieldOverpressureKpa:F0}";

        _frictionSlider.Value = _workingTensor.FrictionModifier;
        _frictionValLabel.Text = $"{_workingTensor.FrictionModifier:F2}";

        _brittlenessSlider.Value = _workingTensor.BrittlenessModifier;
        _brittlenessValLabel.Text = $"{_workingTensor.BrittlenessModifier:F2}";

        _gravitySlider.Value = _workingTensor.GravityTensorFactor;
        _gravityValLabel.Text = $"{_workingTensor.GravityTensorFactor:F1}";

        RefreshPhysics();
    }

    private void RefreshPhysics()
    {
        var tel = ContinuousMagicSliderEngine.EvaluateTick(in _workingTensor, 293.15f, 0.75f, 1f / 60f);
        ContinuousMagicSliderEngine.CalculateResourceCosts(in _workingTensor, out float mana, out float stam);

        Color beamColor = UniversalArcaneParticleEmitter.EvaluateTensorColor(in _workingTensor);

        if (_previewMaterial != null) _previewMaterial.AlbedoColor = beamColor;
        if (_previewLight != null) _previewLight.LightColor = beamColor;

        // Scale beam based on velocity and dispersion
        if (_previewBeamMesh != null && _previewBeamMesh.Mesh is CylinderMesh cyl)
        {
            cyl.TopRadius = 0.04f + _workingTensor.DispersionRatio * 0.35f;
            cyl.BottomRadius = 0.02f;
            cyl.Height = Math.Clamp(_workingTensor.MuzzleVelocityMps * 0.05f, 1.2f, 3.5f);
        }

        // Trigger the universal GPU particle preview
        _previewParticles?.TriggerSpellBurst(new Vector3(0, 0, 0), new Vector3(0, 0, -1), in _workingTensor);

        _telemetryReadoutLabel.Text =
            $"[b]Instantaneous Physical Telemetry:[/b]\n" +
            $"• Form: [color=#ffd700]{_workingTensor.VectorShape}[/color] (Cascades: {_workingTensor.CascadeCount})\n" +
            $"• Phase State: [color=#80d8ff]{tel.PhaseState}[/color]\n" +
            $"• Kinetic Thrust: [color=#81d4fa]{tel.KineticThrustNewtons:F1} N[/color]\n" +
            $"• Kinetic Power: [color=#81d4fa]{tel.KineticEnergyJoulesPerSec:F0} W[/color]\n" +
            $"• Blast Overpressure: [color=#ff5252]{tel.DestructiveOverpressureKpa:F0} kPa[/color] (Crater: {tel.CraterExcavationRadiusM:F1}m)\n" +
            $"• Thermal Expansion: [color=#ff8a80]{tel.ThermalExpansionRatio:F1}x[/color]\n" +
            $"• Specific Enthalpy: {tel.SpecificEnthalpyJoulesPerKg:F0} J/kg\n" +
            $"• Affected Voxels: {tel.VoxelsAffectedInRadius} m³\n" +
            $"• Mod. Granite Yield: [color=#ffb74d]{tel.EffectiveYieldStrengthKpa:F0} kPa[/color]\n" +
            $"• Mod. Ground Friction: {tel.EffectiveSurfaceFriction:F2}\n" +
            $"• Mod. Gravity Accel: {tel.EffectiveGravityAccelMps2:F1} m/s²\n" +
            $"• Mana Cost / Tick: [color=#b388ff]{mana:F1}[/color] | Stamina: {stam:F1}";
    }

    private void OnCreateNewSpellPressed()
    {
        _workingTensor = SpellTensorDescriptor.CreateDefaultWaterJet();
        _spellNameInput.Text = "Custom Arcane Spell";
        UpdateAllValuesFromTensor();
    }

    private void OnSaveButtonPressed()
    {
        int targetSlot = _targetHotbarSlotOption.Selected;
        string name = string.IsNullOrWhiteSpace(_spellNameInput.Text) ? "Custom Spell" : _spellNameInput.Text;
        string desc = $"Custom {_workingTensor.SubstanceCore} Spell ({_workingTensor.MuzzleVelocityMps:F0}m/s, {_workingTensor.TemperatureKelvin:F0}K)";

        _arcaneController?.SetCustomSpell(targetSlot, name, desc, in _workingTensor);
        OnSpellSavedToSlot?.Invoke(targetSlot, name, _workingTensor);
        CloseModal();
    }
}
