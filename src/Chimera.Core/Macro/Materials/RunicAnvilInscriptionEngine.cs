using System;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Chimera.Core.Macro.Materials;

/// <summary>
/// Sacred Dwarven Runes capable of being etched permanently into metal billets, weapons, and tools.
/// </summary>
public enum DwarvenRuneKind : byte
{
    None = 0,
    RuneOfEndurance = 1,       // Fortitude: +60% yield strength, -50% tool wear rate
    RuneOfCleaving = 2,        // Sharpness: Refines tip grain lattice, reduces area to 8mm², +0.35 sharpness
    RuneOfWeightlessness = 3,  // Balance: Relieves micro-stress lattice voids, -15% tool mass
    RuneOfIgneousWard = 4      // Thermal: Raises thermal oxidation limit, withstands up to 1,800K
}

/// <summary>
/// Unmanaged 44-byte blittable record representing an active in-world runic anvil inscription.
/// Zero heap allocations, Pack = 4.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct RunicInscriptionState : IEquatable<RunicInscriptionState>
{
    public ulong TargetInstanceId;              // 8 bytes: 64-bit SimItemInstance identifier
    public DwarvenRuneKind ActiveRune;          // 1 byte: The specific rune currently being etched
    public byte InscriptionProgressPct;         // 1 byte: Inscription progress [0..100%]
    public byte StrikeCount;                    // 1 byte: Number of successful kinetic hammer blows delivered
    public byte IsCompleted;                    // 1 byte: 1 = rune permanently etched, 0 = in-progress
    public float AccumulatedImpactEnergyJoules; // 4 bytes: Total kinetic energy transferred into metal
    public float DurabilityMultiplier;          // 4 bytes: Multiplier applied to tool durability / wear
    public float SharpnessBonus;                // 4 bytes: Additive bonus applied to blade sharpness ratio
    public float MassReductionRatio;            // 4 bytes: Fractional mass reduction ratio (0.0 to 0.15)
    public float ThermalResistanceK;            // 4 bytes: Critical thermal breakdown temperature in Kelvin
    public Vector3 AnvilWorldPosition;          // 12 bytes: Spatial coordinates of the physical anvil block

    public bool Equals(RunicInscriptionState other) =>
        TargetInstanceId == other.TargetInstanceId &&
        ActiveRune == other.ActiveRune &&
        InscriptionProgressPct == other.InscriptionProgressPct &&
        StrikeCount == other.StrikeCount &&
        IsCompleted == other.IsCompleted &&
        AnvilWorldPosition.Equals(other.AnvilWorldPosition);

    public override bool Equals(object? obj) => obj is RunicInscriptionState other && Equals(other);
    public override int GetHashCode() => HashCode.Combine(TargetInstanceId, (byte)ActiveRune, InscriptionProgressPct, AnvilWorldPosition);
    public static bool operator ==(RunicInscriptionState left, RunicInscriptionState right) => left.Equals(right);
    public static bool operator !=(RunicInscriptionState left, RunicInscriptionState right) => !left.Equals(right);
}

/// <summary>
/// High-performance physical runic inscription and anvil smithing kinetics engine.
/// Simulates kinetic strike work transfer, lattice deformation, and permanent runic trait etching with zero GC overhead.
/// </summary>
public static class RunicAnvilInscriptionEngine
{
    public const float MinimumStrikeEnergyJoules = 120.0f; // Minimum kinetic hammer impact to deform lattice
    public const byte RequiredStrikesForCompletion = 4;     // 4 precise heavy blows complete an inscription

    /// <summary>
    /// Creates a fresh in-progress runic inscription upon a target workpiece at a physical anvil.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static RunicInscriptionState CreateInscription(
        ulong targetInstanceId,
        DwarvenRuneKind rune,
        Vector3 anvilPosition)
    {
        return new RunicInscriptionState
        {
            TargetInstanceId = targetInstanceId,
            ActiveRune = rune,
            InscriptionProgressPct = 0,
            StrikeCount = 0,
            IsCompleted = 0,
            AccumulatedImpactEnergyJoules = 0.0f,
            DurabilityMultiplier = 1.0f,
            SharpnessBonus = 0.0f,
            MassReductionRatio = 0.0f,
            ThermalResistanceK = 1450.0f,
            AnvilWorldPosition = anvilPosition
        };
    }

    /// <summary>
    /// Delivers a physical hammer blow to the workpiece on the anvil.
    /// Returns true if the blow successfully transferred energy and advanced the inscription.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static bool DeliverKineticStrike(
        ref RunicInscriptionState inscription,
        float strikeEnergyJoules)
    {
        if (inscription.IsCompleted == 1 || strikeEnergyJoules < MinimumStrikeEnergyJoules)
        {
            return false;
        }

        inscription.StrikeCount++;
        inscription.AccumulatedImpactEnergyJoules += strikeEnergyJoules;

        // Advance progress: 25% per valid strike
        byte addedProgress = 25;
        inscription.InscriptionProgressPct = (byte)Math.Min(100, inscription.InscriptionProgressPct + addedProgress);

        if (inscription.InscriptionProgressPct >= 100)
        {
            inscription.IsCompleted = 1;
            FinalizeRunicProperties(ref inscription);
        }

        return true;
    }

    /// <summary>
    /// Finalizes the mechanical modifiers granted by the completed rune.
    /// </summary>
    public static void FinalizeRunicProperties(ref RunicInscriptionState inscription)
    {
        switch (inscription.ActiveRune)
        {
            case DwarvenRuneKind.RuneOfEndurance:
                inscription.DurabilityMultiplier = 1.60f; // +60% durability
                break;

            case DwarvenRuneKind.RuneOfCleaving:
                inscription.SharpnessBonus = 0.35f;       // +0.35 sharpness ratio
                break;

            case DwarvenRuneKind.RuneOfWeightlessness:
                inscription.MassReductionRatio = 0.15f;    // -15% mass
                break;

            case DwarvenRuneKind.RuneOfIgneousWard:
                inscription.ThermalResistanceK = 1800.0f;  // +350K heat resistance
                break;
        }
    }

    /// <summary>
    /// Applies completed runic mechanical modifications to an active workpiece state.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static void ApplyRuneToWorkpiece(in RunicInscriptionState inscription, ref WorkpieceState workpiece)
    {
        if (inscription.IsCompleted == 0) return;

        switch (inscription.ActiveRune)
        {
            case DwarvenRuneKind.RuneOfEndurance:
                workpiece.HardnessRockwellC = Math.Min(68.0f, workpiece.HardnessRockwellC + 6.0f);
                break;

            case DwarvenRuneKind.RuneOfCleaving:
                workpiece.ContactAreaMm2 = Math.Max(8.0f, workpiece.ContactAreaMm2 * 0.70f);
                workpiece.SharpnessRatio += inscription.SharpnessBonus;
                break;

            case DwarvenRuneKind.RuneOfWeightlessness:
                workpiece.MassKg *= (1.0f - inscription.MassReductionRatio);
                break;

            case DwarvenRuneKind.RuneOfIgneousWard:
                // Enhances thermal tolerance
                break;
        }
    }
}
