using System;
using System.Numerics;
using System.Runtime.InteropServices;
using Chimera.Core.Micro.Anatomy;
using Chimera.Core.Voxels;

namespace Chimera.Core.Micro.Fantasy;

/// <summary>
/// Types of ballistic throwable alchemical flasks that shatter on voxel impact.
/// </summary>
public enum AlchemicalFlaskKind : byte
{
    None = 0,
    FirefoamFlask = 1,       // Extinguishes fire/heat and coats floor in protective foam
    CinderFlask = 2,         // Ignites thermal flash (+650 C) and illuminates cavern
    BerserkerMistFlask = 3,  // Releases aerosolized Berserker Draught (+35% move speed, 90% pain reduction)
    CryoFrostFlask = 4       // Freezes water cells into solid ice and chills magma crust
}

/// <summary>
/// Unmanaged 3D projectile state for a thrown alchemical flask.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct AlchemicalFlaskProjectile
{
    public AlchemicalFlaskKind Kind;
    public bool IsInFlight;
    public bool HasDetonated;
    public Vector3 Position;
    public Vector3 Velocity;
    public Vector3 ImpactPoint;
    public float BlastRadiusMeters;
    public float PeakThermalDeltaCelsius;
}

/// <summary>
/// Unmanaged state of a Dwarf Fortress / RimWorld Surgical Operating Table procedure.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct SurgicalOperationState
{
    public ulong PatientEntityId;
    public ulong SurgeonEntityId;
    public RunicAugmentationKind PlannedGraft;
    public FantasySubstanceKind AnestheticSubstance;
    public float Progress01;
    public bool IsComplete;
    public float ResultingPartEfficiency;
    public float PatientPlasmaConcentrationMgL;
}

/// <summary>
/// Pure C# Engine for Surgical Operating Theatre Prosthetic Grafting and
/// Ballistic Throwable Alchemical Flasks. Zero steady-state heap allocations.
/// </summary>
public sealed class AlchemicalFlaskAndSurgeryEngine
{
    public const float Gravity = 9.81f;
    public const float FixedDeltaTime = 1.0f / 60.0f;

    public SurgicalOperationState ActiveSurgery;
    public AlchemicalFlaskProjectile ActiveFlask;
    public int TotalSuccessfulSurgeries { get; private set; }
    public int TotalFlaskDetonations { get; private set; }

    /// <summary>
    /// Begins a surgical prosthetic grafting procedure on the Stone Operating Table.
    /// </summary>
    public void BeginSurgicalGraft(
        ulong patientId,
        ulong surgeonId,
        RunicAugmentationKind graftKind,
        FantasySubstanceKind anesthetic = FantasySubstanceKind.Dreamweed)
    {
        ActiveSurgery = new SurgicalOperationState
        {
            PatientEntityId = patientId,
            SurgeonEntityId = surgeonId,
            PlannedGraft = graftKind,
            AnestheticSubstance = anesthetic,
            Progress01 = 0.0f,
            IsComplete = false,
            ResultingPartEfficiency = 1.0f,
            PatientPlasmaConcentrationMgL = 0.85f
        };
    }

    /// <summary>
    /// Steps the surgical operation at 60Hz given the surgeon's manipulation capacity.
    /// </summary>
    public bool StepSurgery(float surgeonSkillMultiplier = 1.2f, float dt = FixedDeltaTime)
    {
        if (ActiveSurgery.PlannedGraft == RunicAugmentationKind.None || ActiveSurgery.IsComplete)
            return ActiveSurgery.IsComplete;

        ActiveSurgery.Progress01 = MathF.Min(1.0f, ActiveSurgery.Progress01 + 0.35f * MathF.Max(0.2f, surgeonSkillMultiplier) * dt);

        if (ActiveSurgery.Progress01 >= 1.0f)
        {
            var graftDef = RunicAugmentationRegistry.GetDef(ActiveSurgery.PlannedGraft);
            ActiveSurgery.ResultingPartEfficiency = graftDef.EfficiencyMultiplier;
            ActiveSurgery.IsComplete = true;
            TotalSuccessfulSurgeries++;
            return true;
        }

        return false;
    }

    /// <summary>
    /// Launches a ballistic alchemical flask from the thrower's hand along an aim vector.
    /// </summary>
    public void ThrowFlask(
        AlchemicalFlaskKind kind,
        Vector3 startPosition,
        Vector3 launchVelocity,
        float blastRadius = 3.5f)
    {
        float thermalDelta = kind switch
        {
            AlchemicalFlaskKind.FirefoamFlask => -450.0f,
            AlchemicalFlaskKind.CinderFlask => +680.0f,
            AlchemicalFlaskKind.CryoFrostFlask => -800.0f,
            _ => +45.0f
        };

        ActiveFlask = new AlchemicalFlaskProjectile
        {
            Kind = kind,
            IsInFlight = true,
            HasDetonated = false,
            Position = startPosition,
            Velocity = launchVelocity,
            ImpactPoint = startPosition,
            BlastRadiusMeters = blastRadius,
            PeakThermalDeltaCelsius = thermalDelta
        };
    }

    /// <summary>
    /// Steps the ballistic trajectory of an in-flight alchemical flask at 60Hz and detects voxel/floor impact.
    /// </summary>
    public bool StepFlaskBallistics(IVoxelVolume? voxelWorld = null, float floorElevationY = 0.0f, float dt = FixedDeltaTime)
    {
        if (!ActiveFlask.IsInFlight || ActiveFlask.HasDetonated)
            return ActiveFlask.HasDetonated;

        ActiveFlask.Velocity.Y -= Gravity * dt;
        Vector3 nextPos = ActiveFlask.Position + ActiveFlask.Velocity * dt;

        bool hitVoxel = false;
        if (voxelWorld != null)
        {
            int vx = (int)MathF.Floor(nextPos.X);
            int vy = (int)MathF.Floor(nextPos.Y);
            int vz = (int)MathF.Floor(nextPos.Z);
            if (voxelWorld.GetVoxel(vx, vy, vz).IsSolid)
            {
                hitVoxel = true;
            }
        }

        if (hitVoxel || nextPos.Y <= floorElevationY)
        {
            ActiveFlask.Position = new Vector3(nextPos.X, MathF.Max(floorElevationY, nextPos.Y), nextPos.Z);
            ActiveFlask.ImpactPoint = ActiveFlask.Position;
            ActiveFlask.Velocity = Vector3.Zero;
            ActiveFlask.IsInFlight = false;
            ActiveFlask.HasDetonated = true;
            TotalFlaskDetonations++;
            return true;
        }

        ActiveFlask.Position = nextPos;
        return false;
    }
}
