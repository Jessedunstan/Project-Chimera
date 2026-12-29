using System;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Chimera.Core.Common;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Physics;
using Chimera.Core.Voxels;

namespace Chimera.Core.Transport;

/// <summary>
/// Unmanaged track node describing a point along a lodestone minecart rail guideway.
/// Pure C# / <see cref="System.Numerics"/> only, 4-byte packed for zero-GC contiguous iteration.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct LodestoneMinecartRailTrackNode
{
    public uint NodeId;
    public Vector3 Position;
    public Vector3 Tangent;
    public byte IsPowered;
    public byte ClearanceBlocked;
    public byte HasSkyStoneBed;
    public byte Pad0;
    public float CumulativeDistanceM;
    public float SegmentLengthM;
}

/// <summary>
/// Unmanaged state for a single lodestone minecart rail locomotive or cargo car.
/// Conserves chassis + cargo mass, tracks dynamic <c>AltitudinalSkyStone</c> levitation gap,
/// coupler parent linkage, braking force, and docking state.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct LodestoneMinecartRailCarState
{
    public uint CarId;
    public uint CoupledParentCarId;
    public float DistanceAlongTrack;
    public float Speed;
    public float MassKg;
    public float LoadMassKg;
    public float MagneticLevitationGapMm;
    public byte IsDocked;
    public byte IsPoweredCar;
    public byte IsBlockedByVoxel;
    public byte Pad0;
    public float ThrottleSigned;
    public float SkyStoneBallastKg;
    public float CouplerForceN;
    public float EddyBrakeForceN;
    public Vector3 WorldPosition;
    public Vector3 WorldTangent;

    public readonly float TotalMassKg => MathF.Max(1.0f, MassKg + LoadMassKg);
}

/// <summary>
/// Unmanaged telemetry summary frame for the lodestone minecart rail simulation.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct LodestoneMinecartRailSnapshotFrame
{
    public ulong MicroTickIndex;
    public int TrackNodeCount;
    public int CarCount;
    public int CoupledPairCount;
    public int PoweredNodeCount;
    public int DockedCarCount;
    public int BlockedNodeCount;
    public float TotalTrackLengthM;
    public float TotalTrainMassKg;
    public float MeanLevitationGapMm;
    public float LeadCarSpeedMps;
    public float PeakCouplerForceN;
    public float TotalEddyBrakePowerW;
    public byte AnyClearanceBlocked;
    public byte Pad0;
    public byte Pad1;
    public byte Pad2;
}

/// <summary>
/// Pure C# 60 Hz simulation engine for lodestone minecart rail trains with articulated couplers,
/// continuous braking, coupled train spring-damper dynamics,
/// <see cref="IVoxelVolume"/> (<c>VoxelWorld</c>) track clearance validation, and
/// <c>AltitudinalSkyStone</c> / <see cref="ShatteredSpireBuoyancyEngine"/> levitation gap physics.
/// Fixed <see cref="ContiguousBuffer{T}"/> backing guarantees 0-byte steady-state GC.
/// </summary>
public sealed class LodestoneMinecartRailCouplerEngine
{
    public const int MaxTrackNodes = 128;
    public const int MaxCars = 32;
    public const float FixedDt = 1.0f / 60.0f;

    public const float GravityMs2 = ShatteredSpireBuoyancyEngine.GravityMs2;
    public const float NominalLevitationGapMm = 28.0f;
    public const float MinLevitationGapMm = 2.0f;
    public const float MaxLevitationGapMm = 64.0f;
    public const float CouplerRestLengthM = 3.2f;
    public const float MaxCouplerCaptureRangeM = 24.0f;
    public const float CouplerSpringStiffnessNpm = 9200.0f;
    public const float CouplerDamperNsPm = 2600.0f;
    public const float MaxCouplerForceN = 28000.0f;
    public const float LinearInductionMaxThrustN = 5400.0f;
    public const float MaxOperatingSpeedMps = 26.0f;
    public const float EddyCurrentCoeffNsPm = 210.0f;
    public const float DockZoneMeters = 1.35f;
    public const float DockSpeedThresholdMps = 0.25f;

    private readonly ContiguousBuffer<LodestoneMinecartRailTrackNode> _trackNodes = new(MaxTrackNodes);
    private readonly ContiguousBuffer<LodestoneMinecartRailCarState> _cars = new(MaxCars);
    private readonly ContiguousBuffer<float> _carNetForcesScratch = new(MaxCars);
    private readonly ContiguousBuffer<float> _carEddyPowerScratch = new(MaxCars);

