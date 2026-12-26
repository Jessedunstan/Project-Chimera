using System;
using Godot;
using Chimera.Core.Ecology;
using Chimera.Core.Voxels;
using GColor = Godot.Color;
using GVector3 = Godot.Vector3;
using System.Numerics;

namespace Chimera.Presentation.Godot.Voxel;

/// <summary>
/// 3D Compound Voxel Rig for multi-segmented creatures (Lizards, Centipedes, Leviathans)
/// adhering to the Minecraft / Blockbench compound box model.
/// Composed of discrete cubic voxel segments dynamically positioned and oriented by
/// 60Hz discrete Verlet body chunks from Chimera.Core.
/// Includes procedural foot stepping blocks, somatic eye/posture feedback,
/// genetic size/tint scaling, VoxelWorld terrain collision clamping, and chromatic camouflage support.
/// </summary>
public partial class SegmentedCreatureVoxelRigNode : Node3D
{
    public const int MaxRenderSegments = 16;

    private readonly MeshInstance3D[] _segmentMeshes = new MeshInstance3D[MaxRenderSegments];
    private MeshInstance3D _leftEyeMesh = null!;
    private MeshInstance3D _rightEyeMesh = null!;
    private MeshInstance3D _leftFootMesh = null!;
    private MeshInstance3D _rightFootMesh = null!;
    private StandardMaterial3D _skinMaterial = null!;
    private StandardMaterial3D _eyeMaterial = null!;
    private Label3D? _thoughtLabel;

    /// <summary>Optional VoxelWorld reference used to keep segments and procedural feet outside solid blocks.</summary>
    public VoxelWorld? VoxelWorld { get; set; }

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

        // Attach voxel eyes to head segment (Segment_0) so gaze and somatic alertness read clearly
        _leftEyeMesh = new MeshInstance3D
        {
            Name = "LeftEye",
            Mesh = new BoxMesh { Size = new GVector3(0.12f, 0.10f, 0.10f) },
            Position = new GVector3(-0.20f, 0.10f, 0.28f),
            MaterialOverride = _eyeMaterial
        };
        _segmentMeshes[0].AddChild(_leftEyeMesh);

