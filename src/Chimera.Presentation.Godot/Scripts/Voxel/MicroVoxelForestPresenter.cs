using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using Chimera.Core.Macro.Flora;
using Chimera.Core.Macro.Geology;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Simulation;
using Chimera.Core.Voxels;
using Godot;
using GColor = Godot.Color;
using GQuaternion = Godot.Quaternion;
using GVector2 = Godot.Vector2;
using GVector3 = Godot.Vector3;
using SVector2 = System.Numerics.Vector2;
using SVector3 = System.Numerics.Vector3;

namespace Chimera.Presentation.Godot.Voxel;

/// <summary>
/// Renders and simulates natural biome &amp; soil-fertility micro-voxel forests
/// (<see cref="NaturalForestPlacementEngine"/> + <see cref="ProceduralTreeGenomeEngine"/>)
/// using GPU wind-deflection vertex animation (<c>nature_microvoxel_tree.gdshader</c>)
/// and inverse wind-deflection [LMB] axe carving. Zero BoxMesh mockups (CW ArrayMesh).
/// </summary>
public partial class MicroVoxelForestPresenter : Node3D
{
    private const int MaxSubVoxelInstancesPerTree = 16384;
    private const int MaxSplinterParticles = 256;
    private const int MaxChunkPopulatesPerFrame = 2;
    private const float ShelterExclusionRadiusSq = 12.0f * 12.0f;

    private sealed class TreeInstanceState
    {
        public (int Cx, int Cz) ChunkKey;
        public TreeGenomeParams Genome;
        public GVector3 RootWorldPos;
        public readonly TreeMicroVoxelNode[] Nodes = new TreeMicroVoxelNode[ProceduralTreeGenomeEngine.MaxNodesPerTree];
        public int NodeCount;
        public MultiMeshInstance3D MeshNode = null!;
        public MultiMesh MultiMesh = null!;
        public ShaderMaterial ShaderMat = null!;
        public bool Felled;
        public float FallAngleRad;
        public float FallAngularVel;
        public GVector3 FallAxis = new(0.0f, 0.0f, 1.0f);
    }

    private struct SplinterParticle
    {
        public GVector3 Pos;
        public GVector3 Vel;
        public GColor Color;
        public float Life;
        public float Scale;
    }

    private readonly Dictionary<(int Cx, int Cz), List<TreeInstanceState>> _chunkTrees = new();
    private readonly List<TreeInstanceState> _activeTrees = new();
    private readonly Stack<TreeInstanceState> _treePool = new();
    private readonly HashSet<(int Cx, int Cz)> _queuedPopulateSet = new();
    private readonly ConcurrentQueue<(int Cx, int Cz)> _pendingPopulate = new();
    private readonly ConcurrentQueue<(int Cx, int Cz)> _pendingUnload = new();

    private readonly SplinterParticle[] _splinters = new SplinterParticle[MaxSplinterParticles];
    private int _splinterCursor;
    private MultiMesh? _splinterMultiMesh;
    private MultiMeshInstance3D? _splinterInstance;

    private Shader? _treeShader;
    private ArrayMesh? _microCubeMesh;
    private ArrayMesh? _splinterMesh;

    private GeologicalStratigraphyGenerator? _stratigraphy;
    private VoxelWorld? _voxelWorld;
    private SVector3 _shelterCenter;
    private Func<int, int, bool>? _isNearStore;

    private float _elapsed;
    private GVector2 _windVel = new(4.2f, 1.4f);

    public int ActiveTreeCount => _activeTrees.Count;

    public void Initialize(
        GeologicalStratigraphyGenerator stratigraphy,
        VoxelWorld voxelWorld,
        SVector3 shelterCenter,
        Func<int, int, bool>? isNearStore = null)
    {
        _stratigraphy = stratigraphy;
        _voxelWorld = voxelWorld;
        _shelterCenter = shelterCenter;
        _isNearStore = isNearStore;
        EnsureSharedResources();
    }

    public void QueueChunkPopulate(int chunkX, int chunkZ)
    {
        _pendingPopulate.Enqueue((chunkX, chunkZ));
    }

    public void QueueChunkUnload(int chunkX, int chunkZ)
    {
        _pendingUnload.Enqueue((chunkX, chunkZ));
    }

