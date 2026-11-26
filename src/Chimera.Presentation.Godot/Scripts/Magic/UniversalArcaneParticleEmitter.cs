#nullable enable
using System;
using Godot;
using Chimera.Staging.MagicSliders;

namespace Chimera.Presentation.Godot.Magic;

/// <summary>
/// Universal GPU particle emitter for slider-driven arcane spells.
/// Dynamically tailors particle count, velocity, dispersion, and optical shader
/// coloring directly from continuous thermodynamic and kinetic slider values.
/// </summary>
public partial class UniversalArcaneParticleEmitter : Node3D
{
    private GpuParticles3D? _particles;
    private ParticleProcessMaterial? _processMaterial;
    private QuadMesh? _quadMesh;
    private StandardMaterial3D? _passMaterial;

    public override void _Ready()
    {
        _passMaterial = new StandardMaterial3D
        {
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            VertexColorUseAsAlbedo = true,
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            BillboardMode = BaseMaterial3D.BillboardModeEnum.Particles
        };

        _quadMesh = new QuadMesh
        {
            Size = new Vector2(0.18f, 0.18f),
            Material = _passMaterial
        };

        _processMaterial = new ParticleProcessMaterial
        {
            Direction = new Vector3(0, 0, -1),
            Spread = 25.0f,
            InitialVelocityMin = 8.0f,
            InitialVelocityMax = 16.0f,
            Gravity = new Vector3(0, -3.5f, 0),
            ScaleMin = 0.5f,
            ScaleMax = 1.5f,
            Color = new Color(0.2f, 0.8f, 1.0f, 0.9f)
        };

        _particles = new GpuParticles3D
        {
            Name = "ArcaneSpellGpuParticles",
            Amount = 48,
            Lifetime = 0.55f,
            OneShot = true,
            Explosiveness = 0.85f,
            DrawPass1 = _quadMesh,
            ProcessMaterial = _processMaterial,
            Emitting = false
        };

        AddChild(_particles);
    }

    /// <summary>
    /// Pure thermodynamic & elemental color evaluation function.
    /// Maps continuous substance and thermal Kelvin sliders directly to optical RGB wavelengths.
    /// </summary>
    public static Color EvaluateTensorColor(in SpellTensorDescriptor tensor)
    {
        // 1. Thermodynamic temperature bias (< 273.15K = cryogenic ice blue, > 1100K = incandescent molten orange)
        if (tensor.TemperatureKelvin < 273.15f)
        {
            return new Color(0.65f, 0.88f, 1.0f, 0.95f); // Cryogenic pale ice
        }

        if (tensor.TemperatureKelvin >= 1150.0f)
        {
            return new Color(1.0f, 0.32f, 0.05f, 0.98f); // Superheated molten incandescence
        }

        // 2. Base substance cores
        return tensor.SubstanceCore switch
        {
            MagicSubstanceCore.Water => tensor.TemperatureKelvin > 373.15f
                ? new Color(0.88f, 0.92f, 0.98f, 0.70f) // Scalding steam
                : new Color(0.12f, 0.65f, 1.0f, 0.90f), // Aquamarine water jet

            MagicSubstanceCore.Magma => new Color(1.0f, 0.38f, 0.02f, 1.0f),
            MagicSubstanceCore.Granite => new Color(0.72f, 0.60f, 0.44f, 1.0f),
            MagicSubstanceCore.Steam => new Color(0.92f, 0.94f, 0.98f, 0.65f),
            MagicSubstanceCore.Lightning => new Color(0.45f, 0.85f, 1.0f, 1.0f),
            MagicSubstanceCore.Void => new Color(0.55f, 0.08f, 0.85f, 0.95f),
            MagicSubstanceCore.Force => new Color(0.25f, 0.80f, 0.95f, 0.90f),
            MagicSubstanceCore.Plasma => new Color(1.0f, 0.90f, 0.35f, 1.0f),
            _ => new Color(0.3f, 0.85f, 1.0f, 0.9f)
        };
    }

    /// <summary>
    /// Triggers an immediate one-shot particle burst tailored by the spell's kinetic and spatial sliders.
    /// </summary>
    public void TriggerSpellBurst(Vector3 position, Vector3 direction, in SpellTensorDescriptor tensor)
    {
        if (_particles == null || _processMaterial == null) return;

        GlobalPosition = position;

        Color spellColor = EvaluateTensorColor(in tensor);
        _processMaterial.Color = spellColor;

        // Modulate trajectory, spread, and velocity from tensor sliders
        Vector3 normDir = direction.LengthSquared() > 0.001f ? direction.Normalized() : new Vector3(0, 0, -1);
        _processMaterial.Direction = normDir;
        _processMaterial.Spread = Math.Clamp(tensor.DispersionRatio * 45.0f, 5.0f, 75.0f);

        float muzzleSpeed = Math.Clamp(tensor.MuzzleVelocityMps * 0.4f, 4.0f, 35.0f);
        _processMaterial.InitialVelocityMin = muzzleSpeed * 0.6f;
        _processMaterial.InitialVelocityMax = muzzleSpeed * 1.2f;

        // Modulate gravity based on vector shape and substance
        _processMaterial.Gravity = tensor.VectorShape switch
        {
            MagicVectorShape.CollimatedBeam => Vector3.Zero,
            MagicVectorShape.CelestialCascade => new Vector3(0, -12.0f, 0),
            _ => new Vector3(0, -3.0f, 0)
        };

        // Scale particles based on radius
        float pScale = Math.Clamp(tensor.AreaOfEffectRadiusM * 0.25f, 0.4f, 2.5f);
        _processMaterial.ScaleMin = pScale * 0.6f;
        _processMaterial.ScaleMax = pScale * 1.3f;

        _particles.Restart();
        _particles.Emitting = true;
    }
}
