using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using Godot;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Physics.Destruction;
using Chimera.Core.Presentation;
using Chimera.Core.Voxels;
using SVector3 = System.Numerics.Vector3;

namespace Chimera.Presentation.Godot.World;

/// <summary>
/// Presentation &amp; 60 Hz Simulation Bridge for Brickadia Destruction (<see cref="DynamicClusterCollapseEngine"/>)
/// and Stormforge 3D Mesh Auto-Conversion / Auto-Rigging (<see cref="VoxelAutoConverter"/>).
/// Uses lock-free <see cref="DoubleBufferedSnapshot{T}"/>, 0-byte steady-state GC pools, and Godot 4 CW procedural
/// <see cref="MultiMeshInstance3D"/> rendering (zero BoxMesh/SphereMesh) in TEST SEED 3249654f4f44954.
/// </summary>
public partial class MainWorld
{
    private const int MaxRenderedClusterCells = 2048;
    private const int MaxRenderedDebrisParticles = DebrisParticlePool.DefaultCapacity;
    private const int MaxRenderedRigAnchors = 16;

    private enum ClusterCollapseRequestKind : byte
    {
        SpawnAndBlastArch = 0,
        BlastActive = 1,
        AutoConvertMesh = 2,
        Reset = 3
    }

    private readonly record struct ClusterCollapseRequest(
        ClusterCollapseRequestKind Kind,
        float Param = 0.0f,
        string? Variant = null);

    private sealed class ClusterCollapseSnapshotFrame
    {
        public readonly DynamicVoxelCluster[] Clusters = new DynamicVoxelCluster[DynamicClusterCollapseEngine.MaxClusters];
        public int ClusterCount;
        public readonly ClusterVoxelCell[] Cells = new ClusterVoxelCell[DynamicClusterCollapseEngine.MaxClusterCells];
        public int CellCount;
        public readonly PhysicsJointConstraint[] Joints = new PhysicsJointConstraint[DynamicClusterCollapseEngine.MaxJoints];
        public int JointCount;
        public readonly DebrisParticle[] Debris = new DebrisParticle[DebrisParticlePool.DefaultCapacity];
        public int DebrisCount;
        public VoxelAutoRigSkeleton LastRig;
        public SVector3 LastRigOriginWorld;
        public int BrokenJointCount;
        public int SplitEventCount;
        public bool IsInitialized;
    }

    private readonly DynamicClusterCollapseEngine _clusterCollapseEngine = new();
    private readonly ConcurrentQueue<ClusterCollapseRequest> _pendingClusterCollapseRequests = new();
    private readonly ClusterCollapseSnapshotFrame[] _clusterCollapseBuffers =
    {
        new ClusterCollapseSnapshotFrame(),
        new ClusterCollapseSnapshotFrame()
    };
    private DoubleBufferedSnapshot<ClusterCollapseSnapshotFrame>? _clusterCollapseSnapshotBuffer;
    private int _clusterCollapseBufIdx;
    private bool _clusterCollapseInitialized;
    private VoxelAutoRigSkeleton _lastAutoRigSkeleton;
    private SVector3 _lastAutoRigOriginWorld;

    // Reusable buffers for /autoconvert procedural mesh generation & voxelization (avoid steady-state allocs)
    private readonly VoxelBlueprintVolume _autoConvertBlueprint = new();
    private readonly ClusterVoxelCell[] _autoConvertBoneCellsScratch = new ClusterVoxelCell[512];
    private readonly List<SVector3> _autoConvertVertsScratch = new(256);
    private readonly List<int> _autoConvertTrisScratch = new(512);

    // Main-thread Godot MultiMeshInstance3D renderers (never touched by worker thread)
    private MultiMeshInstance3D? _clusterCollapseMultiMesh;
    private MultiMeshInstance3D? _debrisParticleMultiMesh;
    private MultiMeshInstance3D? _autoRigAnchorMultiMesh;
    private StandardMaterial3D? _clusterMultiMeshMaterial;

    private void InitializeClusterCollapseAndAutoConvert()
    {
        _clusterCollapseEngine.Reset();
        _lastAutoRigSkeleton = default;
        _clusterCollapseSnapshotBuffer ??= new DoubleBufferedSnapshot<ClusterCollapseSnapshotFrame>(_clusterCollapseBuffers[0]);
        PublishClusterCollapseSnapshot();
        _clusterCollapseInitialized = true;

        if (System.Environment.CurrentManagedThreadId == _mainThreadId)
        {
            EnsureClusterCollapseVisuals();
        }
        else
        {
            Callable.From(EnsureClusterCollapseVisuals).CallDeferred();
        }
    }