    public void SetWindVelocity(GVector2 windVelMs)
    {
        _windVel = windVelMs;
    }

    private void EnsureSharedResources()
    {
        if (_treeShader == null)
        {
            _treeShader = ResourceLoader.Load<Shader>("res://Shaders/nature_microvoxel_tree.gdshader");
        }

        if (_microCubeMesh == null)
        {
            _microCubeMesh = BuildCwCubeMesh(new GVector3(0.125f, 0.125f, 0.125f));
        }

        if (_splinterMesh == null)
        {
            _splinterMesh = BuildCwCubeMesh(new GVector3(0.11f, 0.24f, 0.11f));
        }

        if (_splinterMultiMesh == null)
        {
            _splinterMultiMesh = new MultiMesh
            {
                TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
                UseColors = true,
                Mesh = _splinterMesh,
                InstanceCount = MaxSplinterParticles,
                VisibleInstanceCount = 0
            };
            var splinterMat = new StandardMaterial3D
            {
                VertexColorUseAsAlbedo = true,
                Roughness = 0.72f,
                CullMode = BaseMaterial3D.CullModeEnum.Back
            };
            _splinterInstance = new MultiMeshInstance3D
            {
                Name = "MicroVoxelForestSplinters",
                Multimesh = _splinterMultiMesh,
                MaterialOverride = splinterMat,
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
            };
            AddChild(_splinterInstance);
        }
    }

    private TreeInstanceState RentTreeInstance()
    {
        if (_treePool.Count > 0)
        {
            var pooled = _treePool.Pop();
            pooled.Felled = false;
            pooled.FallAngleRad = 0.0f;
            pooled.FallAngularVel = 0.0f;
            pooled.MeshNode.Rotation = GVector3.Zero;
            pooled.MeshNode.Visible = true;
            return pooled;
        }

        var mat = new ShaderMaterial { Shader = _treeShader };
        mat.SetShaderParameter("u_wind_vel", _windVel);

        var mm = new MultiMesh
        {
            TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
            UseColors = true,
            UseCustomData = true,
            Mesh = _microCubeMesh,
            InstanceCount = MaxSubVoxelInstancesPerTree,
            VisibleInstanceCount = 0
        };

        var mmi = new MultiMeshInstance3D
        {
            Name = $"MicroVoxelForestTree_{_activeTrees.Count}",
            Multimesh = mm,
            MaterialOverride = mat,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.On
        };
        AddChild(mmi);

        return new TreeInstanceState
        {
            MeshNode = mmi,
            MultiMesh = mm,
            ShaderMat = mat
        };
    }

    private void ReturnTreeInstance(TreeInstanceState tree)
    {
        tree.MultiMesh.VisibleInstanceCount = 0;
        tree.MeshNode.Visible = false;
        _treePool.Push(tree);
    }

