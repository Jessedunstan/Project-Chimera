using System;
using System.Runtime.InteropServices;
using Chimera.Core.Common;

namespace Chimera.Staging.MagicSliders;

/// <summary>
/// Primary Elemental / Matter Substrates governed by continuous spellcrafting sliders.
/// Fully coupled to authentic Dwarf Fortress voxel thermodynamics and material registries.
/// </summary>
public enum MagicSubstanceCore : byte
{
    None = 0,
    Water = 1,
    Magma = 2,
    Granite = 3,
    Steam = 4,
    Lightning = 5,
    Void = 6
}

/// <summary>
/// Source mechanism governing mass and energy extraction for the spell.
/// 0.0 = Ambient Extraction (requires moisture/matter in local environment; zero-mana in caverns)
/// 0.5 = Substrate Transmutation (converts existing voxels/minerals into target substance)
/// 1.0 = Planar Conjuration (draws pure raw mana into physical manifestation)
/// </summary>
public enum MagicSourceDiscipline : byte
{
    AmbientExtraction = 0,
    SubstrateTransmutation = 1,
    PlanarConjuration = 2
}

/// <summary>
/// Thermodynamic phase state evaluated from continuous Kelvin temperature.
/// </summary>
public enum ThermodynamicPhaseState : byte
{
    CrystallineSolid = 0, // < 273 K (Flash freeze ice)
    SubcooledLiquid = 1,  // 273 - 373 K (Liquid water jet)
    SuperheatedVapor = 2, // 373 - 1100 K (Scalding pressurized steam)
    MoltenSilicate = 3    // >= 1100 K (Molten basalt lava)
}