    private void StepClusterCollapseAndAutoConvert(ulong microTickIndex)
    {
        if (!_clusterCollapseInitialized)
        {
            InitializeClusterCollapseAndAutoConvert();
        }

        DrainClusterCollapseRequests(microTickIndex);

        SVector3 heroFeet, heroHalf;
        lock (_heroInputLock)
        {
            heroFeet = _heroKinematicBody.Position;
            heroHalf = _heroKinematicBody.HalfExtents;
        }

        float seaLevelY = _config.WaterSeaLevelY;
        _clusterCollapseEngine.StepTick(_voxelWorld, seaLevelY, microTickIndex, heroFeet, heroHalf, out SVector3 heroPush);

        if (heroPush.LengthSquared() > 1e-6f)
        {
            lock (_heroInputLock)
            {
                _heroKinematicBody.Position += heroPush;
            }
        }

        PublishClusterCollapseSnapshot();
        if (System.Environment.CurrentManagedThreadId == _mainThreadId)
        {
            RenderClusterCollapseAndAutoConvert();
        }
    }

    private bool TryHandleClusterCollapseCommand(string cmd)
    {
        if (string.IsNullOrWhiteSpace(cmd)) return false;
        string[] parts = cmd.Trim().Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length == 0) return false;

        string verb = parts[0].ToLowerInvariant();
        if (verb == "/collapse")
        {
            string sub = parts.Length >= 2 ? parts[1].ToLowerInvariant() : "arch";
            if (sub == "reset" || sub == "clear")
            {
                _pendingClusterCollapseRequests.Enqueue(new ClusterCollapseRequest(ClusterCollapseRequestKind.Reset));
                _commandChat?.AddLogMessage("[color=#90caf9]🧱 ClusterCollapse:[/color] Cleared dynamic clusters, joints, and debris pool.");
                return true;
            }
            if (sub == "blast")
            {
                float radius = parts.Length >= 3 && float.TryParse(parts[2], out float r) ? Math.Clamp(r, 1.5f, 12.0f) : 4.5f;
                _pendingClusterCollapseRequests.Enqueue(new ClusterCollapseRequest(ClusterCollapseRequestKind.BlastActive, radius));
                _commandChat?.AddLogMessage($"[color=#ff8a65]💥 ClusterCollapse:[/color] Triggered structural blast (R={radius:F1}m) ahead of Hero.");
                return true;
            }

            float blastPower = parts.Length >= 3 && float.TryParse(parts[2], out float p) ? p : 4.0f;
            _pendingClusterCollapseRequests.Enqueue(new ClusterCollapseRequest(ClusterCollapseRequestKind.SpawnAndBlastArch, blastPower));
            _commandChat?.AddLogMessage("[color=#ffb74d]🏚️ ClusterCollapse:[/color] Spawned jointed stone/timber arch & fractured keystones.");
            return true;
        }

        if (verb == "/autoconvert")
        {
            string variant = parts.Length >= 2 ? parts[1].ToLowerInvariant() : "biped";
            _pendingClusterCollapseRequests.Enqueue(new ClusterCollapseRequest(ClusterCollapseRequestKind.AutoConvertMesh, 12.0f, variant));
            _commandChat?.AddLogMessage($"[color=#80cbc4]🦴 AutoConvert:[/color] Voxelizing 3D '{variant}' mesh -> ObbVehicleHullGrid + PCA 7-bone AutoRig.");
            return true;
        }

