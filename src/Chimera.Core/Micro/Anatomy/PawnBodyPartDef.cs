using System;
using System.Numerics;

namespace Chimera.Core.Micro.Anatomy;

/// <summary>
/// Indices for canonical humanoid body parts based on RimWorld's BodyDef hierarchy.
/// Blittable integer mapping for O(1) unmanaged array access.
/// </summary>
public enum PawnBodyPartIndex : byte
{
    Torso = 0,
    Spine = 1,
    Ribcage = 2,
    Neck = 3,
    Head = 4,
    Skull = 5,
    Brain = 6,
    LeftEye = 7,
    RightEye = 8,
    LeftEar = 9,
    RightEar = 10,
    Nose = 11,
    Jaw = 12,
    Heart = 13,
    LeftLung = 14,
    RightLung = 15,
    Liver = 16,
    Stomach = 17,
    LeftKidney = 18,
    RightKidney = 19,
    LeftClavicle = 20,
    LeftArm = 21,
    LeftHand = 22,
    RightClavicle = 23,
    RightArm = 24,
    RightHand = 25,
    Pelvis = 26,
    LeftLeg = 27,
    LeftFoot = 28,
    RightLeg = 29,
    RightFoot = 30,
    Count = 31
}

/// <summary>
/// Unmanaged metadata describing a single body part in the hierarchy.
/// </summary>
public readonly struct BodyPartInfo
{
    public PawnBodyPartIndex Index { get; init; }
    public sbyte ParentIndex { get; init; } // -1 for root (Torso)
    public float MaxHp { get; init; }
    public bool IsVital { get; init; }     // Destruction causes immediate death
    public Vector3 LocalBoxCenter { get; init; }
    public Vector3 LocalBoxSize { get; init; }

    public BodyPartInfo(
        PawnBodyPartIndex index,
        sbyte parentIndex,
        float maxHp,
        bool isVital,
        Vector3 localCenter,
        Vector3 localSize)
    {
        Index = index;
        ParentIndex = parentIndex;
        MaxHp = maxHp;
        IsVital = isVital;
        LocalBoxCenter = localCenter;
        LocalBoxSize = localSize;
    }
}

/// <summary>
/// Immutable definitions for the humanoid body hierarchy.
/// </summary>
public static class PawnBodyPartRegistry
{
    public const int TotalParts = (int)PawnBodyPartIndex.Count;

