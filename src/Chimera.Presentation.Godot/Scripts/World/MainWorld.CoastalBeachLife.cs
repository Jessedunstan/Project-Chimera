using System;
using Chimera.Core.Common;
using Chimera.Core.Ecology;
using Chimera.Core.HollowEarthRadial;
using Chimera.Core.Macro.Atmosphere;
using Chimera.Core.WorldGen.CavernBiomes;
using Chimera.Presentation.Godot.Voxel;
using Godot;
using GColor = Godot.Color;
using GVector2 = Godot.Vector2;
using GVector3 = Godot.Vector3;

namespace Chimera.Presentation.Godot.World;

/// <summary>
/// Shared Overworld + Radial Hollow Earth coastal beach life presenter.
/// Consumes <see cref="CoastalEcologySnapshot"/> via <see cref="CoastalEcologyEngine.SnapshotBuffer"/>
/// and renders Hermit Crabs (spiral cone shell + body + claws + 6 animated scuttling legs with shell-retreat),
/// 5-armed waving Starfish, 3 Palm Tree varieties (with shadow casting), wind-swaying Pampas Grass,
/// Seashells (Conch &amp; Scallop), and Fallen Coconuts via <see cref="MultiMeshInstance3D"/> (0B steady-state GC).
/// </summary>
public partial class MainWorld
{
    private const float CoastalTwoPi = MathF.PI * 2.0f;
    private const int MaxCrabLegs = CoastalEcologyEngine.MaxCritters * 6;

    private static readonly StringName CoastalUniformIsRadial = new("u_is_radial");
    private static readonly StringName CoastalUniformSphereCenter = new("u_sphere_center");
    private static readonly StringName CoastalUniformSimTime = new("u_sim_time");
    private static readonly StringName CoastalUniformWindDir = new("u_wind_dir");
    private static readonly StringName CoastalUniformWindStrength = new("u_wind_strength");
    private static readonly StringName CoastalUniformSunDir = new("u_sun_dir");

    private Node3D? _coastalBeachRoot;

    // Critter MultiMeshes
    private MultiMesh? _coastalCrabShellMm;
    private MultiMeshInstance3D? _coastalCrabShellInst;
    private MultiMesh? _coastalCrabBodyMm;
    private MultiMeshInstance3D? _coastalCrabBodyInst;
    private MultiMesh? _coastalCrabLegMm;
    private MultiMeshInstance3D? _coastalCrabLegInst;
    private MultiMesh? _coastalStarfishMm;
    private MultiMeshInstance3D? _coastalStarfishInst;

    // Prop MultiMeshes
    private MultiMesh? _coastalPalmLeaningTrunkMm;
    private MultiMeshInstance3D? _coastalPalmLeaningTrunkInst;
    private MultiMesh? _coastalPalmTallFanTrunkMm;
    private MultiMeshInstance3D? _coastalPalmTallFanTrunkInst;
    private MultiMesh? _coastalPalmTwinTrunkMm;
    private MultiMeshInstance3D? _coastalPalmTwinTrunkInst;
    private MultiMesh? _coastalPalmPinnateCrownMm;
    private MultiMeshInstance3D? _coastalPalmPinnateCrownInst;
    private MultiMesh? _coastalPalmFanCrownMm;
    private MultiMeshInstance3D? _coastalPalmFanCrownInst;
    private MultiMesh? _coastalPalmTwinCrownMm;
    private MultiMeshInstance3D? _coastalPalmTwinCrownInst;
    private MultiMesh? _coastalPampasGrassMm;
    private MultiMeshInstance3D? _coastalPampasGrassInst;
    private MultiMesh? _coastalConchShellMm;
    private MultiMeshInstance3D? _coastalConchShellInst;
    private MultiMesh? _coastalScallopShellMm;
    private MultiMeshInstance3D? _coastalScallopShellInst;
    private MultiMesh? _coastalCoconutMm;
    private MultiMeshInstance3D? _coastalCoconutInst;

    // Shared procedural bump materials
    private ShaderMaterial? _coastalShellMat;
    private ShaderMaterial? _coastalCrabChitinMat;
    private ShaderMaterial? _coastalStarfishMat;
    private ShaderMaterial? _coastalPalmBarkMat;
    private ShaderMaterial? _coastalPalmFrondMat;
    private ShaderMaterial? _coastalPampasMat;
    private ShaderMaterial? _coastalCoconutMat;

    private bool _coastalLifeInitialized;
    private ulong _coastalLastRenderedSimTick = ulong.MaxValue;
    private float _coastalLastRenderedSliceY = VoxelSliceCapRenderer.SliceDisabledSentinel;
    private bool _coastalLastRenderedHollow;