        return false;
    }

    private void DrainClusterCollapseRequests(ulong microTickIndex)
    {
        while (_pendingClusterCollapseRequests.TryDequeue(out ClusterCollapseRequest req))
        {
            SVector3 heroPos;
            lock (_heroInputLock) heroPos = _heroKinematicBody.Position;

            switch (req.Kind)
            {
                case ClusterCollapseRequestKind.Reset:
                    _clusterCollapseEngine.Reset();
                    _lastAutoRigSkeleton = default;
                    break;

                case ClusterCollapseRequestKind.SpawnAndBlastArch:
                    ExecuteSpawnAndBlastArch(heroPos, Math.Clamp(req.Param, 2.0f, 8.0f), microTickIndex);
                    break;

                case ClusterCollapseRequestKind.BlastActive:
                    SVector3 target = heroPos + new SVector3(0.0f, 1.5f, 5.0f);
                    _clusterCollapseEngine.ApplyBlastDamage(_voxelWorld, target, req.Param, 48000.0f, microTickIndex);
                    break;

                case ClusterCollapseRequestKind.AutoConvertMesh:
                    ExecuteAutoConvertDemo(heroPos, req.Variant ?? "biped", (int)Math.Clamp(req.Param, 6.0f, 20.0f));
                    break;
            }
        }
    }

    private void ExecuteSpawnAndBlastArch(SVector3 heroPos, float blastRadius, ulong microTickIndex)
    {
        int ox = (int)MathF.Floor(heroPos.X) - 4;
        int oz = (int)MathF.Floor(heroPos.Z) + 4;
        int surfY = _stratigraphy != null ? _stratigraphy.GetSurfaceElevation(ox + 4, oz + 1) : (int)MathF.Floor(heroPos.Y);
        int oy = surfY + 1;

        _clusterCollapseEngine.Reset(ox, oy, oz, 10, 7, 4);

        // Ensure ground pad beneath the arch pillars so BFS sees authentic ground-anchor support
        if (_voxelWorld != null)
        {
            for (int x = 0; x < 9; x++)
            {
                for (int z = 0; z < 3; z++)
                {
                    _voxelWorld.SetVoxel(ox + x, oy - 1, oz + z, Chimera.Core.Voxels.Voxel.CreateSolid(MaterialId.RockGranite));
                }
            }
        }

        // Build left/right stone pillars + timber lintel beam + stone battlements in local grid
        for (int y = 0; y < 4; y++)
        {
            for (int z = 0; z < 3; z++)
            {
                _clusterCollapseEngine.SetLocalVoxel(1, y, z, MaterialId.RockGranite);
                _clusterCollapseEngine.SetLocalVoxel(2, y, z, MaterialId.RockGranite);
                _clusterCollapseEngine.SetLocalVoxel(6, y, z, MaterialId.RockGranite);
                _clusterCollapseEngine.SetLocalVoxel(7, y, z, MaterialId.RockGranite);
            }
        }
        for (int x = 1; x <= 7; x++)
        {
            for (int z = 0; z < 3; z++)
            {
                _clusterCollapseEngine.SetLocalVoxel(x, 4, z, MaterialId.WoodOak);
                if (x % 2 == 1) _clusterCollapseEngine.SetLocalVoxel(x, 5, z, MaterialId.RockLimestone);
            }
        }

        // Blast the base of the right pillar to trigger authentic Brickadia connectivity split + debris
        SVector3 blastCenter = new(ox + 6.5f, oy + 1.0f, oz + 1.5f);
        int destroyed = _clusterCollapseEngine.ApplyBlastDamage(_voxelWorld, blastCenter, blastRadius, 62000.0f, microTickIndex);
        _needsRemesh = true;
        _lastMiningFeedback = $"[COLLAPSE] Destroyed {destroyed} blocks; spawned {_clusterCollapseEngine.ActiveClusterCount} rigid clusters, {_clusterCollapseEngine.DebrisPool.ActiveCount} debris.";
    }

    private void ExecuteAutoConvertDemo(SVector3 heroPos, string variant, int resolution)
    {
        BuildProceduralDemoTriangleMesh(variant, _autoConvertVertsScratch, _autoConvertTrisScratch);
        VoxelAutoConverter.ConvertMeshToVoxelBlueprint(
            System.Runtime.InteropServices.CollectionsMarshal.AsSpan(_autoConvertVertsScratch),
            System.Runtime.InteropServices.CollectionsMarshal.AsSpan(_autoConvertTrisScratch),
            variant == "ship" ? MaterialId.WoodOak : MaterialId.MetalSteel,
            resolution,
            fillInterior: true,
            reuseVolume: _autoConvertBlueprint);

        VoxelAutoRigSkeleton skel = VoxelAutoConverter.AutoRigVoxelVolume(_autoConvertBlueprint);
        _lastAutoRigSkeleton = skel;
        var obbHull = _autoConvertBlueprint.ToObbVehicleHullGrid();

        int ox = (int)MathF.Floor(heroPos.X) + 5;
        int oz = (int)MathF.Floor(heroPos.Z) + 4;
        int oy = (_stratigraphy != null ? _stratigraphy.GetSurfaceElevation(ox, oz) : (int)MathF.Floor(heroPos.Y)) + 2;
        SVector3 spawnOrigin = new(ox, oy, oz);
        _lastAutoRigOriginWorld = spawnOrigin;

        _clusterCollapseEngine.Reset(ox, oy, oz, 12, 12, 12);
        Span<int> boneClusterIds = stackalloc int[VoxelAutoRigSkeleton.BoneCount];
        boneClusterIds.Fill(-1);

        var bpCells = _autoConvertBlueprint.ActiveCells;
        for (byte b = 0; b < VoxelAutoRigSkeleton.BoneCount; b++)
        {
            int count = 0;
            for (int i = 0; i < bpCells.Length && count < _autoConvertBoneCellsScratch.Length; i++)
            {
                if (bpCells[i].BoneIndex != b) continue;
                _autoConvertBoneCellsScratch[count++] = new ClusterVoxelCell
                {
                    LocalX = bpCells[i].X,
                    LocalY = bpCells[i].Y,
                    LocalZ = bpCells[i].Z,
                    Material = bpCells[i].Material
                };
            }
            if (count > 0)
            {
                boneClusterIds[b] = _clusterCollapseEngine.SpawnCluster(
                    _autoConvertBoneCellsScratch.AsSpan(0, count),
                    spawnOrigin,
                    SVector3.Zero,
                    isStaticAnchor: b == 0);
            }
        }

        // Wire skeletal PhysicsJointConstraints using PCA SnapAnchorLocal
        for (int b = 1; b < VoxelAutoRigSkeleton.BoneCount; b++)
        {
            RigBoneNode bone = skel.GetBone(b);
            int childCluster = boneClusterIds[b];
            int parentCluster = bone.ParentIndex >= 0 ? boneClusterIds[bone.ParentIndex] : -1;
            if (childCluster < 0 || parentCluster < 0) continue;
            _clusterCollapseEngine.AddJoint(
                childCluster,
                parentCluster,
                bone.RecommendedJoint,
                spawnOrigin + bone.SnapAnchorLocal,
                bone.AxisLocal,
                breakShearForceN: 24000.0f,
                breakImpactImpulseNs: 5500.0f);
        }

        _lastMiningFeedback =
            $"[AUTOCONVERT:{variant}] {bpCells.Length} voxels -> OBB({obbHull.SizeX}x{obbHull.SizeY}x{obbHull.SizeZ}, intact={obbHull.CountIntactVoxels()}) | " +
            $"7-Bone PCA Rig Up=({skel.PrincipalUp.X:F2},{skel.PrincipalUp.Y:F2},{skel.PrincipalUp.Z:F2}) | Joints={_clusterCollapseEngine.ActiveJointCount}";
    }

    private void PublishClusterCollapseSnapshot()
    {
        if (_clusterCollapseSnapshotBuffer == null) return;
        _clusterCollapseBufIdx = 1 - _clusterCollapseBufIdx;
        ClusterCollapseSnapshotFrame frame = _clusterCollapseBuffers[_clusterCollapseBufIdx];

        frame.ClusterCount = _clusterCollapseEngine.CopyActiveClusters(frame.Clusters);
        ReadOnlySpan<ClusterVoxelCell> srcCells = _clusterCollapseEngine.ClusterCells;
        int cellCopy = Math.Min(srcCells.Length, frame.Cells.Length);
        srcCells.Slice(0, cellCopy).CopyTo(frame.Cells);
        frame.CellCount = cellCopy;
        frame.JointCount = _clusterCollapseEngine.CopyActiveJoints(frame.Joints);
        frame.DebrisCount = _clusterCollapseEngine.DebrisPool.CopyActive(frame.Debris);
        frame.LastRig = _lastAutoRigSkeleton;
        frame.LastRigOriginWorld = _lastAutoRigOriginWorld;
        frame.BrokenJointCount = _clusterCollapseEngine.BrokenJointCount;
        frame.SplitEventCount = _clusterCollapseEngine.SplitEventCount;
        frame.IsInitialized = true;

        _clusterCollapseSnapshotBuffer.Publish(frame);
    }

    public void RenderClusterCollapseAndAutoConvert()
    {
        if (_clusterCollapseSnapshotBuffer == null) return;
        EnsureClusterCollapseVisuals();

        ClusterCollapseSnapshotFrame snap = _clusterCollapseSnapshotBuffer.Current;
        if (!snap.IsInitialized) return;

        if (_clusterCollapseMultiMesh?.Multimesh != null)
        {
            var mm = _clusterCollapseMultiMesh.Multimesh;
            int inst = 0;
            for (int c = 0; c < snap.ClusterCount && inst < MaxRenderedClusterCells; c++)
            {
                ref readonly DynamicVoxelCluster cluster = ref snap.Clusters[c];
                Quaternion q = new(cluster.Orientation.X, cluster.Orientation.Y, cluster.Orientation.Z, cluster.Orientation.W);
                Basis rot = new(q);
                Vector3 pos = new(cluster.Position.X, cluster.Position.Y, cluster.Position.Z);

                int end = Math.Min(snap.CellCount, cluster.CellStart + cluster.CellCount);
                for (int k = cluster.CellStart; k < end && inst < MaxRenderedClusterCells; k++)
                {
                    ref readonly ClusterVoxelCell cell = ref snap.Cells[k];
                    Vector3 worldCell = pos + rot * new Vector3(cell.LocalX, cell.LocalY, cell.LocalZ);
                    mm.SetInstanceTransform(inst, new Transform3D(rot, worldCell));
                    SVector3 rgb = VoxelColorPalette.GetBaseColor(cell.Material);
                    mm.SetInstanceColor(inst, new Color(rgb.X, rgb.Y, rgb.Z, 1.0f));
                    inst++;
                }
            }
            mm.VisibleInstanceCount = inst;
        }

        if (_debrisParticleMultiMesh?.Multimesh != null)
        {
            var mm = _debrisParticleMultiMesh.Multimesh;
            int count = Math.Min(snap.DebrisCount, MaxRenderedDebrisParticles);
            for (int i = 0; i < count; i++)
            {
                ref readonly DebrisParticle p = ref snap.Debris[i];
                Quaternion q = new(p.Orientation.X, p.Orientation.Y, p.Orientation.Z, p.Orientation.W);
                Basis b = new Basis(q).Scaled(new Vector3(p.ScaleMeters, p.ScaleMeters, p.ScaleMeters));
                mm.SetInstanceTransform(i, new Transform3D(b, new Vector3(p.Position.X, p.Position.Y, p.Position.Z)));
                SVector3 rgb = VoxelColorPalette.GetBaseColor(p.Material);
                mm.SetInstanceColor(i, new Color(rgb.X, rgb.Y, rgb.Z, 1.0f));
            }
            mm.VisibleInstanceCount = count;
        }

        if (_autoRigAnchorMultiMesh?.Multimesh != null)
        {
            var mm = _autoRigAnchorMultiMesh.Multimesh;
            if (!snap.LastRig.IsValid)
            {
                mm.VisibleInstanceCount = 0;
            }
            else
            {
                for (int b = 0; b < VoxelAutoRigSkeleton.BoneCount; b++)
                {
                    RigBoneNode bone = snap.LastRig.GetBone(b);
                    SVector3 w = snap.LastRigOriginWorld + bone.SnapAnchorLocal;
                    Basis bScale = Basis.Identity.Scaled(new Vector3(0.32f, 0.32f, 0.32f));
                    mm.SetInstanceTransform(b, new Transform3D(bScale, new Vector3(w.X, w.Y, w.Z)));
                    mm.SetInstanceColor(b, b == 0 ? new Color(1.0f, 0.85f, 0.1f) : new Color(0.2f, 0.95f, 0.85f));
                }
                mm.VisibleInstanceCount = VoxelAutoRigSkeleton.BoneCount;
            }
        }
    }

    private void EnsureClusterCollapseVisuals()
    {
        if (_clusterMultiMeshMaterial == null)
        {
            _clusterMultiMeshMaterial = new StandardMaterial3D
            {
                VertexColorUseAsAlbedo = true,
                Roughness = 0.78f,
                CullMode = BaseMaterial3D.CullModeEnum.Back
            };
        }

        ArrayMesh? unitCube = null;
        if (_clusterCollapseMultiMesh == null)
        {
            unitCube ??= BuildProceduralUnitCubeMeshCw();
            _clusterCollapseMultiMesh = CreateMultiMeshNode("DynamicClusterCollapseMultiMesh", unitCube, MaxRenderedClusterCells, _clusterMultiMeshMaterial);
            AddChild(_clusterCollapseMultiMesh);
        }

        if (_debrisParticleMultiMesh == null)
        {
            unitCube ??= BuildProceduralUnitCubeMeshCw();
            _debrisParticleMultiMesh = CreateMultiMeshNode("DebrisParticlePoolMultiMesh", unitCube, MaxRenderedDebrisParticles, _clusterMultiMeshMaterial);
            AddChild(_debrisParticleMultiMesh);
        }

        if (_autoRigAnchorMultiMesh == null)
        {
            unitCube ??= BuildProceduralUnitCubeMeshCw();
            _autoRigAnchorMultiMesh = CreateMultiMeshNode("AutoRigSnapAnchorMultiMesh", unitCube, MaxRenderedRigAnchors, _clusterMultiMeshMaterial);
            AddChild(_autoRigAnchorMultiMesh);
        }
    }

    private static MultiMeshInstance3D CreateMultiMeshNode(string name, ArrayMesh mesh, int maxInstances, Material material)
    {
        var mm = new MultiMesh
        {
            TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
            UseColors = true,
            InstanceCount = maxInstances,
            VisibleInstanceCount = 0,
            Mesh = mesh
        };
        return new MultiMeshInstance3D
        {
            Name = name,
            Multimesh = mm,
            MaterialOverride = material
        };
    }

    private static ArrayMesh BuildProceduralUnitCubeMeshCw()
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);
        EmitProceduralVoxelPrismCw(st, Vector3.Zero, new Vector3(0.5f, 0.5f, 0.5f), Colors.White);
        return st.Commit();
    }

    private static void BuildProceduralDemoTriangleMesh(string variant, List<SVector3> verts, List<int> tris)
    {
        verts.Clear();
        tris.Clear();

        if (variant == "ship")
        {
            AddBoxTriangles(verts, tris, new SVector3(0.0f, 0.6f, 0.0f), new SVector3(1.6f, 0.6f, 4.0f));
            AddBoxTriangles(verts, tris, new SVector3(0.0f, 2.4f, -0.4f), new SVector3(0.25f, 1.8f, 0.25f));
            AddBoxTriangles(verts, tris, new SVector3(0.0f, 2.8f, 0.1f), new SVector3(2.2f, 1.0f, 0.15f));
            return;
        }

        // Default biped / mech torso + head + arms + legs
        AddBoxTriangles(verts, tris, new SVector3(0.0f, 2.4f, 0.0f), new SVector3(0.9f, 0.9f, 0.55f));  // Spine/Torso
        AddBoxTriangles(verts, tris, new SVector3(0.0f, 3.8f, 0.0f), new SVector3(0.55f, 0.55f, 0.55f)); // Head
        AddBoxTriangles(verts, tris, new SVector3(-1.45f, 2.4f, 0.0f), new SVector3(0.5f, 0.9f, 0.45f)); // Left Arm
        AddBoxTriangles(verts, tris, new SVector3(1.45f, 2.4f, 0.0f), new SVector3(0.5f, 0.9f, 0.45f));  // Right Arm
        AddBoxTriangles(verts, tris, new SVector3(-0.5f, 0.8f, 0.0f), new SVector3(0.38f, 0.8f, 0.45f)); // Left Leg
        AddBoxTriangles(verts, tris, new SVector3(0.5f, 0.8f, 0.0f), new SVector3(0.38f, 0.8f, 0.45f));  // Right Leg
    }

    private static void AddBoxTriangles(List<SVector3> verts, List<int> tris, SVector3 center, SVector3 half)
    {
        int b = verts.Count;
        verts.Add(center + new SVector3(-half.X, -half.Y, -half.Z));
        verts.Add(center + new SVector3(half.X, -half.Y, -half.Z));
        verts.Add(center + new SVector3(half.X, half.Y, -half.Z));
        verts.Add(center + new SVector3(-half.X, half.Y, -half.Z));
        verts.Add(center + new SVector3(-half.X, -half.Y, half.Z));
        verts.Add(center + new SVector3(half.X, -half.Y, half.Z));
        verts.Add(center + new SVector3(half.X, half.Y, half.Z));
        verts.Add(center + new SVector3(-half.X, half.Y, half.Z));

        ReadOnlySpan<int> idx = stackalloc int[]
        {
            0, 1, 2, 0, 2, 3,
            4, 6, 5, 4, 7, 6,
            0, 3, 7, 0, 7, 4,
            1, 5, 6, 1, 6, 2,
            3, 2, 6, 3, 6, 7,
            0, 4, 5, 0, 5, 1
        };
        for (int i = 0; i < idx.Length; i++) tris.Add(b + idx[i]);
    }
}
