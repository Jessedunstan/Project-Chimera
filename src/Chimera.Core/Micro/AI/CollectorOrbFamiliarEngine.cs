using System;
using System.Numerics;
using System.Runtime.InteropServices;
using Chimera.Core.Macro.Items;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Physics;
using Chimera.Core.Possession;

namespace Chimera.Core.Micro.AI;

public enum CollectorOrbState : byte
{
    Disabled = 0,
    OrbitingHero = 1,
    SeekingDebris = 2,
    Vacuuming = 3
}

/// <summary>
/// Lock-free unmanaged snapshot of the Floating Collector Orb (proto-familiar)
/// and the hero's unlimited Material Bag of Holding.
/// </summary>
[StructLayout(LayoutKind.Sequential)]
public struct CollectorOrbSnapshot
{
    public Vector3 Position;
    public Vector3 Velocity;
    public Vector3 TargetPosition;
    public MaterialId TargetMaterial;
    public MaterialId LastCollectedMaterial;
    public CollectorOrbState State;
    public bool IsEnabled;
    public bool HasTarget;
    public float PulsePhase01;
    public float CollectionFlash01;
    public long TotalCollectedUnits;
    public int DistinctMaterialsCount;
}

/// <summary>
/// Pure C# 60Hz discrete-tick state machine for the Floating Collector Orb (proto-familiar).
/// Orbits the hero, seeks nearby mined micro-voxel debris in <see cref="DetonateStructuralJointEngine"/>,
/// vacuums them up, and deposits them into the hero's unlimited materials-only
/// <see cref="MaterialBagOfHolding"/>. Zero steady-state heap allocations.
/// </summary>
public sealed class CollectorOrbFamiliarEngine
{
    public const float FixedDeltaSeconds = 1.0f / 60.0f;
    public const float DefaultPickupRadiusM = 12.0f;
    public const float DefaultCollectDistanceM = 0.75f;
    public const float DefaultVacuumPullRadiusM = 2.0f;
    public const float DefaultSeekSpeedMs = 15.0f;
    public const float DefaultOrbitRadiusM = 1.30f;
    public const float DefaultHoverHeightM = 1.45f;

    private Vector3 _position;
    private Vector3 _velocity;
    private Vector3 _targetPosition;
    private MaterialId _targetMaterial;
    private MaterialId _lastCollectedMaterial;
    private int _targetDebrisIndex = -1;
    private bool _initialized;
    private float _orbitAngleRad;
    private float _collectionFlash01;
    private OrbBondAndFilterEngine? _bondAndFilter;
    private bool _requireOrbBondForActiveAbilities;

    public bool IsEnabled { get; set; } = true;
    public float PickupRadiusM { get; set; } = DefaultPickupRadiusM;
    public CollectorOrbState State { get; private set; } = CollectorOrbState.OrbitingHero;
    public OrbBondAndFilterEngine? BondAndFilter => _bondAndFilter;
    public bool RequireOrbBondForActiveAbilities
    {
        get => _requireOrbBondForActiveAbilities;
        set => _requireOrbBondForActiveAbilities = value;
    }

    public Vector3 Position => _position;
    public Vector3 Velocity => _velocity;

    /// <summary>
    /// Big/Small chunk triage invariant: Collector Orb ONLY vacuums small micro-voxel debris chunks
    /// (&lt; 0.48m and not flagged as oversized), NEVER big detached rock/gem chunks.
    /// </summary>
    public static bool IsEligibleSmallChunk(in MicroDebrisParticle chunk) =>
        chunk.IsActive &&
        !chunk.IsOversizedBigChunk &&
        chunk.ScaleMeters < 0.48f &&
        MaterialBagOfHolding.CanAcceptMaterial(chunk.Material);

    /// <summary>
    /// Big/Small chunk triage invariant: detached rock/gem island bodies (<see cref="StructuralBody"/>)
    /// are explicitly ignored by the Collector Orb so the player can either hand-collect them via
    /// <see cref="DetonateStructuralJointEngine.TryCollectBigChunkToBag"/> or shatter them via
    /// <see cref="DetonateStructuralJointEngine.TryStrikeBigChunkToShatter"/>.
    /// </summary>
    public static bool ShouldIgnoreBigChunk(in StructuralBody body) =>
        body.IsActive && !body.IsStaticAnchor && (body.IsMinedBigChunk || body.MicroVoxelCount >= 13);

    /// <summary>
    /// Attaches the <see cref="OrbBondAndFilterEngine"/> for birth manifestation, AgeBond taming,
    /// KeepFilter material triage, and idle-tick CliffDump / DumpPortal ejection (REQ-ORB-02 &amp; REQ-ORB-03).
    /// </summary>
    public void AttachBondAndFilterEngine(OrbBondAndFilterEngine bondAndFilter, bool enforceAgeBondGate = true)
    {
        _bondAndFilter = bondAndFilter;
        _requireOrbBondForActiveAbilities = enforceAgeBondGate;
    }

