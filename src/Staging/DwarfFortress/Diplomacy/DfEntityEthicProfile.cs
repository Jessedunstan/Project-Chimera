using System;
using System.Runtime.InteropServices;

namespace Chimera.Staging.DwarfFortress.Diplomacy;

/// <summary>
/// Unmanaged cultural ethics profile mapping DF ethics into continuous scalar dimensions [-1.0 .. +1.0].
/// Zero heap allocations.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public readonly struct DfEntityEthicProfile : IEquatable<DfEntityEthicProfile>
{
    public float NatureSanctity { get; } // -1.0 (exploit) to +1.0 (sacred worship)
    public float SlaveryTolerance { get; } // -1.0 (abhorrent) to +1.0 (normative)
    public float AnthropophagyAcceptance { get; } // -1.0 (taboo) to +1.0 (ritual/honorable)
    public float MercantileHonesty { get; } // -1.0 (banditry/fraud) to +1.0 (strict contract fidelity)

    public DfEntityEthicProfile(
        float natureSanctity,
        float slaveryTolerance,
        float anthropophagyAcceptance,
        float mercantileHonesty)
    {
        NatureSanctity = Math.Clamp(natureSanctity, -1.0f, 1.0f);
        SlaveryTolerance = Math.Clamp(slaveryTolerance, -1.0f, 1.0f);
        AnthropophagyAcceptance = Math.Clamp(anthropophagyAcceptance, -1.0f, 1.0f);
        MercantileHonesty = Math.Clamp(mercantileHonesty, -1.0f, 1.0f);
    }

    /// <summary>
    /// Dwarven Mountainhome: Industrial metalworkers, stone lovers, contract-bound, anti-slavery.
    /// </summary>
    public static DfEntityEthicProfile CreateDwarvenEthics() =>
        new(natureSanctity: -0.75f, slaveryTolerance: -1.0f, anthropophagyAcceptance: -1.0f, mercantileHonesty: 1.0f);

    /// <summary>
    /// Elven Forest Retreat: Tree worshipers, anti-wood crafts, practice ritual enemy cannibalism.
    /// </summary>
    public static DfEntityEthicProfile CreateElvenEthics() =>
        new(natureSanctity: 1.0f, slaveryTolerance: -1.0f, anthropophagyAcceptance: 0.85f, mercantileHonesty: 0.50f);

    /// <summary>
    /// Human Town / Realm: Pragmatic generalists, moderate trade honesty.
    /// </summary>
    public static DfEntityEthicProfile CreateHumanEthics() =>
        new(natureSanctity: 0.0f, slaveryTolerance: -0.50f, anthropophagyAcceptance: -1.0f, mercantileHonesty: 0.60f);

    /// <summary>
    /// Goblin Dark Pit: Brutal conquerors, widespread slavery, bandit economy.
    /// </summary>
    public static DfEntityEthicProfile CreateGoblinEthics() =>
        new(natureSanctity: -0.90f, slaveryTolerance: 1.0f, anthropophagyAcceptance: 0.50f, mercantileHonesty: -0.85f);

    public bool Equals(DfEntityEthicProfile other) =>
        NatureSanctity == other.NatureSanctity &&
        SlaveryTolerance == other.SlaveryTolerance &&
        AnthropophagyAcceptance == other.AnthropophagyAcceptance &&
        MercantileHonesty == other.MercantileHonesty;

    public override bool Equals(object? obj) => obj is DfEntityEthicProfile other && Equals(other);
    public override int GetHashCode() => HashCode.Combine(NatureSanctity, SlaveryTolerance, AnthropophagyAcceptance, MercantileHonesty);
}
