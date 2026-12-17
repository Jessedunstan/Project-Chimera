using System;
using System.Numerics;
using Chimera.Core.Macro.Geology;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Physics;
using Chimera.Core.Voxels;
using Chimera.Presentation.Godot.World;
using Godot;
using GColor = Godot.Color;
using GVector2 = Godot.Vector2;
using GVector3 = Godot.Vector3;
using SVector2 = System.Numerics.Vector2;
using SVector3 = System.Numerics.Vector3;

namespace Chimera.Presentation.Godot.Voxel;

/// <summary>
/// Live Godot 4.7 Forward+ Vulkan showcase for the 256 x 256 GPU Compute FluidFlux + FluidNinja solver,
/// first-principles soil bearing-pressure boot contacts (P = F_n / A), and real PhysicalSpellEngine projectiles
/// (`/test fluid_vfx`, `/vfx_heat`, `/vfx_cold`, `/vfx_blast`, `/vfx_rain`, `/vfx_wind`, `/cast <spell>`).
/// </summary>
public partial class TestSeedFluidVfxSite : Node3D
{
    private const int TemplateGridN = UnifiedFluidVfxFieldEngine.DefaultGridSize; // 64 stratigraphy template
    private const float TemplateSpacing = UnifiedFluidVfxFieldEngine.DefaultCellSpacingMeters; // 0.5m
    private const int MaxVfxPuffs = 384;
    private const int MaxSpellOrbs = PhysicalSpellEngine.MaxActiveProjectiles;
    private const float HeroBootSoleAreaM2 = 0.028f; // Standard boot sole surface area (m^2)

    private readonly UnifiedFluidVfxFieldEngine _templateField = new(TemplateGridN, TemplateSpacing);
    private readonly GpuFluidVfxComputeRunner _computeRunner = new();
    private readonly PhysicalSpellEngine _spellEngine = new();
    private readonly GroundClastAndTurfWearEngine _clastEngine = new(48, 1.0f);
    private readonly FluidVfxImpulseGpu[] _spellImpulseScratch = new FluidVfxImpulseGpu[PhysicalSpellEngine.MaxEmittedImpulsesPerTick];

    private Image? _fieldImg;
    private Image? _thermalImg;
    private ImageTexture? _fieldTex;
    private ImageTexture? _thermalTex;

    private MeshInstance3D? _surfaceOverlayMesh;
    private ShaderMaterial? _surfaceMat;
    private MultiMeshInstance3D? _vfxPuffsInstance;
    private MultiMesh? _vfxPuffsMultiMesh;
    private MultiMeshInstance3D? _spellOrbsInstance;
    private MultiMesh? _spellOrbsMultiMesh;
    private MultiMeshInstance3D? _activeClastsInstance;
    private MultiMesh? _activeClastsMultiMesh;

    private bool _siteStamped;
    private bool _siteBuilt;
    private bool _clastGridInitialized;
    private bool _clastAnchoredAtFluidVfx;
    private GeologicalStratigraphyGenerator? _cachedStratigraphy;
    private (int WorldX, int WorldZ)? _cachedFluidSite;
    private float _siteCenterX;
    private float _siteCenterZ;
    private float _simAccum;
    private float _elapsed;
    private float _strideAccum;
    private bool _leftFootNext;
    private float _prevHeroVelY;
    private bool _wasGrounded = true;
    private float _rainRate = 0.045f;
    private GVector2 _ambientWind = new(2.4f, 0.6f);
    private readonly System.Collections.Concurrent.ConcurrentQueue<(int Vx, int Vy, int Vz, float WorldX, float WorldZ)> _pendingVoxelWearUpdates = new();

    public bool GpuComputeActive => _computeRunner.GpuComputeActive;
    public int ActiveGridSize => _computeRunner.ActiveGridSize;
    public float LastComputeStepMs => _computeRunner.LastStepMs;

    public override void _Ready()
    {
        EnsureClastMultiMeshInitialized();
    }

