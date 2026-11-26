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
    Void = 6,
    Force = 7,  // Pure kinetic pressure / acoustic concussion / shockwave
    Plasma = 8  // Superheated ionized gas / solar fusion fire
}

/// <summary>
/// Geometric delivery pattern and trajectory topology for the spell.
/// Continuous slider modulation transforms any substance into beams, bolts, waves, novae, or celestial bombardments.
/// </summary>
public enum MagicVectorShape : byte
{
    CollimatedBeam = 0,   // Direct ray / lance / piercing beam
    BallisticOrb = 1,     // Bolt / projectile / fireball
    ConicalWave = 2,      // Spray / breath / expanding cone
    RadialShockwave = 3,  // 360-degree expanding radial nova / ground slam
    CelestialCascade = 4, // Meteor shower / orbital rain from the sky
    VortexSingularity = 5 // Gravitational vortex / swirling black hole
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
    // Substance, Topology & Source Configuration
    public MagicSubstanceCore SubstanceCore;
    public MagicSourceDiscipline SourceDiscipline;
    public MagicVectorShape VectorShape;
    public byte CascadeCount; // 1 to 16 bolides / cascade strikes for celestial showers

    // Vector Dynamics
    public float MassFlowRateKgPerSec; // 0.1 to 100.0 kg/s
    public float MuzzleVelocityMps;     // 1.0 to 65.0 m/s
    public float DispersionRatio;       // 0.0 (collimated ray) to 1.0 (wide conical cone)
    public float AreaOfEffectRadiusM;   // 0.5 to 16.0 meters

    // Thermodynamic Enthalpy (Kelvin)
    public float TemperatureKelvin;      // 150.0K to 3000.0K

    // Voxel Invariant Slider Modulation (0.0 to 1.0 scale factor / multiplier)
    public float FrictionModifier;       // 0.0 (frictionless ice) to 1.0 (normal)
    public float BrittlenessModifier;    // Yield stress multiplier (e.g. 0.04 reduces 4,800 kPa to ~200 kPa)
    public float GravityTensorFactor;    // -2.0 (anti-gravity / levitation) to +3.0 (hyper-gravity)
    public float AcousticDampeningRatio; // 0.0 (normal acoustic shock) to 1.0 (silent sonic void)

