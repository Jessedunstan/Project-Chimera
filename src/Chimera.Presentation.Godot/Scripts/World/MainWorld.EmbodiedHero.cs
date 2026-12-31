using System;
using Godot;
using Chimera.Core.Combat;
using Chimera.Core.Macro.Anatomy;
using Chimera.Core.Micro.Anatomy;
using Chimera.Core.Micro.Fantasy;
using Chimera.Core.Voxels;
using GColor = Godot.Color;
using GVector3 = Godot.Vector3;
using SVector3 = System.Numerics.Vector3;

namespace Chimera.Presentation.Godot.World;

/// <summary>
/// Phase 10E Presentation: Embodied first-person and avatar Dwarven Hero body rigs.
/// Renders the articulated left wall-shielding forearm/hand (with 5 individually severable fingers)
/// and grounded dwarven steel boots using stepped procedural micro-voxel <see cref="ArrayMesh"/>
/// geometry with strict Godot CW winding, backface culling (<c>cull_back</c>),
/// <c>depth_draw_opaque</c>, and object-space procedural bump shading. Zero per-frame allocations.
/// </summary>
public partial class MainWorld
{
    private const float EmbodiedForearmLengthM = 0.30f;
    private const float EmbodiedShieldReachRadiusM = 0.72f;

    // Hue-shifted Dwarven micro-voxel palette (0xAARRGGBB)
    private const uint DwarfNailContrast   = 0xFFEAD4BE;
    private const uint DwarfSkinHighlight  = 0xFFE0B28F;
    private const uint DwarfSkinMid        = 0xFFC58A68;
    private const uint DwarfSkinShadow     = 0xFF965E42;
    private const uint DwarfSkinCrease     = 0xFF6B3E29;
    private const uint DwarfTunicDark      = 0xFF233349;
    private const uint DwarfTunicMid       = 0xFF334A69;
    private const uint BracerLeatherDark   = 0xFF4B2814;
    private const uint BracerLeatherLight  = 0xFF7B4423;
    private const uint IronBandDark        = 0xFF343B44;
    private const uint IronBandEdge        = 0xFF677487;
    private const uint RuneEtchAmber       = 0xFFD99A3A;
    private const uint BootSoleIron        = 0xFF23272E;
    private const uint BootSteelDark       = 0xFF414A59;
    private const uint BootSteelHighlight  = 0xFF7C8B9E;
    private const uint BootLeatherDark     = 0xFF3D2112;

    private HeroShieldingIkState _heroShieldingIkState;
    private bool _heroLeftHandCanGrip = true;
    private bool _heroRightHandCanGrip = true;
    private float _heroLeftHandGripStrength = 1.0f;
    private float _heroRightHandGripStrength = 1.0f;
    private Node3D? _embodiedHeroRoot;

    /// <summary>True when the active controlled body retains enough left-hand digits for a firm grip.</summary>
    public bool HeroLeftHandCanGrip => _heroLeftHandCanGrip;

    /// <summary>True when the active controlled body retains enough right-hand digits for a firm grip.</summary>
    public bool HeroRightHandCanGrip => _heroRightHandCanGrip;

    /// <summary>Continuous [0..1] left-hand grip strength factor derived from anatomical digit severance.</summary>
    public float HeroLeftHandGripStrength => _heroLeftHandGripStrength;

    /// <summary>Continuous [0..1] right-hand grip strength factor derived from anatomical digit severance.</summary>
    public float HeroRightHandGripStrength => _heroRightHandGripStrength;
    private Node3D? _leftShieldArmPivot;
    private Node3D? _leftShieldHandPivot;
    private readonly Node3D[] _leftFingerPivots = new Node3D[5];
    private MeshInstance3D? _leftFootMesh;
    private MeshInstance3D? _rightFootMesh;
    private ShaderMaterial? _embodiedHeroMaterial;

