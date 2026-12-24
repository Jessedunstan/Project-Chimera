using System;
using System.Numerics;
using Chimera.Core.Ecology.Neuro;
using Chimera.Core.Presentation;
using Godot;
using GVector3 = Godot.Vector3;

namespace Chimera.Presentation.Godot.Voxel;

/// <summary>
/// UniRig / ChimeraForge .glb Creature Rig Loader with articulated voxel rig fallback.
/// Checks res://assets/forge/creatures/&lt;species&gt;.glb first (Skeleton3D + AnimationPlayer);
/// falls back cleanly to HumanoidVoxelRigNode or SegmentedCreatureVoxelRigNode.
/// </summary>
public static class ForgeCreatureRigLoader
{
    public static Node3D CreateCreatureVisualNode(SpeciesArchetype species, string nodeName, out bool loadedGlb)
    {
        string slug = species.ToString().ToLowerInvariant();
        string resPath = $"res://assets/forge/creatures/{slug}.glb";
        if (ResourceLoader.Exists(resPath))
        {
            var packed = ResourceLoader.Load<PackedScene>(resPath);
            if (packed != null)
            {
                var inst = packed.Instantiate<Node3D>();
                inst.Name = nodeName;
                loadedGlb = true;
                return inst;
            }
        }

        loadedGlb = false;
        if (IsBipedalRig(species))
        {
            return new HumanoidVoxelRigNode { Name = nodeName };
        }
        return new SegmentedCreatureVoxelRigNode { Name = nodeName };
    }

    public static bool IsBipedalRig(SpeciesArchetype species) => species switch
    {
        SpeciesArchetype.Bear or SpeciesArchetype.Wolf or SpeciesArchetype.CaveLizard
            or SpeciesArchetype.FireDrake or SpeciesArchetype.GreatDragon => false,
        _ => true
    };

    public static void UpdateCreatureNode(Node3D node, SpeciesArchetype species, in NeuroAgentState ag, ulong tickCounter, int agentIdx)
    {
        float speed = MathF.Sqrt(ag.Velocity.X * ag.Velocity.X + ag.Velocity.Z * ag.Velocity.Z);
        float phase = (tickCounter * 0.14f) + (agentIdx * 1.1f);
        float swing = speed > 0.12f ? MathF.Sin(phase) * Math.Clamp(speed * 0.35f, 0.15f, 0.75f) : 0f;
        float yaw = speed > 0.12f ? MathF.Atan2(ag.Velocity.X, ag.Velocity.Z) : 0f;

        if (node is HumanoidVoxelRigNode biped)
        {
            var (col, scale) = GetSpeciesColorAndScale(species);
            var rs = new PawnRenderState(
                EntityId: (ulong)(agentIdx + 1),
                Position: new System.Numerics.Vector3(ag.Position.X, ag.Position.Y, ag.Position.Z),
                RotationEuler: new System.Numerics.Vector3(0f, yaw, 0f),
                Scale: scale,
                BaseColor: col,
                BioluminescenceIntensity: 0f,
                StressLevel: ag.Somatic.PainSlider,
                IsInMentalBreak: false,
                LegSwingAngleRad: swing,
                ArmSwingAngleRad: swing * 0.85f,
                IsHumanoid: true);
            biped.UpdateFromRenderState(in rs);
            return;
        }

        if (node is SegmentedCreatureVoxelRigNode seg)
        {
            var (col, scale) = GetSpeciesColorAndScale(species);
            Span<System.Numerics.Vector3> segPositions = stackalloc System.Numerics.Vector3[4];
            Span<float> segRadii = stackalloc float[4];
            float step = 0.65f * scale.Z;
            float dx = MathF.Sin(yaw);
            float dz = MathF.Cos(yaw);
            for (int s = 0; s < 4; s++)
            {
                segPositions[s] = new System.Numerics.Vector3(
                    ag.Position.X - dx * s * step,
                    ag.Position.Y + 0.45f * scale.Y,
                    ag.Position.Z - dz * s * step);
                segRadii[s] = (s == 0 ? 0.52f : (s == 3 ? 0.35f : 0.62f)) * scale.X;
            }
            float stride = MathF.Sin(phase) * 0.35f;
            var rightX = MathF.Cos(yaw) * 0.45f * scale.X;
            var rightZ = -MathF.Sin(yaw) * 0.45f * scale.X;
            var leftFoot = new System.Numerics.Vector3(ag.Position.X - rightX + dx * stride, ag.Position.Y + 0.10f, ag.Position.Z - rightZ + dz * stride);
            var rightFoot = new System.Numerics.Vector3(ag.Position.X + rightX - dx * stride, ag.Position.Y + 0.10f, ag.Position.Z + rightZ - dz * stride);
            seg.UpdateSegmentedTransforms(segPositions, segRadii, leftFoot, rightFoot, new System.Numerics.Vector3(col.X, col.Y, col.Z), false);
            return;
        }

        // Loaded .glb Skeleton3D node
        node.Position = new GVector3(ag.Position.X, ag.Position.Y, ag.Position.Z);
        if (speed > 0.12f)
        {
            node.Rotation = new GVector3(0f, yaw, 0f);
        }
    }

    private static (System.Numerics.Vector4 col, System.Numerics.Vector3 scale) GetSpeciesColorAndScale(SpeciesArchetype species) => species switch
    {
        SpeciesArchetype.Dwarf => (new(0.78f, 0.44f, 0.18f, 1f), new(1.06f, 0.82f, 1.06f)),
        SpeciesArchetype.Elf => (new(0.18f, 0.68f, 0.34f, 1f), new(0.88f, 1.06f, 0.88f)),
        SpeciesArchetype.Goblin => (new(0.42f, 0.62f, 0.22f, 1f), new(0.78f, 0.74f, 0.78f)),
        SpeciesArchetype.Uruk => (new(0.36f, 0.22f, 0.18f, 1f), new(1.22f, 1.16f, 1.22f)),
        SpeciesArchetype.Snaga => (new(0.38f, 0.36f, 0.30f, 1f), new(0.92f, 0.92f, 0.92f)),
        SpeciesArchetype.Giant => (new(0.62f, 0.56f, 0.48f, 1f), new(2.40f, 2.50f, 2.40f)),
        SpeciesArchetype.HillTroll => (new(0.48f, 0.50f, 0.38f, 1f), new(1.75f, 1.80f, 1.75f)),
        SpeciesArchetype.CaveTroll => (new(0.44f, 0.46f, 0.54f, 1f), new(1.85f, 1.90f, 1.85f)),
        SpeciesArchetype.Bear => (new(0.46f, 0.28f, 0.16f, 1f), new(1.35f, 1.25f, 1.45f)),
        SpeciesArchetype.Wolf => (new(0.65f, 0.68f, 0.74f, 1f), new(0.90f, 0.85f, 1.05f)),
        SpeciesArchetype.FireDrake => (new(0.82f, 0.24f, 0.14f, 1f), new(1.85f, 1.55f, 2.10f)),
        SpeciesArchetype.GreatDragon => (new(0.55f, 0.14f, 0.12f, 1f), new(3.10f, 2.60f, 3.40f)),
        _ => (new(0.18f, 0.66f, 0.88f, 1f), new(0.96f, 0.96f, 0.96f))
    };
}
