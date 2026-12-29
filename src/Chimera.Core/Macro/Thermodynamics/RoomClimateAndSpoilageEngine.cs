using System;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Chimera.Core.Common;
using Chimera.Core.Macro.Items;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Micro.Psychology;

namespace Chimera.Core.Macro.Thermodynamics;

/// <summary>
/// Active climate-control apparatus kind (RimWorld / DF thermal engineering).
/// </summary>
public enum RoomClimateDeviceKind : byte
{
    Cooler = 0,
    Heater = 1,
    Vent = 2
}

/// <summary>
/// Unmanaged thermal room zone coupled to voxel enclosure geometry and <see cref="DfThermodynamicsEngine"/>.
/// Zero heap allocations.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct RoomThermalZone
{
    public uint ZoneId;
    public float VolumeM3;
    public float WallSurfaceAreaM2;
    public float InsulationFactor01;   // [0, 1]: 0 = uninsulated/open air, 1 = sealed insulated stone vault
    public float TargetTempK;
    public float CurrentTempK;
    public float ExteriorTempK;
    public float NetThermalPowerWatts;
    public int AnchorCellX;
    public int AnchorCellY;
    public int AnchorCellZ;
    public byte IsEnclosed;
    public byte ActiveClimateFlags;       // Bit 0 = Cooling, Bit 1 = Heating, Bit 2 = Venting
    public ushort Padding;

    public readonly float CurrentTempCelsius => SimulationConstants.KelvinToCelsius(CurrentTempK);
    public readonly float CurrentTempUrist => ((CurrentTempK - 273.15f) * 1.8f) + 10000.0f;
    public readonly bool IsFreezing => CurrentTempK < RoomClimateAndSpoilageEngine.FreezingPointK;
    public readonly bool IsRefrigerated =>
        CurrentTempK >= RoomClimateAndSpoilageEngine.FreezingPointK &&
        CurrentTempK < RoomClimateAndSpoilageEngine.RefrigeratedThresholdK;

    public static RoomThermalZone Create(
        uint zoneId,
        float volumeM3,
        float targetTempK = 293.15f,
        float initialTempK = 293.15f,
        float exteriorTempK = 293.15f,
        float insulationFactor01 = 0.75f,
        bool isEnclosed = true,
        int anchorCellX = 8,
        int anchorCellY = 4,
        int anchorCellZ = 8)
    {
        float vol = MathF.Max(1.0f, volumeM3);
        float side = MathF.Cbrt(vol);
        float area = 6.0f * side * side;
        return new RoomThermalZone
        {
            ZoneId = zoneId,
            VolumeM3 = vol,
            WallSurfaceAreaM2 = MathF.Max(6.0f, area),
            InsulationFactor01 = Math.Clamp(insulationFactor01, 0.0f, 1.0f),
            TargetTempK = Math.Clamp(targetTempK, 50.0f, 3500.0f),
            CurrentTempK = Math.Clamp(initialTempK, 50.0f, 3500.0f),
            ExteriorTempK = Math.Clamp(exteriorTempK, 50.0f, 3500.0f),
            NetThermalPowerWatts = 0.0f,
            AnchorCellX = anchorCellX,
            AnchorCellY = anchorCellY,
            AnchorCellZ = anchorCellZ,
            IsEnclosed = isEnclosed ? (byte)1 : (byte)0,
            ActiveClimateFlags = 0
        };
    }

    public static RoomThermalZone CreateFromEnclosureScan(
        uint zoneId,
        in EnclosureVoxelScan scan,
        float targetTempK = 293.15f,
        float initialTempK = 293.15f,
        float exteriorTempK = 293.15f,
        float insulationFactor01 = 0.80f,
        int anchorCellX = 8,
        int anchorCellY = 4,
        int anchorCellZ = 8)
    {
        float height = scan.HasOverheadSolid ? Math.Clamp(scan.HeadroomY + 2.0f, 2.0f, 12.0f) : 4.0f;
        float area = MathF.Max(1.0f, scan.HorizontalArea);
        float volume = MathF.Max(1.0f, area * height);
        float wallArea = (2.0f * area) + (2.0f * (Math.Max(1, scan.SpanX) + Math.Max(1, scan.SpanZ)) * height);

        return new RoomThermalZone
        {
            ZoneId = zoneId,
            VolumeM3 = volume,
            WallSurfaceAreaM2 = MathF.Max(6.0f, wallArea),
            InsulationFactor01 = Math.Clamp(insulationFactor01, 0.0f, 1.0f),
            TargetTempK = Math.Clamp(targetTempK, 50.0f, 3500.0f),
            CurrentTempK = Math.Clamp(initialTempK, 50.0f, 3500.0f),
            ExteriorTempK = Math.Clamp(exteriorTempK, 50.0f, 3500.0f),
            NetThermalPowerWatts = 0.0f,
            AnchorCellX = anchorCellX,
            AnchorCellY = anchorCellY,
            AnchorCellZ = anchorCellZ,
            IsEnclosed = scan.HasOverheadSolid ? (byte)1 : (byte)0,
            ActiveClimateFlags = 0
        };
    }

    public void UpdateFromEnclosureScan(in EnclosureVoxelScan scan)
    {
        float height = scan.HasOverheadSolid ? Math.Clamp(scan.HeadroomY + 2.0f, 2.0f, 12.0f) : 4.0f;
        float area = MathF.Max(1.0f, scan.HorizontalArea);
        VolumeM3 = MathF.Max(1.0f, area * height);
        WallSurfaceAreaM2 = MathF.Max(6.0f, (2.0f * area) + (2.0f * (Math.Max(1, scan.SpanX) + Math.Max(1, scan.SpanZ)) * height));
        IsEnclosed = scan.HasOverheadSolid ? (byte)1 : (byte)0;
    }
}

