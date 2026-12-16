using System;
using System.Runtime.CompilerServices;
using Chimera.Core.Macro.Geology;

namespace Chimera.Core.WorldGen.MacroGeometry;

/// <summary>
/// Unmanaged knot for 1D Cubic Hermite Spline evaluation.
/// Guaranteed C1 continuous transition with explicit boundary tangents.
/// </summary>
public readonly struct HermiteKnot
{
    public readonly float T;
    public readonly float Value;
    public readonly float Tangent;

    public HermiteKnot(float t, float value, float tangent)
    {
        T = t;
        Value = value;
        Tangent = tangent;
    }
}

/// <summary>
/// Unmanaged evaluation sample containing all 4 macro-geological noise parameters and resolved elevation.
/// 0-byte steady-state GC allocation.
/// </summary>
public readonly struct MacroTerrainSample
{
    public readonly float Continentalness; // C in [-1, 1]: Ocean to high massif
    public readonly float Erosion;         // E in [-1, 1]: Weathering state (ragged arêtes to flat floodplains)
    public readonly float PeaksAndValleys; // PV in [-1, 1]: Topological relief & ridge fold
    public readonly float BaseElevation;   // Spline-resolved base height in meters
    public readonly float ReliefAmplitude; // Local ridge/valley amplitude
    public readonly float SurfaceElevation;// Final composite terrain elevation (before fluvial incision)

    public MacroTerrainSample(
        float continentalness,
        float erosion,
        float peaksAndValleys,
        float baseElevation,
        float reliefAmplitude,
        float surfaceElevation)
    {
        Continentalness = continentalness;
        Erosion = erosion;
        PeaksAndValleys = peaksAndValleys;
        BaseElevation = baseElevation;
        ReliefAmplitude = reliefAmplitude;
        SurfaceElevation = surfaceElevation;
    }
}

/// <summary>
/// Pure C#, 0-allocation 4-octave SIMD-ready Continental Noise Engine.
/// Generates macro-geomorphology: Continentalness, Erosion, Peaks & Valleys, and 3D Cavity/Overhang modulation.
/// Evaluated via Cubic Hermite Splines for smooth C1 transitions without stepped terrace artifacts.
/// </summary>
public sealed class ContinentalNoiseEngine
{
    private readonly ulong _worldSeed;

    // Fixed Hermite spline knots for Continentalness -> Base Elevation (Meters)
    // Sea level is unified at Y = 56.0m. Deep ocean trenches descend to Y = -164m (220m deep); massifs reach Y = 210m+.
    private static readonly HermiteKnot[] ContinentalSplineKnots = new HermiteKnot[]
    {
        new(-1.00f, -164.0f,  95.0f), // Deep Abyssal Trench (220m depth below Y = 56m)
        new(-0.65f,  -88.0f, 145.0f), // Bathyal Continental Drop-Off (144m depth)
        new(-0.35f,   30.0f,  60.0f), // Continental Shelf
        new(-0.05f,   54.5f,  22.0f), // Coastal Shoreline (Sea Level Y = 56m)
        new( 0.20f,   66.0f,  35.0f), // Alluvial Coastal Plains
        new( 0.45f,  100.0f,  70.0f), // Rolling Midland Hills & Plateaus
        new( 0.70f,  150.0f, 120.0f), // Sub-Alpine Mountain Foothills
        new( 1.00f,  210.0f, 160.0f)  // Giant Continental Massif Summit Core
    };

    // Fixed Hermite spline knots for Erosion -> Relief Roughness Multiplier
    // High erosion (E -> 1) flattens relief into floodplains; low erosion (E -> -1) leaves rugged arêtes.
    private static readonly HermiteKnot[] ErosionSplineKnots = new HermiteKnot[]
    {
        new(-1.00f, 1.45f, -0.40f), // Extremely rugged, jagged, unweathered arêtes
        new(-0.30f, 1.00f, -0.65f), // Moderate alpine relief
        new( 0.20f, 0.55f, -0.50f), // Rolling hills
        new( 0.65f, 0.20f, -0.30f), // Eroded peneplains
        new( 1.00f, 0.08f, -0.05f)  // Flat alluvial floodplains / river basins
    };

    public ContinentalNoiseEngine(ulong worldSeed)
    {
        _worldSeed = worldSeed;
    }