    private uint _nextNodeId = 1;
    private uint _nextCarId = 1;
    private float _totalTrackLengthM;
    private LodestoneMinecartRailSnapshotFrame _lastSnapshot;

    public ReadOnlySpan<LodestoneMinecartRailTrackNode> TrackNodes => _trackNodes.AsReadOnlySpan();
    public ReadOnlySpan<LodestoneMinecartRailCarState> Cars => _cars.AsReadOnlySpan();
    public float TotalTrackLengthMeters => _totalTrackLengthM;
    public LodestoneMinecartRailSnapshotFrame LastSnapshot => _lastSnapshot;

    public LodestoneMinecartRailCouplerEngine()
    {
        for (int i = 0; i < MaxCars; i++)
        {
            _carNetForcesScratch.Add(0.0f);
            _carEddyPowerScratch.Add(0.0f);
        }
    }

    public void Clear()
    {
        _trackNodes.Clear();
        _cars.Clear();
        _nextNodeId = 1;
        _nextCarId = 1;
        _totalTrackLengthM = 0.0f;
        _lastSnapshot = default;
    }

    /// <summary>
    /// Appends a track node to the monorail guideway. Zero allocations.
    /// Returns the assigned <see cref="LodestoneMinecartRailTrackNode.NodeId"/>, or 0 if capacity is full.
    /// </summary>
    public uint AddTrackNode(Vector3 position, Vector3 tangent = default, bool isPowered = true, uint explicitNodeId = 0)
    {
        if (_trackNodes.Count >= _trackNodes.Capacity)
        {
            return 0;
        }

        uint assignedId = explicitNodeId != 0 ? explicitNodeId : _nextNodeId++;
        if (assignedId >= _nextNodeId)
        {
            _nextNodeId = assignedId + 1;
        }

        float cumulative = 0.0f;
        Span<LodestoneMinecartRailTrackNode> existing = _trackNodes.AsSpan();
        if (existing.Length > 0)
        {
            ref LodestoneMinecartRailTrackNode prev = ref existing[existing.Length - 1];
            Vector3 seg = position - prev.Position;
            float segLen = seg.Length();
            prev.SegmentLengthM = segLen;
            cumulative = prev.CumulativeDistanceM + segLen;

            if (prev.Tangent.LengthSquared() < 1e-6f && segLen > 1e-4f)
            {
                prev.Tangent = seg / segLen;
            }
            if (tangent.LengthSquared() < 1e-6f && segLen > 1e-4f)
            {
                tangent = seg / segLen;
            }
        }

        Vector3 normTangent = tangent.LengthSquared() > 1e-6f
            ? Vector3.Normalize(tangent)
            : Vector3.UnitZ;

        var node = new LodestoneMinecartRailTrackNode
        {
            NodeId = assignedId,
            Position = position,
            Tangent = normTangent,
            IsPowered = (byte)(isPowered ? 1 : 0),
            ClearanceBlocked = 0,
            HasSkyStoneBed = 0,
            Pad0 = 0,
            CumulativeDistanceM = cumulative,
            SegmentLengthM = 0.0f,
        };

        _trackNodes.Add(in node);
        _totalTrackLengthM = cumulative;
        return assignedId;
    }