/// <summary>
/// Unmanaged room climate apparatus (<see cref="RoomClimateDeviceKind.Cooler"/>, <see cref="RoomClimateDeviceKind.Heater"/>, <see cref="RoomClimateDeviceKind.Vent"/>)
/// transferring heat between <see cref="SourceZoneIndex"/> and <see cref="SinkZoneIndex"/> (-1 = exterior).
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct RoomClimateDevice
{
    public uint DeviceId;
    public RoomClimateDeviceKind Kind;
    public byte Enabled;
    public ushort Padding;
    public int SourceZoneIndex;
    public int SinkZoneIndex;          // -1 = exterior atmosphere; >= 0 = adjacent RoomThermalZone index
    public float PowerWatts;
    public float TargetTempK;
    public float VentOpen01;
    public float CopEfficiency;        // Coefficient of performance (Cooler heat pump ~2.5, Heater ~1.0)
    public float ActiveThermalFlowWatts;

    public static RoomClimateDevice CreateCooler(
        uint deviceId,
        int sourceZoneIndex,
        int sinkZoneIndex = -1,
        float powerWatts = 3000.0f,
        float targetTempK = 268.15f,
        float copEfficiency = 2.5f) => new()
    {
        DeviceId = deviceId,
        Kind = RoomClimateDeviceKind.Cooler,
        Enabled = 1,
        SourceZoneIndex = sourceZoneIndex,
        SinkZoneIndex = sinkZoneIndex,
        PowerWatts = MathF.Max(0.0f, powerWatts),
        TargetTempK = Math.Clamp(targetTempK, 50.0f, 3500.0f),
        VentOpen01 = 1.0f,
        CopEfficiency = MathF.Max(0.5f, copEfficiency),
        ActiveThermalFlowWatts = 0.0f
    };

    public static RoomClimateDevice CreateHeater(
        uint deviceId,
        int sourceZoneIndex,
        float powerWatts = 2500.0f,
        float targetTempK = 294.15f) => new()
    {
        DeviceId = deviceId,
        Kind = RoomClimateDeviceKind.Heater,
        Enabled = 1,
        SourceZoneIndex = sourceZoneIndex,
        SinkZoneIndex = -1,
        PowerWatts = MathF.Max(0.0f, powerWatts),
        TargetTempK = Math.Clamp(targetTempK, 50.0f, 3500.0f),
        VentOpen01 = 1.0f,
        CopEfficiency = 1.0f,
        ActiveThermalFlowWatts = 0.0f
    };

    public static RoomClimateDevice CreateVent(
        uint deviceId,
        int zoneAIndex,
        int zoneBIndex,
        float ventOpen01 = 1.0f,
        float maxConductanceWatts = 1200.0f) => new()
    {
        DeviceId = deviceId,
        Kind = RoomClimateDeviceKind.Vent,
        Enabled = 1,
        SourceZoneIndex = zoneAIndex,
        SinkZoneIndex = zoneBIndex,
        PowerWatts = MathF.Max(0.0f, maxConductanceWatts),
        TargetTempK = 293.15f,
        VentOpen01 = Math.Clamp(ventOpen01, 0.0f, 1.0f),
        CopEfficiency = 1.0f,
        ActiveThermalFlowWatts = 0.0f
    };
}

