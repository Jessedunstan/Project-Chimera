using System;
using Chimera.Core.Macro.Materials;

namespace Chimera.Core.Macro.Beasts;

/// <summary>
/// Deterministic procedural generator for Dwarf Fortress Forgotten Beasts and Titans.
/// Synthesizes material tensors, morphology, and special attack syndrome vectors.
/// Pure C#, zero steady-state heap allocations.
/// </summary>
public static class DfBeastGenerator
{
    public static DfBeastDescriptor GenerateBeast(uint seed, float threatMultiplier = 1.0f)
    {
        uint state = seed == 0 ? 0xDEADBEEF : seed;

        // Full avalanche bit mixer to eliminate low-entropy bias for small integer seeds
        state ^= state >> 16;
        state *= 0x45d9f3b;
        state ^= state >> 16;
        state *= 0x45d9f3b;
        state ^= state >> 16;
        if (state == 0) state = 0xDEADBEEF;

        // XorShift32 helper
        uint Next()
        {
            state ^= state << 13;
            state ^= state >> 17;
            state ^= state << 5;
            return state;
        }

        float NextFloat() => (Next() & 0x00FFFFFF) / 16777216.0f;

        // 1. Determine Material Class
        float matRoll = NextFloat();
        DfBeastMaterialClass matClass = matRoll switch
        {
            < 0.45f => DfBeastMaterialClass.OrganicFlesh,
            < 0.65f => DfBeastMaterialClass.SolidMineral,
            < 0.80f => DfBeastMaterialClass.SolidMetal,
            < 0.88f => DfBeastMaterialClass.EphemeralFlame,
            < 0.94f => DfBeastMaterialClass.EphemeralSteam,
            < 0.98f => DfBeastMaterialClass.EphemeralGrime,
            _ => DfBeastMaterialClass.CrystallineGem
        };

        // 2. Determine Morphology
        DfBeastMorphology morphology = (DfBeastMorphology)(Next() % 6);

        // 3. Flags (Flight, Aquatic, Magma)
        byte flags = 0;
        if (NextFloat() < 0.25f || morphology == DfBeastMorphology.Avian) flags |= 0x1; // Flight
        if (NextFloat() < 0.20f || morphology == DfBeastMorphology.Serpent) flags |= 0x2; // Aquatic
        if (matClass == DfBeastMaterialClass.EphemeralFlame || matClass == DfBeastMaterialClass.SolidMetal) flags |= 0x4; // MagmaImmune

        // 4. Physical Material Properties (Grounded in authoritative MaterialRegistry!)
        float densityKgM3;
        float shearFractureKPa;
        float tempUrist;
        bool immuneToPain = matClass != DfBeastMaterialClass.OrganicFlesh;

        switch (matClass)
        {
            case DfBeastMaterialClass.SolidMetal:
            {
                MaterialId metalMat = (Next() % 3) switch
                {
                    0 => MaterialId.MetalIron,
                    1 => MaterialId.MetalBronze,
                    _ => MaterialId.MetalSteel
                };
                var props = MaterialRegistry.GetProperties(metalMat);
                densityKgM3 = props.SolidDensity;
                shearFractureKPa = MathF.Max(props.ShearFracture, props.ImpactFracture * 0.5f);
                tempUrist = 10015.0f;
                break;
            }
            case DfBeastMaterialClass.SolidMineral:
            {
                MaterialId rockMat = (Next() % 3) switch
                {
                    0 => MaterialId.RockGranite,
                    1 => MaterialId.RockBasalt,
                    _ => MaterialId.RockObsidian
                };
                var props = MaterialRegistry.GetProperties(rockMat);
                densityKgM3 = props.SolidDensity;
                shearFractureKPa = MathF.Max(props.ShearFracture, props.ImpactFracture * 0.5f);
                tempUrist = 10015.0f;
                break;
            }
            case DfBeastMaterialClass.CrystallineGem:
            {
                MaterialId gemMat = (Next() % 3) switch
                {
                    0 => MaterialId.GemDiamond,
                    1 => MaterialId.GemRuby,
                    _ => MaterialId.GemSapphire
                };
                var props = MaterialRegistry.GetProperties(gemMat);
                densityKgM3 = props.SolidDensity;
                shearFractureKPa = MathF.Max(props.ShearFracture, props.ImpactFracture * 0.5f);
                tempUrist = 10015.0f;
                break;
            }
            case DfBeastMaterialClass.EphemeralFlame:
                densityKgM3 = 1.2f;
                shearFractureKPa = 50.0f;
                tempUrist = 13500.0f; // Fire (>12000 Urist)
                break;
            case DfBeastMaterialClass.EphemeralSteam:
            {
                var waterProps = MaterialRegistry.GetProperties(MaterialId.LiquidWater);
                densityKgM3 = waterProps.SolidDensity * 0.0006f; // Superheated vapor density
                shearFractureKPa = 20.0f;
                tempUrist = 12050.0f; // Boiling steam
                break;
            }
            case DfBeastMaterialClass.EphemeralGrime:
            {
                var mudProps = MaterialRegistry.GetProperties(MaterialId.SoilSilt);
                densityKgM3 = mudProps.SolidDensity * 0.5f;
                shearFractureKPa = MathF.Max(250.0f, mudProps.ShearFracture * 0.1f);
                tempUrist = 10015.0f;
                break;
            }
            case DfBeastMaterialClass.OrganicFlesh:
            default:
            {
                var boneProps = MaterialRegistry.GetProperties(MaterialId.Bone);
                densityKgM3 = boneProps.SolidDensity * 0.58f; // ~1100 kg/m3 soft tissue + bone matrix
                shearFractureKPa = MathF.Max(4500.0f, boneProps.ShearFracture * 0.15f);
                tempUrist = 10070.0f; // Mammalian body temp (~37 C)
                break;
            }
        }

        // 5. Volume & Mass Scaling
        float baseVolumeM3 = 8.0f + NextFloat() * 24.0f; // Colossal volume (8 to 32 m3)
        baseVolumeM3 *= MathF.Max(0.2f, threatMultiplier);
        float massKg = baseVolumeM3 * densityKgM3;

        // 6. Natural Weaponry Geometry
        float contactAreaMm2 = 50.0f + NextFloat() * 450.0f; // 50 to 500 mm2 contact
        float sharpnessRatio = morphology switch
        {
            DfBeastMorphology.Arthropod => 1.2f + NextFloat() * 0.6f, // Mandibles / Stingers
            DfBeastMorphology.Serpent => 1.1f + NextFloat() * 0.5f, // Fangs
            DfBeastMorphology.Blob => 0.15f + NextFloat() * 0.2f, // Blunt crushing pseudopod
            _ => 0.6f + NextFloat() * 0.5f // Claws / Beak
        };

        // 7. Special Attack Vector & Syndrome Binding
        float atkRoll = NextFloat();
        DfBeastAttackVector attackVector = atkRoll switch
        {
            < 0.25f => DfBeastAttackVector.RotSporeDust,
            < 0.45f => DfBeastAttackVector.DeadlyWeb,
            < 0.65f => matClass == DfBeastMaterialClass.EphemeralFlame ? DfBeastAttackVector.FireBreath : DfBeastAttackVector.PoisonSting,
            < 0.80f => DfBeastAttackVector.ParalyzingBreath,
            < 0.90f => DfBeastAttackVector.FrostBreath,
            _ => DfBeastAttackVector.None
        };

        ushort syndromeId = attackVector switch
        {
            DfBeastAttackVector.PoisonSting => 101,
            DfBeastAttackVector.DeadlyWeb => 102,
            DfBeastAttackVector.RotSporeDust => 103,
            DfBeastAttackVector.FireBreath => 104,
            DfBeastAttackVector.FrostBreath => 105,
            DfBeastAttackVector.ParalyzingBreath => 106,
            _ => 0
        };

        return new DfBeastDescriptor(
            beastId: seed,
            materialClass: matClass,
            morphology: morphology,
            attackVector: attackVector,
            flags: flags,
            massKg: massKg,
            volumeM3: baseVolumeM3,
            temperatureUrist: tempUrist,
            naturalArmorShearFractureKPa: shearFractureKPa,
            naturalSharpnessRatio: sharpnessRatio,
            strikerContactAreaMm2: contactAreaMm2,
            injectedSyndromeId: syndromeId,
            isImmuneToPainAndSyndromes: immuneToPain
        );
    }
}
