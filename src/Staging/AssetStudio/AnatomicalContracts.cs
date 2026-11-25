using System;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Chimera.Core.Macro.Anatomy;

namespace Chimera.Staging.AssetStudio;

/// <summary>
/// Authoritative anatomical part indices for the humanoid simulation and presentation rig.
/// Blittable byte enum for direct unmanaged memory indexing.
/// </summary>
public enum AnatomicalPartId : byte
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
    LeftEyelid = 9,
    RightEyelid = 10,
    LeftEar = 11,
    RightEar = 12,
    Nose = 13,
    Jaw = 14,
    Tongue = 15,
    UpperTeeth = 16,
    LowerTeeth = 17,
    Heart = 18,
    LeftLung = 19,
    RightLung = 20,
    Liver = 21,
    Stomach = 22,
    Guts = 23,
    LeftClavicle = 24,
    LeftUpperArm = 25,
    LeftForearm = 26,
    LeftHand = 27,
    LeftThumb = 28,
    LeftIndex = 29,
    LeftMiddle = 30,
    LeftRing = 31,
    LeftLittle = 32,
    RightClavicle = 33,
    RightUpperArm = 34,
    RightForearm = 35,
    RightHand = 36,
    RightThumb = 37,
    RightIndex = 38,
    RightMiddle = 39,
    RightRing = 40,
    RightLittle = 41,
    Pelvis = 42,
    LeftUpperLeg = 43,
    LeftLowerLeg = 44,
    LeftFoot = 45,
    LeftToes = 46,
    RightUpperLeg = 47,
    RightLowerLeg = 48,
    RightFoot = 49,
    RightToes = 50,
    Count = 51
}

/// <summary>
/// Continuous biological morph sliders for procedural deformation.
/// </summary>
public enum AnatomicalSliderId : ushort
{
    // Craniofacial
    EarLength = 1001,
    EarFlare = 1002,
    EarPointedness = 1003,
    NoseBridgeHeight = 1004,
    NoseTipWidth = 1005,
    NoseAquilineHook = 1006,
    JawWidth = 1007,
    JawPrognathism = 1008,
    EyeEpicanthicFold = 1009,
    EyeAlmondTilt = 1010,

    // Somatotype & Bulk
    MuscleBulk = 1020,
    Adiposity = 1021,
    Melanin = 1022,
    HeightScale = 1023,
    LimbGirth = 1024,
    SexualDimorphism = 1025
}

/// <summary>
/// Discrete micro-voxel dimensions in millimeters (1 micro-voxel = 5.0 mm).
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public readonly struct MicroVoxelBounds : IEquatable<MicroVoxelBounds>
{
    public const float MillimetersPerVoxel = 5.0f;

    public readonly ushort SizeX;
    public readonly ushort SizeY;
    public readonly ushort SizeZ;

    public MicroVoxelBounds(ushort sizeX, ushort sizeY, ushort sizeZ)
    {
        SizeX = sizeX;
        SizeY = sizeY;
        SizeZ = sizeZ;
    }

    public int TotalVoxels => SizeX * SizeY * SizeZ;
    public Vector3 DimensionsMeters => new Vector3(SizeX * MillimetersPerVoxel / 1000f, SizeY * MillimetersPerVoxel / 1000f, SizeZ * MillimetersPerVoxel / 1000f);
    public float VolumeCubicCentimeters => (SizeX * MillimetersPerVoxel * SizeY * MillimetersPerVoxel * SizeZ * MillimetersPerVoxel) / 1000f;

    public bool Equals(MicroVoxelBounds other) => SizeX == other.SizeX && SizeY == other.SizeY && SizeZ == other.SizeZ;
    public override bool Equals(object? obj) => obj is MicroVoxelBounds other && Equals(other);
    public override int GetHashCode() => HashCode.Combine(SizeX, SizeY, SizeZ);
}