    public void UpdateFrame(float dt, float sliceY)
    {
        if (_stratigraphy == null || _voxelWorld == null) return;
        EnsureSharedResources();

        // 1. Drain chunk unloads
        while (_pendingUnload.TryDequeue(out var unloadCoord))
        {
            if (_chunkTrees.Remove(unloadCoord, out var list))
            {
                for (int i = 0; i < list.Count; i++)
                {
                    _activeTrees.Remove(list[i]);
                    ReturnTreeInstance(list[i]);
                }
            }
            _queuedPopulateSet.Remove(unloadCoord);
        }

        // 2. Bounded per-frame chunk population so 60Hz budget stays < 16.66ms
        int populated = 0;
        while (populated < MaxChunkPopulatesPerFrame && _pendingPopulate.TryDequeue(out var loadCoord))
        {
            if (_chunkTrees.ContainsKey(loadCoord) || !_queuedPopulateSet.Add(loadCoord))
                continue;
            PopulateChunkTrees(loadCoord.Cx, loadCoord.Cz);
            populated++;
        }

        // 3. Animate wind uniform, Z-slice isolation, and falling trunks
        float safeDt = Math.Clamp(dt, 0.0f, 0.05f);
        _elapsed += safeDt;

        for (int i = 0; i < _activeTrees.Count; i++)
        {
            var tree = _activeTrees[i];
            bool visibleBySlice = tree.RootWorldPos.Y <= sliceY + 1.0f;
            if (tree.MeshNode.Visible != visibleBySlice)
                tree.MeshNode.Visible = visibleBySlice;
            if (!visibleBySlice) continue;

            tree.ShaderMat.SetShaderParameter("u_wind_time", _elapsed);
            if (!tree.Felled)
            {
                tree.ShaderMat.SetShaderParameter("u_wind_vel", _windVel);
            }
            else if (tree.FallAngleRad < 1.48f)
            {
                tree.FallAngularVel += 2.6f * safeDt;
                tree.FallAngleRad = Math.Min(1.48f, tree.FallAngleRad + tree.FallAngularVel * safeDt);
                tree.MeshNode.Quaternion = new GQuaternion(tree.FallAxis, tree.FallAngleRad);
            }
        }

        // 4. Step wood splinter particles
        if (_splinterMultiMesh != null)
        {
            int visible = 0;
            for (int i = 0; i < MaxSplinterParticles; i++)
            {
                ref var p = ref _splinters[i];
                if (p.Life <= 0.0f) continue;

                p.Life -= safeDt;
                if (p.Life <= 0.0f) continue;

                p.Vel.Y -= 9.81f * safeDt;
                p.Pos += p.Vel * safeDt;

                var basis = new Basis(new GVector3(0.4f, 0.8f, 0.4f).Normalized(), _elapsed * 6.0f + i)
                    .Scaled(new GVector3(p.Scale, p.Scale, p.Scale));
                _splinterMultiMesh.SetInstanceTransform(visible, new Transform3D(basis, p.Pos));
                _splinterMultiMesh.SetInstanceColor(visible, p.Color);
                visible++;
            }
            _splinterMultiMesh.VisibleInstanceCount = visible;
        }
    }

    private void PopulateChunkTrees(int chunkX, int chunkZ)
    {
        if (_stratigraphy == null || _voxelWorld == null) return;

        Span<NaturalTreePlacement> placements = stackalloc NaturalTreePlacement[NaturalForestPlacementEngine.MaxTreesPerChunk];
        int count = NaturalForestPlacementEngine.GenerateChunkPlacements(_stratigraphy, chunkX, chunkZ, placements);
        if (count == 0) return;

        List<TreeInstanceState>? list = null;
        for (int i = 0; i < count; i++)
        {
            ref readonly var p = ref placements[i];

            float dxShelter = p.WorldX - _shelterCenter.X;
            float dzShelter = p.WorldZ - _shelterCenter.Z;
            if ((dxShelter * dxShelter) + (dzShelter * dzShelter) < ShelterExclusionRadiusSq)
                continue;

            int ix = (int)MathF.Floor(p.WorldX);
            int iz = (int)MathF.Floor(p.WorldZ);
            if (_isNearStore != null && _isNearStore(ix, iz))
                continue;

            int surfY = (int)MathF.Floor(p.ContinuousSurfaceY);
            var ground = _voxelWorld.GetVoxel(ix, surfY, iz);
            var above = _voxelWorld.GetVoxel(ix, surfY + 1, iz);
            if (ground.IsFluid || !above.IsAir)
                continue;

            var tree = RentTreeInstance();
            tree.ChunkKey = (chunkX, chunkZ);
            tree.Genome = p.Genome;
            tree.RootWorldPos = new GVector3(p.WorldX, p.RootSeatY, p.WorldZ);
            tree.NodeCount = ProceduralTreeGenomeEngine.RasterizeTreeToMicroBricks(in tree.Genome, tree.Nodes);
            tree.MeshNode.Position = tree.RootWorldPos;
            tree.MeshNode.Rotation = GVector3.Zero;
            tree.ShaderMat.SetShaderParameter("u_wind_vel", _windVel);
            RebuildTreeMultiMesh(tree);

            list ??= new List<TreeInstanceState>(count);
            list.Add(tree);
            _activeTrees.Add(tree);
        }

        if (list != null)
        {
            _chunkTrees[(chunkX, chunkZ)] = list;
        }
    }

