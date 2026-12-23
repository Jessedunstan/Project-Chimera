using System;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Godot;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Physics;
using Chimera.Core.Physics.Granular;
using Chimera.Core.Voxels;
using Chimera.Core.Voxels.DualContouring;
using GColor = Godot.Color;
using GVector2 = Godot.Vector2;
using GVector3 = Godot.Vector3;
using SVector3 = System.Numerics.Vector3;

namespace Chimera.Presentation.Godot.World;

/// <summary>
/// Phase B Cluster 4 Graduation (UnifiedPhysics &amp; GranularMechanics):
/// Consumes all 7 graduated pure-C# Core types in <see cref="Chimera.Core.Physics"/>:
/// - <see cref="MaterialYieldTensor"/>
/// - <see cref="VoxelPhysicsState"/>
/// - <see cref="UnifiedCellularAutomatonEngine"/>
/// - <see cref="DeformableVoxelSleeveSolver"/>
/// - <see cref="SlopedSurfaceMesher"/>
/// - <see cref="GranularContinuumGrid"/>
/// - <see cref="GranularMeshBridge"/>
/// </summary>
public partial class MainWorld
{
    private const int GraduatedUnifiedDimX = 16;
    private const int GraduatedUnifiedDimY = 12;
    private const int GraduatedUnifiedDimZ = 16;

    private readonly object _graduatedUnifiedLock = new();
    private bool _graduatedUnifiedInitialized;
    private bool _graduatedUnifiedMeshDirty;

    // 1. Unified Cellular Automaton & Sloped Fractional Mesher
    private UnifiedCellularAutomatonEngine? _graduatedCellularEngine;
    private SlopedSurfaceMesher? _graduatedSlopedMesher;
    private UnifiedMeshData? _graduatedUnifiedMesh;

    // 2. Granular Continuum Grid & Dual Contouring Mesh Bridge
    private GranularContinuumGrid? _graduatedGranularGrid;
    private GranularMeshBridge? _graduatedGranularBridge;
    private DualContourMesher? _graduatedDualContourMesher;
    private ChunkMeshData? _graduatedGranularChunkMesh;

    // 3. Deformable Voxel Sleeve Solver & Pre-Allocated Render Buffers (0-byte steady-state GC)
    private DeformableVoxelSleeveSolver? _graduatedSleeveSolver;
    private GVector3[] _graduatedSleevePositions = Array.Empty<GVector3>();
    private GVector3[] _graduatedSleeveNormals = Array.Empty<GVector3>();
    private GVector2[] _graduatedSleeveUvs = Array.Empty<GVector2>();
    private int[] _graduatedSleeveIndices = Array.Empty<int>();

    // Procedural world anchor & telemetry
    private SVector3 _graduatedUnifiedAnchor;
    private ulong _graduatedLastStepTick;
    private float _graduatedLastTotalMassKg;
    private long _graduatedLastStepMicros;
    private int _graduatedLastUnifiedVertexCount;
    private int _graduatedLastGranularVertexCount;

    // Godot Presentation Nodes & RenderingServer RIDs (main thread only)
    private Node3D? _graduatedUnifiedRoot;
    private MeshInstance3D? _graduatedSlopedMeshInstance;
    private MeshInstance3D? _graduatedGranularMeshInstance;
    private MeshInstance3D? _graduatedSleeveMeshInstance;
    private Rid _graduatedSlopedMeshRid;
    private Rid _graduatedGranularMeshRid;
    private Rid _graduatedSleeveMeshRid;
    private StandardMaterial3D? _graduatedSlopedMaterial;
    private StandardMaterial3D? _graduatedSleeveMaterial;
    private StandardMaterial3D? _graduatedGranularFallbackMaterial;

    private readonly global::Godot.Collections.Array _graduatedSlopedArrays = CreateGraduatedMeshArrayBuffer();
    private readonly global::Godot.Collections.Array _graduatedGranularArrays = CreateGraduatedMeshArrayBuffer();
    private readonly global::Godot.Collections.Array _graduatedSleeveArrays = CreateGraduatedMeshArrayBuffer();

    private static global::Godot.Collections.Array CreateGraduatedMeshArrayBuffer()
    {
        var arr = new global::Godot.Collections.Array();
        arr.Resize((int)Mesh.ArrayType.Max);
        return arr;
    }

    /// <summary>Latest total conserved mass (kg) in the graduated unified cellular lattice.</summary>
    public float GraduatedUnifiedTotalMassKg => _graduatedLastTotalMassKg;

