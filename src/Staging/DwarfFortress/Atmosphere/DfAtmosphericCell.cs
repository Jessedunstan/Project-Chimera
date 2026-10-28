using System.Runtime.InteropServices;

namespace Chimera.Staging.DwarfFortress.Atmosphere;

/// <summary>
/// Unmanaged 2D/3D atmospheric grid cell representing local weather, cloud density, and evil corruption.
/// Zero heap allocations, sequential packed layout.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct DfAtmosphericCell
{
    public DfPrecipitationType Precipitation;
    public float PrecipitationIntensity; // [0.0..1.0]
    public float CloudDensity;            // [0.0..1.0]
    public float WindSpeedX;              // m/s
    public float WindSpeedZ;              // m/s
    public float EvilTaint;               // [0.0..1.0]
    public float SurfaceAccumulationMm;   // Millimeters of liquid/snow/sludge on ground

    public DfAtmosphericCell(
        DfPrecipitationType precipitation,
        float intensity = 0.5f,
        float cloudDensity = 0.5f,
        float windX = 2.0f,
        float windZ = 0.0f,
        float evilTaint = 0.0f)
    {
        Precipitation = precipitation;
        PrecipitationIntensity = intensity;
        CloudDensity = cloudDensity;
        WindSpeedX = windX;
        WindSpeedZ = windZ;
        EvilTaint = evilTaint;
        SurfaceAccumulationMm = 0.0f;
    }
}
