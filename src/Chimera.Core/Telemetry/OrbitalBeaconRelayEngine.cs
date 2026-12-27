using System;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Chimera.Core.Common;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Voxels;

namespace Chimera.Core.Telemetry;

/// <summary>
/// Unmanaged orbital/surface RF telemetry beacon transmitter state.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct OrbitalBeaconNode
{
    public uint BeaconId;
    public Vector3 Position;
    public float TransmitPowerW;
    public float FrequencyHz;
    public float PhaseRad;
    public bool IsActive;
}

/// <summary>
/// Unmanaged receiver telemetry &amp; phase-lock state produced by <see cref="OrbitalBeaconRelayEngine"/>.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct BeaconReceiverState
{
    public uint ReceiverId;
    public Vector3 Position;
    public uint LockedBeaconId;
    public float SignalStrength01;
    public float PhaseLockQuality01;
    public float SnrDb;
    public Vector3 TriangulatedPos;
    public bool IsLocked;
}

/// <summary>
/// Pure C# 60Hz deterministic RF telemetry, voxel line-of-sight occlusion raymarch,
/// continuous phase-lock tracking, and damped Gauss-Newton 3D triangulation engine.
/// Zero Godot references. Zero steady-state heap allocations.
/// </summary>
public sealed class OrbitalBeaconRelayEngine
{
    public const int DefaultMaxBeacons = 32;
    public const int DefaultMaxReceivers = 64;

    private const float SpeedOfLightMps = 299_792_458.0f;
    private const float EffectiveAntennaGainProduct = 16.0f;
    private const float ReceiverNoiseFloorW = 1.0e-11f;
    private const float LockAcquireThreshold01 = 0.35f;
    private const float MinContributingSignal01 = 0.02f;
    private const float MaxOpticalDepth = 24.0f;
    private const int MaxRaymarchSteps = 768;

    [StructLayout(LayoutKind.Sequential, Pack = 4)]
    private struct TriangulationSample
    {
        public Vector3 BeaconPos;
        public float MeasuredDistance;
        public float Weight;
    }

    private readonly ContiguousBuffer<OrbitalBeaconNode> _beacons;
    private readonly ContiguousBuffer<BeaconReceiverState> _receivers;
    private readonly TriangulationSample[] _scratchSamples;

    public OrbitalBeaconRelayEngine(int maxBeacons = DefaultMaxBeacons, int maxReceivers = DefaultMaxReceivers)
    {
        if (maxBeacons <= 0) throw new ArgumentOutOfRangeException(nameof(maxBeacons));
        if (maxReceivers <= 0) throw new ArgumentOutOfRangeException(nameof(maxReceivers));

        _beacons = new ContiguousBuffer<OrbitalBeaconNode>(maxBeacons);
        _receivers = new ContiguousBuffer<BeaconReceiverState>(maxReceivers);
        _scratchSamples = new TriangulationSample[maxBeacons];
    }

    public int BeaconCount => _beacons.Count;
    public int ReceiverCount => _receivers.Count;
    public int BeaconCapacity => _beacons.Capacity;
    public int ReceiverCapacity => _receivers.Capacity;

    public ReadOnlySpan<OrbitalBeaconNode> Beacons => _beacons.AsReadOnlySpan();
    public ReadOnlySpan<BeaconReceiverState> Receivers => _receivers.AsReadOnlySpan();

    public bool RegisterBeacon(
        uint beaconId,
        Vector3 position,
        float transmitPowerW = 5000.0f,
        float frequencyHz = 2.4e9f,
        float phaseRad = 0.0f,
        bool isActive = true)
    {
        if (beaconId == 0) return false;

        Span<OrbitalBeaconNode> span = _beacons.AsSpan();
        for (int i = 0; i < span.Length; i++)
        {
            if (span[i].BeaconId == beaconId)
            {
                span[i].Position = position;
                span[i].TransmitPowerW = MathF.Max(0.0f, transmitPowerW);
                span[i].FrequencyHz = MathF.Max(1.0e6f, frequencyHz);
                span[i].PhaseRad = WrapAngleTau(phaseRad);
                span[i].IsActive = isActive;
                return true;
            }
        }

        if (_beacons.Count >= _beacons.Capacity) return false;

        _beacons.Add(new OrbitalBeaconNode
        {
            BeaconId = beaconId,
            Position = position,
            TransmitPowerW = MathF.Max(0.0f, transmitPowerW),
            FrequencyHz = MathF.Max(1.0e6f, frequencyHz),
            PhaseRad = WrapAngleTau(phaseRad),
            IsActive = isActive
        });
        return true;
    }