    /// <summary>Latest microsecond duration of <see cref="UnifiedCellularAutomatonEngine.Step"/>.</summary>
    public long GraduatedUnifiedLastStepMicros => _graduatedLastStepMicros;

    /// <summary>
    /// Initializes all graduated UnifiedPhysics and GranularMechanics Core simulations
    /// and seeds procedural test reservoirs anchored near the world shelter.
    /// </summary>
    public void InitGraduatedUnifiedPhysics()
    {
        lock (_graduatedUnifiedLock)
        {
            int anchorX = (int)MathF.Floor(_shelterCenterPos.X) + 20;
            int anchorZ = (int)MathF.Floor(_shelterCenterPos.Z) + 12;
            int anchorY = _stratigraphy != null
                ? _stratigraphy.GetSurfaceElevation(anchorX, anchorZ) + 1
                : (int)MathF.Floor(_shelterCenterPos.Y);

            _graduatedUnifiedAnchor = new SVector3(anchorX, anchorY, anchorZ);

            // 1. UnifiedCellularAutomatonEngine + MaterialYieldTensor + VoxelPhysicsState
            _graduatedCellularEngine = new UnifiedCellularAutomatonEngine(
                GraduatedUnifiedDimX,
                GraduatedUnifiedDimY,
                GraduatedUnifiedDimZ);

            MaterialYieldTensor graniteTensor = MaterialYieldTensor.Get(MaterialId.RockGranite);
            MaterialYieldTensor sandTensor = MaterialYieldTensor.Get(MaterialId.SoilSand);
            MaterialYieldTensor waterTensor = MaterialYieldTensor.Get(MaterialId.LiquidWater);

            for (int z = 0; z < GraduatedUnifiedDimZ; z++)
            {
                for (int x = 0; x < GraduatedUnifiedDimX; x++)
                {
                    _graduatedCellularEngine.SetCell(
                        x, 0, z,
                        VoxelPhysicsState.CreateSolid(MaterialId.RockGranite, graniteTensor.DensityKgM3));
                }
            }

            // Grounded pillar + weak sand cantilever shelf that yields under shear into rubble
            for (int y = 1; y <= 4; y++)
            {
                _graduatedCellularEngine.SetCell(
                    2, y, 8,
                    VoxelPhysicsState.CreateSolid(MaterialId.RockGranite, graniteTensor.DensityKgM3));
            }
            for (int x = 3; x <= 6; x++)
            {
                _graduatedCellularEngine.SetCell(
                    x, 4, 8,
                    VoxelPhysicsState.CreateSolid(MaterialId.SoilSand, sandTensor.DensityKgM3));
            }

            // Fractional water & sand reservoirs for sloped surface meshing
            for (int z = 5; z <= 8; z++)
            {
                for (int x = 10; x <= 12; x++)
                {
                    _graduatedCellularEngine.SetCell(
                        x, 5, z,
                        VoxelPhysicsState.CreateFluid(MaterialId.LiquidWater, VoxelPhysicsState.MaxDepth, waterTensor.DensityKgM3));
                }
            }
            _graduatedCellularEngine.SetCell(
                8, 2, 11,
                VoxelPhysicsState.CreateRubble(MaterialId.SoilSand, 6, sandTensor.DensityKgM3 * 0.85f));

            _graduatedSlopedMesher = new SlopedSurfaceMesher();
            _graduatedUnifiedMesh = new UnifiedMeshData();

            // 2. GranularContinuumGrid + GranularMeshBridge + DualContourMesher
            _graduatedGranularGrid = new GranularContinuumGrid(
                GraduatedUnifiedDimX,
                GraduatedUnifiedDimY,
                GraduatedUnifiedDimZ);

            for (int z = 3; z < 13; z++)
            {
                for (int x = 3; x < 13; x++)
                {
                    int height = Math.Max(1, 5 - (Math.Abs(x - 8) + Math.Abs(z - 8)) / 2);
                    for (int y = 0; y < height; y++)
                    {
                        bool isBaseBoulder = y == 0 && ((x + z) & 1) == 0;
                        bool isWetToe = y == 0 && x >= 11;
                        _graduatedGranularGrid.SetCell(x, y, z, new Chimera.Core.Physics.Granular.GranularCellState
                        {
                            MaterialId = (ushort)(isWetToe ? MaterialId.SoilSilt : MaterialId.RockGranite),
                            InternalFrictionAngleDeg = 38,
                            GrainPackingFraction = isWetToe ? (byte)205 : (byte)165,
                            EffectiveStressKPa = isWetToe ? 0.0f : 45.0f,
                            ShearStrainRate = 0.25f,
                            MeanGrainDiameterMm = isBaseBoulder ? 280.0f : 24.0f,
                            CohesionKPa = isWetToe ? 11.5f : 3.5f,
                            Flags = isWetToe
                                ? GranularCellFlags.Liquefied | GranularCellFlags.Active
                                : GranularCellFlags.Active
                        });
                    }
                }
            }

            _graduatedGranularBridge = new GranularMeshBridge(_graduatedGranularGrid);
            _graduatedDualContourMesher = new DualContourMesher(_stratigraphy);
            _graduatedGranularChunkMesh = new ChunkMeshData(initialVertexCapacity: 2048, initialIndexCapacity: 4096);

            // 3. DeformableVoxelSleeveSolver
            _graduatedSleeveSolver = new DeformableVoxelSleeveSolver(
                vertebraCount: 8,
                totalLength: 2.4f,
                bodyRadius: 0.22f,
                rings: 8,
                radialSegments: 8,
                stiffness: 120.0f,
                damping: 8.0f);

            int sleeveVerts = _graduatedSleeveSolver.VertexCount;
            int sleeveIndices = _graduatedSleeveSolver.IndexCount;
            _graduatedSleevePositions = new GVector3[sleeveVerts];
            _graduatedSleeveNormals = new GVector3[sleeveVerts];
            _graduatedSleeveUvs = new GVector2[sleeveVerts];
            _graduatedSleeveIndices = _graduatedSleeveSolver.Indices.ToArray();

            _graduatedLastTotalMassKg = _graduatedCellularEngine.CalculateTotalMassKg();
            _graduatedLastStepTick = 0;
            _graduatedUnifiedMeshDirty = true;
            _graduatedUnifiedInitialized = true;
        }
    }

