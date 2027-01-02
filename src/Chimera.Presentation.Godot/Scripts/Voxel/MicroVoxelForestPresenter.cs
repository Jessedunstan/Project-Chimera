using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Chimera.Core.Macro.Flora;
using Chimera.Core.Macro.Geology;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Physics;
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
/// using smooth CW-wound tapered octagonal/hexagonal bark branch meshes with flared buttress roots,
/// instanced Chlorophyll leaf-cluster cards with spherical canopy normals &amp; 3-octave GPU wind,
/// giant/alien species diversity, batched distant (&gt; 25m / LOD2+) 1-quad turning-billboard foliage impostors
/// (<see cref="FoliageTurningBillboardImpostor"/>), and inverse wind-deflection [LMB] axe carving.
/// Zero BoxMesh/SphereMesh/CylinderMesh mockups.
/// </summary>
public partial class MicroVoxelForestPresenter : Node3D
{
    private const int MaxLeafCardsPerTree = 768;
    private const int MaxVineAnchorsPerTree = 96;
    private const int MaxFarLodImpostors = 2048;
    private const int MaxSplinterParticles = 256;
    private const int MaxChunkPopulatesPerFrame = 2;
    private const float ShelterExclusionRadiusSq = 12.0f * 12.0f;

    private const float NearMidCrossFadeStartMeters = 25.0f;
    private const float NearMidMaxDistMeters = 38.0f;
    private const float FarLodMaxDistMeters = 420.0f;
    private const float FarLodFadeStartMeters = 360.0f;

    private const float GiantNearMidCrossFadeStartMeters = 64.0f;
    private const float GiantNearMidMaxDistMeters = 88.0f;
    private const float GiantFarLodMaxDistMeters = 780.0f;
    private const float GiantFarLodFadeStartMeters = 680.0f;

    private const float LeafShadowMaxDistMeters = 28.0f;
    private const float BarkShadowMaxDistMeters = 38.0f;
    private const float GiantLeafShadowMaxDistMeters = 52.0f;
    private const float GiantBarkShadowMaxDistMeters = 76.0f;

    private const float CloseHeroWindDistSq = 24.0f * 24.0f;
    private const float CloseHeroWindUpdateIntervalSec = 1.0f / 30.0f;
    private const float MidWindUpdateIntervalSec = 1.0f / 18.0f;
    private const float FarLodWindUpdateIntervalSec = 1.0f / 15.0f;
    private const float SunUpdateIntervalSec = 1.0f / 15.0f;
    private const float LodFadeDeltaThreshold = 0.025f;
    private const float WindVelDeltaSqThreshold = 0.01f;
    private const float SunDirDeltaSqThreshold = 0.00025f;
    private const float SliceYDeltaThreshold = 0.01f;

    private static readonly StringName UniformRenderMode = new("u_render_mode");
    private static readonly StringName UniformWindVel = new("u_wind_vel");
    private static readonly StringName UniformWindTime = new("u_wind_time");
    private static readonly StringName UniformTrunkHeight = new("u_trunk_height");
    private static readonly StringName UniformWoodStiffness = new("u_wood_stiffness");
    private static readonly StringName UniformSpeciesId = new("u_species_id");
    private static readonly StringName UniformLeafStyle = new("u_leaf_style");
    private static readonly StringName UniformBarkRoughness = new("u_bark_roughness");
    private static readonly StringName UniformBarkHighlight = new("u_bark_highlight");
    private static readonly StringName UniformSubsurfaceTranslucency = new("u_subsurface_translucency");
    private static readonly StringName UniformBiolumStrength = new("u_biolum_strength");
    private static readonly StringName UniformBiolumColor = new("u_biolum_color");
    private static readonly StringName UniformTreeSeed = new("u_tree_seed");
    private static readonly StringName UniformTreeRootWorld = new("u_tree_root_world");
    private static readonly StringName UniformSunDir = new("u_sun_dir");
    private static readonly StringName UniformLodFade = new("u_lod_fade");
    private static readonly StringName UniformSliceY = new("u_slice_y");
    private static readonly StringName UniformSeasonShed = new("u_season_shed");

    private sealed class TreeInstanceState
    {
        public (int Cx, int Cz) ChunkKey;
        public int ActiveTreeIndex = -1;
        public TreeGenomeParams Genome;
        public TreeSpeciesGenomeProfile SpeciesProfile;
        public TreeVisualGenome VisualGenome;
        public float VisualHeightMeters;
        public float VisualTrunkRadiusMeters;
        public float VisualCanopyRadiusMeters;
        public float BioluminescenceStrength;
        public GColor ImpostorCanopyColor;
        public Basis ImpostorBasis = Basis.Identity;
        public GColor ImpostorCustomData;
        public GVector3 RootWorldPos;
        public int SupportVoxelX;
        public int SupportVoxelY;
        public int SupportVoxelZ;

        public readonly TreeMicroVoxelNode[] Nodes = new TreeMicroVoxelNode[ProceduralTreeGenomeEngine.MaxNodesPerTree];
        public int NodeCount;

        public const int MaxColliderSegmentsPerTree = 128;
        public readonly TreeBranchSegment[] ColliderSegments = new TreeBranchSegment[MaxColliderSegmentsPerTree];
        public int ColliderSegmentCount;
        public float MaxColliderRadiusMeters;

        public Node3D TreeRootNode = null!;
        public Node3D UpperPivotNode = null!;
        public MeshInstance3D StumpMeshNode = null!;
        public ArrayMesh StumpMesh = null!;
        public MeshInstance3D BarkMeshNode = null!;
        public ArrayMesh BarkMesh = null!;
        public ShaderMaterial BarkShaderMat = null!;

        public MultiMeshInstance3D LeafMultiMeshNode = null!;
        public MultiMesh LeafMultiMesh = null!;
        public ShaderMaterial LeafShaderMat = null!;

        public bool HasChopKerf;
        public GVector3 KerfLocalPos;
        public float StumpTopLocalY;
        public float RemainingCrossSection01 = 1.0f;

        public bool Felled;
        public float FallAngleRad;
        public float FallAngularVel;
        public GVector3 FallAxis = new(0.0f, 0.0f, 1.0f);

        public float LastSentWindTime = float.NaN;
        public float NextWindUpdateTime;
        public float LastSentLodFade = float.NaN;
        public GVector2 LastSentWindVel = new(float.NaN, float.NaN);
        public GVector3 LastSentSunDir = new(float.NaN, float.NaN, float.NaN);
        public float LastSentSeasonShed = float.NaN;
        public float NextSunUpdateTime;
        public bool LastRootVisible = true;
        public bool LastLeafCastShadow = true;
        public bool LastBarkCastShadow = true;
    }

    private enum BarkBuildPart : byte
    {
        Full = 0,
        StumpBelowKerf = 1,
        UpperAboveKerf = 2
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
    private readonly Stack<List<TreeInstanceState>> _chunkListPool = new();
    private readonly HashSet<(int Cx, int Cz)> _queuedPopulateSet = new();
    private readonly ConcurrentQueue<(int Cx, int Cz)> _pendingPopulate = new();
    private readonly ConcurrentQueue<(int Cx, int Cz)> _pendingUnload = new();
    private readonly ConcurrentQueue<(int X, int Y, int Z, int Radius)> _pendingVoxelMutations = new();
    private readonly ConcurrentQueue<(int Cx, int Cz)> _pendingColumnChecks = new();
    private readonly HashSet<(int Cx, int Cz)> _columnCheckDedupe = new();

    // Preallocated scratch buffers for zero-steady-state-GC skeleton & mesh generation
    private readonly TreeBranchSegment[] _branchScratch = new TreeBranchSegment[ProceduralTreeGenomeEngine.MaxBranchSegmentsPerTree];
    private readonly TreeFoliageCluster[] _foliageScratch = new TreeFoliageCluster[ProceduralTreeGenomeEngine.MaxFoliageClustersPerTree];
    private readonly TreeMicroVoxelNode[] _detachedScratch = new TreeMicroVoxelNode[ProceduralTreeGenomeEngine.MaxNodesPerTree];
    private readonly List<GVector3> _scratchVerts = new(4096);
    private readonly List<GVector3> _scratchNorms = new(4096);
    private readonly List<GVector2> _scratchUvs = new(4096);
    private readonly List<GVector2> _scratchUv2s = new(4096);
    private readonly List<GColor> _scratchColors = new(4096);
    private readonly List<int> _scratchIndices = new(8192);
    private readonly global::Godot.Collections.Array _scratchMeshArrays = CreateScratchMeshArrayBuffer();
    private readonly bool[] _branchJunctionScratch = new bool[ProceduralTreeGenomeEngine.MaxBranchSegmentsPerTree];
    private readonly GVector3[] _vineFoliageAnchors = new GVector3[MaxVineAnchorsPerTree];
    private int _vineFoliageAnchorCount;

    private readonly SplinterParticle[] _splinters = new SplinterParticle[MaxSplinterParticles];
    private int _splinterCursor;
    private MultiMesh? _splinterMultiMesh;
    private MultiMeshInstance3D? _splinterInstance;

    private MultiMesh? _farLodImpostorMultiMesh;
    private MultiMeshInstance3D? _farLodImpostorInstance;
    private ShaderMaterial? _farLodImpostorMat;

    private Shader? _treeShader;
    private ArrayMesh? _leafCardMesh;
    private ArrayMesh? _impostorQuadMesh;
    private ArrayMesh? _splinterMesh;
    private ImageTexture? _foliageTurningBillboardAtlas;

    private GeologicalStratigraphyGenerator? _stratigraphy;
    private VoxelWorld? _voxelWorld;
    private SVector3 _shelterCenter;
    private Func<int, int, bool>? _isNearStore;

    private float _elapsed;
    private GVector2 _windVel = new(4.2f, 1.4f);
    private GVector3 _currentSunDir = new GVector3(0.45f, 0.78f, 0.42f).Normalized();
    private float _lastFarLodWindTime = float.NaN;
    private GVector2 _lastFarLodWindVel = new(float.NaN, float.NaN);
    private float _lastFarLodSliceY = float.NaN;
    private GVector3 _lastFarLodSunDir = new(float.NaN, float.NaN, float.NaN);
    private float _seasonShed01;
    private float _lastFarLodSeasonShed = float.NaN;
    private float _sunPulse01 = 0.5f;
    private float _lastFarLodSunPulse = float.NaN;
    private bool _lastFarLodVisible;
    private bool _hasActiveSplinters;
    private bool _lastSplintersVisible;

    public int ActiveTreeCount => _activeTrees.Count;
    public int TreesFelledCount { get; private set; }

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

    public void NotifyVoxelMutated(int worldX, int worldY, int worldZ, int radius = 2)
    {
        _pendingVoxelMutations.Enqueue((worldX, worldY, worldZ, Math.Max(1, radius)));
    }

    public void NotifyChunkColumnMutated(int chunkX, int chunkZ)
    {
        _pendingColumnChecks.Enqueue((chunkX, chunkZ));
    }

    public void SetWindVelocity(GVector2 windVelMs)
    {
        _windVel = windVelMs;
    }

    public void SetSunPulse(float sunPulse01)
    {
        float clamped = float.IsFinite(sunPulse01) ? Math.Clamp(sunPulse01, 0.0f, 2.0f) : 0.5f;
        _sunPulse01 = clamped;
    }

    public void SetSunDirection(GVector3 sunDirToLight)
    {
        GVector3 norm = sunDirToLight.LengthSquared() > 1e-5f ? sunDirToLight.Normalized() : new GVector3(0.45f, 0.78f, 0.42f);
        if ((_currentSunDir - norm).LengthSquared() < SunDirDeltaSqThreshold && !float.IsNaN(_lastFarLodSunDir.X))
        {
            return;
        }

        _currentSunDir = norm;
        if (_farLodImpostorMat != null && (float.IsNaN(_lastFarLodSunDir.X) || (_lastFarLodSunDir - norm).LengthSquared() >= SunDirDeltaSqThreshold))
        {
            _lastFarLodSunDir = norm;
            _farLodImpostorMat.SetShaderParameter(UniformSunDir, norm);
        }
    }

    public void SetSeasonShed(float seasonShed01)
    {
        float clamped = float.IsFinite(seasonShed01) ? Math.Clamp(seasonShed01, 0.0f, 1.0f) : 0.0f;
        bool changed = float.IsNaN(_lastFarLodSeasonShed) || MathF.Abs(_seasonShed01 - clamped) >= 0.002f;
        _seasonShed01 = clamped;
        if (!changed)
        {
            return;
        }

        if (_farLodImpostorMat != null)
        {
            _lastFarLodSeasonShed = clamped;
            _farLodImpostorMat.SetShaderParameter(UniformSeasonShed, clamped);
        }

        for (int i = 0; i < _activeTrees.Count; i++)
        {
            TreeInstanceState tree = _activeTrees[i];
            if (float.IsNaN(tree.LastSentSeasonShed) || MathF.Abs(tree.LastSentSeasonShed - clamped) >= 0.002f)
            {
                tree.LastSentSeasonShed = clamped;
                tree.BarkShaderMat.SetShaderParameter(UniformSeasonShed, clamped);
                tree.LeafShaderMat.SetShaderParameter(UniformSeasonShed, clamped);
            }
        }
    }