    public bool SetBeaconActive(uint beaconId, bool isActive)
    {
        Span<OrbitalBeaconNode> span = _beacons.AsSpan();
        for (int i = 0; i < span.Length; i++)
        {
            if (span[i].BeaconId == beaconId)
            {
                span[i].IsActive = isActive;
                return true;
            }
        }
        return false;
    }

    public bool UpdateBeaconPosition(uint beaconId, Vector3 position)
    {
        Span<OrbitalBeaconNode> span = _beacons.AsSpan();
        for (int i = 0; i < span.Length; i++)
        {
            if (span[i].BeaconId == beaconId)
            {
                span[i].Position = position;
                return true;
            }
        }
        return false;
    }

    public bool RegisterReceiver(uint receiverId, Vector3 position)
    {
        if (receiverId == 0) return false;

        Span<BeaconReceiverState> span = _receivers.AsSpan();
        for (int i = 0; i < span.Length; i++)
        {
            if (span[i].ReceiverId == receiverId)
            {
                span[i].Position = position;
                return true;
            }
        }

        if (_receivers.Count >= _receivers.Capacity) return false;

        _receivers.Add(new BeaconReceiverState
        {
            ReceiverId = receiverId,
            Position = position,
            LockedBeaconId = 0,
            SignalStrength01 = 0.0f,
            PhaseLockQuality01 = 0.0f,
            SnrDb = -60.0f,
            TriangulatedPos = Vector3.Zero,
            IsLocked = false
        });
        return true;
    }

    public bool UpdateReceiverPosition(uint receiverId, Vector3 position)
    {
        Span<BeaconReceiverState> span = _receivers.AsSpan();
        for (int i = 0; i < span.Length; i++)
        {
            if (span[i].ReceiverId == receiverId)
            {
                span[i].Position = position;
                return true;
            }
        }
        return false;
    }

    public bool TryGetBeacon(uint beaconId, out OrbitalBeaconNode beacon)
    {
        ReadOnlySpan<OrbitalBeaconNode> span = _beacons.AsReadOnlySpan();
        for (int i = 0; i < span.Length; i++)
        {
            if (span[i].BeaconId == beaconId)
            {
                beacon = span[i];
                return true;
            }
        }
        beacon = default;
        return false;
    }

    public bool TryGetReceiver(uint receiverId, out BeaconReceiverState receiver)
    {
        ReadOnlySpan<BeaconReceiverState> span = _receivers.AsReadOnlySpan();
        for (int i = 0; i < span.Length; i++)
        {
            if (span[i].ReceiverId == receiverId)
            {
                receiver = span[i];
                return true;
            }
        }
        receiver = default;
        return false;
    }

