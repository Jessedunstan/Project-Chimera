using System;

namespace Chimera.Core.Macro.Geology;

/// <summary>
/// Unmanaged deterministic sample from the infinite Voronoi tectonic plate field.
/// All continuous scalar fields use smooth C1 softmax blending across all 9 neighboring plates
/// so there are zero step discontinuities at plate edges or triple junctions.
/// </summary>
public readonly struct TectonicPlateSample
{
    public readonly uint PlateId;
    public readonly bool IsOceanic;
    /// <summary>Bimodal crustal buoyancy [-1..+1]: oceanic plates negative, continental plates positive.</summary>
    public readonly float CrustalFactor;
    /// <summary>Relative plate boundary convergence [-1..+1]: positive = collision/subduction, negative = divergent rift.</summary>
    public readonly float Convergence;
    /// <summary>Smooth proximity to nearest plate boundary [0..1] (1 right at the suture/trench).</summary>
    public readonly float BoundaryProximity;
    /// <summary>Approximate leeward rain-shadow attenuation [0..1] downstream of convergent mountain arcs.</summary>
    public readonly float RainShadow;
    /// <summary>Continuous ocean-vs-continent plate edge distance normalized by cell size.</summary>
    public readonly float EdgeDistanceNormalized;

    public TectonicPlateSample(
        uint plateId,
        bool isOceanic,
        float crustalFactor,
        float convergence,
        float boundaryProximity,
        float rainShadow,
        float edgeDistanceNormalized)
    {
        PlateId = plateId;
        IsOceanic = isOceanic;
        CrustalFactor = crustalFactor;
        Convergence = convergence;
        BoundaryProximity = boundaryProximity;
        RainShadow = rainShadow;
        EdgeDistanceNormalized = edgeDistanceNormalized;
    }
}

/// <summary>
/// Deterministic infinite 2D Voronoi plate tectonic field with bimodal oceanic/continental crust,
/// plate velocity vectors, convergent orogenic belts, subduction trenches, divergent rifts, and
/// leeward rain shadows. Pure C#, lock-free, C1-continuous across ALL edges and triple junctions,
/// and 0-byte steady-state GC allocation.
/// </summary>
public static class TectonicPlateField
{
    public const float CellSize = 560.0f;
    private const float InvCellSize = 1.0f / CellSize;
    private const float WarpFrequency = 0.0009f;
    private const float WarpAmplitude = 185.0f;
    private const float SoftmaxScale = 3.6f; // Smooth C1 transition band ~160m across plate boundaries

