#nullable enable
using System;
using Godot;
using Chimera.Core.Macro.Materials;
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
    /// Handles Collimated Beams, Radial Shockwaves, Celestial Meteor Cascades, Conical Waves, and Singularity Vortices.
    /// </summary>
    public void TriggerSpellBurst(Vector3 position, Vector3 direction, in SpellTensorDescriptor tensor)
    {
        if (_particles == null || _processMaterial == null) return;

        GlobalPosition = position;

        Color spellColor = EvaluateTensorColor(in tensor);
        _processMaterial.Color = spellColor;

        // Dynamic particle amount scaled by Mass Flow Rate and Area of Effect sliders
        int dynamicCount = Math.Clamp((int)(tensor.MassFlowRateKgPerSec * 2.5f) + (int)(tensor.AreaOfEffectRadiusM * 8.0f), 32, 192);
        if (_particles.Amount != dynamicCount)
        {
            _particles.Amount = dynamicCount;
        }

        Vector3 normDir = direction.LengthSquared() > 0.001f ? direction.Normalized() : new Vector3(0, 0, -1);

        // Vector topology specific particle dynamics
        switch (tensor.VectorShape)
        {
            case MagicVectorShape.RadialShockwave:
            {
                // 360-degree omnidirectional expanding blast wave
                _processMaterial.Direction = Vector3.Up;
                _processMaterial.Spread = 180.0f; // Full spherical dispersion
                float blastSpeed = Math.Clamp(tensor.DestructiveYieldOverpressureKpa * 0.0018f, 14.0f, 48.0f);
                _processMaterial.InitialVelocityMin = blastSpeed * 0.5f;
                _processMaterial.InitialVelocityMax = blastSpeed * 1.3f;
                _processMaterial.Gravity = new Vector3(0, -6.5f, 0);
                _particles.Explosiveness = 1.0f; // Instant concussive detonation
                _particles.Lifetime = Math.Clamp(tensor.AreaOfEffectRadiusM * 0.12f, 0.45f, 1.2f);
                break;
            }
            case MagicVectorShape.CelestialCascade:
            {
                // Meteors cascading down from above onto the target area
                GlobalPosition = position + new Vector3(0, 14.0f, 0); // Spawn in the sky
                _processMaterial.Direction = new Vector3(0, -1, 0); // Downward trajectory
                _processMaterial.Spread = Math.Clamp(tensor.DispersionRatio * 50.0f, 15.0f, 75.0f);
                _processMaterial.InitialVelocityMin = 20.0f;
                _processMaterial.InitialVelocityMax = 40.0f;
                _processMaterial.Gravity = new Vector3(0, -22.0f * Math.Max(0.5f, tensor.GravityTensorFactor), 0);
                _particles.Explosiveness = 0.90f;
                _particles.Lifetime = 0.95f;
                break;
            }
            case MagicVectorShape.CollimatedBeam:
            {
                // Piercing collimated laser/lance trajectory
                _processMaterial.Direction = normDir;
                _processMaterial.Spread = Math.Clamp(tensor.DispersionRatio * 15.0f, 1.5f, 12.0f);
                float speed = Math.Clamp(tensor.MuzzleVelocityMps * 0.8f, 12.0f, 55.0f);
                _processMaterial.InitialVelocityMin = speed * 0.8f;
                _processMaterial.InitialVelocityMax = speed * 1.2f;
                _processMaterial.Gravity = Vector3.Zero;
                _particles.Explosiveness = 0.35f;
                _particles.Lifetime = 0.40f;
                break;
            }
            case MagicVectorShape.VortexSingularity:
            {
                // Inward gravitational singularity
                _processMaterial.Direction = -normDir;
                _processMaterial.Spread = 180.0f;
                _processMaterial.InitialVelocityMin = 8.0f;
                _processMaterial.InitialVelocityMax = 18.0f;
                _processMaterial.Gravity = Vector3.Zero;
                _particles.Explosiveness = 0.70f;
                _particles.Lifetime = 0.80f;
                break;
            }
            default:
            {
                // Standard ballistic projectile / conical spray
                _processMaterial.Direction = normDir;
                _processMaterial.Spread = Math.Clamp(tensor.DispersionRatio * 45.0f, 5.0f, 75.0f);
                float muzzleSpeed = Math.Clamp(tensor.MuzzleVelocityMps * 0.4f, 4.0f, 35.0f);
                _processMaterial.InitialVelocityMin = muzzleSpeed * 0.6f;
                _processMaterial.InitialVelocityMax = muzzleSpeed * 1.2f;
                _processMaterial.Gravity = new Vector3(0, -3.5f * tensor.GravityTensorFactor, 0);
                _particles.Explosiveness = 0.85f;
                _particles.Lifetime = 0.55f;
                break;
            }
        }

        // Scale particles based on AoE radius slider
        float pScale = Math.Clamp(tensor.AreaOfEffectRadiusM * 0.28f, 0.4f, 2.8f);
        _processMaterial.ScaleMin = pScale * 0.6f;
        _processMaterial.ScaleMax = pScale * 1.4f;

        _particles.Restart();
        _particles.Emitting = true;
    }

    /// <summary>
    /// Triggers an immediate burst of shattered voxel debris particles when geometry is destroyed.
    /// Modulates particle color and velocity directly from the fractured material's physical properties.
    /// </summary>
    public void TriggerExcavationDebrisBurst(Vector3 position, MaterialId brokenMaterial, int excavatedVoxelCount)
    {
        if (_particles == null || _processMaterial == null) return;

        GlobalPosition = position;

        // Authentic lithology particle coloring
        Color debrisColor = brokenMaterial switch
        {
            MaterialId.RockGranite => new Color(0.68f, 0.65f, 0.62f, 1.0f),
            MaterialId.RockBasalt => new Color(0.24f, 0.23f, 0.25f, 1.0f),
            MaterialId.RockObsidian => new Color(0.12f, 0.10f, 0.15f, 1.0f),
            MaterialId.SolidIce => new Color(0.70f, 0.88f, 1.0f, 0.90f),
            MaterialId.SoilSilt or MaterialId.SoilLoam or MaterialId.SoilSand => new Color(0.48f, 0.36f, 0.22f, 1.0f),
            MaterialId.RockLimestone => new Color(0.82f, 0.80f, 0.72f, 1.0f),
            MaterialId.RockSandstone => new Color(0.78f, 0.58f, 0.40f, 1.0f),
            _ => new Color(0.55f, 0.52f, 0.50f, 1.0f)
        };

        _processMaterial.Color = debrisColor;
        _processMaterial.Direction = Vector3.Up;
        _processMaterial.Spread = 85.0f; // Upward-expanding debris cone
        float blastEnergy = Math.Clamp(MathF.Sqrt(Math.Max(1, excavatedVoxelCount)) * 3.5f, 8.0f, 32.0f);
        _processMaterial.InitialVelocityMin = blastEnergy * 0.6f;
        _processMaterial.InitialVelocityMax = blastEnergy * 1.4f;
        _processMaterial.Gravity = new Vector3(0, -9.81f, 0); // Earth gravity pulls fragments down

        int debrisCount = Math.Clamp(excavatedVoxelCount * 4, 24, 128);
        if (_particles.Amount != debrisCount)
        {
            _particles.Amount = debrisCount;
        }

        _processMaterial.ScaleMin = 0.35f;
        _processMaterial.ScaleMax = 0.90f;
        _particles.Explosiveness = 1.0f;
        _particles.Lifetime = 0.65f;

        _particles.Restart();
        _particles.Emitting = true;
    }

    /// <summary>
    /// Triggers a thermodynamic flash-steam expansion burst when boiling magma contacts cold water.
    /// Scaled by volumetric steam generation (Law XI & Scenario 37).
    /// </summary>
    public void TriggerQuenchSteamBurst(Vector3 position, float steamVolumeM3)
    {
        if (_particles == null || _processMaterial == null) return;

        GlobalPosition = position;
        _processMaterial.Color = new Color(0.92f, 0.94f, 0.98f, 0.70f);
        _processMaterial.Direction = new Vector3(0, 1, 0); // Steam rises vertically
        _processMaterial.Spread = 60.0f;
        _processMaterial.InitialVelocityMin = 3.0f;
        _processMaterial.InitialVelocityMax = 8.0f;
        _processMaterial.Gravity = new Vector3(0, 2.5f, 0); // Buoyant upward drift
        float pScale = Math.Clamp(MathF.Sqrt(MathF.Max(0.1f, steamVolumeM3)) * 0.15f, 0.6f, 3.0f);
        _processMaterial.ScaleMin = pScale * 0.8f;
        _processMaterial.ScaleMax = pScale * 1.5f;

        _particles.Restart();
        _particles.Emitting = true;
    }
}