    /// <summary>
    /// Tames/bonds with the birth-manifested orb at AgeBond (REQ-ORB-02).
    /// </summary>
    public bool TameOrb(OrbBondRank rank, in OrbBondAndFilterSettings settings)
    {
        _bondAndFilter ??= new OrbBondAndFilterEngine();
        return _bondAndFilter.TameOrb(rank, in settings);
    }

    /// <summary>
    /// Configures a player KeepFilter rule for a specific material (REQ-ORB-03).
    /// </summary>
    public void SetKeepFilter(MaterialId material, OrbKeepRule rule)
    {
        _bondAndFilter ??= new OrbBondAndFilterEngine();
        _bondAndFilter.SetMaterialKeepFilter(material, rule);
    }

    /// <summary>
    /// Executes the idle-tick CliffDump / DumpPortal scheduler when CPU budget is spare (REQ-ORB-03).
    /// </summary>
    public int StepCliffDumpPortal(
        ulong microTickIndex,
        Vector3 heroPosition,
        double lastSimStepMs,
        in OrbBondAndFilterSettings settings,
        Func<int, int, int, bool>? isSolidVoxel,
        MaterialBagOfHolding materialBag)
    {
        if (_bondAndFilter == null) return 0;
        return _bondAndFilter.StepCliffDumpIdleTick(microTickIndex, heroPosition, lastSimStepMs, in settings, isSolidVoxel, materialBag);
    }

    public void Reset(Vector3 heroPosition)
    {
        _position = heroPosition + new Vector3(DefaultOrbitRadiusM, DefaultHoverHeightM, 0f);
        _velocity = Vector3.Zero;
        _targetPosition = Vector3.Zero;
        _targetMaterial = MaterialId.None;
        _lastCollectedMaterial = MaterialId.None;
        _targetDebrisIndex = -1;
        _orbitAngleRad = 0f;
        _collectionFlash01 = 0f;
        _initialized = true;
        State = IsEnabled ? CollectorOrbState.OrbitingHero : CollectorOrbState.Disabled;
    }