    public override void _ExitTree()
    {
        for (int i = 0; i < _activeTrees.Count; i++)
        {
            _activeTrees[i].ActiveTreeIndex = -1;
            _activeTrees[i].StumpMesh.ClearSurfaces();
            _activeTrees[i].StumpMesh.Dispose();
            _activeTrees[i].BarkMesh.ClearSurfaces();
            _activeTrees[i].BarkMesh.Dispose();
            _activeTrees[i].LeafMultiMesh.Dispose();
        }
        _activeTrees.Clear();
        _queuedPopulateSet.Clear();
        while (_treePool.Count > 0)
        {
            var pooled = _treePool.Pop();
            pooled.StumpMesh.ClearSurfaces();
            pooled.StumpMesh.Dispose();
            pooled.BarkMesh.ClearSurfaces();
            pooled.BarkMesh.Dispose();
            pooled.LeafMultiMesh.Dispose();
        }
        _chunkTrees.Clear();
        _farLodImpostorMultiMesh?.Dispose();
        _farLodImpostorMultiMesh = null;
        _splinterMultiMesh?.Dispose();
        _splinterMultiMesh = null;
        _leafCardMesh?.Dispose();
        _leafCardMesh = null;
        _impostorQuadMesh?.Dispose();
        _impostorQuadMesh = null;
        _foliageTurningBillboardAtlas?.Dispose();
        _foliageTurningBillboardAtlas = null;
        _splinterMesh?.Dispose();
        _splinterMesh = null;
        base._ExitTree();
    }

    private void EnsureSharedResources()
    {
        if (_treeShader == null)
        {
            _treeShader = ResourceLoader.Load<Shader>("res://Shaders/nature_microvoxel_tree.gdshader");
        }

        if (_leafCardMesh == null)
        {
            _leafCardMesh = BuildCwUnitQuadMesh(centeredY: true);
        }

        if (_impostorQuadMesh == null)
        {
            _impostorQuadMesh = FoliageTurningBillboardImpostor.BuildSingleQuadImpostorMesh();
        }

        if (_foliageTurningBillboardAtlas == null)
        {
            _foliageTurningBillboardAtlas = FoliageTurningBillboardImpostor.BuildFoliageLightGlyphAtlas();
        }

        if (_splinterMesh == null)
        {
            _splinterMesh = BuildCwCubeMesh(new GVector3(0.11f, 0.24f, 0.11f));
        }

        if (_farLodImpostorMultiMesh == null)
        {
            _farLodImpostorMat = FoliageTurningBillboardImpostor.CreateImpostorMaterial(_foliageTurningBillboardAtlas);
            _farLodImpostorMat.SetShaderParameter(FoliageTurningBillboardImpostor.UniformWindVel, _windVel);
            _farLodImpostorMat.SetShaderParameter(FoliageTurningBillboardImpostor.UniformSunDir, _currentSunDir);
            _farLodImpostorMat.SetShaderParameter(FoliageTurningBillboardImpostor.UniformSunPulse, _sunPulse01);
            _farLodImpostorMat.SetShaderParameter(FoliageTurningBillboardImpostor.UniformSeasonShed, _seasonShed01);
            _lastFarLodWindVel = _windVel;
            _lastFarLodSunDir = _currentSunDir;
            _lastFarLodSunPulse = _sunPulse01;
            _lastFarLodSeasonShed = _seasonShed01;

            _farLodImpostorMultiMesh = new MultiMesh
            {
                TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
                UseColors = true,
                UseCustomData = true,
                Mesh = _impostorQuadMesh,
                InstanceCount = MaxFarLodImpostors,
                VisibleInstanceCount = 0
            };

            _farLodImpostorInstance = new MultiMeshInstance3D
            {
                Name = "MicroVoxelForestTurningBillboardFoliageImpostors",
                Multimesh = _farLodImpostorMultiMesh,
                MaterialOverride = _farLodImpostorMat,
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
                Visible = false
            };
            _lastFarLodVisible = false;
            AddChild(_farLodImpostorInstance);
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
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
                Visible = false
            };
            _lastSplintersVisible = false;
            AddChild(_splinterInstance);
        }
    }

    private TreeInstanceState RentTreeInstance()
    {
        if (_treePool.Count > 0)
        {
            var pooled = _treePool.Pop();
            pooled.Felled = false;
            pooled.HasChopKerf = false;
            pooled.StumpTopLocalY = 0.0f;
            pooled.ColliderSegmentCount = 0;
            pooled.MaxColliderRadiusMeters = 0.0f;
            pooled.RemainingCrossSection01 = 1.0f;
            pooled.FallAngleRad = 0.0f;
            pooled.FallAngularVel = 0.0f;
            pooled.TreeRootNode.Rotation = GVector3.Zero;
            pooled.TreeRootNode.Quaternion = GQuaternion.Identity;
            pooled.UpperPivotNode.Position = GVector3.Zero;
            pooled.UpperPivotNode.Quaternion = GQuaternion.Identity;
            pooled.BarkMeshNode.Position = GVector3.Zero;
            pooled.LeafMultiMeshNode.Position = GVector3.Zero;
            pooled.StumpMesh.ClearSurfaces();
            pooled.StumpMeshNode.Visible = false;
            pooled.TreeRootNode.Visible = true;
            pooled.LastRootVisible = true;
            pooled.LastSentWindTime = float.NaN;
            pooled.NextWindUpdateTime = 0.0f;
            pooled.LastSentLodFade = float.NaN;
            pooled.LastSentWindVel = new(float.NaN, float.NaN);
            pooled.LastSentSunDir = new(float.NaN, float.NaN, float.NaN);
            pooled.LastSentSeasonShed = float.NaN;
            pooled.NextSunUpdateTime = 0.0f;
            return pooled;
        }

        var rootNode = new Node3D { Name = $"MicroVoxelForestTree_{_activeTrees.Count}" };
        AddChild(rootNode);

        var upperPivotNode = new Node3D { Name = "UpperPivot" };
        rootNode.AddChild(upperPivotNode);

        var barkMat = new ShaderMaterial { Shader = _treeShader };
        barkMat.SetShaderParameter(UniformRenderMode, 1);
        barkMat.SetShaderParameter(UniformWindVel, _windVel);

        var stumpMesh = new ArrayMesh();
        var stumpMeshNode = new MeshInstance3D
        {
            Name = "StumpMesh",
            Mesh = stumpMesh,
            MaterialOverride = barkMat,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.On,
            Visible = false
        };
        rootNode.AddChild(stumpMeshNode);

        var barkMesh = new ArrayMesh();
        var barkMeshNode = new MeshInstance3D
        {
            Name = "BarkMesh",
            Mesh = barkMesh,
            MaterialOverride = barkMat,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.On
        };
        upperPivotNode.AddChild(barkMeshNode);

        var leafMat = new ShaderMaterial { Shader = _treeShader };
        leafMat.SetShaderParameter(UniformRenderMode, 2);
        leafMat.SetShaderParameter(UniformWindVel, _windVel);

        var leafMm = new MultiMesh
        {
            TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
            UseColors = true,
            UseCustomData = true,
            Mesh = _leafCardMesh,
            InstanceCount = MaxLeafCardsPerTree,
            VisibleInstanceCount = 0
        };

        var leafMmi = new MultiMeshInstance3D
        {
            Name = "ChlorophyllLeafCards",
            Multimesh = leafMm,
            MaterialOverride = leafMat,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.On
        };
        upperPivotNode.AddChild(leafMmi);

        return new TreeInstanceState
        {
            TreeRootNode = rootNode,
            UpperPivotNode = upperPivotNode,
            StumpMeshNode = stumpMeshNode,
            StumpMesh = stumpMesh,
            BarkMeshNode = barkMeshNode,
            BarkMesh = barkMesh,
            BarkShaderMat = barkMat,
            LeafMultiMeshNode = leafMmi,
            LeafMultiMesh = leafMm,
            LeafShaderMat = leafMat,
            LastSentWindVel = _windVel
        };
    }

    private void ReturnTreeInstance(TreeInstanceState tree)
    {
        tree.ActiveTreeIndex = -1;
        tree.ColliderSegmentCount = 0;
        tree.LeafMultiMesh.VisibleInstanceCount = 0;
        tree.StumpMesh.ClearSurfaces();
        tree.StumpMeshNode.Visible = false;
        tree.BarkMesh.ClearSurfaces();
        tree.UpperPivotNode.Position = GVector3.Zero;
        tree.UpperPivotNode.Quaternion = GQuaternion.Identity;
        tree.BarkMeshNode.Position = GVector3.Zero;
        tree.LeafMultiMeshNode.Position = GVector3.Zero;
        tree.TreeRootNode.Visible = false;
        tree.LastRootVisible = false;
        _treePool.Push(tree);
    }

