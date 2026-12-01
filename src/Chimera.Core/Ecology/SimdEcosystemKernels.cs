using System;
using System.Numerics;
using System.Runtime.CompilerServices;

namespace Chimera.Core.Ecology;

/// <summary>
/// Recipe 5 (EMERGENT_UNIFICATION_MANIFEST): Hardware-Accelerated SIMD Vectorization for Ecosystem Dynamics.
/// Operates on Structure-of-Arrays (SoA) unmanaged <see cref="Span{T}"/> buffers using <see cref="Vector{T}"/>,
/// automatically scaling across AVX-512 (16-wide), AVX2 (8-wide), SSE2 (4-wide), and scalar tails
/// with strictly 0-byte steady-state GC allocation and zero internal branch prediction misses.
/// </summary>
public static class SimdEcosystemKernels
{
    public static int HardwareVectorWidth => Vector<float>.Count;

    /// <summary>
    /// Evaluates squared 3D Euclidean intrusion distances and exponential territorial scent decay
    /// S_i(t + dt) = S_i(t) * exp(-lambda_i * dt) across N territory zones in parallel SIMD lanes.
    /// Uses a strictly positive 4th-order inverse-Taylor Padé kernel for exp(-x) on .NET 8 hardware vectors
    /// (exact to < 1e-6 for typical dt decay steps and monotonically bounded in (0, 1] for all x >= 0).
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    public static void EvaluateTerritoryScentAndIntrusionSimd(
        ReadOnlySpan<float> anchorX,
        ReadOnlySpan<float> anchorY,
        ReadOnlySpan<float> anchorZ,
        ReadOnlySpan<float> decayRates,
        Span<float> scentStrengths,
        Span<float> outDistSq,
        float intruderX,
        float intruderY,
        float intruderZ,
        float dt)
    {
        int n = scentStrengths.Length;
        int simdWidth = Vector<float>.Count;
        int i = 0;

        var vIntrX = new Vector<float>(intruderX);
        var vIntrY = new Vector<float>(intruderY);
        var vIntrZ = new Vector<float>(intruderZ);
        var vDt = new Vector<float>(MathF.Max(0f, dt));
        var vZero = Vector<float>.Zero;
        var vOne = Vector<float>.One;
        var vHalf = new Vector<float>(0.5f);
        var vSixth = new Vector<float>(1.0f / 6.0f);
        var vTwentyFourth = new Vector<float>(1.0f / 24.0f);

        for (; i <= n - simdWidth; i += simdWidth)
        {
            var dx = vIntrX - new Vector<float>(anchorX.Slice(i, simdWidth));
            var dy = vIntrY - new Vector<float>(anchorY.Slice(i, simdWidth));
            var dz = vIntrZ - new Vector<float>(anchorZ.Slice(i, simdWidth));
            var distSq = (dx * dx) + (dy * dy) + (dz * dz);
            distSq.CopyTo(outDistSq.Slice(i, simdWidth));

            var x = Vector.Max(vZero, new Vector<float>(decayRates.Slice(i, simdWidth)) * vDt);
            var x2 = x * x;
            var denom = vOne + x + (vHalf * x2) + (vSixth * x2 * x) + (vTwentyFourth * x2 * x2);
            var decayFactor = vOne / denom;

            var scent = new Vector<float>(scentStrengths.Slice(i, simdWidth));
            var newScent = Vector.Max(vZero, scent * decayFactor);
            newScent.CopyTo(scentStrengths.Slice(i, simdWidth));
        }

        // Exact scalar tail
        float safeDt = MathF.Max(0f, dt);
        for (; i < n; i++)
        {
            float dx = intruderX - anchorX[i];
            float dy = intruderY - anchorY[i];
            float dz = intruderZ - anchorZ[i];
            outDistSq[i] = dx * dx + dy * dy + dz * dz;

            float x = MathF.Max(0f, decayRates[i] * safeDt);
            float x2 = x * x;
            float denom = 1.0f + x + 0.5f * x2 + (1.0f / 6.0f) * x2 * x + (1.0f / 24.0f) * x2 * x2;
            scentStrengths[i] = MathF.Max(0f, scentStrengths[i] / denom);
        }
    }

