using System;
using System.Numerics;
using Chimera.Core.Physics;

namespace Chimera.Core.Micro.Anatomy;

public enum VoxelBoneKind : byte
{
    Head = 0,
    Torso = 1,
    LeftArm = 2,
    RightArm = 3,
    LeftLeg = 4,
    RightLeg = 5,
    Count = 6
}

/// <summary>
/// 3D Compound Voxel Rig descriptor for humanoid pawns adhering to the Minecraft/Blockbench box model.
/// Bridges the pure simulation health tree with 3D spatial projectile raycasts and localized combat trauma.
/// Zero-allocation unmanaged struct.
/// </summary>
public struct PawnVoxelRigDescriptor
{
    public const int TotalBones = (int)VoxelBoneKind.Count;

    // Bone AABBs in pawn-local coordinates (Y=0 is pawn feet)
    private static readonly Aabb HeadBox = new(new Vector3(-0.25f, 1.30f, -0.25f), new Vector3(0.25f, 1.80f, 0.25f));
    private static readonly Aabb TorsoBox = new(new Vector3(-0.25f, 0.65f, -0.15f), new Vector3(0.25f, 1.35f, 0.15f));
    private static readonly Aabb LeftArmBox = new(new Vector3(-0.45f, 0.65f, -0.125f), new Vector3(-0.25f, 1.35f, 0.125f));
    private static readonly Aabb RightArmBox = new(new Vector3(0.25f, 0.65f, -0.125f), new Vector3(0.45f, 1.35f, 0.125f));
    private static readonly Aabb LeftLegBox = new(new Vector3(-0.25f, 0.0f, -0.125f), new Vector3(-0.02f, 0.65f, 0.125f));
    private static readonly Aabb RightLegBox = new(new Vector3(0.02f, 0.0f, -0.125f), new Vector3(0.25f, 0.65f, 0.125f));

    public static Aabb GetBoneLocalAabb(VoxelBoneKind bone) => bone switch
    {
        VoxelBoneKind.Head => HeadBox,
        VoxelBoneKind.Torso => TorsoBox,
        VoxelBoneKind.LeftArm => LeftArmBox,
        VoxelBoneKind.RightArm => RightArmBox,
        VoxelBoneKind.LeftLeg => LeftLegBox,
        VoxelBoneKind.RightLeg => RightLegBox,
        _ => TorsoBox
    };

    /// <summary>
    /// Performs localized 3D raycast hit-testing against the pawn's compound voxel rig.
    /// Returns true if a bone was hit, outputting the struck bone, hit distance, and target body part.
    /// Accounts for amputated limbs (severed bones are non-collidable).
    /// </summary>
    public static bool TryRaycastPawnRig(
        Vector3 rayOriginLocal,
        Vector3 rayDirectionNormalized,
        in PawnHealthSet health,
        out VoxelBoneKind hitBone,
        out PawnBodyPartIndex targetPart,
        out float hitDistance)
    {
        hitBone = VoxelBoneKind.Torso;
        targetPart = PawnBodyPartIndex.Torso;
        hitDistance = float.MaxValue;
        bool hasHit = false;

        for (int i = 0; i < TotalBones; i++)
        {
            var bone = (VoxelBoneKind)i;

            // Check if bone is amputated
            if (IsBoneAmputated(bone, in health))
            {
                continue;
            }

            var aabb = GetBoneLocalAabb(bone);
            if (RayIntersectsAabb(rayOriginLocal, rayDirectionNormalized, aabb, out float dist))
            {
                if (dist < hitDistance)
                {
                    hitDistance = dist;
                    hitBone = bone;
                    targetPart = MapBoneToPart(bone, rayOriginLocal + rayDirectionNormalized * dist);
                    hasHit = true;
                }
            }
        }

        return hasHit;
    }

