using System;
using Godot;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Presentation;
using Chimera.Core.Voxels;

namespace Chimera.Presentation.Godot.Voxel;

/// <summary>
/// Active Godot 4 3D presentation controller for progressive voxel cracking overlays
/// with optical sub-surface parallax, acoustic-impedance strike sound synthesis (<c>c = sqrt(E / rho)</c>),
/// anti-bleed face isolation (u_exposed_faces_mask), targeted block wireframe outline,
/// and authentic directional rock spall particles.
/// </summary>
public partial class MiningOverlayNode3D : Node3D
{
    private const float InactiveFadeOutSeconds = 2.5f;
    private const float AudioMixRate = 22050.0f;

    private MeshInstance3D _crackOverlayMesh = null!;
    private ShaderMaterial _crackMaterial = null!;
    private MeshInstance3D _selectionBoxMesh = null!;

    private GpuParticles3D? _rockChipParticles;
    private ParticleProcessMaterial? _rockChipProcessMat;
    private StandardMaterial3D? _rockChipDrawMat;

    private AudioStreamPlayer? _strikeAudioPlayer;
    private AudioStreamGenerator? _strikeAudioGenerator;
    private AudioStreamGeneratorPlayback? _strikeAudioPlayback;

    // Active audio transient synthesis state (zero-allocation, zero-starvation)
    private float _strikeEnvAmplitude;
    private float _strikeFundamentalHz = 280.0f;
    private float _strikePhase1;
    private float _strikePhase2;
    private bool _strikeIsDeflected;
    private float _decayRate = 26.0f;
    private readonly Random _rng = new(1337);

    // Tracking state
    private uint _lastProcessedStrikeSeq;
    private double _timeSinceLastStrikeSeconds;
    private int _currentDamageStage = -1;

    public int CurrentDamageStage => _currentDamageStage;

    public override void _Ready()
    {
        SetupSelectionBoxMesh();
        SetupCrackOverlayMesh();
        SetupRockChipParticles();
        SetupStrikeAudioSynthesizer();
    }

    private void SetupSelectionBoxMesh()
    {
        var im = new ImmediateMesh();
        im.SurfaceBegin(Mesh.PrimitiveType.Lines);

        Vector3[] corners = new Vector3[]
        {
            new(-0.501f, -0.501f, -0.501f), // 0
            new( 0.501f, -0.501f, -0.501f), // 1
            new( 0.501f, -0.501f,  0.501f), // 2
            new(-0.501f, -0.501f,  0.501f), // 3
            new(-0.501f,  0.501f, -0.501f), // 4
            new( 0.501f,  0.501f, -0.501f), // 5
            new( 0.501f,  0.501f,  0.501f), // 6
            new(-0.501f,  0.501f,  0.501f), // 7
        };

        int[] edges = new int[]
        {
            0,1, 1,2, 2,3, 3,0, // Bottom loop
            4,5, 5,6, 6,7, 7,4, // Top loop
            0,4, 1,5, 2,6, 3,7  // Vertical pillars
        };

        for (int i = 0; i < edges.Length; i += 2)
        {
            im.SurfaceAddVertex(corners[edges[i]]);
            im.SurfaceAddVertex(corners[edges[i + 1]]);
        }

        im.SurfaceEnd();

        var lineMat = new StandardMaterial3D
        {
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            AlbedoColor = new Color(0.08f, 0.08f, 0.12f, 0.85f),
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            NoDepthTest = false,
            RenderPriority = 6
        };

        _selectionBoxMesh = new MeshInstance3D
        {
            Name = "VoxelSelectionBoxMesh",
            Mesh = im,
            MaterialOverride = lineMat,
            Visible = false,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
        };

        AddChild(_selectionBoxMesh);
    }