    /// <summary>
    /// Evaluates Cubic Hermite spline at parameter t across sorted knots.
    /// Returns smooth C1 interpolated value without stepping artifacts.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float EvaluateHermiteSpline(ReadOnlySpan<HermiteKnot> knots, float t)
    {
        if (knots.Length == 0) return 0.0f;
        if (t <= knots[0].T) return knots[0].Value;
        if (t >= knots[^1].T) return knots[^1].Value;

        // Find interval
        int i = 0;
        while (i < knots.Length - 1 && knots[i + 1].T < t)
        {
            i++;
        }

        ref readonly HermiteKnot k0 = ref knots[i];
        ref readonly HermiteKnot k1 = ref knots[i + 1];

        float dt = k1.T - k0.T;
        if (dt <= 1e-6f) return k0.Value;

        float u = (t - k0.T) / dt;
        float u2 = u * u;
        float u3 = u2 * u;

        // Hermite basis functions
        float h00 = 2.0f * u3 - 3.0f * u2 + 1.0f;
        float h10 = u3 - 2.0f * u2 + u;
        float h01 = -2.0f * u3 + 3.0f * u2;
        float h11 = u3 - u2;

        return h00 * k0.Value + h10 * (k0.Tangent * dt) + h01 * k1.Value + h11 * (k1.Tangent * dt);
    }

    /// <summary>
    /// Evaluates 4-octave Continentalness noise parameter in [-1.0, 1.0].
    /// Large spatial wavelength (~600m - 1200m).
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public float SampleContinentalness(float x, float z)
    {
        // Super-continental tectonic octave (~1.5–4 km ocean basins) + macro continental features
        ulong seed = _worldSeed ^ 0x9E3779B97F4A7C15UL;
        float n0 = DeterministicNoise3D.Noise2D(seed ^ 0xA24BAED4963EE407UL, x * 0.00055f, z * 0.00055f);
        float n1 = DeterministicNoise3D.Noise2D(seed, x * 0.0035f, z * 0.0035f);
        float n2 = DeterministicNoise3D.Noise2D(seed ^ 0x517CC1B727220A95UL, x * 0.0080f, z * 0.0080f);
        float n3 = DeterministicNoise3D.Noise2D(seed ^ 0x3141592653589793UL, x * 0.0180f, z * 0.0180f);
        float n4 = DeterministicNoise3D.Noise2D(seed ^ 0x2718281828459045UL, x * 0.0400f, z * 0.0400f);

        float combined = n0 * 0.36f + n1 * 0.44f + n2 * 0.16f + n3 * 0.08f + n4 * 0.04f;
        return Math.Clamp(combined * 1.75f, -1.0f, 1.0f);
    }

    /// <summary>
    /// Evaluates wavelength-selective Beer-Lambert RGB underwater light transmittance at depth.
    /// Red attenuates fastest (4.5*k), green intermediate (1.4*k), blue deepest (0.75*k).
    /// Zero heap allocations.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static System.Numerics.Vector3 EvaluateBeerLambertUnderwaterLight(float depthMeters, float extinctionK = 0.06f)
    {
        float d = MathF.Max(0.0f, depthMeters);
        float k = Math.Clamp(extinctionK, 0.005f, 0.5f);
        return new System.Numerics.Vector3(
            MathF.Exp(-4.5f * k * d),
            MathF.Exp(-1.4f * k * d),
            MathF.Exp(-0.75f * k * d));
    }

    /// <summary>
    /// Evaluates 4-octave Erosion noise parameter in [-1.0, 1.0].
    /// Medium-low spatial wavelength (~300m - 700m).
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public float SampleErosion(float x, float z)
    {
        ulong seed = _worldSeed ^ 0xD1B54A32D192ED03UL;
        float n1 = DeterministicNoise3D.Noise2D(seed, x * 0.0022f, z * 0.0022f);
        float n2 = DeterministicNoise3D.Noise2D(seed ^ 0xBB40E64DA205B064UL, x * 0.0051f, z * 0.0051f);
        float n3 = DeterministicNoise3D.Noise2D(seed ^ 0x76B9ED1B54A32D19UL, x * 0.0120f, z * 0.0120f);
        float n4 = DeterministicNoise3D.Noise2D(seed ^ 0x8A14E1B54A32D192UL, x * 0.0260f, z * 0.0260f);

        float combined = n1 * 0.50f + n2 * 0.30f + n3 * 0.14f + n4 * 0.06f;
        return Math.Clamp(combined, -1.0f, 1.0f);
    }

