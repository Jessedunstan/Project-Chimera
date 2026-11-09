using System;
using System.Runtime.CompilerServices;
using Chimera.Core.Macro.Materials;

namespace Chimera.Staging.UnifiedPhysics;

/// <summary>
/// Unmanaged constitutive tensor cache for ultra-fast zero-allocation physics evaluations.
/// Eliminates dictionary lookups and heap churn during 60Hz lattice sweeps.
/// </summary>
public readonly struct MaterialTensorProperties
{
    public readonly ushort MaterialCode;
    public readonly float DensityKgM3;
    public readonly float ShearYieldKPa;
    public readonly float CompressiveYieldKPa;
    public readonly float MeltingPointK;
    public readonly float BoilingPointK;
    public readonly float SpecificHeat;
    public readonly float ThermalConductivity;
    public readonly float ViscosityDrag;        // Fluid kinetic drag (water = 0.05, mud = 0.40)
    public readonly float InternalFrictionAngle; // Granular angle of repose (degrees, e.g. 35 deg)
    public readonly ushort MoltenProductCode;    // MaterialCode when melted (e.g. Ice -> LiquidWater, Rock -> LiquidMagma)

    public MaterialTensorProperties(
        ushort materialCode,
        float densityKgM3,
        float shearYieldKPa,
        float compressiveYieldKPa,
        float meltingPointK,
        float boilingPointK,
        float specificHeat,
        float thermalConductivity,
        float viscosityDrag,
        float internalFrictionAngle,
        ushort moltenProductCode)
    {
        MaterialCode = materialCode;
        DensityKgM3 = densityKgM3;
        ShearYieldKPa = shearYieldKPa;
        CompressiveYieldKPa = compressiveYieldKPa;
        MeltingPointK = meltingPointK;
        BoilingPointK = boilingPointK;
        SpecificHeat = specificHeat;
        ThermalConductivity = thermalConductivity;
        ViscosityDrag = viscosityDrag;
        InternalFrictionAngle = internalFrictionAngle;
        MoltenProductCode = moltenProductCode;
    }

    public static MaterialTensorProperties DefaultSolid => new(
        materialCode: 50, // RockLimestone default
        densityKgM3: 2600f,
        shearYieldKPa: 200.0f,
        compressiveYieldKPa: 3000.0f,
        meltingPointK: 1500f,
        boilingPointK: 2800f,
        specificHeat: 800f,
        thermalConductivity: 2.5f,
        viscosityDrag: 0.8f,
        internalFrictionAngle: 38f,
        moltenProductCode: (ushort)MaterialId.LiquidMagma
    );

    public static MaterialTensorProperties Water => new(
        materialCode: (ushort)MaterialId.LiquidWater,
        densityKgM3: 1000f,
        shearYieldKPa: 0.0f,
        compressiveYieldKPa: 0.0f,
        meltingPointK: 273.15f,
        boilingPointK: 373.15f,
        specificHeat: 4184f,
        thermalConductivity: 0.6f,
        viscosityDrag: 0.02f,
        internalFrictionAngle: 0.0f,
        moltenProductCode: (ushort)MaterialId.LiquidWater
    );

    public static MaterialTensorProperties Ice => new(
        materialCode: (ushort)MaterialId.SolidIce,
        densityKgM3: 917f,
        shearYieldKPa: 150.0f,
        compressiveYieldKPa: 800.0f,
        meltingPointK: 273.15f,
        boilingPointK: 373.15f,
        specificHeat: 2090f,
        thermalConductivity: 2.2f,
        viscosityDrag: 0.5f,
        internalFrictionAngle: 25f,
        moltenProductCode: (ushort)MaterialId.LiquidWater
    );

    public static MaterialTensorProperties Magma => new(
        materialCode: (ushort)MaterialId.LiquidMagma,
        densityKgM3: 2700f,
        shearYieldKPa: 0.0f,
        compressiveYieldKPa: 0.0f,
        meltingPointK: 1100.0f,
        boilingPointK: 2500.0f,
        specificHeat: 1000f,
        thermalConductivity: 4.5f,
        viscosityDrag: 0.35f,
        internalFrictionAngle: 0.0f,
        moltenProductCode: (ushort)MaterialId.LiquidMagma
    );
}

/// <summary>
/// Fast direct-indexed table of MaterialTensorProperties for all materials.
/// </summary>
public static class MaterialTensorLookup
{
    private const int TableCapacity = 1024;
    private static readonly MaterialTensorProperties[] Tensors = new MaterialTensorProperties[TableCapacity];

    static MaterialTensorLookup()
    {
        // 1. Fill default fallbacks
        for (int i = 0; i < TableCapacity; i++)
        {
            Tensors[i] = MaterialTensorProperties.DefaultSolid;
        }

        // 2. Populate from Core MaterialRegistry where available
        foreach (var mat in MaterialRegistry.AllMaterials)
        {
            int code = (int)mat.Id;
            if (code >= 0 && code < TableCapacity)
            {
                ushort moltenCode = mat.Id == MaterialId.SolidIce 
                    ? (ushort)MaterialId.LiquidWater 
                    : (ushort)MaterialId.LiquidMagma;

                float viscosity = mat.Category == MaterialCategory.Soil ? 0.35f : 0.8f;
                float frictionAngle = mat.Category == MaterialCategory.Soil ? 30.0f : 40.0f;

                Tensors[code] = new MaterialTensorProperties(
                    materialCode: (ushort)code,
                    densityKgM3: Math.Max(100f, mat.SolidDensity),
                    shearYieldKPa: Math.Max(10.0f, mat.ShearYield),
                    compressiveYieldKPa: Math.Max(50.0f, mat.CompressiveYield),
                    meltingPointK: Math.Max(200f, mat.MeltingPointK),
                    boilingPointK: Math.Max(300f, mat.BoilingPointK),
                    specificHeat: Math.Max(100f, mat.SpecificHeat),
                    thermalConductivity: 1.5f,
                    viscosityDrag: viscosity,
                    internalFrictionAngle: frictionAngle,
                    moltenProductCode: moltenCode
                );
            }
        }

        // 3. Explicit override for Water, Ice, and Magma
        Tensors[(int)MaterialId.LiquidWater] = MaterialTensorProperties.Water;
        Tensors[(int)MaterialId.SolidIce] = MaterialTensorProperties.Ice;
        Tensors[(int)MaterialId.LiquidMagma] = MaterialTensorProperties.Magma;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static ref readonly MaterialTensorProperties GetTensor(ushort materialCode)
    {
        if (materialCode < TableCapacity)
        {
            return ref Tensors[materialCode];
        }
        return ref Tensors[0];
    }
}
