using System;
using Godot;
using Chimera.Staging.MagicSliders;

namespace Chimera.Presentation.Godot.Magic;

/// <summary>
/// Controller governing the Arcane Spell Hotbar and Runic Viewmodel Hand Rig.
/// Follows Law VIII (Standard Controls & [Q] Toggle) and Law IX (Embodied Grounding):
/// - Pressing [Q] toggles between Mundane Physical Tools and the Arcane Spell Matrix.
/// - Manages 9 customizable continuous slider spell slots.
/// - Controls first-person runic hand gesture rig with elemental color synthesis.
/// </summary>
public partial class ArcaneHotbarController : Control
{
    public const int SpellSlotCount = 9;
    public const int AetherVaultSlotIndex = 8;

    public record SpellSlotInfo(string Name, string Description, SpellTensorDescriptor Tensor);

    private readonly SpellTensorDescriptor[] _spells = new SpellTensorDescriptor[SpellSlotCount];
    private readonly string[] _spellNames = new string[SpellSlotCount];
    private readonly string[] _spellDescriptions = new string[SpellSlotCount];

    private bool _isArcaneModeActive = false;
    private int _activeSpellIndex = 0; // 0..8
    private bool _aetherVaultActive;
    private int _aetherVaultTenthsRemaining = -1;
    private int _aetherVaultChargePct = -1;

    // UI Overlay elements
    private PanelContainer _arcanePanel = null!;
    private Label _arcaneTitleLabel = null!;
    private Label _telemetryLabel = null!;
    private HBoxContainer _slotContainer = null!;
    private PanelContainer[] _slotPanels = new PanelContainer[SpellSlotCount];
    private Label[] _slotLabels = new Label[SpellSlotCount];

    // Runic Viewmodel Node
    private Node3D? _runicHandRig;
    private OmniLight3D? _runicGlowLight;
    private MeshInstance3D? _runicRingMesh;
    private StandardMaterial3D? _runicMaterial;

    public event Action<bool>? OnArcaneModeToggled;
    public event Action<int, SpellTensorDescriptor>? OnSpellSelected;
    public event Action<SpellTensorDescriptor, SpellEvaluationTelemetry>? OnSpellCast;

    public bool IsArcaneModeActive => _isArcaneModeActive;
    public int ActiveSpellNumber => _activeSpellIndex + 1;
    public int ActiveSpellIndex => _activeSpellIndex;
    public ref readonly SpellTensorDescriptor ActiveSpellTensor => ref _spells[_activeSpellIndex];
    public string ActiveSpellName => _spellNames[_activeSpellIndex];
    public bool IsActiveSpellAetherVault => IsAetherVaultTensor(in _spells[_activeSpellIndex]);

    public static SpellTensorDescriptor CreateAetherVaultTensor()
    {
        return new SpellTensorDescriptor
        {
            SubstanceCore = MagicSubstanceCore.Force,
            SourceDiscipline = MagicSourceDiscipline.PlanarConjuration,
            VectorShape = MagicVectorShape.CollimatedBeam,
            CascadeCount = 1,
            MassFlowRateKgPerSec = 10.0f,
            MuzzleVelocityMps = 28.0f,
            DispersionRatio = 0.05f,
            AreaOfEffectRadiusM = 2.5f,
            TemperatureKelvin = 298.0f,
            FrictionModifier = 1.0f,
            BrittlenessModifier = 1.0f,
            GravityTensorFactor = -1.5f,
            AcousticDampeningRatio = 0.2f,
            DestructiveYieldOverpressureKpa = 0.0f,
            BallisticDropRatio = 0.0f,
            BaseManaCost = 18.0f,
            BaseStaminaCost = 4.0f
        };
    }

    public static bool IsAetherVaultTensor(in SpellTensorDescriptor tensor)
    {
        return tensor.SubstanceCore == MagicSubstanceCore.Force &&
               tensor.GravityTensorFactor < 0.0f &&
               tensor.DestructiveYieldOverpressureKpa < 100.0f;
    }

