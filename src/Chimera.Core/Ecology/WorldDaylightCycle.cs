using System;
using System.Runtime.CompilerServices;
using Chimera.Core.WorldGen.CavernBiomes;

namespace Chimera.Core.Ecology;

/// <summary>
/// Deterministic, 0-byte steady-state GC world day/night circadian cycle helper in <c>Chimera.Core.Ecology</c>.
/// Evaluates normalized solar illumination <c>Daylight01</c> [0, 1] directly from 60Hz <c>ulong microTickIndex</c>
/// using the unified celestial ephemeris in <see cref="CavernAtmosphereBlender.EvaluateDayNight"/>.
/// </summary>
public static class WorldDaylightCycle
{
    public const ulong DefaultDayLengthTicks = CavernAtmosphereBlender.DefaultDayLengthTicks;

    /// <summary>
    /// Computes deterministic surface <c>Daylight01</c> in [0, 1] from 60Hz <paramref name="microTickIndex"/> (0B GC).
    /// 0.0 = midnight, 1.0 = solar noon.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float ComputeDaylight01(ulong microTickIndex)
        => CavernAtmosphereBlender.EvaluateDayNight(microTickIndex, DefaultDayLengthTicks).Daylight01;

    /// <summary>
    /// Computes deterministic surface <c>Daylight01</c> in [0, 1] for a custom <paramref name="dayLengthTicks"/> period (0B GC).
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float ComputeDaylight01(ulong microTickIndex, ulong dayLengthTicks)
        => CavernAtmosphereBlender.EvaluateDayNight(microTickIndex, dayLengthTicks).Daylight01;

    /// <summary>
    /// Evaluates the complete deterministic celestial ephemeris state at <paramref name="microTickIndex"/> (0B GC).
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static CelestialDayNightState Evaluate(ulong microTickIndex, ulong dayLengthTicks = DefaultDayLengthTicks)
        => CavernAtmosphereBlender.EvaluateDayNight(microTickIndex, dayLengthTicks);

    /// <summary>
    /// Normalized nocturnal predator drive [0, 1], peaking at midnight (1.0) and subsiding at noon (0.0).
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float ComputeNocturnalActivity01(float daylight01)
        => 1.0f - Math.Clamp(daylight01, 0.0f, 1.0f);

    /// <summary>
    /// Smooth crepuscular/twilight activity peak [0, 1] around dawn and dusk (Daylight01 near 0.5).
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float ComputeTwilightActivity01(float daylight01)
    {
        float d = Math.Clamp(daylight01, 0.0f, 1.0f);
        return Math.Clamp(4.0f * d * (1.0f - d), 0.0f, 1.0f);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static bool IsDiurnalActiveWindow(float daylight01)
        => Math.Clamp(daylight01, 0.0f, 1.0f) >= 0.35f;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static bool IsNocturnalActiveWindow(float daylight01)
        => Math.Clamp(daylight01, 0.0f, 1.0f) < 0.50f;
}
