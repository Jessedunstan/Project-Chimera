using System;
using System.Runtime.InteropServices;
using Chimera.Core.Macro.Materials;

namespace Chimera.Core.Physics;

/// <summary>
/// Constitutive equation of state parameter tensor for any matter in Project Chimera.
/// Governs phase transitions, resistance to shearing/crushing, and granular repose angles.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public readonly struct MaterialYieldTensor
{
    public readonly float DensityKgM3;          // Bulk density (kg/m³)
    public readonly float Viscosity;            // Flow resistance / internal friction (0.0 = inviscid, 1.0 = highly viscous)
    public readonly float ShearYieldKPa;        // Maximum shear stress before rupture into granular rubble (kPa)
    public readonly float CompressiveYieldKPa;  // Maximum compressive load before collapse (kPa)
    public readonly ushort MeltingPointK;       // Temperature above which solid/rubble transitions to liquid (Kelvin)
    public readonly ushort FreezingPointK;      // Temperature below which liquid solidifies into solid (Kelvin)
    public readonly float RestAngleTan;         // Tangent of angle of repose (0.0 for liquids, ~0.65 for loose sand/rubble)

    public MaterialYieldTensor(
        float densityKgM3,
        float viscosity,
        float shearYieldKPa,
        float compressiveYieldKPa,
        ushort meltingPointK,
        ushort freezingPointK,
        float restAngleTan)
    {
        DensityKgM3 = densityKgM3;
        Viscosity = Math.Clamp(viscosity, 0f, 1f);
        ShearYieldKPa = MathF.Max(0f, shearYieldKPa);
        CompressiveYieldKPa = MathF.Max(0f, compressiveYieldKPa);
        MeltingPointK = meltingPointK;
        FreezingPointK = freezingPointK;
        RestAngleTan = MathF.Max(0f, restAngleTan);
    }

    // Default universal presets
    public static readonly MaterialYieldTensor Air = new(
        densityKgM3: 1.225f,
        viscosity: 0.001f,
        shearYieldKPa: 0f,
        compressiveYieldKPa: 0f,
        meltingPointK: 0,
        freezingPointK: 0,
        restAngleTan: 0f);

    public static readonly MaterialYieldTensor LiquidWater = new(
        densityKgM3: 1000f,
        viscosity: 0.02f,
        shearYieldKPa: 0f,
        compressiveYieldKPa: 0f,
        meltingPointK: 373, // Boil
        freezingPointK: 273, // Freeze
        restAngleTan: 0f);

    public static readonly MaterialYieldTensor SolidIce = new(
        densityKgM3: 917f,
        viscosity: 0.85f,
        shearYieldKPa: 1200f,
        compressiveYieldKPa: 3500f,
        meltingPointK: 273,
        freezingPointK: 273,
        restAngleTan: 0.75f);

    public static readonly MaterialYieldTensor SoilSand = new(
        densityKgM3: 1600f,
        viscosity: 0.45f,
        shearYieldKPa: 2.5f,
        compressiveYieldKPa: 30f,
        meltingPointK: 1980,
        freezingPointK: 0,
        restAngleTan: 0.65f); // ~33 degree angle of repose

    public static readonly MaterialYieldTensor SoilLoam = new(
        densityKgM3: 1400f,
        viscosity: 0.60f,
        shearYieldKPa: 6.0f,
        compressiveYieldKPa: 60f,
        meltingPointK: 1750,
        freezingPointK: 0,
        restAngleTan: 0.55f);

    public static readonly MaterialYieldTensor SoilClay = new(
        densityKgM3: 1750f,
        viscosity: 0.75f,
        shearYieldKPa: 15.0f,
        compressiveYieldKPa: 120f,
        meltingPointK: 1800,
        freezingPointK: 0,
        restAngleTan: 0.70f);

    public static readonly MaterialYieldTensor RockGranite = new(
        densityKgM3: 2650f,
        viscosity: 0.90f,
        shearYieldKPa: 25000f,      // 25 MPa
        compressiveYieldKPa: 130000f, // 130 MPa
        meltingPointK: 1485,
        freezingPointK: 1350,
        restAngleTan: 0.85f);

    public static readonly MaterialYieldTensor RockSandstone = new(
        densityKgM3: 2200f,
        viscosity: 0.80f,
        shearYieldKPa: 8000f,       // 8 MPa
        compressiveYieldKPa: 50000f,  // 50 MPa
        meltingPointK: 1600,
        freezingPointK: 1450,
        restAngleTan: 0.75f);

    public static readonly MaterialYieldTensor RockLimestone = new(
        densityKgM3: 2500f,
        viscosity: 0.85f,
        shearYieldKPa: 12000f,      // 12 MPa
        compressiveYieldKPa: 75000f,  // 75 MPa
        meltingPointK: 1550,
        freezingPointK: 1400,
        restAngleTan: 0.80f);

    public static readonly MaterialYieldTensor RockBasalt = new(
        densityKgM3: 2900f,
        viscosity: 0.92f,
        shearYieldKPa: 30000f,      // 30 MPa
        compressiveYieldKPa: 150000f, // 150 MPa
        meltingPointK: 1400,
        freezingPointK: 1250,
        restAngleTan: 0.88f);

    public static readonly MaterialYieldTensor LiquidMagma = new(
        densityKgM3: 2600f,
        viscosity: 0.70f,
        shearYieldKPa: 0f,
        compressiveYieldKPa: 0f,
        meltingPointK: 1800,
        freezingPointK: 1300,
        restAngleTan: 0.15f);

    private static readonly MaterialYieldTensor MetalFallback = new(7800f, 0.95f, 150000f, 400000f, 1811, 1750, 0.95f);
    private static readonly MaterialYieldTensor OreFallback = new(4500f, 0.85f, 40000f, 160000f, 1600, 1500, 0.85f);

    /// <summary>
    /// O(1) table lookup returning constitutive yield tensor for any material.
    /// </summary>
    public static MaterialYieldTensor Get(MaterialId materialId)
    {
        return materialId switch
        {
            MaterialId.None => Air,
            MaterialId.LiquidWater => LiquidWater,
            MaterialId.SolidIce => SolidIce,
            MaterialId.LiquidMagma => LiquidMagma,
            MaterialId.SoilSand => SoilSand,
            MaterialId.SoilLoam => SoilLoam,
            MaterialId.SoilClay => SoilClay,
            MaterialId.RockGranite => RockGranite,
            MaterialId.RockSandstone => RockSandstone,
            MaterialId.RockLimestone => RockLimestone,
            MaterialId.RockBasalt => RockBasalt,
            _ => (ushort)materialId switch
            {
                >= 1 and <= 49 => SoilLoam,
                >= 50 and <= 99 => RockSandstone,
                >= 100 and <= 249 => RockGranite,
                >= 250 and <= 299 => MetalFallback,
                >= 300 and <= 349 => OreFallback,
                _ => RockGranite
            }
        };
    }
}
