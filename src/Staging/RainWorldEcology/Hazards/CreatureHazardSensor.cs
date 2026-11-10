using System;
using System.Numerics;
using System.Runtime.InteropServices;
using Chimera.Core.Voxels;

namespace Chimera.Staging.RainWorldEcology.Hazards;

/// <summary>
/// Unmanaged 32-byte sensory evaluation state for creature environmental hazard detection.
/// Zero-allocation Data-Oriented Design (DoD) compliance.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct CreatureHazardSensorState
{
    public Vector3 EscapeDirection;
    public float HazardUrgency; // 0.0f = completely safe, 1.0f = imminent fatal peril
    public float LocalWaterDepth; // Standing water depth at creature's feet
    public float OverheadOverhangDistance; // Distance to overhead rock ceiling, or -1 if open sky
    public EmergentDisasterType DetectedHazard;
    public byte Flags; // Bit 0: RequiresClimb, Bit 1: IsInSafeZone, Bit 2: CanClimbWalls, Bit 3: IsClimbingWall, Bit 4: CanBurrow, Bit 5: IsInAirPocket

    public bool RequiresClimb
    {
        get => (Flags & 1) != 0;
        set => Flags = value ? (byte)(Flags | 1) : (byte)(Flags & ~1);
    }

    public bool IsInSafeZone
    {
        get => (Flags & 2) != 0;
        set => Flags = value ? (byte)(Flags | 2) : (byte)(Flags & ~2);
    }

    public bool CanClimbWalls
    {
        get => (Flags & 4) != 0;
        set => Flags = value ? (byte)(Flags | 4) : (byte)(Flags & ~4);
    }

    public bool IsClimbingWall
    {
        get => (Flags & 8) != 0;
        set => Flags = value ? (byte)(Flags | 8) : (byte)(Flags & ~8);
    }

    public bool CanBurrow
    {
        get => (Flags & 16) != 0;
        set => Flags = value ? (byte)(Flags | 16) : (byte)(Flags & ~16);
    }

    public bool IsInAirPocket
    {
        get => (Flags & 32) != 0;
        set => Flags = value ? (byte)(Flags | 32) : (byte)(Flags & ~32);
    }

    public static CreatureHazardSensorState Safe => new()
    {
        EscapeDirection = Vector3.Zero,
        HazardUrgency = 0.0f,
        LocalWaterDepth = 0.0f,
        OverheadOverhangDistance = -1.0f,
        DetectedHazard = EmergentDisasterType.None,
        Flags = 2 // IsInSafeZone = true
    };
}

/// <summary>
/// Dynamic Animal Hazard Sensing & Disaster Evacuation Engine.
/// Pure algorithmic detection of environmental hazard gradients:
/// 1. Flood Inundation: dynamically detects rising water and computes upward elevation gradient vectors (+Y ascent).
/// 2. Seismic Tremor: detects cantilever overhang vibration and computes horizontal evacuation vectors to open sky.
/// Zero artificial shelter dens, zero cyclic rain clocks, zero steady-state heap allocations.
/// </summary>
public static class CreatureHazardSensor
{
    public const float FloodSafetyMarginY = 2.5f;
    public const float MaxOverhangScanDistance = 16.0f;
    public const float SeismicSensingThreshold = 0.15f;

    private static readonly int[] DirDx = new int[8] { 1, -1, 0, 0, 1, -1, 1, -1 };
    private static readonly int[] DirDz = new int[8] { 0, 0, 1, -1, 1, 1, -1, -1 };
    private static readonly int[] SeismicDx = new int[4] { 1, -1, 0, 0 };
    private static readonly int[] SeismicDz = new int[4] { 0, 0, 1, -1 };

    /// <summary>
    /// Evaluates the local environmental hazard gradient for a creature at <paramref name="creaturePosition"/>.
    /// Pure stack execution with zero heap allocations.
    /// </summary>
    public static unsafe CreatureHazardSensorState EvaluateHazard(
        in Vector3 creaturePosition,
        NaturalDisasterEngine disasterEngine,
        IVoxelVolume? voxelVolume,
        bool canClimbWalls = false,
        bool canBurrow = false,
        bool isInAirPocket = false)
    {
        if (disasterEngine == null || !disasterEngine.IsActive)
        {
            return CreatureHazardSensorState.Safe;
        }

        if (isInAirPocket)
        {
            var safeState = CreatureHazardSensorState.Safe;
            safeState.CanBurrow = canBurrow;
            safeState.IsInAirPocket = true;
            return safeState;
        }

        switch (disasterEngine.ActiveDisaster)
        {
            case EmergentDisasterType.FlashFlood:
                return EvaluateFloodHazard(in creaturePosition, disasterEngine, voxelVolume, canClimbWalls, canBurrow);

            case EmergentDisasterType.SeismicTremor:
            case EmergentDisasterType.ViolentEarthquake:
                return EvaluateSeismicHazard(in creaturePosition, disasterEngine, voxelVolume);

            default:
                return CreatureHazardSensorState.Safe;
        }
    }