    /// <summary>
    /// Advances carrier phases, performs voxel line-of-sight DDA occlusion raymarching against
    /// <paramref name="occlusionVolume"/>, evaluates inverse-square path loss &amp; continuous phase-lock telemetry,
    /// and updates multi-beacon 3D triangulated positions with zero heap allocation.
    /// </summary>
    public void Tick(ulong microTickIndex, IVoxelVolume? occlusionVolume)
    {
        const float dt = SimulationConstants.FixedMicroDeltaTime;
        Span<OrbitalBeaconNode> beacons = _beacons.AsSpan();
        for (int b = 0; b < beacons.Length; b++)
        {
            if (!beacons[b].IsActive) continue;
            float beatOmega = 2.0f + ((beacons[b].FrequencyHz * 1.0e-8f) % 12.0f);
            beacons[b].PhaseRad = WrapAngleTau(beacons[b].PhaseRad + (beatOmega * dt));
        }

        Span<BeaconReceiverState> receivers = _receivers.AsSpan();
        for (int r = 0; r < receivers.Length; r++)
        {
            ref BeaconReceiverState rx = ref receivers[r];
            uint bestBeaconId = 0;
            float bestSignal01 = 0.0f;
            float bestPhaseLock01 = 0.0f;
            float bestSnrDb = -60.0f;
            int sampleCount = 0;

            for (int b = 0; b < beacons.Length; b++)
            {
                ref readonly OrbitalBeaconNode tx = ref beacons[b];
                if (!tx.IsActive || tx.TransmitPowerW <= 0.0f) continue;

                float dist = Vector3.Distance(rx.Position, tx.Position);
                float effDist = MathF.Max(1.0f, dist);

                float opticalDepth = occlusionVolume != null
                    ? RaymarchVoxelOpticalDepth(occlusionVolume, rx.Position, tx.Position, dist)
                    : 0.0f;
                float transmittance = MathF.Exp(-opticalDepth);

                float freqHz = MathF.Max(1.0e6f, tx.FrequencyHz);
                float wavelength = SpeedOfLightMps / freqHz;
                float pathFactor = wavelength / (4.0f * MathF.PI * effDist);
                float rxPowerW = tx.TransmitPowerW * EffectiveAntennaGainProduct * pathFactor * pathFactor * transmittance;
                float snrLinear = rxPowerW / ReceiverNoiseFloorW;
                float snrDb = Math.Clamp(10.0f * MathF.Log10(MathF.Max(1.0e-6f, snrLinear)), -60.0f, 120.0f);

                // Continuous sigmoid signal envelope & PLL phase-lock quality (zero if/else ladders)
                float signal01 = 1.0f / (1.0f + MathF.Exp(-0.15f * (snrDb - 10.0f)));
                float phaseNoiseScale = 1.0f / MathF.Sqrt(1.0f + (snrLinear * 0.25f));
                float propPhase = WrapAngleTau(tx.PhaseRad - ((effDist / wavelength) * MathF.Tau));
                float jitterWave = MathF.Sin((microTickIndex * 0.137f) + (tx.BeaconId * 1.618f) + (rx.ReceiverId * 0.732f));
                float residualPhaseErr = phaseNoiseScale * 0.85f * jitterWave;
                float phaseCoherence = MathF.Max(0.0f, MathF.Cos((residualPhaseErr + (0.01f * MathF.Sin(propPhase))) * 0.5f));
                float phaseLock01 = Math.Clamp(signal01 * MathF.Exp(-0.65f * phaseNoiseScale) * phaseCoherence, 0.0f, 1.0f);

                if (signal01 > bestSignal01)
                {
                    bestBeaconId = tx.BeaconId;
                    bestSignal01 = signal01;
                    bestPhaseLock01 = phaseLock01;
                    bestSnrDb = snrDb;
                }

                if (signal01 >= MinContributingSignal01 && sampleCount < _scratchSamples.Length)
                {
                    float rangeJitterM = (1.0f - phaseLock01) * 6.0f * MathF.Sin((microTickIndex * 0.091f) + (tx.BeaconId * 2.41f) + (rx.ReceiverId * 1.13f));
                    _scratchSamples[sampleCount++] = new TriangulationSample
                    {
                        BeaconPos = tx.Position,
                        MeasuredDistance = MathF.Max(0.5f, dist + rangeJitterM),
                        Weight = signal01 * (0.2f + (0.8f * phaseLock01))
                    };
                }
            }

            rx.LockedBeaconId = bestBeaconId;
            rx.SignalStrength01 = bestSignal01;
            rx.PhaseLockQuality01 = bestPhaseLock01;
            rx.SnrDb = bestSnrDb;
            rx.IsLocked = bestBeaconId != 0 && bestPhaseLock01 >= LockAcquireThreshold01;

            if (sampleCount > 0)
            {
                rx.TriangulatedPos = SolveTriangulatedPosition(_scratchSamples, sampleCount, rx.TriangulatedPos, rx.IsLocked);
            }
            else
            {
                rx.TriangulatedPos = Vector3.Zero;
            }
        }
    }