    public string GetSpellName(int slotIndex)
    {
        return slotIndex >= 0 && slotIndex < SpellSlotCount ? _spellNames[slotIndex] : string.Empty;
    }

    public override void _Ready()
    {
        InitializeDefaultSpellSlots();
        BuildArcaneHud();
        BuildRunicHandRig();
        UpdateHudVisuals();
    }

    private void InitializeDefaultSpellSlots()
    {
        // Slot 1: Cryo Crystalline Lance (180K, collimated)
        _spells[0] = SpellTensorDescriptor.CreateDefaultCryoCrystallineLance();
        _spellNames[0] = "Cryo Lance";
        _spellDescriptions[0] = "Subzero ice needle (180K); fractures stone and creates frictionless frost.";

        // Slot 2: Hydromancy Pressurized Jet (295K, 24 m/s)
        _spells[1] = SpellTensorDescriptor.CreateDefaultWaterJet();
        _spellNames[1] = "Hydromancy Jet";
        _spellDescriptions[1] = "Pressurized fluid hydro-jet (12 kg/s, 24 m/s); douses flames & erodes silt.";

        // Slot 3: Scalding Steam Cloud (480K, wide cone)
        _spells[2] = SpellTensorDescriptor.CreateDefaultScaldingSteamSurge();
        _spellNames[2] = "Steam Surge";
        _spellDescriptions[2] = "Scalding vapor blast (480K, 1600x expansion); cooks flesh & buoyant lift.";

        // Slot 4: Magma Basalt Blast (1450K, 25 kg/s)
        _spells[3] = SpellTensorDescriptor.CreateDefaultMagmaBlast();
        _spellNames[3] = "Magma Blast";
        _spellDescriptions[3] = "Boiling basalt lava (1450K); melts stone and quenches into obsidian on water.";

        // Slot 5: Radial Concussive Shockwave (Overpressure 9.5 MPa, 6.5m AoE)
        _spells[4] = SpellTensorDescriptor.CreateDefaultRadialConcussiveShockwave();
        _spellNames[4] = "Radial Shockwave";
        _spellDescriptions[4] = "360-degree concussive ground detonation; blasts away voxels and shatters rock into craters.";

        // Slot 6: Celestial Meteor Shower (7 descending incandescent bolides)
        _spells[5] = SpellTensorDescriptor.CreateDefaultCelestialMeteorShower();
        _spellNames[5] = "Meteor Shower";
        _spellDescriptions[5] = "Cascades 7 white-hot meteors from the sky, bombarding terrain into volcanic craters.";

        // Slot 7: High-Voltage Lightning Arc (60 m/s plasma ray)
        _spells[6] = SpellTensorDescriptor.CreateDefaultLightningArc();
        _spellNames[6] = "Lightning Arc";
        _spellDescriptions[6] = "Collimated high-energy plasma beam; vitrifies silica earth into igneous basalt.";

        // Slot 8: Void Singularity Vortex (Singularity implosion)
        _spells[7] = SpellTensorDescriptor.CreateDefaultVoidSingularity();
        _spellNames[7] = "Void Singularity";
        _spellDescriptions[7] = "Gravitational black hole vortex; implodes and disintegrates matter into the vacuum void.";

        // Slot 9: Aether-Vault (1-Minute Charged Super-Jump Self-Spell)
        _spells[8] = CreateAetherVaultTensor();
        _spellNames[8] = "Aether-Vault";
        _spellDescriptions[8] = "60s Skyward Leap enchantment: hold Jump to charge impulse, release to vault skyward with safe landing cushion.";
    }