    private readonly struct MicroVoxelBox
    {
        public readonly GVector3 Center;
        public readonly GVector3 Size;
        public readonly uint ColorRgba;
        public MicroVoxelBox(GVector3 center, GVector3 size, uint colorRgba)
        { Center = center; Size = size; ColorRgba = colorRgba; }
    }

    private static readonly GVector3[] FingerPivotOffsets =
    {
        new(0.038f, -0.006f, -0.028f), // 0: Thumb (medial +X on left hand)
        new(-0.025f, 0.002f, -0.080f), // 1: Index
        new(-0.007f, 0.004f, -0.084f), // 2: Middle
        new(0.011f,  0.002f, -0.081f), // 3: Ring
        new(0.028f, -0.002f, -0.074f), // 4: Pinky
    };

    private static readonly float[] FingerLengthsM = { 0.046f, 0.064f, 0.070f, 0.064f, 0.052f };
    private static readonly float[] FingerWidthsM  = { 0.018f, 0.015f, 0.015f, 0.014f, 0.013f };
    private static readonly float[] FingerSplayYaw = { -0.58f, -0.24f, -0.03f, 0.18f, 0.38f };
    private static readonly float[] FingerIdleCurl = { -0.32f, -0.70f, -0.78f, -0.84f, -0.90f };

    /// <summary>
    /// Builds the procedural stepped micro-voxel left shield-arm, 5 articulated fingers,
    /// and paired rune-etched dwarven steel boots under <c>_embodiedHeroRoot</c> on <c>this</c>.
    /// </summary>
    private void InitializeEmbodiedHero()
    {
        if (_embodiedHeroRoot != null && IsInstanceValid(_embodiedHeroRoot)) return;

        _embodiedHeroMaterial = CreateEmbodiedHeroBumpMaterial();
        _embodiedHeroRoot = new Node3D { Name = "EmbodiedHeroRoot" };
        AddChild(_embodiedHeroRoot);

        // 1. Left Wall-Shielding Forearm & Rune-Bound Iron Bracer (0 -> -EmbodiedForearmLengthM along -Z)
        _leftShieldArmPivot = new Node3D { Name = "LeftShieldArmPivot" };
        _embodiedHeroRoot.AddChild(_leftShieldArmPivot);
        _leftShieldArmPivot.AddChild(new MeshInstance3D
        {
            Name = "LeftShieldForearmMesh",
            Mesh = BuildLeftForearmBracerMesh(_embodiedHeroMaterial),
            MaterialOverride = _embodiedHeroMaterial
        });

        // 2. Articulated Left Hand & 5 Individually Severable Fingers at wrist (-Z tip)
        _leftShieldHandPivot = new Node3D
        {
            Name = "LeftShieldHandPivot",
            Position = new GVector3(0.0f, 0.0f, -EmbodiedForearmLengthM)
        };
        _leftShieldArmPivot.AddChild(_leftShieldHandPivot);
        _leftShieldHandPivot.AddChild(new MeshInstance3D
        {
            Name = "LeftShieldPalmMesh",
            Mesh = BuildLeftPalmMesh(_embodiedHeroMaterial),
            MaterialOverride = _embodiedHeroMaterial
        });

        for (int i = 0; i < 5; i++)
        {
            var fingerPivot = new Node3D { Name = $"LeftFingerPivot_{i}", Position = FingerPivotOffsets[i] };
            _leftShieldHandPivot.AddChild(fingerPivot);
            _leftFingerPivots[i] = fingerPivot;
            fingerPivot.AddChild(new MeshInstance3D
            {
                Name = $"LeftFingerMesh_{i}",
                Mesh = BuildFingerMesh(FingerLengthsM[i], FingerWidthsM[i], _embodiedHeroMaterial),
                MaterialOverride = _embodiedHeroMaterial
            });
        }

        // 3. Grounded Rune-Etched Dwarven Steel Boots
        _leftFootMesh = new MeshInstance3D
        {
            Name = "LeftDwarvenBootMesh",
            Mesh = BuildDwarvenBootMesh(isLeft: true, _embodiedHeroMaterial),
            MaterialOverride = _embodiedHeroMaterial
        };
        _embodiedHeroRoot.AddChild(_leftFootMesh);

        _rightFootMesh = new MeshInstance3D
        {
            Name = "RightDwarvenBootMesh",
            Mesh = BuildDwarvenBootMesh(isLeft: false, _embodiedHeroMaterial),
            MaterialOverride = _embodiedHeroMaterial
        };
        _embodiedHeroRoot.AddChild(_rightFootMesh);
    }