    /// <summary>
    /// Returns the latest triangulated 3D position for <paramref name="receiverId"/> when locked or tracked.
    /// Zero heap allocations.
    /// </summary>
    public bool TryTriangulateReceiver(uint receiverId, out Vector3 estimatedPos)
    {
        ReadOnlySpan<BeaconReceiverState> receivers = _receivers.AsReadOnlySpan();
        for (int i = 0; i < receivers.Length; i++)
        {
            ref readonly BeaconReceiverState rx = ref receivers[i];
            if (rx.ReceiverId == receiverId)
            {
                bool valid = rx.IsLocked && IsFiniteVector(rx.TriangulatedPos);
                estimatedPos = valid ? rx.TriangulatedPos : Vector3.Zero;
                return valid;
            }
        }

        estimatedPos = Vector3.Zero;
        return false;
    }

    /// <summary>
    /// Amanatides &amp; Woo 3D DDA traversal along [origin -&gt; target] accumulating material-density RF optical depth.
    /// </summary>
    private static float RaymarchVoxelOpticalDepth(IVoxelVolume volume, Vector3 origin, Vector3 target, float totalDist)
    {
        if (totalDist <= 0.65f) return 0.0f;

        Vector3 dir = (target - origin) / totalDist;
        float startDist = MathF.Min(0.15f, totalDist * 0.1f);
        float endDist = MathF.Max(startDist, totalDist - 0.6f);
        Vector3 rayStart = origin + (dir * startDist);
        float marchSpan = endDist - startDist;
        if (marchSpan <= 0.01f) return 0.0f;

        int x = (int)MathF.Floor(rayStart.X);
        int y = (int)MathF.Floor(rayStart.Y);
        int z = (int)MathF.Floor(rayStart.Z);

        const float Eps = 1e-6f;
        int stepX = dir.X > Eps ? 1 : (dir.X < -Eps ? -1 : 0);
        int stepY = dir.Y > Eps ? 1 : (dir.Y < -Eps ? -1 : 0);
        int stepZ = dir.Z > Eps ? 1 : (dir.Z < -Eps ? -1 : 0);

        float tDeltaX = stepX != 0 ? MathF.Abs(1.0f / dir.X) : float.PositiveInfinity;
        float tDeltaY = stepY != 0 ? MathF.Abs(1.0f / dir.Y) : float.PositiveInfinity;
        float tDeltaZ = stepZ != 0 ? MathF.Abs(1.0f / dir.Z) : float.PositiveInfinity;

        float tMaxX = stepX > 0 ? ((x + 1) - rayStart.X) / dir.X : (stepX < 0 ? (rayStart.X - x) / -dir.X : float.PositiveInfinity);
        float tMaxY = stepY > 0 ? ((y + 1) - rayStart.Y) / dir.Y : (stepY < 0 ? (rayStart.Y - y) / -dir.Y : float.PositiveInfinity);
        float tMaxZ = stepZ > 0 ? ((z + 1) - rayStart.Z) / dir.Z : (stepZ < 0 ? (rayStart.Z - z) / -dir.Z : float.PositiveInfinity);

        float opticalDepth = 0.0f;
        float currentDist = 0.0f;

        for (int step = 0; step < MaxRaymarchSteps && currentDist < marchSpan; step++)
        {
            float nextDist;
            int axis;
            if (tMaxX < tMaxY)
            {
                if (tMaxX < tMaxZ)
                {
                    nextDist = tMaxX;
                    axis = 0;
                }
                else
                {
                    nextDist = tMaxZ;
                    axis = 2;
                }
            }
            else
            {
                if (tMaxY < tMaxZ)
                {
                    nextDist = tMaxY;
                    axis = 1;
                }
                else
                {
                    nextDist = tMaxZ;
                    axis = 2;
                }
            }

            float clippedNext = MathF.Min(nextDist, marchSpan);
            float segLen = MathF.Max(0.0f, clippedNext - currentDist);
            if (segLen > 0.0f)
            {
                Voxel voxel = volume.GetVoxel(x, y, z);
                if (voxel.IsSolid)
                {
                    float density = MaterialRegistry.GetProperties(voxel.Material).SolidDensity;
                    float coeffPerMeter = 0.35f + (density * 0.00075f);
                    opticalDepth += segLen * coeffPerMeter;
                    if (opticalDepth >= MaxOpticalDepth)
                    {
                        return MaxOpticalDepth;
                    }
                }
            }

            currentDist = clippedNext;
            if (axis == 0)
            {
                x += stepX;
                tMaxX += tDeltaX;
            }
            else if (axis == 1)
            {
                y += stepY;
                tMaxY += tDeltaY;
            }
            else
            {
                z += stepZ;
                tMaxZ += tDeltaZ;
            }
        }

        return opticalDepth;
    }

