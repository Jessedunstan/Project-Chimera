using System;
using Godot;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Presentation;
using Chimera.Core.Voxels;
using Chimera.Staging.VoxelFracture;

namespace Chimera.Presentation.Godot.Voxel;

/// <summary>
/// Active Godot 4 3D presentation controller for Minecraft-style progressive voxel cracking overlays
/// with optical sub-surface parallax, acoustic-impedance strike sound synthesis (<c>c = sqrt(E / rho)</c>),
/// and authentic directional rock spall particles.
/// Consumes <see cref="VoxelMiningOverlayState"/> from <see cref="WorldRenderSnapshot"/> with zero Godot references in Core.
/// </summary>
public partial class MiningOverlayNode3D : Node3D
{
    private const float OverlayBoxScale = 1.006f; // Slightly larger than 1.0m voxel to prevent Z-fighting on greedy quads
    private const float InactiveFadeOutSeconds = 2.5f;
    private const float AudioMixRate = 22050.0f;

    private MeshInstance3D _crackOverlayMesh = null!;
    private ShaderMaterial _crackMaterial = null!;

    private GpuParticles3D? _rockChipParticles;
    private ParticleProcessMaterial? _rockChipProcessMat;
    private StandardMaterial3D? _rockChipDrawMat;

    private AudioStreamPlayer? _strikeAudioPlayer;
    private AudioStreamGeneratorPlayback? _strikeAudioPlayback;

    // Active audio transient synthesis state (zero-allocation, zero-starvation)
    private float _strikeEnvAmplitude;
    private float _strikeFundamentalHz = 280.0f;
    private float _strikePhase1;
    private float _strikePhase2;
    private bool _strikeIsDeflected;
    private float _decayRate = 26.0f;
    private readonly Random _rng = new(1337);

    // Tracking state from 60Hz snapshot
    private uint _lastProcessedStrikeSeq;
    private double _timeSinceLastStrikeSeconds;
    private int _currentDamageStage = -1;

    public int CurrentDamageStage => _currentDamageStage;

    public override void _Ready()
    {
        SetupCrackOverlayMesh();
        SetupRockChipParticles();
        SetupStrikeAudioSynthesizer();
    }

    private void SetupCrackOverlayMesh()
    {
        var boxMesh = new BoxMesh
        {
            Size = new Vector3(OverlayBoxScale, OverlayBoxScale, OverlayBoxScale)
        };

        var shader = ResourceLoader.Exists("res://Shaders/voxel_damage_crack.gdshader")
            ? GD.Load<Shader>("res://Shaders/voxel_damage_crack.gdshader")
            : null;

        _crackMaterial = new ShaderMaterial
        {
            Shader = shader
        };
        _crackMaterial.SetShaderParameter("u_parallax_depth", 0.055f);

        _crackOverlayMesh = new MeshInstance3D
        {
            Name = "VoxelDamageCrackBox",
            Mesh = boxMesh,
            MaterialOverride = _crackMaterial,
            Visible = false,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
        };

        AddChild(_crackOverlayMesh);
    }

    private void SetupRockChipParticles()
    {
        try
        {
            _rockChipProcessMat = new ParticleProcessMaterial
            {
                EmissionShape = ParticleProcessMaterial.EmissionShapeEnum.Box,
                EmissionBoxExtents = new Vector3(0.28f, 0.28f, 0.28f),
                Direction = new Vector3(0.0f, 1.0f, 0.0f),
                Spread = 45.0f, // Directional spall cone along surface normal
                InitialVelocityMin = 2.8f,
                InitialVelocityMax = 6.4f,
                Gravity = new Vector3(0.0f, -18.0f, 0.0f),
                ScaleMin = 0.05f,
                ScaleMax = 0.16f,
                Color = new Color(0.7f, 0.58f, 0.55f, 1.0f)
            };

            _rockChipDrawMat = new StandardMaterial3D
            {
                VertexColorUseAsAlbedo = true,
                Roughness = 0.9f
            };

            var chipBox = new BoxMesh
            {
                Size = new Vector3(1.0f, 1.0f, 1.0f),
                Material = _rockChipDrawMat
            };

            _rockChipParticles = new GpuParticles3D
            {
                Name = "MiningRockChipParticles",
                Amount = 64,
                Lifetime = 0.65,
                OneShot = true,
                Explosiveness = 0.94f,
                ProcessMaterial = _rockChipProcessMat,
                DrawPass1 = chipBox,
                Emitting = false
            };

            AddChild(_rockChipParticles);
        }
        catch (Exception ex)
        {
            GD.Print($"[Chimera.MiningOverlay] Particle setup notice (headless): {ex.Message}");
        }
    }