    private void InitializeCoastalBeachLife()
    {
        if (_coastalLifeInitialized && _coastalBeachRoot != null && IsInstanceValid(_coastalBeachRoot))
        {
            return;
        }

        _coastalBeachRoot = new Node3D { Name = "CoastalBeachLifeRoot" };
        AddChild(_coastalBeachRoot);

        _coastalShellMat = CreateCoastalShellShaderMaterial();
        _coastalCrabChitinMat = CreateCoastalCrabChitinShaderMaterial();
        _coastalStarfishMat = CreateCoastalStarfishShaderMaterial();
        _coastalPalmBarkMat = CreateCoastalPalmBarkShaderMaterial();
        _coastalPalmFrondMat = CreateCoastalPalmFrondShaderMaterial();
        _coastalPampasMat = CreateCoastalPampasShaderMaterial();
        _coastalCoconutMat = CreateCoastalCoconutShaderMaterial();

        (_coastalCrabShellMm, _coastalCrabShellInst) = CreateCoastalMultiMeshLayer(
            "CoastalHermitCrabShells",
            CoastalEcologyEngine.MaxCritters,
            BuildHermitSpiralShellMesh(),
            _coastalShellMat,
            castShadow: GeometryInstance3D.ShadowCastingSetting.On,
            useCustomData: false);

        (_coastalCrabBodyMm, _coastalCrabBodyInst) = CreateCoastalMultiMeshLayer(
            "CoastalHermitCrabBodies",
            CoastalEcologyEngine.MaxCritters,
            BuildHermitCrabBodyAndClawsMesh(),
            _coastalCrabChitinMat,
            castShadow: GeometryInstance3D.ShadowCastingSetting.On,
            useCustomData: false);

        (_coastalCrabLegMm, _coastalCrabLegInst) = CreateCoastalMultiMeshLayer(
            "CoastalHermitCrabLegs",
            MaxCrabLegs,
            BuildHermitCrabLegMesh(),
            _coastalCrabChitinMat,
            castShadow: GeometryInstance3D.ShadowCastingSetting.Off,
            useCustomData: false);

        (_coastalStarfishMm, _coastalStarfishInst) = CreateCoastalMultiMeshLayer(
            "CoastalStarfish",
            CoastalEcologyEngine.MaxCritters,
            BuildStarfishMesh(),
            _coastalStarfishMat,
            castShadow: GeometryInstance3D.ShadowCastingSetting.Off,
            useCustomData: true);

        // 3 Palm Tree Varieties — ALL with ShadowCastingSetting.On
        (_coastalPalmLeaningTrunkMm, _coastalPalmLeaningTrunkInst) = CreateCoastalMultiMeshLayer(
            "CoastalPalmCoconutLeaningTrunks",
            CoastalEcologyEngine.MaxProps,
            BuildLeaningPalmTrunkMesh(includeCoconuts: true),
            _coastalPalmBarkMat,
            castShadow: GeometryInstance3D.ShadowCastingSetting.On,
            useCustomData: false);

        (_coastalPalmPinnateCrownMm, _coastalPalmPinnateCrownInst) = CreateCoastalMultiMeshLayer(
            "CoastalPalmCoconutLeaningCrowns",
            CoastalEcologyEngine.MaxProps,
            BuildPinnatePalmCrownMesh(new GVector3(0.0f, 5.75f, 0.95f), crownScale: 1.0f),
            _coastalPalmFrondMat,
            castShadow: GeometryInstance3D.ShadowCastingSetting.On,
            useCustomData: true);

        (_coastalPalmTallFanTrunkMm, _coastalPalmTallFanTrunkInst) = CreateCoastalMultiMeshLayer(
            "CoastalPalmTallFanTrunks",
            CoastalEcologyEngine.MaxProps,
            BuildTallFanPalmTrunkMesh(),
            _coastalPalmBarkMat,
            castShadow: GeometryInstance3D.ShadowCastingSetting.On,
            useCustomData: false);

        (_coastalPalmFanCrownMm, _coastalPalmFanCrownInst) = CreateCoastalMultiMeshLayer(
            "CoastalPalmTallFanCrowns",
            CoastalEcologyEngine.MaxProps,
            BuildFanPalmCrownMesh(new GVector3(0.0f, 7.55f, 0.25f)),
            _coastalPalmFrondMat,
            castShadow: GeometryInstance3D.ShadowCastingSetting.On,
            useCustomData: true);

        (_coastalPalmTwinTrunkMm, _coastalPalmTwinTrunkInst) = CreateCoastalMultiMeshLayer(
            "CoastalPalmTwinIslandTrunks",
            CoastalEcologyEngine.MaxProps,
            BuildTwinIslandPalmTrunkMesh(),
            _coastalPalmBarkMat,
            castShadow: GeometryInstance3D.ShadowCastingSetting.On,
            useCustomData: false);

        (_coastalPalmTwinCrownMm, _coastalPalmTwinCrownInst) = CreateCoastalMultiMeshLayer(
            "CoastalPalmTwinIslandCrowns",
            CoastalEcologyEngine.MaxProps,
            BuildTwinIslandPalmCrownMesh(),
            _coastalPalmFrondMat,
            castShadow: GeometryInstance3D.ShadowCastingSetting.On,
            useCustomData: true);

        (_coastalPampasGrassMm, _coastalPampasGrassInst) = CreateCoastalMultiMeshLayer(
            "CoastalPampasGrass",
            CoastalEcologyEngine.MaxProps,
            BuildPampasGrassMesh(),
            _coastalPampasMat,
            castShadow: GeometryInstance3D.ShadowCastingSetting.Off,
            useCustomData: true);

        (_coastalConchShellMm, _coastalConchShellInst) = CreateCoastalMultiMeshLayer(
            "CoastalSeashellsConch",
            CoastalEcologyEngine.MaxProps,
            BuildConchShellMesh(),
            _coastalShellMat,
            castShadow: GeometryInstance3D.ShadowCastingSetting.Off,
            useCustomData: false);

        (_coastalScallopShellMm, _coastalScallopShellInst) = CreateCoastalMultiMeshLayer(
            "CoastalSeashellsScallop",
            CoastalEcologyEngine.MaxProps,
            BuildScallopShellMesh(),
            _coastalShellMat,
            castShadow: GeometryInstance3D.ShadowCastingSetting.Off,
            useCustomData: false);

        (_coastalCoconutMm, _coastalCoconutInst) = CreateCoastalMultiMeshLayer(
            "CoastalFallenCoconuts",
            CoastalEcologyEngine.MaxProps,
            BuildCoconutMesh(),
            _coastalCoconutMat,
            castShadow: GeometryInstance3D.ShadowCastingSetting.Off,
            useCustomData: false);

        _coastalLifeInitialized = true;
    }

