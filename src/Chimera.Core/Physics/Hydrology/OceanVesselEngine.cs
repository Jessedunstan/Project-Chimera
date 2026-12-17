using System;
using System.Numerics;
using System.Runtime.InteropServices;
using Chimera.Core.Common;

namespace Chimera.Core.Physics.Hydrology;

public enum OceanVesselKind : byte
{
    None = 0,
    WoodenBoat = 1,
    DwarvenBathyscaphe = 2
}

[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct OceanVesselState
{
    public OceanVesselKind Kind;
    public Vector3 Position;
    public Vector3 Velocity;
    public float HeadingRad;
    public float PitchRad;
    public float RollRad;
    public float BallastDepthMeters;
    public float HullCrushToleranceMPa;
    public float CurrentPressureMPa;
    public bool IsPiloted;
    public bool IsHullBreached;
}

/// <summary>
/// Pure C# 60Hz Deterministic Buoyant Boat &amp; Pressurized Dwarven Bathyscaphe Engine.
/// Evaluates multi-point hull probes against <see cref="SpectralOceanField"/> for wave-riding
/// pitch/roll/heave and hydrostatic ballast diving down to 630m+ without barotrauma.
/// Zero Godot references. Zero heap allocations.
/// </summary>
public sealed class OceanVesselEngine
{
    public const float FixedDt = SimulationConstants.FixedMicroDeltaTime;
    public const float BoatHullCrushMPa = 0.25f;
    public const float BathyscapheHullCrushMPa = 6.50f; // ~630m safe abyssal depth

    public OceanVesselState State;

    public void SpawnVessel(OceanVesselKind kind, Vector3 position, float headingRad = 0f)
    {
        State = new OceanVesselState
        {
            Kind = kind,
            Position = position,
            Velocity = Vector3.Zero,
            HeadingRad = headingRad,
            PitchRad = 0f,
            RollRad = 0f,
            BallastDepthMeters = kind == OceanVesselKind.DwarvenBathyscaphe ? 2.0f : 0.0f,
            HullCrushToleranceMPa = kind == OceanVesselKind.DwarvenBathyscaphe ? BathyscapheHullCrushMPa : BoatHullCrushMPa,
            CurrentPressureMPa = FluidSubmersionState.AtmosphericSeaLevelPressureMPa,
            IsPiloted = true,
            IsHullBreached = false
        };
    }

    public void SetPiloted(bool piloted) => State.IsPiloted = piloted;

    public bool ProtectsOccupantFromPressure =>
        State.Kind == OceanVesselKind.DwarvenBathyscaphe && State.IsPiloted && !State.IsHullBreached;

    /// <summary>
    /// Steps 60Hz vessel hydrodynamics, multi-point wave-riding pitch/roll, and ballast depth control.
    /// Zero heap allocations.
    /// </summary>
    public void StepMicroTick(
        ulong microTickIndex,
        SpectralOceanField oceanField,
        float seaLevelY,
        float throttleInput,
        float steerInput,
        float diveInput)
    {
        if (State.Kind == OceanVesselKind.None) return;

        // 1. Steering & forward thrust
        State.HeadingRad = (State.HeadingRad + steerInput * 1.45f * FixedDt) % (MathF.PI * 2.0f);
        Vector3 forward = new(MathF.Sin(State.HeadingRad), 0f, MathF.Cos(State.HeadingRad));
        Vector3 right = new(MathF.Cos(State.HeadingRad), 0f, -MathF.Sin(State.HeadingRad));

        float thrust = State.Kind == OceanVesselKind.DwarvenBathyscaphe ? 14.0f : 18.0f;
        State.Velocity += forward * (throttleInput * thrust * FixedDt);
        // Hydrodynamic drag
        State.Velocity *= new Vector3(0.955f, 0.90f, 0.955f);

        // 2. Multi-point hull probes against SpectralOceanField
        var cSample = oceanField.SampleSurface(State.Position.X, State.Position.Z, microTickIndex, 80f, false);
        var bowSample = oceanField.SampleSurface(State.Position.X + forward.X * 2.0f, State.Position.Z + forward.Z * 2.0f, microTickIndex, 80f, false);
        var portSample = oceanField.SampleSurface(State.Position.X - right.X * 1.2f, State.Position.Z - right.Z * 1.2f, microTickIndex, 80f, false);

        float surfaceY = seaLevelY + cSample.Displacement.Y;

        if (State.Kind == OceanVesselKind.DwarvenBathyscaphe)
        {
            State.BallastDepthMeters = Math.Clamp(State.BallastDepthMeters + diveInput * 12.0f * FixedDt, 0.0f, 650.0f);
            float targetY = surfaceY - State.BallastDepthMeters;
            float dy = targetY - State.Position.Y;
            State.Velocity.Y += dy * 6.5f * FixedDt;
            State.PitchRad = Math.Clamp(-diveInput * 0.25f, -0.45f, 0.45f);
            State.RollRad = Math.Clamp(steerInput * 0.12f, -0.25f, 0.25f);
        }
        else
        {
            float dy = surfaceY - State.Position.Y;
            State.Velocity.Y += (dy * 18.0f + cSample.OrbitalVelocity.Y * 0.45f) * FixedDt;
            float bowY = seaLevelY + bowSample.Displacement.Y;
            float portY = seaLevelY + portSample.Displacement.Y;
            State.PitchRad = Math.Clamp(MathF.Atan2(bowY - surfaceY, 2.0f), -0.65f, 0.65f);
            State.RollRad = Math.Clamp(MathF.Atan2(surfaceY - portY, 1.2f), -0.55f, 0.55f);
        }

        State.Position += State.Velocity * FixedDt;

        // 3. Hydrostatic hull pressure check
        float depth = MathF.Max(0.0f, seaLevelY - State.Position.Y);
        State.CurrentPressureMPa = FluidSubmersionState.ComputeHydrostaticPressureMPa(depth);
        if (State.CurrentPressureMPa > State.HullCrushToleranceMPa)
        {
            State.IsHullBreached = true;
        }
    }
}