    /// <summary>Advances the pure C# <see cref="HeroShieldingIkSolver"/> on the authoritative simulation state.</summary>
    private void StepEmbodiedHeroCore(
        VoxelWorld world,
        SVector3 heroFeetPos,
        SVector3 heroForward,
        SVector3 heroRight,
        SVector3 heroVelocity,
        float eyeHeight,
        ulong microTickIndex)
    {
        byte leftHandSevered = 0;
        byte rightHandSevered = 0;
        byte leftFingerMask = 0;
        byte rightFingerMask = 0;

        FateView fate = ReadFateView();
        HumanoidCombatAnatomy? activeAnatomy = null;
        if (fate.State == HeroFateState.Possessing &&
            _companionRoster != null &&
            (uint)fate.HostIndex < (uint)_companionRoster.Count)
        {
            activeAnatomy = _companionRoster.GetCombatAnatomy(fate.HostIndex);
        }
        else if (fate.State != HeroFateState.Spirit)
        {
            activeAnatomy = _heroCombatAnatomy;
        }

        if (activeAnatomy != null)
        {
            PawnHealthSet bodyHealth = ControlledBodyHealthView();
            leftFingerMask = AnatomicalGrasperSeverance.ComputeSeveredFingerMask(activeAnatomy, isLeftHand: true);
            rightFingerMask = AnatomicalGrasperSeverance.ComputeSeveredFingerMask(activeAnatomy, isLeftHand: false);

            if (AnatomicalCombatResolver.GetPartCondition(activeAnatomy, in bodyHealth, PawnBodyPartIndex.LeftHand) == HumanoidPartCondition.Severed)
            {
                leftFingerMask = AnatomicalGrasperSeverance.AllFingersMask;
            }
            if (AnatomicalCombatResolver.GetPartCondition(activeAnatomy, in bodyHealth, PawnBodyPartIndex.RightHand) == HumanoidPartCondition.Severed)
            {
                rightFingerMask = AnatomicalGrasperSeverance.AllFingersMask;
            }

            leftHandSevered = leftFingerMask == AnatomicalGrasperSeverance.AllFingersMask ? (byte)1 : (byte)0;
            rightHandSevered = rightFingerMask == AnatomicalGrasperSeverance.AllFingersMask ? (byte)1 : (byte)0;
        }

        AnatomicalGrasperSeverance.SyncSeveranceToIk(
            ref _heroShieldingIkState,
            leftHandSevered,
            rightHandSevered,
            leftFingerMask,
            rightFingerMask);

        _heroLeftHandCanGrip = AnatomicalGrasperSeverance.CanGripWithHand(leftHandSevered, leftFingerMask);
        _heroRightHandCanGrip = AnatomicalGrasperSeverance.CanGripWithHand(rightHandSevered, rightFingerMask);
        _heroLeftHandGripStrength = AnatomicalGrasperSeverance.ComputeGripStrengthFactor(leftHandSevered, leftFingerMask);
        _heroRightHandGripStrength = AnatomicalGrasperSeverance.ComputeGripStrengthFactor(rightHandSevered, rightFingerMask);

        HeroShieldingIkSolver.Step(
            ref _heroShieldingIkState,
            world,
            heroFeetPos,
            heroForward,
            heroRight,
            heroVelocity,
            eyeHeight,
            EmbodiedShieldReachRadiusM,
            microTickIndex);
    }

