using System;
using Chimera.Staging.DwarfFortress.Materials;

namespace Chimera.Staging.DwarfFortress.Beasts;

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

        // 4. Physical Material Properties (Density, Shear Fracture, Temperature)
        float densityKgM3;
        float shearFractureKPa;
        float tempUrist;
        bool immuneToPain = matClass != DfBeastMaterialClass.OrganicFlesh;

        switch (matClass)
        {
            case DfBeastMaterialClass.SolidMetal:
                densityKgM3 = 8200.0f; // Bronze / Iron tier
                shearFractureKPa = 180000.0f; // 180 MPa
                tempUrist = 10015.0f;
                break;
            case DfBeastMaterialClass.SolidMineral:
                densityKgM3 = 2650.0f; // Granite / Obsidian
                shearFractureKPa = 65000.0f; // 65 MPa
                tempUrist = 10015.0f;
                break;
            case DfBeastMaterialClass.CrystallineGem:
                densityKgM3 = 3500.0f; // Diamond / Corundum
                shearFractureKPa = 250000.0f;
                tempUrist = 10015.0f;
                break;
            case DfBeastMaterialClass.EphemeralFlame:
                densityKgM3 = 1.2f;
                shearFractureKPa = 50.0f;
                tempUrist = 13500.0f; // Fire (>12000 Urist)
                break;
            case DfBeastMaterialClass.EphemeralSteam:
                densityKgM3 = 0.6f;
                shearFractureKPa = 20.0f;
                tempUrist = 12050.0f; // Boiling steam
                break;
            case DfBeastMaterialClass.EphemeralGrime:
                densityKgM3 = 800.0f;
                shearFractureKPa = 500.0f;
                tempUrist = 10015.0f;
                break;
            case DfBeastMaterialClass.OrganicFlesh:
            default:
                densityKgM3 = 1100.0f; // Flesh / Muscle
                shearFractureKPa = 5000.0f; // 5 MPa
                tempUrist = 10070.0f; // Mammalian body temp (~37 C)
                break;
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

        ushort syndromeId = (ushort)(attackVector != DfBeastAttackVector.None ? (Next() % 50 + 1) : 0);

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