/// <summary>
/// Unmanaged perishable food stack tracked for Arrhenius-governed temperature spoilage.
/// Zero heap allocations.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct PerishableFoodStack
{
    public uint StackId;
    public SimItemArchetypeId Archetype;
    public MaterialId Material;
    public int ZoneIndex;              // -1 = ambient exterior (293.15K); >= 0 = RoomThermalZone index
    public int UnitCount;
    public float Freshness01;          // 1.0 = freshly harvested/cooked, 0.0 = completely spoiled
    public float SpoilageProgress01;   // 0.0 = fresh, 1.0 = spoiled
    public float BaseRotRatePerSecond; // Reference rot rate at 293.15 K (20 C)
    public float ActivationEnergyK;    // Arrhenius Ea / R in Kelvin (default 6500 K)
    public float LastComputedRotRatePerSec;
    public float ZoneTempK;
    public byte IsSpoiled;
    public byte IsFrozen;
    public byte IsRefrigerated;
    public byte Padding;

    public static PerishableFoodStack Create(
        uint stackId,
        SimItemArchetypeId archetype,
        int zoneIndex,
        int unitCount = 10,
        float baseRotRatePerSecond = 1.0f / 3600.0f,
        float activationEnergyK = 6500.0f,
        MaterialId material = MaterialId.FloraPlumpHelmet) => new()
    {
        StackId = stackId,
        Archetype = archetype,
        Material = material,
        ZoneIndex = zoneIndex,
        UnitCount = Math.Max(0, unitCount),
        Freshness01 = 1.0f,
        SpoilageProgress01 = 0.0f,
        BaseRotRatePerSecond = MathF.Max(0.0f, baseRotRatePerSecond),
        ActivationEnergyK = Math.Clamp(activationEnergyK, 500.0f, 25000.0f),
        LastComputedRotRatePerSec = baseRotRatePerSecond,
        ZoneTempK = 293.15f,
        IsSpoiled = 0,
        IsFrozen = 0,
        IsRefrigerated = 0
    };
}

/// <summary>
/// Pure C# Room Climate Control, <see cref="DfThermodynamicsEngine"/> Coupling, and
/// Temperature-Driven Food Spoilage Engine. Zero steady-state GC allocations.
/// </summary>
public sealed class RoomClimateAndSpoilageEngine
{
    public const int DefaultMaxZones = 64;
    public const int DefaultMaxDevices = 128;
    public const int DefaultMaxFoodStacks = 256;

    public const float FreezingPointK = 273.15f;
    public const float RefrigeratedThresholdK = 277.15f;
    public const float WarmSpoilageThresholdK = 295.0f;
    public const float ReferenceTempK = 293.15f;
    public const float AirHeatCapacityJPerM3K = 1231.0f; // rho_air * cp_air (~1.225 * 1005)
    public const float DefaultAmbientExteriorK = 293.15f;

    private readonly RoomThermalZone[] _zones;
    private readonly float[] _zoneAccumulatedWatts;
    private readonly RoomClimateDevice[] _devices;
    private readonly PerishableFoodStack[] _foodStacks;

    private int _zoneCount;
    private int _deviceCount;
    private int _foodStackCount;

    public int ZoneCount => _zoneCount;
    public int DeviceCount => _deviceCount;
    public int FoodStackCount => _foodStackCount;
    public ulong TotalStepsExecuted { get; private set; }
    public int SpoiledStackCount { get; private set; }

    public RoomClimateAndSpoilageEngine(
        int maxZones = DefaultMaxZones,
        int maxDevices = DefaultMaxDevices,
        int maxFoodStacks = DefaultMaxFoodStacks)
    {
        int zCap = Math.Max(1, maxZones);
        _zones = new RoomThermalZone[zCap];
        _zoneAccumulatedWatts = new float[zCap];
        _devices = new RoomClimateDevice[Math.Max(1, maxDevices)];
        _foodStacks = new PerishableFoodStack[Math.Max(1, maxFoodStacks)];
    }