    /// <summary>
    /// Drives the embodied left shield-arm, wrist brace orientation, 5 finger articulation/severance,
    /// and grounded dwarven boots from the latest <see cref="HeroShieldingIkState"/> snapshot.
    /// </summary>
    private void UpdateEmbodiedHeroFromSnapshot(
        in HeroShieldingIkState ikState,
        GVector3 heroFeetPos,
        float heroYawRad,
        bool isFirstPerson)
    {
        UpdateEmbodiedHeroPresentation(in ikState, heroFeetPos, heroYawRad, isFirstPerson);
    }

    /// <summary>Toggles visibility of the embodied hero root without altering simulation state.</summary>
    private void ToggleEmbodiedHeroVisibility(bool visible)
    {
        if (_embodiedHeroRoot != null && IsInstanceValid(_embodiedHeroRoot))
        {
            _embodiedHeroRoot.Visible = visible;
        }
    }

    private void UpdateEmbodiedHeroPresentation(
        in HeroShieldingIkState ikState,
        GVector3 heroFeetPos,
        float heroYawRad,
        bool isFirstPerson)
    {
        if (_embodiedHeroRoot == null || !IsInstanceValid(_embodiedHeroRoot) || !_embodiedHeroRoot.Visible) return;

        _embodiedHeroRoot.Position = heroFeetPos;
        _embodiedHeroRoot.Rotation = GVector3.Zero;

        float sinY = Mathf.Sin(heroYawRad);
        float cosY = Mathf.Cos(heroYawRad);
        GVector3 heroForward = new(-sinY, 0.0f, -cosY);
        GVector3 heroRight = new(cosY, 0.0f, -sinY);
        GVector3 heroLeft = -heroRight;

        // 1. Left Wall-Shielding Forearm & Hand
        if (_leftShieldArmPivot != null && _leftShieldHandPivot != null)
        {
            GVector3 shoulderLocal = isFirstPerson
                ? (heroLeft * 0.23f) + (GVector3.Up * 1.06f) + (heroForward * 0.08f)
                : (heroLeft * 0.29f) + (GVector3.Up * 1.12f) - (heroForward * 0.02f);

            GVector3 handTarget = new(ikState.LeftHandOffset.X, ikState.LeftHandOffset.Y, ikState.LeftHandOffset.Z);
            if (handTarget.LengthSquared() < 1e-5f)
            {
                handTarget = shoulderLocal + (heroForward * 0.26f) + (GVector3.Down * 0.14f) + (heroLeft * 0.03f);
            }

            GVector3 armVec = handTarget - shoulderLocal;
            float armDist = armVec.Length();
            GVector3 armDir = armDist > 1e-4f ? (armVec / armDist) : heroForward;

            _leftShieldArmPivot.Position = handTarget - (armDir * EmbodiedForearmLengthM);
            _leftShieldArmPivot.Basis = BuildBasisLookingAlong(armDir, GVector3.Up, heroForward);

            if (ikState.LeftHandSevered != 0)
            {
                _leftShieldHandPivot.Visible = false;
            }
            else
            {
                _leftShieldHandPivot.Visible = true;
                float wallWeight = Mathf.Clamp(ikState.WallProximity, 0.0f, 1.0f);
                if (ikState.IsWallShielding != 0 || wallWeight > 0.02f)
                {
                    GVector3 wallNormal = new(ikState.LeftHandWallNormal.X, ikState.LeftHandWallNormal.Y, ikState.LeftHandWallNormal.Z);
                    wallNormal = wallNormal.LengthSquared() < 1e-4f ? -armDir : wallNormal.Normalized();
                    Basis braceWorld = BuildBasisLookingAlong((-wallNormal).Normalized(), GVector3.Up, heroForward);
                    Basis braceLocal = _leftShieldArmPivot.Basis.Inverse() * braceWorld;
                    Basis idleLocal = Basis.FromEuler(new GVector3(-0.18f, 0.10f, 0.22f));
                    _leftShieldHandPivot.Basis = idleLocal.Slerp(braceLocal, wallWeight)
                        .Rotated(GVector3.Forward, ikState.LeftHandBraceAngle * wallWeight);
                }
                else
                {
                    _leftShieldHandPivot.Rotation = new GVector3(-0.18f, 0.10f, 0.22f);
                }

                for (int i = 0; i < 5; i++)
                {
                    Node3D pivot = _leftFingerPivots[i];
                    if (pivot == null) continue;
                    bool severed = (ikState.SeveredFingerMaskLeft & (1 << i)) != 0;
                    pivot.Visible = !severed;
                    if (severed) continue;

                    float braceWeight = _heroLeftHandCanGrip ? wallWeight : wallWeight * _heroLeftHandGripStrength;
                    float curlPitch = Mathf.Lerp(FingerIdleCurl[i], 0.08f, braceWeight);
                    float spreadYaw = Mathf.Lerp(FingerSplayYaw[i] * 0.22f, FingerSplayYaw[i], braceWeight);
                    float thumbRoll = i == 0 ? Mathf.Lerp(-0.55f, -0.15f, braceWeight) : 0.0f;
                    pivot.Rotation = new GVector3(curlPitch, spreadYaw, thumbRoll);
                }
            }
        }

        // 2. Grounded First-Person & Avatar Dwarven Steel Boots
        bool hasStepOffsets = ikState.LeftFootOffset != SVector3.Zero || ikState.RightFootOffset != SVector3.Zero || ikState.LastMicroTick != 0;
        GVector3 leftFootLocal = hasStepOffsets
            ? new GVector3(ikState.LeftFootOffset.X, ikState.LeftFootOffset.Y, ikState.LeftFootOffset.Z)
            : heroLeft * 0.14f;
        GVector3 rightFootLocal = hasStepOffsets
            ? new GVector3(ikState.RightFootOffset.X, ikState.RightFootOffset.Y, ikState.RightFootOffset.Z)
            : heroRight * 0.14f;

        if (_leftFootMesh != null)
        {
            _leftFootMesh.Position = leftFootLocal;
            float leftPitch = ikState.LeftFootGrounded == 0 ? Mathf.Sin(ikState.StridePhase) * 0.28f : 0.0f;
            _leftFootMesh.Rotation = new GVector3(leftPitch, heroYawRad, 0.0f);
        }
        if (_rightFootMesh != null)
        {
            _rightFootMesh.Position = rightFootLocal;
            float rightPitch = ikState.RightFootGrounded == 0 ? -Mathf.Sin(ikState.StridePhase) * 0.28f : 0.0f;
            _rightFootMesh.Rotation = new GVector3(rightPitch, heroYawRad, 0.0f);
        }
    }

