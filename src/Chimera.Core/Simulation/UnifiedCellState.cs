using System;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Chimera.Core.Simulation;

/// <summary>
/// Bitmask flags describing physical/ecological state of a <see cref="UnifiedCellState"/> cell.
/// </summary>
[Flags]
public enum UnifiedCellFlags : ushort
{
    None = 0,
    Active = 1 << 0,
    Solid = 1 << 1,
    Saturated = 1 << 2,
    Fluid = 1 << 3,
    Fractured = 1 << 4,
    MycelialNode = 1 << 5,
    InitializedFromVoxel = 1 << 6
}

/// <summary>
/// Blittable unmanaged multi-physics + trophic cell state (<c>88</c> bytes, Pack = 4)
/// unifying Thermal/Steam (Cluster 1), Structural/Seismic/Acoustics (Cluster 2),
/// Fluids/Darcy/Slurry (Cluster 3), and Trophic/Moisture/Mycelial (Cluster 4) fields.
/// Strictly 0-byte GC allocation, pure C# Model-View isolated.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct UnifiedCellState : IEquatable<UnifiedCellState>
{
    /// <summary>Canonical ambient reference temperature in Kelvin (20.0 °C).</summary>
    public const float DefaultTemperatureKelvin = 293.15f;

    /// <summary>Canonical Dwarf Fortress Urist temperature corresponding to <see cref="DefaultTemperatureKelvin"/>.</summary>
    public const float DefaultUristTemperature = 10080.0f;

    /// <summary>Invertible linear conversion slope between Urist temperature and Kelvin (1 K = 1.8 °U).</summary>
    public const float UristPerKelvinRatio = 1.8f;

    /// <summary>Maximum Einstein-Roscoe solid packing fraction before slurry lockup.</summary>
    public const float MaxSlurryPackingFraction = 0.55f;

    /// <summary>Default cell volumetric thermal capacity in J / K when material-specific density*cp is unset.</summary>
    public const float DefaultThermalCapacityJPerK = 1000.0f;

    /// <summary>Default bulk thermal conductivity in W / (m * K).</summary>
    public const float DefaultThermalConductivityWmk = 1.5f;

    /// <summary>Default Darcy hydraulic permeability in m^2.</summary>
    public const float DefaultPermeabilityM2 = 1.0e-5f;

    // Cluster 1: Thermal & Steam (canonical SI Kelvin + enthalpy)
    public float TemperatureKelvin;          // 4B (default 293.15f)
    public float ThermalEnthalpyJ;           // 4B conserved sensible thermal energy relative to DefaultTemperatureKelvin
    public float SteamMassKg;                // 4B vapor phase mass

    // Cluster 3: Fluids, Darcy Head & Slurry Rheology
    public float WaterMassKg;                // 4B conserved liquid mass (maps 0..7 DF depth)
    public float HydrostaticHeadMeters;      // 4B piezometric head
    public float SlurryPackingFraction;      // 4B [0..0.55f] Einstein-Roscoe solid volume fraction
    public float SiltMassKg;                 // 4B suspended/deposited silt mass

    // Cluster 2: Structural, Seismic & Acoustics
    public float ElasticStressPa;            // 4B compressive/cantilever shear stress
    public float FractureDamage01;           // 4B [0..1] Griffith crack damage
    public float AcousticImpedance;          // 4B rayl-scaled impedance
    public float SeismicWaveAmplitude;       // 4B current local wave displacement
    public float SeismicWaveVelocity;        // 4B wave time derivative

    // Cluster 4: Trophic / Moisture / Mycelial Coupling
    public float SubstrateMoisture01;        // 4B [0..1] soil/crop moisture
    public float NutrientCarbonMassKg;       // 4B conserved local carbon/spore pool
    public float MycelialCharge01;           // 4B [0..1] bio-electric potential

    // Material Onsager Mobility Cache & Multi-Rate Flux Accumulators
    public float PermeabilityM2;             // 4B from SubterraneanHydrologyCoupler
    public float ThermalConductivityWmk;     // 4B material thermal diffusivity coefficient
    public float AccumulatedThermalFluxJ;    // 4B integrated boundary flux for throttled tiers
    public float AccumulatedFluidFluxKg;     // 4B integrated mass flux for throttled tiers
    public float AccumulatedStressImpulseNs; // 4B integrated structural/seismic impulse
    public float AccumulatedTrophicFluxKg;   // 4B integrated nutrient/spore flux
    public ushort MaterialIdRaw;             // 2B cached MaterialId
    public ushort Flags;                     // 2B active/solid/saturated bitmask

    public readonly bool IsActive => (Flags & (ushort)UnifiedCellFlags.Active) != 0;
    public readonly bool IsSolid => (Flags & (ushort)UnifiedCellFlags.Solid) != 0;
    public readonly bool IsSaturated => (Flags & (ushort)UnifiedCellFlags.Saturated) != 0;
    public readonly bool IsFluid => (Flags & (ushort)UnifiedCellFlags.Fluid) != 0;

    /// <summary>
    /// Creates a clean canonical resting <see cref="UnifiedCellState"/> at <c>293.15 K</c> with zero residual flux.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static UnifiedCellState CreateDefault() => new()
    {
        TemperatureKelvin = DefaultTemperatureKelvin,
        ThermalEnthalpyJ = 0.0f,
        SteamMassKg = 0.0f,
        WaterMassKg = 0.0f,
        HydrostaticHeadMeters = 0.0f,
        SlurryPackingFraction = 0.0f,
        SiltMassKg = 0.0f,
        ElasticStressPa = 0.0f,
        FractureDamage01 = 0.0f,
        AcousticImpedance = 1.0f,
        SeismicWaveAmplitude = 0.0f,
        SeismicWaveVelocity = 0.0f,
        SubstrateMoisture01 = 0.0f,
        NutrientCarbonMassKg = 0.0f,
        MycelialCharge01 = 0.0f,
        PermeabilityM2 = DefaultPermeabilityM2,
        ThermalConductivityWmk = DefaultThermalConductivityWmk,
        AccumulatedThermalFluxJ = 0.0f,
        AccumulatedFluidFluxKg = 0.0f,
        AccumulatedStressImpulseNs = 0.0f,
        AccumulatedTrophicFluxKg = 0.0f,
        MaterialIdRaw = 0,
        Flags = (ushort)UnifiedCellFlags.Active
    };

    /// <summary>
    /// Invertible linear bijection converting SI Kelvin to Dwarf Fortress Urist temperature
    /// (<c>293.15f K &lt;-&gt; 10080.0f °U</c> at <c>1.8f</c> ratio).
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float KelvinToUrist(float kelvin)
    {
        if (!float.IsFinite(kelvin)) return DefaultUristTemperature;
        return DefaultUristTemperature + (kelvin - DefaultTemperatureKelvin) * UristPerKelvinRatio;
    }

    /// <summary>
    /// Invertible linear bijection converting Dwarf Fortress Urist temperature to SI Kelvin
    /// (<c>10080.0f °U &lt;-&gt; 293.15f K</c> at <c>1.8f</c> ratio).
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float UristToKelvin(float urist)
    {
        if (!float.IsFinite(urist)) return DefaultTemperatureKelvin;
        return DefaultTemperatureKelvin + (urist - DefaultUristTemperature) / UristPerKelvinRatio;
    }

    /// <summary>
    /// Returns Dwarf Fortress compatible discrete fluid depth [0..7] from <see cref="WaterMassKg"/> (1000 kg/m^3).
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public readonly byte GetDiscreteFluidDepth0To7()
    {
        if (!float.IsFinite(WaterMassKg) || WaterMassKg <= 0.001f) return 0;
        float fraction = Math.Clamp(WaterMassKg / 1000.0f, 0.0f, 1.0f);
        return (byte)Math.Clamp((int)MathF.Ceiling(fraction * 7.0f), 1, 7);
    }

    public readonly bool Equals(UnifiedCellState other) =>
        TemperatureKelvin.Equals(other.TemperatureKelvin) &&
        ThermalEnthalpyJ.Equals(other.ThermalEnthalpyJ) &&
        SteamMassKg.Equals(other.SteamMassKg) &&
        WaterMassKg.Equals(other.WaterMassKg) &&
        HydrostaticHeadMeters.Equals(other.HydrostaticHeadMeters) &&
        SlurryPackingFraction.Equals(other.SlurryPackingFraction) &&
        SiltMassKg.Equals(other.SiltMassKg) &&
        ElasticStressPa.Equals(other.ElasticStressPa) &&
        FractureDamage01.Equals(other.FractureDamage01) &&
        AcousticImpedance.Equals(other.AcousticImpedance) &&
        SeismicWaveAmplitude.Equals(other.SeismicWaveAmplitude) &&
        SeismicWaveVelocity.Equals(other.SeismicWaveVelocity) &&
        SubstrateMoisture01.Equals(other.SubstrateMoisture01) &&
        NutrientCarbonMassKg.Equals(other.NutrientCarbonMassKg) &&
        MycelialCharge01.Equals(other.MycelialCharge01) &&
        PermeabilityM2.Equals(other.PermeabilityM2) &&
        ThermalConductivityWmk.Equals(other.ThermalConductivityWmk) &&
        AccumulatedThermalFluxJ.Equals(other.AccumulatedThermalFluxJ) &&
        AccumulatedFluidFluxKg.Equals(other.AccumulatedFluidFluxKg) &&
        AccumulatedStressImpulseNs.Equals(other.AccumulatedStressImpulseNs) &&
        AccumulatedTrophicFluxKg.Equals(other.AccumulatedTrophicFluxKg) &&
        MaterialIdRaw == other.MaterialIdRaw &&
        Flags == other.Flags;

    public override readonly bool Equals(object? obj) => obj is UnifiedCellState other && Equals(other);

    public override readonly int GetHashCode()
    {
        HashCode hash = default;
        hash.Add(TemperatureKelvin);
        hash.Add(ThermalEnthalpyJ);
        hash.Add(WaterMassKg);
        hash.Add(ElasticStressPa);
        hash.Add(NutrientCarbonMassKg);
        hash.Add(MaterialIdRaw);
        hash.Add(Flags);
        return hash.ToHashCode();
    }

    public static bool operator ==(UnifiedCellState left, UnifiedCellState right) => left.Equals(right);
    public static bool operator !=(UnifiedCellState left, UnifiedCellState right) => !left.Equals(right);
}
