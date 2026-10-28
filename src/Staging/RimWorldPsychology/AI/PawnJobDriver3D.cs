using System;
using System.Numerics;
using Chimera.Core.Navigation;
using Chimera.Core.Micro.Anatomy;
using Chimera.Core.Micro.Mental;
using Chimera.Core.Micro.Needs;
using Chimera.Core.Voxels;
using Chimera.Staging.RimWorldPsychology.Kinematics;

namespace Chimera.Staging.RimWorldPsychology.AI;

public enum PawnJobKind : byte
{
    Idle = 0,
    SeekFood = 1,
    SeekBed = 2,
    SeekRecreation = 3,
    ExecuteBreakDirective = 4,
    FleeHazard = 5
}

/// <summary>
/// 3D Voxel Job Driver connecting RimWorld psychological needs and mental break directives
/// to active spatial navigation and world interaction.
/// 60Hz discrete tick determinism with zero steady-state heap allocations.
/// </summary>
public sealed class PawnJobDriver3D
{
    public PawnJobKind CurrentJob { get; private set; } = PawnJobKind.Idle;
    public Vector3 CurrentGoalPosition { get; private set; }
    public bool IsInteractingAtGoal { get; private set; } = false;
    public ulong JobStartTick { get; private set; } = 0;

    public readonly UnifiedHumanoidLocomotionEngine Locomotion = new();

    /// <summary>
    /// Evaluates need urgencies and mental state to determine the highest priority job.
    /// </summary>
    public PawnJobKind EvaluateHighestPriorityJob(
        PawnNeedTracker needTracker,
        AdvancedMentalBreakSystem breakSystem,
        out float highestUtility)
    {
        highestUtility = 0.0f;
        PawnJobKind bestJob = PawnJobKind.Idle;

        // 1. Mental break overrides all normal jobs
        if (breakSystem.IsInMentalBreak)
        {
            highestUtility = 1.0f;
            return PawnJobKind.ExecuteBreakDirective;
        }

        // 2. Severe hunger (saturation < 30%)
        if (needTracker.FoodSaturation < 0.30f)
        {
            float hungerUrgency = (0.30f - needTracker.FoodSaturation) / 0.30f;
            float utility = 0.60f + (hungerUrgency * 0.35f); // 0.60 to 0.95
            if (utility > highestUtility)
            {
                highestUtility = utility;
                bestJob = PawnJobKind.SeekFood;
            }
        }

        // 3. Severe exhaustion (rest < 28%)
        if (needTracker.RestEnergy < 0.28f)
        {
            float restUrgency = (0.28f - needTracker.RestEnergy) / 0.28f;
            float utility = 0.55f + (restUrgency * 0.35f); // 0.55 to 0.90
            if (utility > highestUtility)
            {
                highestUtility = utility;
                bestJob = PawnJobKind.SeekBed;
            }
        }

        // 4. Recreation deprivation (joy < 35%)
        if (needTracker.JoyLevel < 0.35f)
        {
            float joyUrgency = (0.35f - needTracker.JoyLevel) / 0.35f;
            float utility = 0.40f + (joyUrgency * 0.30f); // 0.40 to 0.70
            if (utility > highestUtility)
            {
                highestUtility = utility;
                bestJob = PawnJobKind.SeekRecreation;
            }
        }

        return bestJob;
    }

    /// <summary>
    /// Assigns a new 3D job and computes a path to the goal block.
    /// </summary>
    public bool StartJob(
        PawnJobKind job,
        Vector3 goalPosition,
        VoxelPathfinder pathfinder,
        IVoxelVolume volume,
        Vector3 currentPosition,
        ulong currentTick)
    {
        CurrentJob = job;
        CurrentGoalPosition = goalPosition;
        IsInteractingAtGoal = false;
        JobStartTick = currentTick;

        // Pathfind to goal
        return Locomotion.RequestPath(pathfinder, volume, currentPosition, goalPosition, currentTick);
    }

    /// <summary>
    /// Executes a discrete 60Hz micro-tick update for the active job.
    /// Advances locomotion towards target and interacts with the voxel destination upon arrival.
    /// </summary>
    public void StepJobMicroTick(
        ulong microTickIndex,
        IVoxelVolume volume,
        in PawnHealthSet health,
        PawnNeedTracker needTracker,
        ref Vector3 currentPosition,
        ref Vector3 velocity,
        out float legSwingAngleRad,
        out float armSwingAngleRad,
        float interactionDistance = 1.20f)
    {
        legSwingAngleRad = 0.0f;
        armSwingAngleRad = 0.0f;

        // Check if pawn reached interaction reach of goal
        float distToGoal = Vector3.Distance(currentPosition, CurrentGoalPosition);
        if (distToGoal <= interactionDistance)
        {
            IsInteractingAtGoal = true;
            velocity = Vector3.Zero;
            Locomotion.CancelPath();

            // Perform interaction
            ExecuteGoalInteraction(needTracker);
            return;
        }

        // Step locomotion along path
        Locomotion.StepMicroTick(
            microTickIndex,
            volume,
            in health,
            ref currentPosition,
            ref velocity,
            out legSwingAngleRad,
            out armSwingAngleRad);
    }

    private void ExecuteGoalInteraction(PawnNeedTracker needTracker)
    {
        switch (CurrentJob)
        {
            case PawnJobKind.SeekFood:
                // Consume meal and complete job
                needTracker.IngestFood(0.85f);
                CurrentJob = PawnJobKind.Idle;
                IsInteractingAtGoal = false;
                break;

            case PawnJobKind.SeekBed:
                // Enter sleep state
                needTracker.IsSleeping = true;
                if (needTracker.RestEnergy >= 0.95f)
                {
                    // Fully rested
                    needTracker.IsSleeping = false;
                    CurrentJob = PawnJobKind.Idle;
                    IsInteractingAtGoal = false;
                }
                break;

            case PawnJobKind.SeekRecreation:
                // Gain joy and complete job
                needTracker.GainRecreation(RecreationKind.Social, 0.40f);
                CurrentJob = PawnJobKind.Idle;
                IsInteractingAtGoal = false;
                break;

            case PawnJobKind.ExecuteBreakDirective:
                // Continue break execution until broken state resolves
                break;
        }
    }
}
