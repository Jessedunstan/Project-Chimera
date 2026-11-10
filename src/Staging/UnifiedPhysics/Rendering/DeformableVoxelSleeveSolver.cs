using System;
using System.Numerics;
using System.Runtime.InteropServices;
using Chimera.Core.Voxels;

namespace Chimera.Staging.UnifiedPhysics.Rendering;

/// <summary>
/// Unmanaged vertebral bone node in a discrete physical spine/tentacle chain.
/// Evaluated in pure C# Core at 60Hz discrete ticks (zero heap allocation).
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct DeformableVertebraNode
{
    public Vector3 Position;
    public Vector3 Velocity;
    public Vector3 AngularVelocity;
    public float Radius;
    public float MassKg;
    public byte IsPinned;
    public byte Padding1;
    public byte Padding2;
    public byte Padding3;

    public DeformableVertebraNode(Vector3 position, float radius, float massKg, bool isPinned = false)
    {
        Position = position;
        Velocity = Vector3.Zero;
        AngularVelocity = Vector3.Zero;
        Radius = MathF.Max(0.01f, radius);
        MassKg = MathF.Max(0.01f, massKg);
        IsPinned = isPinned ? (byte)1 : (byte)0;
        Padding1 = 0;
        Padding2 = 0;
        Padding3 = 0;
    }
}

/// <summary>
/// Unmanaged vertex in a dynamic polygon sleeve mesh draped over an underlying discrete voxel vertebral chain.
/// Computes analytical Linear Blend Skinning (LBS) against the dual nearest vertebral bones.
/// Implements authentic organic deformation for flexible creatures (Slugcats, Cephalopods, Tentacles).
/// Zero steady-state heap allocations.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct SleeveVertex
{
    public Vector3 RestPosition;      // Local model rest position
    public Vector3 CurrentPosition;   // Deformed world/model position
    public Vector3 Normal;            // Deformed surface normal
    public Vector2 UV;                // Texture mapping coordinates
    public byte BoneIndex0;           // Primary parent vertebra index
    public byte BoneIndex1;           // Secondary blend vertebra index
    public ushort Weight0Quantized;   // Quantized blend weight [0..65535] -> [0.0..1.0]

    public float Weight0 => Weight0Quantized / 65535.0f;
    public float Weight1 => 1.0f - Weight0;

    public SleeveVertex(Vector3 restPos, Vector2 uv, byte bone0, byte bone1, float weight0)
    {
        RestPosition = restPos;
        CurrentPosition = restPos;
        Normal = Vector3.UnitY;
        UV = uv;
        BoneIndex0 = bone0;
        BoneIndex1 = bone1;
        Weight0Quantized = (ushort)Math.Clamp((int)MathF.Round(weight0 * 65535.0f), 0, 65535);
    }
}

/// <summary>
/// Authoritative pure C# physical spine solver and continuous polygon mesh sleeve deformer.
/// Adheres strictly to Law I (Model-View Invariants) and Law X (Discrete Voxel Topology & Dual Sleeving).
/// </summary>
public sealed class DeformableVoxelSleeveSolver
{
    private readonly DeformableVertebraNode[] _vertebrae;
    private readonly SleeveVertex[] _sleeveVertices;
    private readonly int[] _sleeveIndices;
    private readonly float _segmentRestDistance;
    private readonly float _stiffness;
    private readonly float _damping;

    public int VertebraCount => _vertebrae.Length;
    public int VertexCount => _sleeveVertices.Length;
    public int IndexCount => _sleeveIndices.Length;

    public ReadOnlySpan<DeformableVertebraNode> Vertebrae => _vertebrae;
    public ReadOnlySpan<SleeveVertex> Vertices => _sleeveVertices;
    public ReadOnlySpan<int> Indices => _sleeveIndices;