    private void SetupStrikeAudioSynthesizer()
    {
        try
        {
            var gen = new AudioStreamGenerator
            {
                MixRate = AudioMixRate,
                BufferLength = 0.15f
            };

            _strikeAudioPlayer = new AudioStreamPlayer
            {
                Name = "MiningStrikeAudioPlayer",
                Stream = gen,
                VolumeDb = -2.0f,
                Bus = "Master"
            };

            AddChild(_strikeAudioPlayer);
            _strikeAudioPlayer.Play();
            _strikeAudioPlayback = _strikeAudioPlayer.GetStreamPlayback() as AudioStreamGeneratorPlayback;
        }
        catch (Exception ex)
        {
            GD.Print($"[Chimera.MiningOverlay] Audio setup notice (headless): {ex.Message}");
        }
    }

    /// <summary>
    /// Synchronizes the Z-slice plane height with <see cref="VoxelWorldPresentation"/>.
    /// </summary>
    public void SetSliceY(float sliceY)
    {
        _crackMaterial?.SetShaderParameter("u_slice_y", sliceY);
    }

    /// <summary>
    /// Consumes the latest <see cref="VoxelMiningOverlayState"/> from <see cref="WorldRenderSnapshot"/>
    /// and updates the 3D cracking overlay uniform <c>u_damage_stage = clamp(int(progress * 10.0), 0, 9)</c>,
    /// triggers acoustic-impedance strike sound synthesis, and emits paletted directional rock spall particles.
    /// </summary>
    public void UpdateFromSnapshot(in VoxelMiningOverlayState state, double deltaSeconds)
    {
        _timeSinceLastStrikeSeconds += deltaSeconds;

        // 1. Check if a new kinetic strike occurred on the simulation worker thread
        if (state.StrikeSequenceNumber != _lastProcessedStrikeSeq && state.StrikeSequenceNumber > 0)
        {
            _lastProcessedStrikeSeq = state.StrikeSequenceNumber;
            _timeSinceLastStrikeSeconds = 0.0;

            TriggerStrikeAudioFeedback(in state);
            TriggerRockChipParticles(in state);
        }

        // 2. Update 3D Crack Overlay visibility & shader stage uniform
        if (!state.HasActiveTarget || state.ExcavationProgress <= 0.0f || state.StrikeResult == DfStrikeResultType.Shattered)
        {
            _crackOverlayMesh.Visible = false;
            _currentDamageStage = -1;
        }
        else if (_timeSinceLastStrikeSeconds > InactiveFadeOutSeconds && state.ResidualStrain6Bit == 0)
        {
            // Decay overlay if mining stops and no persistent plastic strain remains
            _crackOverlayMesh.Visible = false;
            _currentDamageStage = -1;
        }
        else
        {
            int stage = VoxelMiningCrackMath.CalculateDamageStage(state.ExcavationProgress);
            _currentDamageStage = stage;

            _crackOverlayMesh.GlobalPosition = new Vector3(
                state.TargetX + 0.5f,
                state.TargetY + 0.5f,
                state.TargetZ + 0.5f);

            _crackMaterial.SetShaderParameter("u_damage_stage", stage);
            _crackMaterial.SetShaderParameter("u_excavation_progress", state.ExcavationProgress);
            _crackOverlayMesh.Visible = true;
        }

        // 3. Push audio frames every _Process tick (including zero-starvation silence when idle)
        PumpStrikeAudioBuffer();
    }

