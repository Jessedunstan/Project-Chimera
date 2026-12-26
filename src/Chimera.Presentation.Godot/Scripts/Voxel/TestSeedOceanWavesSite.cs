using System;
using System.Collections.Generic;
using Chimera.Core.Macro.Geology;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Physics.Hydrology;
using Chimera.Core.Voxels;
using Chimera.Presentation.Godot.World;
using Godot;
using GVector3 = Godot.Vector3;

namespace Chimera.Presentation.Godot.Voxel;

/// <summary>
/// TEST SEED 3249654f4f44954 Dual-Tier SpectralOceanField Wave &amp; Buoyancy site (`ocean_waves`).
/// Located at (0, SurfY, -560) with real excavated VoxelWorld basin, oak pier, and buoyant voxel buoys.
/// </summary>
public partial class TestSeedOceanWavesSite : Node3D
{
    private MeshInstance3D? _oceanMesh;
    private ShaderMaterial? _oceanMat;
    private VoxelShipHullEngine? _shipEngine;
    private MeshInstance3D? _shipMesh;
    private StandardMaterial3D? _shipMat;
    private readonly List<(MeshInstance3D Mesh, float LocalX, float LocalZ, float MassKg, float VolumeM3, float PosY, float VelY)> _buoys = new();
    private bool _siteBuilt;
    private float _seaLevelY;
    private float _windSpeedMs = 18.0f;
    private float _windDirX = 0.88f;
    private float _windDirZ = 0.47f;
    private float _waterDepthMeters = 24.0f;
    private float _openFetchMeters = 260.0f;
    private double _elapsedSeconds;

    public string TelemetrySummary { get; private set; } = "SpectralOceanField: Idle";
    public float SeaLevelY => _seaLevelY;

    public bool EnsureSiteBuilt(TestSiteDescriptor site, VoxelWorld world, GeologicalStratigraphyGenerator stratigraphy)
    {
        if (_siteBuilt) return false;
        _siteBuilt = true;

        int cx = site.WorldX;
        int cz = site.WorldZ;
        int surfY = stratigraphy.GetSurfaceElevation(cx, cz);
        _seaLevelY = surfY - 2.0f;

        // Excavate an open ocean basin in real VoxelWorld with basalt/sand seabed and an Oak viewing pier
        for (int dx = -28; dx <= 28; dx++)
        {
            for (int dz = -28; dz <= 28; dz++)
            {
                int wx = cx + dx;
                int wz = cz + dz;
                int distSq = dx * dx + dz * dz;
                if (distSq <= 24 * 24)
                {
                    int bedY = surfY - 8;
                    world.SetVoxel(wx, bedY, wz, Chimera.Core.Voxels.Voxel.CreateSolid(MaterialId.SoilSand));
                    for (int y = bedY + 1; y <= surfY + 6; y++)
                    {
                        world.SetVoxel(wx, y, wz, Chimera.Core.Voxels.Voxel.Air);
                    }
                }
            }
        }

        // South Oak viewing pier extending out over the swells
        for (int dz = 18; dz <= 29; dz++)
        {
            for (int dx = -2; dx <= 2; dx++)
            {
                world.SetVoxel(cx + dx, surfY + 1, cz + dz, Chimera.Core.Voxels.Voxel.CreateSolid(MaterialId.WoodOak));
            }
        }

        BuildOceanVisuals(cx, _seaLevelY, cz);
        return true;
    }

    private void BuildOceanVisuals(float cx, float seaY, float cz)
    {
        var shader = GD.Load<Shader>("res://Shaders/ocean_waves.gdshader");
        _oceanMat = new ShaderMaterial { Shader = shader };
        _oceanMat.SetShaderParameter("u_wind_speed", _windSpeedMs);
        _oceanMat.SetShaderParameter("u_wind_dir", new global::Godot.Vector2(_windDirX, _windDirZ));
        _oceanMat.SetShaderParameter("u_water_depth", _waterDepthMeters);
        _oceanMat.SetShaderParameter("u_open_fetch", _openFetchMeters);

        var plane = new PlaneMesh
        {
            Size = new global::Godot.Vector2(140.0f, 140.0f),
            SubdivideWidth = 128,
            SubdivideDepth = 128
        };

        _oceanMesh = new MeshInstance3D
        {
            Name = "SpectralOceanSurface",
            Mesh = plane,
            MaterialOverride = _oceanMat,
            Position = new GVector3(cx, seaY, cz),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
        };
        AddChild(_oceanMesh);

        // Spawn 5 buoyant micro-voxel oak buoys driven by SpectralOceanField.EvaluateSurface (zero BoxMesh mockups)
        var buoyMat = new StandardMaterial3D
        {
            AlbedoColor = new Color(0.58f, 0.36f, 0.18f),
            Roughness = 0.72f
        };
        var buoyMesh = BuildMicroVoxelBuoyMesh(buoyMat);
        float[] offsets = { -12f, -6f, 0f, 7f, 13f };
        for (int i = 0; i < offsets.Length; i++)
        {
            float lx = offsets[i];
            float lz = -6f + (i % 2) * 8f;
            var m = new MeshInstance3D
            {
                Name = $"OceanBuoy_{i}",
                Mesh = buoyMesh,
                Position = new GVector3(cx + lx, seaY, cz + lz)
            };
            AddChild(m);
            _buoys.Add((m, lx, lz, 420.0f, 0.85f, seaY, 0.0f));
        }

        // Spawn a real destructible voxel oak ship riding the ocean swells
        _shipEngine = new VoxelShipHullEngine(cx, seaY + 0.25f, cz - 6.0f);
        _shipMat = new StandardMaterial3D
        {
            AlbedoColor = new Color(0.50f, 0.31f, 0.16f),
            Roughness = 0.74f
        };
        _shipMesh = new MeshInstance3D
        {
            Name = "DestructibleVoxelShip",
            Position = new GVector3(_shipEngine.PosX, _shipEngine.PosY, _shipEngine.PosZ)
        };
        AddChild(_shipMesh);
        RebuildShipMeshIfDirty();
    }

