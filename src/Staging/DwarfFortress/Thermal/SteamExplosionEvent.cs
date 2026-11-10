using System.Runtime.InteropServices;
using SVector3 = System.Numerics.Vector3;

namespace Chimera.Staging.DwarfFortress.Thermal;

/// <summary>
/// Unmanaged event payload emitted during a hydrothermal flash-steam explosion.
/// Zero heap allocations.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct SteamExplosionEvent
{
    public SVector3 Position;
    public SVector3 ImpulseVector;
    public float PressureKPa;
    public float TemperatureKelvin;
    public float SteamVolumeLiters;
    public int QuenchedObsidianCount;
    public bool ShatteredRock;

    public SteamExplosionEvent(
        SVector3 position,
        SVector3 impulseVector,
        float pressureKPa,
        float temperatureKelvin,
        float steamVolumeLiters,
        int quenchedCount,
        bool shatteredRock)
    {
        Position = position;
        ImpulseVector = impulseVector;
        PressureKPa = pressureKPa;
        TemperatureKelvin = temperatureKelvin;
        SteamVolumeLiters = steamVolumeLiters;
        QuenchedObsidianCount = quenchedCount;
        ShatteredRock = shatteredRock;
    }
}