    private void BuildArcaneHud()
    {
        AnchorLeft = 0.5f;
        AnchorRight = 0.5f;
        AnchorTop = 1.0f;
        AnchorBottom = 1.0f;

        float totalW = SpellSlotCount * 64f + (SpellSlotCount - 1) * 4f;
        OffsetLeft = -totalW / 2f;
        OffsetRight = totalW / 2f;
        OffsetTop = -96f;
        OffsetBottom = -18f;
        MouseFilter = MouseFilterEnum.Ignore;
        Visible = false; // Hidden until [Q] is pressed

        _arcanePanel = new PanelContainer
        {
            AnchorLeft = 0f,
            AnchorRight = 1f,
            AnchorTop = 0f,
            AnchorBottom = 1f,
            MouseFilter = MouseFilterEnum.Ignore
        };

        var panelStyle = new StyleBoxFlat
        {
            BgColor = new Color(0.06f, 0.04f, 0.12f, 0.92f), // Deep Arcane Violet
            BorderWidthBottom = 2,
            BorderWidthLeft = 2,
            BorderWidthRight = 2,
            BorderWidthTop = 2,
            BorderColor = new Color(0.65f, 0.35f, 1.0f, 0.9f), // Glowing Ethereal Violet
            CornerRadiusBottomLeft = 6,
            CornerRadiusBottomRight = 6,
            CornerRadiusTopLeft = 6,
            CornerRadiusTopRight = 6
        };
        _arcanePanel.AddThemeStyleboxOverride("panel", panelStyle);
        AddChild(_arcanePanel);

        var vbox = new VBoxContainer
        {
            AnchorLeft = 0f,
            AnchorRight = 1f,
            AnchorTop = 0f,
            AnchorBottom = 1f,
            MouseFilter = MouseFilterEnum.Ignore
        };
        _arcanePanel.AddChild(vbox);

        _arcaneTitleLabel = new Label
        {
            Text = "🔮 ARCANE SLIDER SPELL MATRIX [Q to swap to Physical Tools]",
            HorizontalAlignment = HorizontalAlignment.Center
        };
        _arcaneTitleLabel.AddThemeColorOverride("font_color", new Color(0.85f, 0.70f, 1.0f));
        _arcaneTitleLabel.AddThemeFontSizeOverride("font_size", 11);
        vbox.AddChild(_arcaneTitleLabel);

        _slotContainer = new HBoxContainer
        {
            Alignment = BoxContainer.AlignmentMode.Center,
            MouseFilter = MouseFilterEnum.Ignore
        };
        vbox.AddChild(_slotContainer);

        for (int i = 0; i < SpellSlotCount; i++)
        {
            var p = new PanelContainer
            {
                CustomMinimumSize = new Vector2(60, 38),
                MouseFilter = MouseFilterEnum.Ignore
            };

            var lbl = new Label
            {
                Text = $"{i + 1}\n{_spellNames[i]}",
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };
            lbl.AddThemeFontSizeOverride("font_size", 9);
            p.AddChild(lbl);

            _slotPanels[i] = p;
            _slotLabels[i] = lbl;
            _slotContainer.AddChild(p);
        }

        _telemetryLabel = new Label
        {
            Text = "",
            HorizontalAlignment = HorizontalAlignment.Center
        };
        _telemetryLabel.AddThemeColorOverride("font_color", new Color(0.70f, 0.90f, 1.0f));
        _telemetryLabel.AddThemeFontSizeOverride("font_size", 10);
        vbox.AddChild(_telemetryLabel);
    }

    private void BuildRunicHandRig()
    {
        _runicHandRig = new Node3D { Name = "RunicHandRig" };
        AddChild(_runicHandRig);

        _runicRingMesh = new MeshInstance3D
        {
            Mesh = new TorusMesh
            {
                InnerRadius = 0.04f,
                OuterRadius = 0.06f,
                Rings = 16,
                RingSegments = 8
            }
        };

        _runicMaterial = new StandardMaterial3D
        {
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            AlbedoColor = new Color(0.6f, 0.3f, 1.0f, 0.85f),
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha
        };
        _runicRingMesh.MaterialOverride = _runicMaterial;
        _runicRingMesh.Position = new Vector3(0.24f, -0.18f, -0.32f);
        _runicHandRig.AddChild(_runicRingMesh);

        _runicGlowLight = new OmniLight3D
        {
            LightColor = new Color(0.7f, 0.4f, 1.0f),
            LightEnergy = 1.2f,
            OmniRange = 2.5f,
            Position = new Vector3(0.24f, -0.18f, -0.32f)
        };
        _runicHandRig.AddChild(_runicGlowLight);

        _runicHandRig.Visible = false;
    }

