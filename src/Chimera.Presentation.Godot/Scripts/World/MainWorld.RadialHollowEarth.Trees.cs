using System;
using System.Threading.Tasks;
using Chimera.Core.HollowEarthRadial;
using Chimera.Core.Voxels;
using Godot;
using GColor = Godot.Color;
using GVector2 = Godot.Vector2;
using GVector3 = Godot.Vector3;

namespace Chimera.Presentation.Godot.World;

/// <summary>
/// Smooth organic radial flora and dramatic waterfall rendering for Hollow Earth (<c>--radial-hollow-earth</c>)
/// and Floating Planetoids. Consumes <see cref="RadialFloraField"/> and orients every tree strictly
/// along <c>up = tree.UpDirection</c> (<c>-gDir</c> toward Dragon Sun on the Hollow Earth shell,
/// outward <c>+normalize(pos - planet.Center)</c> on planetoids). Uses sculpted multi-lobe canopies,
/// fluted bioluminescent mushroom caps, flared buttress trunks, catenary hanging vines, and
/// wide cavity + floating-monolith waterfalls with soft radial plunge-pool mist.
/// </summary>
public partial class MainWorld
{
    private const float TwoPiTrees = MathF.PI * 2.0f;

    private RadialFloraField? _radialFloraField;
    private MultiMesh? _radialTreeTrunkMultiMesh;
    private MultiMeshInstance3D? _radialTreeTrunkMultiMeshInst;
    private MultiMesh? _radialPalmTrunkMultiMesh;
    private MultiMeshInstance3D? _radialPalmTrunkMultiMeshInst;
    private MultiMesh? _radialTreeCanopyMultiMesh;
    private MultiMeshInstance3D? _radialTreeCanopyMultiMeshInst;
    private MultiMesh? _radialMushroomCapMultiMesh;
    private MultiMeshInstance3D? _radialMushroomCapMultiMeshInst;
    private MultiMesh? _radialMushroomStemMultiMesh;
    private MultiMeshInstance3D? _radialMushroomStemMultiMeshInst;
    private MultiMesh? _radialFernMultiMesh;
    private MultiMeshInstance3D? _radialFernMultiMeshInst;
    private MultiMesh? _radialHangingVineMultiMesh;
    private MultiMeshInstance3D? _radialHangingVineMultiMeshInst;
    private MultiMesh? _radialPineCanopyMultiMesh;
    private MultiMeshInstance3D? _radialPineCanopyMultiMeshInst;
    private MultiMesh? _radialRedwoodCrownMultiMesh;
    private MultiMeshInstance3D? _radialRedwoodCrownMultiMeshInst;
    private MultiMesh? _radialCactusMultiMesh;
    private MultiMeshInstance3D? _radialCactusMultiMeshInst;
    private MultiMesh? _radialBasaltVentMultiMesh;
    private MultiMeshInstance3D? _radialBasaltVentMultiMeshInst;
    private MultiMesh? _radialCrystalSpireMultiMesh;
    private MultiMeshInstance3D? _radialCrystalSpireMultiMeshInst;
    private MultiMesh? _radialPlungePoolMultiMesh;
    private MultiMeshInstance3D? _radialPlungePoolMultiMeshInst;
    private MultiMesh? _radialWaterfallSourceRockMultiMesh;
    private MultiMeshInstance3D? _radialWaterfallSourceRockMultiMeshInst;
    private MultiMesh? _radialHorizonSilhouetteMultiMesh;
    private MultiMeshInstance3D? _radialHorizonSilhouetteMultiMeshInst;
    private ShaderMaterial? _radialHorizonSilhouetteMaterial;
    private GVector3 _lastProofFloraPlayerPos;
    private bool _hasLastProofFloraPlayerPos;
    private const int HorizonSilhouetteTargetCards = 14000;
    private const int HorizonSilhouetteMaxCandidates = 48000;
    private readonly bool[] _horizonCandValid = new bool[HorizonSilhouetteMaxCandidates];
    private readonly Basis[] _horizonCandBasis = new Basis[HorizonSilhouetteMaxCandidates];
    private readonly GVector3[] _horizonCandPos = new GVector3[HorizonSilhouetteMaxCandidates];
    private readonly GColor[] _horizonCandCol = new GColor[HorizonSilhouetteMaxCandidates];
    private readonly float[] _radialHorizonSilhouetteBuffer = new float[HorizonSilhouetteTargetCards * AaaGrassSystem.MultiMeshFloatsPerInstance];

    private const int RadialFloraClusterCount = 24;
    private const int FloraLayerTreeTrunk = 0;
    private const int FloraLayerPalmTrunk = 1;
    private const int FloraLayerTreeCanopy = 2;
    private const int FloraLayerMushroomCap = 3;
    private const int FloraLayerMushroomStem = 4;
    private const int FloraLayerFern = 5;
    private const int FloraLayerHangingVine = 6;
    private const int FloraLayerPineCanopy = 7;
    private const int FloraLayerRedwoodCrown = 8;
    private const int FloraLayerCactus = 9;
    private const int FloraLayerBasaltVent = 10;
    private const int FloraLayerCrystalSpire = 11;
    private const int FloraLayerAmethystGeode = 12;
    private const int FloraLayerSurfaceBoulder = 13;
    private const int FloraLayerRootMound = 14;
    private const int FloraLayerSmallCacti = 15;
    private const int FloraLayerSmallMushroom = 16;
    private const int FloraLayerDropPod = 17;
    private const int FloraLayerHorizonSilhouette = 18;
    private const int RadialFloraClusterLayerCount = 19;

    private MultiMesh? _radialSwampTrunkMultiMesh;
    private MultiMeshInstance3D? _radialSwampTrunkInst;
    private MultiMesh? _radialSwampCanopyMultiMesh;
    private MultiMeshInstance3D? _radialSwampCanopyInst;
    private ShaderMaterial? _radialSwampCanopyMat;
    private MultiMesh? _radialErdtreeTrunkMultiMesh;
    private MultiMeshInstance3D? _radialErdtreeTrunkInst;
    private MultiMesh? _radialErdtreeCanopyMultiMesh;
    private MultiMeshInstance3D? _radialErdtreeCanopyInst;
    private ShaderMaterial? _radialErdtreeCanopyMat;
    private MultiMesh? _radialVineCurtainMultiMesh;
    private MultiMeshInstance3D? _radialVineCurtainInst;
    private ShaderMaterial? _radialVineCurtainMat;
    private bool _radialSwampErdtreeDirty = true;

    private void RefreshRadialTreesIfRecentered(System.Numerics.Vector3 playerPos)
    {
        if (_radialFloraField == null || _radialHollowLoop == null) return;
        System.Numerics.Vector3 offset = playerPos - _radialHollowConfig.SphereCenter;
        float lenSq = offset.LengthSquared();
        System.Numerics.Vector3 unitDir = lenSq > 1e-8f ? offset / MathF.Sqrt(lenSq) : -System.Numerics.Vector3.UnitY;
        bool recentered = false;
        if (_radialHollowConfig.InnerRadius >= 1500.0f)
        {
            float arcDist = System.Numerics.Vector3.Distance(unitDir, _radialFloraActiveDir) * _radialHollowConfig.InnerRadius;
            if (arcDist >= 140.0f)
            {
                recentered = _radialFloraField.RecenterHollowTreesAround(
                    in _radialHollowConfig,
                    in _radialPlanetoidField,
                    _radialHollowLoop.DragonSun,
                    unitDir);
                if (recentered)
                {
                    _radialFloraActiveDir = unitDir;
                }
            }
        }
        bool proofTeleported = _autoCaptureRadialBiomeProof &&
            (!_hasLastProofFloraPlayerPos ||
             _lastProofFloraPlayerPos.DistanceSquaredTo(new GVector3(playerPos.X, playerPos.Y, playerPos.Z)) > 16.0f);
        if (recentered || proofTeleported)
        {
            EnsureRadialTreesInitializedUnsafe(forceRebuild: true);
            return;
        }
        if (_radialClusterUploadPending)
        {
            StepRadialClusterUploadsWithBudget(0.40);
        }
        UpdateRadialFloraClusterVisibility();
        UpdateRadialFloraFx(playerPos);
        SyncTreePhenologyPresentationUnsafe();
    }