    private (MultiMesh, MultiMeshInstance3D) CreateCoastalMultiMeshLayer(
        string name,
        int capacity,
        ArrayMesh mesh,
        ShaderMaterial material,
        GeometryInstance3D.ShadowCastingSetting castShadow,
        bool useCustomData)
    {
        var mm = new MultiMesh
        {
            TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
            UseColors = true,
            UseCustomData = useCustomData,
            InstanceCount = capacity,
            VisibleInstanceCount = 0,
            Mesh = mesh
        };

        var inst = new MultiMeshInstance3D
        {
            Name = name,
            Multimesh = mm,
            MaterialOverride = material,
            CastShadow = castShadow,
            ExtraCullMargin = 4096.0f
        };
        _coastalBeachRoot!.AddChild(inst);
        return (mm, inst);
    }

    private void UpdateCoastalBeachLife()
    {
        if (!_coastalLifeInitialized || _coastalBeachRoot == null || !IsInstanceValid(_coastalBeachRoot))
        {
            InitializeCoastalBeachLife();
        }
        if (!_coastalLifeInitialized || _coastalBeachRoot == null) return;

        bool isHollow = IsRadialHollowEarthActive;

        // If Hollow Earth simulation worker bypassed StepGraduatedCoreSimsAllostatic, keep Hollow Earth coastal sim synced at 60Hz
        if (isHollow && _radialHollowInitialized)
        {
            StepCoastalEcologyHollowEarthIfNeeded();
        }

        // Subterranean visibility guard in Overworld (do not hide when Z-slicing reveals surface)
        if (!isHollow && _cameraController != null && _stratigraphy != null)
        {
            GVector3 heroPos = _cameraController.HeroPosition;
            GVector3 camPos = (_cameraController.Camera != null && IsInstanceValid(_cameraController.Camera))
                ? _cameraController.Camera.GlobalPosition
                : heroPos;
            ulong mt = _snapshotBuffer?.Current?.MicroTickIndex ?? (ulong)_currentSimMicroTick;
            float heroSurfY = _stratigraphy.GetContinuousSurfaceElevation(heroPos.X, heroPos.Z);
            var cavAtmo = CavernAtmosphereBlender.Evaluate(heroPos.Y, heroSurfY, in _currentCavernBiomeBlend, mt);
            float camSurfY = _stratigraphy.GetContinuousSurfaceElevation(camPos.X, camPos.Z);
            bool camDeepUnderground = camPos.Y < (camSurfY - 4.0f) && _currentSliceY >= VoxelSliceCapRenderer.SliceDisabledSentinel - 1.0f;

            bool showOverworld = !(cavAtmo.IsSubterraneanDominant && camDeepUnderground);
            if (_coastalBeachRoot.Visible != showOverworld)
            {
                _coastalBeachRoot.Visible = showOverworld;
            }
            if (!showOverworld) return;
        }
        else if (!_coastalBeachRoot.Visible)
        {
            _coastalBeachRoot.Visible = true;
        }

        CoastalEcologySnapshot snapshot = _coastalEcologyEngine.SnapshotBuffer.Current;
        if (!snapshot.Initialized)
        {
            ZeroCoastalVisibleCounts();
            return;
        }

        // Update animated coastal breeze & sun uniforms every frame (0B GC)
        float simTime = snapshot.Summary.MicroTickIndex * SimulationConstants.FixedMicroDeltaTime;
        GVector2 windDir = new(0.84f, 0.54f);
        float windStrength = 1.0f;
        if (!isHollow && _snapshotBuffer != null)
        {
            var env = _snapshotBuffer.Current.Environment;
            GVector2 w = new(env.WindVelocityX, env.WindVelocityZ);
            float lenSq = w.LengthSquared();
            if (lenSq > 1e-4f)
            {
                float len = MathF.Sqrt(lenSq);
                windDir = w / len;
                windStrength = Math.Clamp(0.55f + len * 0.08f, 0.55f, 1.80f);
            }
        }
        else if (isHollow)
        {
            windStrength = 0.90f;
        }

        GVector3 sunDir = (_sunLight != null && IsInstanceValid(_sunLight) && DisplayServer.GetName() != "headless")
            ? _sunLight.GlobalTransform.Basis.Z
            : new GVector3(0.40f, 0.84f, 0.36f);
        GVector3 sphereCenter = isHollow
            ? new GVector3(_radialHollowConfig.SphereCenter.X, _radialHollowConfig.SphereCenter.Y, _radialHollowConfig.SphereCenter.Z)
            : GVector3.Zero;

        UpdateCoastalMaterialUniforms(_coastalShellMat, isHollow, sphereCenter, simTime, windDir, windStrength, sunDir);
        UpdateCoastalMaterialUniforms(_coastalCrabChitinMat, isHollow, sphereCenter, simTime, windDir, windStrength, sunDir);
        UpdateCoastalMaterialUniforms(_coastalStarfishMat, isHollow, sphereCenter, simTime, windDir, windStrength, sunDir);
        UpdateCoastalMaterialUniforms(_coastalPalmBarkMat, isHollow, sphereCenter, simTime, windDir, windStrength, sunDir);
        UpdateCoastalMaterialUniforms(_coastalPalmFrondMat, isHollow, sphereCenter, simTime, windDir, windStrength, sunDir);
        UpdateCoastalMaterialUniforms(_coastalPampasMat, isHollow, sphereCenter, simTime, windDir, windStrength, sunDir);
        UpdateCoastalMaterialUniforms(_coastalCoconutMat, isHollow, sphereCenter, simTime, windDir, windStrength, sunDir);

        bool sliceActive = !isHollow && _currentSliceY < VoxelSliceCapRenderer.SliceDisabledSentinel - 1.0f;
        float sliceY = _currentSliceY;

        // 1. Update Critters (Hermit Crabs + Starfish)
        ReadOnlySpan<CoastalCritterState> critters = snapshot.ActiveCritters;
        int crabShellIdx = 0;
        int crabBodyIdx = 0;
        int crabLegIdx = 0;
        int starfishIdx = 0;

        for (int i = 0; i < critters.Length; i++)
        {
            ref readonly CoastalCritterState c = ref critters[i];
            if (c.Kind == CoastalCritterKind.None) continue;
            if (sliceActive && c.Position.Y > sliceY + 0.5f) continue;

            GVector3 pos = new(c.Position.X, c.Position.Y, c.Position.Z);
            Basis basis = BuildCoastalOrientationBasis(c.UpDirection, c.ForwardDirection);
            float scale = Math.Clamp(c.Scale, 0.25f, 2.5f);
            float hash01 = (c.SeedHash & 0xFFFFu) / 65535.0f;

            if (c.Kind == CoastalCritterKind.Starfish)
            {
                if (starfishIdx >= CoastalEcologyEngine.MaxCritters) continue;
                Basis sb = basis.ScaledLocal(new GVector3(scale, scale, scale));
                _coastalStarfishMm!.SetInstanceTransform(starfishIdx, new Transform3D(sb, pos + basis.Y * (0.015f * scale)));
                GColor sfCol = hash01 < 0.34f
                    ? new GColor(0.92f, 0.36f, 0.22f)
                    : (hash01 < 0.68f ? new GColor(0.94f, 0.54f, 0.18f) : new GColor(0.84f, 0.26f, 0.36f));
                _coastalStarfishMm.SetInstanceColor(starfishIdx, sfCol);
                _coastalStarfishMm.SetInstanceCustomData(starfishIdx, new GColor(c.GaitOrWavePhaseRad, c.ArmWaveAmplitude01, hash01, 0.0f));
                starfishIdx++;
                continue;
            }

            if (c.Kind is CoastalCritterKind.HermitCrabLarge or CoastalCritterKind.HermitCrabSmall)
            {
                if (crabShellIdx >= CoastalEcologyEngine.MaxCritters) continue;

                // When IsTuckedInShell == 1, immediately fold/retract legs & body deep into the spiral shell cavity
                float tuck = c.IsTuckedInShell != 0 ? MathF.Max(c.ShellTuck01, 0.90f) : c.ShellTuck01;
                float open01 = Math.Clamp(1.0f - tuck, 0.0f, 1.0f);
                bool isLarge = c.Kind == CoastalCritterKind.HermitCrabLarge;

                // Subtle scuttle rock on shell while walking
                float shellRock = MathF.Sin(c.GaitOrWavePhaseRad * 2.0f) * 0.055f * open01;
                float shellSink = tuck * 0.03f * scale;
                Basis shellBasis = basis * new Basis(GVector3.Forward, shellRock);
                GVector3 shellPos = pos + basis.Y * ((0.03f * scale) - shellSink);
                _coastalCrabShellMm!.SetInstanceTransform(crabShellIdx, new Transform3D(shellBasis.ScaledLocal(new GVector3(scale, scale, scale)), shellPos));
                GColor shellCol = isLarge
                    ? (hash01 < 0.5f ? new GColor(0.82f, 0.52f, 0.38f) : new GColor(0.74f, 0.44f, 0.34f))
                    : (hash01 < 0.5f ? new GColor(0.94f, 0.80f, 0.66f) : new GColor(0.90f, 0.70f, 0.56f));
                _coastalCrabShellMm.SetInstanceColor(crabShellIdx, shellCol);
                crabShellIdx++;

                // Body + claws & 6 animated scuttling legs (hidden completely inside shell once tucked)
                if (open01 > 0.02f)
                {
                    if (crabBodyIdx < CoastalEcologyEngine.MaxCritters)
                    {
                        float extendZ = (0.14f * open01 - 0.10f * tuck) * scale;
                        float bodyBob = MathF.Abs(MathF.Sin(c.GaitOrWavePhaseRad)) * 0.018f * open01 * scale;
                        float bodyScale = scale * (0.15f + 0.85f * open01);
                        GVector3 bodyPos = pos + basis.Y * (0.045f * scale + bodyBob) + basis.Z * extendZ;
                        _coastalCrabBodyMm!.SetInstanceTransform(
                            crabBodyIdx,
                            new Transform3D(basis.ScaledLocal(new GVector3(bodyScale, bodyScale, bodyScale)), bodyPos));
                        GColor bodyCol = isLarge ? new GColor(0.86f, 0.30f, 0.16f) : new GColor(0.94f, 0.44f, 0.22f);
                        _coastalCrabBodyMm.SetInstanceColor(crabBodyIdx, bodyCol);
                        crabBodyIdx++;
                    }

                    // 6 animated scuttling legs (3 left, 3 right) with tripod alternating gait
                    GColor legCol = isLarge ? new GColor(0.82f, 0.28f, 0.14f) : new GColor(0.90f, 0.40f, 0.20f);
                    for (int leg = 0; leg < 6 && crabLegIdx < MaxCrabLegs; leg++)
                    {
                        float sideSign = leg < 3 ? -1.0f : 1.0f;
                        int slot = leg % 3; // 0 = front, 1 = mid, 2 = rear
                        bool oddTripod = ((leg & 1) == 1);
                        float legPhase = c.GaitOrWavePhaseRad + (oddTripod ? MathF.PI : 0.0f) + slot * 0.45f;

                        float strideYaw = MathF.Sin(legPhase) * 0.38f * open01;
                        float liftPitch = MathF.Max(0.0f, MathF.Cos(legPhase)) * 0.30f * open01;

                        // Fan out laterally when scuttling; fold tight backward toward shell core when tucking
                        float baseFanYaw = sideSign * (MathF.PI * 0.5f) + sideSign * ((1 - slot) * 0.36f);
                        float tuckedYaw = sideSign * (MathF.PI * 0.88f);
                        float legYaw = Mathf.Lerp(baseFanYaw + strideYaw, tuckedYaw, tuck);

                        GVector3 hipOffsetLocal = new(
                            sideSign * 0.08f * open01 * scale,
                            (0.055f * open01 + 0.02f * tuck) * scale,
                            ((0.12f - slot * 0.045f) * open01 - 0.08f * tuck) * scale);
                        GVector3 hipWorld = pos + (basis.X * hipOffsetLocal.X) + (basis.Y * hipOffsetLocal.Y) + (basis.Z * hipOffsetLocal.Z);

                        Basis legRot = basis
                            * new Basis(GVector3.Up, legYaw)
                            * new Basis(GVector3.Right, -liftPitch + (0.35f * tuck));
                        float legScale = scale * (0.20f + 0.80f * open01);
                        _coastalCrabLegMm!.SetInstanceTransform(
                            crabLegIdx,
                            new Transform3D(legRot.ScaledLocal(new GVector3(legScale, legScale, legScale)), hipWorld));
                        _coastalCrabLegMm.SetInstanceColor(crabLegIdx, legCol);
                        crabLegIdx++;
                    }
                }
            }
        }

        _coastalCrabShellMm!.VisibleInstanceCount = crabShellIdx;
        _coastalCrabBodyMm!.VisibleInstanceCount = crabBodyIdx;
        _coastalCrabLegMm!.VisibleInstanceCount = crabLegIdx;
        _coastalStarfishMm!.VisibleInstanceCount = starfishIdx;

        // 2. Update Props (3 Palm varieties, Pampas Grass, Conch & Scallop Seashells, Fallen Coconuts)
        bool propStaticDirty =
            _coastalLastRenderedSimTick != snapshot.Summary.MicroTickIndex ||
            MathF.Abs(_coastalLastRenderedSliceY - sliceY) > 0.05f ||
            _coastalLastRenderedHollow != isHollow;

        // Note: Props only change when Populate* runs (on realm switch / region move) or slice changes,
        // so we can update transforms cleanly whenever snapshot tick or slice changes (0B GC).
        if (propStaticDirty)
        {
            _coastalLastRenderedSimTick = snapshot.Summary.MicroTickIndex;
            _coastalLastRenderedSliceY = sliceY;
            _coastalLastRenderedHollow = isHollow;

            ReadOnlySpan<CoastalPropState> props = snapshot.ActiveProps;
            int palmLeanIdx = 0;
            int palmFanIdx = 0;
            int palmTwinIdx = 0;
            int pampasIdx = 0;
            int conchIdx = 0;
            int scallopIdx = 0;
            int coconutIdx = 0;

            for (int i = 0; i < props.Length; i++)
            {
                ref readonly CoastalPropState p = ref props[i];
                if (p.Kind == CoastalPropKind.None) continue;
                if (sliceActive && p.Position.Y > sliceY + 0.5f) continue;

                GVector3 pos = new(p.Position.X, p.Position.Y, p.Position.Z);
                Basis baseBasis = BuildCoastalOrientationBasis(p.UpDirection, p.ForwardDirection);
                float scale = Math.Clamp(p.Scale, 0.25f, 3.0f);
                float hue = p.ColorTintHue01;

                switch (p.Kind)
                {
                    case CoastalPropKind.PalmCoconutLeaning:
                    {
                        if (palmLeanIdx >= CoastalEcologyEngine.MaxProps) break;
                        Basis leanBasis = baseBasis * new Basis(GVector3.Right, p.LeanAngleRad);
                        Transform3D xf = new(leanBasis.ScaledLocal(new GVector3(scale, scale, scale)), pos - baseBasis.Y * 0.08f);
                        _coastalPalmLeaningTrunkMm!.SetInstanceTransform(palmLeanIdx, xf);
                        _coastalPalmLeaningTrunkMm.SetInstanceColor(palmLeanIdx, new GColor(0.54f + hue * 0.08f, 0.43f + hue * 0.06f, 0.31f));
                        _coastalPalmPinnateCrownMm!.SetInstanceTransform(palmLeanIdx, xf);
                        _coastalPalmPinnateCrownMm.SetInstanceColor(palmLeanIdx, new GColor(0.24f + hue * 0.12f, 0.62f + hue * 0.14f, 0.18f));
                        _coastalPalmPinnateCrownMm.SetInstanceCustomData(palmLeanIdx, new GColor(hue, scale, 0.0f, 0.0f));
                        palmLeanIdx++;
                        break;
                    }
                    case CoastalPropKind.PalmTallFan:
                    {
                        if (palmFanIdx >= CoastalEcologyEngine.MaxProps) break;
                        Basis leanBasis = baseBasis * new Basis(GVector3.Right, p.LeanAngleRad * 0.5f);
                        Transform3D xf = new(leanBasis.ScaledLocal(new GVector3(scale, scale, scale)), pos - baseBasis.Y * 0.08f);
                        _coastalPalmTallFanTrunkMm!.SetInstanceTransform(palmFanIdx, xf);
                        _coastalPalmTallFanTrunkMm.SetInstanceColor(palmFanIdx, new GColor(0.50f + hue * 0.08f, 0.42f + hue * 0.05f, 0.34f));
                        _coastalPalmFanCrownMm!.SetInstanceTransform(palmFanIdx, xf);
                        _coastalPalmFanCrownMm.SetInstanceColor(palmFanIdx, new GColor(0.30f + hue * 0.14f, 0.66f + hue * 0.12f, 0.22f));
                        _coastalPalmFanCrownMm.SetInstanceCustomData(palmFanIdx, new GColor(hue, scale, 0.0f, 0.0f));
                        palmFanIdx++;
                        break;
                    }
                    case CoastalPropKind.PalmTwinIsland:
                    {
                        if (palmTwinIdx >= CoastalEcologyEngine.MaxProps) break;
                        Basis leanBasis = baseBasis * new Basis(GVector3.Right, p.LeanAngleRad * 0.65f);
                        Transform3D xf = new(leanBasis.ScaledLocal(new GVector3(scale, scale, scale)), pos - baseBasis.Y * 0.08f);
                        _coastalPalmTwinTrunkMm!.SetInstanceTransform(palmTwinIdx, xf);
                        _coastalPalmTwinTrunkMm.SetInstanceColor(palmTwinIdx, new GColor(0.52f + hue * 0.08f, 0.40f + hue * 0.06f, 0.28f));
                        _coastalPalmTwinCrownMm!.SetInstanceTransform(palmTwinIdx, xf);
                        _coastalPalmTwinCrownMm.SetInstanceColor(palmTwinIdx, new GColor(0.22f + hue * 0.12f, 0.64f + hue * 0.14f, 0.20f));
                        _coastalPalmTwinCrownMm.SetInstanceCustomData(palmTwinIdx, new GColor(hue, scale, 0.0f, 0.0f));
                        palmTwinIdx++;
                        break;
                    }
                    case CoastalPropKind.PampasGrass:
                    {
                        if (pampasIdx >= CoastalEcologyEngine.MaxProps) break;
                        Transform3D xf = new(baseBasis.ScaledLocal(new GVector3(scale, scale, scale)), pos - baseBasis.Y * 0.04f);
                        _coastalPampasGrassMm!.SetInstanceTransform(pampasIdx, xf);
                        _coastalPampasGrassMm.SetInstanceColor(pampasIdx, new GColor(0.92f - hue * 0.06f, 0.86f - hue * 0.04f, 0.74f + hue * 0.08f));
                        _coastalPampasGrassMm.SetInstanceCustomData(pampasIdx, new GColor(hue, scale, 0.0f, 0.0f));
                        pampasIdx++;
                        break;
                    }
                    case CoastalPropKind.SeashellConch:
                    {
                        if (conchIdx >= CoastalEcologyEngine.MaxProps) break;
                        float s = scale * 0.92f;
                        Transform3D xf = new(baseBasis.ScaledLocal(new GVector3(s, s, s)), pos + baseBasis.Y * (0.04f * s));
                        _coastalConchShellMm!.SetInstanceTransform(conchIdx, xf);
                        _coastalConchShellMm.SetInstanceColor(conchIdx, new GColor(0.95f, 0.76f + hue * 0.14f, 0.70f + hue * 0.14f));
                        conchIdx++;
                        break;
                    }
                    case CoastalPropKind.SeashellScallop:
                    {
                        if (scallopIdx >= CoastalEcologyEngine.MaxProps) break;
                        float s = scale * 0.95f;
                        Transform3D xf = new(baseBasis.ScaledLocal(new GVector3(s, s, s)), pos + baseBasis.Y * (0.025f * s));
                        _coastalScallopShellMm!.SetInstanceTransform(scallopIdx, xf);
                        _coastalScallopShellMm.SetInstanceColor(scallopIdx, new GColor(0.96f, 0.88f + hue * 0.08f, 0.82f + hue * 0.10f));
                        scallopIdx++;
                        break;
                    }
                    case CoastalPropKind.Coconut:
                    {
                        if (coconutIdx >= CoastalEcologyEngine.MaxProps) break;
                        Basis tilt = baseBasis * new Basis(GVector3.Forward, (hue - 0.5f) * 0.45f);
                        Transform3D xf = new(tilt.ScaledLocal(new GVector3(scale, scale, scale)), pos + baseBasis.Y * (0.08f * scale));
                        _coastalCoconutMm!.SetInstanceTransform(coconutIdx, xf);
                        _coastalCoconutMm.SetInstanceColor(coconutIdx, new GColor(0.36f + hue * 0.10f, 0.22f + hue * 0.06f, 0.12f));
                        coconutIdx++;
                        break;
                    }
                }
            }

            _coastalPalmLeaningTrunkMm!.VisibleInstanceCount = palmLeanIdx;
            _coastalPalmPinnateCrownMm!.VisibleInstanceCount = palmLeanIdx;
            _coastalPalmTallFanTrunkMm!.VisibleInstanceCount = palmFanIdx;
            _coastalPalmFanCrownMm!.VisibleInstanceCount = palmFanIdx;
            _coastalPalmTwinTrunkMm!.VisibleInstanceCount = palmTwinIdx;
            _coastalPalmTwinCrownMm!.VisibleInstanceCount = palmTwinIdx;
            _coastalPampasGrassMm!.VisibleInstanceCount = pampasIdx;
            _coastalConchShellMm!.VisibleInstanceCount = conchIdx;
            _coastalScallopShellMm!.VisibleInstanceCount = scallopIdx;
            _coastalCoconutMm!.VisibleInstanceCount = coconutIdx;
        }
    }