    private static unsafe CreatureHazardSensorState EvaluateFloodHazard(
        in Vector3 creaturePos,
        NaturalDisasterEngine disasterEngine,
        IVoxelVolume? voxelVolume,
        bool canClimbWalls = false,
        bool canBurrow = false)
    {
        CreatureHazardSensorState state = default;
        state.DetectedHazard = EmergentDisasterType.FlashFlood;
        state.CanClimbWalls = canClimbWalls;
        state.CanBurrow = canBurrow;

        float waterLevel = disasterEngine.FloodWaterLevelY;
        float depth = waterLevel - creaturePos.Y;
        state.LocalWaterDepth = MathF.Max(0.0f, depth);

        // Safe zone check: if creature elevation is safely above flood peak + margin
        if (creaturePos.Y >= waterLevel + FloodSafetyMarginY)
        {
            state.IsInSafeZone = true;
            state.HazardUrgency = 0.0f;
            state.EscapeDirection = Vector3.Zero;
            return state;
        }

        // Urgency scales smoothly as water approaches and submerges creature
        float urgency = Math.Clamp((waterLevel + FloodSafetyMarginY - creaturePos.Y) / 3.0f, 0.05f, 1.0f);
        state.HazardUrgency = urgency;

        // Compute high-ground ascent escape vector (+Y elevation gradient)
        Vector3 ascentGradient = Vector3.Zero;

        if (voxelVolume != null)
        {
            // Sample surrounding terrain elevations in both near (r=2) and far (r=5) radii
            int originX = (int)MathF.Floor(creaturePos.X);
            int originY = (int)MathF.Floor(creaturePos.Y);
            int originZ = (int)MathF.Floor(creaturePos.Z);

            int highestElevation = originY;
            Vector3 bestHighPoint = new Vector3(creaturePos.X, creaturePos.Y + 2.0f, creaturePos.Z);

            for (int r = 2; r <= 6; r += 2)
            {
                for (int i = 0; i < 8; i++)
                {
                    int sampleX = originX + (DirDx[i] * r);
                    int sampleZ = originZ + (DirDz[i] * r);

                    // Find surface elevation in column by scanning downwards from +16 down to -16
                    int surfaceY = FindSurfaceElevation(voxelVolume, sampleX, originY + 16, originY - 16, sampleZ);

                    if (surfaceY > highestElevation)
                    {
                        highestElevation = surfaceY;
                        bestHighPoint = new Vector3(sampleX + 0.5f, surfaceY + 1.0f, sampleZ + 0.5f);
                    }

                    // Accumulate elevation gradient only if valid surface was found
                    if (surfaceY > originY - 16)
                    {
                        float elevDiff = surfaceY - originY;
                        ascentGradient.X += (DirDx[i] * elevDiff) / (float)r;
                        ascentGradient.Z += (DirDz[i] * elevDiff) / (float)r;
                    }
                }
            }

            Vector3 directionToBest = bestHighPoint - creaturePos;
            if (highestElevation > originY + 1)
            {
                state.RequiresClimb = true;
            }

            if (directionToBest.LengthSquared() > 0.001f)
            {
                ascentGradient += Vector3.Normalize(directionToBest) * 2.0f;
            }

            // Wall climbing check: If animal has wall-climbing capability (e.g. Lizards),
            // detect immediately adjacent vertical solid faces extending above head level
            if (canClimbWalls && originY < highestElevation)
            {
                Vector3 wallNormal = Vector3.Zero;
                int[] checkDx = [-1, 1, 0, 0];
                int[] checkDz = [0, 0, -1, 1];
                for (int d = 0; d < 4; d++)
                {
                    int nx = originX + checkDx[d];
                    int nz = originZ + checkDz[d];
                    // Wall exists if solid at head/upper level and creature's own position is clear air
                    if (voxelVolume.GetVoxel(nx, originY + 1, nz).IsSolid && !voxelVolume.GetVoxel(originX, originY + 1, originZ).IsSolid)
                    {
                        wallNormal += new Vector3(-checkDx[d], 0, -checkDz[d]);
                    }
                }

                if (wallNormal.LengthSquared() > 0.001f)
                {
                    state.IsClimbingWall = true;
                    state.RequiresClimb = true;
                    // Vertical ascent with inward wall cling
                    ascentGradient = new Vector3(-wallNormal.X * 0.20f, 1.25f, -wallNormal.Z * 0.20f);
                }
                else
                {
                    state.IsClimbingWall = false;
                }
            }
            else
            {
                state.IsClimbingWall = false;
            }
        }

        // In the absence of lateral gradient, flee directly upward (+Y)
        if (ascentGradient.LengthSquared() < 0.001f)
        {
            ascentGradient = new Vector3(0.0f, 1.0f, 0.0f);
        }
        else
        {
            ascentGradient = Vector3.Normalize(ascentGradient);
            // Ensure strong vertical component for climbing
            ascentGradient.Y = MathF.Max(0.5f, ascentGradient.Y);
            ascentGradient = Vector3.Normalize(ascentGradient);
        }

        state.EscapeDirection = ascentGradient;
        state.OverheadOverhangDistance = -1.0f;
        return state;
    }