    /// <summary>
    /// Spawns a monorail locomotive or cargo car along the track. Zero allocations.
    /// Negative or NaN <paramref name="distanceAlongTrack"/> automatically places the car
    /// one coupler spacing behind the last spawned car.
    /// </summary>
    public uint SpawnCar(
        float distanceAlongTrack = float.NaN,
        float massKg = 420.0f,
        float loadMassKg = 0.0f,
        bool isPoweredCar = true,
        uint explicitCarId = 0)
    {
        if (_cars.Count >= _cars.Capacity)
        {
            return 0;
        }

        uint assignedId = explicitCarId != 0 ? explicitCarId : _nextCarId++;
        if (assignedId >= _nextCarId)
        {
            _nextCarId = assignedId + 1;
        }

        float resolvedDistance = distanceAlongTrack;
        if (float.IsNaN(resolvedDistance) || resolvedDistance < 0.0f)
        {
            if (_cars.Count == 0)
            {
                resolvedDistance = MathF.Min(6.0f, MathF.Max(0.0f, _totalTrackLengthM * 0.25f));
            }
            else
            {
                resolvedDistance = MathF.Max(0.0f, _cars[_cars.Count - 1].DistanceAlongTrack - CouplerRestLengthM);
            }
        }

        if (_totalTrackLengthM > 0.0f)
        {
            resolvedDistance = Math.Clamp(resolvedDistance, 0.0f, _totalTrackLengthM);
        }

        float dryMass = MathF.Max(25.0f, massKg);
        float cargoMass = MathF.Max(0.0f, loadMassKg);
        // Nominal Sky-Stone ballast fraction (~24% dry mass) provides diamagnetic hover margin
        float skyStoneBallast = dryMass * 0.24f;

        SampleTrackAtDistance(resolvedDistance, out Vector3 worldPos, out Vector3 worldTangent, out bool nodePowered, out _, out bool skyBed);
        float initialGap = EvaluateTargetSkyStoneGapMm(dryMass + cargoMass, skyStoneBallast, worldPos.Y, nodePowered, skyBed);

        var car = new LodestoneMinecartRailCarState
        {
            CarId = assignedId,
            CoupledParentCarId = 0,
            DistanceAlongTrack = resolvedDistance,
            Speed = 0.0f,
            MassKg = dryMass,
            LoadMassKg = cargoMass,
            MagneticLevitationGapMm = initialGap,
            IsDocked = (byte)(IsInDockZone(resolvedDistance) ? 1 : 0),
            IsPoweredCar = (byte)(isPoweredCar ? 1 : 0),
            IsBlockedByVoxel = 0,
            Pad0 = 0,
            ThrottleSigned = 0.0f,
            SkyStoneBallastKg = skyStoneBallast,
            CouplerForceN = 0.0f,
            EddyBrakeForceN = 0.0f,
            WorldPosition = worldPos,
            WorldTangent = worldTangent,
        };

        _cars.Add(in car);
        return assignedId;
    }

    /// <summary>
    /// Couples <paramref name="trailingCarId"/> behind <paramref name="leadCarId"/> via magnetic coupler.
    /// Rejects self-coupling, cyclic chains, or cars outside capture range.
    /// </summary>
    public bool TryCoupleCars(uint leadCarId, uint trailingCarId)
    {
        if (leadCarId == 0 || trailingCarId == 0 || leadCarId == trailingCarId)
        {
            return false;
        }

        int leadIdx = FindCarIndexById(leadCarId);
        int trailIdx = FindCarIndexById(trailingCarId);
        if (leadIdx < 0 || trailIdx < 0)
        {
            return false;
        }

        Span<LodestoneMinecartRailCarState> cars = _cars.AsSpan();
        // Prevent coupling cycles (trailingCar cannot be an ancestor of leadCar)
        uint cursor = leadCarId;
        for (int hop = 0; hop < cars.Length && cursor != 0; hop++)
        {
            if (cursor == trailingCarId)
            {
                return false;
            }
            int idx = FindCarIndexById(cursor);
            cursor = idx >= 0 ? cars[idx].CoupledParentCarId : 0;
        }

        float separation = MathF.Abs(cars[leadIdx].DistanceAlongTrack - cars[trailIdx].DistanceAlongTrack);
        if (separation > MaxCouplerCaptureRangeM)
        {
            return false;
        }

        cars[trailIdx].CoupledParentCarId = leadCarId;
        return true;
    }

    /// <summary>
    /// Releases the magnetic coupler latch on <paramref name="carId"/>.
    /// </summary>
    public bool TryUncoupleCar(uint carId)
    {
        int idx = FindCarIndexById(carId);
        if (idx < 0)
        {
            return false;
        }

        ref LodestoneMinecartRailCarState car = ref _cars[idx];
        if (car.CoupledParentCarId == 0)
        {
            return false;
        }

        car.CoupledParentCarId = 0;
        car.CouplerForceN = 0.0f;
        return true;
    }

    /// <summary>
    /// Sets normalized drive throttle [-1..1] for a powered monorail car.
    /// </summary>
    public bool SetCarThrottle(uint carId, float throttle)
    {
        int idx = FindCarIndexById(carId);
        if (idx < 0)
        {
            return false;
        }

        if (!float.IsFinite(throttle))
        {
            throttle = 0.0f;
        }

        ref LodestoneMinecartRailCarState car = ref _cars[idx];
        car.ThrottleSigned = Math.Clamp(throttle, -1.0f, 1.0f);
        if (MathF.Abs(car.ThrottleSigned) > 0.05f)
        {
            car.IsDocked = 0;
        }
        return true;
    }