    /// <summary>
    /// Steps the graduated cellular automaton, granular continuum grid (with periodic seismic sieving),
    /// and deformable voxel sleeve physics at 60Hz with zero steady-state heap allocations.
    /// </summary>
    public void StepGraduatedUnifiedPhysics(ulong microTick)
    {
        if (!_graduatedUnifiedInitialized)
        {
            InitGraduatedUnifiedPhysics();
        }

        lock (_graduatedUnifiedLock)
        {
            if (_graduatedCellularEngine == null ||
                _graduatedGranularGrid == null ||
                _graduatedGranularBridge == null ||
                _graduatedSleeveSolver == null ||
                _graduatedSlopedMesher == null ||
                _graduatedUnifiedMesh == null ||
                _graduatedDualContourMesher == null ||
                _graduatedGranularChunkMesh == null)
            {
                return;
            }

            _graduatedLastStepMicros = _graduatedCellularEngine.Step(UnifiedCellularAutomatonEngine.FixedTimeStep);
            _graduatedLastTotalMassKg = _graduatedCellularEngine.CalculateTotalMassKg();

            // Deterministic seismic tremor pulse every 120 ticks to drive Brazil-nut kinetic sieving
            float vibrationAccel = (microTick % 120) < 15 ? 18.5f : 0.0f;
            _graduatedGranularGrid.Tick(UnifiedCellularAutomatonEngine.FixedTimeStep, vibrationAccel);

            // Drive deformable spine head along deterministic Lissajous path and collide against world/granular volume
            float phase = microTick * 0.05f;
            SVector3 headTarget = new(
                8.0f + MathF.Sin(phase) * 1.8f,
                5.5f + MathF.Cos(phase * 0.5f) * 0.6f,
                8.0f + MathF.Cos(phase) * 1.8f);
            _graduatedSleeveSolver.DriveHead(in headTarget);

            IVoxelVolume collisionVolume = _voxelWorld ?? (IVoxelVolume)_graduatedGranularBridge;
            _graduatedSleeveSolver.StepPhysics(collisionVolume, UnifiedCellularAutomatonEngine.FixedTimeStep);

            // Regenerate pure-C# sloped and Dual-Contoured meshes into pre-allocated buffers (0B steady-state GC)
            _graduatedSlopedMesher.GenerateMesh(_graduatedCellularEngine, _graduatedUnifiedMesh);
            _graduatedGranularBridge.GenerateMesh(_graduatedDualContourMesher, _graduatedGranularChunkMesh);

            _graduatedLastUnifiedVertexCount = _graduatedUnifiedMesh.VertexCount;
            _graduatedLastGranularVertexCount = _graduatedGranularChunkMesh.VertexCount;
            _graduatedLastStepTick = microTick;
            _graduatedUnifiedMeshDirty = true;
        }
    }

