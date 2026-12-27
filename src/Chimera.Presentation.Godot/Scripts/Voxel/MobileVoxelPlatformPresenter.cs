using System;
using Godot;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Physics;
using Chimera.Core.Presentation;
using Chimera.Core.Voxels;
using Chimera.Core.Voxels.Mobile;
using Chimera.Presentation.Godot.World;
using SVector3 = System.Numerics.Vector3;

namespace Chimera.Presentation.Godot.Voxel;

/// <summary>
/// Draws a <see cref="MobileVoxelPlatform"/> (a giant crab deck) and the legs of its <see cref="GiantCrabWalker"/>.
/// The deck is the local voxel grid, meshed by the terrain <see cref="GreedyVoxelMesher"/> into <see cref="VoxelChunkNode"/>
/// children of one node that carries the platform pose. It remeshes only when the grid edit counter changes.
/// Also wires passenger stepping (<see cref="MobilePlatformRider"/> / <see cref="AabbVoxelCollider"/>),
/// deck raycasting (<see cref="VoxelRaycast.Cast"/>), and hull overlap queries against <see cref="VoxelWorld"/>.
/// Main thread only.
/// </summary>
public partial class MobileVoxelPlatformPresenter : Node3D
{
    // Leg segment length: two segments reach the walker leg reach (GiantCrabWalker.MaxLegReachRatio).
    private const float SegmentLengthFraction = 0.5f * GiantCrabWalker.MaxLegReachRatio;
    // Leg thickness as a fraction of the leg length (crab leg proportion).
    private const float LegThicknessFraction = 0.07f;
    private const uint UpperLegColor = 0xFF8A3B22; // chitin red-brown, 0xAARRGGBB
    private const uint LowerLegColor = 0xFFB5572E;
    private const uint FootTipColor = 0xFF3A2218;

    private readonly GreedyVoxelMesher _mesher = new();
    private readonly ChunkMeshData _meshData = new();
    private MobileVoxelPlatform? _platform;
    private Material? _terrainMaterial;
    private Node3D _deckRoot = null!;
    private VoxelChunkNode[] _chunkNodes = Array.Empty<VoxelChunkNode>();
    private MeshInstance3D[] _upper = Array.Empty<MeshInstance3D>();
    private MeshInstance3D[] _lower = Array.Empty<MeshInstance3D>();
    private int _meshedVersion = -1;
    private float _segmentLength;

    /// <summary>Authoritative world voxel volume used for platform-vs-world collision and passenger hand-over.</summary>
    public IVoxelVolume? WorldVoxels { get; set; }

    /// <summary>True when the platform hull currently intersects solid voxels in <see cref="WorldVoxels"/>.</summary>
    public bool IsOverlappingWorldTerrain { get; private set; }

    /// <summary>Number of sampled hull points intersecting <see cref="WorldVoxels"/> on the latest update.</summary>
    public int WorldTerrainContactCount { get; private set; }

    /// <summary>Makes the deck and leg nodes. Call once after the node is in the tree.</summary>
    public void Initialize(
        MobileVoxelPlatform platform,
        Material terrainMaterial,
        int legCount,
        float legLength,
        IVoxelVolume? worldVoxels = null)
    {
        _platform = platform;
        _terrainMaterial = terrainMaterial;
        if (worldVoxels != null)
        {
            WorldVoxels = worldVoxels;
        }
        else
        {
            _ = ResolveWorldVoxels();
        }
        _deckRoot = new Node3D { Name = "Deck" };
        AddChild(_deckRoot);

        _chunkNodes = new VoxelChunkNode[platform.ChunkStorageCount];
        for (int i = 0; i < _chunkNodes.Length; i++)
        {
            _chunkNodes[i] = new VoxelChunkNode { Name = $"DeckChunk{i}" };
            _deckRoot.AddChild(_chunkNodes[i]);
        }

        _segmentLength = SegmentLengthFraction * legLength;
        float thickness = LegThicknessFraction * legLength;
        ArrayMesh upperMesh = BuildSegmentMesh(_segmentLength, thickness, UpperLegColor, UpperLegColor);
        ArrayMesh lowerMesh = BuildSegmentMesh(_segmentLength, thickness * 0.75f, LowerLegColor, FootTipColor);
        StandardMaterial3D legMaterial = VoxelToolMeshBuilder.CreateMaterial();
        _upper = new MeshInstance3D[legCount];
        _lower = new MeshInstance3D[legCount];
        for (int i = 0; i < legCount; i++)
        {
            _upper[i] = new MeshInstance3D { Name = $"LegUpper{i}", Mesh = upperMesh, MaterialOverride = legMaterial };
            _lower[i] = new MeshInstance3D { Name = $"LegLower{i}", Mesh = lowerMesh, MaterialOverride = legMaterial };
            AddChild(_upper[i]);
            AddChild(_lower[i]);
        }
        Visible = false;
    }