        _rightEyeMesh = new MeshInstance3D
        {
            Name = "RightEye",
            Mesh = new BoxMesh { Size = new GVector3(0.12f, 0.10f, 0.10f) },
            Position = new GVector3(0.20f, 0.10f, 0.28f),
            MaterialOverride = _eyeMaterial
        };
        _segmentMeshes[0].AddChild(_rightEyeMesh);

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
        UpdateSegmentedTransforms(
            chunkPositions,
            chunkRadii,
            leftFootPos,
            rightFootPos,
            skinTintRgb,
            isClimbingWall,
            CreatureVitalityPhase.Foraging,
            geneticScale: 1.0f,
            stress01: 0.0f,
            voxelWorld: VoxelWorld);
    }

    /// <summary>
    /// Updates segment transforms, somatic/ecological posture and eye state, genetic scale/tint,
    /// and VoxelWorld solid-terrain clearance.
    /// </summary>
    public void UpdateSegmentedTransforms(
        ReadOnlySpan<System.Numerics.Vector3> chunkPositions,
        ReadOnlySpan<float> chunkRadii,
        System.Numerics.Vector3 leftFootPos,
        System.Numerics.Vector3 rightFootPos,
        System.Numerics.Vector3 skinTintRgb,
        bool isClimbingWall,
        CreatureVitalityPhase activityPhase,
        float geneticScale = 1.0f,
        float stress01 = 0.0f,
        VoxelWorld? voxelWorld = null)
    {
        var world = voxelWorld ?? VoxelWorld;
        int count = Math.Min(chunkPositions.Length, MaxRenderSegments);
        float gScale = Math.Clamp(geneticScale, 0.4f, 2.5f);
        float stress = Math.Clamp(stress01, 0.0f, 1.0f);

        // Apply genetic + somatic skin tint (chronic stress pales/desaturates skin; hunting deepens hue)
        float tintSatBoost = activityPhase == CreatureVitalityPhase.Hunting ? 1.08f : (activityPhase == CreatureVitalityPhase.Resting ? 0.85f : 1.0f);
        float rCol = Math.Clamp(skinTintRgb.X * tintSatBoost + stress * 0.10f, 0.05f, 1.0f);
        float gCol = Math.Clamp(skinTintRgb.Y * (1.0f - stress * 0.18f), 0.05f, 1.0f);
        float bCol = Math.Clamp(skinTintRgb.Z * (1.0f - stress * 0.12f), 0.05f, 1.0f);
        _skinMaterial.AlbedoColor = new GColor(rCol, gCol, bCol);

        // Somatic eye state (Hunting = intense crimson, Foraging = alert amber, Resting = dim sleepy, Fleeing = wide cyan)
        switch (activityPhase)
        {
            case CreatureVitalityPhase.Hunting:
                _eyeMaterial.Emission = new GColor(1.0f, 0.18f, 0.08f);
                _eyeMaterial.EmissionEnergyMultiplier = 3.2f;
                break;
            case CreatureVitalityPhase.Resting:
                _eyeMaterial.Emission = new GColor(0.35f, 0.42f, 0.48f);
                _eyeMaterial.EmissionEnergyMultiplier = 0.20f;
                break;
            case CreatureVitalityPhase.Fleeing:
                _eyeMaterial.Emission = new GColor(0.45f, 0.92f, 1.0f);
                _eyeMaterial.EmissionEnergyMultiplier = 2.6f;
                break;
            case CreatureVitalityPhase.Foraging:
            default:
                _eyeMaterial.Emission = new GColor(0.95f, 0.62f, 0.16f);
                _eyeMaterial.EmissionEnergyMultiplier = 1.5f;
                break;
        }

        // Posture modifiers by ecological state
        float widthMul = activityPhase == CreatureVitalityPhase.Resting ? 1.08f : (activityPhase == CreatureVitalityPhase.Hunting ? 1.06f : 1.0f);
        float heightMul = activityPhase == CreatureVitalityPhase.Resting ? 0.78f : 1.0f;
        float restSinkY = (activityPhase == CreatureVitalityPhase.Resting && !isClimbingWall) ? -0.07f * gScale : 0.0f;

        for (int i = 0; i < MaxRenderSegments; i++)
        {
            if (i < count)
            {
                _segmentMeshes[i].Visible = true;
                float rawR = i < chunkRadii.Length ? chunkRadii[i] : 0.35f;
                float r = Math.Clamp(rawR * gScale, 0.12f, 1.8f);

                var current = chunkPositions[i] + new System.Numerics.Vector3(0f, restSinkY, 0f);
                if (world != null)
                {
                    current = ClampOutOfSolidVoxel(world, current, r * 0.85f);
                }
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

                _segmentMeshes[i].Scale = new GVector3(r * 2.2f * widthMul, r * 1.8f * heightMul, r * 2.0f);
            }
            else
            {
                _segmentMeshes[i].Visible = false;
            }
        }

        // Procedural feet with solid voxel surface clearance
        _leftFootMesh.Visible = count > 0;
        _rightFootMesh.Visible = count > 0;
        if (count > 0)
        {
            var resolvedLeft = world != null ? ClampOutOfSolidVoxel(world, leftFootPos, 0.08f * gScale) : leftFootPos;
            var resolvedRight = world != null ? ClampOutOfSolidVoxel(world, rightFootPos, 0.08f * gScale) : rightFootPos;
            _leftFootMesh.Position = new GVector3(resolvedLeft.X, resolvedLeft.Y, resolvedLeft.Z);
            _rightFootMesh.Position = new GVector3(resolvedRight.X, resolvedRight.Y, resolvedRight.Z);
            var footScale = new GVector3(gScale, gScale, gScale);
            _leftFootMesh.Scale = footScale;
            _rightFootMesh.Scale = footScale;
        }
    }

    public void UpdateThoughtBubble(string icon, string thoughtText, float moodNormalized, bool isAlert)
    {
        if (_segmentMeshes[0] == null || !_segmentMeshes[0].Visible) return;
        if (_thoughtLabel == null)
        {
            _thoughtLabel = new Label3D
            {
                Name = "SomaticThoughtBubble",
                Billboard = BaseMaterial3D.BillboardModeEnum.Enabled,
                PixelSize = 0.008f,
                FontSize = 24,
                OutlineSize = 4,
                NoDepthTest = false,
                Position = new GVector3(0f, 0.85f, 0f)
            };
            _segmentMeshes[0].AddChild(_thoughtLabel);
        }

        _thoughtLabel.Text = $"{icon} {thoughtText}";
        _thoughtLabel.Modulate = isAlert
            ? new GColor(1.0f, 0.35f, 0.25f)
            : new GColor(0.55f + 0.40f * moodNormalized, 0.72f + 0.24f * moodNormalized, 0.88f);
    }

    private static System.Numerics.Vector3 ClampOutOfSolidVoxel(VoxelWorld world, System.Numerics.Vector3 pos, float clearanceY)
    {
        int bx = (int)MathF.Floor(pos.X);
        int by = (int)MathF.Floor(pos.Y);
        int bz = (int)MathF.Floor(pos.Z);
        if (!world.GetVoxel(bx, by, bz).IsSolid) return pos;

        for (int dy = 1; dy <= 4; dy++)
        {
            if (!world.GetVoxel(bx, by + dy, bz).IsSolid)
            {
                return new System.Numerics.Vector3(pos.X, by + dy + clearanceY, pos.Z);
            }
        }
        return pos;
    }
}