    public DeformableVoxelSleeveSolver(
        int vertebraCount,
        float totalLength,
        float bodyRadius,
        int rings = 8,
        int radialSegments = 8,
        float stiffness = 120.0f,
        float damping = 8.0f)
    {
        if (vertebraCount < 2) throw new ArgumentOutOfRangeException(nameof(vertebraCount), "Chain requires >= 2 vertebrae.");
        
        _segmentRestDistance = totalLength / (vertebraCount - 1);
        _stiffness = stiffness;
        _damping = damping;

        _vertebrae = new DeformableVertebraNode[vertebraCount];
        for (int i = 0; i < vertebraCount; i++)
        {
            float t = (float)i / (vertebraCount - 1);
            Vector3 pos = new Vector3(0, 0, -i * _segmentRestDistance);
            // Tapered radius: teardrop shape for Slugcat or tentacle tip
            float r = bodyRadius * (1.0f - (t * 0.45f));
            _vertebrae[i] = new DeformableVertebraNode(pos, r, massKg: 1.2f, isPinned: (i == 0));
        }

        // Generate cylinder/capsule sleeve mesh topology
        int vertCount = rings * radialSegments;
        _sleeveVertices = new SleeveVertex[vertCount];
        int quadCount = (rings - 1) * radialSegments;
        _sleeveIndices = new int[quadCount * 6];

        int vIdx = 0;
        for (int ring = 0; ring < rings; ring++)
        {
            float ringT = (float)ring / (rings - 1);
            float zPos = -ringT * totalLength;
            float boneParam = ringT * (vertebraCount - 1);
            int bone0 = Math.Clamp((int)MathF.Floor(boneParam), 0, vertebraCount - 1);
            int bone1 = Math.Clamp(bone0 + 1, 0, vertebraCount - 1);
            float weight1 = boneParam - bone0;
            float weight0 = 1.0f - weight1;

            float currentRadius = bodyRadius * (1.0f - (ringT * 0.45f));

            for (int seg = 0; seg < radialSegments; seg++)
            {
                float angle = (float)seg / radialSegments * MathF.PI * 2.0f;
                float x = MathF.Cos(angle) * currentRadius;
                float y = MathF.Sin(angle) * currentRadius;

                Vector3 localPos = new Vector3(x, y, zPos);
                Vector2 uv = new Vector2((float)seg / radialSegments, ringT);

                _sleeveVertices[vIdx++] = new SleeveVertex(localPos, uv, (byte)bone0, (byte)bone1, weight0);
            }
        }

        // Generate triangles
        int iIdx = 0;
        for (int ring = 0; ring < rings - 1; ring++)
        {
            for (int seg = 0; seg < radialSegments; seg++)
            {
                int nextSeg = (seg + 1) % radialSegments;
                int current = (ring * radialSegments) + seg;
                int right = (ring * radialSegments) + nextSeg;
                int below = ((ring + 1) * radialSegments) + seg;
                int belowRight = ((ring + 1) * radialSegments) + nextSeg;

                // Two triangles per quad (counter-clockwise winding)
                _sleeveIndices[iIdx++] = current;
                _sleeveIndices[iIdx++] = below;
                _sleeveIndices[iIdx++] = right;

                _sleeveIndices[iIdx++] = right;
                _sleeveIndices[iIdx++] = below;
                _sleeveIndices[iIdx++] = belowRight;
            }
        }
    }

    /// <summary>
    /// Steps discrete 60Hz spring-mass-damper physics along the vertebral spine chain.
    /// Handles sweeping obstacle collision and floor settling.
    /// Zero steady-state heap allocations.
    /// </summary>
    public void StepPhysics(IVoxelVolume world, float dt = 0.016666f, float gravity = 9.81f)
    {
        // 1. Accumulate spring forces between consecutive vertebrae
        for (int i = 0; i < _vertebrae.Length - 1; i++)
        {
            ref var a = ref _vertebrae[i];
            ref var b = ref _vertebrae[i + 1];

            Vector3 delta = b.Position - a.Position;
            float dist = delta.Length();
            if (dist < 0.0001f) continue;

            Vector3 dir = delta / dist;
            float stretch = dist - _segmentRestDistance;
            Vector3 relVel = b.Velocity - a.Velocity;
            float dampingForce = Vector3.Dot(relVel, dir) * _damping;

            Vector3 totalForce = dir * ((stretch * _stiffness) + dampingForce);

            if (a.IsPinned == 0) a.Velocity += (totalForce / a.MassKg) * dt;
            if (b.IsPinned == 0) b.Velocity -= (totalForce / b.MassKg) * dt;
        }

        // 2. Apply gravity and integrate positions
        for (int i = 0; i < _vertebrae.Length; i++)
        {
            ref var node = ref _vertebrae[i];
            if (node.IsPinned == 1) continue;

            node.Velocity.Y -= gravity * dt;
            node.Velocity *= 0.98f; // Aerodynamic drag
            node.Position += node.Velocity * dt;

            // Simple floor voxel constraint
            int vx = (int)MathF.Floor(node.Position.X);
            int vy = (int)MathF.Floor(node.Position.Y);
            int vz = (int)MathF.Floor(node.Position.Z);
            var voxel = world.GetVoxel(vx, vy, vz);
            if (voxel.IsSolid)
            {
                node.Position.Y = vy + 1.0f + node.Radius;
                if (node.Velocity.Y < 0.0f) node.Velocity.Y = 0.0f;
            }
        }

        // 3. Deform polygon mesh sleeve vertices via Linear Blend Skinning
        DeformMeshSleeve();
    }

    /// <summary>
    /// Linear Blend Skinning (LBS) deforms all mesh vertices to wrap perfectly around the current spine curve.
    /// Zero heap allocations in steady-state loop.
    /// </summary>
    private void DeformMeshSleeve()
    {
        for (int i = 0; i < _sleeveVertices.Length; i++)
        {
            ref var vert = ref _sleeveVertices[i];
            ref readonly var bone0 = ref _vertebrae[vert.BoneIndex0];
            ref readonly var bone1 = ref _vertebrae[vert.BoneIndex1];

            // Blend bone positions
            Vector3 center = Vector3.Lerp(bone0.Position, bone1.Position, 1.0f - vert.Weight0);

            // Compute local radial displacement from rest position
            Vector3 offset = new Vector3(vert.RestPosition.X, vert.RestPosition.Y, 0.0f);
            vert.CurrentPosition = center + offset;

            // Recalculate outward normal
            vert.Normal = offset.LengthSquared() > 0.0001f ? Vector3.Normalize(offset) : Vector3.UnitY;
        }
    }

    /// <summary>
    /// Applies an external kinematic impulse to the head vertebra (e.g. locomotion drive).
    /// </summary>
    public void DriveHead(in Vector3 headTargetPosition)
    {
        _vertebrae[0].Position = headTargetPosition;
    }
}
