using System;
using Godot;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Presentation;
using Chimera.Core.Voxels;
using Chimera.Core.Voxels.Mobile;
using SVector3 = System.Numerics.Vector3;

namespace Chimera.Presentation.Godot.Voxel;

/// <summary>
/// Draws a <see cref="MobileVoxelPlatform"/> (a giant crab deck) and the legs of its <see cref="GiantCrabWalker"/>.
/// The deck is the local voxel grid, meshed by the terrain <see cref="GreedyVoxelMesher"/> into <see cref="VoxelChunkNode"/>
/// children of one node that carries the platform pose. It remeshes only when the grid edit counter changes.
/// Each leg is two straight micro-voxel segments (hip to knee, knee to foot) with a two-bone bend.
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

    /// <summary>Makes the deck and leg nodes. Call once after the node is in the tree.</summary>
    public void Initialize(MobileVoxelPlatform platform, Material terrainMaterial, int legCount, float legLength)
    {
        _platform = platform;
        _terrainMaterial = terrainMaterial;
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

    /// <summary>Puts the deck at the platform pose; remeshes when the grid changed.</summary>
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