    public int AddOrUpdateZone(in RoomThermalZone zone)
    {
        for (int i = 0; i < _zoneCount; i++)
        {
            if (_zones[i].ZoneId == zone.ZoneId)
            {
                _zones[i] = zone;
                return i;
            }
        }

        if (_zoneCount >= _zones.Length) return -1;
        int idx = _zoneCount++;
        _zones[idx] = zone;
        return idx;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ref RoomThermalZone GetZone(int index)
    {
        if ((uint)index >= (uint)_zoneCount) throw new ArgumentOutOfRangeException(nameof(index));
        return ref _zones[index];
    }

    public int AddOrUpdateDevice(in RoomClimateDevice device)
    {
        for (int i = 0; i < _deviceCount; i++)
        {
            if (_devices[i].DeviceId == device.DeviceId)
            {
                _devices[i] = device;
                return i;
            }
        }

        if (_deviceCount >= _devices.Length) return -1;
        int idx = _deviceCount++;
        _devices[idx] = device;
        return idx;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ref RoomClimateDevice GetDevice(int index)
    {
        if ((uint)index >= (uint)_deviceCount) throw new ArgumentOutOfRangeException(nameof(index));
        return ref _devices[index];
    }

    public int AddOrUpdateFoodStack(in PerishableFoodStack stack)
    {
        for (int i = 0; i < _foodStackCount; i++)
        {
            if (_foodStacks[i].StackId == stack.StackId)
            {
                _foodStacks[i] = stack;
                return i;
            }
        }

        if (_foodStackCount >= _foodStacks.Length) return -1;
        int idx = _foodStackCount++;
        _foodStacks[idx] = stack;
        return idx;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ref PerishableFoodStack GetFoodStack(int index)
    {
        if ((uint)index >= (uint)_foodStackCount) throw new ArgumentOutOfRangeException(nameof(index));
        return ref _foodStacks[index];
    }

    /// <summary>
    /// Computes continuous Arrhenius-like spoilage rate (1/s) at <paramref name="temperatureK"/>.
    /// Frozen (&lt; 273.15K) exhibits near-zero ice-arrested rot; refrigerated (&lt; 277.15K) slows rot;
    /// warm (&gt; 295K) accelerates rot exponentially.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float ComputeArrheniusRotRate(
        float temperatureK,
        float baseRotRatePerSecond,
        float activationEnergyK = 6500.0f)
    {
        if (baseRotRatePerSecond <= 0.0f) return 0.0f;

        float safeTempK = Math.Clamp(temperatureK, 50.0f, 3500.0f);
        float exponent = -activationEnergyK * ((1.0f / safeTempK) - (1.0f / ReferenceTempK));
        float clampedExp = Math.Clamp(exponent, -20.0f, 12.0f);
        float arrhenius = baseRotRatePerSecond * MathF.Exp(clampedExp);

        if (safeTempK < FreezingPointK)
        {
            // Ice crystallization arrests microbial & enzymatic diffusion below 273.15 K
            float subZeroDepth = FreezingPointK - safeTempK;
            float freezeArrest = 0.002f * MathF.Exp(-0.15f * MathF.Min(subZeroDepth, 40.0f));
            return arrhenius * freezeArrest;
        }

        return arrhenius;
    }

    /// <summary>
    /// Advances HVAC heat exchange, enclosure wall conduction, optional <see cref="DfThermodynamicsEngine"/>
    /// cell coupling, and food spoilage across a fixed tick delta (default 1/60s). Zero steady-state GC.
    /// </summary>
    public void Step(float dtSeconds = SimulationConstants.FixedMicroDeltaTime, DfThermodynamicsEngine? dfThermo = null)
    {
        TotalStepsExecuted++;
        float dt = Math.Clamp(dtSeconds, 0.0f, 1.0f);
        if (dt <= 0.0f) return;

        Array.Clear(_zoneAccumulatedWatts, 0, _zoneCount);
        for (int z = 0; z < _zoneCount; z++)
        {
            _zones[z].ActiveClimateFlags = 0;
        }

        // 1. Couple zones with DfThermodynamicsEngine cells (when attached)
        if (dfThermo != null)
        {
            for (int z = 0; z < _zoneCount; z++)
            {
                ref var zone = ref _zones[z];
                if (!dfThermo.InBounds(zone.AnchorCellX, zone.AnchorCellY, zone.AnchorCellZ)) continue;

                ref var cell = ref dfThermo.GetCell(zone.AnchorCellX, zone.AnchorCellY, zone.AnchorCellZ);
                float cellTempK = Math.Clamp(cell.TemperatureKelvin, 50.0f, 3500.0f);
                float dfCouplingWatts = (cellTempK - zone.CurrentTempK) * 18.0f * (1.0f - (0.75f * zone.InsulationFactor01));
                _zoneAccumulatedWatts[z] += dfCouplingWatts;

                // Push room air temperature back toward DfThermalCell in Degrees Urist
                float blendedTempK = zone.CurrentTempK + ((cellTempK - zone.CurrentTempK) * 0.25f);
                cell.TemperatureUrist = Math.Clamp(((blendedTempK - 273.15f) * 1.8f) + 10000.0f, 0.0f, 50000.0f);
            }
        }

        // 2. Step HVAC devices (Cooler, Heater, Vent)
        for (int d = 0; d < _deviceCount; d++)
        {
            ref var dev = ref _devices[d];
            dev.ActiveThermalFlowWatts = 0.0f;

            if (dev.Enabled == 0 || (uint)dev.SourceZoneIndex >= (uint)_zoneCount) continue;

            ref var src = ref _zones[dev.SourceZoneIndex];
            float srcCapacityJK = AirHeatCapacityJPerM3K * MathF.Max(1.0f, src.VolumeM3);

            switch (dev.Kind)
            {
                case RoomClimateDeviceKind.Cooler:
                {
                    if (src.CurrentTempK <= dev.TargetTempK) break;

                    float maxCoolWatts = dev.PowerWatts * dev.CopEfficiency * Math.Clamp(dev.VentOpen01, 0.1f, 1.0f);
                    float maxWattsToTarget = ((src.CurrentTempK - dev.TargetTempK) * srcCapacityJK) / dt;
                    float coolWatts = MathF.Min(maxCoolWatts, MathF.Max(0.0f, maxWattsToTarget));

                    if (coolWatts > 0.001f)
                    {
                        _zoneAccumulatedWatts[dev.SourceZoneIndex] -= coolWatts;
                        src.ActiveClimateFlags |= 0x01;
                        dev.ActiveThermalFlowWatts = -coolWatts;

                        // Conservation of energy: waste heat = removed heat + electrical input work
                        if ((uint)dev.SinkZoneIndex < (uint)_zoneCount && dev.SinkZoneIndex != dev.SourceZoneIndex)
                        {
                            float electricalWork = coolWatts / MathF.Max(0.5f, dev.CopEfficiency);
                            _zoneAccumulatedWatts[dev.SinkZoneIndex] += coolWatts + electricalWork;
                            _zones[dev.SinkZoneIndex].ActiveClimateFlags |= 0x02;
                        }
                    }
                    break;
                }

                case RoomClimateDeviceKind.Heater:
                {
                    if (src.CurrentTempK >= dev.TargetTempK) break;

                    float maxHeatWatts = dev.PowerWatts * Math.Clamp(dev.VentOpen01, 0.1f, 1.0f);
                    float maxWattsToTarget = ((dev.TargetTempK - src.CurrentTempK) * srcCapacityJK) / dt;
                    float heatWatts = MathF.Min(maxHeatWatts, MathF.Max(0.0f, maxWattsToTarget));

                    if (heatWatts > 0.001f)
                    {
                        _zoneAccumulatedWatts[dev.SourceZoneIndex] += heatWatts;
                        src.ActiveClimateFlags |= 0x02;
                        dev.ActiveThermalFlowWatts = heatWatts;
                    }
                    break;
                }

                case RoomClimateDeviceKind.Vent:
                {
                    if (dev.VentOpen01 <= 0.001f) break;

                    float sinkTempK;
                    bool hasSinkZone = (uint)dev.SinkZoneIndex < (uint)_zoneCount && dev.SinkZoneIndex != dev.SourceZoneIndex;
                    sinkTempK = hasSinkZone ? _zones[dev.SinkZoneIndex].CurrentTempK : src.ExteriorTempK;

                    float deltaT = sinkTempK - src.CurrentTempK;
                    if (MathF.Abs(deltaT) < 0.01f) break;

                    float conductanceWPerK = MathF.Max(1.0f, dev.PowerWatts * 0.05f) * dev.VentOpen01;
                    float rawFlow = conductanceWPerK * deltaT;

                    // Prevent single-step thermal overshoot past equilibrium
                    float sinkCapacityJK = hasSinkZone
                        ? AirHeatCapacityJPerM3K * MathF.Max(1.0f, _zones[dev.SinkZoneIndex].VolumeM3)
                        : srcCapacityJK * 100.0f;
                    float eqTempK = ((src.CurrentTempK * srcCapacityJK) + (sinkTempK * sinkCapacityJK)) / (srcCapacityJK + sinkCapacityJK);
                    float maxEquilibriumWatts = MathF.Abs(eqTempK - src.CurrentTempK) * srcCapacityJK / dt;
                    float flowWatts = Math.Clamp(rawFlow, -maxEquilibriumWatts, maxEquilibriumWatts);

                    _zoneAccumulatedWatts[dev.SourceZoneIndex] += flowWatts;
                    src.ActiveClimateFlags |= 0x04;
                    dev.ActiveThermalFlowWatts = flowWatts;

                    if (hasSinkZone)
                    {
                        _zoneAccumulatedWatts[dev.SinkZoneIndex] -= flowWatts;
                        _zones[dev.SinkZoneIndex].ActiveClimateFlags |= 0x04;
                    }
                    break;
                }
            }
        }

        // 3. Apply passive enclosure wall leakage and integrate zone temperatures
        for (int z = 0; z < _zoneCount; z++)
        {
            ref var zone = ref _zones[z];
            float uValue = zone.IsEnclosed != 0
                ? ((1.0f - zone.InsulationFactor01) * 8.0f) + 0.35f
                : 45.0f;

            float passiveLossWatts = uValue * MathF.Max(6.0f, zone.WallSurfaceAreaM2) * (zone.ExteriorTempK - zone.CurrentTempK);
            float netWatts = _zoneAccumulatedWatts[z] + passiveLossWatts;
            zone.NetThermalPowerWatts = netWatts;

            float heatCapacityJK = AirHeatCapacityJPerM3K * MathF.Max(1.0f, zone.VolumeM3);
            float deltaT = (netWatts * dt) / heatCapacityJK;
            float nextTemp = zone.CurrentTempK + deltaT;
            zone.CurrentTempK = float.IsFinite(nextTemp) ? Math.Clamp(nextTemp, 50.0f, 3500.0f) : ReferenceTempK;
        }

        // 4. Advance food spoilage in all zones
        StepSpoilage(dt);
    }

    /// <summary>
    /// Advances perishable food spoilage using continuous Arrhenius kinetics across each stack's thermal zone.
    /// Zero steady-state GC allocation.
    /// </summary>
    public void StepSpoilage(float dtSeconds = SimulationConstants.FixedMicroDeltaTime)
    {
        float dt = Math.Clamp(dtSeconds, 0.0f, 10.0f);
        if (dt <= 0.0f) return;

        int spoiledCount = 0;

        for (int i = 0; i < _foodStackCount; i++)
        {
            ref var stack = ref _foodStacks[i];
            float tempK = ((uint)stack.ZoneIndex < (uint)_zoneCount)
                ? _zones[stack.ZoneIndex].CurrentTempK
                : DefaultAmbientExteriorK;

            stack.ZoneTempK = tempK;
            stack.IsFrozen = tempK < FreezingPointK ? (byte)1 : (byte)0;
            stack.IsRefrigerated = (tempK >= FreezingPointK && tempK < RefrigeratedThresholdK) ? (byte)1 : (byte)0;

            if (stack.IsSpoiled != 0 || stack.UnitCount <= 0)
            {
                stack.LastComputedRotRatePerSec = 0.0f;
                if (stack.IsSpoiled != 0) spoiledCount++;
                continue;
            }

            float rotRate = ComputeArrheniusRotRate(tempK, stack.BaseRotRatePerSecond, stack.ActivationEnergyK);
            stack.LastComputedRotRatePerSec = rotRate;

            stack.SpoilageProgress01 = Math.Clamp(stack.SpoilageProgress01 + (rotRate * dt), 0.0f, 1.0f);
            stack.Freshness01 = Math.Clamp(1.0f - stack.SpoilageProgress01, 0.0f, 1.0f);

            if (stack.Freshness01 <= 0.0001f)
            {
                stack.Freshness01 = 0.0f;
                stack.SpoilageProgress01 = 1.0f;
                stack.IsSpoiled = 1;
                spoiledCount++;
            }
        }

        SpoiledStackCount = spoiledCount;
    }
}