    public Node3D? RunicHandRig => _runicHandRig;

    public void AttachToCamera(Camera3D camera)
    {
        if (_runicHandRig != null)
        {
            if (_runicHandRig.GetParent() != null)
            {
                _runicHandRig.GetParent().RemoveChild(_runicHandRig);
            }
            camera.AddChild(_runicHandRig);
            _runicHandRig.Position = new Vector3(0.24f, -0.18f, -0.32f);
            _runicHandRig.Visible = _isArcaneModeActive;
        }
    }

    /// <summary>
    /// Toggles between Mundane Physical Hotbar and Arcane Spell Hotbar.
    /// Triggered exclusively by standard [Q] key.
    /// </summary>
    public void ToggleArcaneMode()
    {
        SetArcaneMode(!_isArcaneModeActive);
    }

    public void SetArcaneMode(bool active)
    {
        _isArcaneModeActive = active;
        Visible = _isArcaneModeActive;
        if (_runicHandRig != null)
        {
            _runicHandRig.Visible = _isArcaneModeActive;
        }

        UpdateHudVisuals();
        OnArcaneModeToggled?.Invoke(_isArcaneModeActive);
    }

    public void SelectSpellSlot(int slotIndex)
    {
        if (slotIndex < 0 || slotIndex >= SpellSlotCount) return;
        _activeSpellIndex = slotIndex;
        UpdateHudVisuals();
        OnSpellSelected?.Invoke(_activeSpellIndex, _spells[_activeSpellIndex]);
    }

    public void SetCustomSpell(int slotIndex, string name, string description, in SpellTensorDescriptor tensor)
    {
        if (slotIndex < 0 || slotIndex >= SpellSlotCount) return;
        _spells[slotIndex] = tensor;
        _spellNames[slotIndex] = name;
        _spellDescriptions[slotIndex] = description;
        _slotLabels[slotIndex].Text = $"{slotIndex + 1}\n{name}";
        UpdateHudVisuals();
    }

    /// <summary>
    /// Evaluates continuous physics of casting the currently active spell tensor.
    /// </summary>
    public SpellEvaluationTelemetry CastActiveSpell(float ambientTempK, float ambientHumidity, float deltaSeconds)
    {
        ref readonly var tensor = ref _spells[_activeSpellIndex];
        var telemetry = ContinuousMagicSliderEngine.EvaluateTick(in tensor, ambientTempK, ambientHumidity, deltaSeconds);

        // Flash runic light on cast
        if (_runicGlowLight != null)
        {
            _runicGlowLight.LightEnergy = 2.5f;
        }

        OnSpellCast?.Invoke(tensor, telemetry);
        return telemetry;
    }

    public override void _Process(double delta)
    {
        if (!_isArcaneModeActive) return;

        // Subtle pulsing rotation of the runic sigil ring
        if (_runicRingMesh != null)
        {
            _runicRingMesh.RotateZ((float)delta * 1.5f);
            _runicRingMesh.RotateY((float)delta * 0.8f);
        }

        // Return light energy to normal resting level
        if (_runicGlowLight != null && _runicGlowLight.LightEnergy > 1.2f)
        {
            _runicGlowLight.LightEnergy = Mathf.MoveToward(_runicGlowLight.LightEnergy, 1.2f, (float)delta * 3.0f);
        }
    }

    public void UpdateAetherVaultBuffStatus(bool isActive, float remainingSeconds, float chargeRatio)
    {
        int tenths = isActive ? Math.Max(0, (int)MathF.Ceiling(remainingSeconds * 10.0f)) : 0;
        int pct = isActive ? Math.Clamp((int)MathF.Round(chargeRatio * 100.0f), 0, 100) : 0;
        if (isActive == _aetherVaultActive &&
            tenths == _aetherVaultTenthsRemaining &&
            pct == _aetherVaultChargePct)
        {
            return;
        }

        _aetherVaultActive = isActive;
        _aetherVaultTenthsRemaining = tenths;
        _aetherVaultChargePct = pct;
        if (_isArcaneModeActive && _telemetryLabel != null)
        {
            UpdateTelemetryText();
        }
    }