    private static Basis BuildBasisLookingAlong(GVector3 forwardNegZ, GVector3 preferredUp, GVector3 fallbackUp)
    {
        GVector3 zAxis = -forwardNegZ.Normalized();
        GVector3 upRef = Mathf.Abs(zAxis.Dot(preferredUp)) < 0.96f ? preferredUp : fallbackUp;
        if (Mathf.Abs(zAxis.Dot(upRef)) >= 0.98f) upRef = GVector3.Right;
        GVector3 xAxis = upRef.Cross(zAxis).Normalized();
        return new Basis(xAxis, zAxis.Cross(xAxis).Normalized(), zAxis);
    }

    private static ShaderMaterial CreateEmbodiedHeroBumpMaterial()
    {
        var shader = new Shader { Code = """
            shader_type spatial;
            render_mode cull_back, depth_draw_opaque, diffuse_burley, specular_schlick_ggx;
            uniform float u_bump_strength = 1.35;
            uniform float u_roughness_base = 0.78;
            uniform float u_metallic_tint = 0.18;
            varying vec3 v_local_pos; varying vec3 v_world_n; varying vec4 v_vert_col;
            float hash31(vec3 p) { p = fract(p * vec3(0.1031, 0.1030, 0.0973)); p += dot(p, p.yxz + 33.33); return fract((p.x + p.y) * p.z); }
            float grain_noise(vec3 p) {
                vec3 i = floor(p); vec3 f = fract(p); f = f * f * (3.0 - 2.0 * f);
                return mix(mix(mix(hash31(i), hash31(i + vec3(1,0,0)), f.x), mix(hash31(i + vec3(0,1,0)), hash31(i + vec3(1,1,0)), f.x), f.y),
                           mix(mix(hash31(i + vec3(0,0,1)), hash31(i + vec3(1,0,1)), f.x), mix(hash31(i + vec3(0,1,1)), hash31(i + vec3(1,1,1)), f.x), f.y), f.z);
            }
            float dwarf_fbm(vec3 p) { return grain_noise(p) * 0.65 + grain_noise(p * 2.31 + vec3(7.1, 3.7, 13.3)) * 0.35; }
            void vertex() { v_local_pos = VERTEX; v_world_n = normalize((MODEL_MATRIX * vec4(NORMAL, 0.0)).xyz); v_vert_col = COLOR; }
            void fragment() {
                vec3 p = v_local_pos * 46.0; vec3 wn = normalize(v_world_n);
                vec3 ref_up = abs(wn.y) < 0.9 ? vec3(0.0, 1.0, 0.0) : vec3(1.0, 0.0, 0.0);
                vec3 t = normalize(cross(ref_up, wn)); vec3 b = normalize(cross(wn, t));
                const float eps = 0.09; float h0 = dwarf_fbm(p);
                vec3 perturbed = normalize(wn + t * ((h0 - dwarf_fbm(p + t * eps)) * u_bump_strength) + b * ((h0 - dwarf_fbm(p + b * eps)) * u_bump_strength));
                NORMAL = normalize((VIEW_MATRIX * vec4(perturbed, 0.0)).xyz);
                float sat = max(v_vert_col.r, max(v_vert_col.g, v_vert_col.b)) - min(v_vert_col.r, min(v_vert_col.g, v_vert_col.b));
                float is_metal = smoothstep(0.18, 0.04, sat) * step(0.24, v_vert_col.b);
                float is_rune = step(0.65, v_vert_col.r) * step(0.45, v_vert_col.g) * step(v_vert_col.b, 0.35);
                ALBEDO = v_vert_col.rgb * (0.93 + 0.14 * h0);
                METALLIC = clamp(u_metallic_tint + is_metal * 0.62 + is_rune * 0.45, 0.0, 0.9);
                ROUGHNESS = clamp(u_roughness_base - is_metal * 0.36 - is_rune * 0.25 + (h0 - 0.5) * 0.12, 0.24, 0.95);
                SPECULAR = 0.35;
            }
            """ };
        return new ShaderMaterial { Shader = shader };
    }