    /// <summary>Puts the deck at the platform pose; remeshes when the grid changed and checks VoxelWorld hull clearance.</summary>
    public void UpdateDeck()
    {
        var platform = _platform;
        if (platform == null || _terrainMaterial == null) return;

        if (platform.EditVersion != _meshedVersion)
        {
            _meshedVersion = platform.EditVersion;
            for (int i = 0; i < _chunkNodes.Length; i++)
            {
                // Without a volume the mesher reads the chunk alone, in chunk-local coordinates.
                _mesher.GenerateMesh(platform.GetChunkStorage(i), _meshData);
                _chunkNodes[i].UpdateMesh(_meshData, _terrainMaterial);
                // VoxelChunkNode.UpdateMesh clears CollisionShape.Shape; pure-C# MobilePlatformRider handles platform collision.
            }
        }

        var q = platform.Orientation;
        var p = platform.Position;
        _deckRoot.Transform = new Transform3D(new Basis(new Quaternion(q.X, q.Y, q.Z, q.W)), new Vector3(p.X, p.Y, p.Z));

        IVoxelVolume? world = ResolveWorldVoxels();
        if (world != null)
        {
            EvaluateWorldTerrainOverlap(platform, world);
        }
        else
        {
            IsOverlappingWorldTerrain = false;
            WorldTerrainContactCount = 0;
        }
    }

    /// <summary>
    /// Steps a passenger body (Hero, pawn, or crate) against this platform and <see cref="WorldVoxels"/>
    /// via <see cref="MobilePlatformRider"/> and <see cref="AabbVoxelCollider"/> (0B steady-state GC).
    /// </summary>
    public bool TryStepPassenger(ref KinematicBodyState body, in KinematicInput intent, ref MobilePlatformRide ride)
    {
        var platform = _platform;
        if (platform == null) return false;

        IVoxelVolume? world = ResolveWorldVoxels();
        if (world != null)
        {
            return MobilePlatformRider.TryStepOnPlatform(platform, world, ref body, in intent, ref ride);
        }

        if (!MobilePlatformRider.IsNearPlatform(platform, body.Position, AabbVoxelCollider.StepHeight))
        {
            ride.OnDeck = false;
            return false;
        }

        ride.OnDeck = true;
        ride.Left = false;
        MobilePlatformRider.Step(platform, ref body, in intent, intent.Gravity, ref ride.Carried);
        return true;
    }

    /// <summary>
    /// Raycasts this mobile platform deck in local voxel space and verifies the hit is not occluded by solid <see cref="WorldVoxels"/>.
    /// </summary>
    public bool TryRaycastDeck(SVector3 worldOrigin, SVector3 worldDir, float maxDistance, out VoxelRaycastHit hit)
    {
        var platform = _platform;
        if (platform == null)
        {
            hit = VoxelRaycastHit.None;
            return false;
        }

        SVector3 localOrigin = platform.WorldToLocal(worldOrigin);
        SVector3 localDir = platform.WorldDirectionToLocal(worldDir);
        if (!VoxelRaycast.Cast(platform, localOrigin, localDir, maxDistance, out hit))
        {
            return false;
        }

        IVoxelVolume? world = ResolveWorldVoxels();
        if (world != null &&
            VoxelRaycast.Cast(world, worldOrigin, worldDir, maxDistance, out var worldHit) &&
            worldHit.Distance < hit.Distance)
        {
            hit = VoxelRaycastHit.None;
            return false;
        }

        return true;
    }

    private IVoxelVolume? ResolveWorldVoxels()
    {
        if (WorldVoxels != null) return WorldVoxels;
        Node? parent = GetParent();
        if (parent is MainWorld mainWorld && mainWorld.WorldVoxels != null)
        {
            WorldVoxels = mainWorld.WorldVoxels;
            return WorldVoxels;
        }
        var pres = parent?.GetNodeOrNull<VoxelWorldPresentation>("VoxelWorldPresentation");
        if (pres?.VoxelWorldVolume != null)
        {
            WorldVoxels = pres.VoxelWorldVolume;
        }
        return WorldVoxels;
    }