/// <summary>
/// Unmanaged metadata describing an anatomical body part's micro-voxel geometry, socket, and mass.
/// Zero heap allocation.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct AnatomicalPartDefinition : IEquatable<AnatomicalPartDefinition>
{
    public AnatomicalPartId PartId;
    public sbyte ParentPartId; // -1 for root
    public byte Flags; // Bit 0 = IsVital, Bit 1 = HasBone, Bit 2 = IsSensory, Bit 3 = IsGrasper
    public byte TissueLayerCount;

    public MicroVoxelBounds VoxelBounds;
    public Vector3 PivotOffsetMeters;
    public float BaseMassGrams;

    public bool IsVital => (Flags & 0x01) != 0;
    public bool HasBone => (Flags & 0x02) != 0;
    public bool IsSensory => (Flags & 0x04) != 0;
    public bool IsGrasper => (Flags & 0x08) != 0;

    public AnatomicalPartDefinition(
        AnatomicalPartId partId,
        sbyte parentPartId,
        byte flags,
        byte tissueLayerCount,
        MicroVoxelBounds voxelBounds,
        Vector3 pivotOffsetMeters,
        float baseMassGrams)
    {
        PartId = partId;
        ParentPartId = parentPartId;
        Flags = flags;
        TissueLayerCount = tissueLayerCount;
        VoxelBounds = voxelBounds;
        PivotOffsetMeters = pivotOffsetMeters;
        BaseMassGrams = baseMassGrams;
    }

    public bool Equals(AnatomicalPartDefinition other) =>
        PartId == other.PartId &&
        ParentPartId == other.ParentPartId &&
        Flags == other.Flags &&
        VoxelBounds.Equals(other.VoxelBounds) &&
        PivotOffsetMeters.Equals(other.PivotOffsetMeters) &&
        MathF.Abs(BaseMassGrams - other.BaseMassGrams) < 0.01f;

    public override bool Equals(object? obj) => obj is AnatomicalPartDefinition other && Equals(other);
    public override int GetHashCode() => HashCode.Combine(PartId, ParentPartId, Flags);
}

/// <summary>
/// Wearable item container sockets pinned to skeleton bone transforms.
/// </summary>
public enum ContainerSocketId : byte
{
    TrouserPocketLeft = 0,
    TrouserPocketRight = 1,
    BeltPouch = 2,
    ScabbardSheath = 3,
    Backpack = 4,
    ToolRightHand = 5,
    ToolLeftHand = 6,
    Count = 7
}

/// <summary>
/// Authoritative unmanaged container socket specification.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public readonly struct ContainerSocketDefinition
{
    public ContainerSocketId SocketId { get; }
    public AnatomicalPartId ParentPartId { get; }
    public Vector3 LocalOffsetMeters { get; }
    public Vector3 RotationEulerDegrees { get; }
    public float VolumeCapacityCm3 { get; }

    public ContainerSocketDefinition(
        ContainerSocketId socketId,
        AnatomicalPartId parentPartId,
        Vector3 localOffsetMeters,
        Vector3 rotationEulerDegrees,
        float volumeCapacityCm3)
    {
        SocketId = socketId;
        ParentPartId = parentPartId;
        LocalOffsetMeters = localOffsetMeters;
        RotationEulerDegrees = rotationEulerDegrees;
        VolumeCapacityCm3 = volumeCapacityCm3;
    }
}

/// <summary>
/// Unmanaged Gaussian Anchor representation bound to micro-voxel quad faces.
/// Compatible with 3D Gaussian Splatting / SplattingAvatar real-time rendering.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct GaussianAnchorRecord : IEquatable<GaussianAnchorRecord>
{
    public ushort QuadIndex;
    public byte PartId;
    public byte Flags; // Bit 0 = IsOccluded, Bit 1 = SubsurfaceScattering

    public float U;
    public float V;
    public float NormalOffsetMm;

    public Vector3 ScaleEllipsoid;
    public Quaternion Rotation;
    public float Opacity;

    // Spherical harmonics degree 1 (DC + L1 RGB bands)
    public Vector3 ShDcRgb;
    public Vector3 ShL1_0;
    public Vector3 ShL1_1;
    public Vector3 ShL1_2;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public readonly Vector3 EvaluateWorldPosition(
        in Vector3 v0,
        in Vector3 v1,
        in Vector3 v2,
        in Vector3 v3,
        in Vector3 quadNormal)
    {
        // Bilinear interpolation across micro-voxel quad face + signed normal displacement
        Vector3 surfacePos = (1f - U) * (1f - V) * v0
                           + U * (1f - V) * v1
                           + U * V * v2
                           + (1f - U) * V * v3;

        return surfacePos + quadNormal * (NormalOffsetMm / 1000f);
    }

    public bool Equals(GaussianAnchorRecord other) =>
        QuadIndex == other.QuadIndex &&
        PartId == other.PartId &&
        MathF.Abs(U - other.U) < 0.0001f &&
        MathF.Abs(V - other.V) < 0.0001f &&
        MathF.Abs(NormalOffsetMm - other.NormalOffsetMm) < 0.0001f;

    public override bool Equals(object? obj) => obj is GaussianAnchorRecord other && Equals(other);
    public override int GetHashCode() => HashCode.Combine(QuadIndex, PartId, U, V);
}