    public bool SetCarLoadMass(uint carId, float loadMassKg)
    {
        int idx = FindCarIndexById(carId);
        if (idx < 0)
        {
            return false;
        }

        _cars[idx].LoadMassKg = float.IsFinite(loadMassKg) ? MathF.Max(0.0f, loadMassKg) : 0.0f;
        return true;
    }

    public bool TryGetCar(uint carId, out LodestoneMinecartRailCarState state)
    {
        int idx = FindCarIndexById(carId);
        if (idx < 0)
        {
            state = default;
            return false;
        }

        state = _cars[idx];
        return true;
    }

    /// <summary>
    /// Advances the monorail train by one discrete 60 Hz micro-tick.
    /// Executes:
    /// 1) <see cref="IVoxelVolume"/> track &amp; Sky-Stone bed clearance validation;
    /// 2) Symmetric spring-damper magnetic coupler forces across coupled consists;
    /// 3) Linear-induction drive + continuous magnetic eddy-current braking;
    /// 4) <c>AltitudinalSkyStone</c> diamagnetic levitation gap dynamics.
    /// Zero heap allocations.
    /// </summary>
    public LodestoneMinecartRailSnapshotFrame Tick(ulong microTickIndex, IVoxelVolume? railVoxelVolume = null)
    {
        Span<LodestoneMinecartRailTrackNode> nodes = _trackNodes.AsSpan();
        Span<LodestoneMinecartRailCarState> cars = _cars.AsSpan();
        Span<float> netForces = _carNetForcesScratch.AsSpan();
        Span<float> eddyPowers = _carEddyPowerScratch.AsSpan();

        // 1. Validate VoxelWorld guideway headroom & subterranean Sky-Stone bed enhancement
        int poweredNodes = 0;
        int blockedNodes = 0;
        for (int i = 0; i < nodes.Length; i++)
        {
            ref LodestoneMinecartRailTrackNode node = ref nodes[i];
            if (node.IsPowered != 0) poweredNodes++;

            if (railVoxelVolume != null)
            {
                int vx = (int)MathF.Floor(node.Position.X);
                int vy = (int)MathF.Floor(node.Position.Y);
                int vz = (int)MathF.Floor(node.Position.Z);

                bool blocked = railVoxelVolume.GetVoxel(vx, vy + 1, vz).IsSolid
                            || railVoxelVolume.GetVoxel(vx, vy + 2, vz).IsSolid;
                node.ClearanceBlocked = (byte)(blocked ? 1 : 0);

                Voxel bedA = railVoxelVolume.GetVoxel(vx, vy, vz);
                Voxel bedB = railVoxelVolume.GetVoxel(vx, vy - 1, vz);
                bool skyBed = (bedA.IsSolid && (bedA.Material == MaterialId.OreSkyStone || bedA.Material == MaterialId.ShatteredSpireStone))
                           || (bedB.IsSolid && (bedB.Material == MaterialId.OreSkyStone || bedB.Material == MaterialId.ShatteredSpireStone));
                node.HasSkyStoneBed = (byte)(skyBed ? 1 : 0);

                if (blocked) blockedNodes++;
            }
            else
            {
                node.ClearanceBlocked = 0;
            }
        }

        for (int i = 0; i < cars.Length; i++)
        {
            netForces[i] = 0.0f;
            eddyPowers[i] = 0.0f;
            cars[i].CouplerForceN = 0.0f;
        }

        // 2. Coupled train spring-damper forces (Newton's 3rd law across parent-child couplers)
        int coupledPairs = 0;
        float peakCouplerForce = 0.0f;
        for (int i = 0; i < cars.Length; i++)
        {
            uint parentId = cars[i].CoupledParentCarId;
            if (parentId == 0) continue;

            int parentIdx = FindCarIndexById(parentId);
            if (parentIdx < 0 || parentIdx == i)
            {
                cars[i].CoupledParentCarId = 0;
                continue;
            }

            coupledPairs++;
            float sep = cars[parentIdx].DistanceAlongTrack - cars[i].DistanceAlongTrack;
            float stretch = sep - CouplerRestLengthM;
            float relVel = cars[parentIdx].Speed - cars[i].Speed;

            float springDamper = (CouplerSpringStiffnessNpm * stretch) + (CouplerDamperNsPm * relVel);
            float clampedForce = Math.Clamp(springDamper, -MaxCouplerForceN, MaxCouplerForceN);

            netForces[i] += clampedForce;
            netForces[parentIdx] -= clampedForce;
            cars[i].CouplerForceN = clampedForce;

            float absForce = MathF.Abs(clampedForce);
            if (absForce > peakCouplerForce)
            {
                peakCouplerForce = absForce;
            }
        }

        // 3. Linear-induction propulsion, eddy-current braking, voxel collision, & Sky-Stone levitation gap
        int dockedCount = 0;
        float totalMassKg = 0.0f;
        float gapSumMm = 0.0f;
        float totalEddyPowerW = 0.0f;
        bool anyBlocked = blockedNodes > 0;

        for (int i = 0; i < cars.Length; i++)
        {
            ref LodestoneMinecartRailCarState car = ref cars[i];
            float totalMass = car.TotalMassKg;
            totalMassKg += totalMass;

            SampleTrackAtDistance(
                car.DistanceAlongTrack,
                out Vector3 trackPos,
                out Vector3 trackTan,
                out bool nodePowered,
                out bool nodeBlocked,
                out bool skyBed);

            // AltitudinalSkyStone diamagnetic levitation gap ODE
            float targetGapMm = EvaluateTargetSkyStoneGapMm(totalMass, car.SkyStoneBallastKg, trackPos.Y, nodePowered, skyBed);
            float gapAlpha = 1.0f - MathF.Exp(-10.0f * FixedDt);
            float nextGap = car.MagneticLevitationGapMm + ((targetGapMm - car.MagneticLevitationGapMm) * gapAlpha);
            float speedRippleMm = MathF.Min(0.45f, MathF.Abs(car.Speed) * 0.02f) * MathF.Sin((microTickIndex * 0.35f) + i);
            car.MagneticLevitationGapMm = Math.Clamp(nextGap + speedRippleMm, MinLevitationGapMm, MaxLevitationGapMm);
            gapSumMm += car.MagneticLevitationGapMm;

            // Grade gravity component along track tangent
            float gradeForceN = -totalMass * GravityMs2 * trackTan.Y;

            // Linear-induction stator drive when car & track node are powered
            float driveForceN = 0.0f;
            if (car.IsPoweredCar != 0 && nodePowered && MathF.Abs(car.ThrottleSigned) > 0.01f)
            {
                float speedRatio = Math.Clamp(MathF.Abs(car.Speed) / MaxOperatingSpeedMps, 0.0f, 1.0f);
                float thrustEnvelope = 1.0f - (0.65f * speedRatio);
                driveForceN = car.ThrottleSigned * LinearInductionMaxThrustN * thrustEnvelope;
            }

            // Continuous magnetic eddy-current braking (proportional to flux^2 * velocity)
            float fieldNorm = ShatteredSpireBuoyancyEngine.EvaluateMagneticFieldStrength01(trackPos.Y);
            float statorFlux = nodePowered ? 1.0f : 0.45f;
            float effectiveFlux = Math.Clamp((0.55f * fieldNorm) + (0.45f * statorFlux), 0.25f, 1.25f);

            bool activeBraking = (car.ThrottleSigned * car.Speed < -0.05f)
                              || (MathF.Abs(car.ThrottleSigned) < 0.02f && car.IsPoweredCar != 0)
                              || nodeBlocked;
            float brakeMultiplier = activeBraking ? 2.6f : 0.14f;
            if (car.MagneticLevitationGapMm < 6.0f)
            {
                // Low-gap skid friction penalty when overloaded or above magnetic ceiling
                brakeMultiplier += 3.2f;
            }

            float eddyForceN = -EddyCurrentCoeffNsPm * (effectiveFlux * effectiveFlux) * brakeMultiplier * car.Speed;
            car.EddyBrakeForceN = eddyForceN;
            eddyPowers[i] = MathF.Abs(eddyForceN * car.Speed);
            totalEddyPowerW += eddyPowers[i];

            float totalForceN = netForces[i] + gradeForceN + driveForceN + eddyForceN;
            float accel = totalForceN / totalMass;
            float newSpeed = Math.Clamp(car.Speed + (accel * FixedDt), -MaxOperatingSpeedMps, MaxOperatingSpeedMps);

            // Proposed track advance
            float proposedDist = car.DistanceAlongTrack + (newSpeed * FixedDt);
            if (_totalTrackLengthM > 0.0f)
            {
                if (proposedDist <= 0.0f)
                {
                    proposedDist = 0.0f;
                    if (newSpeed < 0.0f) newSpeed = 0.0f;
                }
                else if (proposedDist >= _totalTrackLengthM)
                {
                    proposedDist = _totalTrackLengthM;
                    if (newSpeed > 0.0f) newSpeed = 0.0f;
                }
            }

            // VoxelWorld forward clearance probe along car envelope
            bool voxelBlocked = nodeBlocked;
            if (railVoxelVolume != null && MathF.Abs(newSpeed) > 0.01f)
            {
                SampleTrackAtDistance(proposedDist, out Vector3 probePos, out Vector3 probeTan, out _, out _, out _);
                float dirSign = newSpeed >= 0.0f ? 1.0f : -1.0f;
                Vector3 nose = probePos + (probeTan * (dirSign * 1.15f));
                int nx = (int)MathF.Floor(nose.X);
                int ny = (int)MathF.Floor(nose.Y);
                int nz = (int)MathF.Floor(nose.Z);

                if (railVoxelVolume.GetVoxel(nx, ny + 1, nz).IsSolid || railVoxelVolume.GetVoxel(nx, ny + 2, nz).IsSolid)
                {
                    voxelBlocked = true;
                    proposedDist = car.DistanceAlongTrack;
                    newSpeed = 0.0f;
                }
            }

            car.IsBlockedByVoxel = (byte)(voxelBlocked ? 1 : 0);
            if (voxelBlocked) anyBlocked = true;

            // Terminal magnetic docking latch
            bool inDock = IsInDockZone(proposedDist);
            if (inDock && MathF.Abs(car.ThrottleSigned) < 0.05f && MathF.Abs(newSpeed) <= DockSpeedThresholdMps)
            {
                newSpeed = 0.0f;
                car.IsDocked = 1;
                dockedCount++;
            }
            else
            {
                car.IsDocked = 0;
            }

            car.Speed = newSpeed;
            car.DistanceAlongTrack = proposedDist;

            SampleTrackAtDistance(proposedDist, out Vector3 finalPos, out Vector3 finalTan, out _, out _, out _);
            car.WorldPosition = finalPos;
            car.WorldTangent = finalTan;
        }

        _lastSnapshot = new LodestoneMinecartRailSnapshotFrame
        {
            MicroTickIndex = microTickIndex,
            TrackNodeCount = nodes.Length,
            CarCount = cars.Length,
            CoupledPairCount = coupledPairs,
            PoweredNodeCount = poweredNodes,
            DockedCarCount = dockedCount,
            BlockedNodeCount = blockedNodes,
            TotalTrackLengthM = _totalTrackLengthM,
            TotalTrainMassKg = totalMassKg,
            MeanLevitationGapMm = cars.Length > 0 ? gapSumMm / cars.Length : 0.0f,
            LeadCarSpeedMps = cars.Length > 0 ? cars[0].Speed : 0.0f,
            PeakCouplerForceN = peakCouplerForce,
            TotalEddyBrakePowerW = totalEddyPowerW,
            AnyClearanceBlocked = (byte)(anyBlocked ? 1 : 0),
        };

        return _lastSnapshot;
    }