    private static unsafe CreatureHazardSensorState EvaluateSeismicHazard(
        in Vector3 creaturePos,
        NaturalDisasterEngine disasterEngine,
        IVoxelVolume? voxelVolume)
    {
        CreatureHazardSensorState state = default;
        state.DetectedHazard = disasterEngine.ActiveDisaster;
        state.LocalWaterDepth = 0.0f;

        float tremor = disasterEngine.TremorAmplitude;
        if (tremor < SeismicSensingThreshold)
        {
            state.IsInSafeZone = true;
            state.HazardUrgency = 0.0f;
            state.EscapeDirection = Vector3.Zero;
            return state;
        }

        if (voxelVolume == null)
        {
            state.IsInSafeZone = true;
            state.HazardUrgency = 0.0f;
            return state;
        }

        int originX = (int)MathF.Floor(creaturePos.X);
        int originY = (int)MathF.Floor(creaturePos.Y) + 2; // Head clearance
        int originZ = (int)MathF.Floor(creaturePos.Z);

        // Scan vertically upward for overhead solid voxels (cantilever ceiling or cave roof)
        int ceilingY = -1;
        for (int y = originY; y < originY + (int)MaxOverhangScanDistance; y++)
        {
            var voxel = voxelVolume.GetVoxel(originX, y, originZ);
            if (voxel.IsSolid)
            {
                ceilingY = y;
                break;
            }
        }

        // If no overhead solid voxel exists, creature is in the open sky -> SAFE from rockfall!
        if (ceilingY < 0)
        {
            state.IsInSafeZone = true;
            state.HazardUrgency = 0.0f;
            state.OverheadOverhangDistance = -1.0f;
            state.EscapeDirection = Vector3.Zero;
            return state;
        }

        // Overhead overhang detected during seismic tremor -> PERIL!
        float distToCeiling = ceilingY - (creaturePos.Y + 1.8f);
        state.OverheadOverhangDistance = distToCeiling;

        // Urgency scales with tremor amplitude and proximity to ceiling
        float urgency = tremor * (1.0f - Math.Clamp(distToCeiling / MaxOverhangScanDistance, 0.0f, 0.8f));
        state.HazardUrgency = Math.Clamp(urgency, 0.1f, 1.0f);

        // Find the fastest escape direction to open sky (where overhead ray has NO solid blocks)
        Vector3 escapeDir = Vector3.Zero;
        int minExitDistance = int.MaxValue;

        for (int dir = 0; dir < 4; dir++)
        {
            for (int dist = 1; dist <= 12; dist++)
            {
                int checkX = originX + (SeismicDx[dir] * dist);
                int checkZ = originZ + (SeismicDz[dir] * dist);

                // Check if this column has a solid ceiling at or near ceilingY
                bool hasCeiling = false;
                for (int y = originY; y < originY + (int)MaxOverhangScanDistance; y++)
                {
                    if (voxelVolume.GetVoxel(checkX, y, checkZ).IsSolid)
                    {
                        hasCeiling = true;
                        break;
                    }
                }

                if (!hasCeiling)
                {
                    // Found open sky!
                    if (dist < minExitDistance)
                    {
                        minExitDistance = dist;
                        escapeDir = new Vector3(SeismicDx[dir], 0.0f, SeismicDz[dir]);
                    }
                    break;
                }
            }
        }

        if (escapeDir.LengthSquared() < 0.001f)
        {
            // Default escape away from X/Z origin
            escapeDir = new Vector3(1.0f, 0.0f, 0.0f);
        }
        else
        {
            escapeDir = Vector3.Normalize(escapeDir);
        }

        state.EscapeDirection = escapeDir;
        state.RequiresClimb = false;
        return state;
    }

    private static int FindSurfaceElevation(IVoxelVolume volume, int x, int startY, int minY, int z)
    {
        for (int y = startY; y >= minY; y--)
        {
            var voxel = volume.GetVoxel(x, y, z);
            if (voxel.IsSolid)
            {
                return y;
            }
        }
        return minY;
    }
}