    private static ArrayMesh BuildLeftForearmBracerMesh(Material material)
    {
        ReadOnlySpan<MicroVoxelBox> parts = stackalloc MicroVoxelBox[]
        {
            new(new(0.0f, 0.000f, -0.045f), new(0.098f, 0.096f, 0.075f), DwarfTunicDark),
            new(new(0.0f, 0.046f, -0.045f), new(0.082f, 0.012f, 0.068f), DwarfTunicMid),
            new(new(0.0f, 0.000f, -0.105f), new(0.094f, 0.090f, 0.055f), DwarfTunicMid),
            new(new(0.0f, 0.000f, -0.200f), new(0.086f, 0.082f, 0.140f), BracerLeatherDark),
            new(new(0.0f, 0.039f, -0.200f), new(0.076f, 0.010f, 0.126f), BracerLeatherLight),
            new(new(0.0f, 0.000f, -0.155f), new(0.094f, 0.088f, 0.022f), IronBandDark),
            new(new(0.0f, 0.044f, -0.155f), new(0.080f, 0.008f, 0.018f), IronBandEdge),
            new(new(0.0f, 0.000f, -0.245f), new(0.090f, 0.084f, 0.022f), IronBandDark),
            new(new(0.0f, 0.042f, -0.245f), new(0.076f, 0.008f, 0.018f), IronBandEdge),
            new(new(0.0f, 0.045f, -0.200f), new(0.020f, 0.006f, 0.056f), RuneEtchAmber),
            new(new(0.0f, 0.000f, -0.285f), new(0.070f, 0.056f, 0.032f), DwarfSkinShadow),
        };
        return BuildMicroVoxelArrayMesh(parts, material);
    }