    private void RemoveActiveTreeSwap(TreeInstanceState tree)
    {
        int idx = tree.ActiveTreeIndex;
        int last = _activeTrees.Count - 1;
        if ((uint)idx <= (uint)last && ReferenceEquals(_activeTrees[idx], tree))
        {
            if (idx != last)
            {
                TreeInstanceState swapped = _activeTrees[last];
                _activeTrees[idx] = swapped;
                swapped.ActiveTreeIndex = idx;
            }
            _activeTrees.RemoveAt(last);
        }
        tree.ActiveTreeIndex = -1;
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
                    RemoveActiveTreeSwap(list[i]);
                    ReturnTreeInstance(list[i]);
                }
                list.Clear();
                _chunkListPool.Push(list);
            }
            _queuedPopulateSet.Remove(unloadCoord);
        }

        // 2. Bounded per-frame chunk population so 60Hz budget stays < 16.66ms
        int populated = 0;
        while (populated < MaxChunkPopulatesPerFrame && _pendingPopulate.TryDequeue(out var loadCoord))
        {
            if (_chunkTrees.ContainsKey(loadCoord))
            {
                _queuedPopulateSet.Remove(loadCoord);
                continue;
            }
            if (!_queuedPopulateSet.Add(loadCoord))
                continue;
            PopulateChunkTrees(loadCoord.Cx, loadCoord.Cz);
            populated++;
        }

        // 2b. Revalidate tree ground support on voxel edits/mutations (uproot/fell trees when support becomes Air)
        ProcessPendingTreeGroundValidation();

        // 3. Distance-based LOD, Z-slice isolation, frustum/shadow culling, throttled shader uniforms & falling trunks
        float safeDt = Math.Clamp(dt, 0.0f, 0.05f);
        _elapsed += safeDt;

        GVector3 camPos = new(_shelterCenter.X, _shelterCenter.Y, _shelterCenter.Z);
        GVector3 camFwd = GVector3.Forward;
        bool hasCam = false;
        bool usePerspectiveCone = false;
        float cosCorner = 0.0f;
        float sinCorner = 1.0f;

        if (IsInsideTree())
        {
            var vp = GetViewport();
            var cam = vp?.GetCamera3D();
            if (cam != null)
            {
                camPos = cam.GlobalPosition;
                camFwd = -cam.GlobalTransform.Basis.Z;
                hasCam = true;

                if (cam.Projection == Camera3D.ProjectionType.Perspective)
                {
                    GVector2 vpSize = vp!.GetVisibleRect().Size;
                    float aspect = vpSize.Y > 1.0f ? (vpSize.X / vpSize.Y) : 1.7778f;
                    float halfVFovRad = Math.Clamp(cam.Fov, 10.0f, 170.0f) * (0.5f * MathF.PI / 180.0f);
                    float tanHalfV = MathF.Tan(halfVFovRad);
                    float tanHalfH = tanHalfV * aspect;
                    cosCorner = 1.0f / MathF.Sqrt(1.0f + (tanHalfH * tanHalfH) + (tanHalfV * tanHalfV));
                    sinCorner = MathF.Sqrt(MathF.Max(0.0f, 1.0f - (cosCorner * cosCorner)));
                    usePerspectiveCone = true;
                }
            }
        }

        int farLodCount = 0;

        for (int i = 0; i < _activeTrees.Count; i++)
        {
            var tree = _activeTrees[i];
            bool visibleBySlice = tree.RootWorldPos.Y <= sliceY + 1.0f;
            if (!visibleBySlice)
            {
                if (tree.LastRootVisible)
                {
                    tree.TreeRootNode.Visible = false;
                    tree.LastRootVisible = false;
                }
                continue;
            }

            bool isGiant = tree.SpeciesProfile.IsGiant != 0 || tree.VisualHeightMeters >= 28.0f;
            float crossFadeStart = isGiant ? GiantNearMidCrossFadeStartMeters : NearMidCrossFadeStartMeters;
            float nearMax = isGiant ? GiantNearMidMaxDistMeters : NearMidMaxDistMeters;
            float farFadeStart = isGiant ? GiantFarLodFadeStartMeters : FarLodFadeStartMeters;
            float farMax = isGiant ? GiantFarLodMaxDistMeters : FarLodMaxDistMeters;
            float leafShadowMax = isGiant ? GiantLeafShadowMaxDistMeters : LeafShadowMaxDistMeters;
            float barkShadowMax = isGiant ? GiantBarkShadowMaxDistMeters : BarkShadowMaxDistMeters;

            float crossFadeStartSq = crossFadeStart * crossFadeStart;
            float nearMaxSq = nearMax * nearMax;
            float farMaxSq = farMax * farMax;
            float felledMaxSq = nearMaxSq * 2.25f;
            float leafShadowMaxSq = leafShadowMax * leafShadowMax;
            float barkShadowMaxSq = barkShadowMax * barkShadowMax;

            float distSq = tree.RootWorldPos.DistanceSquaredTo(camPos);
            bool inNearMidRange = distSq <= nearMaxSq || (tree.Felled && distSq <= felledMaxSq);
            bool inFarLodRange = !tree.Felled && distSq >= crossFadeStartSq && distSq <= farMaxSq;

            if (!inNearMidRange && !inFarLodRange)
            {
                if (tree.LastRootVisible)
                {
                    tree.TreeRootNode.Visible = false;
                    tree.LastRootVisible = false;
                }
                continue;
            }

            bool isOutsideFrustum = false;
            if (hasCam)
            {
                float midY = tree.RootWorldPos.Y + (tree.VisualHeightMeters * 0.45f);
                float dx = tree.RootWorldPos.X - camPos.X;
                float dy = midY - camPos.Y;
                float dz = tree.RootWorldPos.Z - camPos.Z;
                float fwdDot = (dx * camFwd.X) + (dy * camFwd.Y) + (dz * camFwd.Z);
                float treeBoundR = MathF.Max(tree.VisualCanopyRadiusMeters, tree.VisualHeightMeters * 0.55f) + 4.0f;
                if (fwdDot < -treeBoundR)
                {
                    isOutsideFrustum = true;
                }
                else if (usePerspectiveCone)
                {
                    float centerDist = MathF.Sqrt((dx * dx) + (dy * dy) + (dz * dz));
                    if (centerDist > treeBoundR && fwdDot < (centerDist * cosCorner) - (treeBoundR * sinCorner) - 2.0f)
                    {
                        isOutsideFrustum = true;
                    }
                }
            }

            // Keep close shadow-casting trees alive in scene graph even if slightly off-frustum so shadows don't pop
            bool showNearMid = inNearMidRange && (!isOutsideFrustum || distSq <= barkShadowMaxSq);
            if (tree.LastRootVisible != showNearMid)
            {
                tree.TreeRootNode.Visible = showNearMid;
                tree.LastRootVisible = showNearMid;
            }

            if (showNearMid)
            {
                float lodFade = 1.0f;
                if (!tree.Felled && distSq > crossFadeStartSq)
                {
                    float dist = MathF.Sqrt(distSq);
                    lodFade = 1.0f - Math.Clamp((dist - crossFadeStart) / (nearMax - crossFadeStart), 0.0f, 1.0f);
                }

                // Disable shadow casting on distant leaf clusters & fading bark to save shadow cascade passes
                bool wantLeafShadow = distSq <= leafShadowMaxSq && lodFade >= 0.80f;
                if (tree.LastLeafCastShadow != wantLeafShadow)
                {
                    tree.LastLeafCastShadow = wantLeafShadow;
                    tree.LeafMultiMeshNode.CastShadow = wantLeafShadow
                        ? GeometryInstance3D.ShadowCastingSetting.On
                        : GeometryInstance3D.ShadowCastingSetting.Off;
                }

                bool wantBarkShadow = distSq <= barkShadowMaxSq && lodFade >= 0.80f;
                if (tree.LastBarkCastShadow != wantBarkShadow)
                {
                    tree.LastBarkCastShadow = wantBarkShadow;
                    var barkShadowMode = wantBarkShadow
                        ? GeometryInstance3D.ShadowCastingSetting.On
                        : GeometryInstance3D.ShadowCastingSetting.Off;
                    tree.BarkMeshNode.CastShadow = barkShadowMode;
                    tree.StumpMeshNode.CastShadow = barkShadowMode;
                }

                // Skip per-tree SetShaderParameter calls when behind camera / outside frustum
                if (!isOutsideFrustum)
                {
                    float windInterval = distSq <= CloseHeroWindDistSq
                        ? CloseHeroWindUpdateIntervalSec
                        : MidWindUpdateIntervalSec;
                    if (float.IsNaN(tree.LastSentWindTime) || _elapsed >= tree.NextWindUpdateTime)
                    {
                        float stagger = float.IsNaN(tree.LastSentWindTime) ? ((i & 3) * (windInterval * 0.25f)) : 0.0f;
                        tree.LastSentWindTime = _elapsed;
                        tree.NextWindUpdateTime = _elapsed + windInterval + stagger;
                        tree.BarkShaderMat.SetShaderParameter(UniformWindTime, _elapsed);
                        tree.LeafShaderMat.SetShaderParameter(UniformWindTime, _elapsed);
                    }

                    if (float.IsNaN(tree.LastSentLodFade) ||
                        MathF.Abs(tree.LastSentLodFade - lodFade) >= LodFadeDeltaThreshold ||
                        (lodFade >= 0.999f && tree.LastSentLodFade < 0.999f) ||
                        (lodFade <= 0.001f && tree.LastSentLodFade > 0.001f))
                    {
                        tree.LastSentLodFade = lodFade;
                        tree.BarkShaderMat.SetShaderParameter(UniformLodFade, lodFade);
                        tree.LeafShaderMat.SetShaderParameter(UniformLodFade, lodFade);
                    }

                    if (!tree.Felled &&
                        (float.IsNaN(tree.LastSentWindVel.X) || (tree.LastSentWindVel - _windVel).LengthSquared() >= WindVelDeltaSqThreshold))
                    {
                        tree.LastSentWindVel = _windVel;
                        tree.BarkShaderMat.SetShaderParameter(UniformWindVel, _windVel);
                        tree.LeafShaderMat.SetShaderParameter(UniformWindVel, _windVel);
                    }

                    float sunDeltaSq = float.IsNaN(tree.LastSentSunDir.X)
                        ? float.MaxValue
                        : (tree.LastSentSunDir - _currentSunDir).LengthSquared();
                    if (sunDeltaSq >= SunDirDeltaSqThreshold &&
                        (float.IsNaN(tree.LastSentSunDir.X) || _elapsed >= tree.NextSunUpdateTime || sunDeltaSq >= 0.01f))
                    {
                        float sunStagger = float.IsNaN(tree.LastSentSunDir.X) ? ((i & 3) * (SunUpdateIntervalSec * 0.25f)) : 0.0f;
                        tree.LastSentSunDir = _currentSunDir;
                        tree.NextSunUpdateTime = _elapsed + SunUpdateIntervalSec + sunStagger;
                        tree.BarkShaderMat.SetShaderParameter(UniformSunDir, _currentSunDir);
                        tree.LeafShaderMat.SetShaderParameter(UniformSunDir, _currentSunDir);
                    }

                    if (float.IsNaN(tree.LastSentSeasonShed) || MathF.Abs(tree.LastSentSeasonShed - _seasonShed01) >= 0.002f)
                    {
                        tree.LastSentSeasonShed = _seasonShed01;
                        tree.BarkShaderMat.SetShaderParameter(UniformSeasonShed, _seasonShed01);
                        tree.LeafShaderMat.SetShaderParameter(UniformSeasonShed, _seasonShed01);
                    }
                }

                if (tree.Felled && tree.FallAngleRad < 1.48f)
                {
                    tree.FallAngularVel += 2.6f * safeDt;
                    tree.FallAngleRad = Math.Min(1.48f, tree.FallAngleRad + tree.FallAngularVel * safeDt);
                    tree.UpperPivotNode.Quaternion = new GQuaternion(tree.FallAxis, tree.FallAngleRad);
                }
            }

            // Batched Distant (> 25m / LOD2+) 1-Quad Turning-Billboard Foliage Impostors (only for in-frustum trees)
            if (inFarLodRange && !isOutsideFrustum &&
                farLodCount < MaxFarLodImpostors && _farLodImpostorMultiMesh != null)
            {
                float dist = MathF.Sqrt(distSq);
                float fadeIn = Math.Clamp((dist - crossFadeStart) / (nearMax - crossFadeStart), 0.0f, 1.0f);
                float fadeOut = dist > farFadeStart
                    ? 1.0f - Math.Clamp((dist - farFadeStart) / (farMax - farFadeStart), 0.0f, 1.0f)
                    : 1.0f;
                float alpha = MathF.Min(fadeIn, fadeOut);
                if (alpha > 0.02f)
                {
                    _farLodImpostorMultiMesh.SetInstanceTransform(farLodCount, new Transform3D(tree.ImpostorBasis, tree.RootWorldPos));

                    GColor impCol = tree.ImpostorCanopyColor;
                    impCol.A = alpha;
                    _farLodImpostorMultiMesh.SetInstanceColor(farLodCount, impCol);
                    _farLodImpostorMultiMesh.SetInstanceCustomData(farLodCount, tree.ImpostorCustomData);
                    farLodCount++;
                }
            }
        }

        if (_farLodImpostorMultiMesh != null && _farLodImpostorMat != null && _farLodImpostorInstance != null)
        {
            bool farLodVis = farLodCount > 0;
            if (_lastFarLodVisible != farLodVis)
            {
                _lastFarLodVisible = farLodVis;
                _farLodImpostorInstance.Visible = farLodVis;
            }
            if (farLodVis)
            {
                _farLodImpostorMultiMesh.VisibleInstanceCount = farLodCount;
                if (float.IsNaN(_lastFarLodWindTime) || (_elapsed - _lastFarLodWindTime) >= FarLodWindUpdateIntervalSec)
                {
                    _lastFarLodWindTime = _elapsed;
                    _farLodImpostorMat.SetShaderParameter(FoliageTurningBillboardImpostor.UniformSimTime, _elapsed);
                }
                if (float.IsNaN(_lastFarLodWindVel.X) || (_lastFarLodWindVel - _windVel).LengthSquared() >= WindVelDeltaSqThreshold)
                {
                    _lastFarLodWindVel = _windVel;
                    _farLodImpostorMat.SetShaderParameter(FoliageTurningBillboardImpostor.UniformWindVel, _windVel);
                }
                if (float.IsNaN(_lastFarLodSliceY) || MathF.Abs(_lastFarLodSliceY - sliceY) >= SliceYDeltaThreshold)
                {
                    _lastFarLodSliceY = sliceY;
                    _farLodImpostorMat.SetShaderParameter(FoliageTurningBillboardImpostor.UniformSliceY, sliceY);
                }
                if (float.IsNaN(_lastFarLodSunDir.X) || (_lastFarLodSunDir - _currentSunDir).LengthSquared() >= SunDirDeltaSqThreshold)
                {
                    _lastFarLodSunDir = _currentSunDir;
                    _farLodImpostorMat.SetShaderParameter(FoliageTurningBillboardImpostor.UniformSunDir, _currentSunDir);
                }
                if (float.IsNaN(_lastFarLodSunPulse) || MathF.Abs(_lastFarLodSunPulse - _sunPulse01) >= 0.005f)
                {
                    _lastFarLodSunPulse = _sunPulse01;
                    _farLodImpostorMat.SetShaderParameter(FoliageTurningBillboardImpostor.UniformSunPulse, _sunPulse01);
                }
                if (float.IsNaN(_lastFarLodSeasonShed) || MathF.Abs(_lastFarLodSeasonShed - _seasonShed01) >= 0.002f)
                {
                    _lastFarLodSeasonShed = _seasonShed01;
                    _farLodImpostorMat.SetShaderParameter(FoliageTurningBillboardImpostor.UniformSeasonShed, _seasonShed01);
                }
            }
            else if (_farLodImpostorMultiMesh.VisibleInstanceCount != 0)
            {
                _farLodImpostorMultiMesh.VisibleInstanceCount = 0;
            }
        }

        // 4. Step wood splinter particles (skip loop completely when no splinters are active)
        if (_hasActiveSplinters && _splinterMultiMesh != null && _splinterInstance != null)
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
            bool splintersVis = visible > 0;
            if (_lastSplintersVisible != splintersVis)
            {
                _lastSplintersVisible = splintersVis;
                _splinterInstance.Visible = splintersVis;
            }
            if (!splintersVis)
            {
                _hasActiveSplinters = false;
            }
        }
    }

    private void PopulateChunkTrees(int chunkX, int chunkZ)
    {
        if (_stratigraphy == null || _voxelWorld == null)
        {
            _queuedPopulateSet.Remove((chunkX, chunkZ));
            return;
        }

        Span<NaturalTreePlacement> placements = stackalloc NaturalTreePlacement[NaturalForestPlacementEngine.MaxTreesPerChunk];
        int count = NaturalForestPlacementEngine.GenerateChunkPlacements(_stratigraphy, chunkX, chunkZ, placements);
        if (count == 0)
        {
            _queuedPopulateSet.Remove((chunkX, chunkZ));
            return;
        }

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
            if (!ground.IsSolid)
            {
                if (ground.IsFluid) continue;
                surfY--;
                ground = _voxelWorld.GetVoxel(ix, surfY, iz);
                if (!ground.IsSolid) continue;
            }
            var above = _voxelWorld.GetVoxel(ix, surfY + 1, iz);
            if (ground.IsFluid || !above.IsAir)
                continue;

            var tree = RentTreeInstance();
            tree.ChunkKey = (chunkX, chunkZ);
            tree.Genome = p.Genome;
            float rootY = MathF.Min(p.RootSeatY, surfY + 0.95f);
            tree.RootWorldPos = new GVector3(p.WorldX, rootY, p.WorldZ);
            tree.SupportVoxelX = ix;
            tree.SupportVoxelY = surfY;
            tree.SupportVoxelZ = iz;
            tree.NodeCount = ProceduralTreeGenomeEngine.RasterizeTreeToMicroBricks(in tree.Genome, tree.Nodes);

            InitializeTreeVisualProfile(tree);
            SyncTreeShaderUniforms(tree);

            tree.TreeRootNode.Position = tree.RootWorldPos;
            tree.TreeRootNode.Rotation = GVector3.Zero;

            RebuildTreeGeometry(tree, rebuildLeaves: true);

            list ??= _chunkListPool.Count > 0 ? _chunkListPool.Pop() : new List<TreeInstanceState>(count);
            list.Add(tree);
            tree.ActiveTreeIndex = _activeTrees.Count;
            _activeTrees.Add(tree);
        }

        if (list != null)
        {
            _chunkTrees[(chunkX, chunkZ)] = list;
        }
        _queuedPopulateSet.Remove((chunkX, chunkZ));
    }

    private static void InitializeTreeVisualProfile(TreeInstanceState tree)
    {
        TreeSpeciesGenomeProfile profile = ProceduralTreeGenomeEngine.GetSpeciesProfile(tree.Genome.SpeciesId);
        TreeVisualGenome visual = ProceduralTreeGenomeEngine.ResolveVisualGenome(in tree.Genome);

        tree.SpeciesProfile = profile;
        tree.VisualGenome = visual;
        tree.VisualHeightMeters = tree.Genome.TrunkHeightMeters;
        tree.VisualTrunkRadiusMeters = tree.Genome.TrunkRadiusMeters;
        tree.VisualCanopyRadiusMeters = tree.Genome.CanopyRadiusMeters;
        tree.BioluminescenceStrength = visual.BioluminescenceIntensity;

        float tone = Hash01(tree.Genome.Seed ^ 0xC33D401UL);
        GColor leafA = new(visual.LeafColorLinear.X, visual.LeafColorLinear.Y, visual.LeafColorLinear.Z);
        GColor leafB = new(visual.LeafTipColorLinear.X, visual.LeafTipColorLinear.Y, visual.LeafTipColorLinear.Z);
        tree.ImpostorCanopyColor = leafA.Lerp(leafB, 0.35f + tone * 0.45f);
        UpdateTreeImpostorCache(tree);
    }

    private static void UpdateTreeImpostorCache(TreeInstanceState tree)
    {
        float width = MathF.Max(2.8f, tree.VisualCanopyRadiusMeters * 2.35f);
        float height = MathF.Max(3.2f, tree.VisualHeightMeters * 1.12f);
        tree.ImpostorBasis = Basis.Identity.Scaled(new GVector3(width, height, width));
        tree.ImpostorCustomData = new GColor(
            tree.VisualHeightMeters,
            tree.Genome.WoodStiffnessGpa,
            (float)tree.Genome.SpeciesId,
            tree.BioluminescenceStrength);
    }

    private void SyncTreeShaderUniforms(TreeInstanceState tree)
    {
        TreeSpeciesGenomeProfile profile = ProceduralTreeGenomeEngine.GetSpeciesProfile(tree.Genome.SpeciesId);
        float seedNorm = (tree.Genome.Seed & 0xFFFFUL) * (1.0f / 64.0f);
        float speciesFloat = (float)profile.Species;
        float leafStyleFloat = (float)profile.LeafCardStyleIndex;
        GVector3 barkHi = new(profile.BarkHighlightLinear.X, profile.BarkHighlightLinear.Y, profile.BarkHighlightLinear.Z);
        GVector3 biolumCol = new(profile.BioluminescenceColorLinear.X, profile.BioluminescenceColorLinear.Y, profile.BioluminescenceColorLinear.Z);

        ApplyCommonTreeShaderUniforms(tree.BarkShaderMat, tree, in profile, seedNorm, speciesFloat, leafStyleFloat, barkHi, biolumCol);
        ApplyCommonTreeShaderUniforms(tree.LeafShaderMat, tree, in profile, seedNorm, speciesFloat, leafStyleFloat, barkHi, biolumCol);
        tree.LastSentWindVel = _windVel;
        tree.LastSentLodFade = 1.0f;
        tree.LastSentSunDir = _currentSunDir;
        tree.LastSentSeasonShed = _seasonShed01;
    }

    private void ApplyCommonTreeShaderUniforms(
        ShaderMaterial mat,
        TreeInstanceState tree,
        in TreeSpeciesGenomeProfile profile,
        float seedNorm,
        float speciesFloat,
        float leafStyleFloat,
        GVector3 barkHi,
        GVector3 biolumCol)
    {
        mat.SetShaderParameter(UniformWindVel, _windVel);
        mat.SetShaderParameter(UniformTrunkHeight, tree.VisualHeightMeters);
        mat.SetShaderParameter(UniformWoodStiffness, tree.Genome.WoodStiffnessGpa);
        mat.SetShaderParameter(UniformSpeciesId, speciesFloat);
        mat.SetShaderParameter(UniformLeafStyle, leafStyleFloat);
        mat.SetShaderParameter(UniformBarkRoughness, profile.BarkRoughness01);
        mat.SetShaderParameter(UniformBarkHighlight, barkHi);
        mat.SetShaderParameter(UniformSubsurfaceTranslucency, profile.SubsurfaceTranslucency01);
        mat.SetShaderParameter(UniformBiolumStrength, tree.BioluminescenceStrength);
        mat.SetShaderParameter(UniformBiolumColor, biolumCol);
        mat.SetShaderParameter(UniformTreeSeed, seedNorm);
        mat.SetShaderParameter(UniformTreeRootWorld, tree.RootWorldPos);
        mat.SetShaderParameter(UniformSunDir, _currentSunDir);
        mat.SetShaderParameter(UniformLodFade, 1.0f);
        mat.SetShaderParameter(UniformSeasonShed, _seasonShed01);
    }

    private static global::Godot.Collections.Array CreateScratchMeshArrayBuffer()
    {
        var arr = new global::Godot.Collections.Array();
        arr.Resize((int)Mesh.ArrayType.Max);
        return arr;
    }

    private void ClearScratchMeshLists()
    {
        _scratchVerts.Clear();
        _scratchNorms.Clear();
        _scratchUvs.Clear();
        _scratchUv2s.Clear();
        _scratchColors.Clear();
        _scratchIndices.Clear();
    }

    private void UploadScratchBarkMesh(ArrayMesh targetMesh)
    {
        targetMesh.ClearSurfaces();
        if (_scratchVerts.Count > 0 && _scratchIndices.Count > 0)
        {
            using (Variant vVert = Variant.CreateFrom(CollectionsMarshal.AsSpan(_scratchVerts)))
                _scratchMeshArrays[(int)Mesh.ArrayType.Vertex] = vVert;
            using (Variant vNorm = Variant.CreateFrom(CollectionsMarshal.AsSpan(_scratchNorms)))
                _scratchMeshArrays[(int)Mesh.ArrayType.Normal] = vNorm;
            using (Variant vUv = Variant.CreateFrom(CollectionsMarshal.AsSpan(_scratchUvs)))
                _scratchMeshArrays[(int)Mesh.ArrayType.TexUV] = vUv;
            using (Variant vUv2 = Variant.CreateFrom(CollectionsMarshal.AsSpan(_scratchUv2s)))
                _scratchMeshArrays[(int)Mesh.ArrayType.TexUV2] = vUv2;
            using (Variant vCol = Variant.CreateFrom(CollectionsMarshal.AsSpan(_scratchColors)))
                _scratchMeshArrays[(int)Mesh.ArrayType.Color] = vCol;
            using (Variant vIdx = Variant.CreateFrom(CollectionsMarshal.AsSpan(_scratchIndices)))
                _scratchMeshArrays[(int)Mesh.ArrayType.Index] = vIdx;

            targetMesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, _scratchMeshArrays);

            _scratchMeshArrays[(int)Mesh.ArrayType.Vertex] = default;
            _scratchMeshArrays[(int)Mesh.ArrayType.Normal] = default;
            _scratchMeshArrays[(int)Mesh.ArrayType.TexUV] = default;
            _scratchMeshArrays[(int)Mesh.ArrayType.TexUV2] = default;
            _scratchMeshArrays[(int)Mesh.ArrayType.Color] = default;
            _scratchMeshArrays[(int)Mesh.ArrayType.Index] = default;
        }
    }

    private void RebuildTreeGeometry(TreeInstanceState tree, bool rebuildLeaves)
    {
        ClearScratchMeshLists();

        TreeSpeciesGenomeProfile profile = ProceduralTreeGenomeEngine.GetSpeciesProfile(tree.Genome.SpeciesId);
        tree.SpeciesProfile = profile;

        TreeSkeletonResult skel = ProceduralTreeGenomeEngine.GenerateTreeSkeleton(in tree.Genome, _branchScratch, _foliageScratch);
        tree.VisualHeightMeters = MathF.Max(tree.Genome.TrunkHeightMeters, skel.PeakHeightMeters);
        tree.VisualCanopyRadiusMeters = MathF.Max(tree.Genome.CanopyRadiusMeters, skel.MaxCanopyRadiusMeters);
        UpdateTreeImpostorCache(tree);

        BuildBarkFromSkeleton(tree, in profile, skel.BranchSegmentCount, BarkBuildPart.Full, 0.0f, out _);
        UploadScratchBarkMesh(tree.BarkMesh);

        if (rebuildLeaves)
        {
            EmitFoliageClustersToMultiMesh(tree, in profile, skel.FoliageClusterCount);
        }
    }

    private void SplitBarkAndPivotAtKerf(TreeInstanceState tree, float kerfSplitY)
    {
        TreeSpeciesGenomeProfile profile = ProceduralTreeGenomeEngine.GetSpeciesProfile(tree.Genome.SpeciesId);
        tree.SpeciesProfile = profile;

        TreeSkeletonResult skel = ProceduralTreeGenomeEngine.GenerateTreeSkeleton(in tree.Genome, _branchScratch, _foliageScratch);

        ClearScratchMeshLists();
        BuildBarkFromSkeleton(tree, in profile, skel.BranchSegmentCount, BarkBuildPart.StumpBelowKerf, kerfSplitY, out GVector3 hingeFromStump);
        UploadScratchBarkMesh(tree.StumpMesh);
        tree.StumpMeshNode.Visible = tree.StumpMesh.GetSurfaceCount() > 0;

        ClearScratchMeshLists();
        BuildBarkFromSkeleton(tree, in profile, skel.BranchSegmentCount, BarkBuildPart.UpperAboveKerf, kerfSplitY, out GVector3 hingeFromUpper);
        UploadScratchBarkMesh(tree.BarkMesh);

        GVector3 hingeLocal = hingeFromUpper.Y > 0.0f
            ? hingeFromUpper
            : (hingeFromStump.Y > 0.0f ? hingeFromStump : new GVector3(0.0f, kerfSplitY, 0.0f));
        tree.UpperPivotNode.Position = hingeLocal;
        tree.UpperPivotNode.Quaternion = GQuaternion.Identity;
        tree.BarkMeshNode.Position = -hingeLocal;
        tree.LeafMultiMeshNode.Position = -hingeLocal;
    }

    private void BuildBarkFromSkeleton(
        TreeInstanceState tree,
        in TreeSpeciesGenomeProfile profile,
        int branchCount,
        BarkBuildPart part,
        float splitKerfY,
        out GVector3 splitHingeLocal)
    {
        splitHingeLocal = GVector3.Zero;
        if (part == BarkBuildPart.Full)
        {
            tree.ColliderSegmentCount = 0;
            tree.MaxColliderRadiusMeters = MathF.Max(tree.VisualTrunkRadiusMeters, tree.Genome.RootSpreadMeters);
        }

        // Precompute parent-child branch junctions (0B GC) so bark ribs thicken around branch collars
        int junctionLen = Math.Min(branchCount, _branchJunctionScratch.Length);
        Array.Clear(_branchJunctionScratch, 0, junctionLen);
        for (int j = 0; j < junctionLen; j++)
        {
            ref readonly TreeBranchSegment childSeg = ref _branchScratch[j];
            if ((childSeg.SegmentKind == TreeBranchKind.PrimaryBough || childSeg.SegmentKind == TreeBranchKind.SecondaryLimb)
                && childSeg.ParentIndex < junctionLen)
            {
                _branchJunctionScratch[childSeg.ParentIndex] = true;
            }
        }

        GColor barkBaseCol = new(tree.VisualGenome.BarkColorLinear.X, tree.VisualGenome.BarkColorLinear.Y, tree.VisualGenome.BarkColorLinear.Z);
        GColor barkHiCol = new(tree.VisualGenome.BarkHighlightLinear.X, tree.VisualGenome.BarkHighlightLinear.Y, tree.VisualGenome.BarkHighlightLinear.Z);
        GColor leafTipBlendCol = new(tree.VisualGenome.LeafColorLinear.X, tree.VisualGenome.LeafColorLinear.Y, tree.VisualGenome.LeafColorLinear.Z);
        GColor bioCol = new(profile.BioluminescenceColorLinear.X, profile.BioluminescenceColorLinear.Y, profile.BioluminescenceColorLinear.Z);
        GColor heartwoodCol = new(0.76f, 0.58f, 0.34f);

        bool isGiantOrAlien = profile.IsGiant != 0 || profile.IsAlien != 0 || tree.VisualHeightMeters >= 26.0f;
        bool isTropicalCanopy = isGiantOrAlien
                             || (profile.Species != ProceduralTreeSpecies.WindblownKrummholz
                                 && profile.Species != ProceduralTreeSpecies.AlienCrystalSpire
                                 && tree.VisualHeightMeters >= 10.0f);
        float buttressZoneH = isGiantOrAlien
            ? MathF.Max(1.8f, tree.VisualHeightMeters * 0.18f)
            : MathF.Max(1.0f, tree.Genome.TrunkHeightMeters * 0.14f);
        if (part == BarkBuildPart.Full)
        {
            _vineFoliageAnchorCount = 0;
        }
        int emittedCurtainVines = 0;
        int maxCurtainVines = isGiantOrAlien ? 32 : (isTropicalCanopy ? 18 : 0);

        for (int i = 0; i < branchCount; i++)
        {
            ref readonly TreeBranchSegment seg = ref _branchScratch[i];
            GVector3 start = new(seg.Start.X, seg.Start.Y, seg.Start.Z);
            GVector3 end = new(seg.End.X, seg.End.Y, seg.End.Z);
            float r0 = MathF.Max(0.008f, seg.StartRadius);
            float r1 = MathF.Max(0.006f, seg.EndRadius);

            // Anchor base trunk segment slightly underground (-0.35m) so steep slopes never expose trunk bottoms
            if (seg.SegmentKind == TreeBranchKind.Trunk && seg.ParentIndex == 0xFFFF)
            {
                start.Y -= 0.35f;
                r0 *= 1.06f;
            }

            bool isMushroomUmbrella = profile.Species == ProceduralTreeSpecies.AlienSporeUmbrella;
            if (part == BarkBuildPart.Full &&
                tree.ColliderSegmentCount < TreeInstanceState.MaxColliderSegmentsPerTree &&
                (seg.SegmentKind == TreeBranchKind.Trunk ||
                 seg.SegmentKind == TreeBranchKind.ButtressRoot ||
                 seg.SegmentKind == TreeBranchKind.PropRoot ||
                 (isMushroomUmbrella && seg.SegmentKind == TreeBranchKind.PrimaryBough)))
            {
                tree.ColliderSegments[tree.ColliderSegmentCount++] = new TreeBranchSegment
                {
                    Start = new SVector3(start.X, start.Y, start.Z),
                    End = new SVector3(end.X, end.Y, end.Z),
                    StartRadius = r0,
                    EndRadius = r1,
                    Order = seg.Order,
                    SegmentKind = seg.SegmentKind,
                    MaterialKind = seg.MaterialKind,
                    SpeciesId = seg.SpeciesId,
                    ParentIndex = seg.ParentIndex,
                    SplineSeed = seg.SplineSeed
                };
                float rHoriz0 = MathF.Sqrt((start.X * start.X) + (start.Z * start.Z)) + r0;
                float rHoriz1 = MathF.Sqrt((end.X * end.X) + (end.Z * end.Z)) + r1;
                tree.MaxColliderRadiusMeters = MathF.Max(tree.MaxColliderRadiusMeters, MathF.Max(rHoriz0, rHoriz1));
            }

            bool capStart = false;
            bool capEnd = false;
            if (part == BarkBuildPart.StumpBelowKerf)
            {
                float segMinY = MathF.Min(start.Y, end.Y);
                float segMaxY = MathF.Max(start.Y, end.Y);
                if (segMinY >= splitKerfY - 1e-4f) continue;
                if (segMaxY > splitKerfY && MathF.Abs(end.Y - start.Y) > 1e-4f)
                {
                    float tCut = Math.Clamp((splitKerfY - start.Y) / (end.Y - start.Y), 0.0f, 1.0f);
                    GVector3 cutCenter = start.Lerp(end, tCut);
                    float cutR = r0 + ((r1 - r0) * tCut);
                    if (seg.SegmentKind == TreeBranchKind.Trunk)
                    {
                        splitHingeLocal = cutCenter;
                    }
                    if (end.Y >= start.Y)
                    {
                        end = cutCenter;
                        r1 = cutR;
                        capEnd = seg.SegmentKind == TreeBranchKind.Trunk;
                    }
                    else
                    {
                        start = cutCenter;
                        r0 = cutR;
                        capStart = seg.SegmentKind == TreeBranchKind.Trunk;
                    }
                }
            }
            else if (part == BarkBuildPart.UpperAboveKerf)
            {
                float segMinY = MathF.Min(start.Y, end.Y);
                float segMaxY = MathF.Max(start.Y, end.Y);
                if (segMaxY <= splitKerfY + 1e-4f) continue;
                if (segMinY < splitKerfY && MathF.Abs(end.Y - start.Y) > 1e-4f)
                {
                    float tCut = Math.Clamp((splitKerfY - start.Y) / (end.Y - start.Y), 0.0f, 1.0f);
                    GVector3 cutCenter = start.Lerp(end, tCut);
                    float cutR = r0 + ((r1 - r0) * tCut);
                    if (seg.SegmentKind == TreeBranchKind.Trunk)
                    {
                        splitHingeLocal = cutCenter;
                    }
                    if (start.Y <= end.Y)
                    {
                        start = cutCenter;
                        r0 = cutR;
                        capStart = seg.SegmentKind == TreeBranchKind.Trunk;
                    }
                    else
                    {
                        end = cutCenter;
                        r1 = cutR;
                        capEnd = seg.SegmentKind == TreeBranchKind.Trunk;
                    }
                }
            }

            GVector3 delta = end - start;
            float len = delta.Length();
            if (len < 1e-4f) continue;

            int radialSides = seg.SegmentKind switch
            {
                TreeBranchKind.Trunk => isGiantOrAlien ? 12 : 8,
                TreeBranchKind.ButtressRoot or TreeBranchKind.PropRoot => isGiantOrAlien ? 8 : 6,
                TreeBranchKind.PrimaryBough => isGiantOrAlien ? 7 : 6,
                TreeBranchKind.SecondaryLimb => 5,
                _ => 4
            };

            bool trunkKerfHit = seg.SegmentKind == TreeBranchKind.Trunk && tree.HasChopKerf &&
                tree.KerfLocalPos.Y >= MathF.Min(start.Y, end.Y) - 0.50f &&
                tree.KerfLocalPos.Y <= MathF.Max(start.Y, end.Y) + 0.50f;
            int axialSteps = trunkKerfHit ? 4 :
                ((seg.SegmentKind == TreeBranchKind.Trunk && seg.ParentIndex == 0xFFFF) ||
                 (isGiantOrAlien && seg.SegmentKind == TreeBranchKind.ButtressRoot) ? 3 : 1);

            float branchDepth = seg.SegmentKind switch
            {
                TreeBranchKind.Trunk or TreeBranchKind.ButtressRoot => 0.0f,
                TreeBranchKind.PrimaryBough or TreeBranchKind.PropRoot => 1.0f,
                TreeBranchKind.SecondaryLimb => 1.5f,
                TreeBranchKind.HangingTendril => 2.25f, // > 2.1 signals vine shader accent while wind clamps to 2.0
                _ => 2.0f
            };
            float branchPhase = (seg.SplineSeed & 0xFFFF) * (1.0f / 65535.0f);

            GColor segBaseCol = barkBaseCol;
            if (seg.MaterialKind == 1)
            {
                // Crystal / Diamagnetic mineral bark facets
                segBaseCol = barkBaseCol.Lerp(barkHiCol, 0.25f + 0.20f * branchPhase);
            }
            else if (seg.SegmentKind == TreeBranchKind.HangingTendril)
            {
                segBaseCol = profile.IsAlien != 0 && profile.BioluminescenceIntensity > 0.0f
                    ? barkBaseCol.Lerp(bioCol, 0.38f)
                    : barkBaseCol.Lerp(leafTipBlendCol, 0.48f);
                if (part == BarkBuildPart.Full && _vineFoliageAnchorCount < MaxVineAnchorsPerTree)
                {
                    _vineFoliageAnchors[_vineFoliageAnchorCount++] = start.Lerp(end, 0.65f);
                }
            }
            else if (seg.Order >= 2)
            {
                segBaseCol = barkBaseCol.Lerp(barkHiCol, 0.18f);
            }

            GVector3 dir = delta / len;
            GVector3 refUp = MathF.Abs(dir.Y) < 0.92f ? GVector3.Up : GVector3.Forward;
            GVector3 right = refUp.Cross(dir).Normalized();
            GVector3 binorm = dir.Cross(right).Normalized();

            int stride = radialSides + 1;
            int startVert = _scratchVerts.Count;

            for (int step = 0; step <= axialSteps; step++)
            {
                float t = step / (float)axialSteps;
                GVector3 center = start.Lerp(end, t);
                float rBase = r0 + ((r1 - r0) * t);
                float ao = seg.SegmentKind == TreeBranchKind.Trunk
                    ? 0.78f + 0.22f * Math.Clamp(center.Y / MathF.Max(1.0f, tree.VisualHeightMeters), 0.0f, 1.0f)
                    : 0.78f + 0.22f * t;

                float fluteStrength = isGiantOrAlien ? 0.40f : 0.16f;
                float rootFluteWeight = (seg.SegmentKind == TreeBranchKind.Trunk && center.Y < buttressZoneH)
                    ? MathF.Pow(1.0f - Math.Clamp(center.Y / buttressZoneH, 0.0f, 1.0f), 1.35f) * fluteStrength
                    : (seg.SegmentKind == TreeBranchKind.ButtressRoot ? (isGiantOrAlien ? 0.26f : 0.12f) : 0.0f);

                for (int s = 0; s <= radialSides; s++)
                {
                    float u = s / (float)radialSides;
                    float ang = u * MathF.PI * 2.0f;
                    float cosA = MathF.Cos(ang);
                    float sinA = MathF.Sin(ang);
                    GVector3 radDir = (right * cosA + binorm * sinA).Normalized();

                    float fluteWave = MathF.Max(0.0f, MathF.Cos(5.0f * ang + t * 1.4f));
                    float flute = rootFluteWeight > 0.0f
                        ? MathF.Pow(fluteWave, 1.35f) * rootFluteWeight
                        : 0.0f;
                    float rLocal = rBase * (1.0f + flute);
                    float junctionWeight = 0.0f;
                    if (seg.SegmentKind == TreeBranchKind.PrimaryBough || seg.SegmentKind == TreeBranchKind.SecondaryLimb)
                    {
                        junctionWeight = MathF.Max(1.0f - Math.Clamp(t * 3.2f, 0.0f, 1.0f), Math.Clamp((t - 0.72f) * 2.5f, 0.0f, 0.65f));
                    }
                    else if (i < junctionLen && _branchJunctionScratch[i])
                    {
                        junctionWeight = 0.85f * (0.45f + 0.55f * MathF.Sin(t * MathF.PI));
                    }
                    GColor vertCol = new(segBaseCol.R * ao, segBaseCol.G * ao, segBaseCol.B * ao, 1.0f - Math.Clamp(junctionWeight, 0.0f, 0.95f));

                    if (trunkKerfHit)
                    {
                        float dyKerf = MathF.Abs(center.Y - tree.KerfLocalPos.Y);
                        if (dyKerf < 0.44f)
                        {
                            float kerfVertFalloff = 1.0f - (dyKerf / 0.44f);
                            float strikeAng = MathF.Atan2(tree.KerfLocalPos.Z, tree.KerfLocalPos.X);
                            float vertWorldAng = MathF.Atan2(radDir.Z, radDir.X);
                            float angDiff = MathF.Cos(vertWorldAng - strikeAng);
                            float dirMask = Math.Clamp(0.45f + 0.55f * angDiff, 0.15f, 1.0f);
                            float notchDepth = (1.0f - tree.RemainingCrossSection01) * 0.78f * kerfVertFalloff * dirMask;
                            rLocal = MathF.Max(0.04f, rLocal * (1.0f - notchDepth));
                            vertCol = vertCol.Lerp(heartwoodCol, Math.Clamp(notchDepth * 1.45f, 0.0f, 1.0f));
                        }
                    }

                    _scratchVerts.Add(center + radDir * rLocal);
                    _scratchNorms.Add(radDir);
                    _scratchUvs.Add(new GVector2(u, t));
                    _scratchUv2s.Add(new GVector2(branchDepth, branchPhase));
                    _scratchColors.Add(vertCol);
                }
            }

            for (int step = 0; step < axialSteps; step++)
            {
                for (int s = 0; s < radialSides; s++)
                {
                    int i0 = startVert + step * stride + s;
                    int i1 = i0 + 1;
                    int i2 = i0 + stride + 1;
                    int i3 = i0 + stride;
                    EmitQuadCwChecked(i0, i1, i2, i3);
                }
            }

            if (capStart)
            {
                EmitKerfCapFromRing(start, -dir, startVert, radialSides, branchPhase, heartwoodCol);
            }
            if (capEnd)
            {
                EmitKerfCapFromRing(end, dir, startVert + axialSteps * stride, radialSides, branchPhase, heartwoodCol);
            }

            // Synthesize cascading CW-wound catenary hanging vine curtains across all lush/tropical/emergent trees
            if (isTropicalCanopy &&
                emittedCurtainVines < maxCurtainVines &&
                (seg.SegmentKind == TreeBranchKind.PrimaryBough || seg.SegmentKind == TreeBranchKind.SecondaryLimb) &&
                end.Y > 2.8f &&
                (part == BarkBuildPart.Full || part == BarkBuildPart.UpperAboveKerf))
            {
                ulong vineSeed = tree.Genome.Seed ^ (ulong)(i * 7919 + 131);
                float vineChance = Hash01(vineSeed);
                if (vineChance < (isGiantOrAlien ? 0.84f : 0.62f))
                {
                    emittedCurtainVines++;
                    float maxDrop = MathF.Min(end.Y - 1.25f, (isGiantOrAlien ? 16.5f : 7.5f) * (0.48f + 0.52f * Hash01(vineSeed ^ 17UL)));
                    if (maxDrop > 1.2f)
                    {
                        GColor vineBioCol = profile.BioluminescenceIntensity > 0.0f ? bioCol : new GColor(0.16f, 0.88f, 0.68f);
                        GColor vineCol = barkBaseCol.Lerp(leafTipBlendCol, 0.45f).Lerp(vineBioCol, profile.IsAlien != 0 ? 0.42f : 0.22f);
                        EmitHangingVineTendril(end, maxDrop, isGiantOrAlien ? 0.058f : 0.038f, vineSeed, branchPhase, vineCol, recordAnchors: part == BarkBuildPart.Full);
                    }
                }
            }
        }
    }

    private void EmitHangingVineTendril(
        GVector3 anchor,
        float dropLength,
        float baseRadius,
        ulong vineSeed,
        float branchPhase,
        GColor vineCol,
        bool recordAnchors)
    {
        const int vineSteps = 3;
        const int vineSides = 4;
        const int stride = vineSides + 1;

        float swayAngle = Hash01(vineSeed ^ 31UL) * MathF.Tau;
        float swayAmp = 0.25f + 0.45f * Hash01(vineSeed ^ 43UL);
        GVector3 lateralDir = new(MathF.Cos(swayAngle), 0.0f, MathF.Sin(swayAngle));

        int startVert = _scratchVerts.Count;
        for (int step = 0; step <= vineSteps; step++)
        {
            float t = step / (float)vineSteps;
            float arc = MathF.Sin(t * MathF.PI) * swayAmp;
            GVector3 pt = anchor + new GVector3(0.0f, -dropLength * t, 0.0f) + lateralDir * arc;
            float r = MathF.Max(0.012f, baseRadius * (1.0f - 0.58f * t));
            float ao = 0.94f - 0.22f * t;

            if (recordAnchors && step >= 1 && _vineFoliageAnchorCount < MaxVineAnchorsPerTree)
            {
                _vineFoliageAnchors[_vineFoliageAnchorCount++] = pt;
            }

            for (int s = 0; s <= vineSides; s++)
            {
                float u = s / (float)vineSides;
                float ang = u * MathF.Tau;
                GVector3 radDir = new(MathF.Cos(ang), 0.0f, MathF.Sin(ang));
                _scratchVerts.Add(pt + radDir * r);
                _scratchNorms.Add(radDir);
                _scratchUvs.Add(new GVector2(u, t));
                _scratchUv2s.Add(new GVector2(2.25f, branchPhase));
                _scratchColors.Add(new GColor(vineCol.R * ao, vineCol.G * ao, vineCol.B * ao));
            }
        }

        for (int step = 0; step < vineSteps; step++)
        {
            for (int s = 0; s < vineSides; s++)
            {
                int i0 = startVert + step * stride + s;
                int i1 = i0 + 1;
                int i2 = i0 + stride + 1;
                int i3 = i0 + stride;
                EmitQuadCwChecked(i0, i1, i2, i3);
            }
        }
    }

    private void EmitKerfCapFromRing(
        GVector3 capCenter,
        GVector3 capNormal,
        int ringBase,
        int radialSides,
        float branchPhase,
        GColor capColor)
    {
        int centerIdx = _scratchVerts.Count;
        _scratchVerts.Add(capCenter);
        _scratchNorms.Add(capNormal);
        _scratchUvs.Add(new GVector2(0.5f, 0.5f));
        _scratchUv2s.Add(new GVector2(0.0f, branchPhase));
        _scratchColors.Add(capColor);

        int rimStart = _scratchVerts.Count;
        for (int s = 0; s <= radialSides; s++)
        {
            _scratchVerts.Add(_scratchVerts[ringBase + s]);
            _scratchNorms.Add(capNormal);
            _scratchUvs.Add(new GVector2(s / (float)radialSides, 0.5f));
            _scratchUv2s.Add(new GVector2(0.0f, branchPhase));
            _scratchColors.Add(capColor);
        }

        for (int s = 0; s < radialSides; s++)
        {
            EmitTriCwChecked(centerIdx, rimStart + s, rimStart + s + 1, capNormal);
        }
    }

    private void EmitFoliageClustersToMultiMesh(TreeInstanceState tree, in TreeSpeciesGenomeProfile profile, int clusterCount)
    {
        if (clusterCount <= 0)
        {
            tree.LeafMultiMesh.VisibleInstanceCount = 0;
            return;
        }

        GColor leafBase = new(tree.VisualGenome.LeafColorLinear.X, tree.VisualGenome.LeafColorLinear.Y, tree.VisualGenome.LeafColorLinear.Z);
        GColor leafTip = new(tree.VisualGenome.LeafTipColorLinear.X, tree.VisualGenome.LeafTipColorLinear.Y, tree.VisualGenome.LeafTipColorLinear.Z);
        GColor bioCol = profile.BioluminescenceIntensity > 0.0f
            ? new GColor(profile.BioluminescenceColorLinear.X, profile.BioluminescenceColorLinear.Y, profile.BioluminescenceColorLinear.Z)
            : new GColor(0.16f, 0.90f, 0.70f);

        bool isGiantTree = profile.IsGiant != 0 || tree.VisualHeightMeters >= 26.0f;
        bool isAlienOrTropical = isGiantTree || profile.IsAlien != 0
                              || (profile.Species != ProceduralTreeSpecies.WindblownKrummholz
                                  && profile.Species != ProceduralTreeSpecies.AlienCrystalSpire
                                  && tree.VisualHeightMeters >= 10.0f);

        // Reserve slots for vine leaf clusters & understory root-skirt foliage across all lush/tropical/emergent trees
        int vineCardsPerAnchor = isGiantTree ? 2 : 1;
        int skirtTarget = isGiantTree ? 64 : (isAlienOrTropical ? 28 : 0);
        int reservedExtra = isAlienOrTropical ? Math.Min(256, (_vineFoliageAnchorCount * vineCardsPerAnchor) + skirtTarget) : 0;
        int clusterBudget = Math.Max(1, MaxLeafCardsPerTree - reservedExtra);
        int cardsPerCluster = Math.Clamp(clusterBudget / Math.Max(1, clusterCount), 1, isGiantTree ? 5 : 4);
        int cursor = 0;

        for (int c = 0; c < clusterCount && cursor < MaxLeafCardsPerTree; c++)
        {
            ref readonly TreeFoliageCluster cl = ref _foliageScratch[c];
            GVector3 clusterPos = new(cl.Position.X, cl.Position.Y, cl.Position.Z);
            GVector3 outwardN = new(cl.OutwardNormal.X, cl.OutwardNormal.Y, cl.OutwardNormal.Z);
            if (outwardN.LengthSquared() < 1e-5f) outwardN = GVector3.Up;
            else outwardN = outwardN.Normalized();

            float baseCardSize = Math.Clamp(cl.ClusterRadius * (isGiantTree ? 1.92f : 1.62f), 0.85f, isGiantTree ? 9.8f : 6.8f);
            float sunBias = Math.Clamp((outwardN.Y * 0.5f + 0.5f) * 0.65f + cl.ColorVariation01 * 0.35f, 0.0f, 1.0f);
            GColor clusterColor = leafBase.Lerp(leafTip, sunBias);
            if (((cl.ClusterFlags & TreeFoliageClusterFlags.Bioluminescent) != 0 && cl.EmissiveIntensity > 0.0f) ||
                (isAlienOrTropical && cl.ColorVariation01 > 0.55f))
            {
                float bioBlend = cl.EmissiveIntensity > 0.0f ? 0.28f : 0.16f;
                clusterColor = clusterColor.Lerp(bioCol, bioBlend * cl.ColorVariation01);
            }

            float radialShellWeight = Math.Clamp(0.45f + (1.0f - cl.Order * 0.12f) * 0.35f + cl.SubsurfaceTranslucency * 0.20f, 0.30f, 1.0f);

            for (int sub = 0; sub < cardsPerCluster && cursor < MaxLeafCardsPerTree; sub++)
            {
                GVector3 pos = clusterPos;
                GVector3 cardN = outwardN;
                float size = baseCardSize;
                float phase = cl.ColorVariation01;

                if (sub > 0)
                {
                    ulong hSeed = tree.Genome.Seed ^ (ulong)(c * 131 + sub * 37);
                    float u = Hash01(hSeed ^ 1UL);
                    float v = Hash01(hSeed ^ 2UL);
                    float w = Hash01(hSeed ^ 3UL);
                    float theta = u * MathF.Tau;
                    float cosPhi = (v * 2.0f) - 1.0f;
                    float sinPhi = MathF.Sqrt(MathF.Max(0.0f, 1.0f - cosPhi * cosPhi));
                    GVector3 offsetDir = new(sinPhi * MathF.Cos(theta), cosPhi * 0.78f, sinPhi * MathF.Sin(theta));
                    pos += offsetDir * (cl.ClusterRadius * 0.56f * (0.45f + 0.55f * w));
                    cardN = (outwardN * 0.75f + offsetDir * 0.25f).Normalized();
                    size *= 0.82f + 0.34f * w;
                    phase = Hash01(hSeed ^ 4UL);
                }

                GColor col = clusterColor;
                col.A = radialShellWeight;

                var basis = Basis.Identity.Scaled(new GVector3(size, size, size));
                tree.LeafMultiMesh.SetInstanceTransform(cursor, new Transform3D(basis, pos));
                tree.LeafMultiMesh.SetInstanceColor(cursor, col);
                tree.LeafMultiMesh.SetInstanceCustomData(cursor, new GColor(
                    cardN.X * 0.5f + 0.5f,
                    cardN.Y * 0.5f + 0.5f,
                    cardN.Z * 0.5f + 0.5f,
                    phase));
                cursor++;
            }
        }

        // Emit lush bioluminescent-accented vine-frond cards along all hanging vine tendrils
        for (int v = 0; v < _vineFoliageAnchorCount && cursor < MaxLeafCardsPerTree; v++)
        {
            GVector3 baseVPos = _vineFoliageAnchors[v];
            for (int sub = 0; sub < vineCardsPerAnchor && cursor < MaxLeafCardsPerTree; sub++)
            {
                ulong hSeed = tree.Genome.Seed ^ (ulong)(v * 293 + sub * 71 + 51);
                float phase = Hash01(hSeed ^ 9UL);
                float ang = Hash01(hSeed ^ 13UL) * MathF.Tau;
                GVector3 vPos = baseVPos + (sub == 0 ? GVector3.Zero : new GVector3(MathF.Cos(ang) * 0.32f, -0.28f * Hash01(hSeed ^ 15UL), MathF.Sin(ang) * 0.32f));
                float vSize = (isGiantTree ? 1.75f : 1.15f) * (0.75f + 0.55f * Hash01(hSeed ^ 11UL));
                GColor vCol = leafBase.Lerp(leafTip, 0.25f + 0.45f * phase).Lerp(bioCol, 0.22f + 0.22f * phase);
                vCol.A = 0.72f;

                GVector3 vNorm = new GVector3(vPos.X, 0.25f, vPos.Z).Normalized();
                if (vNorm.LengthSquared() < 1e-4f) vNorm = GVector3.Up;

                var basis = Basis.Identity.Scaled(new GVector3(vSize, vSize * 1.30f, vSize));
                tree.LeafMultiMesh.SetInstanceTransform(cursor, new Transform3D(basis, vPos));
                tree.LeafMultiMesh.SetInstanceColor(cursor, vCol);
                tree.LeafMultiMesh.SetInstanceCustomData(cursor, new GColor(
                    vNorm.X * 0.5f + 0.5f,
                    vNorm.Y * 0.5f + 0.5f,
                    vNorm.Z * 0.5f + 0.5f,
                    phase));
                cursor++;
            }
        }

        // Emit dense understory fern-frond & buttress epiphyte skirts around giant / tropical / emergent tree bases & mid-trunks
        if (isAlienOrTropical && cursor < MaxLeafCardsPerTree)
        {
            int skirtCount = Math.Min(skirtTarget, MaxLeafCardsPerTree - cursor);
            float rootRingBase = MathF.Max(1.4f, tree.VisualTrunkRadiusMeters * 1.35f);
            float rootRingMax = MathF.Max(rootRingBase + 2.5f, tree.Genome.RootSpreadMeters * 1.75f);

            for (int u = 0; u < skirtCount && cursor < MaxLeafCardsPerTree; u++)
            {
                ulong hSeed = tree.Genome.Seed ^ (ulong)(u * 409 + 997);
                float ang = Hash01(hSeed ^ 1UL) * MathF.Tau;
                float rFrac = Hash01(hSeed ^ 2UL);
                float yFrac = Hash01(hSeed ^ 3UL);
                float phase = Hash01(hSeed ^ 4UL);

                // Lower 65% forms dense ground-level understory fern/moss collar around buttress roots;
                // upper 35% forms epiphytic bromeliad/moss tufts climbing up the lower-mid trunk
                bool isTrunkEpiphyte = u >= (int)(skirtCount * 0.65f);
                float rad = isTrunkEpiphyte
                    ? tree.VisualTrunkRadiusMeters * (0.95f + 0.35f * rFrac)
                    : rootRingBase + (rootRingMax - rootRingBase) * MathF.Sqrt(rFrac);
                float posY = isTrunkEpiphyte
                    ? MathF.Max(2.2f, tree.VisualHeightMeters * (0.12f + 0.38f * yFrac))
                    : 0.45f + (isGiantTree ? 2.6f : 1.4f) * yFrac;

                GVector3 uPos = new(MathF.Cos(ang) * rad, posY, MathF.Sin(ang) * rad);
                GVector3 uNorm = new GVector3(MathF.Cos(ang) * 0.7f, 0.72f, MathF.Sin(ang) * 0.7f).Normalized();
                float uSize = (isGiantTree ? 2.5f : 1.50f) * (0.72f + 0.56f * Hash01(hSeed ^ 5UL));

                GColor uCol = leafBase.Lerp(leafTip, 0.20f + 0.50f * yFrac).Lerp(bioCol, 0.16f + 0.18f * phase);
                uCol.A = isTrunkEpiphyte ? 0.58f : 0.42f; // Shaded understory radial weight for cool chlorophyll hue-shift

                var basis = Basis.Identity.Scaled(new GVector3(uSize, uSize * 0.85f, uSize));
                tree.LeafMultiMesh.SetInstanceTransform(cursor, new Transform3D(basis, uPos));
                tree.LeafMultiMesh.SetInstanceColor(cursor, uCol);
                tree.LeafMultiMesh.SetInstanceCustomData(cursor, new GColor(
                    uNorm.X * 0.5f + 0.5f,
                    uNorm.Y * 0.5f + 0.5f,
                    uNorm.Z * 0.5f + 0.5f,
                    phase));
                cursor++;
            }
        }

        tree.LeafMultiMesh.VisibleInstanceCount = cursor;
    }

    private void EmitQuadCwChecked(int i0, int i1, int i2, int i3)
    {
        GVector3 outHint = (_scratchNorms[i0] + _scratchNorms[i1] + _scratchNorms[i2] + _scratchNorms[i3]) * 0.25f;
        EmitTriCwChecked(i0, i1, i2, outHint);
        EmitTriCwChecked(i0, i2, i3, outHint);
    }

    private void EmitTriCwChecked(int a, int b, int c, GVector3 outwardHint)
    {
        GVector3 va = _scratchVerts[a];
        GVector3 vb = _scratchVerts[b];
        GVector3 vc = _scratchVerts[c];
        // Godot 4 uses CW front-facing winding: (vb - va) x (vc - va) points OPPOSITE outwardHint.
        if ((vb - va).Cross(vc - va).Dot(outwardHint) > 0.0f)
        {
            (b, c) = (c, b);
        }
        _scratchIndices.Add(a);
        _scratchIndices.Add(b);
        _scratchIndices.Add(c);
    }

    /// <summary>
    /// Zero-allocation (0B GC) horizontal capsule push-out against all standing tree trunks, flared buttress roots,
    /// prop roots, and upright rooted stumps near <paramref name="feetPos"/> across all 14 species.
    /// </summary>
    public void ResolveHeroTrunkCollision(
        ref SVector3 feetPos,
        ref SVector3 vel,
        float heroRadius,
        float heroHeight)
    {
        if (_activeTrees.Count == 0 || heroRadius <= 0.0f || heroHeight <= 0.0f) return;

        float heroBottom = feetPos.Y;
        float heroTop = heroBottom + heroHeight;
        SVector3 heroHalf = new(heroRadius, heroHeight * 0.5f, heroRadius);

        for (int i = 0; i < _activeTrees.Count; i++)
        {
            var tree = _activeTrees[i];
            if (tree.ColliderSegmentCount <= 0) continue;

            float maxTreeRad = MathF.Max(tree.MaxColliderRadiusMeters, MathF.Max(tree.VisualTrunkRadiusMeters, tree.Genome.RootSpreadMeters)) + heroRadius + 2.5f;
            float dxTree = feetPos.X - tree.RootWorldPos.X;
            float dzTree = feetPos.Z - tree.RootWorldPos.Z;
            if ((dxTree * dxTree) + (dzTree * dzTree) > maxTreeRad * maxTreeRad)
                continue;

            float activeHeight = tree.Felled ? tree.StumpTopLocalY : tree.VisualHeightMeters;
            float treeBaseY = tree.RootWorldPos.Y;
            if (heroTop <= treeBaseY - 0.5f || heroBottom >= treeBaseY + activeHeight + 0.5f)
                continue;

            float rootX = tree.RootWorldPos.X;
            float rootZ = tree.RootWorldPos.Z;

            for (int s = 0; s < tree.ColliderSegmentCount; s++)
            {
                ref readonly TreeBranchSegment seg = ref tree.ColliderSegments[s];
                float p0y = treeBaseY + seg.Start.Y;
                float p1y = treeBaseY + seg.End.Y;

                if (tree.Felled)
                {
                    float stumpTopWorld = treeBaseY + tree.StumpTopLocalY;
                    if (MathF.Min(p0y, p1y) >= stumpTopWorld - 0.01f)
                        continue;
                }

                float maxSegR = MathF.Max(seg.StartRadius, seg.EndRadius);
                float segMinY = MathF.Min(p0y, p1y);
                float segMaxY = MathF.Max(p0y, p1y);
                if (tree.Felled)
                {
                    segMaxY = MathF.Min(segMaxY, treeBaseY + tree.StumpTopLocalY);
                }

                if (heroTop <= segMinY - maxSegR + 0.05f || heroBottom >= segMaxY + maxSegR - 0.05f)
                    continue;

                float p0x = rootX + seg.Start.X;
                float p0z = rootZ + seg.Start.Z;
                float p1x = rootX + seg.End.X;
                float p1z = rootZ + seg.End.Z;

                float dxSeg = p1x - p0x;
                float dySeg = p1y - p0y;
                float dzSeg = p1z - p0z;

                float tMin = 0.0f;
                float tMax = 1.0f;
                if (MathF.Abs(dySeg) > 1e-4f)
                {
                    float padY = seg.SegmentKind == TreeBranchKind.Trunk ? 0.0f : maxSegR;
                    float yLo = heroBottom + 0.05f - padY;
                    float yHi = heroTop - 0.05f + padY;
                    if (tree.Felled)
                    {
                        yHi = MathF.Min(yHi, treeBaseY + tree.StumpTopLocalY);
                    }
                    float ta = (yLo - p0y) / dySeg;
                    float tb = (yHi - p0y) / dySeg;
                    tMin = Math.Clamp(MathF.Min(ta, tb), 0.0f, 1.0f);
                    tMax = Math.Clamp(MathF.Max(ta, tb), 0.0f, 1.0f);
                    if (tMin > tMax) continue;
                }

                float lenSqXZ = (dxSeg * dxSeg) + (dzSeg * dzSeg);
                float tBest = lenSqXZ > 1e-6f
                    ? Math.Clamp((((feetPos.X - p0x) * dxSeg) + ((feetPos.Z - p0z) * dzSeg)) / lenSqXZ, tMin, tMax)
                    : tMin;

                // Evaluate closest horizontal point AND endpoints/midpoint so flared bases, swells, and angled roots never clip
                ResolveTrunkSegmentSample(ref feetPos, ref vel, heroRadius, heroHalf, p0x, p0z, dxSeg, dzSeg, seg.StartRadius, seg.EndRadius, tBest);
                if (seg.SegmentKind == TreeBranchKind.Trunk)
                {
                    if (MathF.Abs(tMin - tBest) > 1e-3f)
                        ResolveTrunkSegmentSample(ref feetPos, ref vel, heroRadius, heroHalf, p0x, p0z, dxSeg, dzSeg, seg.StartRadius, seg.EndRadius, tMin);
                    if (MathF.Abs(tMax - tBest) > 1e-3f)
                        ResolveTrunkSegmentSample(ref feetPos, ref vel, heroRadius, heroHalf, p0x, p0z, dxSeg, dzSeg, seg.StartRadius, seg.EndRadius, tMax);
                    float tMid = 0.5f * (tMin + tMax);
                    if (MathF.Abs(tMid - tBest) > 0.08f)
                        ResolveTrunkSegmentSample(ref feetPos, ref vel, heroRadius, heroHalf, p0x, p0z, dxSeg, dzSeg, seg.StartRadius, seg.EndRadius, tMid);
                }
            }
        }
    }

    private void ResolveTrunkSegmentSample(
        ref SVector3 feetPos,
        ref SVector3 vel,
        float heroRadius,
        SVector3 heroHalf,
        float p0x,
        float p0z,
        float dxSeg,
        float dzSeg,
        float r0,
        float r1,
        float t)
    {
        float cx = p0x + (dxSeg * t);
        float cz = p0z + (dzSeg * t);
        float segRadius = r0 + ((r1 - r0) * t);

        float dx = feetPos.X - cx;
        float dz = feetPos.Z - cz;
        float minDist = heroRadius + segRadius;
        float distSq = (dx * dx) + (dz * dz);
        if (distSq >= minDist * minDist)
            return;

        float nx, nz, push;
        if (distSq > 1e-6f)
        {
            float dist = MathF.Sqrt(distSq);
            nx = dx / dist;
            nz = dz / dist;
            push = minDist - dist;
        }
        else
        {
            nx = 1.0f;
            nz = 0.0f;
            push = minDist;
        }

        SVector3 pushed = new(feetPos.X + (nx * push), feetPos.Y, feetPos.Z + (nz * push));
        if (_voxelWorld == null || !AabbVoxelCollider.Overlaps(_voxelWorld, Chimera.Core.Physics.Aabb.FromFeetCenter(pushed, heroHalf)))
        {
            feetPos = pushed;
        }
        else
        {
            // Prevent sloped ground voxels at ankle height from causing silent trunk/mushroom phase-through
            SVector3 steppedPush = new(pushed.X, feetPos.Y + 0.25f, pushed.Z);
            if (!AabbVoxelCollider.Overlaps(_voxelWorld, Chimera.Core.Physics.Aabb.FromFeetCenter(steppedPush, heroHalf)))
            {
                feetPos = steppedPush;
            }
            else
            {
                SVector3 halfPush = new(feetPos.X + (nx * push * 0.5f), feetPos.Y, feetPos.Z + (nz * push * 0.5f));
                if (!AabbVoxelCollider.Overlaps(_voxelWorld, Chimera.Core.Physics.Aabb.FromFeetCenter(halfPush, heroHalf)))
                {
                    feetPos = halfPush;
                }
            }
        }

        float vn = (vel.X * nx) + (vel.Z * nz);
        if (vn < 0.0f)
        {
            vel.X -= nx * vn;
            vel.Z -= nz * vn;
        }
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
            if (tree.Felled || !tree.TreeRootNode.Visible) continue;

            // Coarse distance cull before trunk vertical sampling
            GVector3 toRoot = tree.RootWorldPos - rayOrigin;
            float maxBound = maxReachMeters + tree.VisualHeightMeters + 2.0f;
            if (toRoot.LengthSquared() > maxBound * maxBound) continue;

            float maxH = MathF.Min(5.2f, tree.Genome.TrunkHeightMeters);
            for (float h = 0.35f; h <= maxH; h += 0.35f)
            {
                SVector3 sway = ProceduralTreeGenomeEngine.EvaluateWindDeflection(h, tree.VisualHeightMeters, tree.Genome.WoodStiffnessGpa, sWind);
                GVector3 trunkCenter = tree.RootWorldPos + new GVector3(sway.X, h + sway.Y, sway.Z);
                GVector3 toCenter = trunkCenter - rayOrigin;
                float proj = toCenter.Dot(dirNorm);
                if (proj < 0.25f || proj > bestT) continue;

                GVector3 closestOnRay = rayOrigin + (dirNorm * proj);
                float perpDist = (closestOnRay - trunkCenter).Length();
                float hitRadius = MathF.Max(tree.Genome.TrunkRadiusMeters, tree.VisualTrunkRadiusMeters) + 0.32f;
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

        bool newlyFelled = res.TreeFelled && !hitTree.Felled;
        if (res.CarvedMicroVoxels > 0)
        {
            hitTree.HasChopKerf = true;
            hitTree.KerfLocalPos = bestHitWorld - hitTree.RootWorldPos;
            hitTree.RemainingCrossSection01 = MathF.Min(hitTree.RemainingCrossSection01, res.RemainingTrunkCrossSection01);
            if (!newlyFelled)
            {
                RebuildTreeGeometry(hitTree, rebuildLeaves: false);
            }
            SpawnWoodSplinters(bestHitWorld, res.CarvedMicroVoxels, hitTree.Genome.Seed);
        }

        if (newlyFelled)
        {
            if (!hitTree.HasChopKerf)
            {
                hitTree.HasChopKerf = true;
                hitTree.KerfLocalPos = bestHitWorld - hitTree.RootWorldPos;
            }

            hitTree.Felled = true;
            TreesFelledCount++;

            int detachedVoxels = ProceduralTreeGenomeEngine.SplitTreeConnectedBodies(
                hitTree.Nodes,
                hitTree.NodeCount,
                _detachedScratch,
                out int detachedNodeCount);

            float kerfSplitY = DetermineKerfSplitY(hitTree, _detachedScratch, detachedVoxels > 0 ? detachedNodeCount : 0);
            hitTree.StumpTopLocalY = kerfSplitY;
            SplitBarkAndPivotAtKerf(hitTree, kerfSplitY);

            hitTree.FallAngularVel = 0.45f;
            hitTree.FallAxis = new GVector3(-dirNorm.Z, 0.0f, dirNorm.X).LengthSquared() > 1e-4f
                ? new GVector3(-dirNorm.Z, 0.0f, dirNorm.X).Normalized()
                : new GVector3(0.0f, 0.0f, 1.0f);
            hitTree.LastSentWindVel = GVector2.Zero;
            hitTree.BarkShaderMat.SetShaderParameter(UniformWindVel, GVector2.Zero);
            hitTree.LeafShaderMat.SetShaderParameter(UniformWindVel, GVector2.Zero);
        }

        MaterialId woodMat = hitTree.SpeciesProfile.WoodMaterial != MaterialId.None
            ? hitTree.SpeciesProfile.WoodMaterial
            : MaterialId.WoodOak;
        var woodProps = MaterialRegistry.GetProperties(woodMat);
        struckHardness01 = Math.Clamp((MathF.Log10(MathF.Max(10.0f, woodProps.ShearYield)) - 1.0f) / 4.2f, 0.20f, 0.72f);

        string speciesName = hitTree.SpeciesProfile.Species switch
        {
            ProceduralTreeSpecies.AncientOak => "Ancient Oak",
            ProceduralTreeSpecies.AlpineConifer => "Alpine Conifer",
            ProceduralTreeSpecies.WindblownKrummholz => "Krummholz",
            ProceduralTreeSpecies.GiantRedwood => "Giant Redwood",
            ProceduralTreeSpecies.WeepingWillow => "Weeping Willow",
            ProceduralTreeSpecies.SavannaBaobab => "Savanna Baobab",
            ProceduralTreeSpecies.BanyanStrangler => "Banyan Strangler",
            ProceduralTreeSpecies.SilverBirch => "Silver Birch",
            ProceduralTreeSpecies.AlienCrystalSpire => "Crystal Spire",
            ProceduralTreeSpecies.AlienBioluminescentWillow => "Bioluminescent Willow",
            ProceduralTreeSpecies.AlienSporeUmbrella => "Spore Umbrella",
            ProceduralTreeSpecies.AlienVoidTendril => "Void Tendril",
            ProceduralTreeSpecies.AlienFloatingCanopy => "Floating Canopy",
            ProceduralTreeSpecies.AlienWorldTree => "World Tree",
            _ => "Forest Tree"
        };
        feedback = $"[FOREST] {speciesName} Chop ({actualTipVelocityMs:F1} m/s): carved {res.CarvedMicroVoxels} 12.5cm micro-voxels | Trunk={res.RemainingTrunkCrossSection01 * 100.0f:F0}%{(res.TreeFelled ? " [FELLED!]" : "")}";
        return res.CarvedMicroVoxels > 0 || res.TreeFelled;
    }

    private static float DetermineKerfSplitY(
        TreeInstanceState tree,
        ReadOnlySpan<TreeMicroVoxelNode> detachedNodes,
        int detachedNodeCount)
    {
        float fallbackY = tree.HasChopKerf
            ? tree.KerfLocalPos.Y
            : MathF.Min(1.35f, tree.Genome.TrunkHeightMeters * 0.35f);
        float maxStumpY = MathF.Max(0.45f, tree.Genome.TrunkHeightMeters * 0.55f);

        if (detachedNodeCount > 0)
        {
            float minDetachedY = float.MaxValue;
            for (int i = 0; i < detachedNodeCount; i++)
            {
                ref readonly var node = ref detachedNodes[i];
                if (node.IsFoliage != 0 || node.Brick.IsEmpty) continue;
                for (int sy = 0; sy < MicroVoxelBrick8x8x8.SubDim; sy++)
                {
                    if (!HasAnySubVoxelInSlice(in node.Brick, sy)) continue;
                    float y = node.CellY + (sy * MicroVoxelBrick8x8x8.SubVoxelSizeMeters);
                    if (y < minDetachedY) minDetachedY = y;
                    break;
                }
            }

            if (minDetachedY < float.MaxValue)
            {
                return Math.Clamp(minDetachedY, 0.35f, maxStumpY);
            }
        }

        return Math.Clamp(fallbackY, 0.35f, maxStumpY);
    }

    private static bool HasAnySubVoxelInSlice(in MicroVoxelBrick8x8x8 brick, int sy)
    {
        for (int sz = 0; sz < MicroVoxelBrick8x8x8.SubDim; sz++)
        {
            for (int sx = 0; sx < MicroVoxelBrick8x8x8.SubDim; sx++)
            {
                if (brick.GetSubVoxel(sx, sy, sz))
                    return true;
            }
        }
        return false;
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
        if (spawnCount > 0)
        {
            _hasActiveSplinters = true;
        }
    }

    private void ProcessPendingTreeGroundValidation()
    {
        if (_voxelWorld == null) return;

        while (_pendingVoxelMutations.TryDequeue(out var mut))
        {
            for (int i = 0; i < _activeTrees.Count; i++)
            {
                TreeInstanceState tree = _activeTrees[i];
                int checkRadius = Math.Max(mut.Radius, (int)MathF.Ceiling(tree.VisualTrunkRadiusMeters) + 2);
                if (Math.Abs(tree.SupportVoxelX - mut.X) > checkRadius ||
                    Math.Abs(tree.SupportVoxelZ - mut.Z) > checkRadius ||
                    Math.Abs(tree.SupportVoxelY - mut.Y) > checkRadius + 2)
                {
                    continue;
                }
                CheckAndUprootTreeIfUnsupported(tree);
            }
        }

        if (!_pendingColumnChecks.IsEmpty)
        {
            _columnCheckDedupe.Clear();
            while (_pendingColumnChecks.TryDequeue(out var colKey))
            {
                if (!_columnCheckDedupe.Add(colKey)) continue;
                if (!_chunkTrees.TryGetValue(colKey, out List<TreeInstanceState>? list)) continue;
                for (int i = 0; i < list.Count; i++)
                {
                    CheckAndUprootTreeIfUnsupported(list[i]);
                }
            }
        }
    }

    private void CheckAndUprootTreeIfUnsupported(TreeInstanceState tree)
    {
        if (_voxelWorld == null) return;
        ChunkCoord coord = VoxelWorld.WorldToChunk(tree.SupportVoxelX, tree.SupportVoxelY, tree.SupportVoxelZ, out int lx, out int ly, out int lz);
        if (!_voxelWorld.TryGetChunk(coord, out VoxelChunk? chunk)) return;

        Chimera.Core.Voxels.Voxel support = chunk.GetVoxel(lx, ly, lz);
        if (support.IsSolid && !support.IsFluid) return;

        if (!tree.Felled)
        {
            tree.StumpMesh.ClearSurfaces();
            tree.StumpMeshNode.Visible = false;
            tree.StumpTopLocalY = 0.0f;
            tree.UpperPivotNode.Position = GVector3.Zero;
            tree.UpperPivotNode.Quaternion = GQuaternion.Identity;
            tree.BarkMeshNode.Position = GVector3.Zero;
            tree.LeafMultiMeshNode.Position = GVector3.Zero;

            tree.Felled = true;
            TreesFelledCount++;
            tree.FallAngularVel = 0.65f;
            float fallAng = Hash01(tree.Genome.Seed ^ 0x517CC1B727220A95UL) * MathF.PI * 2.0f;
            tree.FallAxis = new GVector3(MathF.Cos(fallAng), 0.0f, MathF.Sin(fallAng)).Normalized();
            tree.LastSentWindVel = GVector2.Zero;
            tree.BarkShaderMat.SetShaderParameter(UniformWindVel, GVector2.Zero);
            tree.LeafShaderMat.SetShaderParameter(UniformWindVel, GVector2.Zero);
            SpawnWoodSplinters(tree.RootWorldPos, 12, tree.Genome.Seed);
        }
        else if (tree.StumpMeshNode.Visible)
        {
            tree.StumpMesh.ClearSurfaces();
            tree.StumpMeshNode.Visible = false;
            tree.StumpTopLocalY = 0.0f;
        }
    }

    private static float Hash01(ulong z)
    {
        z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9UL;
        z = (z ^ (z >> 27)) * 0x94D049BB133111EBUL;
        z ^= z >> 31;
        return (z >> 40) * (1.0f / 16777216.0f);
    }

    /// <summary>Builds a Godot CW-wound billboard unit quad mesh (zero BoxMesh/QuadMesh mockups).</summary>
    private static ArrayMesh BuildCwUnitQuadMesh(bool centeredY)
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);

        float y0 = centeredY ? -0.5f : 0.0f;
        float y1 = centeredY ? 0.5f : 1.0f;

        GVector3 p0 = new(-0.5f, y0, 0.0f);
        GVector3 p1 = new(0.5f, y0, 0.0f);
        GVector3 p2 = new(0.5f, y1, 0.0f);
        GVector3 p3 = new(-0.5f, y1, 0.0f);

        GVector2 uv0 = new(0.0f, 0.0f);
        GVector2 uv1 = new(1.0f, 0.0f);
        GVector2 uv2 = new(1.0f, 1.0f);
        GVector2 uv3 = new(0.0f, 1.0f);

        st.SetNormal(GVector3.Back);
        st.SetColor(GColor.Color8(255, 255, 255));

        st.SetUV(uv0); st.AddVertex(p0);
        st.SetUV(uv2); st.AddVertex(p2);
        st.SetUV(uv1); st.AddVertex(p1);

        st.SetUV(uv0); st.AddVertex(p0);
        st.SetUV(uv3); st.AddVertex(p3);
        st.SetUV(uv2); st.AddVertex(p2);

        return st.Commit();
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