    private void ZeroCoastalVisibleCounts()
    {
        if (_coastalCrabShellMm != null) _coastalCrabShellMm.VisibleInstanceCount = 0;
        if (_coastalCrabBodyMm != null) _coastalCrabBodyMm.VisibleInstanceCount = 0;
        if (_coastalCrabLegMm != null) _coastalCrabLegMm.VisibleInstanceCount = 0;
        if (_coastalStarfishMm != null) _coastalStarfishMm.VisibleInstanceCount = 0;
        if (_coastalPalmLeaningTrunkMm != null) _coastalPalmLeaningTrunkMm.VisibleInstanceCount = 0;
        if (_coastalPalmPinnateCrownMm != null) _coastalPalmPinnateCrownMm.VisibleInstanceCount = 0;
        if (_coastalPalmTallFanTrunkMm != null) _coastalPalmTallFanTrunkMm.VisibleInstanceCount = 0;
        if (_coastalPalmFanCrownMm != null) _coastalPalmFanCrownMm.VisibleInstanceCount = 0;
        if (_coastalPalmTwinTrunkMm != null) _coastalPalmTwinTrunkMm.VisibleInstanceCount = 0;
        if (_coastalPalmTwinCrownMm != null) _coastalPalmTwinCrownMm.VisibleInstanceCount = 0;
        if (_coastalPampasGrassMm != null) _coastalPampasGrassMm.VisibleInstanceCount = 0;
        if (_coastalConchShellMm != null) _coastalConchShellMm.VisibleInstanceCount = 0;
        if (_coastalScallopShellMm != null) _coastalScallopShellMm.VisibleInstanceCount = 0;
        if (_coastalCoconutMm != null) _coastalCoconutMm.VisibleInstanceCount = 0;
    }