    private void UpdateHudVisuals()
    {
        for (int i = 0; i < SpellSlotCount; i++)
        {
            bool isActive = i == _activeSpellIndex;
            var box = new StyleBoxFlat
            {
                BgColor = isActive ? new Color(0.24f, 0.14f, 0.42f, 0.95f) : new Color(0.10f, 0.08f, 0.18f, 0.85f),
                BorderWidthBottom = isActive ? 2 : 1,
                BorderWidthLeft = isActive ? 2 : 1,
                BorderWidthRight = isActive ? 2 : 1,
                BorderWidthTop = isActive ? 2 : 1,
                BorderColor = isActive ? new Color(0.85f, 0.50f, 1.0f) : new Color(0.35f, 0.25f, 0.55f),
                CornerRadiusBottomLeft = 4,
                CornerRadiusBottomRight = 4,
                CornerRadiusTopLeft = 4,
                CornerRadiusTopRight = 4
            };
            _slotPanels[i].AddThemeStyleboxOverride("panel", box);
            _slotLabels[i].AddThemeColorOverride("font_color", isActive ? new Color(1.0f, 0.90f, 0.40f) : new Color(0.80f, 0.80f, 0.90f));
        }

        ref readonly var active = ref _spells[_activeSpellIndex];
        Color runeColor = IsAetherVaultTensor(in active)
            ? new Color(0.35f, 0.92f, 1.0f)
            : active.SubstanceCore switch
            {
                MagicSubstanceCore.Water => new Color(0.2f, 0.7f, 1.0f),
                MagicSubstanceCore.Magma => new Color(1.0f, 0.35f, 0.1f),
                MagicSubstanceCore.Steam => new Color(0.9f, 0.9f, 1.0f),
                MagicSubstanceCore.Granite => new Color(0.8f, 0.65f, 0.45f),
                MagicSubstanceCore.Lightning => new Color(1.0f, 0.95f, 0.3f),
                MagicSubstanceCore.Void => new Color(0.7f, 0.2f, 0.9f),
                _ => new Color(0.7f, 0.4f, 1.0f)
            };

        if (_runicMaterial != null) _runicMaterial.AlbedoColor = runeColor;
        if (_runicGlowLight != null) _runicGlowLight.LightColor = runeColor;

        UpdateTelemetryText();
    }

    private void UpdateTelemetryText()
    {
        ref readonly var active = ref _spells[_activeSpellIndex];
        var tel = ContinuousMagicSliderEngine.EvaluateTick(in active, 293.15f, 0.70f, 1f / 60f);
        ContinuousMagicSliderEngine.CalculateResourceCosts(in active, out float mana, out float stam);

        if (IsAetherVaultTensor(in active))
        {
            string status = _aetherVaultActive
                ? $"ACTIVE {_aetherVaultTenthsRemaining * 0.1f:F1}s | Charge: {_aetherVaultChargePct}%"
                : "Self-Enchantment (60s) | Hold [Space] to Charge Leap, Release to Vault";
            _telemetryLabel.Text = $"[{ActiveSpellNumber}: {_spellNames[_activeSpellIndex]}] {status} | Feather-Fall Cushion | Mana: {mana:F1} | Stam: {stam:F1}";
            return;
        }

        string buffSuffix = _aetherVaultActive
            ? $" | Aether-Vault: {_aetherVaultTenthsRemaining * 0.1f:F1}s ({_aetherVaultChargePct}%)"
            : string.Empty;
        _telemetryLabel.Text = $"[{ActiveSpellNumber}: {_spellNames[_activeSpellIndex]}] {active.SubstanceCore} ({active.SourceDiscipline}) | Temp: {active.TemperatureKelvin:F0}K ({tel.PhaseState}) | Vel: {active.MuzzleVelocityMps:F0}m/s | Thrust: {tel.KineticThrustNewtons:F0}N | Mana: {mana:F1} | Stam: {stam:F1}{buffSuffix}";
    }
}