/// <summary>
/// Living unmanaged registry of canonical anatomical parts and wearable sockets.
/// </summary>
public static class MasterAnatomicalRegistry
{
    public const int TotalParts = (int)AnatomicalPartId.Count;
    public const int TotalSockets = (int)ContainerSocketId.Count;

    private static readonly AnatomicalPartDefinition[] Parts = new AnatomicalPartDefinition[TotalParts];
    private static readonly ContainerSocketDefinition[] Sockets = new ContainerSocketDefinition[TotalSockets];

    static MasterAnatomicalRegistry()
    {
        InitializeParts();
        InitializeSockets();
    }

    private static void InitializeParts()
    {
        // Torso, Spine, Ribcage, Neck
        Parts[(int)AnatomicalPartId.Torso] = new(AnatomicalPartId.Torso, -1, 0x01, 4, new(64, 80, 32), new(0, 0.95f, 0), 28000f);
        Parts[(int)AnatomicalPartId.Spine] = new(AnatomicalPartId.Spine, 0, 0x02, 4, new(12, 72, 12), new(0, 0.95f, -0.05f), 1850f);
        Parts[(int)AnatomicalPartId.Ribcage] = new(AnatomicalPartId.Ribcage, 0, 0x02, 2, new(56, 48, 28), new(0, 1.05f, 0.05f), 3200f);
        Parts[(int)AnatomicalPartId.Neck] = new(AnatomicalPartId.Neck, 0, 0x03, 4, new(24, 18, 24), new(0, 1.35f, 0), 1600f);

        // Head, Skull, Brain, Eyes, Eyelids, Ears, Nose, Jaw, Mouth
        Parts[(int)AnatomicalPartId.Head] = new(AnatomicalPartId.Head, 3, 0x07, 4, new(36, 44, 40), new(0, 1.55f, 0), 4200f);
        Parts[(int)AnatomicalPartId.Skull] = new(AnatomicalPartId.Skull, 4, 0x02, 2, new(32, 38, 36), new(0, 1.55f, 0), 1100f);
        Parts[(int)AnatomicalPartId.Brain] = new(AnatomicalPartId.Brain, 5, 0x01, 2, new(24, 24, 28), new(0, 1.55f, 0), 1400f);
        Parts[(int)AnatomicalPartId.LeftEye] = new(AnatomicalPartId.LeftEye, 4, 0x04, 3, new(6, 6, 6), new(-0.08f, 1.55f, 0.18f), 14f);
        Parts[(int)AnatomicalPartId.RightEye] = new(AnatomicalPartId.RightEye, 4, 0x04, 3, new(6, 6, 6), new(0.08f, 1.55f, 0.18f), 14f);
        Parts[(int)AnatomicalPartId.LeftEyelid] = new(AnatomicalPartId.LeftEyelid, 4, 0x00, 2, new(8, 3, 2), new(-0.08f, 1.56f, 0.19f), 4f);
        Parts[(int)AnatomicalPartId.RightEyelid] = new(AnatomicalPartId.RightEyelid, 4, 0x00, 2, new(8, 3, 2), new(0.08f, 1.56f, 0.19f), 4f);
        Parts[(int)AnatomicalPartId.LeftEar] = new(AnatomicalPartId.LeftEar, 4, 0x04, 2, new(6, 16, 6), new(-0.19f, 1.55f, 0), 28f);
        Parts[(int)AnatomicalPartId.RightEar] = new(AnatomicalPartId.RightEar, 4, 0x04, 2, new(6, 16, 6), new(0.19f, 1.55f, 0), 28f);
        Parts[(int)AnatomicalPartId.Nose] = new(AnatomicalPartId.Nose, 4, 0x04, 3, new(8, 14, 10), new(0, 1.50f, 0.20f), 32f);
        Parts[(int)AnatomicalPartId.Jaw] = new(AnatomicalPartId.Jaw, 4, 0x02, 3, new(30, 16, 26), new(0, 1.42f, 0.12f), 650f);
        Parts[(int)AnatomicalPartId.Tongue] = new(AnatomicalPartId.Tongue, 14, 0x04, 2, new(6, 4, 14), new(0, 1.43f, 0.08f), 65f);
        Parts[(int)AnatomicalPartId.UpperTeeth] = new(AnatomicalPartId.UpperTeeth, 4, 0x02, 3, new(24, 4, 18), new(0, 1.46f, 0.14f), 35f);
        Parts[(int)AnatomicalPartId.LowerTeeth] = new(AnatomicalPartId.LowerTeeth, 14, 0x02, 3, new(22, 4, 16), new(0, 1.43f, 0.13f), 32f);

        // Internal Visceral Organs
        Parts[(int)AnatomicalPartId.Heart] = new(AnatomicalPartId.Heart, 0, 0x01, 3, new(16, 18, 16), new(-0.04f, 1.05f, 0.02f), 310f);
        Parts[(int)AnatomicalPartId.LeftLung] = new(AnatomicalPartId.LeftLung, 0, 0x01, 2, new(18, 32, 16), new(-0.12f, 1.05f, 0), 480f);
        Parts[(int)AnatomicalPartId.RightLung] = new(AnatomicalPartId.RightLung, 0, 0x01, 2, new(20, 32, 18), new(0.12f, 1.05f, 0), 540f);
        Parts[(int)AnatomicalPartId.Liver] = new(AnatomicalPartId.Liver, 0, 0x01, 2, new(22, 18, 18), new(0.08f, 0.85f, 0.02f), 1450f);
        Parts[(int)AnatomicalPartId.Stomach] = new(AnatomicalPartId.Stomach, 0, 0x00, 3, new(18, 20, 14), new(-0.06f, 0.85f, 0.02f), 240f);
        Parts[(int)AnatomicalPartId.Guts] = new(AnatomicalPartId.Guts, 0, 0x00, 2, new(28, 26, 20), new(0, 0.75f, 0.03f), 1800f);

        // Upper Appendages (Arms & Hands & Fingers)
        Parts[(int)AnatomicalPartId.LeftClavicle] = new(AnatomicalPartId.LeftClavicle, 0, 0x02, 2, new(20, 8, 10), new(-0.22f, 1.25f, 0), 420f);
        Parts[(int)AnatomicalPartId.LeftUpperArm] = new(AnatomicalPartId.LeftUpperArm, 24, 0x02, 4, new(18, 44, 18), new(-0.32f, 0.95f, 0), 2100f);
        Parts[(int)AnatomicalPartId.LeftForearm] = new(AnatomicalPartId.LeftForearm, 25, 0x02, 4, new(14, 40, 14), new(-0.32f, 0.60f, 0), 1550f);
        Parts[(int)AnatomicalPartId.LeftHand] = new(AnatomicalPartId.LeftHand, 26, 0x0a, 4, new(16, 18, 8), new(-0.32f, 0.35f, 0), 420f);
        Parts[(int)AnatomicalPartId.LeftThumb] = new(AnatomicalPartId.LeftThumb, 27, 0x08, 3, new(4, 8, 4), new(-0.30f, 0.33f, 0.03f), 24f);
        Parts[(int)AnatomicalPartId.LeftIndex] = new(AnatomicalPartId.LeftIndex, 27, 0x08, 3, new(3, 12, 3), new(-0.31f, 0.28f, 0.02f), 18f);
        Parts[(int)AnatomicalPartId.LeftMiddle] = new(AnatomicalPartId.LeftMiddle, 27, 0x08, 3, new(3, 14, 3), new(-0.32f, 0.27f, 0), 22f);
        Parts[(int)AnatomicalPartId.LeftRing] = new(AnatomicalPartId.LeftRing, 27, 0x08, 3, new(3, 12, 3), new(-0.33f, 0.28f, -0.01f), 17f);
        Parts[(int)AnatomicalPartId.LeftLittle] = new(AnatomicalPartId.LeftLittle, 27, 0x08, 3, new(3, 10, 3), new(-0.34f, 0.29f, -0.02f), 12f);

        Parts[(int)AnatomicalPartId.RightClavicle] = new(AnatomicalPartId.RightClavicle, 0, 0x02, 2, new(20, 8, 10), new(0.22f, 1.25f, 0), 420f);
        Parts[(int)AnatomicalPartId.RightUpperArm] = new(AnatomicalPartId.RightUpperArm, 33, 0x02, 4, new(18, 44, 18), new(0.32f, 0.95f, 0), 2100f);
        Parts[(int)AnatomicalPartId.RightForearm] = new(AnatomicalPartId.RightForearm, 34, 0x02, 4, new(14, 40, 14), new(0.32f, 0.60f, 0), 1550f);
        Parts[(int)AnatomicalPartId.RightHand] = new(AnatomicalPartId.RightHand, 35, 0x0a, 4, new(16, 18, 8), new(0.32f, 0.35f, 0), 420f);
        Parts[(int)AnatomicalPartId.RightThumb] = new(AnatomicalPartId.RightThumb, 36, 0x08, 3, new(4, 8, 4), new(0.30f, 0.33f, 0.03f), 24f);
        Parts[(int)AnatomicalPartId.RightIndex] = new(AnatomicalPartId.RightIndex, 36, 0x08, 3, new(3, 12, 3), new(0.31f, 0.28f, 0.02f), 18f);
        Parts[(int)AnatomicalPartId.RightMiddle] = new(AnatomicalPartId.RightMiddle, 36, 0x08, 3, new(3, 14, 3), new(0.32f, 0.27f, 0), 22f);
        Parts[(int)AnatomicalPartId.RightRing] = new(AnatomicalPartId.RightRing, 36, 0x08, 3, new(3, 12, 3), new(0.33f, 0.28f, -0.01f), 17f);
        Parts[(int)AnatomicalPartId.RightLittle] = new(AnatomicalPartId.RightLittle, 36, 0x08, 3, new(3, 10, 3), new(0.34f, 0.29f, -0.02f), 12f);

        // Lower Appendages (Pelvis, Legs, Feet, Toes)
        Parts[(int)AnatomicalPartId.Pelvis] = new(AnatomicalPartId.Pelvis, 0, 0x02, 3, new(48, 24, 30), new(0, 0.60f, 0), 4200f);
        Parts[(int)AnatomicalPartId.LeftUpperLeg] = new(AnatomicalPartId.LeftUpperLeg, 42, 0x02, 4, new(22, 60, 22), new(-0.14f, 0.35f, 0), 7400f);
        Parts[(int)AnatomicalPartId.LeftLowerLeg] = new(AnatomicalPartId.LeftLowerLeg, 43, 0x02, 4, new(18, 56, 18), new(-0.14f, -0.15f, 0), 3800f);
        Parts[(int)AnatomicalPartId.LeftFoot] = new(AnatomicalPartId.LeftFoot, 44, 0x02, 4, new(16, 10, 34), new(-0.14f, -0.45f, 0.05f), 1150f);
        Parts[(int)AnatomicalPartId.LeftToes] = new(AnatomicalPartId.LeftToes, 45, 0x02, 3, new(14, 4, 10), new(-0.14f, -0.48f, 0.16f), 85f);

        Parts[(int)AnatomicalPartId.RightUpperLeg] = new(AnatomicalPartId.RightUpperLeg, 42, 0x02, 4, new(22, 60, 22), new(0.14f, 0.35f, 0), 7400f);
        Parts[(int)AnatomicalPartId.RightLowerLeg] = new(AnatomicalPartId.RightLowerLeg, 47, 0x02, 4, new(18, 56, 18), new(0.14f, -0.15f, 0), 3800f);
        Parts[(int)AnatomicalPartId.RightFoot] = new(AnatomicalPartId.RightFoot, 48, 0x02, 4, new(16, 10, 34), new(0.14f, -0.45f, 0.05f), 1150f);
        Parts[(int)AnatomicalPartId.RightToes] = new(AnatomicalPartId.RightToes, 49, 0x02, 3, new(14, 4, 10), new(0.14f, -0.48f, 0.16f), 85f);
    }

