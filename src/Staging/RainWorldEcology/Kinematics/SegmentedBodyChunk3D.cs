using System;
using System.Numerics;
using System.Runtime.InteropServices;

namespace Chimera.Staging.RainWorldEcology.Kinematics;

/// <summary>
/// Unmanaged 3D physical body chunk.
/// Direct 3D adaptation of Rain World's BodyChunk.
/// Zero GC allocations; safe for contiguous Span buffers.
/// </summary>
[StructLayout(LayoutKind.Sequential)]
public struct SegmentedBodyChunk3D
{
    public Vector3 Position;
    public Vector3 PreviousPosition;
    public Vector3 Velocity;
    public float Radius;
    public float MassKg;
    public float RestDistanceToParent;
    public byte IsGrounded;
    public byte IsPinned;

    public SegmentedBodyChunk3D(Vector3 position, float radius = 0.4f, float massKg = 5.0f, float restDistance = 0.6f)
    {
        Position = position;
        PreviousPosition = position;
        Velocity = Vector3.Zero;
        Radius = MathF.Max(0.05f, radius);
        MassKg = MathF.Max(0.1f, massKg);
        RestDistanceToParent = MathF.Max(0.05f, restDistance);
        IsGrounded = 0;
        IsPinned = 0;
    }

    /// <summary>
    /// Discrete 60Hz Verlet physical integration step.
    /// </summary>
    public void StepVerlet(Vector3 externalForce, float dt = 1.0f / 60.0f, float linearDamping = 0.96f)
    {
        if (IsPinned == 1)
        {
            Velocity = Vector3.Zero;
            return;
        }

        float safeMass = MathF.Max(0.01f, MassKg);
        Vector3 acceleration = externalForce / safeMass;
        Vector3 newPos = Position + (Velocity * dt * linearDamping) + (0.5f * acceleration * (dt * dt));

        PreviousPosition = Position;
        Position = newPos;
        Velocity = (Position - PreviousPosition) / dt;
    }

    /// <summary>
    /// Applies an instantaneous kinetic impulse.
    /// </summary>
    public void ApplyImpulse(Vector3 impulse)
    {
        if (IsPinned == 1) return;
        float safeMass = MathF.Max(0.01f, MassKg);
        Velocity += impulse / safeMass;
    }
}
