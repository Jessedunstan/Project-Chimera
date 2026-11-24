using System;
using System.Numerics;
using System.Runtime.InteropServices;

namespace Chimera.Staging.ProceduralKinematics;

[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct KinematicVertebra
{
    public Vector3 Position;
    public Vector3 PreviousPosition;
    public Vector3 Velocity;
    public float TargetAngleRad;
    public float CurrentAngleRad;
    public float AngularVelocity;
    public float MassKg;
    public float LengthMeters;
}

[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct AnalyticalTwoBoneIkResult
{
    public Vector3 RootJoint;
    public Vector3 MidJoint; // Knee / Elbow
    public Vector3 EndEffector; // Foot / Hand
    public bool IsReachable;
    public float BendAngleRad;
}

[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct SpineBalanceState
{
    public Vector3 CenterOfMass;
    public Vector3 CenterOfPressure;
    public Vector3 BalanceRecoveryImpulse;
    public float PosturalStability; // 0.0 (tumbling/ragdoll) to 1.0 (firm stance)
    public bool IsGrounded;
}
