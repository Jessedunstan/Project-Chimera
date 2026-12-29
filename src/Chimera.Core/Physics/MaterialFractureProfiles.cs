using System;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Voxels;

namespace Chimera.Core.Physics;

/// <summary>
/// Material-derived geometric and mechanical fracture archetype for micro-debris particles.
/// </summary>
public enum DebrisFractureShape : byte
{
    PlasticClump = 0,
    AnisotropicSplinter = 1,
    AngularShard = 2,
    BrittleShatter = 3
}

/// <summary>
/// Deterministic fracture and contact mechanics profile derived strictly from
/// <see cref="MaterialId"/>, <see cref="MaterialCategory"/>, and <see cref="RawMaterialProperties"/>.
/// Pre-cached into a flat lookup table for O(1), 0-byte GC hot-loop queries.
/// </summary>
[StructLayout(LayoutKind.Sequential)]
public readonly struct MaterialFractureProfile
{
    private const int MaxMaterialCapacity = 512;
    private static readonly MaterialFractureProfile[] Table = BuildTable();

    public DebrisFractureShape ShapeKind { get; }
    public Vector3 BaseHalfExtents { get; }
    public float Restitution { get; }
    public float Friction { get; }
    public float PlasticYieldThreshold { get; }
    public float BrittleShatterEnergy { get; }
    public float SleepSpeedThreshold { get; }

    public MaterialFractureProfile(
        DebrisFractureShape shapeKind,
        Vector3 baseHalfExtents,
        float restitution,
        float friction,
        float plasticYieldThreshold,
        float brittleShatterEnergy,
        float sleepSpeedThreshold)
    {
        ShapeKind = shapeKind;
        BaseHalfExtents = baseHalfExtents;
        Restitution = restitution;
        Friction = friction;
        PlasticYieldThreshold = plasticYieldThreshold;
        BrittleShatterEnergy = brittleShatterEnergy;
        SleepSpeedThreshold = sleepSpeedThreshold;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static MaterialFractureProfile FromMaterial(MaterialId mat)
    {
        ushort idx = (ushort)mat;
        return idx < MaxMaterialCapacity ? Table[idx] : Table[0];
    }

    private static MaterialFractureProfile[] BuildTable()
    {
        var table = new MaterialFractureProfile[MaxMaterialCapacity];
        MaterialFractureProfile fallback = ComputeProfile(MaterialId.RockGranite);
        for (int i = 0; i < MaxMaterialCapacity; i++)
        {
            table[i] = fallback;
        }

        foreach (MaterialId id in Enum.GetValues<MaterialId>())
        {
            ushort idx = (ushort)id;
            if (idx < MaxMaterialCapacity)
            {
                table[idx] = ComputeProfile(id);
            }
        }

        return table;
    }

    private static MaterialFractureProfile ComputeProfile(MaterialId mat)
    {
        RawMaterialProperties props = mat == MaterialId.None
            ? MaterialRegistry.GetProperties(MaterialId.RockGranite)
            : MaterialRegistry.GetProperties(mat);

        DebrisFractureShape shape = ClassifyShape(mat, props.Category);
        float halfSub = MicroVoxelBrick8x8x8.SubVoxelSizeMeters * 0.5f; // 0.0625 m

        Vector3 halfExtents;
        float restitution;
        float friction;
        float plasticYield;
        float shatterEnergy;

        switch (shape)
        {
            case DebrisFractureShape.PlasticClump:
                halfExtents = new Vector3(halfSub * 1.15f, halfSub * 0.80f, halfSub * 1.10f);
                restitution = Math.Clamp(0.04f + (1000.0f / MathF.Max(1000.0f, props.ImpactStrainAtYield)) * 0.08f, 0.04f, 0.14f);
                friction = Math.Clamp(0.75f + (props.ShearYield / 1000.0f) * 0.15f, 0.75f, 0.94f);
                plasticYield = Math.Clamp(0.8f + (props.CompressiveYield / 500.0f) * 0.65f, 0.8f, 3.5f);
                shatterEnergy = Math.Clamp((props.ImpactFracture / 1000.0f) * 4.0f, 25.0f, 200.0f);
                break;

            case DebrisFractureShape.AnisotropicSplinter:
                float grainAspect = Math.Clamp(props.TensileFracture / MathF.Max(1.0f, props.ShearFracture) * 0.38f, 1.75f, 2.45f);
                halfExtents = new Vector3(halfSub * 0.48f, halfSub * 0.42f, halfSub * grainAspect);
                restitution = Math.Clamp(0.20f + (props.ImpactYield / 200000.0f) * 0.12f, 0.18f, 0.34f);
                friction = Math.Clamp(0.55f + (props.ShearYield / 50000.0f) * 0.12f, 0.55f, 0.70f);
                plasticYield = Math.Clamp(2.5f + (props.CompressiveYield / 20000.0f), 2.5f, 16.0f);
                shatterEnergy = Math.Clamp((props.ImpactFracture / 1000.0f) * 1.8f, 18.0f, 250.0f);
                break;

            case DebrisFractureShape.BrittleShatter:
                halfExtents = new Vector3(halfSub * 1.15f, halfSub * 0.42f, halfSub * 1.10f);
                restitution = Math.Clamp(0.30f + (props.MaxEdge / 150000.0f) * 0.15f, 0.30f, 0.48f);
                friction = Math.Clamp(0.10f + (props.CompressiveYield / 40000.0f) * 0.30f, 0.12f, 0.40f);
                plasticYield = Math.Clamp(4.0f + (props.CompressiveYield / 40000.0f), 4.0f, 30.0f);
                shatterEnergy = Math.Clamp((props.TensileFracture / 1000.0f) * 0.35f, 1.2f, 80.0f);
                break;

            case DebrisFractureShape.AngularShard:
            default:
                float asym = Math.Clamp(props.MaxEdge / 12000.0f, 0.80f, 1.35f);
                halfExtents = new Vector3(halfSub * 1.15f * asym, halfSub * 0.72f, halfSub * (1.05f / asym));
                restitution = Math.Clamp(0.22f + MathF.Log10(MathF.Max(100.0f, props.ImpactYield)) * 0.035f, 0.22f, 0.42f);
                friction = props.Category == MaterialCategory.Metal
                    ? 0.45f
                    : Math.Clamp(0.62f + (props.MaxEdge / 80000.0f) * 0.10f, 0.60f, 0.78f);
                plasticYield = Math.Clamp(3.5f + (props.CompressiveYield / 25000.0f), 3.5f, 35.0f);
                shatterEnergy = Math.Clamp((props.ImpactFracture / 1000.0f) * 1.5f, 20.0f, 500.0f);
                break;
        }

        float sleepSpeed = Math.Clamp(0.08f + friction * 0.10f, 0.09f, 0.18f);
        return new MaterialFractureProfile(
            shape,
            halfExtents,
            restitution,
            friction,
            plasticYield,
            shatterEnergy,
            sleepSpeed);
    }

    private static DebrisFractureShape ClassifyShape(MaterialId mat, MaterialCategory category)
    {
        if (mat is MaterialId.RockObsidian or MaterialId.MineralSlag or MaterialId.SolidIce ||
            category == MaterialCategory.Gem)
        {
            return DebrisFractureShape.BrittleShatter;
        }

        if (category == MaterialCategory.Soil ||
            mat is MaterialId.SolidSnow or MaterialId.FloraLeaves or MaterialId.FloraNeedleLeaves or
            MaterialId.FloraPlumpHelmet or MaterialId.FloraCaveWheat or MaterialId.FloraSporeCap or
            MaterialId.FloraBioluminescentFungus)
        {
            return DebrisFractureShape.PlasticClump;
        }

        if (MaterialRegistry.IsWood(mat) || mat is MaterialId.Bone or MaterialId.FloraVine)
        {
            return DebrisFractureShape.AnisotropicSplinter;
        }

        return DebrisFractureShape.AngularShard;
    }
}

/// <summary>
/// Unmanaged contact constraint generated by SDF / OBB narrow-phase and solved by the damped PGS solver.
/// </summary>
[StructLayout(LayoutKind.Sequential)]
public struct ContactConstraint
{
    public int SlotA; // 0..maxBodies-1 = body, maxBodies.. = debris
    public int SlotB; // -1 = static terrain/ground, otherwise body or debris slot
    public Vector3 ContactPoint;
    public Vector3 Normal; // points from B toward A
    public float Penetration;
    public float Restitution;
    public float Friction;
    public float NormalImpulseSum;
    public float TangentImpulseSum1;
    public float TangentImpulseSum2;
    public Vector3 Tangent1;
    public Vector3 Tangent2;
}

/// <summary>
/// Pure C# chunk coordinate queued when debris compacts into VoxelWorld terrain.
/// </summary>
[StructLayout(LayoutKind.Sequential)]
public readonly struct CompactedChunkCoord : IEquatable<CompactedChunkCoord>
{
    public readonly int X;
    public readonly int Y;
    public readonly int Z;

    public CompactedChunkCoord(int x, int y, int z)
    {
        X = x;
        Y = y;
        Z = z;
    }

    public bool Equals(CompactedChunkCoord other) => X == other.X && Y == other.Y && Z == other.Z;
    public override bool Equals(object? obj) => obj is CompactedChunkCoord other && Equals(other);
    public override int GetHashCode() => HashCode.Combine(X, Y, Z);
}

/// <summary>
/// Unmanaged sleeping-chunk archive entry for settled debris beyond the active observer radius.
/// </summary>
[StructLayout(LayoutKind.Sequential)]
public struct ArchivedDebrisRecord
{
    public Vector3 Position;
    public Vector3 HalfExtents;
    public Quaternion Orientation;
    public MaterialId Material;
    public DebrisFractureShape ShapeKind;
    public float ScaleMeters;
    public float MassKg;
    public float CompressionStrain01;
    public bool IsActive;
}

/// <summary>
/// Unmanaged sleeping-chunk archive entry for settled dynamic structural bodies beyond the active observer radius.
/// </summary>
[StructLayout(LayoutKind.Sequential)]
public struct ArchivedBodyRecord
{
    public StructuralBody Body;
    public bool IsActive;
}