    private static void RebuildTreeMultiMesh(TreeInstanceState tree)
    {
        int idx = 0;

        for (int n = 0; n < tree.NodeCount && idx < MaxSubVoxelInstancesPerTree; n++)
        {
            ref readonly var node = ref tree.Nodes[n];
            if (node.Brick.IsEmpty) continue;

            for (int sy = 0; sy < 8 && idx < MaxSubVoxelInstancesPerTree; sy++)
            {
                float ly = node.CellY + ((sy + 0.5f) * MicroVoxelBrick8x8x8.SubVoxelSizeMeters);
                for (int sz = 0; sz < 8 && idx < MaxSubVoxelInstancesPerTree; sz++)
                {
                    for (int sx = 0; sx < 8 && idx < MaxSubVoxelInstancesPerTree; sx++)
                    {
                        if (!node.Brick.GetSubVoxel(sx, sy, sz))
                            continue;

                        // Intra-brick 6-neighbor surface culling keeps shell & carved kerf faces exposed
                        if (sx >= 1 && sx <= 6 && sy >= 1 && sy <= 6 && sz >= 1 && sz <= 6 &&
                            node.Brick.GetSubVoxel(sx - 1, sy, sz) && node.Brick.GetSubVoxel(sx + 1, sy, sz) &&
                            node.Brick.GetSubVoxel(sx, sy - 1, sz) && node.Brick.GetSubVoxel(sx, sy + 1, sz) &&
                            node.Brick.GetSubVoxel(sx, sy, sz - 1) && node.Brick.GetSubVoxel(sx, sy, sz + 1))
                        {
                            continue;
                        }

                        float lx = (node.CellX - 0.5f) + ((sx + 0.5f) * MicroVoxelBrick8x8x8.SubVoxelSizeMeters);
                        float lz = (node.CellZ - 0.5f) + ((sz + 0.5f) * MicroVoxelBrick8x8x8.SubVoxelSizeMeters);

                        var xform = new Transform3D(Basis.Identity, new GVector3(lx, ly, lz));
                        tree.MultiMesh.SetInstanceTransform(idx, xform);

                        float noise = ((sx * 17 + sy * 31 + sz * 13) & 7) / 7.0f;
                        GColor col;
                        if (node.IsFoliage == 1)
                        {
                            col = tree.Genome.SpeciesId switch
                            {
                                0 => new GColor(0.18f + noise * 0.10f, 0.48f + noise * 0.16f, 0.16f + noise * 0.06f), // Broadleaf Oak
                                1 => new GColor(0.11f + noise * 0.06f, 0.34f + noise * 0.12f, 0.21f + noise * 0.08f), // Boreal Conifer
                                _ => new GColor(0.38f + noise * 0.10f, 0.42f + noise * 0.09f, 0.20f + noise * 0.06f)  // Wind-Pruned Krummholz
                            };
                        }
                        else
                        {
                            col = tree.Genome.SpeciesId switch
                            {
                                0 => new GColor(0.34f + noise * 0.08f, 0.22f + noise * 0.06f, 0.13f + noise * 0.04f), // Oak Bark
                                1 => new GColor(0.28f + noise * 0.07f, 0.17f + noise * 0.04f, 0.12f + noise * 0.03f), // Pine Bark
                                _ => new GColor(0.44f + noise * 0.08f, 0.37f + noise * 0.07f, 0.29f + noise * 0.05f)  // Krummholz Bark
                            };
                        }

                        tree.MultiMesh.SetInstanceColor(idx, col);
                        tree.MultiMesh.SetInstanceCustomData(idx, new GColor(
                            ly,
                            tree.Genome.TrunkHeightMeters,
                            tree.Genome.WoodStiffnessGpa,
                            node.IsFoliage));
                        idx++;
                    }
                }
            }
        }

        tree.MultiMesh.VisibleInstanceCount = idx;
    }

