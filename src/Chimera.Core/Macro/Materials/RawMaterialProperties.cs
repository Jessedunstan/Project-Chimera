using System;
using Chimera.Core.MathEngine.Materials;

namespace Chimera.Core.Macro.Materials;

/// <summary>
/// Canonical 17 non-box single-voxel break shapes matching ChimeraForge's voxel_debris.py.
/// Used when a single detached voxel (count == 1) breaks off a smooth mesh or terrain cell.
/// </summary>
public enum SingleVoxelBreakShape : byte
{
    WoodChip = 0,
    StoneChunk = 1,
    SlateFlake = 2,
    ObsidianShard = 3,
    CrystalSplinter = 4,
    MetalShard = 5,
    OreNugget = 6,
    SoilClod = 7,
    ClayLump = 8,
    SandClump = 9,
    BoneSplinter = 10,
    FleshGib = 11,
    LeafCluster = 12,
    IceShard = 13,
    CoalChunk = 14,
    DropletSplash = 15,
    WispPuff = 16
}

/// <summary>
/// Unmanaged struct representing raw Dwarf Fortress physical material constants and mechanical tensors.
/// Zero GC allocations. Provides exact conversions to SI units and projections to PhysicalMaterialParameters.
/// </summary>
public readonly struct RawMaterialProperties : IEquatable<RawMaterialProperties>
{
    public MaterialId Id { get; }
    public MaterialCategory Category { get; }

    /// <summary>
    /// Physical solid density in kg / m^3 (e.g. Iron: 7850, Granite: 2600, Gold: 19320, Adamantine: 200).
    /// </summary>
    public float SolidDensity { get; }

    /// <summary>
    /// Specific heat capacity in J / (kg * K) (e.g. Iron: 450, Rock: 800, Water: 4184).
    /// </summary>
    public float SpecificHeat { get; }

    /// <summary>
    /// Melting point in Kelvin (phase change Solid -> Liquid).
    /// </summary>
    public float MeltingPointK { get; }

    /// <summary>
    /// Boiling point in Kelvin (phase change Liquid -> Gas).
    /// </summary>
    public float BoilingPointK { get; }

    // --- Mechanical Strength Tensors (kPa = 10^3 N/m^2) ---
    public float ImpactYield { get; }
    public float ImpactFracture { get; }
    public float ImpactStrainAtYield { get; }

    public float CompressiveYield { get; }
    public float CompressiveFracture { get; }
    public float CompressiveStrainAtYield { get; }

    public float TensileYield { get; }
    public float TensileFracture { get; }
    public float TensileStrainAtYield { get; }

    public float ShearYield { get; }
    public float ShearFracture { get; }
    public float ShearStrainAtYield { get; }

    /// <summary>
    /// Sharpness multiplier for cutting edges (e.g. Iron: 10,000, Obsidian: 100,000, Diamond: 100,000).
    /// </summary>
    public float MaxEdge { get; }

    /// <summary>
    /// Canonical single-voxel break shape when 1 voxel detaches (zero square cubes).
    /// </summary>
    public SingleVoxelBreakShape BreakShape { get; }

    public static string GetBreakShapeId(SingleVoxelBreakShape shape) => shape switch
    {
        SingleVoxelBreakShape.WoodChip => "wood_chip",
        SingleVoxelBreakShape.StoneChunk => "stone_chunk",
        SingleVoxelBreakShape.SlateFlake => "slate_flake",
        SingleVoxelBreakShape.ObsidianShard => "obsidian_shard",
        SingleVoxelBreakShape.CrystalSplinter => "crystal_splinter",
        SingleVoxelBreakShape.MetalShard => "metal_shard",
        SingleVoxelBreakShape.OreNugget => "ore_nugget",
        SingleVoxelBreakShape.SoilClod => "soil_clod",
        SingleVoxelBreakShape.ClayLump => "clay_lump",
        SingleVoxelBreakShape.SandClump => "sand_clump",
        SingleVoxelBreakShape.BoneSplinter => "bone_splinter",
        SingleVoxelBreakShape.FleshGib => "flesh_gib",
        SingleVoxelBreakShape.LeafCluster => "leaf_cluster",
        SingleVoxelBreakShape.IceShard => "ice_shard",
        SingleVoxelBreakShape.CoalChunk => "coal_chunk",
        SingleVoxelBreakShape.DropletSplash => "droplet_splash",
        SingleVoxelBreakShape.WispPuff => "wisp_puff",
        _ => "stone_chunk"
    };

    public static SingleVoxelBreakShape ResolveDefaultBreakShape(MaterialId id, MaterialCategory category)
    {
        return id switch
        {
            MaterialId.WoodOak or MaterialId.WoodPine or MaterialId.WoodRedwood or MaterialId.WoodTowerCap => SingleVoxelBreakShape.WoodChip,
            MaterialId.FloraLeaves or MaterialId.FloraNeedleLeaves or MaterialId.FloraPlumpHelmet or MaterialId.FloraSporeCap or MaterialId.FloraBioluminescentFungus or MaterialId.FloraVine or MaterialId.FloraCaveWheat => SingleVoxelBreakShape.LeafCluster,
            MaterialId.Bone => SingleVoxelBreakShape.BoneSplinter,
            MaterialId.SoilClay => SingleVoxelBreakShape.ClayLump,
            MaterialId.SoilSand => SingleVoxelBreakShape.SandClump,
            MaterialId.SoilLoam or MaterialId.SoilSilt or MaterialId.SoilPeat or MaterialId.SoilHumus => SingleVoxelBreakShape.SoilClod,
            MaterialId.RockSlate or MaterialId.RockShale or MaterialId.RockSchist => SingleVoxelBreakShape.SlateFlake,
            MaterialId.RockObsidian => SingleVoxelBreakShape.ObsidianShard,
            MaterialId.RockBituminousCoal or MaterialId.RockLignite => SingleVoxelBreakShape.CoalChunk,
            MaterialId.GemDiamond or MaterialId.GemRuby or MaterialId.GemEmerald or MaterialId.GemSapphire or MaterialId.GemAmethyst or MaterialId.GemCrystal or MaterialId.GemOpal or MaterialId.GemLapisLazuli => SingleVoxelBreakShape.CrystalSplinter,
            MaterialId.SolidIce or MaterialId.SolidSnow => SingleVoxelBreakShape.IceShard,
            MaterialId.LiquidWater or MaterialId.LiquidMagma => SingleVoxelBreakShape.DropletSplash,
            _ => category switch
            {
                MaterialCategory.Soil => SingleVoxelBreakShape.SoilClod,
                MaterialCategory.Organic => SingleVoxelBreakShape.WoodChip,
                MaterialCategory.Metal => SingleVoxelBreakShape.MetalShard,
                MaterialCategory.Gem => SingleVoxelBreakShape.CrystalSplinter,
                MaterialCategory.Ore => SingleVoxelBreakShape.OreNugget,
                MaterialCategory.Liquid => SingleVoxelBreakShape.DropletSplash,
                MaterialCategory.Gas => SingleVoxelBreakShape.WispPuff,
                MaterialCategory.MetamorphicRock => SingleVoxelBreakShape.SlateFlake,
                _ => SingleVoxelBreakShape.StoneChunk
            }
        };
    }

    public RawMaterialProperties(
        MaterialId id,
        MaterialCategory category,
        float solidDensity,
        float specificHeat,
        float meltingPointK,
        float boilingPointK,
        float impactYield,
        float impactFracture,
        float impactStrainAtYield,
        float compressiveYield,
        float compressiveFracture,
        float compressiveStrainAtYield,
        float tensileYield,
        float tensileFracture,
        float tensileStrainAtYield,
        float shearYield,
        float shearFracture,
        float shearStrainAtYield,
        float maxEdge = 10000.0f,
        SingleVoxelBreakShape? breakShape = null)
    {
        Id = id;
        Category = category;
        SolidDensity = MathF.Max(0.01f, solidDensity);
        SpecificHeat = MathF.Max(1.0f, specificHeat);
        MeltingPointK = MathF.Max(0.0f, meltingPointK);
        BoilingPointK = MathF.Max(MeltingPointK, boilingPointK);

        ImpactYield = MathF.Max(1.0f, impactYield);
        ImpactFracture = MathF.Max(ImpactYield, impactFracture);
        ImpactStrainAtYield = MathF.Max(1.0f, impactStrainAtYield);

        CompressiveYield = MathF.Max(1.0f, compressiveYield);
        CompressiveFracture = MathF.Max(CompressiveYield, compressiveFracture);
        CompressiveStrainAtYield = MathF.Max(1.0f, compressiveStrainAtYield);

        TensileYield = MathF.Max(1.0f, tensileYield);
        TensileFracture = MathF.Max(TensileYield, tensileFracture);
        TensileStrainAtYield = MathF.Max(1.0f, tensileStrainAtYield);

        ShearYield = MathF.Max(1.0f, shearYield);
        ShearFracture = MathF.Max(ShearYield, shearFracture);
        ShearStrainAtYield = MathF.Max(1.0f, shearStrainAtYield);

        MaxEdge = MathF.Max(1.0f, maxEdge);
        BreakShape = breakShape ?? ResolveDefaultBreakShape(id, category);
    }

    /// <summary>
    /// Computes Young's Modulus in Pascals using Dwarf Fortress standard formula:
    /// E = (Yield / StrainAtYield) * 10^8 Pa
    /// </summary>
    public static float CalculateYoungsModulusPa(float yieldKpa, float strainAtYield)
    {
        if (strainAtYield <= 1e-4f) return 0.0f;
        return (yieldKpa / strainAtYield) * 1e8f;
    }

    /// <summary>
    /// Tensile Young's Modulus in Pascals (Pa).
    /// </summary>
    public float TensileYoungsModulusPa => CalculateYoungsModulusPa(TensileYield, TensileStrainAtYield);

    /// <summary>
    /// Compressive Young's Modulus in Pascals (Pa).
    /// </summary>
    public float CompressiveYoungsModulusPa => CalculateYoungsModulusPa(CompressiveYield, CompressiveStrainAtYield);

    /// <summary>
    /// Material indentation hardness in kPa, directly measuring yield resistance to plastic indentation/crushing.
    /// </summary>
    public float Hardness => ImpactYield;

    /// <summary>
    /// Longitudinal acoustic speed in meters per second: c = sqrt(E / rho).
    /// </summary>
    public float AcousticSpeedMs => SolidDensity > 0.01f && TensileYoungsModulusPa > 0.01f
        ? MathF.Sqrt(TensileYoungsModulusPa / SolidDensity)
        : 3000.0f;

    /// <summary>
    /// Converts Dwarf Fortress Degrees Urist to Kelvin:
    /// T_K = (T_U - 10000) / 1.8 + 273.15
    /// </summary>
    public static float UristToKelvin(float degreesUrist)
    {
        return ((degreesUrist - 10000.0f) / 1.8f) + 273.15f;
    }

    /// <summary>
    /// Converts Kelvin to Dwarf Fortress Degrees Urist:
    /// T_U = 10000 + (T_K - 273.15) * 1.8
    /// </summary>
    public static float KelvinToUrist(float kelvin)
    {
        return 10000.0f + ((kelvin - 273.15f) * 1.8f);
    }

    /// <summary>
    /// Projects raw DF material physical constants into normalized/continuous PhysicalMaterialParameters
    /// for integration with the slider-math-engine. Zero allocations.
    /// </summary>
    public PhysicalMaterialParameters ToPhysicalParameters()
    {
        // Tensile Yield in MPa (1 MPa = 1000 kPa)
        float tensileYieldMpa = TensileYield / 1000.0f;

        // Rigidity scaled to [0..1] based on Young's Modulus (e.g. Diamond ~1000 GPa = 1.0, Steel/Iron ~210 GPa = 0.6)
        float youngsGpa = MathF.Max(TensileYoungsModulusPa, CompressiveYoungsModulusPa) / 1e9f;
        float rigidity = Math.Clamp(youngsGpa / 350.0f, 0.05f, 1.0f);

        // Continuous phase-solidness factor from compressive yield: liquids have <= 10 kPa yield -> 0.0, solids -> 1.0.
        float solidness = Math.Clamp((CompressiveYield - 5.0f) / 50.0f, 0.0f, 1.0f);

        // Brittleness emerges continuously from lack of plastic elongation reserve (Fracture vs Yield),
        // compressive/tensile asymmetry, and stiffness-to-compliance balance — zero category switches.
        float yieldRatio = CompressiveYield / MathF.Max(1.0f, TensileYield);
        float plasticMargin = MathF.Max(0.0f, TensileFracture - TensileYield) / MathF.Max(1.0f, TensileYield);
        float elasticCleavage = 1.0f / (1.0f + (plasticMargin * 3.0f));
        float asym = Math.Clamp(MathF.Log10(MathF.Max(1.0f, yieldRatio)) * 0.45f, 0.0f, 0.65f);
        float strainCompliancePenalty = Math.Clamp(TensileStrainAtYield / 6000.0f, 0.0f, 0.45f);
        float rawBrittleness = (elasticCleavage * 0.62f)
            + (asym * 0.42f)
            + (rigidity * (1.0f - Math.Clamp(plasticMargin, 0.0f, 1.0f)) * 0.38f)
            - strainCompliancePenalty;
        float brittleness = solidness * Math.Clamp(rawBrittleness, 0.02f, 0.98f);

        // Malleability emerges inversely to brittleness and increases with plastic strain-hardening reserve.
        float malleability = solidness * Math.Clamp(
            (1.0f - brittleness)
            * (0.65f + Math.Clamp(plasticMargin * 0.45f, 0.0f, 0.35f))
            * Math.Clamp(1.10f - (TensileYield / 2_500_000.0f), 0.25f, 1.0f),
            0.03f,
            0.95f);

        // Thermal conductivity combines Debye lattice-phonon baseline (acoustic speed & density),
        // diamond/adamantine high-frequency phonon transport (c_s > 9 km/s), and metallic free-electron mobility.
        float basePhonon = Math.Clamp((TensileYoungsModulusPa / 3.5e12f) + (SolidDensity / 2.5e5f), 0.004f, 0.08f);
        float phononLatticeBoost = Math.Clamp((AcousticSpeedMs - 9000.0f) / 6000.0f, 0.0f, 1.0f);
        float metallicElectronBoost = solidness
            * Math.Clamp((SolidDensity - 3500.0f) / 6000.0f, 0.0f, 1.0f)
            * Math.Clamp(1.0f - (brittleness * 1.4f), 0.0f, 1.0f)
            * Math.Clamp(400.0f / MathF.Max(120.0f, SpecificHeat), 0.15f, 1.0f);
        float thermalConductivity = Math.Clamp(basePhonon + (phononLatticeBoost * 0.92f) + (metallicElectronBoost * 0.85f), 0.004f, 1.0f);

        // Surface friction derives from phase solidness, surface compliance (1 - rigidity), and polish/edge acuity (MaxEdge).
        float polishSlip = Math.Clamp((MaxEdge - 10000.0f) / 300000.0f, 0.0f, 0.25f);
        float friction = 0.05f + (solidness * Math.Clamp(0.72f - (rigidity * 0.22f) - polishSlip, 0.15f, 0.72f));

        return new PhysicalMaterialParameters(
            SolidDensity,
            rigidity,
            brittleness,
            malleability,
            thermalConductivity,
            SpecificHeat,
            MeltingPointK,
            BoilingPointK,
            friction,
            tensileYieldMpa
        );
    }

    /// <summary>
    /// Converts this raw property set into a full 6-tensor DfMaterialTensor struct.
    /// </summary>
    public DfMaterialTensor ToDfMaterialTensor()
    {
        return new DfMaterialTensor(
            materialCode: (ushort)Id,
            category: (byte)Category,
            flags: 0,
            solidDensity: SolidDensity,
            specificHeat: SpecificHeat,
            meltingPointK: MeltingPointK,
            boilingPointK: BoilingPointK,
            ignitePointK: 0f,
            heatDamagePointK: 0f,
            coldDamagePointK: 0f,
            impactYield: ImpactYield,
            impactFracture: ImpactFracture,
            impactStrainAtYield: ImpactStrainAtYield,
            compressiveYield: CompressiveYield,
            compressiveFracture: CompressiveFracture,
            compressiveStrainAtYield: CompressiveStrainAtYield,
            tensileYield: TensileYield,
            tensileFracture: TensileFracture,
            tensileStrainAtYield: TensileStrainAtYield,
            torsionYield: ShearYield,
            torsionFracture: ShearFracture,
            torsionStrainAtYield: ShearStrainAtYield,
            shearYield: ShearYield,
            shearFracture: ShearFracture,
            shearStrainAtYield: ShearStrainAtYield,
            bendingYield: TensileYield,
            bendingFracture: TensileFracture,
            bendingStrainAtYield: TensileStrainAtYield,
            maxEdge: MaxEdge
        );
    }

    public bool Equals(RawMaterialProperties other) => Id == other.Id;
    public override bool Equals(object? obj) => obj is RawMaterialProperties other && Equals(other);
    public override int GetHashCode() => (int)Id;
    public static bool operator ==(RawMaterialProperties left, RawMaterialProperties right) => left.Equals(right);
    public static bool operator !=(RawMaterialProperties left, RawMaterialProperties right) => !left.Equals(right);
}