    private void TriggerStrikeAudioFeedback(in VoxelMiningOverlayState state)
    {
        float c = state.AcousticSpeedMs > 1.0f
            ? state.AcousticSpeedMs
            : VoxelMiningCrackMath.CalculateAcousticSpeedMs(state.TargetMaterial);

        _strikeFundamentalHz = VoxelMiningCrackMath.CalculateStrikeFundamentalHz(c, state.StrikeResult);
        _strikeIsDeflected = state.StrikeResult == DfStrikeResultType.Deflected;
        _strikeEnvAmplitude = state.StrikeResult == DfStrikeResultType.Shattered ? 0.95f : 0.80f;

        // Acoustic Q factor damping: soft soil decays very fast (decayRate ~ 48), adamantine/granite rings (decayRate ~ 16)
        float q = VoxelMiningCrackMath.GetMaterialAcousticQFactor(state.TargetMaterial);
        _decayRate = Math.Clamp(180.0f / q, 12.0f, 52.0f);

        _strikePhase1 = 0.0f;
        _strikePhase2 = 0.0f;
    }

    private void TriggerRockChipParticles(in VoxelMiningOverlayState state)
    {
        if (_rockChipParticles == null || _rockChipProcessMat == null)
        {
            return;
        }

        var baseRgb = VoxelColorPalette.GetBaseColor(state.TargetMaterial);
        _rockChipProcessMat.Color = new Color(baseRgb.X, baseRgb.Y, baseRgb.Z, 1.0f);

        var normal = state.HitNormal.LengthSquared() > 0.01f
            ? new Vector3(state.HitNormal.X, state.HitNormal.Y, state.HitNormal.Z)
            : Vector3.Up;

        // Directional spall cone ejected along impact normal
        _rockChipProcessMat.Direction = normal;
        _rockChipParticles.GlobalPosition = new Vector3(
            state.TargetX + 0.5f + normal.X * 0.52f,
            state.TargetY + 0.5f + normal.Y * 0.52f,
            state.TargetZ + 0.5f + normal.Z * 0.52f);

        int count = VoxelMiningCrackMath.CalculateRockChipParticleCount(state.StrikeResult, state.ExcavationProgress);
        if (count > 0)
        {
            _rockChipParticles.Amount = Math.Max(4, count);
            _rockChipParticles.Restart();
            _rockChipParticles.Emitting = true;
        }
    }

    private void PumpStrikeAudioBuffer()
    {
        if (_strikeAudioPlayback == null)
        {
            return;
        }

        int frames = _strikeAudioPlayback.GetFramesAvailable();
        for (int i = 0; i < frames; i++)
        {
            if (_strikeEnvAmplitude > 0.001f)
            {
                float dt = 1.0f / AudioMixRate;
                _strikePhase1 += 2.0f * MathF.PI * _strikeFundamentalHz * dt;
                // Inharmonic modal overtone (2.76x for rigid bar/rock impact resonance)
                _strikePhase2 += 2.0f * MathF.PI * (_strikeFundamentalHz * 2.756f) * dt;

                float modal = MathF.Sin(_strikePhase1) * 0.65f + MathF.Sin(_strikePhase2) * 0.35f;
                float burstNoise = (float)(_rng.NextDouble() * 2.0 - 1.0);

                // Deflected strikes ring longer with less broadband crunch; shattering strikes have heavy rock crunch
                float noiseWeight = _strikeIsDeflected ? 0.12f : 0.42f;

                float sample = (modal * (1.0f - noiseWeight) + burstNoise * noiseWeight) * _strikeEnvAmplitude * 0.45f;
                _strikeEnvAmplitude *= MathF.Exp(-_decayRate * dt);

                _strikeAudioPlayback.PushFrame(new Vector2(sample, sample));
            }
            else
            {
                _strikeEnvAmplitude = 0.0f;
                // Zero-starvation watchdog: push silent frames so WASAPI never underruns
                _strikeAudioPlayback.PushFrame(Vector2.Zero);
            }
        }
    }
}