    /// <summary>
    /// Uploads graduated sloped cellular terrain, Dual-Contoured granular rubble,
    /// and deformed vertebral sleeve meshes to Godot RenderingServer RIDs on the main thread.
    /// </summary>
    public void RenderGraduatedUnifiedPhysics()
    {
        if (!_graduatedUnifiedInitialized)
        {
            InitGraduatedUnifiedPhysics();
        }

        if (System.Environment.CurrentManagedThreadId != _mainThreadId)
        {
            Callable.From(RenderGraduatedUnifiedPhysics).CallDeferred();
            return;
        }

        EnsureGraduatedUnifiedNodes();

        lock (_graduatedUnifiedLock)
        {
            if (!_graduatedUnifiedMeshDirty && _graduatedSlopedMeshRid.IsValid)
            {
                return;
            }

            if (_graduatedUnifiedRoot != null)
            {
                _graduatedUnifiedRoot.Position = new GVector3(
                    _graduatedUnifiedAnchor.X,
                    _graduatedUnifiedAnchor.Y,
                    _graduatedUnifiedAnchor.Z);
            }

            if (_graduatedUnifiedMesh != null && _graduatedSlopedMeshInstance != null && IsInstanceValid(_graduatedSlopedMeshInstance))
            {
                UploadSlopedUnifiedMesh(_graduatedUnifiedMesh);
            }

            if (_graduatedGranularChunkMesh != null && _graduatedGranularMeshInstance != null && IsInstanceValid(_graduatedGranularMeshInstance))
            {
                UploadGranularDualContourMesh(_graduatedGranularChunkMesh);
            }

            if (_graduatedSleeveSolver != null && _graduatedSleeveMeshInstance != null && IsInstanceValid(_graduatedSleeveMeshInstance))
            {
                UploadDeformableSleeveMesh(_graduatedSleeveSolver);
            }

            _graduatedUnifiedMeshDirty = false;
        }
    }

    private void EnsureGraduatedUnifiedNodes()
    {
        if (_graduatedUnifiedRoot == null || !IsInstanceValid(_graduatedUnifiedRoot))
        {
            _graduatedUnifiedRoot = new Node3D
            {
                Name = "GraduatedUnifiedPhysicsRoot",
                Position = new GVector3(_graduatedUnifiedAnchor.X, _graduatedUnifiedAnchor.Y, _graduatedUnifiedAnchor.Z)
            };
            AddChild(_graduatedUnifiedRoot);
        }

        if (_graduatedSlopedMaterial == null)
        {
            _graduatedSlopedMaterial = new StandardMaterial3D
            {
                VertexColorUseAsAlbedo = true,
                Roughness = 0.72f,
                CullMode = BaseMaterial3D.CullModeEnum.Back
            };
        }

        if (_graduatedSleeveMaterial == null)
        {
            _graduatedSleeveMaterial = new StandardMaterial3D
            {
                AlbedoColor = new GColor(0.86f, 0.74f, 0.62f, 1.0f),
                Roughness = 0.55f,
                CullMode = BaseMaterial3D.CullModeEnum.Disabled
            };
        }

        if (_graduatedGranularFallbackMaterial == null)
        {
            _graduatedGranularFallbackMaterial = new StandardMaterial3D
            {
                VertexColorUseAsAlbedo = true,
                Roughness = 0.85f,
                CullMode = BaseMaterial3D.CullModeEnum.Back
            };
        }

        if (_graduatedSlopedMeshInstance == null || !IsInstanceValid(_graduatedSlopedMeshInstance))
        {
            _graduatedSlopedMeshInstance = new MeshInstance3D
            {
                Name = "GraduatedSlopedCellularMesh",
                Position = GVector3.Zero
            };
            _graduatedUnifiedRoot.AddChild(_graduatedSlopedMeshInstance);
        }

        if (_graduatedGranularMeshInstance == null || !IsInstanceValid(_graduatedGranularMeshInstance))
        {
            _graduatedGranularMeshInstance = new MeshInstance3D
            {
                Name = "GraduatedGranularContinuumMesh",
                Position = new GVector3(GraduatedUnifiedDimX + 2.0f, 0.0f, 0.0f)
            };
            _graduatedUnifiedRoot.AddChild(_graduatedGranularMeshInstance);
        }

        if (_graduatedSleeveMeshInstance == null || !IsInstanceValid(_graduatedSleeveMeshInstance))
        {
            _graduatedSleeveMeshInstance = new MeshInstance3D
            {
                Name = "GraduatedDeformableSleeveMesh",
                Position = new GVector3(GraduatedUnifiedDimX + 2.0f, 0.0f, 0.0f)
            };
            _graduatedUnifiedRoot.AddChild(_graduatedSleeveMeshInstance);
        }
    }

