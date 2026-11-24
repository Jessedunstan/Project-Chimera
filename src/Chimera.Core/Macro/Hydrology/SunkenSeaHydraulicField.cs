using System;
using System.Numerics;
using System.Runtime.InteropServices;
using Chimera.Core.Voxels;

namespace Chimera.Core.Macro.Hydrology;

/// <summary>
/// Operational state of subterranean hydraulic flow in Cavern Layer 2 (Sunken Sea).
/// Strictly adheres to Law I (Pure C#, zero Godot references, 0-byte steady-state GC alloc, discrete 60Hz tick determinism)
/// and Law IV (Voxel Primacy in real fluid simulation).
/// </summary>
public enum HydraulicFlowRegime : byte
{
    LaminarDrift = 0,
    CyclonicSwirl = 1,
    ThermalUpwelling = 2,
    AquiferChasmDrain = 3,
    TorpidStagnant = 4
}

/// <summary>
/// Unmanaged concrete hydraulic flow field and buoyant sediment transport engine for Cavern Layer 2 (Sunken Sea).
/// Blittable struct with 0-byte steady-state GC allocations across continuous 60Hz tick loops.
/// 
/// Physical Capabilities:
/// 1. 3D Hydrodynamic Current Vectors: Derives fluid velocity (ux, uy, uz) from aquifer inflow fissures and thermal geysers.
/// 2. Suspended Silt Deposition: Simulates carrying capacity vs flow velocity, depositing SoilSilt (MaterialId.SoilSilt) onto lake floors.
/// 3. Hydrodynamic Drag Coupling: Exposes fluid drag tensors for swimming avatars and aquatic predators (Giant Axolotl/Olm).
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct SunkenSeaHydraulicField
{
    public const float WaterDensityKgM3 = 1000.0f;
    public const float SiltSettlingVelocityMs = 0.12f;
    public const float SiltErosionVelocityMs = 0.75f;
    public const float BaseCurrentSpeedMs = 0.42f;

    // 1. Spatial Bounds (Cavern Layer 2: Y = 30 to 65)
    public int CenterX;
    public int CenterZ;
    public int LakeFloorY;
    public int LakeSurfaceY;
    public float LakeRadiusMeters;

    // 2. Drainage Fissure & Thermal Vent Anchors
    public int DrainChasmX;
    public int DrainChasmZ;
    public int ThermalVentX;
    public int ThermalVentZ;

    // 3. Sedimentation & Hydrological Dynamics
    public float TotalSuspendedSiltKg;
    public float AccumulatedFloorSiltKg;
    public float InflowRateM3s;
    public float ThermalUpwellingIntensity;
    public HydraulicFlowRegime ActiveRegime;

    public static SunkenSeaHydraulicField CreateDefault(int centerX = -250, int centerZ = 480, int lakeFloorY = 32, int lakeSurfaceY = 58, float radius = 75.0f)
    {
        return new SunkenSeaHydraulicField
        {
            CenterX = centerX,
            CenterZ = centerZ,
            LakeFloorY = lakeFloorY,
            LakeSurfaceY = lakeSurfaceY,
            LakeRadiusMeters = radius,
            DrainChasmX = centerX + 35,
            DrainChasmZ = centerZ + 25,
            ThermalVentX = centerX - 20,
            ThermalVentZ = centerZ - 15,
            TotalSuspendedSiltKg = 450.0f,
            AccumulatedFloorSiltKg = 1200.0f,
            InflowRateM3s = 8.5f,
            ThermalUpwellingIntensity = 0.85f,
            ActiveRegime = HydraulicFlowRegime.CyclonicSwirl
        };
    }

    /// <summary>
    /// Evaluates the 3D fluid velocity vector (m/s) at any given world position in Cavern Layer 2.
    /// Strictly 0-byte steady-state GC allocations.
    /// </summary>
    public readonly Vector3 SampleCurrentVelocity(Vector3 worldPos)
    {
        // Out of vertical water bounds -> zero current
        if (worldPos.Y < LakeFloorY || worldPos.Y > LakeSurfaceY)
        {
            return Vector3.Zero;
        }

        float dx = worldPos.X - CenterX;
        float dz = worldPos.Z - CenterZ;
        float distSq = dx * dx + dz * dz;
        float radiusSq = LakeRadiusMeters * LakeRadiusMeters;

        if (distSq > radiusSq || distSq < 0.001f)
        {
            return Vector3.Zero;
        }

        float dist = MathF.Sqrt(distSq);
        float radialFactor = MathF.Sin((dist / LakeRadiusMeters) * MathF.PI);

        // 1. Cyclonic Counter-Clockwise Swirl: ux = -dz / dist, uz = dx / dist
        float swirlVx = (-dz / dist) * BaseCurrentSpeedMs * (0.6f + 0.4f * radialFactor);
        float swirlVz = (dx / dist) * BaseCurrentSpeedMs * (0.6f + 0.4f * radialFactor);

        // 2. Chasm Drainage Attraction
        float toDrainX = DrainChasmX - worldPos.X;
        float toDrainZ = DrainChasmZ - worldPos.Z;
        float drainDistSq = toDrainX * toDrainX + toDrainZ * toDrainZ;
        float drainVx = 0.0f, drainVz = 0.0f;
        if (drainDistSq > 0.1f && drainDistSq < 1600.0f)
        {
            float drainDist = MathF.Sqrt(drainDistSq);
            float drainPull = (1.0f - (drainDist / 40.0f)) * 0.35f;
            drainVx = (toDrainX / drainDist) * drainPull;
            drainVz = (toDrainZ / drainDist) * drainPull;
        }

        // 3. Thermal Vent Vertical Upwelling (plume rising toward surface)
        float toVentX = ThermalVentX - worldPos.X;
        float toVentZ = ThermalVentZ - worldPos.Z;
        float ventDistSq = toVentX * toVentX + toVentZ * toVentZ;
        float upwellingVy = 0.0f;
        if (ventDistSq < 144.0f) // 12m plume radius
        {
            float ventDist = MathF.Sqrt(ventDistSq);
            upwellingVy = (1.0f - (ventDist / 12.0f)) * ThermalUpwellingIntensity * 0.65f;
        }
        else
        {
            // Gentle laminar settling in quiescent zones
            upwellingVy = -0.02f;
        }

        return new Vector3(swirlVx + drainVx, upwellingVy, swirlVz + drainVz);
    }

    /// <summary>
    /// Computes hydrodynamic drag force on a submerged actor/body.
    /// F_d = 0.5 * rho * v_rel^2 * Cd * Area in direction of relative fluid flow.
    /// </summary>
    public readonly Vector3 ComputeHydrodynamicDrag(Vector3 bodyPos, Vector3 bodyVelocity, float dragCoefficient = 0.45f, float crossSectionalAreaM2 = 0.60f)
    {
        Vector3 currentVel = SampleCurrentVelocity(bodyPos);
        Vector3 relVel = currentVel - bodyVelocity; // Fluid velocity relative to body
        float relSpeed = relVel.Length();

        if (relSpeed < 0.001f)
        {
            return Vector3.Zero;
        }

        float dragMagnitude = 0.5f * WaterDensityKgM3 * relSpeed * relSpeed * dragCoefficient * crossSectionalAreaM2;
        return (relVel / relSpeed) * dragMagnitude;
    }

    /// <summary>
    /// Steps the sediment transport and silt deposition state over elapsed discrete delta seconds.
    /// Deposited silt transforms submerged cavern floor stone into SoilSilt.
    /// </summary>
    public void StepSimulation(float deltaSeconds, out float siltDepositedKg, out float siltErodedKg)
    {
        siltDepositedKg = 0.0f;
        siltErodedKg = 0.0f;

        // Inflow brings upstream glacial silt
        float siltInflowKg = InflowRateM3s * 0.045f * deltaSeconds;
        TotalSuspendedSiltKg += siltInflowKg;

        // Cyclonic baseline current determines equilibrium capacity
        float currentSpeed = BaseCurrentSpeedMs;

        if (currentSpeed < SiltSettlingVelocityMs * 2.5f)
        {
            // Low flow rate: Silt precipitates and settles onto the lake floor
            float depositRate = 0.08f * deltaSeconds;
            float toDeposit = TotalSuspendedSiltKg * depositRate;
            TotalSuspendedSiltKg -= toDeposit;
            AccumulatedFloorSiltKg += toDeposit;
            siltDepositedKg = toDeposit;
            ActiveRegime = HydraulicFlowRegime.LaminarDrift;
        }
        else if (currentSpeed > SiltErosionVelocityMs)
        {
            // High scour flow rate: Erodes lake floor silt back into suspension
            float erodeRate = 0.05f * deltaSeconds;
            float toErode = MathF.Min(AccumulatedFloorSiltKg, 15.0f * erodeRate);
            AccumulatedFloorSiltKg -= toErode;
            TotalSuspendedSiltKg += toErode;
            siltErodedKg = toErode;
            ActiveRegime = HydraulicFlowRegime.AquiferChasmDrain;
        }
        else
        {
            // Balanced cyclonic swirl with steady-state silt suspension
            float steadyDeposit = 0.02f * TotalSuspendedSiltKg * deltaSeconds;
            TotalSuspendedSiltKg -= steadyDeposit;
            AccumulatedFloorSiltKg += steadyDeposit;
            siltDepositedKg = steadyDeposit;
            ActiveRegime = HydraulicFlowRegime.CyclonicSwirl;
        }
    }
}