/// <summary>
/// Unmanaged blittable struct describing the continuous mathematical tensor of a spell.
/// Zero-allocation, DOD-compliant, and fully deterministic across 60Hz microticks.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct SpellTensorDescriptor : IEquatable<SpellTensorDescriptor>
{
    // Substance & Source Configuration
    public MagicSubstanceCore SubstanceCore;
    public MagicSourceDiscipline SourceDiscipline;
    public byte ReservedByte1;
    public byte ReservedByte2;

    // Vector Dynamics
    public float MassFlowRateKgPerSec; // 0.1 to 100.0 kg/s
    public float MuzzleVelocityMps;     // 1.0 to 65.0 m/s
    public float DispersionRatio;       // 0.0 (collimated ray) to 1.0 (wide conical cone)
    public float AreaOfEffectRadiusM;   // 0.5 to 16.0 meters

    // Thermodynamic Enthalpy (Kelvin)
    public float TemperatureKelvin;      // 150.0K to 2000.0K

    // Voxel Invariant Slider Modulation (0.0 to 1.0 scale factor / multiplier)
    public float FrictionModifier;       // 0.0 (frictionless ice) to 1.0 (normal)
    public float BrittlenessModifier;    // Yield stress multiplier (e.g. 0.04 reduces 4,800 kPa to ~200 kPa)
    public float GravityTensorFactor;    // -1.0 (anti-gravity) to +2.0 (hyper-gravity)
    public float AcousticDampeningRatio; // 0.0 (normal acoustic shock) to 1.0 (silent sonic void)

    // Mana & Stamina Consumption (Calculated deterministically from tensor magnitude)
    public float BaseManaCost;
    public float BaseStaminaCost;

    public static SpellTensorDescriptor CreateDefaultWaterJet()
    {
        return new SpellTensorDescriptor
        {
            SubstanceCore = MagicSubstanceCore.Water,
            SourceDiscipline = MagicSourceDiscipline.PlanarConjuration,
            MassFlowRateKgPerSec = 12.0f,
            MuzzleVelocityMps = 24.0f,
            DispersionRatio = 0.05f,
            AreaOfEffectRadiusM = 1.0f,
            TemperatureKelvin = 295.0f, // 22°C ambient water
            FrictionModifier = 1.0f,
            BrittlenessModifier = 1.0f,
            GravityTensorFactor = 1.0f,
            AcousticDampeningRatio = 0.0f,
            BaseManaCost = 8.5f,
            BaseStaminaCost = 2.0f
        };
    }

    public static SpellTensorDescriptor CreateDefaultMagmaBlast()
    {
        return new SpellTensorDescriptor
        {
            SubstanceCore = MagicSubstanceCore.Magma,
            SourceDiscipline = MagicSourceDiscipline.PlanarConjuration,
            MassFlowRateKgPerSec = 25.0f,
            MuzzleVelocityMps = 18.0f,
            DispersionRatio = 0.25f,
            AreaOfEffectRadiusM = 3.5f,
            TemperatureKelvin = 1450.0f, // Boiling basalt lava
            FrictionModifier = 0.8f,
            BrittlenessModifier = 0.2f, // Thermal shock crumbles stone
            GravityTensorFactor = 1.0f,
            AcousticDampeningRatio = 0.0f,
            BaseManaCost = 28.0f,
            BaseStaminaCost = 12.0f
        };
    }

    public static SpellTensorDescriptor CreateDefaultCryoCrystallineLance()
    {
        return new SpellTensorDescriptor
        {
            SubstanceCore = MagicSubstanceCore.Water,
            SourceDiscipline = MagicSourceDiscipline.AmbientExtraction,
            MassFlowRateKgPerSec = 15.0f,
            MuzzleVelocityMps = 48.0f,
            DispersionRatio = 0.01f, // Collimated lance
            AreaOfEffectRadiusM = 0.5f,
            TemperatureKelvin = 180.0f, // -93°C deep sub-zero ice lance
            FrictionModifier = 0.02f, // Extreme ice slipperiness
            BrittlenessModifier = 2.5f, // Induces brittle fracture
            GravityTensorFactor = 1.0f,
            AcousticDampeningRatio = 0.5f,
            BaseManaCost = 14.0f,
            BaseStaminaCost = 5.0f
        };
    }

    public static SpellTensorDescriptor CreateDefaultScaldingSteamSurge()
    {
        return new SpellTensorDescriptor
        {
            SubstanceCore = MagicSubstanceCore.Steam,
            SourceDiscipline = MagicSourceDiscipline.PlanarConjuration,
            MassFlowRateKgPerSec = 8.0f,
            MuzzleVelocityMps = 32.0f,
            DispersionRatio = 0.85f, // Wide conical cloud
            AreaOfEffectRadiusM = 6.0f,
            TemperatureKelvin = 480.0f, // 207°C superheated steam
            FrictionModifier = 0.9f,
            BrittlenessModifier = 0.6f,
            GravityTensorFactor = 0.2f, // Buoyant convective updraft
            AcousticDampeningRatio = 0.8f,
            BaseManaCost = 18.0f,
            BaseStaminaCost = 6.0f
        };
    }

    public bool Equals(SpellTensorDescriptor other)
    {
        return SubstanceCore == other.SubstanceCore &&
               SourceDiscipline == other.SourceDiscipline &&
               MathF.Abs(MassFlowRateKgPerSec - other.MassFlowRateKgPerSec) < 0.0001f &&
               MathF.Abs(MuzzleVelocityMps - other.MuzzleVelocityMps) < 0.0001f &&
               MathF.Abs(DispersionRatio - other.DispersionRatio) < 0.0001f &&
               MathF.Abs(AreaOfEffectRadiusM - other.AreaOfEffectRadiusM) < 0.0001f &&
               MathF.Abs(TemperatureKelvin - other.TemperatureKelvin) < 0.0001f &&
               MathF.Abs(FrictionModifier - other.FrictionModifier) < 0.0001f &&
               MathF.Abs(BrittlenessModifier - other.BrittlenessModifier) < 0.0001f &&
               MathF.Abs(GravityTensorFactor - other.GravityTensorFactor) < 0.0001f &&
               MathF.Abs(AcousticDampeningRatio - other.AcousticDampeningRatio) < 0.0001f;
    }

    public override bool Equals(object? obj) => obj is SpellTensorDescriptor other && Equals(other);
    public override int GetHashCode() => HashCode.Combine((byte)SubstanceCore, (byte)SourceDiscipline, MassFlowRateKgPerSec, MuzzleVelocityMps, TemperatureKelvin);
}