    private static ArrayMesh BuildLeftPalmMesh(Material material)
    {
        ReadOnlySpan<MicroVoxelBox> parts = stackalloc MicroVoxelBox[]
        {
            new(new(0.002f, -0.002f, -0.042f), new(0.076f, 0.032f, 0.082f), DwarfSkinMid),
            new(new(0.000f,  0.012f, -0.046f), new(0.068f, 0.012f, 0.066f), DwarfSkinHighlight),
            new(new(0.010f, -0.016f, -0.030f), new(0.054f, 0.012f, 0.042f), DwarfSkinShadow),
            new(new(0.000f,  0.004f, -0.078f), new(0.074f, 0.026f, 0.016f), DwarfSkinHighlight),
            new(new(0.036f, -0.004f, -0.024f), new(0.022f, 0.024f, 0.030f), DwarfSkinMid),
        };
        return BuildMicroVoxelArrayMesh(parts, material);
    }

    private static ArrayMesh BuildFingerMesh(float totalLengthM, float widthM, Material material)
    {
        float proxLen = totalLengthM * 0.52f;
        float distLen = totalLengthM * 0.48f;
        float nailLen = MathF.Max(0.010f, distLen * 0.36f);
        ReadOnlySpan<MicroVoxelBox> parts = stackalloc MicroVoxelBox[]
        {
            new(new(0.0f, 0.000f, -proxLen * 0.5f), new(widthM, widthM * 0.92f, proxLen * 0.94f), DwarfSkinMid),
            new(new(0.0f, widthM * 0.42f, -proxLen * 0.85f), new(widthM * 0.88f, widthM * 0.25f, 0.008f), DwarfSkinCrease),
            new(new(0.0f, -0.001f, -(proxLen + distLen * 0.5f)), new(widthM * 0.88f, widthM * 0.82f, distLen * 0.92f), DwarfSkinShadow),
            new(new(0.0f, widthM * 0.32f, -(totalLengthM - nailLen * 0.5f)), new(widthM * 0.70f, widthM * 0.24f, nailLen), DwarfNailContrast),
        };
        return BuildMicroVoxelArrayMesh(parts, material);
    }

    private static ArrayMesh BuildDwarvenBootMesh(bool isLeft, Material material)
    {
        float outerSign = isLeft ? -1.0f : 1.0f;
        ReadOnlySpan<MicroVoxelBox> parts = stackalloc MicroVoxelBox[]
        {
            new(new(0.0f, 0.011f, -0.025f), new(0.118f, 0.022f, 0.228f), BootSoleIron),
            new(new(0.0f, 0.010f,  0.062f), new(0.112f, 0.020f, 0.056f), BootSoleIron),
            new(new(0.0f, 0.050f, -0.012f), new(0.110f, 0.060f, 0.190f), BootLeatherDark),
            new(new(0.0f, 0.044f, -0.106f), new(0.114f, 0.046f, 0.072f), BootSteelDark),
            new(new(0.0f, 0.064f, -0.100f), new(0.094f, 0.016f, 0.056f), BootSteelHighlight),
            new(new(0.0f, 0.125f,  0.018f), new(0.104f, 0.105f, 0.114f), BootLeatherDark),
            new(new(0.0f, 0.100f,  0.014f), new(0.114f, 0.022f, 0.122f), BracerLeatherLight),
            new(new(outerSign * 0.058f, 0.100f, 0.014f), new(0.012f, 0.026f, 0.026f), RuneEtchAmber),
            new(new(0.0f, 0.168f, -0.032f), new(0.112f, 0.088f, 0.030f), BootSteelDark),
            new(new(0.0f, 0.172f, -0.048f), new(0.086f, 0.064f, 0.010f), BootSteelHighlight),
            new(new(0.0f, 0.172f, -0.054f), new(0.024f, 0.044f, 0.008f), RuneEtchAmber),
        };
        return BuildMicroVoxelArrayMesh(parts, material);
    }

