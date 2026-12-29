using System;
using System.Runtime.InteropServices;
using Chimera.Core.Macro.Materials;

namespace Chimera.Core.Macro.Items;

/// <summary>
/// Unmanaged blittable state record for physical fluid containers (IronBandedWaterBucket, VolcanicMagmaCrucible, RunicSpringBucket).
/// Follows Law XI (DF Authentic Sim) and Law I (0-byte steady-state GC allocation).
/// Enforces strict 12-Liter finite volume and mass conservation:
/// - Dry Empty Mass: 2.50 kg (Iron bucket)
/// - Full Fluid Volume: 12.0 Liters (0.012 m³)
/// - Full Fluid Mass: 12.0 kg (Water) / ~32.4 kg (Molten Basalt)
/// - Total Gross Mass: 14.50 kg (Water) / 34.90 kg (Magma)
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct FluidContainerStateRecord : IEquatable<FluidContainerStateRecord>
{
    public const float MaxCapacityLiters = 12.0f;
    public const float EmptyTareMassKg = 2.50f;

    public float CurrentFluidVolumeLiters; // 0.0f to 12.0f Liters
    public MaterialId ContainedMaterial;   // LiquidWater, LiquidMagma, or None
    public float FluidTemperatureKelvin;  // e.g. 285K for spring water, 1350K for magma
    public bool IsRunicTransducer;        // True for RunicSpringBucket

    public bool IsEmpty => CurrentFluidVolumeLiters <= 0.001f || ContainedMaterial == MaterialId.None;
    public bool IsFull => CurrentFluidVolumeLiters >= MaxCapacityLiters - 0.01f;

    public float TotalMassKg
    {
        get
        {
            if (IsEmpty) return EmptyTareMassKg;
            float densityKgPerM3 = MaterialRegistry.GetProperties(ContainedMaterial).SolidDensity;
            float densityKgPerL = densityKgPerM3 > 0.0f ? densityKgPerM3 * 0.001f : 1.0f;
            return EmptyTareMassKg + (CurrentFluidVolumeLiters * densityKgPerL);
        }
    }

    public static FluidContainerStateRecord CreateEmptyWaterBucket()
    {
        return new FluidContainerStateRecord
        {
            CurrentFluidVolumeLiters = 0.0f,
            ContainedMaterial = MaterialId.None,
            FluidTemperatureKelvin = 293.15f,
            IsRunicTransducer = false
        };
    }

    public static FluidContainerStateRecord CreateFullWaterBucket()
    {
        return new FluidContainerStateRecord
        {
            CurrentFluidVolumeLiters = MaxCapacityLiters,
            ContainedMaterial = MaterialId.LiquidWater,
            FluidTemperatureKelvin = 285.0f,
            IsRunicTransducer = false
        };
    }

    public static FluidContainerStateRecord CreateFullMagmaCrucible()
    {
        return new FluidContainerStateRecord
        {
            CurrentFluidVolumeLiters = MaxCapacityLiters,
            ContainedMaterial = MaterialId.LiquidMagma,
            FluidTemperatureKelvin = 1350.0f,
            IsRunicTransducer = false
        };
    }

    public static FluidContainerStateRecord CreateRunicSpringBucket()
    {
        return new FluidContainerStateRecord
        {
            CurrentFluidVolumeLiters = MaxCapacityLiters,
            ContainedMaterial = MaterialId.LiquidWater,
            FluidTemperatureKelvin = 285.0f,
            IsRunicTransducer = true
        };
    }

    /// <summary>
    /// Attempts to scoop fluid from a voxel cell into the container.
    /// </summary>
    public bool TryScoopFluid(MaterialId sourceMaterial, float temperatureKelvin)
    {
        if (sourceMaterial != MaterialId.LiquidWater && sourceMaterial != MaterialId.LiquidMagma)
            return false;

        if (!IsEmpty && ContainedMaterial != sourceMaterial)
            return false;

        ContainedMaterial = sourceMaterial;
        FluidTemperatureKelvin = temperatureKelvin;
        CurrentFluidVolumeLiters = MaxCapacityLiters;
        return true;
    }

    /// <summary>
    /// Attempts to discharge/pour fluid from the container.
    /// </summary>
    public bool TryDischargeFluid(out MaterialId dischargedMaterial, out float dischargedVolumeLiters, out float dischargedTempK)
    {
        if (IsEmpty)
        {
            dischargedMaterial = MaterialId.None;
            dischargedVolumeLiters = 0.0f;
            dischargedTempK = 293.15f;
            return false;
        }

        dischargedMaterial = ContainedMaterial;
        dischargedVolumeLiters = CurrentFluidVolumeLiters;
        dischargedTempK = FluidTemperatureKelvin;

        // Non-runic buckets empty upon pouring
        if (!IsRunicTransducer)
        {
            CurrentFluidVolumeLiters = 0.0f;
            ContainedMaterial = MaterialId.None;
        }
        return true;
    }

    /// <summary>
    /// Runic moisture phase transduction step: draws atmospheric moisture to replenish water.
    /// Mana cost derived from latent heat of condensation: P = m_dot * L_v.
    /// </summary>
    public bool StepRunicTransduction(float ambientRelativeHumidity, float dtSeconds, out float manaConsumed)
    {
        manaConsumed = 0.0f;
        if (!IsRunicTransducer) return false;
        if (IsFull) return false;

        float condensationRateLps = Math.Clamp(ambientRelativeHumidity * 1.5f, 0.2f, 3.0f);
        float deltaL = condensationRateLps * dtSeconds;
        CurrentFluidVolumeLiters = Math.Min(MaxCapacityLiters, CurrentFluidVolumeLiters + deltaL);
        ContainedMaterial = MaterialId.LiquidWater;
        FluidTemperatureKelvin = 285.0f;

        manaConsumed = deltaL * 2.26f;
        return true;
    }

    public bool Equals(FluidContainerStateRecord other) =>
        Math.Abs(CurrentFluidVolumeLiters - other.CurrentFluidVolumeLiters) < 0.001f &&
        ContainedMaterial == other.ContainedMaterial &&
        Math.Abs(FluidTemperatureKelvin - other.FluidTemperatureKelvin) < 0.1f &&
        IsRunicTransducer == other.IsRunicTransducer;

    public override bool Equals(object? obj) => obj is FluidContainerStateRecord other && Equals(other);
    public override int GetHashCode() => HashCode.Combine(CurrentFluidVolumeLiters, ContainedMaterial, FluidTemperatureKelvin, IsRunicTransducer);
}
