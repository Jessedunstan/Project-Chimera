using System;
using Godot;
using GColor = Godot.Color;
using GVector3 = Godot.Vector3;
using System.Numerics;

namespace Chimera.Presentation.Godot.Voxel;

/// <summary>
/// 3D Compound Voxel Rig for multi-segmented creatures (Lizards, Centipedes, Leviathans)
/// adhering to the Minecraft / Blockbench compound box model.
/// Composed of discrete cubic voxel segments dynamically positioned and oriented by
/// 60Hz discrete Verlet body chunks from Chimera.Core.
/// Includes procedural foot stepping blocks and dynamic chromatic camouflage shader support.
/// </summary>
public partial class SegmentedCreatureVoxelRigNode : Node3D
{
    public const int MaxRenderSegments = 16;

    private readonly MeshInstance3D[] _segmentMeshes = new MeshInstance3D[MaxRenderSegments];
    private MeshInstance3D _leftFootMesh = null!;
    private MeshInstance3D _rightFootMesh = null!;
    private StandardMaterial3D _skinMaterial = null!;
    private StandardMaterial3D _eyeMaterial = null!;

    public override void _Ready()
    {
        _skinMaterial = new StandardMaterial3D
        {
            AlbedoColor = new GColor(0.85f, 0.85f, 0.90f), // Default pale lizard skin
            Roughness = 0.6f
        };

        _eyeMaterial = new StandardMaterial3D
        {
            AlbedoColor = new GColor(0.1f, 0.1f, 0.1f),
            EmissionEnabled = true,
            Emission = new GColor(0.9f, 0.2f, 0.1f),
            EmissionEnergyMultiplier = 2.0f
        };

        for (int i = 0; i < MaxRenderSegments; i++)
        {
            var meshInst = new MeshInstance3D
            {
                Name = $"Segment_{i}",
                Mesh = new BoxMesh { Size = new GVector3(0.6f, 0.5f, 0.6f) },
                MaterialOverride = _skinMaterial,
                Visible = false
            };
            AddChild(meshInst);
            _segmentMeshes[i] = meshInst;
        }

        // Left & Right procedural feet
        _leftFootMesh = new MeshInstance3D
        {
            Name = "LeftFoot",
            Mesh = new BoxMesh { Size = new GVector3(0.25f, 0.15f, 0.35f) },
            MaterialOverride = _skinMaterial,
            Visible = false
        };
        AddChild(_leftFootMesh);

        _rightFootMesh = new MeshInstance3D
        {
            Name = "RightFoot",
            Mesh = new BoxMesh { Size = new GVector3(0.25f, 0.15f, 0.35f) },
            MaterialOverride = _skinMaterial,
            Visible = false
        };
        AddChild(_rightFootMesh);
    }

    /// <summary>
    /// Updates segment transforms and orientations from 3D chunk positions and procedural foot contacts.
    /// </summary>
    public void UpdateSegmentedTransforms(
        ReadOnlySpan<System.Numerics.Vector3> chunkPositions,
        ReadOnlySpan<float> chunkRadii,
        System.Numerics.Vector3 leftFootPos,
        System.Numerics.Vector3 rightFootPos,
        System.Numerics.Vector3 skinTintRgb,
        bool isClimbingWall)
    {
        int count = Math.Min(chunkPositions.Length, MaxRenderSegments);

        // Update dynamic skin tint (chromatic camouflage)
        _skinMaterial.AlbedoColor = new GColor(skinTintRgb.X, skinTintRgb.Y, skinTintRgb.Z);

        for (int i = 0; i < MaxRenderSegments; i++)
        {
            if (i < count)
            {
                _segmentMeshes[i].Visible = true;
                var current = chunkPositions[i];
                _segmentMeshes[i].Position = new GVector3(current.X, current.Y, current.Z);

                // Compute segment orientation towards adjacent chunk
                System.Numerics.Vector3 dir;
                if (i == 0 && count > 1)
                {
                    dir = current - chunkPositions[1]; // Head points away from torso
                }
                else if (i > 0)
                {
                    dir = chunkPositions[i - 1] - current; // Segment points toward anterior chunk
                }
                else
                {
                    dir = System.Numerics.Vector3.UnitZ;
                }

                if (dir.LengthSquared() > 1e-4f)
                {
                    float yaw = MathF.Atan2(dir.X, dir.Z);
                    float pitch = -MathF.Asin(Math.Clamp(dir.Y / dir.Length(), -1.0f, 1.0f));
                    _segmentMeshes[i].Rotation = new GVector3(pitch, yaw, 0.0f);
                }

                // Scale segment box by chunk radius
                float r = i < chunkRadii.Length ? chunkRadii[i] : 0.35f;
                _segmentMeshes[i].Scale = new GVector3(r * 2.2f, r * 1.8f, r * 2.0f);
            }
            else
            {
                _segmentMeshes[i].Visible = false;
            }
        }

        // Procedural feet
        _leftFootMesh.Visible = count > 0;
        _rightFootMesh.Visible = count > 0;
        _leftFootMesh.Position = new GVector3(leftFootPos.X, leftFootPos.Y, leftFootPos.Z);
        _rightFootMesh.Position = new GVector3(rightFootPos.X, rightFootPos.Y, rightFootPos.Z);
    }
}
