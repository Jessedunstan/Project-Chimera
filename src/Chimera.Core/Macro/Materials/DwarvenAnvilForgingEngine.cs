using System;
using System.Runtime.InteropServices;

namespace Chimera.Core.Macro.Materials;

/// <summary>
/// Tool and weapon blank geometry shaped on an in-world dwarven anvil.
/// </summary>
public enum WorkpieceShape : byte
{
    RawIngot = 0,
    PickaxeHeadBlank = 1,
    BattleaxeBladeBlank = 2,
    WarhammerHeadBlank = 3,
    SwordBladeBlank = 4,
    FinishedDwarvenPickaxe = 5
}

/// <summary>
/// Unmanaged blittable state of a physical metal workpiece being forged.
/// Conforms to Law I (0-byte steady-state GC alloc, pure C#, 60Hz discrete tick determinism).
/// </summary>
[StructLayout(LayoutKind.Sequential)]
public struct WorkpieceState
{
    public MaterialId MetalType;
    public WorkpieceShape Shape;
    public float TemperatureKelvin;
    public float MassKg;
    public float PlasticDeformationProgress; // 0.0 to 1.0 (1.0 = fully shaped)
    public float CarbonPercentage;
    public float HardnessRockwellC;          // 20-30 HRC normalized, 60-65 HRC quenched martensite
    public float ContactAreaMm2;             // Tip contact area: 45mm² blunt -> 12mm² razor sharp
    public float SharpnessRatio;             // 0.1 blunt -> 1.85 chisel pickaxe -> 2.5 razor
    public byte IsAusteniticHot;             // 1 if in plastic forging window (1,150K - 1,450K)
    public byte IsQuenched;                  // 1 if hardened through water quenching
    public byte IsSharpened;                 // 1 if honed on grindstone

    public readonly bool IsMalleable => TemperatureKelvin >= 1150.0f && TemperatureKelvin <= 1470.0f;
    public readonly bool IsOverheated => TemperatureKelvin > 1470.0f; // Liquid melting or severe oxidation
}

/// <summary>
/// High-performance physical anvil forging, plastic deformation, quenching, and grindstone engine.
/// Simulates austenitic thermal transitions, martensitic quenching hardening, and Law X mass-conserving sharpening.
/// </summary>
public static class DwarvenAnvilForgingEngine
{
    public const float AusteniticThresholdK = 1150.0f; // 877°C - Steel crystal lattice changes to FCC austenite
    public const float RoomTemperatureK = 293.15f;    // 20°C
    public const float QuenchCoolingRateKPerSec = 650.0f;

    /// <summary>
    /// Creates a fresh raw cast metal ingot ready for forge heating.
    /// </summary>
    public static WorkpieceState CreateCastIngot(MaterialId metal, float massKg = 3.5f, float initialTempK = 1400.0f)
    {
        return new WorkpieceState
        {
            MetalType = metal,
            Shape = WorkpieceShape.RawIngot,
            TemperatureKelvin = initialTempK,
            MassKg = massKg,
            PlasticDeformationProgress = 0.0f,
            CarbonPercentage = metal == MaterialId.MetalSteel ? 0.85f : (metal == MaterialId.MetalPigIron ? 4.2f : 0.05f),
            HardnessRockwellC = 25.0f,
            ContactAreaMm2 = 50.0f,
            SharpnessRatio = 0.20f,
            IsAusteniticHot = initialTempK >= AusteniticThresholdK ? (byte)1 : (byte)0,
            IsQuenched = 0,
            IsSharpened = 0
        };
    }

    /// <summary>
    /// Radiates and conducts heat between the workpiece and forge environment / ambient air.
    /// </summary>
    public static void StepThermalCooling(ref WorkpieceState workpiece, float ambientTempK = RoomTemperatureK, float dt = 1.0f / 60.0f)
    {
        float coolingCoeff = 0.05f; // Convection and radiation in air
        workpiece.TemperatureKelvin += (ambientTempK - workpiece.TemperatureKelvin) * (coolingCoeff * dt);
        workpiece.IsAusteniticHot = workpiece.TemperatureKelvin >= AusteniticThresholdK ? (byte)1 : (byte)0;
    }

    /// <summary>
    /// Heats the workpiece inside the blast furnace crucible or forge hearth.
    /// </summary>
    public static void HeatInForge(ref WorkpieceState workpiece, float forgeTempK, float dt = 1.0f / 60.0f)
    {
        float heatingRate = 0.45f;
        workpiece.TemperatureKelvin += (forgeTempK - workpiece.TemperatureKelvin) * (heatingRate * dt);
        workpiece.IsAusteniticHot = workpiece.TemperatureKelvin >= AusteniticThresholdK ? (byte)1 : (byte)0;
    }