    private static ArrayMesh BuildMicroVoxelArrayMesh(ReadOnlySpan<MicroVoxelBox> boxes, Material material)
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);
        for (int i = 0; i < boxes.Length; i++)
        {
            ref readonly MicroVoxelBox b = ref boxes[i];
            GVector3 half = b.Size * 0.5f;
            GColor col = new(((b.ColorRgba >> 16) & 0xFF) / 255.0f, ((b.ColorRgba >> 8) & 0xFF) / 255.0f, (b.ColorRgba & 0xFF) / 255.0f, 1.0f);
            AddCwQuad(st, b.Center, half, new(-1, 1, 1), new(1, 1, 1), new(1, 1, -1), new(-1, 1, -1), GVector3.Up, ScaleColor(col, 1.14f));
            AddCwQuad(st, b.Center, half, new(-1, -1, -1), new(1, -1, -1), new(1, -1, 1), new(-1, -1, 1), GVector3.Down, ScaleColor(col, 0.68f));
            AddCwQuad(st, b.Center, half, new(-1, -1, 1), new(1, -1, 1), new(1, 1, 1), new(-1, 1, 1), GVector3.Back, ScaleColor(col, 1.00f));
            AddCwQuad(st, b.Center, half, new(1, -1, -1), new(-1, -1, -1), new(-1, 1, -1), new(1, 1, -1), GVector3.Forward, ScaleColor(col, 0.90f));
            AddCwQuad(st, b.Center, half, new(1, -1, 1), new(1, -1, -1), new(1, 1, -1), new(1, 1, 1), GVector3.Right, ScaleColor(col, 0.88f));
            AddCwQuad(st, b.Center, half, new(-1, -1, -1), new(-1, -1, 1), new(-1, 1, 1), new(-1, 1, -1), GVector3.Left, ScaleColor(col, 0.86f));
        }
        ArrayMesh mesh = st.Commit();
        if (mesh.GetSurfaceCount() > 0) mesh.SurfaceSetMaterial(0, material);
        return mesh;
    }

    private static GColor ScaleColor(GColor c, float factor) =>
        new(Mathf.Clamp(c.R * factor, 0.0f, 1.0f), Mathf.Clamp(c.G * factor, 0.0f, 1.0f), Mathf.Clamp(c.B * factor, 0.0f, 1.0f), 1.0f);

    private static void AddCwQuad(SurfaceTool st, GVector3 center, GVector3 half,
        GVector3 c0, GVector3 c1, GVector3 c2, GVector3 c3, GVector3 normal, GColor color)
    {
        st.SetNormal(normal); st.SetColor(color);
        GVector3 p0 = center + new GVector3(c0.X * half.X, c0.Y * half.Y, c0.Z * half.Z);
        GVector3 p1 = center + new GVector3(c1.X * half.X, c1.Y * half.Y, c1.Z * half.Z);
        GVector3 p2 = center + new GVector3(c2.X * half.X, c2.Y * half.Y, c2.Z * half.Z);
        GVector3 p3 = center + new GVector3(c3.X * half.X, c3.Y * half.Y, c3.Z * half.Z);
        // Strict Godot 4 Clockwise (CW) front-facing winding for cull_back
        st.AddVertex(p0); st.AddVertex(p2); st.AddVertex(p1);
        st.AddVertex(p0); st.AddVertex(p3); st.AddVertex(p2);
    }
}