    private static void InitializeSockets()
    {
        Sockets[(int)ContainerSocketId.TrouserPocketLeft] = new(
            ContainerSocketId.TrouserPocketLeft,
            AnatomicalPartId.LeftUpperLeg,
            new Vector3(-0.12f, 0.20f, 0.04f),
            new Vector3(0, 0, -5f),
            1200f);

        Sockets[(int)ContainerSocketId.TrouserPocketRight] = new(
            ContainerSocketId.TrouserPocketRight,
            AnatomicalPartId.RightUpperLeg,
            new Vector3(0.12f, 0.20f, 0.04f),
            new Vector3(0, 0, 5f),
            1200f);

        Sockets[(int)ContainerSocketId.BeltPouch] = new(
            ContainerSocketId.BeltPouch,
            AnatomicalPartId.Pelvis,
            new Vector3(0.16f, 0.04f, 0.12f),
            new Vector3(0, 30f, 0),
            2500f);

        Sockets[(int)ContainerSocketId.ScabbardSheath] = new(
            ContainerSocketId.ScabbardSheath,
            AnatomicalPartId.Pelvis,
            new Vector3(-0.18f, -0.05f, 0.02f),
            new Vector3(15f, 0, -25f),
            4000f);

        Sockets[(int)ContainerSocketId.Backpack] = new(
            ContainerSocketId.Backpack,
            AnatomicalPartId.Torso,
            new Vector3(0, 0.10f, -0.16f),
            Vector3.Zero,
            32000f);

        Sockets[(int)ContainerSocketId.ToolRightHand] = new(
            ContainerSocketId.ToolRightHand,
            AnatomicalPartId.RightHand,
            new Vector3(0.02f, -0.06f, 0.04f),
            new Vector3(35f, -45f, 15f),
            0f);

        Sockets[(int)ContainerSocketId.ToolLeftHand] = new(
            ContainerSocketId.ToolLeftHand,
            AnatomicalPartId.LeftHand,
            new Vector3(-0.02f, -0.06f, 0.04f),
            new Vector3(35f, 45f, -15f),
            0f);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static ref readonly AnatomicalPartDefinition GetPart(AnatomicalPartId id) =>
        ref Parts[(uint)id < TotalParts ? (int)id : 0];

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static ref readonly ContainerSocketDefinition GetSocket(ContainerSocketId id) =>
        ref Sockets[(uint)id < TotalSockets ? (int)id : 0];

    public static float CalculateTotalHumanoidMassGrams()
    {
        float sum = 0f;
        for (int i = 0; i < TotalParts; i++)
        {
            sum += Parts[i].BaseMassGrams;
        }
        return sum;
    }
}

/// <summary>
/// Continuous Slider Morph Deformation Evaluator.
/// Zero heap allocations in inner loop.
/// </summary>
public static class ContinuousMorphEvaluator
{
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Vector3 DeformVertex(
        in Vector3 baseVertex,
        AnatomicalPartId partId,
        float earLengthSlider01,
        float earFlareSlider01,
        float noseBridgeSlider01,
        float jawWidthSlider01,
        float muscleBulkSlider01)
    {
        Vector3 v = baseVertex;

        switch (partId)
        {
            case AnatomicalPartId.LeftEar:
            case AnatomicalPartId.RightEar:
                // EarLength: upward and posterior elongation
                float sideSign = partId == AnatomicalPartId.RightEar ? 1f : -1f;
                v.Y += (earLengthSlider01 - 0.5f) * 0.035f;
                v.Z -= (earLengthSlider01 - 0.5f) * 0.015f;
                // EarFlare: lateral expansion
                v.X += sideSign * (earFlareSlider01 - 0.5f) * 0.020f;
                break;

            case AnatomicalPartId.Nose:
                // NoseBridge: anterior and dorsal elevation
                v.Z += (noseBridgeSlider01 - 0.5f) * 0.018f;
                v.Y += (noseBridgeSlider01 - 0.5f) * 0.010f;
                break;

            case AnatomicalPartId.Jaw:
                // JawWidth: lateral mandibular expansion
                v.X *= 1.0f + (jawWidthSlider01 - 0.5f) * 0.40f;
                break;

            case AnatomicalPartId.LeftUpperArm:
            case AnatomicalPartId.RightUpperArm:
            case AnatomicalPartId.LeftUpperLeg:
            case AnatomicalPartId.RightUpperLeg:
                // MuscleBulk: radial scaling perpendicular to limb axis (Y)
                float bulkScale = 1.0f + (muscleBulkSlider01 - 0.5f) * 0.35f;
                v.X *= bulkScale;
                v.Z *= bulkScale;
                break;
        }

        return v;
    }
}

/// <summary>
/// Root gateway for AnatomicalContracts definitions and parts.
/// </summary>
public static class AnatomicalContracts
{
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static AnatomicalPartDefinition GetPart(AnatomicalPartId id) => MasterAnatomicalRegistry.GetPart(id);
}

