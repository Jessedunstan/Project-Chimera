using System;
using System.Numerics;
using System.Runtime.InteropServices;
using Chimera.Core.Common;

namespace Chimera.Core.Ecology;

[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct BoidAgentState
{
    public Vector3 Position;
    public Vector3 Velocity;
    public float PhaseRad;
    public byte Kind; // 0 = ReefFish, 1 = AbyssalKrill
}

/// <summary>
/// Pure C# 60Hz Deterministic Marine Boids Schooling Engine (Reef Fish &amp; Bioluminescent Krill).
/// Evaluates cohesion, alignment, separation, and predator/hero scatter with 0-byte steady-state GC.
/// </summary>
public sealed class BoidSchoolEngine
{
    public const float FixedDt = SimulationConstants.FixedMicroDeltaTime;
    private readonly BoidAgentState[] _boids;
    private int _count;

    public int BoidCount => _count;
    public ReadOnlySpan<BoidAgentState> Boids => _boids.AsSpan(0, _count);

    public BoidSchoolEngine(int capacity = 192)
    {
        _boids = new BoidAgentState[Math.Max(16, capacity)];
    }

    public void SpawnSchool(Vector3 center, float seaLevelY, ulong seed, int count = 128)
    {
        _count = 0;
        uint rng = (uint)(seed ^ 0xA5A55A5AUL);
        if (rng == 0) rng = 0x12345678;
        float NextSigned()
        {
            rng ^= rng << 13; rng ^= rng >> 17; rng ^= rng << 5;
            return ((rng & 0xFFFF) / 32767.5f) - 1.0f;
        }

        int n = Math.Min(count, _boids.Length);
        for (int i = 0; i < n; i++)
        {
            byte kind = (byte)(i % 3 == 0 ? 1 : 0);
            float depth = kind == 1 ? 38.0f + NextSigned() * 14.0f : 10.0f + NextSigned() * 6.0f;
            _boids[_count++] = new BoidAgentState
            {
                Position = new Vector3(center.X + NextSigned() * 24f, seaLevelY - depth, center.Z + NextSigned() * 24f),
                Velocity = new Vector3(NextSigned() * 2.5f + 1.2f, NextSigned() * 0.25f, NextSigned() * 2.5f),
                PhaseRad = (i * 0.37f) % (MathF.PI * 2.0f),
                Kind = kind
            };
        }
    }

    public void StepMicroTick(ulong microTickIndex, Vector3 anchorCenter, Vector3 heroPos, float seaLevelY)
    {
        for (int i = 0; i < _count; i++)
        {
            ref var b = ref _boids[i];
            b.PhaseRad = (b.PhaseRad + 8.5f * FixedDt) % (MathF.PI * 2.0f);

            // Sample up to 12 neighbors deterministically (strided O(1) per boid) for 0-alloc cohesion/alignment/separation
            Vector3 avgPos = Vector3.Zero;
            Vector3 avgVel = Vector3.Zero;
            Vector3 sep = Vector3.Zero;
            int neigh = 0;
            int step = Math.Max(1, _count / 12);
            for (int j = (i + 1) % step; j < _count; j += step)
            {
                if (j == i) continue;
                ref readonly var o = ref _boids[j];
                Vector3 diff = o.Position - b.Position;
                float dSq = diff.LengthSquared();
                if (dSq < 64.0f && dSq > 1e-4f)
                {
                    avgPos += o.Position;
                    avgVel += o.Velocity;
                    if (dSq < 2.25f) sep -= diff / MathF.Sqrt(dSq);
                    neigh++;
                }
            }

            Vector3 steer = Vector3.Zero;
            if (neigh > 0)
            {
                float inv = 1.0f / neigh;
                steer += (avgPos * inv - b.Position) * 0.55f;
                steer += (avgVel * inv - b.Velocity) * 0.65f;
                steer += sep * 2.8f;
            }

            // Gentle anchor tether + Hero scatter
            Vector3 toAnchor = new Vector3(anchorCenter.X - b.Position.X, (seaLevelY - (b.Kind == 1 ? 38f : 12f)) - b.Position.Y, anchorCenter.Z - b.Position.Z);
            steer += toAnchor * 0.14f;

            Vector3 fromHero = b.Position - heroPos;
            float hdSq = fromHero.LengthSquared();
            if (hdSq < 36.0f && hdSq > 1e-4f)
            {
                steer += (fromHero / MathF.Sqrt(hdSq)) * 7.5f;
            }

            b.Velocity += steer * FixedDt;
            float spd = b.Velocity.Length();
            float targetSpd = b.Kind == 1 ? 2.2f : 3.6f;
            if (spd > 0.05f)
            {
                b.Velocity = (b.Velocity / spd) * Math.Clamp(spd, targetSpd * 0.6f, targetSpd * 1.4f);
            }
            b.Position += b.Velocity * FixedDt;
            if (b.Position.Y > seaLevelY - 1.2f) b.Position.Y = seaLevelY - 1.2f;
        }
    }
}