    private void RebuildShipMeshIfDirty()
    {
        if (_shipEngine == null || _shipMesh == null || _shipMat == null || !_shipEngine.IsDirty) return;
        _shipEngine.ClearDirty();

        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);
        st.SetMaterial(_shipMat);

        float cs = VoxelShipHullEngine.CellSizeMeters;
        float ox = -VoxelShipHullEngine.SizeX * cs * 0.5f;
        float oy = -0.8f;
        float oz = -VoxelShipHullEngine.SizeZ * cs * 0.5f;

        for (int y = 0; y < VoxelShipHullEngine.SizeY; y++)
        {
            for (int z = 0; z < VoxelShipHullEngine.SizeZ; z++)
            {
                for (int x = 0; x < VoxelShipHullEngine.SizeX; x++)
                {
                    if (_shipEngine.GetCell(x, y, z) == MaterialId.None) continue;
                    float x0 = ox + x * cs;
                    float y0 = oy + y * cs;
                    float z0 = oz + z * cs;
                    AddCwCube(st, x0, y0, z0, x0 + cs, y0 + cs, z0 + cs);
                }
            }
        }
        _shipMesh.Mesh = st.Commit();
    }

    private static ArrayMesh BuildMicroVoxelBuoyMesh(Material mat)
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);
        st.SetMaterial(mat);
        // 2x2x1 discrete 0.5m timber raft logs with strict Godot CW outward winding
        for (int ix = 0; ix < 2; ix++)
        {
            for (int iz = 0; iz < 2; iz++)
            {
                float x0 = -0.5f + ix * 0.5f;
                float x1 = x0 + 0.46f;
                float z0 = -0.5f + iz * 0.5f;
                float z1 = z0 + 0.46f;
                float y0 = -0.25f;
                float y1 = 0.25f;
                AddCwCube(st, x0, y0, z0, x1, y1, z1);
            }
        }
        return st.Commit();
    }

    private static void AddCwCube(SurfaceTool st, float x0, float y0, float z0, float x1, float y1, float z1)
    {
        void Quad(GVector3 a, GVector3 b, GVector3 c, GVector3 d, GVector3 n)
        {
            st.SetNormal(n);
            st.AddVertex(a); st.AddVertex(b); st.AddVertex(c);
            st.AddVertex(a); st.AddVertex(c); st.AddVertex(d);
        }
        // Top (+Y), Bottom (-Y), Front (+Z), Back (-Z), Right (+X), Left (-X) — CW outward
        Quad(new GVector3(x0, y1, z0), new GVector3(x1, y1, z0), new GVector3(x1, y1, z1), new GVector3(x0, y1, z1), GVector3.Up);
        Quad(new GVector3(x0, y0, z1), new GVector3(x1, y0, z1), new GVector3(x1, y0, z0), new GVector3(x0, y0, z0), GVector3.Down);
        Quad(new GVector3(x0, y1, z1), new GVector3(x1, y1, z1), new GVector3(x1, y0, z1), new GVector3(x0, y0, z1), GVector3.Back);
        Quad(new GVector3(x1, y1, z0), new GVector3(x0, y1, z0), new GVector3(x0, y0, z0), new GVector3(x1, y0, z0), GVector3.Forward);
        Quad(new GVector3(x1, y1, z1), new GVector3(x1, y1, z0), new GVector3(x1, y0, z0), new GVector3(x1, y0, z1), GVector3.Right);
        Quad(new GVector3(x0, y1, z0), new GVector3(x0, y1, z1), new GVector3(x0, y0, z1), new GVector3(x0, y0, z0), GVector3.Left);
    }

    public void UpdateFrame(float delta, TestSiteDescriptor site)
    {
        if (!_siteBuilt) return;
        _elapsedSeconds += delta;

        if (_oceanMat != null)
        {
            _oceanMat.SetShaderParameter("u_time", (float)_elapsedSeconds);
            _oceanMat.SetShaderParameter("u_wind_speed", _windSpeedMs);
            _oceanMat.SetShaderParameter("u_wind_dir", new global::Godot.Vector2(_windDirX, _windDirZ));
            _oceanMat.SetShaderParameter("u_water_depth", _waterDepthMeters);
            _oceanMat.SetShaderParameter("u_open_fetch", _openFetchMeters);
        }

        float dt = Math.Clamp(delta, 0.001f, 0.033f);
        float maxCrest = 0.0f;
        float maxFoam = 0.0f;

        for (int i = 0; i < _buoys.Count; i++)
        {
            var b = _buoys[i];
            float wx = site.WorldX + b.LocalX;
            float wz = site.WorldZ + b.LocalZ;
            var sample = SpectralOceanField.EvaluateSurface(
                wx, wz, _elapsedSeconds, _windSpeedMs, _windDirX, _windDirZ, _waterDepthMeters, _openFetchMeters);

            float surfaceY = _seaLevelY + sample.HeightOffsetMeters;
            float submergence = Math.Clamp((surfaceY - b.PosY + 0.45f) / 0.9f, 0.0f, 1.0f);
            float accelY = SpectralOceanField.ComputeVerticalBuoyancyAcceleration(
                b.VolumeM3 * submergence, b.MassKg, sample.OrbitalVelY, b.VelY);

            b.VelY += accelY * dt;
            b.PosY += b.VelY * dt;

            b.Mesh.Position = new GVector3(wx + sample.DisplacementX * 0.5f, b.PosY, wz + sample.DisplacementZ * 0.5f);
            var up = new GVector3(sample.NormalX, sample.NormalY, sample.NormalZ).Normalized();
            var right = up.Cross(GVector3.Forward).Normalized();
            var fwd = right.Cross(up).Normalized();
            b.Mesh.Basis = new Basis(right, up, fwd);

            _buoys[i] = b;
            maxCrest = MathF.Max(maxCrest, sample.HeightOffsetMeters);
            maxFoam = MathF.Max(maxFoam, sample.JacobianFoam);
        }

        if (_shipEngine != null && _shipMesh != null)
        {
            RebuildShipMeshIfDirty();
            _shipEngine.Step(dt, _seaLevelY, _elapsedSeconds, _windSpeedMs, _windDirX, _windDirZ, _waterDepthMeters, _openFetchMeters);
            _shipMesh.Position = new GVector3(_shipEngine.PosX, _shipEngine.PosY, _shipEngine.PosZ);
            _shipMesh.Rotation = new GVector3(_shipEngine.PitchRad, 0.0f, _shipEngine.RollRad);
        }

        float crushKPa = SpectralOceanField.ComputeHydrostaticPressurePascals(_waterDepthMeters) / 1000.0f;
        string shipStatus = _shipEngine != null ? $" | Ship={(_shipEngine.IsSinking ? "SINKING" : "AFLOAT")}({(_shipEngine.FloodWaterKg / 1000f):F1}t)" : "";
        TelemetrySummary = $"OceanWaves | Wind={_windSpeedMs:F1}m/s | Crest=+{maxCrest:F2}m | Foam={maxFoam:F2} | AbyssP={crushKPa:F0}kPa{shipStatus}";
    }

    public string ExecuteCommand(string cmd)
    {
        if (cmd.StartsWith("/ocean_storm", StringComparison.OrdinalIgnoreCase))
        {
            var parts = cmd.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            float intensity = 0.85f;
            if (parts.Length > 1 && float.TryParse(parts[1], out float parsed))
            {
                intensity = Math.Clamp(parsed, 0.0f, 1.0f);
            }
            _windSpeedMs = 2.0f + intensity * 28.0f;
            return $"Ocean storm intensity set to {intensity:F2} (Wind={_windSpeedMs:F1} m/s).";
        }
        if (cmd.Equals("/ocean_calm", StringComparison.OrdinalIgnoreCase))
        {
            _windSpeedMs = 3.0f;
            return "Ocean calmed to 3.0 m/s breeze.";
        }
        if (cmd.Equals("/ship_breach", StringComparison.OrdinalIgnoreCase) && _shipEngine != null)
        {
            int hit = _shipEngine.ApplyCannonBreach(VoxelShipHullEngine.SizeX - 1, 1, 6, 1);
            return $"Cannonball breached {hit} hull voxels! Flooded waterline cells={_shipEngine.BreachedWaterlineCount}.";
        }
        if (cmd.Equals("/ship_repair", StringComparison.OrdinalIgnoreCase) && _shipEngine != null)
        {
            _shipEngine.BuildDefaultOakHull();
            return "Oak voxel ship hull repaired and bailed dry.";
        }
        return string.Empty;
    }
}