    private static readonly BodyPartInfo[] Parts = new BodyPartInfo[TotalParts]
    {
        new(PawnBodyPartIndex.Torso, -1, 40.0f, true, new Vector3(0, 0.95f, 0), new Vector3(0.50f, 0.70f, 0.25f)),
        new(PawnBodyPartIndex.Spine, 0, 25.0f, false, new Vector3(0, 0.95f, -0.05f), new Vector3(0.10f, 0.60f, 0.10f)),
        new(PawnBodyPartIndex.Ribcage, 0, 30.0f, false, new Vector3(0, 1.05f, 0.05f), new Vector3(0.40f, 0.40f, 0.20f)),
        new(PawnBodyPartIndex.Neck, 0, 25.0f, true, new Vector3(0, 1.35f, 0), new Vector3(0.20f, 0.15f, 0.20f)),
        new(PawnBodyPartIndex.Head, 3, 25.0f, true, new Vector3(0, 1.55f, 0), new Vector3(0.40f, 0.40f, 0.40f)),
        new(PawnBodyPartIndex.Skull, 4, 25.0f, false, new Vector3(0, 1.55f, 0), new Vector3(0.35f, 0.35f, 0.35f)),
        new(PawnBodyPartIndex.Brain, 5, 10.0f, true, new Vector3(0, 1.55f, 0), new Vector3(0.20f, 0.20f, 0.20f)),
        new(PawnBodyPartIndex.LeftEye, 4, 10.0f, false, new Vector3(-0.10f, 1.55f, 0.20f), new Vector3(0.06f, 0.06f, 0.06f)),
        new(PawnBodyPartIndex.RightEye, 4, 10.0f, false, new Vector3(0.10f, 1.55f, 0.20f), new Vector3(0.06f, 0.06f, 0.06f)),
        new(PawnBodyPartIndex.LeftEar, 4, 12.0f, false, new Vector3(-0.21f, 1.55f, 0), new Vector3(0.05f, 0.10f, 0.05f)),
        new(PawnBodyPartIndex.RightEar, 4, 12.0f, false, new Vector3(0.21f, 1.55f, 0), new Vector3(0.05f, 0.10f, 0.05f)),
        new(PawnBodyPartIndex.Nose, 4, 10.0f, false, new Vector3(0, 1.50f, 0.21f), new Vector3(0.06f, 0.08f, 0.06f)),
        new(PawnBodyPartIndex.Jaw, 4, 20.0f, false, new Vector3(0, 1.42f, 0.15f), new Vector3(0.20f, 0.10f, 0.15f)),
        new(PawnBodyPartIndex.Heart, 0, 15.0f, true, new Vector3(-0.05f, 1.05f, 0), new Vector3(0.12f, 0.12f, 0.12f)),
        new(PawnBodyPartIndex.LeftLung, 0, 15.0f, false, new Vector3(-0.12f, 1.05f, 0), new Vector3(0.15f, 0.25f, 0.12f)),
        new(PawnBodyPartIndex.RightLung, 0, 15.0f, false, new Vector3(0.12f, 1.05f, 0), new Vector3(0.15f, 0.25f, 0.12f)),
        new(PawnBodyPartIndex.Liver, 0, 20.0f, true, new Vector3(0.08f, 0.85f, 0), new Vector3(0.15f, 0.15f, 0.15f)),
        new(PawnBodyPartIndex.Stomach, 0, 20.0f, false, new Vector3(-0.06f, 0.85f, 0), new Vector3(0.14f, 0.14f, 0.14f)),
        new(PawnBodyPartIndex.LeftKidney, 0, 15.0f, false, new Vector3(-0.10f, 0.80f, -0.06f), new Vector3(0.08f, 0.10f, 0.08f)),
        new(PawnBodyPartIndex.RightKidney, 0, 15.0f, false, new Vector3(0.10f, 0.80f, -0.06f), new Vector3(0.08f, 0.10f, 0.08f)),
        new(PawnBodyPartIndex.LeftClavicle, 0, 25.0f, false, new Vector3(-0.25f, 1.25f, 0), new Vector3(0.15f, 0.08f, 0.15f)),
        new(PawnBodyPartIndex.LeftArm, 20, 30.0f, false, new Vector3(-0.35f, 0.95f, 0), new Vector3(0.20f, 0.60f, 0.20f)),
        new(PawnBodyPartIndex.LeftHand, 21, 20.0f, false, new Vector3(-0.35f, 0.55f, 0), new Vector3(0.15f, 0.15f, 0.15f)),
        new(PawnBodyPartIndex.RightClavicle, 0, 25.0f, false, new Vector3(0.25f, 1.25f, 0), new Vector3(0.15f, 0.08f, 0.15f)),
        new(PawnBodyPartIndex.RightArm, 23, 30.0f, false, new Vector3(0.35f, 0.95f, 0), new Vector3(0.20f, 0.60f, 0.20f)),
        new(PawnBodyPartIndex.RightHand, 24, 20.0f, false, new Vector3(0.35f, 0.55f, 0), new Vector3(0.15f, 0.15f, 0.15f)),
        new(PawnBodyPartIndex.Pelvis, 0, 30.0f, false, new Vector3(0, 0.60f, 0), new Vector3(0.40f, 0.20f, 0.25f)),
        new(PawnBodyPartIndex.LeftLeg, 26, 30.0f, false, new Vector3(-0.15f, 0.35f, 0), new Vector3(0.20f, 0.65f, 0.20f)),
        new(PawnBodyPartIndex.LeftFoot, 27, 20.0f, false, new Vector3(-0.15f, 0.05f, 0.05f), new Vector3(0.18f, 0.10f, 0.25f)),
        new(PawnBodyPartIndex.RightLeg, 26, 30.0f, false, new Vector3(0.15f, 0.35f, 0), new Vector3(0.20f, 0.65f, 0.20f)),
        new(PawnBodyPartIndex.RightFoot, 29, 20.0f, false, new Vector3(0.15f, 0.05f, 0.05f), new Vector3(0.18f, 0.10f, 0.25f))
    };

    public static ref readonly BodyPartInfo GetPart(PawnBodyPartIndex index) =>
        ref Parts[(uint)index < TotalParts ? (int)index : 0];
}