    public void StepMicroTick(
        ulong microTickIndex,
        Vector3 heroPosition,
        DetonateStructuralJointEngine detonateEngine,
        MaterialBagOfHolding materialBag)
    {
        if (!_initialized)
            Reset(heroPosition);

        _collectionFlash01 = MathF.Max(0f, _collectionFlash01 - FixedDeltaSeconds * 3.0f);

        if (!IsEnabled)
        {
            State = CollectorOrbState.Disabled;
            _targetDebrisIndex = -1;
            _targetMaterial = MaterialId.None;
            // Gently stay near hero even when tucked/disabled
            Vector3 restTarget = heroPosition + new Vector3(0f, DefaultHoverHeightM, 0f);
            _position = Vector3.Lerp(_position, restTarget, 0.1f);
            _velocity = Vector3.Zero;
            return;
        }

        _orbitAngleRad = (microTickIndex % 3600UL) * (MathF.PI * 2.0f / 240.0f);

        // If hero teleported far away, snap orb smoothly to hero vicinity
        if (Vector3.DistanceSquared(_position, heroPosition) > 64.0f * 64.0f)
        {
            _position = heroPosition + new Vector3(DefaultOrbitRadiusM, DefaultHoverHeightM, 0f);
            _velocity = Vector3.Zero;
            _targetDebrisIndex = -1;
        }

        // Birth manifestation (REQ-ORB-02): before OrbBond/TameOrb at AgeBond, the orb manifests as
        // a seemingly useless glowing light that orbits quietly without vacuuming debris.
        bool activeAbilitiesUnlocked = !_requireOrbBondForActiveAbilities || (_bondAndFilter != null && _bondAndFilter.IsOrbBonded);

        // 1. Big/Small Triage: validate current target or acquire nearest SMALL micro-voxel debris around hero.
        // Big detached rock/gem chunks (StructuralBody / IsOversizedBigChunk) are explicitly excluded.
        bool hasValidTarget = false;
        if (activeAbilitiesUnlocked && _targetDebrisIndex >= 0 &&
            detonateEngine.TryGetActiveDebris(_targetDebrisIndex, out Vector3 currentTargetPos, out MaterialId currentMat) &&
            MaterialBagOfHolding.CanAcceptMaterial(currentMat) &&
            Vector3.DistanceSquared(currentTargetPos, heroPosition) <= PickupRadiusM * PickupRadiusM * 1.4f)
        {
            _targetPosition = currentTargetPos;
            _targetMaterial = currentMat;
            hasValidTarget = true;
        }

        if (activeAbilitiesUnlocked && !hasValidTarget)
        {
            int foundIdx = detonateEngine.FindNearestCollectibleDebris(
                heroPosition,
                PickupRadiusM,
                out Vector3 foundPos,
                out MaterialId foundMat);

            if (foundIdx >= 0)
            {
                _targetDebrisIndex = foundIdx;
                _targetPosition = foundPos;
                _targetMaterial = foundMat;
                hasValidTarget = true;
            }
            else
            {
                _targetDebrisIndex = -1;
                _targetMaterial = MaterialId.None;
            }
        }
        else if (!activeAbilitiesUnlocked)
        {
            _targetDebrisIndex = -1;
            _targetMaterial = MaterialId.None;
        }

        if (hasValidTarget)
        {
            Vector3 toTarget = _targetPosition - _position;
            float dist = toTarget.Length();

            if (dist <= DefaultCollectDistanceM)
            {
                // Vacuum-collect target + any immediate neighbors within VacuumPullRadiusM
                State = CollectorOrbState.Vacuuming;
                if (detonateEngine.TryConsumeDebris(_targetDebrisIndex, out MaterialId collectedMat, out _))
                {
                    DepositOrQueueCliffDump(collectedMat, materialBag);
                }
                _targetDebrisIndex = -1;

                // Sweep any clustered micro-voxels right next to the orb so mining bursts clear cleanly
                for (int sweep = 0; sweep < 4; sweep++)
                {
                    int extraIdx = detonateEngine.FindNearestCollectibleDebris(
                        _position,
                        DefaultVacuumPullRadiusM,
                        out _,
                        out _);
                    if (extraIdx < 0) break;
                    if (detonateEngine.TryConsumeDebris(extraIdx, out MaterialId extraMat, out _))
                    {
                        DepositOrQueueCliffDump(extraMat, materialBag);
                    }
                }
            }
            else
            {
                State = CollectorOrbState.SeekingDebris;
                Vector3 desiredVel = (toTarget / dist) * DefaultSeekSpeedMs;
                _velocity = Vector3.Lerp(_velocity, desiredVel, 0.28f);
                _position += _velocity * FixedDeltaSeconds;
            }
        }
        else
        {
            // Orbit gently around the hero's shoulder/head height with a figure-bob
            State = CollectorOrbState.OrbitingHero;
            float bobY = MathF.Sin(_orbitAngleRad * 2.0f) * 0.18f;
            Vector3 orbitOffset = new(
                MathF.Cos(_orbitAngleRad) * DefaultOrbitRadiusM,
                DefaultHoverHeightM + bobY,
                MathF.Sin(_orbitAngleRad) * DefaultOrbitRadiusM);

            Vector3 desiredPos = heroPosition + orbitOffset;
            Vector3 delta = desiredPos - _position;
            Vector3 desiredVel = delta * 5.5f;
            float speed = desiredVel.Length();
            if (speed > DefaultSeekSpeedMs)
                desiredVel = (desiredVel / speed) * DefaultSeekSpeedMs;

            _velocity = Vector3.Lerp(_velocity, desiredVel, 0.20f);
            _position += _velocity * FixedDeltaSeconds;
        }
    }

    private void DepositOrQueueCliffDump(MaterialId material, MaterialBagOfHolding materialBag)
    {
        bool stored = _bondAndFilter != null && _bondAndFilter.IsOrbBonded
            ? _bondAndFilter.ProcessCollectedMaterial(material, 1, materialBag)
            : materialBag.TryDepositMaterial(material, 1);

        if (stored)
        {
            _lastCollectedMaterial = material;
            _collectionFlash01 = 1.0f;
        }
        else if (_bondAndFilter != null && _bondAndFilter.IsOrbBonded)
        {
            // Filtered out -> queued for DumpPortal, still pulse flash softly
            _collectionFlash01 = MathF.Max(_collectionFlash01, 0.45f);
        }
    }

    public CollectorOrbSnapshot CreateSnapshot(ulong microTickIndex, MaterialBagOfHolding materialBag)
    {
        return new CollectorOrbSnapshot
        {
            Position = _position,
            Velocity = _velocity,
            TargetPosition = _targetPosition,
            TargetMaterial = _targetMaterial,
            LastCollectedMaterial = _lastCollectedMaterial,
            State = State,
            IsEnabled = IsEnabled,
            HasTarget = _targetDebrisIndex >= 0 && State != CollectorOrbState.Disabled,
            PulsePhase01 = (microTickIndex % 120UL) / 120.0f,
            CollectionFlash01 = _collectionFlash01,
            TotalCollectedUnits = materialBag.TotalMaterialUnits,
            DistinctMaterialsCount = materialBag.DistinctMaterialCount
        };
    }
}