    private void EnsureRadialClusterLayersCreatedUnsafe(GVector3 sphereCenter)
    {
        if (_radialHollowRoot == null || !IsInstanceValid(_radialHollowRoot)) return;
        if (_radialFloraLayers[FloraLayerTreeTrunk] != null &&
            _radialFloraLayers[FloraLayerTreeTrunk]!.Instances[0] != null &&
            IsInstanceValid(_radialFloraLayers[FloraLayerTreeTrunk]!.Instances[0]))
        {
            _radialSurfaceBoulderMaterial?.SetShaderParameter(UniformSphereCenter, sphereCenter);
            _radialGroundDetailMaterial?.SetShaderParameter(UniformSphereCenter, sphereCenter);
            _radialHorizonSilhouetteMaterial?.SetShaderParameter("u_sphere_center", sphereCenter);
            return;
        }

        Material barkMat = CreateRadialBarkShaderMaterial();
        _radialBarkMaterial = barkMat as ShaderMaterial;
        EnsureFallenPalmFrondsLayerInitialized();
        var vineMat = new ShaderMaterial
        {
            Shader = new Shader
            {
                Code = """
                    shader_type spatial;
                    render_mode depth_draw_opaque, cull_disabled, diffuse_burley;
                    varying vec2 v_uv;
                    varying float v_hang_t;
                    varying vec3 v_tang_view;
                    varying vec3 v_bitang_view;
                    float vine_leaf_bump(vec2 uv) {
                        float u_s = (uv.x - 0.5) * 2.0;
                        float au = abs(u_s);
                        float midrib = -exp(-au * 18.0) * 0.68;
                        float lat = pow(0.5 + 0.5 * cos((uv.y * 22.0 - au * 8.5) * 3.14159265), 2.8) * smoothstep(0.06, 0.24, au) * 0.50;
                        float micro = 0.14 * sin(uv.x * 48.0) * cos(uv.y * 54.0);
                        return midrib + lat + micro;
                    }
                    void vertex() {
                        v_uv = UV;
                        float tipWeight = clamp(-VERTEX.y, 0.0, 1.0);
                        v_hang_t = tipWeight;
                        VERTEX.x += sin(TIME * 1.65 + tipWeight * 5.0 + VERTEX.z * 3.0) * 0.08 * tipWeight;
                        VERTEX.z += cos(TIME * 1.25 + tipWeight * 4.0) * 0.05 * tipWeight;
                        vec3 n = normalize(NORMAL);
                        vec3 up_r = abs(n.y) < 0.92 ? vec3(0.0, 1.0, 0.0) : vec3(1.0, 0.0, 0.0);
                        vec3 tang = normalize(cross(up_r, n));
                        v_tang_view = normalize((MODELVIEW_MATRIX * vec4(tang, 0.0)).xyz);
                        v_bitang_view = normalize((MODELVIEW_MATRIX * vec4(cross(n, tang), 0.0)).xyz);
                    }
                    void fragment() {
                        if (v_uv.y < -0.05) {
                            ALPHA = 1.0;
                            ALPHA_SCISSOR_THRESHOLD = 0.44;
                            float eps = 0.014;
                            float s0 = 0.5 + 0.5 * sin(v_uv.x * 31.4159 + v_uv.y * 28.0);
                            float sx = 0.5 + 0.5 * sin((v_uv.x + eps) * 31.4159 + v_uv.y * 28.0);
                            float sy = 0.5 + 0.5 * sin(v_uv.x * 31.4159 + (v_uv.y + eps) * 28.0);
                            vec3 n_stem = normalize(NORMAL - normalize(v_tang_view) * ((sx - s0) * 1.6) - normalize(v_bitang_view) * ((sy - s0) * 1.1));
                            NORMAL = FRONT_FACING ? n_stem : -n_stem;
                            ALBEDO = COLOR.rgb * vec3(0.76, 0.72, 0.48) * mix(0.74, 1.14, s0);
                            ROUGHNESS = 0.88;
                            SPECULAR = 0.14;
                        } else {
                            float t = clamp(v_uv.y, 0.0, 1.0);
                            float u_s = (v_uv.x - 0.5) * 2.0;
                            float petiole = (1.0 - smoothstep(0.04, 0.09, abs(u_s))) * step(t, 0.18);
                            float tooth = 1.0 - 0.17 * max(0.0, sin(t * 26.0));
                            float blade_w = 0.92 * pow(sin(clamp((t - 0.04) / 0.96, 0.0, 1.0) * 3.14159265), 0.62) * (1.12 - 0.24 * t) * tooth;
                            float blade = step(0.04, t) * (1.0 - smoothstep(blade_w * 0.78, blade_w + 0.025, abs(u_s)));
                            ALPHA = max(petiole, blade);
                            ALPHA_SCISSOR_THRESHOLD = 0.44;
                            float h0 = vine_leaf_bump(v_uv);
                            float hx = vine_leaf_bump(v_uv + vec2(0.014, 0.0));
                            float hy = vine_leaf_bump(v_uv + vec2(0.0, 0.014));
                            vec3 n_leaf = normalize(NORMAL - normalize(v_tang_view) * ((hx - h0) * 2.2) - normalize(v_bitang_view) * ((hy - h0) * 2.2));
                            NORMAL = FRONT_FACING ? n_leaf : -n_leaf;
                            vec3 col = COLOR.rgb * mix(vec3(0.68, 0.76, 0.48), vec3(1.06, 1.16, 0.74), t * 0.75 + 0.25 * (1.0 - v_hang_t));
                            ALBEDO = col;
                            BACKLIGHT = col * vec3(0.95, 1.15, 0.54) * 0.55;
                            EMISSION = vec3(0.0);
                            ROUGHNESS = mix(0.68, 0.42, t);
                            SPECULAR = 0.26;
                        }
                    }
                    """
            }
        };

        var silShader = new Shader
        {
            Code = """
                shader_type spatial;
                render_mode blend_mix, depth_draw_opaque, cull_disabled, diffuse_burley;
                uniform vec3 u_sphere_center = vec3(0.0);
                uniform vec3 u_player_pos = vec3(0.0);
                uniform float u_inner_radius = 5000.0;
                varying vec3 v_world_pos;
                void vertex() {
                    v_world_pos = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
                }
                void fragment() {
                    float view_dist = distance(v_world_pos, u_player_pos);
                    float dist_scale = max(480.0, u_inner_radius);
                    float aerial_fog = (1.0 - exp(-max(0.0, view_dist - 110.0) / (dist_scale * 1.45))) * 0.62;
                    vec3 view_dir = normalize(v_world_pos - u_player_pos);
                    vec3 sun_dir = normalize(u_sphere_center - u_player_pos);
                    float cos_theta = dot(view_dir, sun_dir);
                    float g = 0.62;
                    float hg = (1.0 - g * g) / (4.0 * 3.14159265 * pow(max(0.05, 1.0 + g * g - 2.0 * g * cos_theta), 1.5));
                    float mie = clamp(hg * 0.34, 0.0, 0.55);
                    vec3 fog_col = mix(vec3(0.08, 0.30, 0.31), vec3(0.18, 0.42, 0.38), clamp(mie * 0.65, 0.0, 1.0));
                    vec3 lit = COLOR.rgb * mix(0.76, 1.00, clamp(UV.y, 0.0, 1.0));
                    ALBEDO = mix(lit, fog_col, clamp(aerial_fog, 0.0, 0.62));
                    EMISSION = COLOR.rgb * 0.06 + fog_col * (aerial_fog * 0.12);
                    ROUGHNESS = 0.90;
                    SPECULAR = 0.08;
                }
                """
        };
        var silMat = new ShaderMaterial { Shader = silShader };
        silMat.SetShaderParameter("u_sphere_center", sphereCenter);
        silMat.SetShaderParameter("u_player_pos", sphereCenter);
        silMat.SetShaderParameter("u_inner_radius", _radialHollowConfig.InnerRadius);
        _radialHorizonSilhouetteMaterial = silMat;

        _radialAmethystGeodeMaterial ??= CreateRadialAmethystGeodeShaderMaterial();
        _radialSurfaceBoulderMaterial ??= CreateRadialSurfaceBoulderShaderMaterial(sphereCenter);
        _radialSurfaceBoulderMaterial.SetShaderParameter(UniformSphereCenter, sphereCenter);
        _radialGroundDetailMaterial ??= CreateRadialGroundDetailShaderMaterial(sphereCenter);
        _radialDropPodMaterial ??= CreateRadialDropPodShaderMaterial(sphereCenter);

        Material mushroomMat = CreateRadialMushroomShaderMaterial(sphereCenter);
        Material coniferMat = CreateUpgradedConiferNeedleShaderMaterial();

        void InitLayer(int idx, string name, ArrayMesh mesh, Material mat, bool useCustomData, bool castShadowsNear)
        {
            var layer = new RadialClusteredFloraLayer
            {
                BaseName = name,
                Mesh = mesh,
                Material = mat,
                UseCustomData = useCustomData,
                CastShadowsNear = castShadowsNear
            };
            var mm0 = new MultiMesh
            {
                TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
                UseColors = true,
                UseCustomData = useCustomData,
                InstanceCount = 64,
                VisibleInstanceCount = 0,
                Mesh = mesh
            };
            var inst0 = new MultiMeshInstance3D
            {
                Name = $"{name}_C0",
                Multimesh = mm0,
                MaterialOverride = mat,
                CastShadow = castShadowsNear ? GeometryInstance3D.ShadowCastingSetting.On : GeometryInstance3D.ShadowCastingSetting.Off,
                Visible = false
            };
            _radialHollowRoot!.AddChild(inst0);
            layer.MultiMeshes[0] = mm0;
            layer.Instances[0] = inst0;
            _radialFloraLayers[idx] = layer;
        }

        InitLayer(FloraLayerTreeTrunk, "RadialOrganicTreeTrunks", BuildFlaredButtressTrunkMesh(0.42f, 0.105f, 1.0f, 14), barkMat, true, true);
        InitLayer(FloraLayerPalmTrunk, "RadialRingedPalmTrunks", BuildRingedPalmTrunkMesh(0.26f, 0.11f, 1.0f, 12), barkMat, true, true);
        InitLayer(FloraLayerTreeCanopy, "RadialOrganicTreeCanopies", BuildOrganicCanopyClusterMesh(), CreateUpgradedRadialCanopyShaderMaterial(sphereCenter), false, true);
        InitLayer(FloraLayerMushroomCap, "RadialBioluminescentMushrooms", BuildFlutedMushroomCapMesh(), mushroomMat, false, true);
        InitLayer(FloraLayerMushroomStem, "RadialBioluminescentMushroomStems", BuildBioluminescentMushroomStemMesh(), barkMat, true, true);
        InitLayer(FloraLayerFern, "RadialTropicalFerns", BuildFernFrondClusterMesh(), CreateUpgradedRadialFernShaderMaterial(sphereCenter), false, false);
        InitLayer(FloraLayerHangingVine, "RadialHangingBioluminescentVines", BuildCurvedVineMesh(), vineMat, false, true);
        InitLayer(FloraLayerPineCanopy, "RadialAlpinePineCrowns", BuildConiferPineCrownMesh(), coniferMat, false, true);
        InitLayer(FloraLayerRedwoodCrown, "RadialGiantRedwoodCrowns", BuildRedwoodBoughCrownMesh(), coniferMat, false, true);
        InitLayer(FloraLayerCactus, "RadialMesaSaguaroCacti", BuildSaguaroCactusMesh(), CreateUpgradedRadialCactusShaderMaterial(sphereCenter), false, true);
        InitLayer(FloraLayerBasaltVent, "RadialVolcanicBasaltVents", BuildVolcanicBasaltVentMesh(), CreateRadialBasaltVentShaderMaterial(), false, false);
        InitLayer(FloraLayerCrystalSpire, "RadialAmethystCrystalSpires", BuildAmethystCrystalSpireMesh(), CreateRadialCrystalShaderMaterial(), false, true);
        InitLayer(FloraLayerAmethystGeode, "RadialAmethystGeodeVeins", BuildAmethystGeodeVeinMesh(), _radialAmethystGeodeMaterial, false, false);
        InitLayer(FloraLayerSurfaceBoulder, "RadialSurfaceBoulders", BuildCraggySurfaceBoulderMesh(), _radialSurfaceBoulderMaterial, false, false);
        InitLayer(FloraLayerRootMound, "RadialFloraRootSoilMounds", BuildGroundDetailAndRootMoundMesh(), _radialGroundDetailMaterial, false, false);
        InitLayer(FloraLayerSmallCacti, "RadialPeyoteBarrelCacti", BuildPeyoteOrnateBarrelMesh(), CreateUpgradedRadialCactusShaderMaterialV2(sphereCenter), false, false);
        InitLayer(FloraLayerSmallMushroom, "RadialUnderstoryMushrooms", BuildFlutedMushroomCapMesh(), CreateRadialMushroomShaderMaterialV2(sphereCenter), false, false);
        InitLayer(FloraLayerDropPod, "RadialGlowingDropPods", BuildGlowingDropPodMesh(), _radialDropPodMaterial, false, false);
        InitLayer(FloraLayerHorizonSilhouette, "RadialHorizonSilhouetteCards", BuildCwHorizonSilhouetteCardMesh(), silMat, true, false);

        _radialTreeTrunkMultiMesh = _radialFloraLayers[FloraLayerTreeTrunk]!.MultiMeshes[0];
        _radialTreeTrunkMultiMeshInst = _radialFloraLayers[FloraLayerTreeTrunk]!.Instances[0];
        _radialPalmTrunkMultiMesh = _radialFloraLayers[FloraLayerPalmTrunk]!.MultiMeshes[0];
        _radialPalmTrunkMultiMeshInst = _radialFloraLayers[FloraLayerPalmTrunk]!.Instances[0];
        _radialTreeCanopyMultiMesh = _radialFloraLayers[FloraLayerTreeCanopy]!.MultiMeshes[0];
        _radialTreeCanopyMultiMeshInst = _radialFloraLayers[FloraLayerTreeCanopy]!.Instances[0];
        _radialMushroomCapMultiMesh = _radialFloraLayers[FloraLayerMushroomCap]!.MultiMeshes[0];
        _radialMushroomCapMultiMeshInst = _radialFloraLayers[FloraLayerMushroomCap]!.Instances[0];
        _radialMushroomStemMultiMesh = _radialFloraLayers[FloraLayerMushroomStem]!.MultiMeshes[0];
        _radialMushroomStemMultiMeshInst = _radialFloraLayers[FloraLayerMushroomStem]!.Instances[0];
        _radialFernMultiMesh = _radialFloraLayers[FloraLayerFern]!.MultiMeshes[0];
        _radialFernMultiMeshInst = _radialFloraLayers[FloraLayerFern]!.Instances[0];
        _radialHangingVineMultiMesh = _radialFloraLayers[FloraLayerHangingVine]!.MultiMeshes[0];
        _radialHangingVineMultiMeshInst = _radialFloraLayers[FloraLayerHangingVine]!.Instances[0];
        _radialPineCanopyMultiMesh = _radialFloraLayers[FloraLayerPineCanopy]!.MultiMeshes[0];
        _radialPineCanopyMultiMeshInst = _radialFloraLayers[FloraLayerPineCanopy]!.Instances[0];
        _radialRedwoodCrownMultiMesh = _radialFloraLayers[FloraLayerRedwoodCrown]!.MultiMeshes[0];
        _radialRedwoodCrownMultiMeshInst = _radialFloraLayers[FloraLayerRedwoodCrown]!.Instances[0];
        _radialCactusMultiMesh = _radialFloraLayers[FloraLayerCactus]!.MultiMeshes[0];
        _radialCactusMultiMeshInst = _radialFloraLayers[FloraLayerCactus]!.Instances[0];
        _radialBasaltVentMultiMesh = _radialFloraLayers[FloraLayerBasaltVent]!.MultiMeshes[0];
        _radialBasaltVentMultiMeshInst = _radialFloraLayers[FloraLayerBasaltVent]!.Instances[0];
        _radialCrystalSpireMultiMesh = _radialFloraLayers[FloraLayerCrystalSpire]!.MultiMeshes[0];
        _radialCrystalSpireMultiMeshInst = _radialFloraLayers[FloraLayerCrystalSpire]!.Instances[0];
        _radialAmethystGeodeMultiMesh = _radialFloraLayers[FloraLayerAmethystGeode]!.MultiMeshes[0];
        _radialAmethystGeodeMultiMeshInst = _radialFloraLayers[FloraLayerAmethystGeode]!.Instances[0];
        _radialSurfaceBoulderMultiMesh = _radialFloraLayers[FloraLayerSurfaceBoulder]!.MultiMeshes[0];
        _radialSurfaceBoulderMultiMeshInst = _radialFloraLayers[FloraLayerSurfaceBoulder]!.Instances[0];
        _radialRootMoundMultiMesh = _radialFloraLayers[FloraLayerRootMound]!.MultiMeshes[0];
        _radialRootMoundMultiMeshInst = _radialFloraLayers[FloraLayerRootMound]!.Instances[0];
        _radialSmallCactiMultiMesh = _radialFloraLayers[FloraLayerSmallCacti]!.MultiMeshes[0];
        _radialSmallCactiMultiMeshInst = _radialFloraLayers[FloraLayerSmallCacti]!.Instances[0];
        _radialSmallMushroomsMultiMesh = _radialFloraLayers[FloraLayerSmallMushroom]!.MultiMeshes[0];
        _radialSmallMushroomsMultiMeshInst = _radialFloraLayers[FloraLayerSmallMushroom]!.Instances[0];
        _radialDropPodMultiMesh = _radialFloraLayers[FloraLayerDropPod]!.MultiMeshes[0];
        _radialDropPodMultiMeshInst = _radialFloraLayers[FloraLayerDropPod]!.Instances[0];
        _radialHorizonSilhouetteMultiMesh = _radialFloraLayers[FloraLayerHorizonSilhouette]!.MultiMeshes[0];
        _radialHorizonSilhouetteMultiMeshInst = _radialFloraLayers[FloraLayerHorizonSilhouette]!.Instances[0];
    }

