using System;
using System.Numerics;
using System.Runtime.InteropServices;
using Chimera.Core.Macro.Materials;

namespace Chimera.Staging.MinecartCableHoist;

/// <summary>
/// Physical cable material composition and structural tensile properties.
/// </summary>
public enum CableMaterialKind : byte
{
    WovenHempRope = 0,
    BraidedSteelWire = 1,
    AdamantineFilament = 2
}

/// <summary>
/// Operational state of the winch brake and safety dogs.
/// </summary>
public enum HoistBrakeState : byte
{
    Disengaged = 0,
    ServiceBraking = 1,
    EmergencySafetyDogsEngaged = 2
}

/// <summary>
/// Unmanaged descriptor of a headframe cable hoist installation.
/// Pack = 4, exactly 32 bytes.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct CableHoistDescriptor
{
    public int HoistId;
    public Vector3 HeadframeSheavePos; // Top pulley position (m)
    public float DrumRadiusMeters;      // Radius of winch drum (m)
    public float MaxCableLengthMeters;  // Total spool capacity (m)
    public float CounterweightMassKg;   // Passive counterweight mass (kg)
    public CableMaterialKind CableMaterial;
    public byte CrossSectionDiameterMm; // e.g. 16mm, 24mm
    public ushort GearRatio;            // Motor gear reduction ratio
}

/// <summary>
/// Unmanaged runtime state of the active minecart cable hoist.
/// Pack = 4, exactly 48 bytes.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct CableHoistRuntimeState
{
    public int HoistId;
    public ulong AttachedCartId;
    public float ActiveCableLengthMeters; // Current uncoiled length
    public float CurrentSpeedMps;         // Vertical / track velocity (+ = lowering, - = raising)
    public float CableTensionNewtons;     // Current tensile load on cable
    public float CableElasticStretchMeters; // Dynamic delta L
    public float MotorDriveTorqueNm;      // Applied torque from steam/gear shaft
    public float MechanicalBrakeTorqueNm; // Applied friction braking torque
    public HoistBrakeState BrakeState;
    public byte IsCableSnapped;           // 1 = snapped, 0 = intact
    public byte SafetyDogsArmed;          // 1 = overspeed emergency dogs active
    public byte IsSlackDetected;          // 1 = tension zero, cable loose
    public float PeakTensionNewtons;      // Maximum tension recorded this cycle
}

/// <summary>
/// Telemetry output evaluated every 60Hz discrete tick.
/// Pack = 4, exactly 24 bytes.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct CableHoistTickTelemetry
{
    public float InstantaneousTensionN;
    public float TensionToYieldRatio; // 0.0 -> 1.0 (>= 1.0 triggers snap)
    public float ElasticElongationMm;
    public float EffectiveCartAccelerationMps2;
    public byte CableSnapped;
    public byte SafetyDogsTriggered;
    public ushort Reserved;
}