    // Kinetic Blast & Geometry Destruction Sliders
    public float DestructiveYieldOverpressureKpa; // 0.0 to 50,000 kPa (Granite fractures at 4,800 kPa)
    public float BallisticDropRatio;              // 0.0 (laser straight) to 1.0 (mortar/meteor arc)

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
            DestructiveYieldOverpressureKpa = 1200.0f,
            BallisticDropRatio = 0.0f,
            BaseManaCost = 18.0f,
            BaseStaminaCost = 6.0f
        };
    }

    public static SpellTensorDescriptor CreateDefaultRadialConcussiveShockwave()
    {
        return new SpellTensorDescriptor
        {
            SubstanceCore = MagicSubstanceCore.Force,
            SourceDiscipline = MagicSourceDiscipline.PlanarConjuration,
            VectorShape = MagicVectorShape.RadialShockwave,
            CascadeCount = 1,
            MassFlowRateKgPerSec = 45.0f,
            MuzzleVelocityMps = 55.0f,
            DispersionRatio = 1.0f, // Omnidirectional 360 burst
            AreaOfEffectRadiusM = 6.5f,
            TemperatureKelvin = 293.15f,
            FrictionModifier = 0.5f,
            BrittlenessModifier = 0.5f,
            GravityTensorFactor = 0.0f,
            AcousticDampeningRatio = 0.0f, // Maximum concussive sonic boom
            DestructiveYieldOverpressureKpa = 18000.0f, // 18.0 MPa: Shatters solid rock into craters!
            BallisticDropRatio = 0.0f,
            BaseManaCost = 35.0f,
            BaseStaminaCost = 16.0f
        };
    }

    public static SpellTensorDescriptor CreateDefaultCelestialMeteorShower()
    {
        return new SpellTensorDescriptor
        {
            SubstanceCore = MagicSubstanceCore.Magma,
            SourceDiscipline = MagicSourceDiscipline.PlanarConjuration,
            VectorShape = MagicVectorShape.CelestialCascade,
            CascadeCount = 7, // 7 descending bolides from the heavens
            MassFlowRateKgPerSec = 80.0f,
            MuzzleVelocityMps = 42.0f,
            DispersionRatio = 0.65f, // Wide bombardment footprint
            AreaOfEffectRadiusM = 12.0f,
            TemperatureKelvin = 1850.0f, // White-hot incandescent meteors
            FrictionModifier = 0.7f,
            BrittlenessModifier = 0.15f,
            GravityTensorFactor = 2.5f, // Hyper-gravity downward acceleration
            AcousticDampeningRatio = 0.0f,
            DestructiveYieldOverpressureKpa = 14000.0f, // 14.0 MPa: Obliterates terrain into volcanic craters!
            BallisticDropRatio = 1.0f, // Steep vertical descent
            BaseManaCost = 55.0f,
            BaseStaminaCost = 25.0f
        };
    }

    public static SpellTensorDescriptor CreateDefaultLightningArc()
    {
        return new SpellTensorDescriptor
        {
            SubstanceCore = MagicSubstanceCore.Lightning,
            SourceDiscipline = MagicSourceDiscipline.PlanarConjuration,
            VectorShape = MagicVectorShape.CollimatedBeam,
            CascadeCount = 1,
            MassFlowRateKgPerSec = 5.0f,
            MuzzleVelocityMps = 65.0f,
            DispersionRatio = 0.02f, // Pinpoint lightning bolt
            AreaOfEffectRadiusM = 1.5f,
            TemperatureKelvin = 2800.0f, // Ionized plasma arc
            FrictionModifier = 1.0f,
            BrittlenessModifier = 2.0f,
            GravityTensorFactor = 1.0f,
            AcousticDampeningRatio = 0.0f,
            DestructiveYieldOverpressureKpa = 6500.0f, // Vitrifies rock and excavates blast trench
            BallisticDropRatio = 0.0f,
            BaseManaCost = 24.0f,
            BaseStaminaCost = 8.0f
        };
    }

    public static SpellTensorDescriptor CreateDefaultVoidSingularity()
    {
        return new SpellTensorDescriptor
        {
            SubstanceCore = MagicSubstanceCore.Void,
            SourceDiscipline = MagicSourceDiscipline.PlanarConjuration,
            VectorShape = MagicVectorShape.VortexSingularity,
            CascadeCount = 1,
            MassFlowRateKgPerSec = 30.0f,
            MuzzleVelocityMps = 20.0f,
            DispersionRatio = 0.4f,
            AreaOfEffectRadiusM = 5.0f,
            TemperatureKelvin = 150.0f, // Cosmic vacuum void
            FrictionModifier = 0.0f,
            BrittlenessModifier = 3.0f,
            GravityTensorFactor = -2.0f, // Inward singularity pull
            AcousticDampeningRatio = 1.0f, // Dead silent sonic void
            DestructiveYieldOverpressureKpa = 18000.0f, // Disintegrates all matter
            BallisticDropRatio = 0.0f,
            BaseManaCost = 45.0f,
            BaseStaminaCost = 20.0f
        };
    }

    public bool Equals(SpellTensorDescriptor other)
    {
        return SubstanceCore == other.SubstanceCore &&
               SourceDiscipline == other.SourceDiscipline &&
               VectorShape == other.VectorShape &&
               CascadeCount == other.CascadeCount &&
               MathF.Abs(MassFlowRateKgPerSec - other.MassFlowRateKgPerSec) < 0.0001f &&
               MathF.Abs(MuzzleVelocityMps - other.MuzzleVelocityMps) < 0.0001f &&
               MathF.Abs(DispersionRatio - other.DispersionRatio) < 0.0001f &&
               MathF.Abs(AreaOfEffectRadiusM - other.AreaOfEffectRadiusM) < 0.0001f &&
               MathF.Abs(TemperatureKelvin - other.TemperatureKelvin) < 0.0001f &&
               MathF.Abs(FrictionModifier - other.FrictionModifier) < 0.0001f &&
               MathF.Abs(BrittlenessModifier - other.BrittlenessModifier) < 0.0001f &&
               MathF.Abs(GravityTensorFactor - other.GravityTensorFactor) < 0.0001f &&
               MathF.Abs(AcousticDampeningRatio - other.AcousticDampeningRatio) < 0.0001f &&
               MathF.Abs(DestructiveYieldOverpressureKpa - other.DestructiveYieldOverpressureKpa) < 0.0001f &&
               MathF.Abs(BallisticDropRatio - other.BallisticDropRatio) < 0.0001f;
    }

    public override bool Equals(object? obj) => obj is SpellTensorDescriptor other && Equals(other);
    public override int GetHashCode() => HashCode.Combine((byte)SubstanceCore, (byte)SourceDiscipline, (byte)VectorShape, MassFlowRateKgPerSec, MuzzleVelocityMps, TemperatureKelvin);
}
