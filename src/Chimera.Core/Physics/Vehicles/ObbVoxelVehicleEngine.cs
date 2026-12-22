using System;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Chimera.Core.Common;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Physics.Hydrology;

namespace Chimera.Core.Physics.Vehicles;

public enum ObbVoxelVehicleKind : byte
{
    Ship = 0,
    Submarine = 1,
    SkyAirship = 2,
}

[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct ObbVehicleState
{
    public uint VehicleId;
    public ObbVoxelVehicleKind Kind;
    public Vector3 Center;
    public Quaternion Orientation;
    public Vector3 Velocity;
    public Vector3 HalfExtents;
    public float TotalMassKg;
    public float SkyStoneBallastKg;
    public float BallastFlood01;
    public float BreachFlood01;
    public float SailTrim01;
    public float CurrentPressureMPa;
    public float MaxCrushPressureMPa;
    public int IntactVoxelCount;
    public int InitialVoxelCount;
    public byte IsSinking;
    public byte IsCrushed;
}

/// <summary>
/// Isolated local OBB voxel grid for destructible vehicles (Teardown pattern, Pillar 7C.R0).
/// Never re-voxelized into the global 1m VoxelWorld grid.
/// </summary>
public sealed class ObbVehicleHullGrid
{
    public readonly int SizeX;
    public readonly int SizeY;
    public readonly int SizeZ;
    public readonly MaterialId[] Cells;

    public ObbVehicleHullGrid(int sizeX, int sizeY, int sizeZ, MaterialId hullMaterial = MaterialId.WoodOak)
    {
        SizeX = Math.Clamp(sizeX, 2, 16);
        SizeY = Math.Clamp(sizeY, 2, 12);
        SizeZ = Math.Clamp(sizeZ, 2, 24);
        Cells = new MaterialId[SizeX * SizeY * SizeZ];

        // Build hollow hull shell (keel + sides + deck)
        for (int z = 0; z < SizeZ; z++)
        {
            for (int y = 0; y < SizeY; y++)
            {
                for (int x = 0; x < SizeX; x++)
                {
                    bool shell = y == 0 || x == 0 || x == SizeX - 1 || z == 0 || z == SizeZ - 1;
                    if (shell)
                    {
                        Cells[Index(x, y, z)] = hullMaterial;
                    }
                }
            }
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public int Index(int x, int y, int z) => (y * SizeZ + z) * SizeX + x;

    public int CountIntactVoxels()
    {
        int count = 0;
        for (int i = 0; i < Cells.Length; i++)
        {
            if (Cells[i] != MaterialId.None) count++;
        }
        return count;
    }

    public bool DestroyHullVoxel(int x, int y, int z)
    {
        if ((uint)x >= (uint)SizeX || (uint)y >= (uint)SizeY || (uint)z >= (uint)SizeZ) return false;
        int idx = Index(x, y, z);
        if (Cells[idx] == MaterialId.None) return false;
        Cells[idx] = MaterialId.None;
        return true;
    }

    public int CountWaterlineBreaches(int waterlineLocalY = 1)
    {
        int y = Math.Clamp(waterlineLocalY, 0, SizeY - 1);
        int breaches = 0;
        for (int z = 0; z < SizeZ; z++)
        {
            if (Cells[Index(0, y, z)] == MaterialId.None) breaches++;
            if (Cells[Index(SizeX - 1, y, z)] == MaterialId.None) breaches++;
        }
        return breaches;
    }
}

/// <summary>
/// Pure C# Isolated OBB Voxel Vehicle Engine (Pillar 7C.R0-R2 / CD-7..CD-9):
/// - Fixed 16-point buoyancy probing against <see cref="SpectralOceanField"/>.
/// - Waterline hull-breach flooding &amp; submarine ballast/crush pressure.
/// - Sky Airship altitude-locked Magnetic Sky-Stone lift + wind-sail thrust.
/// Zero Godot references; zero steady-state GC allocations.
/// </summary>
public static class ObbVoxelVehicleEngine
{
    public const int FixedBuoyancyProbeCount = 16;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Vector3 LocalToWorld(in ObbVehicleState vehicle, Vector3 localPoint) =>
        vehicle.Center + Vector3.Transform(localPoint, vehicle.Orientation);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Vector3 WorldToLocal(in ObbVehicleState vehicle, Vector3 worldPoint) =>
        Vector3.Transform(worldPoint - vehicle.Center, Quaternion.Conjugate(vehicle.Orientation));

    public static void ApplyHullBreach(ref ObbVehicleState vehicle, ObbVehicleHullGrid hull, int lx, int ly, int lz)
    {
        if (hull.DestroyHullVoxel(lx, ly, lz))
        {
            vehicle.IntactVoxelCount = Math.Max(0, vehicle.IntactVoxelCount - 1);
            int breaches = hull.CountWaterlineBreaches();
            vehicle.BreachFlood01 = Math.Clamp(breaches * 0.14f, 0.0f, 1.0f);
        }
    }

    public static void StepObbVehicleTick(
        ref ObbVehicleState vehicle,
        SpectralOceanField? oceanField,
        float seaLevelY,
        Vector3 windVelocity,
        ulong microTickIndex,
        float dt)
    {
        float safeDt = Math.Clamp(dt, 1e-4f, 0.05f);
        float mass = MathF.Max(100.0f, vehicle.TotalMassKg);

        Vector3 netForce = new(0.0f, -mass * MalachorMagneticBuoyancyEngine.GravityMs2, 0.0f);

        if (vehicle.Kind == ObbVoxelVehicleKind.SkyAirship)
        {
            // CD-9: Altitude-Locked Magnetic Sky-Stone buoyancy + wind sail propulsion
            float dryMass = MathF.Max(1.0f, mass - vehicle.SkyStoneBallastKg);
            var mag = MalachorMagneticBuoyancyEngine.EvaluateCarriedBuoyancy(
                dryMass,
                vehicle.SkyStoneBallastKg,
                vehicle.Center.Y);
            netForce.Y += mag.UpwardMagneticLiftNewtons;

            Vector3 forward = Vector3.Transform(Vector3.UnitZ, vehicle.Orientation);
            float windAlignment = MathF.Max(0.15f, Vector3.Dot(Vector3.Normalize(windVelocity + new Vector3(0.001f, 0f, 0f)), forward));
            netForce += forward * (windVelocity.Length() * Math.Clamp(vehicle.SailTrim01, 0.0f, 1.0f) * windAlignment * 320.0f);
        }
        else
        {
            // CD-7 / CD-8: Fixed 16-point OBB buoyancy sampling + ballast & hull-breach flooding
            float submergedRatioSum = 0.0f;
            float hx = vehicle.HalfExtents.X;
            float hz = vehicle.HalfExtents.Z;

            for (int iz = 0; iz < 4; iz++)
            {
                float lz = -hz + (2.0f * hz * (iz / 3.0f));
                for (int ix = 0; ix < 4; ix++)
                {
                    float lx = -hx + (2.0f * hx * (ix / 3.0f));
                    Vector3 wp = LocalToWorld(in vehicle, new Vector3(lx, -vehicle.HalfExtents.Y, lz));
                    float waveY = oceanField != null
                        ? seaLevelY + oceanField.SampleSurface(wp.X, wp.Z, microTickIndex, 80.0f, false).Displacement.Y
                        : seaLevelY;
                    float depth = Math.Clamp((waveY - wp.Y) / MathF.Max(0.5f, vehicle.HalfExtents.Y * 2.0f), 0.0f, 1.0f);
                    submergedRatioSum += depth;
                }
            }

            float avgSubmerged = submergedRatioSum / FixedBuoyancyProbeCount;
            float floodPenalty = vehicle.Kind == ObbVoxelVehicleKind.Submarine
                ? Math.Clamp(vehicle.BallastFlood01 * 0.55f + vehicle.BreachFlood01 * 0.45f, 0.0f, 1.0f)
                : Math.Clamp(vehicle.BreachFlood01 * 0.85f, 0.0f, 1.0f);

            float buoyancyMultiplier = 1.65f * (1.0f - floodPenalty);
            netForce.Y += mass * MalachorMagneticBuoyancyEngine.GravityMs2 * avgSubmerged * buoyancyMultiplier;

            // Hydrostatic crush pressure P = P0 + rho * g * h
            float depthBelowSea = MathF.Max(0.0f, seaLevelY - vehicle.Center.Y);
            vehicle.CurrentPressureMPa = FluidSubmersionState.AtmosphericSeaLevelPressureMPa + (1025.0f * 9.81f * depthBelowSea * 1e-6f);
            if (vehicle.MaxCrushPressureMPa > 0.0f && vehicle.CurrentPressureMPa > vehicle.MaxCrushPressureMPa)
            {
                vehicle.IsCrushed = 1;
                vehicle.BreachFlood01 = 1.0f;
            }

            vehicle.IsSinking = (byte)(floodPenalty >= 0.72f || vehicle.IsCrushed != 0 ? 1 : 0);
        }

        vehicle.Velocity += (netForce / mass) * safeDt;
        vehicle.Velocity *= new Vector3(0.985f, 0.94f, 0.985f);
        vehicle.Center += vehicle.Velocity * safeDt;
    }
}