    private void UploadSlopedUnifiedMesh(UnifiedMeshData meshData)
    {
        if (meshData.VertexCount <= 0 || meshData.IndexCount <= 0)
        {
            if (_graduatedSlopedMeshRid.IsValid) RenderingServer.MeshClear(_graduatedSlopedMeshRid);
            RenderingServer.InstanceSetBase(_graduatedSlopedMeshInstance!.GetInstance(), default);
            return;
        }

        if (!_graduatedSlopedMeshRid.IsValid) _graduatedSlopedMeshRid = RenderingServer.MeshCreate();
        else RenderingServer.MeshClear(_graduatedSlopedMeshRid);

        _graduatedSlopedArrays[(int)Mesh.ArrayType.Vertex] = Variant.CreateFrom(AsGodotVectorSpan<SVector3, GVector3>(meshData.VerticesSpan));
        _graduatedSlopedArrays[(int)Mesh.ArrayType.Normal] = Variant.CreateFrom(AsGodotVectorSpan<SVector3, GVector3>(meshData.NormalsSpan));
        _graduatedSlopedArrays[(int)Mesh.ArrayType.Color] = Variant.CreateFrom(AsGodotVectorSpan<System.Numerics.Vector4, GColor>(meshData.ColorsSpan));
        _graduatedSlopedArrays[(int)Mesh.ArrayType.Index] = Variant.CreateFrom(AsGodotVectorSpan<int, int>(meshData.IndicesSpan));

        RenderingServer.MeshAddSurfaceFromArrays(_graduatedSlopedMeshRid, RenderingServer.PrimitiveType.Triangles, _graduatedSlopedArrays);
        ClearGraduatedArraySlots(_graduatedSlopedArrays);

        RenderingServer.InstanceSetBase(_graduatedSlopedMeshInstance!.GetInstance(), _graduatedSlopedMeshRid);
        _graduatedSlopedMeshInstance.MaterialOverride = _graduatedSlopedMaterial;
    }

    private void UploadGranularDualContourMesh(ChunkMeshData chunkMesh)
    {
        if (chunkMesh.VertexCount <= 0 || chunkMesh.IndexCount <= 0)
        {
            if (_graduatedGranularMeshRid.IsValid) RenderingServer.MeshClear(_graduatedGranularMeshRid);
            RenderingServer.InstanceSetBase(_graduatedGranularMeshInstance!.GetInstance(), default);
            return;
        }

        if (!_graduatedGranularMeshRid.IsValid) _graduatedGranularMeshRid = RenderingServer.MeshCreate();
        else RenderingServer.MeshClear(_graduatedGranularMeshRid);

        _graduatedGranularArrays[(int)Mesh.ArrayType.Vertex] = Variant.CreateFrom(AsGodotVectorSpan<SVector3, GVector3>(chunkMesh.VerticesSpan));
        _graduatedGranularArrays[(int)Mesh.ArrayType.Normal] = Variant.CreateFrom(AsGodotVectorSpan<SVector3, GVector3>(chunkMesh.NormalsSpan));
        _graduatedGranularArrays[(int)Mesh.ArrayType.Color] = Variant.CreateFrom(AsGodotVectorSpan<System.Numerics.Vector4, GColor>(chunkMesh.ColorsSpan));
        _graduatedGranularArrays[(int)Mesh.ArrayType.TexUV] = Variant.CreateFrom(AsGodotVectorSpan<System.Numerics.Vector2, GVector2>(chunkMesh.UVsSpan));
        _graduatedGranularArrays[(int)Mesh.ArrayType.TexUV2] = Variant.CreateFrom(AsGodotVectorSpan<System.Numerics.Vector2, GVector2>(chunkMesh.UV2sSpan));
        _graduatedGranularArrays[(int)Mesh.ArrayType.Index] = Variant.CreateFrom(AsGodotVectorSpan<int, int>(chunkMesh.IndicesSpan));

        RenderingServer.MeshAddSurfaceFromArrays(_graduatedGranularMeshRid, RenderingServer.PrimitiveType.Triangles, _graduatedGranularArrays);
        ClearGraduatedArraySlots(_graduatedGranularArrays);

        RenderingServer.InstanceSetBase(_graduatedGranularMeshInstance!.GetInstance(), _graduatedGranularMeshRid);
        _graduatedGranularMeshInstance.MaterialOverride = (Material?)_voxelPresentation?.TerrainMaterial ?? _graduatedGranularFallbackMaterial;
    }