    public LodestoneMinecartRailSnapshotFrame GetSnapshot(ulong microTickIndex)
    {
        LodestoneMinecartRailSnapshotFrame snap = _lastSnapshot;
        snap.MicroTickIndex = microTickIndex;
        snap.TrackNodeCount = _trackNodes.Count;
        snap.CarCount = _cars.Count;
        snap.TotalTrackLengthM = _totalTrackLengthM;
        return snap;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private bool IsInDockZone(float distanceAlongTrack)
    {
        if (_totalTrackLengthM <= 0.1f) return true;
        return distanceAlongTrack <= DockZoneMeters || distanceAlongTrack >= (_totalTrackLengthM - DockZoneMeters);
    }

    /// <summary>
    /// Evaluates equilibrium <c>AltitudinalSkyStone</c> diamagnetic levitation air gap (mm).
    /// Higher altitude (above 135m magnetic taper) or heavier <see cref="LodestoneMinecartRailCarState.LoadMassKg"/>
    /// compresses the air gap; powered stator coils and Sky-Stone rail beds expand it.
    /// </summary>
    public static float EvaluateTargetSkyStoneGapMm(
        float totalMassKg,
        float skyStoneBallastKg,
        float altitudeMeters,
        bool isPoweredSegment,
        bool hasSkyStoneBed)
    {
        float weightN = MathF.Max(10.0f, totalMassKg) * GravityMs2;
        float fieldB = ShatteredSpireBuoyancyEngine.EvaluateMagneticFieldStrength01(altitudeMeters);
        float statorAssist = isPoweredSegment ? 0.65f : 0.25f;
        float bedBonus = hasSkyStoneBed ? 0.25f : 0.0f;

        float effectiveLiftN = MathF.Max(1.0f, skyStoneBallastKg)
                             * ShatteredSpireBuoyancyEngine.SpecificMagneticLiftPerKg
                             * (0.55f * fieldB + statorAssist + bedBonus);

        float ratio = effectiveLiftN / weightN;
        float rawGapMm = NominalLevitationGapMm * MathF.Sqrt(Math.Clamp(ratio, 0.04f, 4.0f));
        return Math.Clamp(rawGapMm, MinLevitationGapMm, MaxLevitationGapMm);
    }

    private void SampleTrackAtDistance(
        float distanceM,
        out Vector3 position,
        out Vector3 tangent,
        out bool isPowered,
        out bool isBlocked,
        out bool hasSkyStoneBed)
    {
        ReadOnlySpan<LodestoneMinecartRailTrackNode> nodes = _trackNodes.AsReadOnlySpan();
        if (nodes.Length == 0)
        {
            position = Vector3.Zero;
            tangent = Vector3.UnitZ;
            isPowered = false;
            isBlocked = false;
            hasSkyStoneBed = false;
            return;
        }

        if (nodes.Length == 1 || _totalTrackLengthM <= 1e-5f)
        {
            ref readonly LodestoneMinecartRailTrackNode single = ref nodes[0];
            position = single.Position;
            tangent = single.Tangent;
            isPowered = single.IsPowered != 0;
            isBlocked = single.ClearanceBlocked != 0;
            hasSkyStoneBed = single.HasSkyStoneBed != 0;
            return;
        }

        float clamped = Math.Clamp(distanceM, 0.0f, _totalTrackLengthM);
        for (int i = 0; i < nodes.Length - 1; i++)
        {
            ref readonly LodestoneMinecartRailTrackNode a = ref nodes[i];
            ref readonly LodestoneMinecartRailTrackNode b = ref nodes[i + 1];
            if (clamped <= b.CumulativeDistanceM || i == nodes.Length - 2)
            {
                float segLen = MathF.Max(1e-4f, b.CumulativeDistanceM - a.CumulativeDistanceM);
                float t = Math.Clamp((clamped - a.CumulativeDistanceM) / segLen, 0.0f, 1.0f);
                position = Vector3.Lerp(a.Position, b.Position, t);

                Vector3 segDir = b.Position - a.Position;
                if (segDir.LengthSquared() > 1e-6f)
                {
                    tangent = Vector3.Normalize(segDir);
                }
                else
                {
                    Vector3 blended = Vector3.Lerp(a.Tangent, b.Tangent, t);
                    tangent = blended.LengthSquared() > 1e-6f ? Vector3.Normalize(blended) : Vector3.UnitZ;
                }

                isPowered = (a.IsPowered != 0) && (b.IsPowered != 0 || t < 0.5f);
                isBlocked = a.ClearanceBlocked != 0 || b.ClearanceBlocked != 0;
                hasSkyStoneBed = a.HasSkyStoneBed != 0 || b.HasSkyStoneBed != 0;
                return;
            }
        }

        ref readonly LodestoneMinecartRailTrackNode last = ref nodes[nodes.Length - 1];
        position = last.Position;
        tangent = last.Tangent;
        isPowered = last.IsPowered != 0;
        isBlocked = last.ClearanceBlocked != 0;
        hasSkyStoneBed = last.HasSkyStoneBed != 0;
    }

    private int FindCarIndexById(uint carId)
    {
        if (carId == 0) return -1;
        ReadOnlySpan<LodestoneMinecartRailCarState> cars = _cars.AsReadOnlySpan();
        for (int i = 0; i < cars.Length; i++)
        {
            if (cars[i].CarId == carId)
            {
                return i;
            }
        }
        return -1;
    }
}