    private static ArrayMesh BuildProceduralUnitBoxMesh(GVector3 size)
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);
        float hx = size.X * 0.5f, hy = size.Y * 0.5f, hz = size.Z * 0.5f;
        GVector3[] c =
        {
            new(-hx, -hy, hz), new(hx, -hy, hz), new(hx, hy, hz), new(-hx, hy, hz),
            new(hx, -hy, -hz), new(-hx, -hy, -hz), new(-hx, hy, -hz), new(hx, hy, -hz)
        };
        int[][] faces =
        {
            new[] { 0, 1, 2, 0, 2, 3 }, new[] { 4, 5, 6, 4, 6, 7 },
            new[] { 5, 0, 3, 5, 3, 6 }, new[] { 1, 4, 7, 1, 7, 2 },
            new[] { 3, 2, 7, 3, 7, 6 }, new[] { 5, 4, 1, 5, 1, 0 }
        };
        GVector3[] norms =
        {
            new(0, 0, 1), new(0, 0, -1), new(-1, 0, 0), new(1, 0, 0), new(0, 1, 0), new(0, -1, 0)
        };
        for (int f = 0; f < 6; f++)
        {
            st.SetNormal(norms[f]);
            for (int k = 0; k < 6; k++) st.AddVertex(c[faces[f][k]]);
        }
        return st.Commit();
    }

    private void EnsureClastMultiMeshInitialized()
    {
        if (_activeClastsMultiMesh != null) return;
        var clastMesh = BuildProceduralUnitBoxMesh(new GVector3(0.11f, 0.08f, 0.13f));
        var clastMat = new StandardMaterial3D
        {
            VertexColorUseAsAlbedo = true,
            Roughness = 0.85f,
            ShadingMode = BaseMaterial3D.ShadingModeEnum.PerVertex
        };
        _activeClastsMultiMesh = new MultiMesh
        {
            TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
            UseColors = true,
            InstanceCount = GroundClastAndTurfWearEngine.MaxActiveClasts,
            VisibleInstanceCount = 0,
            Mesh = clastMesh
        };
        _activeClastsInstance = new MultiMeshInstance3D
        {
            Name = "ActiveBubbleGroundClasts",
            Multimesh = _activeClastsMultiMesh,
            MaterialOverride = clastMat,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.On
        };
        AddChild(_activeClastsInstance);
    }

    /// <summary>
    /// Drains pending ground turf/moisture/mud wear updates on the single-writer VoxelWorld simulation thread.
    /// </summary>
    public bool ApplyPendingVoxelWearOnSimThread(VoxelWorld voxelWorld)
    {
        bool mutated = false;
        while (_pendingVoxelWearUpdates.TryDequeue(out var item))
        {
            var surfVox = voxelWorld.GetVoxel(item.Vx, item.Vy, item.Vz);
            if (!surfVox.IsAir && _clastEngine.SyncWearToVoxelCell(item.WorldX, item.WorldZ, ref surfVox) != 0)
            {
                voxelWorld.SetVoxel(item.Vx, item.Vy, item.Vz, in surfVox);
                mutated = true;
            }
        }
        return mutated;
    }

    public bool EnsureSiteBuilt(int siteWorldX, int siteWorldZ, VoxelWorld voxelWorld, GeologicalStratigraphyGenerator stratigraphy)
    {
        bool stampedNew = false;

        if (!_siteStamped)
        {
            _siteStamped = true;
            _siteCenterX = siteWorldX + 0.5f;
            _siteCenterZ = siteWorldZ + 0.5f;
            _templateField.ConfigureOrigin(_siteCenterX, _siteCenterZ);

            // Stamp authentic voxel test terrain pads onto TEST SEED stratigraphy (100% real VoxelWorld voxels)
            for (int dz = -14; dz <= 6; dz++)
            {
                for (int dx = -14; dx <= 14; dx++)
                {
                    int wx = siteWorldX + dx;
                    int wz = siteWorldZ + dz;
                    int baseSurf = stratigraphy.GetSurfaceElevation(wx, wz);

                    int carveDepth = dz <= -3 ? Math.Clamp((-dz) / 5, 1, 2) : 0;
                    int targetY = baseSurf - carveDepth;
                    MaterialId mat = dx < -1
                        ? (dz > -7 ? MaterialId.SoilSand : MaterialId.SoilLoam)
                        : (dx > 1 ? MaterialId.SoilLoam : MaterialId.RockGranite);

                    var vox = Chimera.Core.Voxels.Voxel.CreateSolid(mat);
                    if (dx > 1 && dz > -10)
                    {
                        vox = vox.WithFloraTurfGrowth(0.95f);
                    }
                    voxelWorld.SetVoxel(wx, targetY, wz, in vox);
                    for (int y = targetY + 1; y <= baseSurf + 6; y++)
                    {
                        voxelWorld.SetVoxel(wx, y, wz, Chimera.Core.Voxels.Voxel.Air);
                    }
                }
            }

            // Initialize engine terrain heights & physical sediment properties
            for (int gz = 0; gz < TemplateGridN; gz++)
            {
                float wzf = _templateField.OriginWorldZ + (gz + 0.5f) * TemplateSpacing;
                int wz = (int)MathF.Floor(wzf);
                int dz = wz - siteWorldZ;

                for (int gx = 0; gx < TemplateGridN; gx++)
                {
                    float wxf = _templateField.OriginWorldX + (gx + 0.5f) * TemplateSpacing;
                    int wx = (int)MathF.Floor(wxf);
                    int dx = wx - siteWorldX;

                    int baseSurf = stratigraphy.GetSurfaceElevation(wx, wz);
                    int carveDepth = (dx >= -14 && dx <= 14 && dz >= -14 && dz <= 6 && dz <= -3)
                        ? Math.Clamp((-dz) / 5, 1, 2)
                        : 0;

                    ref var c = ref _templateField.GetCellRef(gx, gz);
                    c.TerrainHeightY = baseSurf + 1.0f - carveDepth;
                    c.LooseSedimentS = dx > 1 ? 0.35f : 0.90f;
                    c.TurfRootLock01 = (dx > 1 && dz > -10) ? 0.94f : 0.04f;
                    c.TemperatureK = UnifiedFluidVfxFieldEngine.AmbientTempK;
                }
            }

            // Initialize Vulkan GPU Compute (or CPU fallback if headless) from this exact stratigraphy state
            _computeRunner.InitializeFromCpuTemplate(_templateField);

            // Initialize Active-Bubble Sleep-on-Settle Ground Clast & Turf-Path-Mud Engine
            _cachedFluidSite = (siteWorldX, siteWorldZ);
            _cachedStratigraphy = stratigraphy;
            InitializeFluidVfxClastGrid();
            // Seed initial pebble kicks proportional to standard carried dwarf weight (115 kg * g)
            float entryLoadN = 115.0f * GroundClastAndTurfWearEngine.GravityMs2;
            _clastEngine.ApplyActorFootstepOrKick(_siteCenterX - 3.0f, _siteCenterZ - 4.0f, HeroBootSoleAreaM2, entryLoadN, 3.2f, -1.8f, isInsideActiveBubble: true, 0.016f);
            _clastEngine.ApplyActorFootstepOrKick(_siteCenterX + 3.0f, _siteCenterZ - 4.0f, HeroBootSoleAreaM2, entryLoadN, -2.5f, -2.0f, isInsideActiveBubble: true, 0.016f);

            // Seed initial demonstrations via real physical impulses & real spell projectiles!
            _computeRunner.EnqueueImpulse(new FluidVfxImpulseGpu
            {
                WorldX = _siteCenterX - 4.5f,
                WorldZ = _siteCenterZ - 6.5f,
                RadiusOrArea = 3.2f,
                ForceOrDeltaH = 0.28f,
                DeltaTempK = -72.0f,
                VelX = 0.4f,
                Kind = 0.0f
            });
            _computeRunner.EnqueueImpulse(new FluidVfxImpulseGpu
            {
                WorldX = _siteCenterX + 2.0f,
                WorldZ = _siteCenterZ - 7.0f,
                RadiusOrArea = 3.4f,
                ForceOrDeltaH = 0.34f,
                DeltaTempK = 390.0f,
                VelX = 3.0f,
                Kind = 0.0f
            });
            // Heavy boot prints walking across dry desert sand (1,100 N sole load over 0.028 m^2 -> 39.3 kPa > dry sand yield!)
            _computeRunner.EnqueueImpulse(new FluidVfxImpulseGpu
            {
                WorldX = _siteCenterX - 6.2f,
                WorldZ = _siteCenterZ - 3.0f,
                RadiusOrArea = HeroBootSoleAreaM2,
                ForceOrDeltaH = 1100.0f,
                VelX = 4.5f,
                VelZ = 0.8f,
                Kind = 1.0f
            });

            // Launch initial PyreBolt and RimeLance across the overlook so spells are live on site entry
            int overlookY = stratigraphy.GetSurfaceElevation(siteWorldX, siteWorldZ) + 2;
            _spellEngine.CastSpell(SpellCastKind.RimeLance, new SVector3(_siteCenterX - 2.0f, overlookY, _siteCenterZ - 1.5f), new SVector3(-0.3f, -0.25f, -0.9f));
            _spellEngine.CastSpell(SpellCastKind.PyreBolt, new SVector3(_siteCenterX + 1.5f, overlookY, _siteCenterZ - 1.5f), new SVector3(0.2f, -0.25f, -0.95f));

            for (int warm = 0; warm < 16; warm++)
            {
                _spellEngine.Step(1.0f / 60.0f, (vx, vy, vz) => voxelWorld.GetVoxel(vx, vy, vz).IsSolid);
                int impCount = _spellEngine.DrainImpulses(_spellImpulseScratch);
                for (int i = 0; i < impCount; i++) _computeRunner.EnqueueImpulse(in _spellImpulseScratch[i]);
                _computeRunner.StepAndReadback(1.0f / 60.0f, _ambientWind.X, _ambientWind.Y, _rainRate);
            }

            stampedNew = true;
        }

        if (!_siteBuilt)
        {
            _siteBuilt = true;
            BuildGpuFieldVisuals();
        }

        return stampedNew;
    }

    private void BuildGpuFieldVisuals()
    {
        int texN = _computeRunner.ActiveGridSize;
        _fieldImg = Image.CreateFromData(texN, texN, false, Image.Format.Rgba8, _computeRunner.FieldRgbaBytes);
        _thermalImg = Image.CreateFromData(texN, texN, false, Image.Format.Rgba8, _computeRunner.ThermalRgbaBytes);
        _fieldTex = ImageTexture.CreateFromImage(_fieldImg);
        _thermalTex = ImageTexture.CreateFromImage(_thermalImg);

        // Build terrain-conforming surface mesh grounded flush on actual voxel top faces
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);

        for (int gz = 0; gz < TemplateGridN - 1; gz++)
        {
            for (int gx = 0; gx < TemplateGridN - 1; gx++)
            {
                GVector3 p00 = GetGridCornerWorld(gx, gz);
                GVector3 p10 = GetGridCornerWorld(gx + 1, gz);
                GVector3 p01 = GetGridCornerWorld(gx, gz + 1);
                GVector3 p11 = GetGridCornerWorld(gx + 1, gz + 1);

                GVector2 uv00 = new((float)gx / (TemplateGridN - 1), (float)gz / (TemplateGridN - 1));
                GVector2 uv10 = new((float)(gx + 1) / (TemplateGridN - 1), (float)gz / (TemplateGridN - 1));
                GVector2 uv01 = new((float)gx / (TemplateGridN - 1), (float)(gz + 1) / (TemplateGridN - 1));
                GVector2 uv11 = new((float)(gx + 1) / (TemplateGridN - 1), (float)(gz + 1) / (TemplateGridN - 1));

                // Strict Godot CW winding upward (+Y normal)
                st.SetNormal(GVector3.Up); st.SetUV(uv00); st.AddVertex(p00);
                st.SetNormal(GVector3.Up); st.SetUV(uv10); st.AddVertex(p10);
                st.SetNormal(GVector3.Up); st.SetUV(uv11); st.AddVertex(p11);

                st.SetNormal(GVector3.Up); st.SetUV(uv00); st.AddVertex(p00);
                st.SetNormal(GVector3.Up); st.SetUV(uv11); st.AddVertex(p11);
                st.SetNormal(GVector3.Up); st.SetUV(uv01); st.AddVertex(p01);
            }
        }

        var shader = GD.Load<Shader>("res://Shaders/unified_fluid_vfx.gdshader");
        _surfaceMat = new ShaderMaterial { Shader = shader };
        _surfaceMat.SetShaderParameter("u_field_tex", _fieldTex);
        _surfaceMat.SetShaderParameter("u_thermal_tex", _thermalTex);

        _surfaceOverlayMesh = new MeshInstance3D
        {
            Name = "UnifiedFluidVfxSurface",
            Mesh = st.Commit(),
            MaterialOverride = _surfaceMat,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
        };
        AddChild(_surfaceOverlayMesh);

        // Static MultiMesh for threshold-emergent VFX puffs (Steam, Sand Dust, Frost Mist)
        var puffMesh = BuildProceduralUnitBoxMesh(new GVector3(0.45f, 0.45f, 0.45f));
        var puffMat = new StandardMaterial3D
        {
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            AlbedoColor = Colors.White,
            Roughness = 0.9f,
            VertexColorUseAsAlbedo = true,
            ShadingMode = BaseMaterial3D.ShadingModeEnum.PerVertex
        };

        _vfxPuffsMultiMesh = new MultiMesh
        {
            TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
            UseColors = true,
            InstanceCount = MaxVfxPuffs,
            Mesh = puffMesh
        };

        _vfxPuffsInstance = new MultiMeshInstance3D
        {
            Name = "EmergentSliderVfxPuffs",
            Multimesh = _vfxPuffsMultiMesh,
            MaterialOverride = puffMat,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
        };
        AddChild(_vfxPuffsInstance);

        // Static MultiMesh for glowing ballistic Spell Projectiles
        var orbMesh = BuildProceduralUnitBoxMesh(new GVector3(0.36f, 0.36f, 0.36f));
        var orbMat = new StandardMaterial3D
        {
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            VertexColorUseAsAlbedo = true,
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha
        };
        _spellOrbsMultiMesh = new MultiMesh
        {
            TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
            UseColors = true,
            InstanceCount = MaxSpellOrbs,
            Mesh = orbMesh
        };
        _spellOrbsInstance = new MultiMeshInstance3D
        {
            Name = "PhysicalSpellOrbs",
            Multimesh = _spellOrbsMultiMesh,
            MaterialOverride = orbMat,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
        };
        AddChild(_spellOrbsInstance);
        EnsureClastMultiMeshInitialized();
    }

    private GVector3 GetGridCornerWorld(int gx, int gz)
    {
        ref readonly var c = ref _templateField.GetCellRef(gx, gz);
        float wx = _templateField.OriginWorldX + gx * TemplateSpacing;
        float wz = _templateField.OriginWorldZ + gz * TemplateSpacing;
        return new GVector3(wx, c.TerrainHeightY + 0.06f, wz);
    }

    public void UpdateFrame(
        float delta,
        GVector3 heroPos,
        GVector3 heroVel,
        bool isHeroGrounded,
        float heroTotalMassKg,
        VoxelWorld? voxelWorld,
        string activeSiteId)
    {
        float clampedDt = Math.Clamp(delta, 0.001f, 0.05f);
        Func<int, int, int, bool>? solidCheck = voxelWorld != null
            ? (vx, vy, vz) => voxelWorld.GetVoxel(vx, vy, vz).IsSolid
            : null;

        if (!_siteStamped || !_siteBuilt)
        {
            // Keep cave-in rockfall clasts & ballistic spell projectiles ticking anywhere in the world even before visiting fluid_vfx
            _elapsed += delta;
            if (_clastEngine.ActiveClastCount > 0)
            {
                _clastEngine.StepActiveClasts(new SVector2(_ambientWind.X, _ambientWind.Y), heroPos.X, heroPos.Z, clampedDt);
                UpdateActiveClastVisuals();
            }
            _spellEngine.Step(clampedDt, solidCheck);
            _spellEngine.DrainImpulses(_spellImpulseScratch);
            UpdateSpellOrbVisuals();
            return;
        }

        if (!_clastAnchoredAtFluidVfx && _cachedFluidSite != null && _cachedStratigraphy != null)
        {
            InitializeFluidVfxClastGrid();
        }
        _elapsed += delta;

        if (activeSiteId != "fluid_vfx")
        {
            // Keep PhysicalSpellEngine projectiles & world cave-in rockfall clasts updating anywhere in MainWorld
            if (_clastEngine.ActiveClastCount > 0)
            {
                _clastEngine.StepActiveClasts(new SVector2(_ambientWind.X, _ambientWind.Y), heroPos.X, heroPos.Z, clampedDt);
                UpdateActiveClastVisuals();
            }
            else if (_activeClastsMultiMesh != null && _activeClastsMultiMesh.VisibleInstanceCount > 0)
            {
                _activeClastsMultiMesh.VisibleInstanceCount = 0;
            }
            _spellEngine.Step(clampedDt, solidCheck);
            _spellEngine.DrainImpulses(_spellImpulseScratch);
            UpdateSpellOrbVisuals();
            return;
        }

        if (!_clastAnchoredAtFluidVfx && _cachedFluidSite != null && _cachedStratigraphy != null)
        {
            InitializeFluidVfxClastGrid();
        }

        // First-Principles Ground Contact Physics (real gait stride + total body & held item weight -> P = F_n / A)
        float horizSpeed = MathF.Sqrt(heroVel.X * heroVel.X + heroVel.Z * heroVel.Z);
        float accelY = (heroVel.Y - _prevHeroVelY) / clampedDt;
        _prevHeroVelY = heroVel.Y;

        if (isHeroGrounded)
        {
            bool justLanded = !_wasGrounded;
            // Landing deceleration produces positive upward accelY = (v_after - v_before) / dt
            float landingDecelBoost = justLanded ? Math.Clamp(accelY * 0.65f, 4.0f, 32.0f) : horizSpeed * 0.85f;
            float normalForceN = heroTotalMassKg * (9.81f + landingDecelBoost);
            if (justLanded || horizSpeed > 0.25f)
            {
                _strideAccum += horizSpeed * clampedDt;
                if (justLanded || _strideAccum >= 0.65f)
                {
                    if (_strideAccum >= 0.65f) _strideAccum -= 0.65f;
                    // Alternating left/right boot sole offset lateral to movement direction
                    float invSp = horizSpeed > 0.01f ? 1.0f / horizSpeed : 1.0f;
                    float sideX = horizSpeed > 0.01f ? -heroVel.Z * invSp : 1.0f;
                    float sideZ = horizSpeed > 0.01f ? heroVel.X * invSp : 0.0f;
                    float sign = _leftFootNext ? -0.14f : 0.14f;
                    _leftFootNext = !_leftFootNext;

                    float footX = heroPos.X + sideX * sign;
                    float footZ = heroPos.Z + sideZ * sign;
                    _computeRunner.EnqueueImpulse(new FluidVfxImpulseGpu
                    {
                        WorldX = footX,
                        WorldZ = footZ,
                        RadiusOrArea = HeroBootSoleAreaM2,
                        ForceOrDeltaH = normalForceN,
                        VelX = heroVel.X,
                        VelZ = heroVel.Z,
                        Kind = 1.0f
                    });
                    _clastEngine.ApplyActorFootstepOrKick(
                        footX,
                        footZ,
                        HeroBootSoleAreaM2,
                        normalForceN,
                        heroVel.X,
                        heroVel.Z,
                        isInsideActiveBubble: true,
                        clampedDt);
                    if (voxelWorld != null)
                    {
                        int vx = (int)MathF.Floor(footX);
                        int vz = (int)MathF.Floor(footZ);
                        int vy = (int)MathF.Floor(heroPos.Y - 0.1f);
                        _pendingVoxelWearUpdates.Enqueue((vx, vy, vz, footX, footZ));
                    }
                }
            }
        }
        _wasGrounded = isHeroGrounded;

        _simAccum += clampedDt;
        const float FixedDt = 1.0f / 60.0f;
        int steps = 0;
        while (_simAccum >= FixedDt && steps < 2)
        {
            _spellEngine.Step(FixedDt, solidCheck);
            int impCount = _spellEngine.DrainImpulses(_spellImpulseScratch);
            for (int i = 0; i < impCount; i++)
            {
                _computeRunner.EnqueueImpulse(in _spellImpulseScratch[i]);
            }

            _computeRunner.StepAndReadback(FixedDt, _ambientWind.X, _ambientWind.Y, _rainRate);
            // Flood flow velocity activates only when actual surface rain runoff/storm surge is present (never dry wind)
            SVector2 floodFlow = _rainRate > 0.01f
                ? new SVector2(_ambientWind.X * 0.40f, (_ambientWind.Y * 0.40f) - 2.4f)
                : SVector2.Zero;
            _clastEngine.StepErosionAndRecovery(_rainRate * 8.0f, floodFlow, heroPos.X, heroPos.Z, FixedDt);
            _clastEngine.StepActiveClasts(new SVector2(_ambientWind.X, _ambientWind.Y), heroPos.X, heroPos.Z, FixedDt);
            _simAccum -= FixedDt;
            steps++;
        }

        if (steps > 0 && _fieldImg != null && _thermalImg != null && _fieldTex != null && _thermalTex != null)
        {
            int texN = _computeRunner.ActiveGridSize;
            CompositeGroundWearIntoFieldBytes(texN);
            _fieldImg.SetData(texN, texN, false, Image.Format.Rgba8, _computeRunner.FieldRgbaBytes);
            _thermalImg.SetData(texN, texN, false, Image.Format.Rgba8, _computeRunner.ThermalRgbaBytes);
            _fieldTex.Update(_fieldImg);
            _thermalTex.Update(_thermalImg);
        }

        _surfaceMat?.SetShaderParameter("u_time", _elapsed);
        UpdateEmergentVfxPuffs(heroPos);
        UpdateSpellOrbVisuals();
        UpdateActiveClastVisuals();
    }

    private void UpdateEmergentVfxPuffs(GVector3 heroPos)
    {
        if (_vfxPuffsMultiMesh == null) return;

        int texN = _computeRunner.ActiveGridSize;
        float spacing = _computeRunner.ActiveCellSpacing;
        int stride = texN >= 256 ? 8 : 2;
        byte[] thermalBytes = _computeRunner.ThermalRgbaBytes;

        int written = 0;
        for (int gz = stride; gz < texN - stride && written < MaxVfxPuffs; gz += stride)
        {
            for (int gx = stride; gx < texN - stride && written < MaxVfxPuffs; gx += stride)
            {
                int b = (gz * texN + gx) * 4;
                if (b + 3 >= thermalBytes.Length) continue;

                float frost = thermalBytes[b + 1] / 255.0f;
                float steam = thermalBytes[b + 2] / 255.0f;
                float dust = thermalBytes[b + 3] / 255.0f;

                bool hasSteam = steam > 0.14f;
                bool hasDust = dust > 0.12f;
                bool hasFrost = frost > 0.22f;
                if (!hasSteam && !hasDust && !hasFrost) continue;

                float wx = _computeRunner.OriginWorldX + (gx + 0.5f) * spacing;
                float wz = _computeRunner.OriginWorldZ + (gz + 0.5f) * spacing;

                float dxHero = wx - heroPos.X;
                float dzHero = wz - heroPos.Z;
                if (dxHero * dxHero + dzHero * dzHero < 3.6f) continue;

                var cell = _computeRunner.SampleSurfaceCell(gx, gz);
                float phase = ((gx * 7 + gz * 13) % 19) * 0.17f;

                float lift = hasSteam
                    ? ((_elapsed * 1.4f + phase) % 1.8f) * 1.35f
                    : (hasDust ? 0.30f + MathF.Sin(_elapsed * 2.2f + phase) * 0.20f : 0.14f);

                float scale = hasSteam
                    ? 0.24f + steam * 0.42f
                    : (hasDust ? 0.20f + dust * 0.38f : 0.16f + frost * 0.24f);

                GColor col = hasSteam
                    ? new GColor(0.92f, 0.96f, 1.0f, Math.Clamp(steam * 0.65f, 0.15f, 0.65f))
                    : (hasDust
                        ? new GColor(0.78f, 0.66f, 0.45f, Math.Clamp(dust * 0.62f, 0.15f, 0.60f))
                        : new GColor(0.68f, 0.92f, 1.0f, Math.Clamp(frost * 0.55f, 0.12f, 0.50f)));

                GVector3 pos = new(wx, cell.TerrainHeightY + 0.22f + lift, wz);
                var xform = new Transform3D(Basis.Identity.Scaled(new GVector3(scale, scale, scale)), pos);

                _vfxPuffsMultiMesh.SetInstanceTransform(written, xform);
                _vfxPuffsMultiMesh.SetInstanceColor(written, col);
                written++;
            }
        }

        var zeroXform = new Transform3D(Basis.Identity.Scaled(GVector3.Zero), GVector3.Zero);
        for (int i = written; i < MaxVfxPuffs; i++)
        {
            _vfxPuffsMultiMesh.SetInstanceTransform(i, zeroXform);
            _vfxPuffsMultiMesh.SetInstanceColor(i, Colors.Transparent);
        }
    }

    private void UpdateSpellOrbVisuals()
    {
        if (_spellOrbsMultiMesh == null) return;
        var orbs = _spellEngine.Projectiles;
        var zeroXform = new Transform3D(Basis.Identity.Scaled(GVector3.Zero), GVector3.Zero);

        for (int i = 0; i < MaxSpellOrbs; i++)
        {
            if (orbs[i].IsActive)
            {
                float s = 0.7f + 0.3f * MathF.Sin(_elapsed * 18.0f + i);
                var pos = new GVector3(orbs[i].Position.X, orbs[i].Position.Y, orbs[i].Position.Z);
                var col = new GColor(orbs[i].ColorRgba.X, orbs[i].ColorRgba.Y, orbs[i].ColorRgba.Z, orbs[i].ColorRgba.W);
                _spellOrbsMultiMesh.SetInstanceTransform(i, new Transform3D(Basis.Identity.Scaled(new GVector3(s, s, s)), pos));
                _spellOrbsMultiMesh.SetInstanceColor(i, col);
            }
            else
            {
                _spellOrbsMultiMesh.SetInstanceTransform(i, zeroXform);
                _spellOrbsMultiMesh.SetInstanceColor(i, Colors.Transparent);
            }
        }
    }

    private void CompositeGroundWearIntoFieldBytes(int texN)
    {
        byte[] fieldBytes = _computeRunner.FieldRgbaBytes;
        float spacing = _computeRunner.ActiveCellSpacing;
        var cells = _clastEngine.Cells;
        int gridN = _clastEngine.GridSize;

        for (int gz = 0; gz < gridN; gz++)
        {
            float wz = _clastEngine.OriginZ + ((gz + 0.5f) * _clastEngine.CellSpacingMeters);
            int fz = (int)MathF.Floor((wz - _computeRunner.OriginWorldZ) / spacing);
            if ((uint)fz >= (uint)texN) continue;

            for (int gx = 0; gx < gridN; gx++)
            {
                ref readonly var cell = ref cells[(gz * gridN) + gx];
                if (cell.MudSlurry01 < 0.08f && cell.CompactionRutDepthM < 0.01f) continue;

                float wx = _clastEngine.OriginX + ((gx + 0.5f) * _clastEngine.CellSpacingMeters);
                int fx = (int)MathF.Floor((wx - _computeRunner.OriginWorldX) / spacing);
                if ((uint)fx >= (uint)texN) continue;

                int b = ((fz * texN) + fx) * 4;
                if (b + 3 >= fieldBytes.Length) continue;

                byte mudByte = (byte)Math.Clamp((int)(cell.MudSlurry01 * 255.0f), 0, 255);
                byte rutByte = (byte)Math.Clamp((int)((cell.CompactionRutDepthM / 0.35f) * 255.0f), 0, 255);
                if (mudByte > fieldBytes[b + 1]) fieldBytes[b + 1] = mudByte;
                if (rutByte > fieldBytes[b + 2]) fieldBytes[b + 2] = rutByte;
            }
        }
    }

    private void UpdateActiveClastVisuals()
    {
        if (_activeClastsMultiMesh == null) return;
        var clasts = _clastEngine.Clasts;
        int visible = 0;
        for (int i = 0; i < clasts.Length; i++)
        {
            if (clasts[i].Active == 0) continue;
            var pos = new GVector3(clasts[i].Position.X, clasts[i].Position.Y, clasts[i].Position.Z);
            float scale = Math.Clamp(clasts[i].RadiusMeters / 0.06f, 0.65f, 1.8f);
            var basis = new Basis(new GVector3(0.3f, 0.9f, 0.2f).Normalized(), clasts[i].SpinAngleRad)
                .Scaled(new GVector3(scale, scale, scale));
            GColor col = clasts[i].MaterialKind switch
            {
                1 => new GColor(0.76f, 0.68f, 0.50f), // Sandstone scree pebble
                2 => new GColor(0.34f, 0.25f, 0.16f), // Wet mud clod
                _ => new GColor(0.54f, 0.56f, 0.60f)  // Granite pebble
            };
            _activeClastsMultiMesh.SetInstanceTransform(visible, new Transform3D(basis, pos));
            _activeClastsMultiMesh.SetInstanceColor(visible, col);
            visible++;
        }
        _activeClastsMultiMesh.VisibleInstanceCount = visible;
    }

    private void InitializeFluidVfxClastGrid()
    {
        if (_cachedFluidSite == null || _cachedStratigraphy == null) return;
        var site = _cachedFluidSite.Value;
        _clastEngine.ClearActiveClasts();
        _clastEngine.ConfigureOrigin(_siteCenterX, _siteCenterZ);
        for (int gz = 0; gz < _clastEngine.GridSize; gz++)
        {
            int wz = (int)MathF.Floor(_clastEngine.OriginZ + ((gz + 0.5f) * _clastEngine.CellSpacingMeters));
            int dz = wz - site.WorldZ;
            for (int gx = 0; gx < _clastEngine.GridSize; gx++)
            {
                int wx = (int)MathF.Floor(_clastEngine.OriginX + ((gx + 0.5f) * _clastEngine.CellSpacingMeters));
                int dx = wx - site.WorldX;
                int baseSurf = _cachedStratigraphy.GetSurfaceElevation(wx, wz);
                int carveDepth = (dx >= -14 && dx <= 14 && dz >= -14 && dz <= 6 && dz <= -3)
                    ? Math.Clamp((-dz) / 5, 1, 2)
                    : 0;
                float turf01 = (dx > 1 && dz > -10) ? 0.94f : 0.08f;
                float moist01 = dz <= -3 ? 0.62f : 0.24f;
                byte surfKind = (dx >= -1 && dx <= 1) ? (byte)2 : (dx < -1 ? (byte)1 : (byte)0);
                ushort settledCount = surfKind == 2 ? (ushort)0 : (ushort)6;
                _clastEngine.InitializeCell(gx, gz, baseSurf + 1.0f - carveDepth, turf01, moist01, settledCount, 0.75f, surfKind);
            }
        }
        _clastGridInitialized = true;
        _clastAnchoredAtFluidVfx = true;
    }

    /// <summary>
    /// Forwards cave-in collapse events directly into the Active-Bubble Sleep-on-Settle rockfall clast solver,
    /// re-anchoring &amp; seeding impact floor elevation cleanly if uninitialized or outside the fluid_vfx sector.
    /// </summary>
    public int EmitCaveInRockfall(in DfCaveInEvent caveIn, GVector3 heroPos)
    {
        EnsureClastMultiMeshInitialized();
        if (!_clastGridInitialized || !_clastEngine.TryWorldToCell(caveIn.X + 0.5f, caveIn.Z + 0.5f, out _, out _))
        {
            _clastEngine.ClearActiveClasts();
            _clastEngine.ConfigureOrigin(heroPos.X, heroPos.Z);
            float floorElev = caveIn.ImpactY;
            for (int gz = 0; gz < _clastEngine.GridSize; gz++)
                for (int gx = 0; gx < _clastEngine.GridSize; gx++)
                    _clastEngine.InitializeCell(gx, gz, floorElev, 0.0f, 0.1f, 0, 1.0f, 1);
            _clastGridInitialized = true;
            _clastAnchoredAtFluidVfx = false;
        }
        return _clastEngine.EmitCaveInRockfallClasts(in caveIn, heroPos.X, heroPos.Z);
    }

    public void EnqueueExternalImpulse(in FluidVfxImpulseGpu impulse) =>
        _computeRunner.EnqueueImpulse(in impulse);

    public string ExecuteVfxCommand(string cmd, GVector3 heroPos, GVector3 aimForward, bool spawnProjectile = true)
    {
        SVector3 castOrigin = new(heroPos.X, heroPos.Y + 1.25f, heroPos.Z);
        SVector3 castDir = aimForward.LengthSquared() > 0.01f
            ? new SVector3(aimForward.X, aimForward.Y, aimForward.Z)
            : new SVector3(0.0f, -0.25f, -1.0f);

        if (cmd.Equals("/vfx_heat", StringComparison.OrdinalIgnoreCase) || cmd.Equals("/cast pyre_bolt", StringComparison.OrdinalIgnoreCase))
        {
            if (spawnProjectile) _spellEngine.CastSpell(SpellCastKind.PyreBolt, castOrigin, castDir);
            return "Cast [Pyre Bolt] (+440K HeatSlider): ignites dry ground & boils nearby moisture into steam!";
        }
        if (cmd.Equals("/vfx_cold", StringComparison.OrdinalIgnoreCase) || cmd.Equals("/cast rime_lance", StringComparison.OrdinalIgnoreCase))
        {
            if (spawnProjectile) _spellEngine.CastSpell(SpellCastKind.RimeLance, castOrigin, castDir);
            return "Cast [Rime Lance] (-115K Cryo + Moisture): crystallizes frost & freezes shallow water!";
        }
        if (cmd.Equals("/vfx_blast", StringComparison.OrdinalIgnoreCase) || cmd.Equals("/cast concussive_orb", StringComparison.OrdinalIgnoreCase))
        {
            if (spawnProjectile) _spellEngine.CastSpell(SpellCastKind.ConcussiveOrb, castOrigin, castDir);
            return "Cast [Concussive Orb] (+320K, 12 m/s blast): carves shock crater & kicks up dust plumes!";
        }
        if (cmd.Equals("/vfx_rain", StringComparison.OrdinalIgnoreCase) || cmd.Equals("/cast cloudburst_call", StringComparison.OrdinalIgnoreCase))
        {
            if (spawnProjectile) _spellEngine.CastSpell(SpellCastKind.CloudburstCall, castOrigin, castDir);
            _rainRate = _rainRate > 0.01f ? 0.0f : 0.075f;
            return $"Cast [Cloudburst Call] + FluidFlux Rain {(_rainRate > 0.0f ? "ON" : "OFF")}: bare dirt washes into muddy silt while grass locks soil!";
        }
        if (cmd.Equals("/vfx_wind", StringComparison.OrdinalIgnoreCase) || cmd.Equals("/cast gale_surge", StringComparison.OrdinalIgnoreCase))
        {
            if (spawnProjectile) _spellEngine.CastSpell(SpellCastKind.GaleSurge, castOrigin, castDir);
            _ambientWind = _ambientWind.Length() > 4.0f ? new GVector2(1.8f, 0.4f) : new GVector2(6.5f, 1.5f);
            return $"Cast [Gale Surge] + Desert Wind ({_ambientWind.X:F1}, {_ambientWind.Y:F1}) m/s: lifts dry dust & etches sand ripples!";
        }

        return string.Empty;
    }

    public override void _ExitTree()
    {
        _computeRunner.Dispose();
        base._ExitTree();
    }
}
