using System;
using System.Runtime.InteropServices;
using Chimera.Core.Macro.Materials;

namespace Chimera.Core.Macro.Anatomy;

public enum DfTissueType : byte
{
    Skin = 0,
    Fat = 1,
    Muscle = 2,
    Bone = 3,
    Cartilage = 4,
    Nerve = 5,
    Artery = 6
}

/// <summary>
/// Unmanaged struct representing a single anatomical tissue layer in Dwarf Fortress creature body plans.
/// Zero heap allocations.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public readonly struct DfTissueLayer
{
    public DfTissueType TissueType { get; }
    public float ThicknessMm { get; }
    public float Vascularity { get; } // Relative bleeding rate multiplier (e.g. Skin: 0.1, Muscle: 0.5, Artery: 3.0)
    public ushort MaterialCode { get; }

    public DfTissueLayer(DfTissueType tissueType, float thicknessMm, float vascularity, ushort materialCode)
    {
        TissueType = tissueType;
        ThicknessMm = MathF.Max(0.1f, thicknessMm);
        Vascularity = MathF.Max(0.0f, vascularity);
        MaterialCode = materialCode;
    }

    /// <summary>
    /// Gets the physical deformation and stress tensor for this tissue layer.
    /// </summary>
    public DfMaterialTensor GetTensor()
    {
        // Custom tissue physical tensors or fallback to registered materials
        return TissueType switch
        {
            DfTissueType.Skin => new DfMaterialTensor(
                materialCode: 201, category: 7, flags: 0,
                solidDensity: 1100f, specificHeat: 3400f, meltingPointK: 373f, boilingPointK: 450f,
                ignitePointK: 500f, heatDamagePointK: 330f, coldDamagePointK: 250f,
                impactYield: 15000f, impactFracture: 30000f, impactStrainAtYield: 1000f,
                compressiveYield: 15000f, compressiveFracture: 30000f, compressiveStrainAtYield: 1000f,
                tensileYield: 10000f, tensileFracture: 25000f, tensileStrainAtYield: 1200f,
                torsionYield: 10000f, torsionFracture: 25000f, torsionStrainAtYield: 1200f,
                shearYield: 10000f, shearFracture: 25000f, shearStrainAtYield: 1200f,
                bendingYield: 10000f, bendingFracture: 25000f, bendingStrainAtYield: 1200f,
                maxEdge: 100f),

            DfTissueType.Fat => new DfMaterialTensor(
                materialCode: 202, category: 7, flags: 0x2,
                solidDensity: 900f, specificHeat: 2500f, meltingPointK: 310f, boilingPointK: 420f,
                ignitePointK: 450f, heatDamagePointK: 320f, coldDamagePointK: 250f,
                impactYield: 2000f, impactFracture: 5000f, impactStrainAtYield: 2000f,
                compressiveYield: 2000f, compressiveFracture: 5000f, compressiveStrainAtYield: 2000f,
                tensileYield: 500f, tensileFracture: 1500f, tensileStrainAtYield: 2500f,
                torsionYield: 500f, torsionFracture: 1500f, torsionStrainAtYield: 2500f,
                shearYield: 500f, shearFracture: 1500f, shearStrainAtYield: 2500f,
                bendingYield: 500f, bendingFracture: 1500f, bendingStrainAtYield: 2500f,
                maxEdge: 10f),

            DfTissueType.Muscle => new DfMaterialTensor(
                materialCode: 203, category: 7, flags: 0,
                solidDensity: 1060f, specificHeat: 3500f, meltingPointK: 373f, boilingPointK: 450f,
                ignitePointK: 520f, heatDamagePointK: 335f, coldDamagePointK: 250f,
                impactYield: 25000f, impactFracture: 50000f, impactStrainAtYield: 800f,
                compressiveYield: 25000f, compressiveFracture: 50000f, compressiveStrainAtYield: 800f,
                tensileYield: 20000f, tensileFracture: 45000f, tensileStrainAtYield: 900f,
                torsionYield: 20000f, torsionFracture: 45000f, torsionStrainAtYield: 900f,
                shearYield: 20000f, shearFracture: 45000f, shearStrainAtYield: 900f,
                bendingYield: 20000f, bendingFracture: 45000f, bendingStrainAtYield: 900f,
                maxEdge: 100f),

            DfTissueType.Bone => new DfMaterialTensor(
                materialCode: 204, category: 7, flags: 0,
                solidDensity: 1850f, specificHeat: 1300f, meltingPointK: 1400f, boilingPointK: 2000f,
                ignitePointK: 800f, heatDamagePointK: 450f, coldDamagePointK: 200f,
                impactYield: 150000f, impactFracture: 200000f, impactStrainAtYield: 150f,
                compressiveYield: 150000f, compressiveFracture: 200000f, compressiveStrainAtYield: 150f,
                tensileYield: 100000f, tensileFracture: 140000f, tensileStrainAtYield: 180f,
                torsionYield: 80000f, torsionFracture: 120000f, torsionStrainAtYield: 200f,
                shearYield: 80000f, shearFracture: 120000f, shearStrainAtYield: 200f,
                bendingYield: 120000f, bendingFracture: 160000f, bendingStrainAtYield: 160f,
                maxEdge: 1000f),

            DfTissueType.Cartilage => new DfMaterialTensor(
                materialCode: 205, category: 7, flags: 0,
                solidDensity: 1150f, specificHeat: 3200f, meltingPointK: 373f, boilingPointK: 450f,
                ignitePointK: 550f, heatDamagePointK: 340f, coldDamagePointK: 250f,
                impactYield: 15000f, impactFracture: 30000f, impactStrainAtYield: 700f,
                compressiveYield: 15000f, compressiveFracture: 30000f, compressiveStrainAtYield: 700f,
                tensileYield: 12000f, tensileFracture: 25000f, tensileStrainAtYield: 800f,
                torsionYield: 12000f, torsionFracture: 25000f, torsionStrainAtYield: 800f,
                shearYield: 12000f, shearFracture: 25000f, shearStrainAtYield: 800f,
                bendingYield: 15000f, bendingFracture: 30000f, bendingStrainAtYield: 800f,
                maxEdge: 100f),

            _ => DfMaterialManifest.Get(MaterialCode)
        };
    }
}
