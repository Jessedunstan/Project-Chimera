using System;
using System.Runtime.InteropServices;

namespace Chimera.Staging.GpuVoxelPipeline;

[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct GreedyVoxelQuad
{
    public int MinX;
    public int MinY;
    public int MinZ;
    public int Width;
    public int Height;
    public byte NormalAxis;      // 0: +X, 1: -X, 2: +Y, 3: -Y, 4: +Z, 5: -Z
    public byte MaterialCategory;
    public ushort MaterialId;

    public readonly int Area => Width * Height;
}

[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct MeshCompressionStats
{
    public int RawFaceCount;
    public int MergedQuadCount;
    public float ReductionRatioPercent;
    public float ElapsedMilliseconds;
}