    /// <summary>
    /// Live [LMB] Active-Ragdoll physical axe swing entrypoint.
    /// Casts the Hero's aim ray against standing trees' wind-deflected trunks and carves real 12.5 cm micro-voxels
    /// at the exact 3D contact point via inverse wind deflection, returning wood hardness for Newton's 3rd Law recoil.
    /// </summary>
    public bool TryApplyPhysicalAxeSwing(
        GVector3 rayOrigin,
        GVector3 rayDir,
        float maxReachMeters,
        float actualTipVelocityMs,
        float qualityFactor,
        out string feedback,
        out float struckHardness01)
    {
        feedback = string.Empty;
        struckHardness01 = 0.45f;
        if (_activeTrees.Count == 0) return false;

        GVector3 dirNorm = rayDir.LengthSquared() > 1e-5f ? rayDir.Normalized() : GVector3.Forward;
        SVector2 sWind = new(_windVel.X, _windVel.Y);

        int bestTree = -1;
        float bestT = maxReachMeters;
        GVector3 bestHitWorld = GVector3.Zero;

        for (int i = 0; i < _activeTrees.Count; i++)
        {
            var tree = _activeTrees[i];
            if (tree.Felled || !tree.MeshNode.Visible) continue;

            // Coarse distance cull before trunk vertical sampling
            GVector3 toRoot = tree.RootWorldPos - rayOrigin;
            float maxBound = maxReachMeters + tree.Genome.TrunkHeightMeters + 2.0f;
            if (toRoot.LengthSquared() > maxBound * maxBound) continue;

            float maxH = MathF.Min(5.2f, tree.Genome.TrunkHeightMeters);
            for (float h = 0.35f; h <= maxH; h += 0.35f)
            {
                SVector3 sway = ProceduralTreeGenomeEngine.EvaluateWindDeflection(h, tree.Genome.TrunkHeightMeters, tree.Genome.WoodStiffnessGpa, sWind);
                GVector3 trunkCenter = tree.RootWorldPos + new GVector3(sway.X, h + sway.Y, sway.Z);
                GVector3 toCenter = trunkCenter - rayOrigin;
                float proj = toCenter.Dot(dirNorm);
                if (proj < 0.25f || proj > bestT) continue;

                GVector3 closestOnRay = rayOrigin + (dirNorm * proj);
                float perpDist = (closestOnRay - trunkCenter).Length();
                float hitRadius = tree.Genome.TrunkRadiusMeters + 0.32f;
                if (perpDist <= hitRadius)
                {
                    bestT = proj;
                    bestTree = i;
                    bestHitWorld = closestOnRay;
                }
            }
        }

        if (bestTree < 0) return false;

        var hitTree = _activeTrees[bestTree];
        SVector3 rootS = new(hitTree.RootWorldPos.X, hitTree.RootWorldPos.Y, hitTree.RootWorldPos.Z);
        SVector3 strikeS = new(bestHitWorld.X, bestHitWorld.Y, bestHitWorld.Z);
        float strikeRadius = Math.Clamp(0.32f + (actualTipVelocityMs * 0.012f * Math.Clamp(qualityFactor, 0.5f, 1.8f)), 0.30f, 0.58f);

        TreeChopResult res = ProceduralTreeGenomeEngine.ApplyAxeStrike(
            strikeS,
            rootS,
            sWind,
            strikeRadius,
            in hitTree.Genome,
            hitTree.Nodes,
            hitTree.NodeCount,
            out _);

        if (res.CarvedMicroVoxels > 0)
        {
            RebuildTreeMultiMesh(hitTree);
            SpawnWoodSplinters(bestHitWorld, res.CarvedMicroVoxels, hitTree.Genome.Seed);
        }

        if (res.TreeFelled && !hitTree.Felled)
        {
            hitTree.Felled = true;
            hitTree.FallAngularVel = 0.45f;
            hitTree.FallAxis = new GVector3(-dirNorm.Z, 0.0f, dirNorm.X).LengthSquared() > 1e-4f
                ? new GVector3(-dirNorm.Z, 0.0f, dirNorm.X).Normalized()
                : new GVector3(0.0f, 0.0f, 1.0f);
            hitTree.ShaderMat.SetShaderParameter("u_wind_vel", GVector2.Zero);
        }

        MaterialId woodMat = hitTree.Genome.SpeciesId == 1 ? MaterialId.WoodPine : MaterialId.WoodOak;
        var woodProps = MaterialRegistry.GetProperties(woodMat);
        struckHardness01 = Math.Clamp((MathF.Log10(MathF.Max(10.0f, woodProps.ShearYield)) - 1.0f) / 4.2f, 0.20f, 0.72f);

        string speciesName = hitTree.Genome.SpeciesId switch { 0 => "Oak", 1 => "Pine", _ => "Krummholz" };
        feedback = $"[FOREST] {speciesName} Chop ({actualTipVelocityMs:F1} m/s): carved {res.CarvedMicroVoxels} 12.5cm micro-voxels | Trunk={res.RemainingTrunkCrossSection01 * 100.0f:F0}%{(res.TreeFelled ? " [FELLED!]" : "")}";
        return res.CarvedMicroVoxels > 0 || res.TreeFelled;
    }

