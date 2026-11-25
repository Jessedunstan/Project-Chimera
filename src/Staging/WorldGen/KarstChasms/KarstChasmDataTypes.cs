using System;
using System.Runtime.InteropServices;

namespace Chimera.Staging.WorldGen.KarstChasms;

/// <summary>
/// Unmanaged 32-byte descriptor defining a natural subterranean Karst Sinkhole / Vertical Chasm.
/// Complies with Law I (0-byte GC alloc, unmanaged blittable memory layout).
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public readonly struct KarstChasmDescriptor
{
    public readonly float CenterX;
    public readonly float CenterZ;
    public readonly float SurfaceRimElevation;
    public readonly float CavernFloorElevation;
    public readonly float RadiusMeters;
    public readonly float Roughness;
    public readonly ulong Seed;
    public readonly byte Flags; // 0x01 = DirectSunlight, 0x02 = SubterraneanWaterfall, 0x04 = MinecartHoistAnchor

    public float VerticalSpanMeters => SurfaceRimElevation - CavernFloorElevation;
    public bool HasSunlightShaft => (Flags & 0x01) != 0;
    public bool HasWaterfall => (Flags & 0x02) != 0;
    public bool HasHoistAnchor => (Flags & 0x04) != 0;

    public KarstChasmDescriptor(
        float centerX,
        float centerZ,
        float surfaceRimElevation,
        float cavernFloorElevation,
        float radiusMeters = 8.0f,
        float roughness = 0.35f,
        ulong seed = 1337UL,
        bool sunlightShaft = true,
        bool waterfall = false,
        bool hoistAnchor = true)
    {
        CenterX = centerX;
        CenterZ = centerZ;
        SurfaceRimElevation = surfaceRimElevation;
        CavernFloorElevation = cavernFloorElevation;
        RadiusMeters = MathF.Max(3.0f, radiusMeters);
        Roughness = Math.Clamp(roughness, 0.05f, 0.85f);
        Seed = seed;

        byte f = 0;
        if (sunlightShaft) f |= 0x01;
        if (waterfall) f |= 0x02;
        if (hoistAnchor) f |= 0x04;
        Flags = f;
    }
}

/// <summary>
/// High-speed unmanaged 16-byte sample evaluating whether an (X, Y, Z) point is inside a Karst Chasm.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public readonly struct KarstChasmSample
{
    public readonly float DistanceToWall;  // Negative = inside chasm air column, Positive = inside solid rock wall
    public readonly float ChasmRadiusAtY;  // Local radius at height Y
    public readonly float WallNormalAngle; // Normal angle in radians
    public readonly byte MaterialFlag;     // 0 = Void, 1 = Exposed Limestone/Granite Wall, 2 = Scree Ledge

    public bool IsVoid => DistanceToWall < 0.0f;
    public bool IsWallSurface => MathF.Abs(DistanceToWall) <= 0.65f;

    public KarstChasmSample(float distanceToWall, float chasmRadiusAtY, float wallNormalAngle, byte materialFlag)
    {
        DistanceToWall = distanceToWall;
        ChasmRadiusAtY = chasmRadiusAtY;
        WallNormalAngle = wallNormalAngle;
        MaterialFlag = materialFlag;
    }
}
