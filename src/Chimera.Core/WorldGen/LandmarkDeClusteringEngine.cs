using System;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Chimera.Core.Macro.Geology;

namespace Chimera.Core.WorldGen;

/// <summary>
/// Unmanaged 24-byte spatial landmark anchor for Phase 13.3 continuous Poisson-disc de-clustering.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct LandmarkAnchorRecord
{
    public Vector3 Position;     // 12 bytes
    public float MinRadiusM;     // 4 bytes
    public int LayerIndex;       // 4 bytes (0 = Surface, 1..3 = Subterranean Cavern Layers)
    public byte IsPinned;        // 1 byte (1 = fixed origin like Shelter; 0 = eligible for radial de-clustering)
    public byte Padding0;
    public byte Padding1;
    public byte Padding2;
}

/// <summary>
/// Phase 13.3: Continuous Golden-Angle &amp; Pairwise Repulsion Landmark De-Clustering Engine.
/// Eliminates overlapping 3D waypoint/structure clumps around spawn without hardcoded magic coordinates.
/// Pure C#, deterministic, 0-byte steady-state GC allocation.
/// </summary>
public static class LandmarkDeClusteringEngine
{
    private const float GoldenAngleRad = 2.39996323f;

    /// <summary>
    /// Relaxes all unpinned landmarks on the same <see cref="LandmarkAnchorRecord.LayerIndex"/> so every pair
    /// respects at least <paramref name="minSeparationMeters"/> horizontal separation.
    /// Zero heap allocations; deterministic across machines.
    /// </summary>
    public static int RelaxLandmarkAnchors(
        Span<LandmarkAnchorRecord> anchors,
        float minSeparationMeters = 14.0f,
        int maxIterations = 24)
    {
        float targetSep = MathF.Max(2.0f, minSeparationMeters);
        int iterations = Math.Clamp(maxIterations, 1, 64);
        int adjustments = 0;

        for (int iter = 0; iter < iterations; iter++)
        {
            bool movedAny = false;

            for (int i = 0; i < anchors.Length; i++)
            {
                for (int j = i + 1; j < anchors.Length; j++)
                {
                    if (anchors[i].LayerIndex != anchors[j].LayerIndex) continue;

                    float requiredSep = MathF.Max(targetSep, MathF.Max(anchors[i].MinRadiusM, anchors[j].MinRadiusM));
                    float dx = anchors[j].Position.X - anchors[i].Position.X;
                    float dz = anchors[j].Position.Z - anchors[i].Position.Z;
                    float distSq = dx * dx + dz * dz;
                    float reqSq = requiredSep * requiredSep;

                    if (distSq >= reqSq) continue;

                    float dirX, dirZ, dist;
                    if (distSq < 1e-4f)
                    {
                        // Deterministic golden-angle symmetry breaking for coincident anchors
                        float angle = (i * 7 + j * 13) * GoldenAngleRad;
                        dirX = MathF.Cos(angle);
                        dirZ = MathF.Sin(angle);
                        dist = 0f;
                    }
                    else
                    {
                        dist = MathF.Sqrt(distSq);
                        dirX = dx / dist;
                        dirZ = dz / dist;
                    }

                    float push = (requiredSep - dist) + 0.25f;
                    bool pinI = anchors[i].IsPinned != 0;
                    bool pinJ = anchors[j].IsPinned != 0;

                    if (!pinI && !pinJ)
                    {
                        float half = push * 0.5f;
                        anchors[i].Position.X -= dirX * half;
                        anchors[i].Position.Z -= dirZ * half;
                        anchors[j].Position.X += dirX * half;
                        anchors[j].Position.Z += dirZ * half;
                        movedAny = true;
                        adjustments++;
                    }
                    else if (pinI && !pinJ)
                    {
                        anchors[j].Position.X += dirX * push;
                        anchors[j].Position.Z += dirZ * push;
                        movedAny = true;
                        adjustments++;
                    }
                    else if (!pinI && pinJ)
                    {
                        anchors[i].Position.X -= dirX * push;
                        anchors[i].Position.Z -= dirZ * push;
                        movedAny = true;
                        adjustments++;
                    }
                }
            }

            if (!movedAny) break;
        }

        return adjustments;
    }

    /// <summary>
    /// Snaps all surface landmarks (LayerIndex == 0) onto the authentic continuous stratigraphy elevation
    /// plus vertical clearance offset (Law V: zero hardcoded Y elevations).
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static void SnapSurfaceAnchorsToStratigraphy(
        Span<LandmarkAnchorRecord> anchors,
        GeologicalStratigraphyGenerator stratigraphy,
        float heightOffsetMeters = 1.5f)
    {
        ArgumentNullException.ThrowIfNull(stratigraphy);
        for (int i = 0; i < anchors.Length; i++)
        {
            if (anchors[i].LayerIndex != 0) continue;
            int wx = (int)MathF.Floor(anchors[i].Position.X);
            int wz = (int)MathF.Floor(anchors[i].Position.Z);
            anchors[i].Position.Y = stratigraphy.GetSurfaceElevation(wx, wz) + heightOffsetMeters;
        }
    }
}