    /// <summary>
    /// Strikes the workpiece on the anvil with a hammer.
    /// In austenitic hot state, each strike delivers plastic work shaping the metal without fracture.
    /// </summary>
    public static bool StrikeHammer(ref WorkpieceState workpiece, in StrikerGeometry hammer, WorkpieceShape targetShape = WorkpieceShape.PickaxeHeadBlank)
    {
        if (!workpiece.IsMalleable)
        {
            // Cold metal resists plastic deformation; high yield stress causes hammer rebound
            return false;
        }

        // Plastic work done per hammer blow: delta = (E_k / Yield)
        float plasticDelta = 0.15f * (hammer.KineticEnergyJoules / 120.0f);
        workpiece.PlasticDeformationProgress = MathF.Min(1.0f, workpiece.PlasticDeformationProgress + plasticDelta);

        // When deformation reaches 100%, shape transitions to target blank
        if (workpiece.PlasticDeformationProgress >= 1.0f && workpiece.Shape == WorkpieceShape.RawIngot)
        {
            workpiece.Shape = targetShape;
        }

        return true;
    }

    /// <summary>
    /// Quenches the hot workpiece in water, converting FCC austenite into hard body-centered tetragonal Martensite.
    /// Increases Rockwell hardness from 25 HRC to 62 HRC and yield strength to > 1.5 GPa!
    /// Returns the mass of water vaporized into steam in kg.
    /// </summary>
    public static float QuenchInWater(ref WorkpieceState workpiece, float waterTempK = RoomTemperatureK)
    {
        if (workpiece.TemperatureKelvin < 900.0f)
        {
            // Too cold for martensitic transformation
            workpiece.TemperatureKelvin = waterTempK;
            return 0.0f;
        }

        float deltaT = workpiece.TemperatureKelvin - waterTempK;
        workpiece.TemperatureKelvin = waterTempK;
        workpiece.IsAusteniticHot = 0;

        // Martensitic transformation if carbon >= 0.5%
        if (workpiece.CarbonPercentage >= 0.4f)
        {
            workpiece.IsQuenched = 1;
            workpiece.HardnessRockwellC = 62.0f; // High-carbon quenched steel hardness
        }
        else
        {
            workpiece.HardnessRockwellC = 35.0f; // Low carbon cannot form full martensite
        }

        // Latent heat of vaporization for steam plume: Q = m * c * deltaT; m_steam = Q / L_v
        float heatEnergyJoules = workpiece.MassKg * 500.0f * deltaT; // c_steel ~ 500 J/(kg*K)
        float steamMassKg = heatEnergyJoules / 2.26e6f; // L_v = 2.26 MJ/kg
        return steamMassKg;
    }

    /// <summary>
    /// Honing on an abrasive rotating grindstone (Law X Embodied Mass-Conservation).
    /// Grinds away tip micro-voxels, reducing contact area A_tip (45mm² -> 12mm²)
    /// and concentrating shear stress in UniversalKineticStrikerEngine.
    /// </summary>
    public static void SharpenOnGrindstone(ref WorkpieceState workpiece, float dt = 1.0f / 60.0f)
    {
        if (workpiece.Shape is not (WorkpieceShape.PickaxeHeadBlank or WorkpieceShape.BattleaxeBladeBlank or WorkpieceShape.SwordBladeBlank or WorkpieceShape.FinishedDwarvenPickaxe))
            return;

        // Grind tip: contact area shrinks exponentially towards optimal chisel profile
        float grindRate = 8.5f * dt;
        workpiece.ContactAreaMm2 = MathF.Max(12.0f, workpiece.ContactAreaMm2 - grindRate);

        // Sharpness increases as tip area narrows
        workpiece.SharpnessRatio = MathF.Min(1.85f, 0.20f + (50.0f - workpiece.ContactAreaMm2) / 22.0f);

        // Slight micro-mass loss from ground particles (grams)
        workpiece.MassKg = MathF.Max(0.5f, workpiece.MassKg - 0.0005f * dt);

        if (workpiece.ContactAreaMm2 <= 14.0f)
        {
            workpiece.IsSharpened = 1;
            if (workpiece.Shape == WorkpieceShape.PickaxeHeadBlank)
            {
                workpiece.Shape = WorkpieceShape.FinishedDwarvenPickaxe;
            }
        }
    }
}
