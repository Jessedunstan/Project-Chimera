using System;
using System.Numerics;
using System.Runtime.InteropServices;
using Chimera.Core.Ecology.Kinematics;
using Xunit;

namespace Chimera.Tests;

public sealed class ProceduralKinematicsCoreTests
{
    [Fact]
    public unsafe void KinematicVertebra_StructLayout_IsExpectedSizeAndBlittable()
    {
        Assert.Equal(56, sizeof(KinematicVertebra));
        Assert.Equal(56, Marshal.SizeOf<KinematicVertebra>());
    }

    [Fact]
    public void VertebralChain_AngularSpring_SettlesTowardTargetAngle()
    {
        Span<KinematicVertebra> chain = stackalloc KinematicVertebra[4];
        for (int i = 0; i < chain.Length; i++)
        {
            chain[i] = new KinematicVertebra
            {
                Position = new Vector3(0, i * 0.25f, 0),
                PreviousPosition = new Vector3(0, i * 0.25f, 0),
                Velocity = Vector3.Zero,
                TargetAngleRad = 0.20f, // 11.5 degrees flexure
                CurrentAngleRad = 0.0f,
                AngularVelocity = 0.0f,
                MassKg = 3.0f,
                LengthMeters = 0.25f
            };
        }

        // Step chain for 60 ticks (1.0 second at 60Hz)
        for (int t = 0; t < 60; t++)
        {
            VertebralSpineKinematicEngine.StepVertebralChain(
                chain,
                rootAnchorPos: Vector3.Zero,
                dtSeconds: 1.0f / 60.0f,
                springStiffness: 120.0f,
                angularDamping: 18.0f);
        }

        // Spine segments should have flexed and converged close to target angle
        Assert.True(MathF.Abs(chain[1].CurrentAngleRad - 0.20f) < 0.05f, "Vertebra should settle close to target angle");
        Assert.True(MathF.Abs(chain[1].AngularVelocity) < 0.25f, "Angular velocity should be well-damped");
    }

    [Fact]
    public void AnalyticalTwoBoneIk_ResolvesExactLengthsAndReachability()
    {
        Vector3 hip = new Vector3(0, 1.0f, 0);
        Vector3 targetFoot = new Vector3(0.2f, 0.1f, 0); // Voxel ground step
        Vector3 kneePole = Vector3.UnitZ; // Bend forward/backward

        float thighLen = 0.50f;
        float shinLen = 0.45f;

        bool reachable = VertebralSpineKinematicEngine.SolveTwoBoneIk(
            hip, targetFoot, kneePole, thighLen, shinLen, out var result);

        Assert.True(reachable);
        Assert.True(result.IsReachable);

        // Verify segment lengths match physics parameters
        float actualThigh = (result.MidJoint - result.RootJoint).Length();
        float actualShin = (result.EndEffector - result.MidJoint).Length();

        Assert.True(MathF.Abs(actualThigh - thighLen) < 0.001f, $"Thigh length {actualThigh} must match {thighLen}");
        Assert.True(MathF.Abs(actualShin - shinLen) < 0.001f, $"Shin length {actualShin} must match {shinLen}");
    }

    [Fact]
    public void PosturalBalance_EvaluatesStableStanceAndCorrectiveForce()
    {
        Span<KinematicVertebra> chain = stackalloc KinematicVertebra[3];
        chain[0] = new KinematicVertebra { Position = new Vector3(0, 0.5f, 0), MassKg = 15.0f };
        chain[1] = new KinematicVertebra { Position = new Vector3(0, 0.9f, 0), MassKg = 25.0f };
        chain[2] = new KinematicVertebra { Position = new Vector3(0, 1.4f, 0), MassKg = 10.0f };

        Vector3 leftFoot = new Vector3(-0.15f, 0f, 0f);
        Vector3 rightFoot = new Vector3(0.15f, 0f, 0f);

        VertebralSpineKinematicEngine.EvaluatePosturalBalance(
            chain, leftFoot, rightFoot, isGrounded: true, out var state, kp: 250f, kd: 35f);

        Assert.True(state.IsGrounded);
        Assert.True(state.PosturalStability > 0.90f, "Aligned stance should have high postural stability");
        Assert.True(state.BalanceRecoveryImpulse.Y > 0f, "Vertical support force must counteract gravity");
    }

    [Fact]
    public void ProceduralKinematics_SteadyStateExecution_ZeroAllocations()
    {
        Span<KinematicVertebra> chain = stackalloc KinematicVertebra[3];
        chain[0] = new KinematicVertebra { Position = new Vector3(0, 0.5f, 0), MassKg = 10.0f, LengthMeters = 0.3f };
        chain[1] = new KinematicVertebra { Position = new Vector3(0, 0.8f, 0), MassKg = 10.0f, LengthMeters = 0.3f };
        chain[2] = new KinematicVertebra { Position = new Vector3(0, 1.1f, 0), MassKg = 10.0f, LengthMeters = 0.3f };

        Vector3 leftFoot = new Vector3(-0.15f, 0f, 0f);
        Vector3 rightFoot = new Vector3(0.15f, 0f, 0f);

        // Warm up JIT
        VertebralSpineKinematicEngine.StepVertebralChain(chain, Vector3.Zero, 0.016f);
        VertebralSpineKinematicEngine.SolveTwoBoneIk(new Vector3(0, 1, 0), new Vector3(0.2f, 0, 0), Vector3.UnitZ, 0.5f, 0.5f, out _);
        VertebralSpineKinematicEngine.EvaluatePosturalBalance(chain, leftFoot, rightFoot, true, out _);

        long memBefore = GC.GetAllocatedBytesForCurrentThread();

        for (int i = 0; i < 100; i++)
        {
            VertebralSpineKinematicEngine.StepVertebralChain(chain, Vector3.Zero, 0.016f);
            VertebralSpineKinematicEngine.SolveTwoBoneIk(new Vector3(0, 1, 0), new Vector3(0.2f, 0, 0), Vector3.UnitZ, 0.5f, 0.5f, out _);
            VertebralSpineKinematicEngine.EvaluatePosturalBalance(chain, leftFoot, rightFoot, true, out _);
        }

        long memAfter = GC.GetAllocatedBytesForCurrentThread();
        Assert.Equal(0L, memAfter - memBefore);
    }
}