    private void SetupCrackOverlayMesh()
    {
        // Exact 1.0m box; micro-bias is handled by shader vertex normal offset
        var boxMesh = new BoxMesh
        {
            Size = new Vector3(1.0f, 1.0f, 1.0f)
        };

        var shader = ResourceLoader.Exists("res://Shaders/voxel_damage_crack.gdshader")
            ? GD.Load<Shader>("res://Shaders/voxel_damage_crack.gdshader")
            : null;

        _crackMaterial = new ShaderMaterial
        {
            Shader = shader
        };
        _crackMaterial.SetShaderParameter("u_parallax_depth", 0.040f);
        _crackMaterial.SetShaderParameter("u_exposed_faces_mask", 63);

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
                EmissionBoxExtents = new Vector3(0.25f, 0.25f, 0.25f),
                Direction = new Vector3(0.0f, 1.0f, 0.0f),
                Spread = 45.0f, // Directional spall cone along surface normal
                InitialVelocityMin = 2.5f,
                InitialVelocityMax = 5.5f,
                Gravity = new Vector3(0.0f, -16.0f, 0.0f),
                ScaleMin = 0.04f,
                ScaleMax = 0.12f,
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
                Lifetime = 0.55,
                OneShot = true,
                Explosiveness = 0.95f,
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
        if (DisplayServer.GetName().Equals("headless", StringComparison.OrdinalIgnoreCase)
            || AudioServer.GetDriverName().Equals("Dummy", StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        try
        {
            var gen = new AudioStreamGenerator
            {
                MixRate = AudioMixRate,
                BufferLength = 0.15f
            };
            _strikeAudioGenerator = gen;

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
    /// Synchronizes the targeted block wireframe selection outline position and visibility.
    /// </summary>
    public void SetSelectedBlock(int x, int y, int z, bool hasTarget)
    {
        if (_selectionBoxMesh == null) return;

        if (!hasTarget)
        {
            _selectionBoxMesh.Visible = false;
            return;
        }

        _selectionBoxMesh.GlobalPosition = new Vector3(x + 0.5f, y + 0.5f, z + 0.5f);
        _selectionBoxMesh.Visible = true;
    }

    /// <summary>
    /// Synchronizes the Z-slice plane height with <see cref="VoxelWorldPresentation"/>.
    /// </summary>
    public void SetSliceY(float sliceY)
    {
        _crackMaterial?.SetShaderParameter("u_slice_y", sliceY);
    }

    /// <summary>
    /// Directly triggers a kinetic strike visual burst and updates damage overlay.
    /// </summary>
    public void TriggerStrike(
        int targetX, int targetY, int targetZ,
        Vector3 hitNormal,
        MaterialId material,
        float progress,
        int exposedFacesMask,
        DfStrikeResultType result = DfStrikeResultType.PlasticDeformation)
    {
        _timeSinceLastStrikeSeconds = 0.0;

        // Audio
        float c = VoxelMiningCrackMath.CalculateAcousticSpeedMs(material);
        _strikeFundamentalHz = VoxelMiningCrackMath.CalculateStrikeFundamentalHz(c, result);
        _strikeIsDeflected = result == DfStrikeResultType.Deflected;
        _strikeEnvAmplitude = result == DfStrikeResultType.Shattered ? 0.95f : 0.80f;

        float q = VoxelMiningCrackMath.GetMaterialAcousticQFactor(material);
        _decayRate = Math.Clamp(180.0f / q, 12.0f, 52.0f);
        _strikePhase1 = 0.0f;
        _strikePhase2 = 0.0f;

        // Rock spall particles
        if (_rockChipParticles != null && _rockChipProcessMat != null)
        {
            var baseRgb = VoxelColorPalette.GetBaseColor(material);
            _rockChipProcessMat.Color = new Color(baseRgb.X, baseRgb.Y, baseRgb.Z, 1.0f);

            var normal = hitNormal.LengthSquared() > 0.01f ? hitNormal : Vector3.Up;
            _rockChipProcessMat.Direction = normal;
            _rockChipParticles.GlobalPosition = new Vector3(
                targetX + 0.5f + normal.X * 0.52f,
                targetY + 0.5f + normal.Y * 0.52f,
                targetZ + 0.5f + normal.Z * 0.52f);

            int count = VoxelMiningCrackMath.CalculateRockChipParticleCount(result, progress);
            if (count > 0)
            {
                _rockChipParticles.Amount = Math.Max(6, count);
                _rockChipParticles.Restart();
                _rockChipParticles.Emitting = true;
            }
        }

        // Cracks
        UpdateOverlay(targetX, targetY, targetZ, progress, exposedFacesMask, result);
    }

    /// <summary>
    /// Updates crack overlay state with anti-bleed face masking.
    /// </summary>
    public void UpdateOverlay(int targetX, int targetY, int targetZ, float progress, int exposedFacesMask, DfStrikeResultType result)
    {
        if (progress <= 0.0f || result == DfStrikeResultType.Shattered)
        {
            _crackOverlayMesh.Visible = false;
            _currentDamageStage = -1;
            return;
        }

        int stage = VoxelMiningCrackMath.CalculateDamageStage(progress);
        _currentDamageStage = stage;

        _crackOverlayMesh.GlobalPosition = new Vector3(targetX + 0.5f, targetY + 0.5f, targetZ + 0.5f);
        _crackMaterial.SetShaderParameter("u_damage_stage", stage);
        _crackMaterial.SetShaderParameter("u_excavation_progress", progress);
        _crackMaterial.SetShaderParameter("u_exposed_faces_mask", exposedFacesMask != 0 ? exposedFacesMask : 63);
        _crackOverlayMesh.Visible = true;
    }

    /// <summary>
    /// Consumes the latest <see cref="VoxelMiningOverlayState"/> from <see cref="WorldRenderSnapshot"/>
    /// </summary>
    public void UpdateFromSnapshot(in VoxelMiningOverlayState state, double deltaSeconds)
    {
        _timeSinceLastStrikeSeconds += deltaSeconds;

        if (state.StrikeSequenceNumber != _lastProcessedStrikeSeq && state.StrikeSequenceNumber > 0)
        {
            _lastProcessedStrikeSeq = state.StrikeSequenceNumber;
            _timeSinceLastStrikeSeconds = 0.0;

            TriggerStrikeAudioFeedback(in state);
            TriggerRockChipParticles(in state);
        }

        if (!state.HasActiveTarget || state.ExcavationProgress <= 0.0f || state.StrikeResult == DfStrikeResultType.Shattered)
        {
            _crackOverlayMesh.Visible = false;
            _currentDamageStage = -1;
        }
        else if (_timeSinceLastStrikeSeconds > InactiveFadeOutSeconds && state.ResidualStrain6Bit == 0)
        {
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
            _crackMaterial.SetShaderParameter("u_exposed_faces_mask", 63);
            _crackOverlayMesh.Visible = true;
        }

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

        float q = VoxelMiningCrackMath.GetMaterialAcousticQFactor(state.TargetMaterial);
        _decayRate = Math.Clamp(180.0f / q, 12.0f, 52.0f);

        _strikePhase1 = 0.0f;
        _strikePhase2 = 0.0f;
    }

    private void TriggerRockChipParticles(in VoxelMiningOverlayState state)
    {
        if (_rockChipParticles == null || _rockChipProcessMat == null) return;

        var baseRgb = VoxelColorPalette.GetBaseColor(state.TargetMaterial);
        _rockChipProcessMat.Color = new Color(baseRgb.X, baseRgb.Y, baseRgb.Z, 1.0f);

        var normal = state.HitNormal.LengthSquared() > 0.01f
            ? new Vector3(state.HitNormal.X, state.HitNormal.Y, state.HitNormal.Z)
            : Vector3.Up;

        _rockChipProcessMat.Direction = normal;
        _rockChipParticles.GlobalPosition = new Vector3(
            state.TargetX + 0.5f + normal.X * 0.52f,
            state.TargetY + 0.5f + normal.Y * 0.52f,
            state.TargetZ + 0.5f + normal.Z * 0.52f);

        int count = VoxelMiningCrackMath.CalculateRockChipParticleCount(state.StrikeResult, state.ExcavationProgress);
        if (count > 0)
        {
            _rockChipParticles.Amount = Math.Max(6, count);
            _rockChipParticles.Restart();
            _rockChipParticles.Emitting = true;
        }
    }

    private void PumpStrikeAudioBuffer()
    {
        if (_strikeAudioPlayback == null) return;

        int frames = _strikeAudioPlayback.GetFramesAvailable();
        for (int i = 0; i < frames; i++)
        {
            if (_strikeEnvAmplitude > 0.001f)
            {
                float dt = 1.0f / AudioMixRate;
                _strikePhase1 += 2.0f * MathF.PI * _strikeFundamentalHz * dt;
                _strikePhase2 += 2.0f * MathF.PI * (_strikeFundamentalHz * 2.756f) * dt;

                float modal = MathF.Sin(_strikePhase1) * 0.65f + MathF.Sin(_strikePhase2) * 0.35f;
                float burstNoise = (float)(_rng.NextDouble() * 2.0 - 1.0);
                float noiseWeight = _strikeIsDeflected ? 0.12f : 0.42f;

                float sample = (modal * (1.0f - noiseWeight) + burstNoise * noiseWeight) * _strikeEnvAmplitude * 0.45f;
                _strikeEnvAmplitude *= MathF.Exp(-_decayRate * dt);

                _strikeAudioPlayback.PushFrame(new Vector2(sample, sample));
            }
            else
            {
                _strikeEnvAmplitude = 0.0f;
                _strikeAudioPlayback.PushFrame(Vector2.Zero);
            }
        }
    }

    public override void _Process(double delta)
    {
        _timeSinceLastStrikeSeconds += delta;
        PumpStrikeAudioBuffer();
    }

    public override void _ExitTree()
    {
        _strikeAudioPlayback = null;
        try
        {
            AudioServer.Lock();
            try
            {
                if (_strikeAudioPlayer != null)
                {
                    _strikeAudioPlayer.Stop();
                    _strikeAudioPlayer.Stream = null;
                }
            }
            finally
            {
                AudioServer.Unlock();
            }
        }
        catch
        {
        }
        _strikeAudioGenerator = null;
        base._ExitTree();
    }
}