    private void UploadDeformableSleeveMesh(DeformableVoxelSleeveSolver solver)
    {
        ReadOnlySpan<SleeveVertex> verts = solver.Vertices;
        if (verts.Length == 0 || solver.IndexCount == 0)
        {
            if (_graduatedSleeveMeshRid.IsValid) RenderingServer.MeshClear(_graduatedSleeveMeshRid);
            RenderingServer.InstanceSetBase(_graduatedSleeveMeshInstance!.GetInstance(), default);
            return;
        }

        if (_graduatedSleevePositions.Length != verts.Length)
        {
            _graduatedSleevePositions = new GVector3[verts.Length];
            _graduatedSleeveNormals = new GVector3[verts.Length];
            _graduatedSleeveUvs = new GVector2[verts.Length];
        }

        for (int i = 0; i < verts.Length; i++)
        {
            ref readonly SleeveVertex v = ref verts[i];
            _graduatedSleevePositions[i] = new GVector3(v.CurrentPosition.X, v.CurrentPosition.Y, v.CurrentPosition.Z);
            _graduatedSleeveNormals[i] = new GVector3(v.Normal.X, v.Normal.Y, v.Normal.Z);
            _graduatedSleeveUvs[i] = new GVector2(v.UV.X, v.UV.Y);
        }

        if (!_graduatedSleeveMeshRid.IsValid) _graduatedSleeveMeshRid = RenderingServer.MeshCreate();
        else RenderingServer.MeshClear(_graduatedSleeveMeshRid);

        _graduatedSleeveArrays[(int)Mesh.ArrayType.Vertex] = Variant.CreateFrom(_graduatedSleevePositions.AsSpan());
        _graduatedSleeveArrays[(int)Mesh.ArrayType.Normal] = Variant.CreateFrom(_graduatedSleeveNormals.AsSpan());
        _graduatedSleeveArrays[(int)Mesh.ArrayType.TexUV] = Variant.CreateFrom(_graduatedSleeveUvs.AsSpan());
        _graduatedSleeveArrays[(int)Mesh.ArrayType.Index] = Variant.CreateFrom(_graduatedSleeveIndices.AsSpan());

        RenderingServer.MeshAddSurfaceFromArrays(_graduatedSleeveMeshRid, RenderingServer.PrimitiveType.Triangles, _graduatedSleeveArrays);
        ClearGraduatedArraySlots(_graduatedSleeveArrays);

        RenderingServer.InstanceSetBase(_graduatedSleeveMeshInstance!.GetInstance(), _graduatedSleeveMeshRid);
        _graduatedSleeveMeshInstance.MaterialOverride = _graduatedSleeveMaterial;
    }

    private static void ClearGraduatedArraySlots(global::Godot.Collections.Array arrays)
    {
        arrays[(int)Mesh.ArrayType.Vertex] = default;
        arrays[(int)Mesh.ArrayType.Normal] = default;
        arrays[(int)Mesh.ArrayType.Color] = default;
        arrays[(int)Mesh.ArrayType.TexUV] = default;
        arrays[(int)Mesh.ArrayType.TexUV2] = default;
        arrays[(int)Mesh.ArrayType.Index] = default;
    }

    private static Span<TTo> AsGodotVectorSpan<TFrom, TTo>(ReadOnlySpan<TFrom> raw)
        where TFrom : struct
        where TTo : struct
    {
        if (Unsafe.SizeOf<TFrom>() != Unsafe.SizeOf<TTo>())
        {
            throw new InvalidOperationException($"{typeof(TFrom).Name} and {typeof(TTo).Name} differ in byte size.");
        }
        return MemoryMarshal.Cast<TFrom, TTo>(MemoryMarshal.CreateSpan(ref MemoryMarshal.GetReference(raw), raw.Length));
    }
}