    private void EvaluateWorldTerrainOverlap(MobileVoxelPlatform platform, IVoxelVolume world)
    {
        int contacts = 0;
        ReadOnlySpan<SVector3> localContacts = platform.ContactPointsLocal;
        if (localContacts.Length > 0)
        {
            int stride = Math.Max(1, localContacts.Length / 16);
            var probeHalfExtents = new SVector3(0.25f, 0.25f, 0.25f);
            for (int i = 0; i < localContacts.Length; i += stride)
            {
                SVector3 worldPt = platform.LocalToWorld(localContacts[i]);
                var probeBox = Chimera.Core.Physics.Aabb.FromFeetCenter(worldPt - new SVector3(0f, probeHalfExtents.Y, 0f), probeHalfExtents);
                if (AabbVoxelCollider.Overlaps(world, in probeBox))
                {
                    contacts++;
                }
            }
        }
        else
        {
            SVector3 centerLocal = new SVector3(platform.SizeX * 0.5f, 0f, platform.SizeZ * 0.5f);
            SVector3 half = new SVector3(platform.SizeX * 0.5f, platform.SizeY * 0.5f, platform.SizeZ * 0.5f);
            var box = Chimera.Core.Physics.Aabb.FromFeetCenter(platform.LocalToWorld(centerLocal), half);
            if (AabbVoxelCollider.Overlaps(world, in box))
            {
                contacts = 1;
            }
        }

        WorldTerrainContactCount = contacts;
        IsOverlappingWorldTerrain = contacts > 0;
    }

    /// <summary>Places the leg segments from the published hips and feet (two-bone bend, knee up and out).</summary>
    public void UpdateLegs(in GiantCrabPose pose)
    {
        if (pose.Tick == 0) return;
        Visible = true;
        var body = new Vector3(pose.BodyCenter.X, pose.BodyCenter.Y, pose.BodyCenter.Z);
        int count = Math.Min(pose.LegCount, _upper.Length);
        for (int i = 0; i < count; i++)
        {
            SVector3 h = pose.Hips[i], f = pose.Feet[i];
            var hip = new Vector3(h.X, h.Y, h.Z);
            var foot = new Vector3(f.X, f.Y, f.Z);
            Vector3 toFoot = foot - hip;
            float d = toFoot.Length();
            if (d < 1e-4f) continue;
            Vector3 dir = toFoot / d;
            float reach = MathF.Min(d, 2f * _segmentLength * 0.999f);

            Vector3 outward = new Vector3(hip.X - body.X, 0f, hip.Z - body.Z);
            outward = outward.LengthSquared() > 1e-6f ? outward.Normalized() : Vector3.Right;
            Vector3 bend = Vector3.Up + outward;
            bend -= dir * bend.Dot(dir);
            bend = bend.LengthSquared() > 1e-6f ? bend.Normalized() : Vector3.Up;

            float rise = MathF.Sqrt(MathF.Max(0f, (_segmentLength * _segmentLength) - (0.25f * reach * reach)));
            Vector3 knee = hip + (dir * (0.5f * reach)) + (bend * rise);
            Vector3 end = hip + (dir * reach);
            _upper[i].Transform = SegmentTransform(hip, knee);
            _lower[i].Transform = SegmentTransform(knee, end);
        }
    }

    /// <summary>A transform whose +Y axis goes from <paramref name="a"/> to <paramref name="b"/> (no scale).</summary>
    private static Transform3D SegmentTransform(Vector3 a, Vector3 b)
    {
        Vector3 y = (b - a).Normalized();
        Vector3 helper = MathF.Abs(y.Dot(Vector3.Up)) > 0.95f ? Vector3.Right : Vector3.Up;
        Vector3 x = helper.Cross(y).Normalized();
        Vector3 z = x.Cross(y);
        return new Transform3D(new Basis(x, y, z), a);
    }

    /// <summary>A straight leg segment of micro-voxels along +Y from 0 to <paramref name="length"/>.</summary>
    private static ArrayMesh BuildSegmentMesh(float length, float thickness, uint color, uint tipColor)
    {
        int count = Math.Max(2, (int)MathF.Ceiling(length / thickness));
        float step = length / count;
        var voxels = new ToolMicroVoxel[count];
        for (int k = 0; k < count; k++)
        {
            // The segment tapers to 70% of its thickness at the far end.
            float t = thickness * (1f - (0.3f * k / (count - 1)));
            uint c = k == count - 1 ? tipColor : color;
            voxels[k] = new ToolMicroVoxel(new SVector3(0f, (k + 0.5f) * step, 0f), new SVector3(t, step, t), c, MaterialId.Bone);
        }
        return VoxelToolMeshBuilder.BuildMesh(voxels);
    }
}