    /// <summary>
    /// Samples the infinite tectonic plate field at fractional (worldX, worldZ) coordinates.
    /// Zero heap allocations.
    /// </summary>
    public static TectonicPlateSample SamplePlate(ulong worldSeed, float worldX, float worldZ)
    {
        // Domain-warp sampling space so plate boundaries form sweeping tectonic arcs instead of straight polygons.
        float wx = worldX + (DeterministicNoise3D.Noise2D(worldSeed + 41011UL, worldX * WarpFrequency, worldZ * WarpFrequency) * WarpAmplitude);
        float wz = worldZ + (DeterministicNoise3D.Noise2D(worldSeed + 41023UL, worldX * WarpFrequency, worldZ * WarpFrequency) * WarpAmplitude);

        float gx = wx * InvCellSize;
        float gz = wz * InvCellSize;
        int cellX = (int)MathF.Floor(gx);
        int cellZ = (int)MathF.Floor(gz);

        Span<float> pxs = stackalloc float[9];
        Span<float> pzs = stackalloc float[9];
        Span<float> dists = stackalloc float[9];
        Span<uint> ids = stackalloc uint[9];
        Span<float> crusts = stackalloc float[9];
        Span<float> vxs = stackalloc float[9];
        Span<float> vzs = stackalloc float[9];

        float minDist = float.MaxValue;
        float secondDist = float.MaxValue;
        uint bestId = 0;

        int k = 0;
        for (int dz = -1; dz <= 1; dz++)
        {
            for (int dx = -1; dx <= 1; dx++)
            {
                int cx = cellX + dx;
                int cz = cellZ + dz;
                uint h = HashCell(worldSeed, cx, cz);

                float jx = 0.15f + (0.70f * ((h & 0xFFFFu) / 65535.0f));
                float jz = 0.15f + (0.70f * (((h >> 16) & 0xFFFFu) / 65535.0f));
                float px = (cx + jx) * CellSize;
                float pz = (cz + jz) * CellSize;

                float d = MathF.Sqrt(((px - wx) * (px - wx)) + ((pz - wz) * (pz - wz))) * InvCellSize;

                uint id = HashCell(worldSeed ^ 0x517CC1B727220A95UL, cx, cz);
                float crustRoll = (id & 0xFFFFu) / 65535.0f;
                bool isOcean = crustRoll < 0.45f;
                float rawCrust = isOcean
                    ? (-0.90f + (0.34f * ((id >> 16) & 0xFFu) / 255.0f))
                    : (0.28f + (0.60f * ((id >> 16) & 0xFFu) / 255.0f));

                GetVelocity(id, out float vx, out float vz);

                pxs[k] = px;
                pzs[k] = pz;
                dists[k] = d;
                ids[k] = id;
                crusts[k] = rawCrust;
                vxs[k] = vx;
                vzs[k] = vz;

                if (d < minDist)
                {
                    secondDist = minDist;
                    minDist = d;
                    bestId = id;
                }
                else if (d < secondDist)
                {
                    secondDist = d;
                }
                k++;
            }
        }

        // Smooth C1 softmax blending across ALL 9 neighbor plates (eliminates jumps at edges AND triple junctions!)
        float wSum = 0.0f;
        float crustalSum = 0.0f;
        float vxAvg = 0.0f;
        float vzAvg = 0.0f;
        Span<float> weights = stackalloc float[9];

        for (int i = 0; i < 9; i++)
        {
            float windowFade = SmoothStep(1.12f, 0.65f, dists[i]);
            float w = MathF.Exp(-SoftmaxScale * (dists[i] - minDist)) * windowFade;
            weights[i] = w;
            wSum += w;
            crustalSum += w * crusts[i];
            vxAvg += w * vxs[i];
            vzAvg += w * vzs[i];
        }

        float invWSum = 1.0f / MathF.Max(1e-6f, wSum);
        float crustalFactor = crustalSum * invWSum;
        vxAvg *= invWSum;
        vzAvg *= invWSum;

        // Smooth symmetric boundary convergence: average pairwise velocity convergence weighted by plate softmax weights
        float convSum = 0.0f;
        float leewardSum = 0.0f;
        float pairWSum = 0.0f;
        for (int i = 0; i < 9; i++)
        {
            float wi = weights[i] * invWSum;
            for (int j = i + 1; j < 9; j++)
            {
                float wj = weights[j] * invWSum;
                float pw = wi * wj;

                float ax = pxs[j] - pxs[i];
                float az = pzs[j] - pzs[i];
                float aLen = MathF.Sqrt((ax * ax) + (az * az));
                if (aLen > 1e-3f)
                {
                    float nx = ax / aLen;
                    float nz = az / aLen;
                    float pairConv = ((vxs[i] - vxs[j]) * nx) + ((vzs[i] - vzs[j]) * nz);
                    convSum += pw * pairConv;
                    // Prevailing westerly wind (+X): leeward side sits east of the colliding boundary
                    float eastFactor = Math.Clamp((wx - (0.5f * (pxs[i] + pxs[j]))) * InvCellSize * 2.5f + 0.5f, 0.0f, 1.0f);
                    leewardSum += pw * MathF.Max(0.0f, pairConv) * eastFactor;
                    pairWSum += pw;
                }
            }
        }

        float convergence = pairWSum > 1e-5f ? Math.Clamp(convSum / pairWSum, -1.0f, 1.0f) : 0.0f;
        float edgeNorm = secondDist - minDist;
        float boundaryProximity = 1.0f - SmoothStep(0.0f, 0.36f, edgeNorm);
        float rainShadow = (crustalFactor > 0.0f && pairWSum > 1e-5f)
            ? Math.Clamp((leewardSum / pairWSum) * boundaryProximity * 1.35f, 0.0f, 1.0f)
            : 0.0f;

        return new TectonicPlateSample(
            plateId: bestId,
            isOceanic: crustalFactor < 0.0f,
            crustalFactor: crustalFactor,
            convergence: convergence,
            boundaryProximity: boundaryProximity,
            rainShadow: rainShadow,
            edgeDistanceNormalized: edgeNorm);
    }

    private static void GetVelocity(uint id, out float vx, out float vz)
    {
        float angle = (((id >> 8) & 0xFFFFu) / 65535.0f) * MathF.PI * 2.0f;
        float speed = 0.45f + (0.55f * ((id >> 24) / 255.0f));
        vx = MathF.Cos(angle) * speed;
        vz = MathF.Sin(angle) * speed;
    }

    private static uint HashCell(ulong seed, int cx, int cz)
    {
        ulong h = seed;
        h ^= unchecked((ulong)(uint)cx) * 0x9E3779B97F4A7C15UL;
        h ^= unchecked((ulong)(uint)cz) * 0xBF58476D1CE4E5B9UL;
        h = (h ^ (h >> 30)) * 0xBF58476D1CE4E5B9UL;
        h = (h ^ (h >> 27)) * 0x94D049BB133111EBUL;
        h ^= h >> 31;
        return (uint)h;
    }

    private static float SmoothStep(float edge0, float edge1, float x)
    {
        float t = Math.Clamp((x - edge0) / (edge1 - edge0), 0.0f, 1.0f);
        return t * t * (3.0f - (2.0f * t));
    }
}