    private void SpawnWoodSplinters(GVector3 worldOrigin, int carvedCount, ulong seed)
    {
        int spawnCount = Math.Clamp(carvedCount / 2, 8, 32);
        for (int i = 0; i < spawnCount; i++)
        {
            int slot = _splinterCursor % MaxSplinterParticles;
            _splinterCursor++;
            float h0 = Hash01(seed ^ (ulong)(_splinterCursor * 31 + 1));
            float h1 = Hash01(seed ^ (ulong)(_splinterCursor * 37 + 2));
            float h2 = Hash01(seed ^ (ulong)(_splinterCursor * 41 + 3));
            float ang = h0 * MathF.PI * 2.0f;
            float spd = 2.2f + h1 * 4.2f;
            float up = 1.5f + h2 * 3.4f;

            _splinters[slot] = new SplinterParticle
            {
                Pos = worldOrigin + new GVector3((h0 - 0.5f) * 0.30f, (h1 - 0.5f) * 0.30f, (h2 - 0.5f) * 0.30f),
                Vel = new GVector3(MathF.Cos(ang) * spd, up, MathF.Sin(ang) * spd),
                Color = new GColor(0.68f + h0 * 0.14f, 0.48f + h1 * 0.10f, 0.26f),
                Life = 1.65f,
                Scale = 0.85f + h2 * 0.55f
            };
        }
    }

    private static float Hash01(ulong z)
    {
        z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9UL;
        z = (z ^ (z >> 27)) * 0x94D049BB133111EBUL;
        z ^= z >> 31;
        return (z >> 40) * (1.0f / 16777216.0f);
    }

    /// <summary>Builds a Godot CW-wound cube mesh without BoxMesh mockups (Law IV).</summary>
    private static ArrayMesh BuildCwCubeMesh(GVector3 size)
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);
        GVector3 h = size * 0.5f;

        AddCwFace(st, h, new GVector3(-1, 1, 1), new GVector3(1, 1, 1), new GVector3(1, 1, -1), new GVector3(-1, 1, -1), GVector3.Up);
        AddCwFace(st, h, new GVector3(-1, -1, -1), new GVector3(1, -1, -1), new GVector3(1, -1, 1), new GVector3(-1, -1, 1), GVector3.Down);
        AddCwFace(st, h, new GVector3(-1, -1, 1), new GVector3(1, -1, 1), new GVector3(1, 1, 1), new GVector3(-1, 1, 1), GVector3.Back);
        AddCwFace(st, h, new GVector3(1, -1, -1), new GVector3(-1, -1, -1), new GVector3(-1, 1, -1), new GVector3(1, 1, -1), GVector3.Forward);
        AddCwFace(st, h, new GVector3(1, -1, 1), new GVector3(1, -1, -1), new GVector3(1, 1, -1), new GVector3(1, 1, 1), GVector3.Right);
        AddCwFace(st, h, new GVector3(-1, -1, -1), new GVector3(-1, -1, 1), new GVector3(-1, 1, 1), new GVector3(-1, 1, -1), GVector3.Left);

        return st.Commit();
    }

    private static void AddCwFace(SurfaceTool st, GVector3 h, GVector3 c0, GVector3 c1, GVector3 c2, GVector3 c3, GVector3 normal)
    {
        st.SetNormal(normal);
        st.SetColor(GColor.Color8(255, 255, 255));
        GVector3 p0 = new(c0.X * h.X, c0.Y * h.Y, c0.Z * h.Z);
        GVector3 p1 = new(c1.X * h.X, c1.Y * h.Y, c1.Z * h.Z);
        GVector3 p2 = new(c2.X * h.X, c2.Y * h.Y, c2.Z * h.Z);
        GVector3 p3 = new(c3.X * h.X, c3.Y * h.Y, c3.Z * h.Z);

        st.AddVertex(p0);
        st.AddVertex(p2);
        st.AddVertex(p1);

        st.AddVertex(p0);
        st.AddVertex(p3);
        st.AddVertex(p2);
    }
}
