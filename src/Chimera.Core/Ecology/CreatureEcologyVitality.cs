using System;
using System.Runtime.InteropServices;
using Chimera.Core.Ecology.FoodWeb;

namespace Chimera.Core.Ecology;

public enum CreatureVitalityPhase : byte
{
    Foraging = 0,
    Hunting = 1,
    Resting = 2,
    Fleeing = 3
}

/// <summary>
/// Unified zero-allocation unmanaged Genetics, Somatic Needs, Day/Night Circadian, and Food-Web state
/// shared across all Chimera.Core creature engines (Apex, Marine, Sky, Wyvern, Forgotten Beasts, Troglodytes).
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct CreatureEcologyVitality
{
    // Genetics
    public uint GenomeSeed;
    public float BodyScale;
    public float MetabolicRate;

    // Needs
    public float Hunger01;
    public float RestEnergy01;
    public float Fear01;
    public float Stamina01;

    // Day/Night & Food Web
    public byte IsNocturnal;
    public TrophicLevel Trophic;
    public CreatureVitalityPhase ActivityPhase;
    public ulong LastFedTick;

    public static CreatureEcologyVitality Create(
        uint genomeSeed,
        TrophicLevel trophic,
        bool isNocturnal = false,
        float initialHunger01 = 0.25f)
    {
        uint h = genomeSeed ^ 0x9E3779B9u;
        h ^= h >> 16;
        h *= 0x85EBCA6Bu;
        h ^= h >> 13;
        float scaleVar = 0.85f + ((h & 0xFF) / 255.0f) * 0.35f;
        float metabVar = 0.85f + (((h >> 8) & 0xFF) / 255.0f) * 0.30f;

        return new CreatureEcologyVitality
        {
            GenomeSeed = genomeSeed,
            BodyScale = scaleVar,
            MetabolicRate = metabVar,
            Hunger01 = Math.Clamp(initialHunger01, 0.0f, 1.0f),
            RestEnergy01 = 1.0f,
            Fear01 = 0.0f,
            Stamina01 = 1.0f,
            IsNocturnal = isNocturnal ? (byte)1 : (byte)0,
            Trophic = trophic,
            ActivityPhase = CreatureVitalityPhase.Foraging,
            LastFedTick = 0
        };
    }

    public void Step(float dt, float daylight01, bool isExerting = false)
    {
        if (dt <= 0.0f) return;

        bool isNight = daylight01 < 0.32f;
        bool shouldRest = (IsNocturnal == 0 && isNight && Hunger01 < 0.75f)
                       || (IsNocturnal != 0 && !isNight && daylight01 > 0.65f && Hunger01 < 0.75f)
                       || RestEnergy01 < 0.20f;

        float burnMul = isExerting ? 1.8f : (shouldRest ? 0.4f : 1.0f);
        Hunger01 = Math.Clamp(Hunger01 + (0.0014f * MetabolicRate * burnMul * dt), 0.0f, 1.0f);

        if (shouldRest && !isExerting)
        {
            RestEnergy01 = Math.Clamp(RestEnergy01 + (0.025f * dt), 0.0f, 1.0f);
            Stamina01 = Math.Clamp(Stamina01 + (0.08f * dt), 0.0f, 1.0f);
            ActivityPhase = CreatureVitalityPhase.Resting;
        }
        else
        {
            float fatigueDrain = isExerting ? 0.008f : 0.002f;
            RestEnergy01 = Math.Clamp(RestEnergy01 - (fatigueDrain * dt), 0.0f, 1.0f);
            Stamina01 = Math.Clamp(Stamina01 + (isExerting ? -0.05f : 0.04f) * dt, 0.0f, 1.0f);
            ActivityPhase = Fear01 > 0.55f
                ? CreatureVitalityPhase.Fleeing
                : (Hunger01 > 0.45f && Trophic != TrophicLevel.PrimaryConsumer
                    ? CreatureVitalityPhase.Hunting
                    : CreatureVitalityPhase.Foraging);
        }

        Fear01 = Math.Clamp(Fear01 - (0.05f * dt), 0.0f, 1.0f);
    }

    public void ConsumeMeal(float nutrition01, ulong tickIndex)
    {
        Hunger01 = Math.Clamp(Hunger01 - MathF.Max(0.05f, nutrition01), 0.0f, 1.0f);
        LastFedTick = tickIndex;
    }
}