    private void EnsureRadialTreesInitializedUnsafe(bool forceRebuild = false)
    {
        if (OS.GetThreadCallerId() != OS.GetMainThreadId()) return;
        if (_radialHollowRoot == null || !IsInstanceValid(_radialHollowRoot) || _radialHollowLoop == null) return;
        if (forceRebuild && _radialFloraAsyncInFlight) return;

        if (_radialFloraField == null)
        {
            _radialFloraField = new RadialFloraField(
                in _radialHollowConfig,
                in _radialPlanetoidField,
                _radialHollowLoop.DragonSun,
                microTickIndex: 0);
            _radialHollowLoop?.SetFloraField(_radialFloraField);
        }

        if (!forceRebuild && _radialInitialTreesBuilt &&
            _radialFloraLayers[FloraLayerTreeTrunk] != null &&
            IsInstanceValid(_radialFloraLayers[FloraLayerTreeTrunk]!.Instances[0]) &&
            IsInstanceValid(_radialLeafCardMultiMeshInst))
        {
            return;
        }

        int treeCount = _radialFloraField.Count;
        if (treeCount <= 0) return;

        float innerR = _radialHollowConfig.InnerRadius;
        GVector3 sphereCenter = new(
            _radialHollowConfig.SphereCenter.X,
            _radialHollowConfig.SphereCenter.Y,
            _radialHollowConfig.SphereCenter.Z);

        GVector3 proofPlayerPos = new(
            _radialHollowSnapshot.PlayerBody.Position.X,
            _radialHollowSnapshot.PlayerBody.Position.Y,
            _radialHollowSnapshot.PlayerBody.Position.Z);
        if (proofPlayerPos.LengthSquared() < 1e-6f)
        {
            proofPlayerPos = new GVector3(
                _radialHollowLoop!.PlayerBody.Position.X,
                _radialHollowLoop.PlayerBody.Position.Y,
                _radialHollowLoop.PlayerBody.Position.Z);
        }
        _lastProofFloraPlayerPos = proofPlayerPos;
        _hasLastProofFloraPlayerPos = true;

        EnsureRadialClusterLayersCreatedUnsafe(sphereCenter);
        EnsureGrassAndDetailLayersInitialized(sphereCenter);
        EnsureUpgradedRadialLeafCardLayerUnsafe(sphereCenter);

        System.Numerics.Vector3 focusDir = _radialFloraActiveDir.LengthSquared() > 1e-6f
            ? System.Numerics.Vector3.Normalize(_radialFloraActiveDir)
            : -System.Numerics.Vector3.UnitY;

        BuildRadialFloraStagingBatches(
            _radialFloraField,
            in _radialHollowConfig,
            proofPlayerPos,
            focusDir,
            _autoCaptureRadialBiomeProof,
            useLiveTargets: true,
            world: _radialHollowVoxelWorld ?? _radialHollowLoop!.World);

        if (forceRebuild && _radialInitialTreesBuilt && _radialHollowConfig.InnerRadius >= 1500.0f && !_autoCaptureRadialBiomeProof)
        {
            _radialClusterUploadPending = true;
            _radialClusterUploadClusterCursor = 0;
            _radialClusterUploadLayerCursor = 0;
            StepRadialClusterUploadsWithBudget(1.5);
        }
        else
        {
            for (int c = 0; c < RadialFloraClusterCount; c++)
            {
                for (int l = 0; l < RadialFloraClusterLayerCount; l++)
                {
                    UploadFloraLayerCluster(l, c);
                }
            }
            _radialClusterUploadPending = false;
        }
        _radialInitialTreesBuilt = true;
        _radialFloraCullDirty = true;
        _grassAndDetailDirty = true;

        _radialHorizonSilhouetteMaterial?.SetShaderParameter("u_player_pos", proofPlayerPos);
        UpdateRadialFloraClusterVisibility();
        _radialSwampErdtreeDirty = true;
        EnsureSwampErdtreeAndVineLayersInitialized(sphereCenter);
        RebuildSwampErdtreeAndVineLayersUnsafe();
        UpdateRadialFloraFx(_radialHollowLoop!.PlayerBody.Position);
        SeedTreePhenologyFromSlots();
        SyncTreePhenologyPresentationUnsafe();
    }

    private void EnsureUpgradedRadialLeafCardLayerUnsafe(GVector3 sphereCenter)
    {
        if (_radialLeafCardMultiMeshInst != null && IsInstanceValid(_radialLeafCardMultiMeshInst)) return;
        _radialLeafCardMaterial = CreateUpgradedRadialLeafCardShaderMaterial(sphereCenter);
        _radialLeafCardMultiMesh = new MultiMesh
        {
            TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
            UseColors = true,
            UseCustomData = true,
            InstanceCount = MaxLod0LeafCards,
            VisibleInstanceCount = 0,
            Mesh = BuildDenseSerratedLeafSprayClusterMesh()
        };
        _radialLeafCardMultiMeshInst = new MultiMeshInstance3D
        {
            Name = "RadialForegroundLeafCards",
            Multimesh = _radialLeafCardMultiMesh,
            MaterialOverride = _radialLeafCardMaterial,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
        };
        _radialHollowRoot!.AddChild(_radialLeafCardMultiMeshInst);
        _floraFxDirty = true;
    }