    /// <summary>
    /// Evaluates 4-octave Peaks and Valleys noise parameter in [-1.0, 1.0].
    /// Medium-high spatial wavelength (~100m - 350m).
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public float SamplePeaksAndValleys(float x, float z)
    {
        ulong seed = _worldSeed ^ 0xA5A5A5A55A5A5A5AUL;
        float n1 = DeterministicNoise3D.Noise2D(seed, x * 0.0055f, z * 0.0055f);
        float n2 = DeterministicNoise3D.Noise2D(seed ^ 0xC3C3C3C33C3C3C3CUL, x * 0.0135f, z * 0.0135f);
        float n3 = DeterministicNoise3D.Noise2D(seed ^ 0xF0F0F0F00F0F0F0FUL, x * 0.0310f, z * 0.0310f);
        float n4 = DeterministicNoise3D.Noise2D(seed ^ 0x0F0F0F0FF0F0F0F0UL, x * 0.0720f, z * 0.0720f);

        float combined = n1 * 0.52f + n2 * 0.28f + n3 * 0.13f + n4 * 0.07f;
        return Math.Clamp(combined, -1.0f, 1.0f);
    }

    /// <summary>
    /// Computes full surface macro terrain sample at coordinates (x, z).
    /// 0 heap allocations, fully deterministic.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public MacroTerrainSample SampleTerrainAt(float x, float z)
    {
        float c = SampleContinentalness(x, z);
        float e = SampleErosion(x, z);
        float pv = SamplePeaksAndValleys(x, z);

        // 1. Spline-resolved base elevation from Continentalness
        float baseElevation = EvaluateHermiteSpline(ContinentalSplineKnots, c);

        // 2. Erosion roughness damping factor
        float erosionFactor = EvaluateHermiteSpline(ErosionSplineKnots, e);

        // 3. Peaks & Valleys folded ridge calculation (knife-edge arêtes where |PV| ~ 0)
        // Fold function: 1.0 - 2.0 * |pv| produces razor ridgelines at 0, troughs at +/-1
        float ridgeFold = 1.0f - 2.0f * MathF.Abs(pv);

        // Max relief amplitude increases in continental highlands
        float massifMultiplier = Math.Clamp((c + 0.3f) / 1.3f, 0.1f, 1.5f);
        float maxRelief = 35.0f * massifMultiplier;
        float reliefAmplitude = maxRelief * erosionFactor;

        float surfaceElevation = baseElevation + ridgeFold * reliefAmplitude;

        return new MacroTerrainSample(c, e, pv, baseElevation, reliefAmplitude, surfaceElevation);
    }

    /// <summary>
    /// Evaluates 3D Cavity and Overhang density modulation at world point (x, y, z).
    /// Returns continuous 3D density:
    /// > 0.0f => Solid rock substrate.
    /// <= 0.0f => Air cavity / overhang / natural arch.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public float Sample3DDensity(float x, float y, float z, in MacroTerrainSample macro)
    {
        // Distance above surface
        float distFromSurface = macro.SurfaceElevation - y;

        // Far above ground is always air; deep bedrock (> 40m below surface) is solid rock
        if (distFromSurface < -16.0f) return -10.0f;
        if (distFromSurface > 40.0f) return 10.0f;

        // 3D noise for natural arches, hollow alcoves, and overhangs
        ulong seed3D = _worldSeed ^ 0x6A09E667F3BCC908UL;
        float n3D_1 = DeterministicNoise3D.Noise3D(seed3D, x * 0.035f, y * 0.035f, z * 0.035f);
        float n3D_2 = DeterministicNoise3D.Noise3D(seed3D ^ 0xBB67AE8584CAA73BUL, x * 0.085f, y * 0.085f, z * 0.085f);
        float cavityNoise = n3D_1 * 0.72f + n3D_2 * 0.28f;

        // Overhangs are prominent in rugged mountain terrain with low erosion
        float overhangIntensity = (1.0f - macro.Erosion * 0.5f) * 6.5f;

        // Density field: positive = solid, negative = air
        float density = distFromSurface + cavityNoise * overhangIntensity;
        return density;
    }
}