    private static Vector3 SolveTriangulatedPosition(
        TriangulationSample[] samples,
        int count,
        Vector3 previousEstimate,
        bool hadPrevious)
    {
        Vector3 centroid = Vector3.Zero;
        float totalW = 0.0f;
        for (int i = 0; i < count; i++)
        {
            centroid += samples[i].BeaconPos * samples[i].Weight;
            totalW += samples[i].Weight;
        }
        centroid = totalW > 1e-6f ? centroid / totalW : samples[0].BeaconPos;

        Vector3 est = (hadPrevious && IsFiniteVector(previousEstimate) && Vector3.DistanceSquared(previousEstimate, centroid) < 1.0e8f)
            ? previousEstimate
            : (centroid - new Vector3(0.0f, 15.0f, 0.0f));

        const float Damping = 1.0e-2f;
        for (int iter = 0; iter < 8; iter++)
        {
            float j00 = Damping, j01 = 0.0f, j02 = 0.0f;
            float j11 = Damping, j12 = 0.0f;
            float j22 = Damping;
            float b0 = 0.0f, b1 = 0.0f, b2 = 0.0f;

            for (int i = 0; i < count; i++)
            {
                ref readonly TriangulationSample s = ref samples[i];
                Vector3 diff = est - s.BeaconPos;
                float rDist = diff.Length();
                if (rDist < 1.0e-4f)
                {
                    diff = new Vector3(0.0f, -1.0f, 0.0f);
                    rDist = 1.0f;
                }

                float invD = 1.0f / rDist;
                float jx = diff.X * invD;
                float jy = diff.Y * invD;
                float jz = diff.Z * invD;
                float residual = rDist - s.MeasuredDistance;
                float w = s.Weight;

                j00 += w * jx * jx;
                j01 += w * jx * jy;
                j02 += w * jx * jz;
                j11 += w * jy * jy;
                j12 += w * jy * jz;
                j22 += w * jz * jz;

                b0 -= w * jx * residual;
                b1 -= w * jy * residual;
                b2 -= w * jz * residual;
            }

            if (!TrySolveSymmetric3x3(j00, j01, j02, j11, j12, j22, b0, b1, b2, out float dx, out float dy, out float dz))
            {
                break;
            }

            Vector3 step = new(dx, dy, dz);
            float stepLen = step.Length();
            if (!IsFiniteVector(step)) break;
            if (stepLen > 50.0f) step *= 50.0f / stepLen;

            est += step;
            if (stepLen < 1.0e-3f) break;
        }

        return IsFiniteVector(est) ? est : centroid;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static bool TrySolveSymmetric3x3(
        float a00, float a01, float a02,
        float a11, float a12, float a22,
        float b0, float b1, float b2,
        out float x0, out float x1, out float x2)
    {
        float c00 = (a11 * a22) - (a12 * a12);
        float c01 = (a02 * a12) - (a01 * a22);
        float c02 = (a01 * a12) - (a02 * a11);
        float det = (a00 * c00) + (a01 * c01) + (a02 * c02);
        if (MathF.Abs(det) < 1.0e-8f || float.IsNaN(det) || float.IsInfinity(det))
        {
            x0 = x1 = x2 = 0.0f;
            return false;
        }

        float invDet = 1.0f / det;
        float c11 = (a00 * a22) - (a02 * a02);
        float c12 = (a01 * a02) - (a00 * a12);
        float c22 = (a00 * a11) - (a01 * a01);

        x0 = ((c00 * b0) + (c01 * b1) + (c02 * b2)) * invDet;
        x1 = ((c01 * b0) + (c11 * b1) + (c12 * b2)) * invDet;
        x2 = ((c02 * b0) + (c12 * b1) + (c22 * b2)) * invDet;
        return true;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static float WrapAngleTau(float rad)
    {
        float wrapped = rad % MathF.Tau;
        return wrapped < 0.0f ? wrapped + MathF.Tau : wrapped;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static bool IsFiniteVector(Vector3 v) =>
        float.IsFinite(v.X) && float.IsFinite(v.Y) && float.IsFinite(v.Z);
}