    /// <summary>
    /// Integrates PD spring-damper vertebral spine angular kinematics across N vertebrae in parallel SIMD lanes:
    /// torque = k * (target - angle) - c * angVel; angVel += (torque / inertia) * dt; angle += angVel * dt.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    public static void StepVertebralChainSimd(
        ReadOnlySpan<float> targetAngles,
        ReadOnlySpan<float> rotationalInertia,
        Span<float> currentAngles,
        Span<float> angularVelocities,
        float stiffnessK,
        float dampingC,
        float dt)
    {
        int n = currentAngles.Length;
        int simdWidth = Vector<float>.Count;
        int i = 0;

        var vK = new Vector<float>(stiffnessK);
        var vC = new Vector<float>(dampingC);
        var vDt = new Vector<float>(dt);
        var vMinInertia = new Vector<float>(0.01f);

        for (; i <= n - simdWidth; i += simdWidth)
        {
            var target = new Vector<float>(targetAngles.Slice(i, simdWidth));
            var curr = new Vector<float>(currentAngles.Slice(i, simdWidth));
            var vel = new Vector<float>(angularVelocities.Slice(i, simdWidth));
            var inertia = Vector.Max(vMinInertia, new Vector<float>(rotationalInertia.Slice(i, simdWidth)));

            var err = target - curr;
            var torque = (vK * err) - (vC * vel);
            var accel = torque / inertia;

            vel += accel * vDt;
            curr += vel * vDt;

            vel.CopyTo(angularVelocities.Slice(i, simdWidth));
            curr.CopyTo(currentAngles.Slice(i, simdWidth));
        }

        for (; i < n; i++)
        {
            float err = targetAngles[i] - currentAngles[i];
            float torque = (stiffnessK * err) - (dampingC * angularVelocities[i]);
            float inertia = MathF.Max(0.01f, rotationalInertia[i]);
            float accel = torque / inertia;

            angularVelocities[i] += accel * dt;
            currentAngles[i] += angularVelocities[i] * dt;
        }
    }

    /// <summary>
    /// Evaluates batch allometric fear tensors across N creature pairings in parallel SIMD lanes:
    /// fear = clamp(baseFear * min(3, targetMass / max(0.5, obsMass)) * (1.5 - 0.5 * health) + memFear, 0, 1).
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    public static void EvaluateAllometricFearSimd(
        ReadOnlySpan<float> baseFear,
        ReadOnlySpan<float> observerMass,
        ReadOnlySpan<float> targetMass,
        ReadOnlySpan<float> observerHealth01,
        ReadOnlySpan<float> memoryFear,
        Span<float> outClampedFear)
    {
        int n = outClampedFear.Length;
        int simdWidth = Vector<float>.Count;
        int i = 0;

        var vZero = Vector<float>.Zero;
        var vOne = Vector<float>.One;
        var vMinMass = new Vector<float>(0.5f);
        var vThree = new Vector<float>(3.0f);
        var vOnePointFive = new Vector<float>(1.5f);
        var vHalf = new Vector<float>(0.5f);

        for (; i <= n - simdWidth; i += simdWidth)
        {
            var vBase = new Vector<float>(baseFear.Slice(i, simdWidth));
            var vObsM = Vector.Max(vMinMass, new Vector<float>(observerMass.Slice(i, simdWidth)));
            var vTgtM = new Vector<float>(targetMass.Slice(i, simdWidth));
            var vHealth = new Vector<float>(observerHealth01.Slice(i, simdWidth));
            var vMem = new Vector<float>(memoryFear.Slice(i, simdWidth));

            var massRatio = Vector.Min(vThree, vTgtM / vObsM);
            var healthMod = vOnePointFive - (vHalf * vHealth);
            var rawFear = (vBase * massRatio * healthMod) + vMem;
            var clamped = Vector.Min(vOne, Vector.Max(vZero, rawFear));

            clamped.CopyTo(outClampedFear.Slice(i, simdWidth));
        }

        for (; i < n; i++)
        {
            float massRatio = MathF.Min(3.0f, targetMass[i] / MathF.Max(0.5f, observerMass[i]));
            float healthMod = 1.5f - (0.5f * observerHealth01[i]);
            float rawFear = (baseFear[i] * massRatio * healthMod) + memoryFear[i];
            outClampedFear[i] = Math.Clamp(rawFear, 0.0f, 1.0f);
        }
    }
}
