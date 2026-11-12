using System;
using System.Numerics;
using System.Runtime.InteropServices;

namespace Chimera.Staging.AtmosphericWeather;

public enum WeatherPhenomenon : byte
{
    ClearSky = 0,
    ScatteredClouds = 1,
    Overcast = 2,
    LightDrizzle = 3,
    OrographicDownpour = 4,
    MountainSnow = 5,
    Thunderstorm = 6
}

[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct AtmosphericCellState
{
    public float TemperatureKelvin; // e.g. 293.15 K (20 C)
    public float PressureHPa; // e.g. 1013.25 hPa baseline
    public float RelativeHumidity; // 0.0 to 1.0
    public float CloudDensity; // 0.0 to 1.0 (liquid water path)
    public Vector3 WindVelocity; // m/s
    public float PrecipitationRateMmHr; // mm/hr rainfall
    public WeatherPhenomenon Phenomenon;

    public readonly float TemperatureCelsius => TemperatureKelvin - 273.15f;
    public readonly bool IsPrecipitating => PrecipitationRateMmHr > 0.1f;
}
