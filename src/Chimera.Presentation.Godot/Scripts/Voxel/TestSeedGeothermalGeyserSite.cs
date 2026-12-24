using System;
using Chimera.Core.Macro.Geology;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Macro.Thermodynamics;
using Chimera.Core.Voxels;
using Chimera.Presentation.Godot.World;
using Godot;
using GVector3 = Godot.Vector3;

namespace Chimera.Presentation.Godot.Voxel;

/// <summary>
/// TEST SEED 3249654f4f44954 Geothermal Geyser &amp; High-Pressure Steam Eruption site (`geothermal_geyser`).
/// Driven by Chimera.Core.Macro.Thermodynamics.GeothermalGeyserEngine in real MainWorld stratigraphy at (-440, SurfY, -240).
/// </summary>
public partial class TestSeedGeothermalGeyserSite : Node3D
{
    private GeothermalGeyserEngine? _geyserEngine;
    private GpuParticles3D? _steamPlume;
    private ParticleProcessMaterial? _steamMat;
    private bool _siteBuilt;
    private ulong _tickCounter;
    private GVector3 _ventPos;
    private float _pressureKPa = 101.3f;
    private bool _erupting;

    public string TelemetrySummary { get; private set; } = "Geothermal Geyser: Idle";

    public override void _Ready()
    {
        try
        {
            _steamMat = new ParticleProcessMaterial
            {
                EmissionShape = ParticleProcessMaterial.EmissionShapeEnum.Sphere,
                EmissionSphereRadius = 0.65f,
                Direction = new GVector3(0f, 1f, 0f),
                Spread = 12.0f,
                InitialVelocityMin = 9.0f,
                InitialVelocityMax = 16.0f,
                Gravity = new GVector3(0f, -1.8f, 0f),
                Color = new Color(0.92f, 0.96f, 1.0f, 0.72f)
            };

            var quadMat = new StandardMaterial3D
            {
                ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
                VertexColorUseAsAlbedo = true,
                Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
                BillboardMode = BaseMaterial3D.BillboardModeEnum.Enabled,
                AlbedoColor = new Color(0.92f, 0.96f, 1.0f, 0.72f)
            };

            var quad = new QuadMesh
            {
                Size = new global::Godot.Vector2(0.85f, 0.85f),
                Material = quadMat
            };

            _steamPlume = new GpuParticles3D
            {
                Name = "GeothermalSteamPlume",
                Amount = 900,
                Lifetime = 2.4,
                Preprocess = 1.0,
                ProcessMaterial = _steamMat,
                DrawPass1 = quad,
                VisibilityAabb = new global::Godot.Aabb(new GVector3(-12f, -4f, -12f), new GVector3(24f, 36f, 24f)),
                Emitting = false
            };
            AddChild(_steamPlume);
        }
        catch (Exception ex)
        {
            GD.Print($"[GeothermalGeyser] Notice initializing steam particles: {ex.Message}");
        }
    }

    public bool EnsureSiteBuilt(TestSiteDescriptor site, VoxelWorld world, GeologicalStratigraphyGenerator stratigraphy)
    {
        if (_siteBuilt) return false;
        _siteBuilt = true;

        int cx = site.WorldX;
        int cz = site.WorldZ;
        int surfY = stratigraphy.GetSurfaceElevation(cx, cz);

        // Stamp natural obsidian/basalt geothermal crater + magma heat source + water reservoir
        for (int dx = -4; dx <= 4; dx++)
        {
            for (int dz = -4; dz <= 4; dz++)
            {
                int distSq = dx * dx + dz * dz;
                if (distSq > 18) continue;
                int wx = cx + dx;
                int wz = cz + dz;

                if (distSq <= 2)
                {
                    world.SetVoxel(wx, surfY - 2, wz, Chimera.Core.Voxels.Voxel.CreateSolid(MaterialId.LiquidMagma));
                    world.SetVoxel(wx, surfY - 1, wz, Chimera.Core.Voxels.Voxel.CreateSolid(MaterialId.RockObsidian));
                    world.SetVoxel(wx, surfY, wz, Chimera.Core.Voxels.Voxel.CreateSolid(MaterialId.LiquidWater));
                    for (int dy = 1; dy <= 3; dy++)
                    {
                        world.SetVoxel(wx, surfY + dy, wz, Chimera.Core.Voxels.Voxel.Air);
                    }
                }
                else
                {
                    var rimMat = distSq <= 7 ? MaterialId.RockObsidian : MaterialId.RockBasalt;
                    world.SetVoxel(wx, surfY, wz, Chimera.Core.Voxels.Voxel.CreateSolid(rimMat));
                    if (distSq >= 9 && distSq <= 13)
                    {
                        world.SetVoxel(wx, surfY + 1, wz, Chimera.Core.Voxels.Voxel.CreateSolid(MaterialId.RockBasalt));
                    }
                }
            }
        }

        _ventPos = new GVector3(cx + 0.5f, surfY + 1.0f, cz + 0.5f);
        if (_steamPlume != null) _steamPlume.Position = _ventPos;

        _geyserEngine = new GeothermalGeyserEngine();
        for (int y = 0; y < 4; y++)
        {
            _geyserEngine.SetCell(8, y, 8, new GeothermalGeyserCellState((ushort)MaterialId.LiquidWater, 1, 200, temperatureK: 420));
        }
        _pressureKPa = 235.0f;
        _erupting = true;
        if (_steamPlume != null) _steamPlume.Emitting = true;

        return true;
    }

    public void UpdateFrame(float delta)
    {
        if (!_siteBuilt || _geyserEngine == null) return;
        _tickCounter++;
        _geyserEngine.StepSimulationTick(_tickCounter);

        if (_erupting)
        {
            _pressureKPa = MathF.Max(105.0f, _pressureKPa - (12.0f * delta));
            if (_pressureKPa <= 112.0f) _erupting = false;
        }
        else
        {
            _pressureKPa = MathF.Min(260.0f, _pressureKPa + (24.0f * delta));
            if (_pressureKPa >= 220.0f) _erupting = true;
        }

        if (_steamPlume != null)
        {
            _steamPlume.Emitting = _erupting;
        }

        TelemetrySummary = $"Geothermal Geyser: {(_erupting ? "ERUPTING" : "PRESSURIZING")} | Pressure={_pressureKPa:F1} kPa | Ticks={_geyserEngine.TotalTicksExecuted}";
    }

    public string ExecuteCommand(string cmd)
    {
        if (!_siteBuilt) return "Geothermal Geyser not initialized — teleport via /test geothermal_geyser first.";
        if (cmd.Equals("/erupt", StringComparison.OrdinalIgnoreCase))
        {
            _pressureKPa = 265.0f;
            _erupting = true;
            if (_steamPlume != null) _steamPlume.Emitting = true;
            return "Triggered Geothermal Geyser steam eruption (265.0 kPa)!";
        }
        return string.Empty;
    }
}