    private static ArrayMesh BuildDenseSerratedLeafSprayClusterMesh()
    {
        // 3 intersecting canted octagonal leaf-spray planes per instance (3x crown density, zero extra CPU loop cost)
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);
        const int sides = 8;
        GColor innerCol = new(0.76f, 0.80f, 0.68f, 1.0f);
        GColor outerCol = new(1.06f, 1.08f, 0.94f, 1.0f);
        Span<float> yAngles = stackalloc float[] { 0.0f, 0.92f, -0.92f };
        Span<float> xTilts = stackalloc float[] { 0.0f, 0.30f, -0.30f };
        for (int p = 0; p < 3; p++)
        {
            Basis rot = new Basis(GVector3.Up, yAngles[p]) * new Basis(GVector3.Right, xTilts[p]);
            float radius = p == 0 ? 0.64f : 0.58f;
            GVector3 center = rot * new GVector3(0f, 0f, 0.05f);
            GVector3 centerN = (rot * GVector3.Back).Normalized();
            GVector2 uvCenter = new(0.5f, 0.5f);
            for (int s = 0; s < sides; s++)
            {
                float a0 = (TwoPiTrees * s) / sides + (MathF.PI / sides);
                float a1 = (TwoPiTrees * (s + 1)) / sides + (MathF.PI / sides);
                float c0 = MathF.Cos(a0), s0 = MathF.Sin(a0), c1 = MathF.Cos(a1), s1 = MathF.Sin(a1);
                GVector3 p0 = rot * new GVector3(c0 * radius, s0 * radius, -0.025f);
                GVector3 p1 = rot * new GVector3(c1 * radius, s1 * radius, -0.025f);
                GVector3 n0 = (rot * new GVector3(c0 * 0.22f, s0 * 0.22f, 0.97f)).Normalized();
                GVector3 n1 = (rot * new GVector3(c1 * 0.22f, s1 * 0.22f, 0.97f)).Normalized();
                EmitTriCwUv(st, center, p0, p1, centerN, n0, n1, innerCol, outerCol, outerCol,
                    uvCenter, new GVector2(0.5f + c0 * 0.49f, 0.5f - s0 * 0.49f), new GVector2(0.5f + c1 * 0.49f, 0.5f - s1 * 0.49f));
            }
        }
        return st.Commit();
    }

    private ShaderMaterial CreateUpgradedRadialCanopyShaderMaterial(GVector3 sphereCenter)
        => CreateTier2CanopyCardShaderMaterial(sphereCenter);

    private static ShaderMaterial CreateUpgradedConiferNeedleShaderMaterial()
    {
        return new ShaderMaterial
        {
            Shader = new Shader
            {
                Code = """
                    shader_type spatial;
                    render_mode depth_draw_opaque, cull_disabled, diffuse_burley;
                    varying vec2 v_uv;
                    varying vec3 v_tang_view;
                    varying vec3 v_bitang_view;
                    float conifer_needle_height(vec2 uv) {
                        float u_s = (uv.x - 0.5) * 2.0;
                        float au = abs(u_s);
                        float twig_ridge = exp(-au * 16.0) * 0.72;
                        float needle_ridge = pow(0.5 + 0.5 * cos((uv.y * 56.0 - au * 20.0) * 3.14159265), 2.0) * 0.58;
                        float shoot_rib = 0.26 * sin((uv.y * 10.5 - au * 3.4) * 3.14159265);
                        return twig_ridge + needle_ridge + shoot_rib;
                    }
                    void vertex() {
                        v_uv = UV;
                        float tip_w = smoothstep(0.25, 1.0, UV.y);
                        float phase = dot(MODEL_MATRIX[3].xyz, vec3(0.21, 0.29, 0.17));
                        VERTEX.x += sin(TIME * 1.85 + phase + UV.y * 3.0) * 0.022 * tip_w;
                        VERTEX.z += cos(TIME * 1.55 + phase * 1.3 + UV.x * 2.5) * 0.018 * tip_w;
                        vec3 n = normalize(NORMAL);
                        vec3 up_r = abs(n.y) < 0.92 ? vec3(0.0, 1.0, 0.0) : vec3(1.0, 0.0, 0.0);
                        vec3 tang = normalize(cross(up_r, n));
                        v_tang_view = normalize((MODELVIEW_MATRIX * vec4(tang, 0.0)).xyz);
                        v_bitang_view = normalize((MODELVIEW_MATRIX * vec4(cross(n, tang), 0.0)).xyz);
                    }
                    void fragment() {
                        float u_s = (v_uv.x - 0.5) * 2.0;
                        float au = abs(u_s);
                        float t = clamp(v_uv.y, 0.0, 1.0);
                        float rachis = (1.0 - smoothstep(0.04, 0.11, au * (0.62 + 0.52 * t))) * step(t, 0.94);
                        float shoot_band = abs(sin((t * 10.5 - au * 3.4) * 3.14159265));
                        float needle_comb = 0.5 + 0.5 * cos((t * 56.0 - au * 20.0) * 3.14159265);
                        float env = sin(clamp(t * 0.88 + 0.10, 0.0, 1.0) * 3.14159265);
                        float bristle_edge = env * (0.78 + 0.24 * needle_comb + 0.14 * shoot_band);
                        float tip_bristles = 1.0 - smoothstep(0.76, 1.0, t - 0.16 * needle_comb * (1.0 - au * 0.5));
                        float needle_mask = (1.0 - smoothstep(bristle_edge * 0.72, bristle_edge + 0.06, au))
                                          * smoothstep(0.22, 0.54, shoot_band * 0.62 + needle_comb * 0.38)
                                          * tip_bristles;
                        ALPHA = clamp(max(rachis, needle_mask), 0.0, 1.0);
                        ALPHA_SCISSOR_THRESHOLD = 0.44;

                        float h0 = conifer_needle_height(v_uv);
                        float hx = conifer_needle_height(v_uv + vec2(0.012, 0.0));
                        float hy = conifer_needle_height(v_uv + vec2(0.0, 0.012));
                        vec3 n_pert = normalize(NORMAL - normalize(v_tang_view) * ((hx - h0) * 2.4) - normalize(v_bitang_view) * ((hy - h0) * 2.4));
                        NORMAL = FRONT_FACING ? n_pert : -n_pert;

                        float tip_t = clamp(t * 0.78 + au * 0.28, 0.0, 1.0);
                        float is_frost = step(COLOR.g * 0.92, COLOR.b);
                        vec3 woody_twig = COLOR.rgb * vec3(0.56, 0.42, 0.28);
                        vec3 olive_sh = COLOR.rgb * vec3(0.54, 0.62, 0.40);
                        vec3 emerald_mid = COLOR.rgb * vec3(0.84, 1.06, 0.74);
                        vec3 sunlit_tip = mix(COLOR.rgb * vec3(1.18, 1.26, 0.58), COLOR.rgb * 1.14, is_frost);
                        vec3 col = mix(olive_sh, emerald_mid, smoothstep(0.14, 0.60, tip_t + needle_comb * 0.18));
                        col = mix(col, sunlit_tip, smoothstep(0.60, 0.98, tip_t));
                        col = mix(col, woody_twig, rachis * (1.0 - tip_t * 0.75) * 0.65);

                        ALBEDO = col * mix(0.86, 1.10, needle_comb);
                        BACKLIGHT = col * vec3(0.88, 1.08, 0.52) * 0.46;
                        EMISSION = col * 0.03;
                        ROUGHNESS = mix(0.84, 0.62, tip_t);
                        SPECULAR = 0.18;
                    }
                    """
            }
        };
    }

    private void EnsureRadialHorizonSilhouettesInitializedUnsafe(bool forceRebuild = false)
    {
        if (_radialHollowRoot == null || !IsInstanceValid(_radialHollowRoot) || _radialHollowLoop == null) return;
        bool alreadyBuilt = _radialHorizonSilhouetteMultiMeshInst != null && IsInstanceValid(_radialHorizonSilhouetteMultiMeshInst);
        if (!forceRebuild && alreadyBuilt) return;

        const int targetCards = HorizonSilhouetteTargetCards;
        const int maxCandidates = HorizonSilhouetteMaxCandidates;
        const float goldenAngle = 2.39996323f;

        System.Numerics.Vector3 sc = _radialHollowConfig.SphereCenter;
        float innerR = _radialHollowConfig.InnerRadius;
        float waterTableR = innerR + 0.35f;
        float minHorizonDist = innerR >= 1500.0f ? 145.0f : MathF.Max(60.0f, innerR * 0.25f);
        float maxHorizonDist = innerR * 2.15f;
        float minHorizonDistSq = minHorizonDist * minHorizonDist;
        float maxHorizonDistSq = maxHorizonDist * maxHorizonDist;
        GVector3 sphereCenter = new(sc.X, sc.Y, sc.Z);
        GVector3 focusPos = new(
            _radialHollowLoop.PlayerBody.Position.X,
            _radialHollowLoop.PlayerBody.Position.Y,
            _radialHollowLoop.PlayerBody.Position.Z);

        if (!alreadyBuilt)
        {
            var silShader = new Shader
            {
                Code = """
                    shader_type spatial;
                    render_mode blend_mix, depth_draw_opaque, cull_disabled, diffuse_burley;
                    uniform vec3 u_sphere_center = vec3(0.0);
                    uniform vec3 u_player_pos = vec3(0.0);
                    uniform float u_inner_radius = 5000.0;
                    varying vec3 v_world_pos;
                    void vertex() {
                        v_world_pos = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
                    }
                    void fragment() {
                        float view_dist = distance(v_world_pos, u_player_pos);
                        float dist_scale = max(480.0, u_inner_radius);
                        float aerial_fog = (1.0 - exp(-max(0.0, view_dist - 110.0) / (dist_scale * 1.45))) * 0.62;
                        vec3 view_dir = normalize(v_world_pos - u_player_pos);
                        vec3 sun_dir = normalize(u_sphere_center - u_player_pos);
                        float cos_theta = dot(view_dir, sun_dir);
                        float g = 0.62;
                        float hg = (1.0 - g * g) / (4.0 * 3.14159265 * pow(max(0.05, 1.0 + g * g - 2.0 * g * cos_theta), 1.5));
                        float mie = clamp(hg * 0.34, 0.0, 0.55);
                        vec3 fog_col = mix(vec3(0.08, 0.30, 0.31), vec3(0.18, 0.42, 0.38), clamp(mie * 0.65, 0.0, 1.0));
                        vec3 lit = COLOR.rgb * mix(0.76, 1.00, clamp(UV.y, 0.0, 1.0));
                        ALBEDO = mix(lit, fog_col, clamp(aerial_fog, 0.0, 0.62));
                        EMISSION = COLOR.rgb * 0.06 + fog_col * (aerial_fog * 0.12);
                        ROUGHNESS = 0.90;
                        SPECULAR = 0.08;
                    }
                    """
            };
            var silMat = new ShaderMaterial { Shader = silShader };
            silMat.SetShaderParameter("u_sphere_center", sphereCenter);
            silMat.SetShaderParameter("u_player_pos", focusPos);
            silMat.SetShaderParameter("u_inner_radius", innerR);
            _radialHorizonSilhouetteMaterial = silMat;

            (_radialHorizonSilhouetteMultiMesh, _radialHorizonSilhouetteMultiMeshInst) = CreateRadialFloraLayer(
                "RadialHorizonSilhouetteCards", targetCards, BuildCwHorizonSilhouetteCardMesh(), silMat, useCustomData: true);
            _radialHorizonSilhouetteMultiMeshInst.CastShadow = GeometryInstance3D.ShadowCastingSetting.Off;
        }
        else
        {
            _radialHorizonSilhouetteMaterial?.SetShaderParameter("u_player_pos", focusPos);
        }

        System.Numerics.Vector3 focusDir = focusPos.DistanceSquaredTo(sphereCenter) > 1e-4f
            ? System.Numerics.Vector3.Normalize(new System.Numerics.Vector3(focusPos.X - sc.X, focusPos.Y - sc.Y, focusPos.Z - sc.Z))
            : -System.Numerics.Vector3.UnitY;
        System.Numerics.Vector3 capRef = MathF.Abs(focusDir.Y) < 0.9f ? System.Numerics.Vector3.UnitY : System.Numerics.Vector3.UnitX;
        System.Numerics.Vector3 capT1 = System.Numerics.Vector3.Normalize(System.Numerics.Vector3.Cross(capRef, focusDir));
        System.Numerics.Vector3 capT2 = System.Numerics.Vector3.Cross(focusDir, capT1);
        float cosMax = Math.Clamp(1.0f - (minHorizonDist * minHorizonDist) / (2.0f * innerR * innerR), -1.0f, 1.0f);
        float cosMin = Math.Clamp(1.0f - (maxHorizonDist * maxHorizonDist) / (2.0f * innerR * innerR), -1.0f, cosMax - 1e-4f);

        ulong baseHSeed = HollowEarthSeedMirror.DeriveSubSeed(_radialHollowConfig.Seed, "hollow_horizon_silhouettes"u8);
        HollowSphereConfig cfgSnapshot = _radialHollowConfig;

        Parallel.For(0, maxCandidates, c =>
        {
            _horizonCandValid[c] = false;
            ulong hSeed = HollowEarthSeedMirror.SplitMix64(baseHSeed ^ ((ulong)(c + 1) * 0x9E3779B97F4A7C15UL));
            float t = (c + 0.5f) / maxCandidates;
            float cosTheta = cosMax - t * (cosMax - cosMin);
            float sinTheta = MathF.Sqrt(MathF.Max(0.0f, 1.0f - cosTheta * cosTheta));
            float phi = c * goldenAngle + ((hSeed & 0xFFUL) / 255.0f) * 0.09f;
            System.Numerics.Vector3 dir = System.Numerics.Vector3.Normalize(
                focusDir * cosTheta + (capT1 * MathF.Cos(phi) + capT2 * MathF.Sin(phi)) * sinTheta);

            float localR = HollowSphereGenerator.EvaluateLocalInnerRadius(in cfgSnapshot, dir);
            if (localR > waterTableR) return;

            float horizonSink = innerR >= 1500.0f ? 9.50f : 6.50f;
            GVector3 rootPos = sphereCenter + new GVector3(dir.X * (localR + horizonSink), dir.Y * (localR + horizonSink), dir.Z * (localR + horizonSink));
            float distSq = rootPos.DistanceSquaredTo(focusPos);
            if (distSq < minHorizonDistSq || distSq > maxHorizonDistSq) return;
            if (IsNearProofCardinalSpawn(rootPos, sphereCenter, innerR, 95.0f)) return;

            HollowBiomeKind biome = HollowSphereGenerator.EvaluateBiomeAt(in cfgSnapshot, dir, out _, out float moist, out _);
            if (biome == HollowBiomeKind.VolcanicBasalt || biome == HollowBiomeKind.SunlitMesa) return;

            System.Numerics.Vector3 surfPos = sc + (dir * localR);
            System.Numerics.Vector3 surfNormal = HollowSphereGenerator.EvaluateSdfNormal(surfPos, in cfgSnapshot);
            float normalDot = System.Numerics.Vector3.Dot(surfNormal, -dir);
            if (normalDot < 0.72f) return;

            float wFrac = ((hSeed >> 8) & 0xFFFFUL) / 65535.0f;
            float hFrac = ((hSeed >> 24) & 0xFFFFUL) / 65535.0f;
            float yawJitter = (((hSeed >> 40) & 0xFFFFUL) / 65535.0f) * TwoPiTrees;

            float dist = MathF.Sqrt(distSq);
            float farHemisphereT = Math.Clamp((dist - innerR * 0.85f) / MathF.Max(1.0f, innerR * 0.65f), 0.0f, 1.0f);
            float width = innerR >= 1500.0f
                ? Math.Clamp((12.0f + wFrac * 10.0f) * (1.0f + 0.18f * farHemisphereT), 12.0f, 24.0f)
                : (5.0f + wFrac * 5.0f);
            float height = innerR >= 1500.0f
                ? Math.Clamp((20.0f + hFrac * 16.0f) + farHemisphereT * (3.0f + hFrac * 3.0f), 20.0f, 40.0f)
                : (9.0f + hFrac * 10.0f);

            GVector3 up = new GVector3(-dir.X, -dir.Y, -dir.Z).Normalized();
            GVector3 refFwd = MathF.Abs(up.Y) < 0.9f ? GVector3.Forward : GVector3.Right;
            GVector3 right = refFwd.Cross(up).Normalized();
            GVector3 fwd = right.Cross(up).Normalized();
            Basis orient = new Basis(right, up, fwd).Rotated(up, yawJitter).ScaledLocal(new GVector3(width, height, width));

            GColor col = biome switch
            {
                HollowBiomeKind.AlpinePeaks => new GColor(0.14f, 0.36f, 0.34f),
                HollowBiomeKind.RedwoodHighlands => new GColor(0.14f, 0.34f, 0.24f),
                HollowBiomeKind.AmethystCrystalGrove => new GColor(0.32f, 0.24f, 0.52f),
                _ => (hFrac < 0.34f
                    ? new GColor(0.11f, 0.34f + moist * 0.08f, 0.26f)
                    : (hFrac < 0.68f
                        ? new GColor(0.12f, 0.38f + moist * 0.08f, 0.32f)
                        : new GColor(0.13f, 0.35f + moist * 0.07f, 0.36f)))
            };

            _horizonCandBasis[c] = orient;
            _horizonCandPos[c] = rootPos;
            _horizonCandCol[c] = col;
            _horizonCandValid[c] = true;
        });

        int placed = 0;
        GColor zeroCustom = default;
        for (int c = 0; c < maxCandidates && placed < targetCards; c++)
        {
            if (!_horizonCandValid[c]) continue;
            AaaGrassSystem.WriteMultiMeshInstance(
                _radialHorizonSilhouetteBuffer,
                placed++,
                in _horizonCandBasis[c],
                in _horizonCandPos[c],
                in _horizonCandCol[c],
                in zeroCustom);
        }

        _radialHorizonSilhouetteMultiMesh!.VisibleInstanceCount = placed;
        if (placed > 0)
        {
            RenderingServer.MultimeshSetBuffer(_radialHorizonSilhouetteMultiMesh.GetRid(), _radialHorizonSilhouetteBuffer);
        }
    }

    private static void SampleFloraVariation(
        GVector3 p,
        out float nYaw,
        out float nTilt,
        out float nHue,
        out float nCluster)
    {
        float o1 = MathF.Sin(p.X * 0.043f + p.Z * 0.031f + p.Y * 0.027f);
        float o2 = MathF.Cos(p.X * 0.097f - p.Y * 0.083f + p.Z * 0.071f);
        float o3 = MathF.Sin(p.Z * 0.193f + p.X * 0.167f - p.Y * 0.131f);
        float o4 = MathF.Cos(p.Y * 0.271f + p.X * 0.223f - p.Z * 0.211f);

        nYaw = Math.Clamp(0.5f + 0.30f * o1 + 0.15f * o2 + 0.05f * o3, 0.0f, 1.0f);
        nTilt = Math.Clamp(0.5f + 0.28f * o2 + 0.16f * o3 + 0.06f * o4, 0.0f, 1.0f);
        nHue = Math.Clamp(0.5f + 0.32f * o1 + 0.14f * o3 + 0.04f * o4, 0.0f, 1.0f);
        nCluster = Math.Clamp(0.5f + 0.26f * o3 + 0.18f * o4 + 0.06f * o1, 0.0f, 1.0f);
    }

    private static GColor EvaluateFloraPaletteColor(float nHue, float treeHue01, float bio01, bool isAccentViolet)
    {
        if (isAccentViolet || treeHue01 > 0.75f)
        {
            float vMix = Math.Clamp(0.5f * nHue + 0.5f * treeHue01, 0.0f, 1.0f);
            return new GColor(
                0.58f + vMix * 0.18f,
                0.24f + bio01 * 0.12f,
                0.84f + vMix * 0.12f);
        }

        if (treeHue01 >= 0.48f)
        {
            float wMix = Math.Clamp(0.5f * nHue + 0.5f * ((treeHue01 - 0.48f) / 0.27f), 0.0f, 1.0f);
            return new GColor(
                0.10f + wMix * 0.08f,
                0.52f + wMix * 0.16f,
                0.72f + wMix * 0.16f);
        }

        float t = Math.Clamp(0.62f * nHue + 0.38f * treeHue01, 0.0f, 1.0f);
        if (t < 0.34f)
        {
            // Rich deep emerald
            float k = t / 0.34f;
            return new GColor(0.06f + k * 0.04f, 0.54f + k * 0.14f, 0.22f + k * 0.12f);
        }
        if (t < 0.68f)
        {
            // Lush teal-gold emerald
            float k = (t - 0.34f) / 0.34f;
            return new GColor(0.12f + k * 0.10f, 0.58f + k * 0.12f, 0.32f + k * 0.14f);
        }
        // Bioluminescent emerald-jade
        float j = (t - 0.68f) / 0.32f;
        return new GColor(0.14f + j * 0.12f, 0.72f + j * 0.16f, 0.42f + bio01 * 0.20f);
    }

    private static GColor EvaluateCanopyTintColor(
        float nHue,
        float treeHue01,
        float bio01,
        bool warmShift,
        HollowBiomeKind biome = HollowBiomeKind.EmeraldJungle,
        float inwardHeight = 0.0f)
    {
        float t = Math.Clamp(0.55f * nHue + 0.45f * (warmShift ? 0.78f : 0.22f), 0.0f, 1.0f);
        if (biome == HollowBiomeKind.VolcanicBasalt)
        {
            // Volcanic basalt: charred obsidian-ember / crimson ash
            return warmShift
                ? new GColor(0.72f + t * 0.18f, 0.22f + t * 0.10f, 0.10f + bio01 * 0.06f)
                : new GColor(0.20f + t * 0.12f, 0.12f + t * 0.06f, 0.14f + t * 0.04f);
        }

        if (biome == HollowBiomeKind.AlpinePeaks || inwardHeight > 36.0f)
        {
            // Alpine peaks: frost-pine / snow-dusted evergreen
            return warmShift
                ? new GColor(0.78f + t * 0.14f, 0.86f + t * 0.10f, 0.94f)
                : new GColor(0.16f + t * 0.10f, 0.36f + t * 0.12f, 0.30f + t * 0.10f);
        }

        if (biome == HollowBiomeKind.SunlitMesa)
        {
            // Sunlit mesa: arid golden-ochre / sage
            return warmShift
                ? new GColor(0.74f + t * 0.16f, 0.54f + t * 0.12f, 0.20f + t * 0.08f)
                : new GColor(0.40f + t * 0.14f, 0.46f + t * 0.12f, 0.18f + t * 0.06f);
        }

        if (biome == HollowBiomeKind.RedwoodHighlands && treeHue01 < 0.48f)
        {
            // Redwood highlands: deep cedar / warm russet-green
            return warmShift
                ? new GColor(0.48f + t * 0.18f, 0.26f + t * 0.10f, 0.14f)
                : new GColor(0.16f + t * 0.10f, 0.34f + t * 0.12f, 0.14f);
        }

        if (biome == HollowBiomeKind.AmethystCrystalGrove)
        {
            return new GColor(
                0.36f + t * 0.16f,
                0.24f + t * 0.08f + bio01 * 0.04f,
                0.56f + t * 0.14f);
        }

        // EmeraldJungle & default: natural forest green-gold
        float floorMix = Math.Clamp(0.62f * nHue + 0.38f * treeHue01, 0.0f, 1.0f);
        float r = warmShift ? 0.26f + floorMix * 0.18f : 0.10f + floorMix * 0.12f;
        float g = warmShift ? 0.48f + 0.10f * bio01 : 0.38f + 0.12f * bio01;
        float b = warmShift ? 0.12f + floorMix * 0.08f : 0.14f + floorMix * 0.10f;
        return new GColor(r, g, b);
    }

    private static Basis RotateBasisAroundUp(Basis basis, GVector3 up, float angle)
    {
        Basis rot = new(up, angle);
        return rot * basis;
    }

    private (MultiMesh, MultiMeshInstance3D) CreateRadialFloraLayer(
        string name,
        int count,
        ArrayMesh mesh,
        Material mat,
        bool useCustomData = false,
        GeometryInstance3D.ShadowCastingSetting castShadow = GeometryInstance3D.ShadowCastingSetting.Off)
    {
        var mm = new MultiMesh { TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, UseColors = true, UseCustomData = useCustomData, InstanceCount = count, VisibleInstanceCount = 0, Mesh = mesh };
        var inst = new MultiMeshInstance3D { Name = name, Multimesh = mm, MaterialOverride = mat, CastShadow = castShadow };
        _radialHollowRoot!.AddChild(inst);
        return (mm, inst);
    }

    private bool ShouldSkipRadialFloraForClearance(
        RadialFloraArchetype archetype,
        GVector3 pos,
        GVector3 sphereCenter,
        float innerR,
        GVector3 proofPlayerPos,
        ReadOnlySpan<GVector3> heroPlungePoolCenters,
        ReadOnlySpan<GVector3> heroPlungePoolFootprints)
    {
        float clearance = GetProofCardinalClearance(archetype);
        if (clearance > 0.0f && IsNearProofCardinalSpawn(pos, sphereCenter, innerR, clearance))
        {
            return true;
        }

        if (_autoCaptureRadialBiomeProof &&
            IsTallOrWideProofFlora(archetype) &&
            pos.DistanceSquaredTo(proofPlayerPos) < (7.0f * 7.0f))
        {
            return true;
        }

        return IsNearHeroPlungePool(pos, heroPlungePoolCenters, 22.0f) ||
               IsNearHeroPlungePool(pos, heroPlungePoolFootprints, 22.0f);
    }

    private static bool IsTallOrWideProofFlora(RadialFloraArchetype archetype) => archetype switch
    {
        RadialFloraArchetype.MegafaunaHomeTree => true,
        RadialFloraArchetype.GiantRedwoodSpire => true,
        RadialFloraArchetype.SpiralJunglePalm => true,
        RadialFloraArchetype.AlpineConiferPine => true,
        RadialFloraArchetype.BioluminescentMushroom => true,
        RadialFloraArchetype.MesaSaguaroCactus => true,
        RadialFloraArchetype.VolcanicBasaltVent => true,
        RadialFloraArchetype.AmethystCrystalSpire => true,
        _ => false
    };

    private static float GetProofCardinalClearance(RadialFloraArchetype archetype) => archetype switch
    {
        RadialFloraArchetype.MegafaunaHomeTree => 34.0f,
        RadialFloraArchetype.GiantRedwoodSpire => 34.0f,
        RadialFloraArchetype.SpiralJunglePalm => 26.0f,
        RadialFloraArchetype.AlpineConiferPine => 20.0f,
        RadialFloraArchetype.VolcanicBasaltVent => 20.0f,
        RadialFloraArchetype.AmethystCrystalSpire => 20.0f,
        RadialFloraArchetype.BioluminescentMushroom => 10.0f,
        RadialFloraArchetype.TropicalFernCluster => 8.0f,
        _ => 8.0f
    };

    private static bool IsNearProofCardinalSpawn(GVector3 rootPos, GVector3 sphereCenter, float innerR, float clearanceMeters)
    {
        GVector3 offset = rootPos - sphereCenter;
        float lenSq = offset.LengthSquared();
        if (lenSq < 1e-6f) return false;
        GVector3 dir = offset / MathF.Sqrt(lenSq);
        float maxChord = clearanceMeters / MathF.Max(1.0f, innerR);
        float maxChordSq = maxChord * maxChord;
        return dir.DistanceSquaredTo(GVector3.Down) < maxChordSq
            || dir.DistanceSquaredTo(GVector3.Right) < maxChordSq
            || dir.DistanceSquaredTo(GVector3.Up) < maxChordSq;
    }

    private static bool IsNearHeroPlungePool(GVector3 rootPos, ReadOnlySpan<GVector3> poolCenters, float clearanceMeters)
    {
        float clearanceSq = clearanceMeters * clearanceMeters;
        for (int i = 0; i < poolCenters.Length; i++)
        {
            if (rootPos.DistanceSquaredTo(poolCenters[i]) < clearanceSq)
            {
                return true;
            }
        }
        return false;
    }

    private void EnsureSwampErdtreeAndVineLayersInitialized(GVector3 sphereCenter)
    {
        if (_radialHollowRoot == null || !IsInstanceValid(_radialHollowRoot)) return;
        if (_radialSwampTrunkInst != null && IsInstanceValid(_radialSwampTrunkInst)) return;

        Material barkMat = _radialBarkMaterial ?? CreateRadialBarkShaderMaterial();
        _radialSwampCanopyMat ??= CreateSwampLushCanopyShaderMaterial(sphereCenter);
        _radialErdtreeCanopyMat ??= CreateErdtreeLuminousCanopyShaderMaterial(sphereCenter);
        _radialVineCurtainMat ??= CreateCascadingVineCurtainShaderMaterial();

        static (MultiMesh, MultiMeshInstance3D) MakeLayer(Node3D parent, string name, int cap, ArrayMesh mesh, Material mat, bool customData, bool castShadow)
        {
            var mm = new MultiMesh { TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, UseColors = true, UseCustomData = customData, InstanceCount = cap, VisibleInstanceCount = 0, Mesh = mesh };
            var inst = new MultiMeshInstance3D { Name = name, Multimesh = mm, MaterialOverride = mat, CastShadow = castShadow ? GeometryInstance3D.ShadowCastingSetting.On : GeometryInstance3D.ShadowCastingSetting.Off };
            parent.AddChild(inst);
            return (mm, inst);
        }

        (_radialSwampTrunkMultiMesh, _radialSwampTrunkInst) = MakeLayer(_radialHollowRoot, "RadialSwampLushTrunks", 512, BuildSwampWillowTrunkMesh(), barkMat, true, true);
        (_radialSwampCanopyMultiMesh, _radialSwampCanopyInst) = MakeLayer(_radialHollowRoot, "RadialSwampLushCanopies", 1024, BuildSwampLushCanopyMesh(), _radialSwampCanopyMat, true, true);
        (_radialErdtreeTrunkMultiMesh, _radialErdtreeTrunkInst) = MakeLayer(_radialHollowRoot, "RadialErdtreeMegaTrunks", 128, BuildErdtreeMegaTrunkMesh(), barkMat, true, true);
        (_radialErdtreeCanopyMultiMesh, _radialErdtreeCanopyInst) = MakeLayer(_radialHollowRoot, "RadialErdtreeLuminousCanopies", 256, BuildErdtreeLuminousCanopyMesh(), _radialErdtreeCanopyMat, true, true);
        (_radialVineCurtainMultiMesh, _radialVineCurtainInst) = MakeLayer(_radialHollowRoot, "RadialCascadingVineCurtains", 2048, BuildCascadingVineCurtainMesh(), _radialVineCurtainMat, true, false);
    }

    private void RebuildSwampErdtreeAndVineLayersUnsafe()
    {
        if (_radialFloraField == null || _radialHollowRoot == null) return;
        GVector3 sphereCenter = new(_radialHollowConfig.SphereCenter.X, _radialHollowConfig.SphereCenter.Y, _radialHollowConfig.SphereCenter.Z);
        EnsureSwampErdtreeAndVineLayersInitialized(sphereCenter);
        _radialSwampErdtreeDirty = false;
        if (_radialSwampTrunkMultiMesh == null || _radialSwampCanopyMultiMesh == null ||
            _radialErdtreeTrunkMultiMesh == null || _radialErdtreeCanopyMultiMesh == null || _radialVineCurtainMultiMesh == null)
        {
            return;
        }

        var trees = _radialFloraField.AllTrees;
        int swampTrunkVis = 0, swampCanopyVis = 0, erdTrunkVis = 0, erdCanopyVis = 0, vineVis = 0;
        int maxSwampT = _radialSwampTrunkMultiMesh.InstanceCount, maxSwampC = _radialSwampCanopyMultiMesh.InstanceCount;
        int maxErdT = _radialErdtreeTrunkMultiMesh.InstanceCount, maxErdC = _radialErdtreeCanopyMultiMesh.InstanceCount;
        int maxVines = _radialVineCurtainMultiMesh.InstanceCount;
        float innerR = _radialHollowConfig.InnerRadius;
        float waterTableR = innerR + 0.35f;

        for (int i = 0; i < trees.Length; i++)
        {
            ref readonly RadialTreeInstance t = ref trees[i];
            if (!t.IsSwampyTree && !t.IsMegaWorldTree && !t.HasHangingVines &&
                t.Archetype is not (RadialFloraArchetype.MegafaunaHomeTree or RadialFloraArchetype.GiantRedwoodSpire or RadialFloraArchetype.SpiralJunglePalm))
            {
                continue;
            }
            GVector3 rootPos = new(t.RootPosition.X, t.RootPosition.Y, t.RootPosition.Z);
            if (t.IsOnHollowEarth && IsNearProofCardinalSpawn(rootPos, sphereCenter, innerR, 28.0f)) continue;

            GVector3 up = new(t.UpDirection.X, t.UpDirection.Y, t.UpDirection.Z);
            up = up.LengthSquared() > 1e-6f ? up.Normalized() : GVector3.Up;
            GVector3 fwd = new(t.ForwardDirection.X, t.ForwardDirection.Y, t.ForwardDirection.Z);
            if (fwd.LengthSquared() < 1e-6f || MathF.Abs(fwd.Normalized().Dot(up)) > 0.98f)
                fwd = MathF.Abs(up.Y) < 0.9f ? GVector3.Forward : GVector3.Right;
            GVector3 right = fwd.Cross(up).Normalized();
            GVector3 orthoFwd = right.Cross(up).Normalized();

            SampleFloraVariation(rootPos, out float nYaw, out float nTilt, out float nHue, out float nCluster);
            float yaw = nYaw * TwoPiTrees + t.ColorHue01 * 1.7f;
            Basis orient = RotateBasisAroundUp(new Basis(right, up, orthoFwd), up, yaw);
            GVector3 dir = (rootPos - sphereCenter);
            float dirLen = dir.Length();
            System.Numerics.Vector3 uDir = dirLen > 1e-4f ? new System.Numerics.Vector3(dir.X / dirLen, dir.Y / dirLen, dir.Z / dirLen) : -System.Numerics.Vector3.UnitY;
            HollowBiomeKind biome = HollowSphereGenerator.EvaluateBiomeAt(in _radialHollowConfig, uDir, out _, out float moist01, out _);

            uint slotHash = (uint)(i * 747796405 + 2891336453);
            bool nearWater = t.IsOnHollowEarth && dirLen >= waterTableR - 4.5f;
            bool isErdtree = t.IsMegaWorldTree ||
                ((t.Archetype is RadialFloraArchetype.MegafaunaHomeTree or RadialFloraArchetype.GiantRedwoodSpire) && t.HeightMeters >= 11.0f && ((slotHash % 11U) == 0U) && !t.IsSwampyTree);
            bool isSwampTree = !isErdtree && (t.IsSwampyTree ||
                (t.Archetype == RadialFloraArchetype.MegafaunaHomeTree && biome == HollowBiomeKind.EmeraldJungle && (nearWater || moist01 >= 0.62f) && ((slotHash & 3U) == 0U)));

            if (isErdtree && erdTrunkVis < maxErdT && erdCanopyVis + 2 <= maxErdC)
            {
                float h = MathF.Max(14.0f, t.IsMegaWorldTree ? t.HeightMeters : t.HeightMeters * 1.55f);
                float rXZ = MathF.Max(1.05f, t.IsMegaWorldTree ? t.TrunkRadiusMeters * 1.35f : t.TrunkRadiusMeters * 2.15f);
                float cR = MathF.Max(4.2f, t.IsMegaWorldTree ? t.CanopyRadiusMeters * 1.25f : t.CanopyRadiusMeters * 1.68f);
                bool isTealAvatar = t.Archetype == RadialFloraArchetype.WorldTreeMega ||
                    (t.Archetype != RadialFloraArchetype.ErdtreeAvatar && (((slotHash >> 4) & 1U) == 1U || biome == HollowBiomeKind.AmethystCrystalGrove));
                float mode01 = isTealAvatar ? 1.0f : 0.0f;

                GVector3 sunkenRoot = rootPos - up * 1.45f;
                _radialErdtreeTrunkMultiMesh.SetInstanceTransform(erdTrunkVis, new Transform3D(orient.ScaledLocal(new GVector3(rXZ, h, rXZ)), sunkenRoot));
                _radialErdtreeTrunkMultiMesh.SetInstanceColor(erdTrunkVis, isTealAvatar ? new GColor(0.68f, 0.74f, 0.76f) : new GColor(0.86f, 0.74f, 0.52f));
                _radialErdtreeTrunkMultiMesh.SetInstanceCustomData(erdTrunkVis++, new GColor(0.33f, nCluster, mode01, 1.0f));

                for (int tier = 0; tier < 2; tier++)
                {
                    float tScale = tier == 0 ? 1.08f : 0.76f;
                    GVector3 cPos = sunkenRoot + up * (h * (tier == 0 ? 0.76f : 0.94f));
                    Basis cOrient = RotateBasisAroundUp(orient, up, tier * 1.15f);
                    _radialErdtreeCanopyMultiMesh.SetInstanceTransform(erdCanopyVis, new Transform3D(cOrient.ScaledLocal(new GVector3(cR * tScale, cR * 0.68f * tScale, cR * tScale)), cPos));
                    _radialErdtreeCanopyMultiMesh.SetInstanceColor(erdCanopyVis, isTealAvatar ? new GColor(0.18f, 0.92f, 0.84f) : new GColor(1.0f, 0.76f, 0.24f));
                    _radialErdtreeCanopyMultiMesh.SetInstanceCustomData(erdCanopyVis++, new GColor(mode01, nHue, 0.85f, 1.0f));
                }

                int erdVines = t.HasHangingVines ? Math.Clamp((int)MathF.Ceiling(t.VineDensity01 * 6.0f), 2, 6) : 4;
                float erdVineLen = t.HasHangingVines ? t.VineLengthMeters : h * 0.52f;
                for (int v = 0; v < erdVines && vineVis < maxVines; v++)
                {
                    float va = yaw + (TwoPiTrees * v) / erdVines + 0.35f;
                    GVector3 rVec = (orient.X * MathF.Cos(va) + orient.Z * MathF.Sin(va)).Normalized();
                    GVector3 vTop = sunkenRoot + up * (h * 0.80f) + rVec * (cR * 0.62f);
                    Basis vOrient = RotateBasisAroundUp(orient, up, va).ScaledLocal(new GVector3(1.55f, erdVineLen, 1.55f));
                    _radialVineCurtainMultiMesh.SetInstanceTransform(vineVis, new Transform3D(vOrient, vTop));
                    _radialVineCurtainMultiMesh.SetInstanceColor(vineVis, isTealAvatar ? new GColor(0.24f, 0.92f, 0.82f) : new GColor(0.96f, 0.76f, 0.28f));
                    _radialVineCurtainMultiMesh.SetInstanceCustomData(vineVis++, new GColor(MathF.Max(0.75f, t.Bioluminescence01), nHue, mode01, 1.0f));
                }
            }
            else if (isSwampTree && swampTrunkVis < maxSwampT && swampCanopyVis + 2 <= maxSwampC)
            {
                float h = MathF.Max(4.2f, t.IsSwampyTree ? t.HeightMeters : t.HeightMeters * 0.92f);
                float rXZ = MathF.Max(0.75f, t.TrunkRadiusMeters * 1.45f);
                float cR = MathF.Max(2.6f, t.CanopyRadiusMeters * 1.28f);
                GVector3 sunkenRoot = rootPos - up * 1.10f;

                _radialSwampTrunkMultiMesh.SetInstanceTransform(swampTrunkVis, new Transform3D(orient.ScaledLocal(new GVector3(rXZ, h, rXZ)), sunkenRoot));
                _radialSwampTrunkMultiMesh.SetInstanceColor(swampTrunkVis, new GColor(0.26f + nHue * 0.08f, 0.28f + moist01 * 0.08f, 0.18f));
                _radialSwampTrunkMultiMesh.SetInstanceCustomData(swampTrunkVis++, new GColor(0.0f, nCluster, 0.0f, 1.0f));

                for (int tier = 0; tier < 2; tier++)
                {
                    float tScale = tier == 0 ? 1.14f : 0.82f;
                    GVector3 cPos = sunkenRoot + up * (h * (tier == 0 ? 0.72f : 0.92f));
                    Basis cOrient = RotateBasisAroundUp(orient, up, tier * 1.48f);
                    _radialSwampCanopyMultiMesh.SetInstanceTransform(swampCanopyVis, new Transform3D(cOrient.ScaledLocal(new GVector3(cR * tScale, cR * 0.62f * tScale, cR * tScale)), cPos));
                    _radialSwampCanopyMultiMesh.SetInstanceColor(swampCanopyVis, new GColor(0.14f + nHue * 0.08f, 0.44f + moist01 * 0.16f, 0.20f + nTilt * 0.08f));
                    _radialSwampCanopyMultiMesh.SetInstanceCustomData(swampCanopyVis++, new GColor(0.25f, nHue, 0.55f, 1.0f));
                }

                int swampVines = t.HasHangingVines ? Math.Clamp((int)MathF.Ceiling(t.VineDensity01 * 6.0f), 2, 6) : 4;
                float swampVineLen = t.HasHangingVines ? t.VineLengthMeters : h * 0.56f;
                for (int v = 0; v < swampVines && vineVis < maxVines; v++)
                {
                    float va = yaw + (TwoPiTrees * v) / swampVines + nTilt * 0.7f;
                    GVector3 rVec = (orient.X * MathF.Cos(va) + orient.Z * MathF.Sin(va)).Normalized();
                    GVector3 vTop = sunkenRoot + up * (h * 0.78f) + rVec * (cR * 0.58f);
                    Basis vOrient = RotateBasisAroundUp(orient, up, va).ScaledLocal(new GVector3(1.35f, swampVineLen, 1.35f));
                    _radialVineCurtainMultiMesh.SetInstanceTransform(vineVis, new Transform3D(vOrient, vTop));
                    _radialVineCurtainMultiMesh.SetInstanceColor(vineVis, new GColor(0.18f + nHue * 0.08f, 0.48f + moist01 * 0.14f, 0.22f));
                    _radialVineCurtainMultiMesh.SetInstanceCustomData(vineVis++, new GColor(MathF.Max(0.42f, t.Bioluminescence01), nHue, 0.0f, 1.0f));
                }
            }
            else if ((t.HasHangingVines || (t.Archetype == RadialFloraArchetype.MegafaunaHomeTree && ((slotHash & 1U) == 0U))) && vineVis < maxVines)
            {
                // Cascading hanging vine curtains on lush jungle / vine-draped trees
                float h = MathF.Max(3.5f, t.HeightMeters * 0.80f);
                float cR = MathF.Max(1.8f, t.CanopyRadiusMeters);
                int jVines = t.HasHangingVines ? Math.Clamp((int)MathF.Ceiling(t.VineDensity01 * 5.0f), 1, 5) : 2;
                float jVineLen = t.HasHangingVines ? t.VineLengthMeters : h * 0.48f;
                for (int v = 0; v < jVines && vineVis < maxVines; v++)
                {
                    float va = yaw + (TwoPiTrees * v) / jVines + nTilt * 1.1f;
                    GVector3 rVec = (orient.X * MathF.Cos(va) + orient.Z * MathF.Sin(va)).Normalized();
                    GVector3 vTop = rootPos + up * (h * 0.74f) + rVec * (cR * 0.52f);
                    Basis vOrient = RotateBasisAroundUp(orient, up, va).ScaledLocal(new GVector3(1.20f, jVineLen, 1.20f));
                    _radialVineCurtainMultiMesh.SetInstanceTransform(vineVis, new Transform3D(vOrient, vTop));
                    _radialVineCurtainMultiMesh.SetInstanceColor(vineVis, new GColor(0.16f + nHue * 0.10f, 0.46f + t.Bioluminescence01 * 0.16f, 0.24f));
                    _radialVineCurtainMultiMesh.SetInstanceCustomData(vineVis++, new GColor(0.30f + t.Bioluminescence01 * 0.45f, nHue, 0.0f, 1.0f));
                }
            }
        }

        // Cascading hanging vine curtains draped from every Floating Planetoid's equatorial rim & underside
        for (int pIdx = 0; pIdx < _radialPlanetoidField.Count && vineVis < maxVines; pIdx++)
        {
            FloatingPlanetoidEntry p = _radialPlanetoidField.GetEntry(pIdx);
            GVector3 pCenter = new(p.Center.X, p.Center.Y, p.Center.Z);
            GVector3 toShell = pCenter - sphereCenter;
            GVector3 shellDown = toShell.LengthSquared() > 1e-4f ? toShell.Normalized() : GVector3.Down;
            GVector3 upGravityAligned = -shellDown; // +Y of curtain hangs toward -Y (down toward Hollow Earth shell!)
            GVector3 refFwd = MathF.Abs(upGravityAligned.Y) < 0.9f ? GVector3.Forward : GVector3.Right;
            GVector3 pRight = refFwd.Cross(upGravityAligned).Normalized();
            GVector3 pFwd = pRight.Cross(upGravityAligned).Normalized();
            Basis pOrient = new(pRight, upGravityAligned, pFwd);

            float pR = p.EffectiveOuterRadius;
            int strands = 14;
            for (int v = 0; v < strands && vineVis < maxVines; v++)
            {
                float az = (TwoPiTrees * v) / strands + pIdx * 0.61f;
                bool underRim = (v % 3) == 0;
                float ringRad = pR * (underRim ? 0.56f : 0.92f);
                float dropOffset = underRim ? -pR * 0.62f : -pR * 0.12f;
                GVector3 anchor = pCenter + (pRight * MathF.Cos(az) + pFwd * MathF.Sin(az)) * ringRad + upGravityAligned * dropOffset;
                float vineLen = pR * (underRim ? 0.85f : 1.05f) * (0.78f + (v % 4) * 0.14f);
                float vineWid = Math.Clamp(pR * 0.18f, 1.4f, 6.5f);
                Basis vBasis = RotateBasisAroundUp(pOrient, upGravityAligned, az).ScaledLocal(new GVector3(vineWid, vineLen, vineWid));
                _radialVineCurtainMultiMesh.SetInstanceTransform(vineVis, new Transform3D(vBasis, anchor));
                _radialVineCurtainMultiMesh.SetInstanceColor(vineVis, (v & 1) == 0 ? new GColor(0.16f, 0.56f, 0.34f) : new GColor(0.20f, 0.66f, 0.52f));
                _radialVineCurtainMultiMesh.SetInstanceCustomData(vineVis++, new GColor(0.65f, (v % 5) * 0.2f, 0.35f, 1.0f));
            }
        }

        _radialSwampTrunkMultiMesh.VisibleInstanceCount = swampTrunkVis;
        _radialSwampCanopyMultiMesh.VisibleInstanceCount = swampCanopyVis;
        _radialErdtreeTrunkMultiMesh.VisibleInstanceCount = erdTrunkVis;
        _radialErdtreeCanopyMultiMesh.VisibleInstanceCount = erdCanopyVis;
        _radialVineCurtainMultiMesh.VisibleInstanceCount = vineVis;
    }

    private static ArrayMesh BuildSwampWillowTrunkMeshCore()
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);

        // Gnarled fluted central trunk with micro-voxel mossy bark plates & 6 arched aerial stilt roots
        const int vSegs = 8, radialSegs = 12;
        for (int v = 0; v < vSegs; v++)
        {
            float f0 = -0.18f + 1.18f * (v / (float)vSegs), f1 = -0.18f + 1.18f * ((v + 1) / (float)vSegs);
            for (int i = 0; i < radialSegs; i++)
            {
                float a0 = TwoPiTrees * i / radialSegs, a1 = TwoPiTrees * (i + 1) / radialSegs;
                EvalTrunkVertex(f0, a0, 0.52f, 0.16f, 1.0f, out GVector3 b0, out GVector3 nb0, out GColor cb0, out GVector2 uvb0);
                EvalTrunkVertex(f0, a1, 0.52f, 0.16f, 1.0f, out GVector3 b1, out GVector3 nb1, out GColor cb1, out GVector2 uvb1);
                EvalTrunkVertex(f1, a1, 0.52f, 0.16f, 1.0f, out GVector3 t1, out GVector3 nt1, out GColor ct1, out GVector2 uvt1);
                EvalTrunkVertex(f1, a0, 0.52f, 0.16f, 1.0f, out GVector3 t0, out GVector3 nt0, out GColor ct0, out GVector2 uvt0);
                EmitTriCwUv(st, b0, b1, t1, nb0, nb1, nt1, cb0 * 0.85f, cb1 * 0.85f, ct1 * 0.92f, uvb0, uvb1, uvt1);
                EmitTriCwUv(st, b0, t1, t0, nb0, nt1, nt0, cb0 * 0.85f, ct1 * 0.92f, ct0 * 0.92f, uvb0, uvt1, uvt0);
            }
        }

        Span<GVector3> stilt = stackalloc GVector3[4];
        Span<float> stiltR = stackalloc float[4];
        GColor mossDark = new(0.24f, 0.34f, 0.18f), mossTop = new(0.36f, 0.54f, 0.24f);
        for (int r = 0; r < 6; r++)
        {
            float az = (TwoPiTrees * r) / 6.0f + 0.25f;
            GVector3 dir = new(MathF.Cos(az), 0f, MathF.Sin(az));
            stilt[0] = dir * 0.34f + new GVector3(0f, 0.34f, 0f);
            stilt[1] = dir * 0.82f + new GVector3(0f, 0.20f, 0f);
            stilt[2] = dir * 1.18f + new GVector3(0f, -0.02f, 0f);
            stilt[3] = dir * 1.32f + new GVector3(0f, -0.22f, 0f);
            stiltR[0] = 0.14f; stiltR[1] = 0.11f; stiltR[2] = 0.08f; stiltR[3] = 0.05f;
            EmitTaperedBranchTubeCw(st, stilt, stiltR, segs: 5, vBase: 0.05f, vSpan: 0.35f, branchDepth: 1.0f);
            EmitMicroVoxelBarkPlateCw(st, stilt[1] + GVector3.Up * 0.06f, new GVector3(0.09f, 0.05f, 0.12f), az, 0.25f, mossDark, mossTop, 0.78f);
        }

        Span<GVector3> bough = stackalloc GVector3[4];
        Span<float> boughR = stackalloc float[4];
        for (int b = 0; b < 5; b++)
        {
            float az = (TwoPiTrees * b) / 5.0f + 0.42f;
            GVector3 dir = new(MathF.Cos(az), 0f, MathF.Sin(az));
            GVector3 tan = new(-dir.Z, 0f, dir.X);
            bough[0] = dir * 0.12f + new GVector3(0f, 0.68f + (b & 1) * 0.06f, 0f);
            bough[1] = dir * 0.56f + tan * 0.10f + new GVector3(0f, 0.86f, 0f);
            bough[2] = dir * 1.05f + tan * 0.16f + new GVector3(0f, 0.90f, 0f);
            bough[3] = dir * 1.38f + tan * 0.12f + new GVector3(0f, 0.78f, 0f);
            boughR[0] = 0.13f; boughR[1] = 0.09f; boughR[2] = 0.055f; boughR[3] = 0.025f;
            EmitTaperedBranchTubeCw(st, bough, boughR, segs: 5, vBase: 0.65f, vSpan: 0.32f, branchDepth: 1.5f);
        }
        return st.Commit();
    }

    private static ArrayMesh BuildSwampLushCanopyMeshCore()
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);
        GColor innerC = new(0.32f, 0.50f, 0.24f), tipC = new(0.68f, 0.88f, 0.46f);
        GColor mossVoxBot = new(0.24f, 0.42f, 0.18f), mossVoxTop = new(0.56f, 0.78f, 0.38f);

        for (int tier = 0; tier < 3; tier++)
        {
            float tF = tier / 2.0f;
            float baseY = -0.10f + tier * 0.22f;
            int fans = tier == 2 ? 6 : 8;
            for (int f = 0; f < fans; f++)
            {
                float az = (TwoPiTrees * f) / fans + tier * 0.42f;
                GVector3 dir = new(MathF.Cos(az), 0f, MathF.Sin(az));
                GVector3 side = new(-dir.Z, 0f, dir.X);
                float len = 1.05f - tF * 0.26f;
                EmitDroopingNeedleBoughFanCw(st, baseY, dir, side, len, 0.42f - tF * 0.08f, droop: 0.26f, archLift: 0.10f, tipLift: -0.06f, innerC, tipC);
                if ((f & 1) == 0)
                {
                    GVector3 voxPos = dir * (len * 0.55f) + new GVector3(0f, baseY + 0.08f, 0f);
                    EmitMicroVoxelBarkPlateCw(st, voxPos, new GVector3(0.14f, 0.09f, 0.14f), az, 0.15f, mossVoxBot, mossVoxTop, 0.82f);
                }
            }
        }
        return st.Commit();
    }

    private static ArrayMesh BuildCascadingVineCurtainMeshCore()
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);

        const int strands = 6;
        const float golden = 2.39996323f;
        GColor stemC0 = new(0.38f, 0.44f, 0.24f), stemC1 = new(0.62f, 0.78f, 0.42f);

        for (int sIdx = 0; sIdx < strands; sIdx++)
        {
            float lat = ((sIdx / (float)(strands - 1)) - 0.5f) * 0.88f;
            float depth = MathF.Sin(sIdx * 2.1f) * 0.22f;
            float lenScale = 0.58f + (sIdx % 3) * 0.21f;
            const int segs = 9, sides = 4;

            for (int i = 0; i < segs; i++)
            {
                float t0 = (float)i / segs, t1 = (float)(i + 1) / segs;
                GVector3 c0 = new(lat + MathF.Sin(t0 * 4.5f + sIdx) * 0.045f, -t0 * lenScale, depth + MathF.Cos(t0 * 3.8f + sIdx) * 0.035f);
                GVector3 c1 = new(lat + MathF.Sin(t1 * 4.5f + sIdx) * 0.045f, -t1 * lenScale, depth + MathF.Cos(t1 * 3.8f + sIdx) * 0.035f);
                float r0 = 0.022f * (1.0f - t0 * 0.55f), r1 = 0.022f * (1.0f - t1 * 0.55f);
                float uvY0 = -0.10f - t0 * 0.80f, uvY1 = -0.10f - t1 * 0.80f;

                for (int k = 0; k < sides; k++)
                {
                    float a0 = TwoPiTrees * k / sides, a1 = TwoPiTrees * (k + 1) / sides;
                    GVector3 n0 = new(MathF.Cos(a0), 0f, MathF.Sin(a0)), n1 = new(MathF.Cos(a1), 0f, MathF.Sin(a1));
                    EmitTriCwUv(st, c0 + n0 * r0, c0 + n1 * r0, c1 + n1 * r1, n0, n1, n1, stemC0, stemC0, stemC1, new GVector2(0.5f, uvY0), new GVector2(0.5f, uvY0), new GVector2(0.5f, uvY1));
                    EmitTriCwUv(st, c0 + n0 * r0, c1 + n1 * r1, c1 + n0 * r1, n0, n1, n0, stemC0, stemC1, stemC1, new GVector2(0.5f, uvY0), new GVector2(0.5f, uvY1), new GVector2(0.5f, uvY1));
                }
            }

            // Hanging V-folded leaves + luminous dew tips along each curtain strand
            for (int f = 0; f < 8; f++)
            {
                float tf = 0.08f + (f / 7.0f) * 0.88f;
                GVector3 anchor = new(lat + MathF.Sin(tf * 4.5f + sIdx) * 0.045f, -tf * lenScale, depth + MathF.Cos(tf * 3.8f + sIdx) * 0.035f);
                float az = (sIdx * 1.1f) + f * golden;
                GVector3 outD = new(MathF.Cos(az), 0f, MathF.Sin(az));
                GVector3 fDir = (outD * 0.45f + GVector3.Down * 0.89f).Normalized();
                GVector3 side = new GVector3(-outD.Z, 0f, outD.X).Normalized();
                GVector3 foldUp = fDir.Cross(side).Normalized();
                float fl = 0.20f * (1.0f - tf * 0.22f), fw = 0.11f * (1.0f - tf * 0.20f);
                GVector3 mid = anchor + fDir * (fl * 0.52f) + foldUp * 0.02f;
                GVector3 tip = anchor + fDir * fl;
                GVector3 mL = mid - side * fw - foldUp * 0.025f, mR = mid + side * fw - foldUp * 0.025f;
                GColor cB = new(0.68f, 0.78f, 0.56f), cT = new(1.04f, 1.12f, 0.86f);
                GVector2 dewUv2 = new(f >= 6 ? 1.0f : 0.35f, tf);
                EmitTriCwUv(st, anchor, mL, tip, foldUp, foldUp, foldUp, cB, cB, cT, new GVector2(0.5f, 0f), new GVector2(0f, 0.5f), new GVector2(0.5f, 1f), dewUv2, dewUv2, dewUv2);
                EmitTriCwUv(st, anchor, tip, mR, foldUp, foldUp, foldUp, cB, cT, cB, new GVector2(0.5f, 0f), new GVector2(0.5f, 1f), new GVector2(1f, 0.5f), dewUv2, dewUv2, dewUv2);
            }
        }
        return st.Commit();
    }

    private static ArrayMesh BuildErdtreeMegaTrunkMeshCore()
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);

        const int vSegs = 12, radialSegs = 16;
        for (int v = 0; v < vSegs; v++)
        {
            float f0 = -0.20f + 1.20f * (v / (float)vSegs), f1 = -0.20f + 1.20f * ((v + 1) / (float)vSegs);
            for (int i = 0; i < radialSegs; i++)
            {
                float a0 = TwoPiTrees * i / radialSegs, a1 = TwoPiTrees * (i + 1) / radialSegs;
                EvalTrunkVertex(f0, a0, 0.68f, 0.16f, 1.0f, out GVector3 b0, out GVector3 nb0, out GColor cb0, out GVector2 uvb0);
                EvalTrunkVertex(f0, a1, 0.68f, 0.16f, 1.0f, out GVector3 b1, out GVector3 nb1, out GColor cb1, out GVector2 uvb1);
                EvalTrunkVertex(f1, a1, 0.68f, 0.16f, 1.0f, out GVector3 t1, out GVector3 nt1, out GColor ct1, out GVector2 uvt1);
                EvalTrunkVertex(f1, a0, 0.68f, 0.16f, 1.0f, out GVector3 t0, out GVector3 nt0, out GColor ct0, out GVector2 uvt0);
                GVector2 uv2b = new(0.0f, Math.Clamp(1.0f - MathF.Abs(f0 - 0.5f), 0f, 1f));
                GVector2 uv2t = new(0.0f, Math.Clamp(1.0f - MathF.Abs(f1 - 0.5f), 0f, 1f));
                EmitTriCwUv(st, b0, b1, t1, nb0, nb1, nt1, cb0, cb1, ct1, uvb0, uvb1, uvt1, uv2b, uv2b, uv2t);
                EmitTriCwUv(st, b0, t1, t0, nb0, nt1, nt0, cb0, ct1, ct0, uvb0, uvt1, uvt0, uv2b, uv2t, uv2t);
            }
        }

        // 6 cathedral buttress roots + micro-voxel rune bark ridges + 6 ascending primary boughs
        Span<GVector3> rootS = stackalloc GVector3[4];
        Span<float> rootR = stackalloc float[4];
        GColor runeBot = new(0.68f, 0.56f, 0.34f), runeTop = new(0.98f, 0.84f, 0.48f);
        for (int r = 0; r < 6; r++)
        {
            float az = (TwoPiTrees * r) / 6.0f + 0.18f;
            GVector3 dir = new(MathF.Cos(az), 0f, MathF.Sin(az));
            rootS[0] = dir * 0.44f + new GVector3(0f, 0.32f, 0f);
            rootS[1] = dir * 1.15f + new GVector3(0f, 0.16f, 0f);
            rootS[2] = dir * 1.78f + new GVector3(0f, 0.02f, 0f);
            rootS[3] = dir * 2.25f + new GVector3(0f, -0.18f, 0f);
            rootR[0] = 0.22f; rootR[1] = 0.16f; rootR[2] = 0.10f; rootR[3] = 0.04f;
            EmitTaperedBranchTubeCw(st, rootS, rootR, segs: 6, vBase: 0.04f, vSpan: 0.36f, branchDepth: 1.0f);
            EmitMicroVoxelBarkPlateCw(st, dir * 0.68f + new GVector3(0f, 0.24f, 0f), new GVector3(0.11f, 0.14f, 0.16f), az, 0.38f, runeBot, runeTop, 0.72f);
        }

        Span<GVector3> bough = stackalloc GVector3[4];
        Span<float> boughR = stackalloc float[4];
        for (int b = 0; b < 6; b++)
        {
            float az = (TwoPiTrees * b) / 6.0f + 0.45f;
            GVector3 dir = new(MathF.Cos(az), 0f, MathF.Sin(az));
            GVector3 tan = new(-dir.Z, 0f, dir.X);
            float startY = 0.60f + (b & 1) * 0.08f;
            bough[0] = dir * 0.14f + new GVector3(0f, startY, 0f);
            bough[1] = dir * 0.62f + tan * 0.08f + new GVector3(0f, startY + 0.18f, 0f);
            bough[2] = dir * 1.24f + tan * 0.14f + new GVector3(0f, startY + 0.36f, 0f);
            bough[3] = dir * 1.65f + tan * 0.10f + new GVector3(0f, startY + 0.42f, 0f);
            boughR[0] = 0.16f; boughR[1] = 0.11f; boughR[2] = 0.07f; boughR[3] = 0.03f;
            EmitTaperedBranchTubeCw(st, bough, boughR, segs: 6, vBase: 0.62f, vSpan: 0.35f, branchDepth: 1.5f);
        }
        return st.Commit();
    }

    private static ArrayMesh BuildErdtreeLuminousCanopyMeshCore()
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);

        const int tiers = 4;
        GColor innerCol = new(0.68f, 0.72f, 0.64f), tipCol = new(1.0f, 1.0f, 0.96f);
        GColor voxBot = new(0.76f, 0.74f, 0.66f), voxTop = new(1.0f, 0.98f, 0.90f);

        for (int tier = 0; tier < tiers; tier++)
        {
            float tF = tier / (float)(tiers - 1);
            float baseY = -0.18f + tier * 0.24f;
            float tierR = 1.28f - tF * 0.56f;
            int boughs = tier == 3 ? 6 : 9;
            for (int b = 0; b < boughs; b++)
            {
                float az = (TwoPiTrees * b) / boughs + tier * 0.52f;
                GVector3 dir = new(MathF.Cos(az), 0f, MathF.Sin(az));
                GVector3 side = new(-dir.Z, 0f, dir.X);
                EmitDroopingNeedleBoughFanCw(st, baseY, dir, side, tierR, 0.40f - tF * 0.10f, droop: 0.10f, archLift: 0.12f, tipLift: 0.09f, innerCol, tipCol);

                if ((b & 1) == 0)
                {
                    GVector3 clusterPos = dir * (tierR * 0.64f) + new GVector3(0f, baseY + 0.09f, 0f);
                    EmitMicroVoxelBarkPlateCw(st, clusterPos, new GVector3(0.16f, 0.10f, 0.16f), az, 0.12f, voxBot, voxTop, 0.80f);
                }
            }
        }
        return st.Commit();
    }

}