    private static bool IsBoneAmputated(VoxelBoneKind bone, in PawnHealthSet health)
    {
        return bone switch
        {
            VoxelBoneKind.LeftArm => health.GetPartEfficiency(PawnBodyPartIndex.LeftArm) <= 0.0f,
            VoxelBoneKind.RightArm => health.GetPartEfficiency(PawnBodyPartIndex.RightArm) <= 0.0f,
            VoxelBoneKind.LeftLeg => health.GetPartEfficiency(PawnBodyPartIndex.LeftLeg) <= 0.0f,
            VoxelBoneKind.RightLeg => health.GetPartEfficiency(PawnBodyPartIndex.RightLeg) <= 0.0f,
            _ => false
        };
    }

    /// <summary>
    /// Resolves fine organ/part targeting based on localized hit coordinates within the struck bone.
    /// </summary>
    private static PawnBodyPartIndex MapBoneToPart(VoxelBoneKind bone, Vector3 hitPointLocal)
    {
        switch (bone)
        {
            case VoxelBoneKind.Head:
                // Front facial hits vs skull/brain
                if (hitPointLocal.Z > 0.15f)
                {
                    if (hitPointLocal.Y > 1.50f) return hitPointLocal.X < 0 ? PawnBodyPartIndex.LeftEye : PawnBodyPartIndex.RightEye;
                    if (hitPointLocal.Y > 1.45f) return PawnBodyPartIndex.Nose;
                    return PawnBodyPartIndex.Jaw;
                }
                return hitPointLocal.Y > 1.50f ? PawnBodyPartIndex.Brain : PawnBodyPartIndex.Skull;

            case VoxelBoneKind.Torso:
                if (hitPointLocal.Y > 1.0f)
                {
                    return (hitPointLocal.X < 0) ? PawnBodyPartIndex.Heart : PawnBodyPartIndex.RightLung;
                }
                if (hitPointLocal.Y > 0.80f) return PawnBodyPartIndex.Liver;
                return PawnBodyPartIndex.Spine;

            case VoxelBoneKind.LeftArm:
                return hitPointLocal.Y < 0.80f ? PawnBodyPartIndex.LeftHand : PawnBodyPartIndex.LeftArm;

            case VoxelBoneKind.RightArm:
                return hitPointLocal.Y < 0.80f ? PawnBodyPartIndex.RightHand : PawnBodyPartIndex.RightArm;

            case VoxelBoneKind.LeftLeg:
                return hitPointLocal.Y < 0.15f ? PawnBodyPartIndex.LeftFoot : PawnBodyPartIndex.LeftLeg;

            case VoxelBoneKind.RightLeg:
                return hitPointLocal.Y < 0.15f ? PawnBodyPartIndex.RightFoot : PawnBodyPartIndex.RightLeg;

            default:
                return PawnBodyPartIndex.Torso;
        }
    }

    /// <summary>
    /// Fast branchless slab ray-AABB intersection test.
    /// </summary>
    private static bool RayIntersectsAabb(
        Vector3 origin,
        Vector3 dir,
        Aabb aabb,
        out float distance)
    {
        distance = 0.0f;
        float tmin = (aabb.Min.X - origin.X) / dir.X;
        float tmax = (aabb.Max.X - origin.X) / dir.X;
        if (tmin > tmax) (tmin, tmax) = (tmax, tmin);

        float tymin = (aabb.Min.Y - origin.Y) / dir.Y;
        float tymax = (aabb.Max.Y - origin.Y) / dir.Y;
        if (tymin > tymax) (tymin, tymax) = (tymax, tymin);

        if ((tmin > tymax) || (tymin > tmax)) return false;

        if (tymin > tmin) tmin = tymin;
        if (tymax < tmax) tmax = tymax;

        float tzmin = (aabb.Min.Z - origin.Z) / dir.Z;
        float tzmax = (aabb.Max.Z - origin.Z) / dir.Z;
        if (tzmin > tzmax) (tzmin, tzmax) = (tzmax, tzmin);

        if ((tmin > tzmax) || (tzmin > tmax)) return false;

        if (tzmin > tmin) tmin = tzmin;
        if (tzmax < tmax) tmax = tzmax;

        if (tmax < 0) return false;

        distance = tmin >= 0 ? tmin : tmax;
        return true;
    }
}