    private static Basis BuildCoastalOrientationBasis(System.Numerics.Vector3 upVec, System.Numerics.Vector3 fwdVec)
    {
        GVector3 up = new(upVec.X, upVec.Y, upVec.Z);
        if (up.LengthSquared() < 1e-6f) up = GVector3.Up;
        else up = up.Normalized();

        GVector3 fwd = new(fwdVec.X, fwdVec.Y, fwdVec.Z);
        fwd -= up * fwd.Dot(up);
        if (fwd.LengthSquared() < 1e-6f)
        {
            GVector3 refAx = MathF.Abs(up.Y) < 0.92f ? GVector3.Up : GVector3.Right;
            fwd = up.Cross(refAx).Normalized();
        }
        else
        {
            fwd = fwd.Normalized();
        }

        // Right-handed basis: X = up x fwd, Y = up, Z = fwd -> det = +1 (preserves CW winding)
        GVector3 right = up.Cross(fwd).Normalized();
        fwd = right.Cross(up).Normalized();
        return new Basis(right, up, fwd);
    }

    private static void UpdateCoastalMaterialUniforms(
        ShaderMaterial? mat,
        bool isHollow,
        GVector3 sphereCenter,
        float simTime,
        GVector2 windDir,
        float windStrength,
        GVector3 sunDir)
    {
        if (mat == null) return;
        mat.SetShaderParameter(CoastalUniformIsRadial, isHollow ? 1.0f : 0.0f);
        mat.SetShaderParameter(CoastalUniformSphereCenter, sphereCenter);
        mat.SetShaderParameter(CoastalUniformSimTime, simTime);
        mat.SetShaderParameter(CoastalUniformWindDir, windDir);
        mat.SetShaderParameter(CoastalUniformWindStrength, windStrength);
        mat.SetShaderParameter(CoastalUniformSunDir, sunDir);
    }

}
