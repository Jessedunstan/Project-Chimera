using System;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Chimera.Core.Macro.Items;
using Chimera.Core.Macro.Materials;
using Chimera.Core.MathEngine;

namespace Chimera.Core.Possession;

/// <summary>
/// Relationship state between the player and the birth-manifested orb familiar (REQ-ORB-02).
/// </summary>
public enum OrbBondRank : byte
{
    UnbondedProtoLight = 0, // Manifests at birth as a seemingly useless floating orb of light
    BondedEqual = 1,        // Tamed/bonded at AgeBond as an equal companion
    BondedSuperior = 2      // Bonded at AgeBond acknowledging the orb as a superior First-Soul entity
}

/// <summary>
/// Coarse material groups used by player-configured keep filters (REQ-ORB-03).
/// </summary>
public enum OrbKeepCategory : byte
{
    SoilsAndSediment = 0,
    SedimentaryRock = 1,
    MetamorphicRock = 2,
    IgneousRock = 3,
    MetalsAndOres = 4,
    GemsAndSpecial = 5,
    WoodAndFlora = 6,
    OtherMaterials = 7
}

public enum OrbKeepRule : byte
{
    UseCategoryDefault = 0,
    Keep = 1,
    Dump = 2
}

/// <summary>
/// Slider-driven settings for <see cref="OrbBondAndFilterEngine"/> (Law V compliant).
/// </summary>
[StructLayout(LayoutKind.Sequential)]
public readonly struct OrbBondAndFilterSettings
{
    public readonly float AgeBond;
    public readonly int CliffDumpIdleThresholdTicks;
    public readonly int CliffDumpMaxBatch;
    public readonly float CliffDumpSearchRadiusM;
    public readonly float CliffDumpMinDropMeters;
    public readonly float IdleCpuThresholdMs;

    public OrbBondAndFilterSettings(
        float ageBond,
        int cliffDumpIdleThresholdTicks,
        int cliffDumpMaxBatch,
        float cliffDumpSearchRadiusM,
        float cliffDumpMinDropMeters,
        float idleCpuThresholdMs = 8.5f)
    {
        AgeBond = Math.Clamp(ageBond, 1.0f, 30.0f);
        CliffDumpIdleThresholdTicks = Math.Clamp(cliffDumpIdleThresholdTicks, 1, 600);
        CliffDumpMaxBatch = Math.Clamp(cliffDumpMaxBatch, 1, 64);
        CliffDumpSearchRadiusM = Math.Clamp(cliffDumpSearchRadiusM, 4.0f, 128.0f);
        CliffDumpMinDropMeters = Math.Clamp(cliffDumpMinDropMeters, 2.0f, 32.0f);
        IdleCpuThresholdMs = Math.Clamp(idleCpuThresholdMs, 1.0f, 16.0f);
    }

    public static OrbBondAndFilterSettings Default => new(16.0f, 30, 8, 32.0f, 4.0f, 8.5f);

    public static OrbBondAndFilterSettings FromBank(ContinuousParameterBank bank)
    {
        ArgumentNullException.ThrowIfNull(bank);
        return new OrbBondAndFilterSettings(
            bank.GetSliderValue(SliderId.AgeBond),
            (int)MathF.Round(bank.GetSliderValue(SliderId.OrbCliffDumpIdleThresholdTicks)),
            (int)MathF.Round(bank.GetSliderValue(SliderId.OrbCliffDumpMaxBatch)),
            bank.GetSliderValue(SliderId.OrbCliffDumpSearchRadiusM),
            bank.GetSliderValue(SliderId.OrbCliffDumpMinDropMeters));
    }
}

[StructLayout(LayoutKind.Sequential)]
public struct OrbDumpQueueEntry
{
    public MaterialId Material;
    public long Count;
}

[StructLayout(LayoutKind.Sequential)]
public struct OrbCliffEjectionEvent
{
    public MaterialId Material;
    public long Count;
    public Vector3 PortalPosition;
    public Vector3 EjectionVelocity;
    public ulong Tick;
}

[StructLayout(LayoutKind.Sequential)]
public struct OrbBondAndFilterSnapshot
{
    public OrbBondRank BondRank;
    public float CurrentAgeYears;
    public float AgeBond;
    public bool IsOrbManifested;
    public bool IsOrbBonded;
    public bool CanTameOrbNow;
    public bool ActiveAbilitiesUnlocked;
    public byte KeepCategoryMask;
    public int PendingDumpCount;
    public long TotalDumpedUnits;
    public bool IsDumpPortalOpen;
    public Vector3 PortalPosition;
    public Vector3 PortalNormal;
    public float PortalDropMeters;
    public MaterialId LastDumpedMaterial;
    public ulong LastDumpTick;
}

/// <summary>
/// Pure C# 60Hz Orb Familiar Bonding, Keep-Filter &amp; Idle-Tick Cliff-Dump Portal engine (REQ-ORB-02 &amp; REQ-ORB-03).
/// - At birth, the orb manifests as a seemingly useless floating light (<see cref="OrbBondRank.UnbondedProtoLight"/>).
/// - At <see cref="OrbBondAndFilterSettings.AgeBond"/> (16), the player tames/bonds with it as an equal or superior
///   (<see cref="TameOrb"/> / <see cref="TryOrbBond"/>), unlocking vacuuming, keep filters, cliff-dump portal, and spellcraft.
/// - Items/materials failing <see cref="KeepFilter"/> rules are buffered in a fixed unmanaged ring and ejected from a
///   cliff-facing <see cref="DumpPortal"/> strictly during low-CPU idle ticks to preserve the 60Hz frame budget.
/// Zero steady-state heap allocations; deterministic <see cref="DeterministicPrng"/>.
/// </summary>
public sealed class OrbBondAndFilterEngine
{
    public const int MaxPendingDumpQueue = 128;
    public const int MaxEjectionEvents = 64;

    private readonly OrbKeepRule[] _materialKeepRules = new OrbKeepRule[MaterialBagOfHolding.MaxMaterialSlots];
    private readonly OrbDumpQueueEntry[] _pendingDumpQueue = new OrbDumpQueueEntry[MaxPendingDumpQueue];
    private readonly OrbCliffEjectionEvent[] _ejectionEvents = new OrbCliffEjectionEvent[MaxEjectionEvents];

    private byte _keepCategoryMask = 0b1111_1111; // Keep all categories by default until player toggles filters
    private int _dumpHead;
    private int _dumpCount;
    private int _ejectHead;
    private int _ejectCount;

    private OrbBondRank _bondRank = OrbBondRank.UnbondedProtoLight;
    private float _currentAgeYears;
    private long _totalDumpedUnits;
    private MaterialId _lastDumpedMaterial;
    private ulong _lastDumpTick;
    private ulong _lastIdlePulseTick;

    private bool _isDumpPortalOpen;
    private int _portalOpenTicksRemaining;
    private Vector3 _portalPosition;
    private Vector3 _portalNormal = new(1.0f, 0.0f, 0.0f);
    private float _portalDropMeters;

    private DeterministicPrng _prng = new(0x0FB0B04DUL);

    public OrbBondRank BondRank => _bondRank;
    public bool IsOrbBonded => _bondRank != OrbBondRank.UnbondedProtoLight;
    public bool ActiveAbilitiesUnlocked => IsOrbBonded;
    public int PendingDumpCount => _dumpCount;
    public long TotalDumpedUnits => _totalDumpedUnits;

    public void Reset(ulong seed, float currentAgeYears = 0.0f, OrbBondRank initialRank = OrbBondRank.UnbondedProtoLight)
    {
        _prng = new DeterministicPrng(seed == 0 ? 0x0FB0B04DUL : seed);
        Array.Clear(_materialKeepRules, 0, _materialKeepRules.Length);
        Array.Clear(_pendingDumpQueue, 0, _pendingDumpQueue.Length);
        Array.Clear(_ejectionEvents, 0, _ejectionEvents.Length);
        _keepCategoryMask = 0b1111_1111;
        _dumpHead = 0;
        _dumpCount = 0;
        _ejectHead = 0;
        _ejectCount = 0;
        _bondRank = initialRank;
        _currentAgeYears = MathF.Max(0.0f, currentAgeYears);
        _totalDumpedUnits = 0;
        _lastDumpedMaterial = MaterialId.None;
        _lastDumpTick = 0;
        _lastIdlePulseTick = 0;
        _isDumpPortalOpen = false;
        _portalOpenTicksRemaining = 0;
        _portalPosition = Vector3.Zero;
        _portalNormal = new Vector3(1.0f, 0.0f, 0.0f);
        _portalDropMeters = 0.0f;
    }

    public void SyncAge(float ageYears)
    {
        _currentAgeYears = MathF.Max(0.0f, ageYears);
    }

    /// <summary>
    /// Attempts to tame/bond with the birth orb at or after <see cref="OrbBondAndFilterSettings.AgeBond"/> (REQ-ORB-02).
    /// </summary>
    public bool TameOrb(OrbBondRank targetRank, in OrbBondAndFilterSettings settings)
    {
        if (targetRank == OrbBondRank.UnbondedProtoLight) return false;
        if (_currentAgeYears + 1e-4f < settings.AgeBond) return false;
        _bondRank = targetRank;
        return true;
    }

    /// <summary>Alias matching REQ-ORB-02 contract terminology.</summary>
    public bool TryOrbBond(bool asSuperior, in OrbBondAndFilterSettings settings) =>
        TameOrb(asSuperior ? OrbBondRank.BondedSuperior : OrbBondRank.BondedEqual, in settings);

    public void SetCategoryKeepFilter(OrbKeepCategory category, bool keep)
    {
        int bit = 1 << (int)category;
        if (keep) _keepCategoryMask = (byte)(_keepCategoryMask | bit);
        else _keepCategoryMask = (byte)(_keepCategoryMask & ~bit);
    }

    public bool IsCategoryKept(OrbKeepCategory category) =>
        (_keepCategoryMask & (1 << (int)category)) != 0;

    public void SetMaterialKeepFilter(MaterialId material, OrbKeepRule rule)
    {
        int idx = (int)material;
        if ((uint)idx >= MaterialBagOfHolding.MaxMaterialSlots) return;
        _materialKeepRules[idx] = rule;
    }

    public OrbKeepRule GetMaterialKeepFilter(MaterialId material)
    {
        int idx = (int)material;
        if ((uint)idx >= MaterialBagOfHolding.MaxMaterialSlots) return OrbKeepRule.UseCategoryDefault;
        return _materialKeepRules[idx];
    }

    /// <summary>
    /// Evaluates whether <paramref name="material"/> passes the player-configured <see cref="KeepFilter"/>.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool PassesKeepFilter(MaterialId material)
    {
        int idx = (int)material;
        if (idx <= 0 || idx >= MaterialBagOfHolding.MaxMaterialSlots) return false;

        OrbKeepRule explicitRule = _materialKeepRules[idx];
        if (explicitRule == OrbKeepRule.Keep) return true;
        if (explicitRule == OrbKeepRule.Dump) return false;

        return IsCategoryKept(ClassifyMaterial(material));
    }

    /// <summary>
    /// Routes a collected material through the player's <see cref="KeepFilter"/>:
    /// passing items enter <paramref name="bag"/>; failing items queue for idle-tick <see cref="DumpPortal"/> ejection.
    /// Returns true if stored in bag, false if routed to cliff-dump queue (or if unbonded).
    /// </summary>
    public bool ProcessCollectedMaterial(MaterialId material, long count, MaterialBagOfHolding bag)
    {
        if (!IsOrbBonded || count <= 0 || !MaterialBagOfHolding.CanAcceptMaterial(material))
            return false;

        if (PassesKeepFilter(material))
        {
            return bag.TryDepositMaterial(material, count);
        }

        EnqueueForCliffDump(material, count);
        return false;
    }

    /// <summary>
    /// Sweeps existing <paramref name="bag"/> entries that now fail updated keep filters into the dump queue
    /// (up to <paramref name="maxTransferKinds"/> per call to stay bounded and zero-alloc).
    /// </summary>
    public int PurgeFilteredBagEntriesToDumpQueue(MaterialBagOfHolding bag, int maxTransferKinds = 8)
    {
        if (!IsOrbBonded || bag.IsEmpty) return 0;

        int transferred = 0;
        for (int i = 1; i < MaterialBagOfHolding.MaxMaterialSlots && transferred < maxTransferKinds; i++)
        {
            MaterialId mat = (MaterialId)i;
            if (PassesKeepFilter(mat)) continue;

            long count = bag.GetCount(mat);
            if (count <= 0) continue;

            if (bag.TryWithdrawMaterial(mat, count))
            {
                EnqueueForCliffDump(mat, count);
                transferred++;
            }
        }
        return transferred;
    }

    /// <summary>
    /// Idle-tick Cliff-Dump Portal scheduler (REQ-ORB-03).
    /// Only opens/ejects when bonded, dump queue is non-empty, cooldown interval elapsed,
    /// and <paramref name="lastSimStepMs"/> indicates spare CPU headroom below <see cref="OrbBondAndFilterSettings.IdleCpuThresholdMs"/>.
    /// </summary>
    public int StepCliffDumpIdleTick(
        ulong microTickIndex,
        Vector3 heroPosition,
        double lastSimStepMs,
        in OrbBondAndFilterSettings settings,
        Func<int, int, int, bool>? isSolidVoxel,
        MaterialBagOfHolding? bag = null)
    {
        if (_portalOpenTicksRemaining > 0)
        {
            _portalOpenTicksRemaining--;
            if (_portalOpenTicksRemaining == 0)
                _isDumpPortalOpen = false;
        }

        if (!IsOrbBonded) return 0;

        // Opportunistically drain bag items that fail newly toggled filters during idle CPU ticks
        bool isCpuIdle = lastSimStepMs <= settings.IdleCpuThresholdMs;
        if (!isCpuIdle) return 0;

        if (bag != null && _dumpCount < MaxPendingDumpQueue / 2 && (microTickIndex % 15UL) == 0UL)
        {
            PurgeFilteredBagEntriesToDumpQueue(bag, maxTransferKinds: 2);
        }

        if (_dumpCount == 0) return 0;
        if (microTickIndex < _lastIdlePulseTick + (ulong)settings.CliffDumpIdleThresholdTicks)
            return 0;

        if (!TryLocateCliffDumpPortal(heroPosition, in settings, isSolidVoxel, out Vector3 portalPos, out Vector3 portalNormal, out float dropMeters))
            return 0;

        _lastIdlePulseTick = microTickIndex;
        _isDumpPortalOpen = true;
        _portalOpenTicksRemaining = Math.Max(45, settings.CliffDumpIdleThresholdTicks);
        _portalPosition = portalPos;
        _portalNormal = portalNormal;
        _portalDropMeters = dropMeters;

        int ejected = 0;
        int batchLimit = settings.CliffDumpMaxBatch;
        while (ejected < batchLimit && _dumpCount > 0)
        {
            OrbDumpQueueEntry entry = DequeuePendingDump();
            _totalDumpedUnits += entry.Count;
            _lastDumpedMaterial = entry.Material;
            _lastDumpTick = microTickIndex;

            float lateralJitter = (_prng.NextFloat01() - 0.5f) * 1.8f;
            Vector3 tangent = new(-portalNormal.Z, 0.0f, portalNormal.X);
            Vector3 ejectVel = portalNormal * 4.5f + tangent * lateralJitter + new Vector3(0.0f, 1.4f, 0.0f);

            PushEjectionEvent(new OrbCliffEjectionEvent
            {
                Material = entry.Material,
                Count = entry.Count,
                PortalPosition = portalPos,
                EjectionVelocity = ejectVel,
                Tick = microTickIndex
            });
            ejected++;
        }

        return ejected;
    }

    public bool TryDequeueEjectionEvent(out OrbCliffEjectionEvent evt)
    {
        if (_ejectCount <= 0)
        {
            evt = default;
            return false;
        }
        evt = _ejectionEvents[_ejectHead];
        _ejectHead = (_ejectHead + 1) % MaxEjectionEvents;
        _ejectCount--;
        return true;
    }

    public OrbBondAndFilterSnapshot CreateSnapshot(in OrbBondAndFilterSettings settings)
    {
        return new OrbBondAndFilterSnapshot
        {
            BondRank = _bondRank,
            CurrentAgeYears = _currentAgeYears,
            AgeBond = settings.AgeBond,
            IsOrbManifested = true,
            IsOrbBonded = IsOrbBonded,
            CanTameOrbNow = !IsOrbBonded && (_currentAgeYears + 1e-4f >= settings.AgeBond),
            ActiveAbilitiesUnlocked = ActiveAbilitiesUnlocked,
            KeepCategoryMask = _keepCategoryMask,
            PendingDumpCount = _dumpCount,
            TotalDumpedUnits = _totalDumpedUnits,
            IsDumpPortalOpen = _isDumpPortalOpen,
            PortalPosition = _portalPosition,
            PortalNormal = _portalNormal,
            PortalDropMeters = _portalDropMeters,
            LastDumpedMaterial = _lastDumpedMaterial,
            LastDumpTick = _lastDumpTick
        };
    }

    /// <summary>
    /// Scans deterministically around <paramref name="heroPosition"/> for an actual cliff drop-off
    /// (solid ledge backing + open air column descending at least <see cref="OrbBondAndFilterSettings.CliffDumpMinDropMeters"/>).
    /// </summary>
    private bool TryLocateCliffDumpPortal(
        Vector3 heroPosition,
        in OrbBondAndFilterSettings settings,
        Func<int, int, int, bool>? isSolidVoxel,
        out Vector3 portalPos,
        out Vector3 portalNormal,
        out float dropMeters)
    {
        int hx = (int)MathF.Floor(heroPosition.X);
        int hy = (int)MathF.Floor(heroPosition.Y);
        int hz = (int)MathF.Floor(heroPosition.Z);

        if (isSolidVoxel == null)
        {
            float angle = _prng.NextFloat01() * MathF.PI * 2.0f;
            Vector3 dir = new(MathF.Cos(angle), 0.0f, MathF.Sin(angle));
            float dist = MathF.Min(settings.CliffDumpSearchRadiusM * 0.5f, 10.0f);
            portalPos = heroPosition + dir * dist + new Vector3(0.0f, 1.5f, 0.0f);
            portalNormal = dir;
            dropMeters = settings.CliffDumpMinDropMeters;
            return true;
        }

        int minDrop = Math.Max(2, (int)MathF.Ceiling(settings.CliffDumpMinDropMeters));
        int maxR = Math.Max(4, (int)MathF.Floor(settings.CliffDumpSearchRadiusM));
        int startRay = _prng.Next(8);

        for (int rayOffset = 0; rayOffset < 8; rayOffset++)
        {
            int ray = (startRay + rayOffset) & 7;
            float angle = ray * (MathF.PI * 0.25f);
            float dx = MathF.Cos(angle);
            float dz = MathF.Sin(angle);

            for (int r = 4; r <= maxR; r += 2)
            {
                int cx = hx + (int)MathF.Round(dx * r);
                int cz = hz + (int)MathF.Round(dz * r);

                // Check around hero vertical band for a cliff ledge transition: solid behind, open drop ahead
                for (int dy = 4; dy >= -4; dy -= 2)
                {
                    int py = hy + dy;
                    if (isSolidVoxel(cx, py, cz)) continue;

                    int backX = cx - (int)MathF.Round(dx);
                    int backZ = cz - (int)MathF.Round(dz);
                    bool hasLedgeBehind = isSolidVoxel(backX, py - 1, backZ) || isSolidVoxel(backX, py, backZ);
                    if (!hasLedgeBehind) continue;

                    int airDrop = 0;
                    for (int down = 1; down <= minDrop + 4; down++)
                    {
                        if (isSolidVoxel(cx, py - down, cz)) break;
                        airDrop++;
                    }

                    if (airDrop >= minDrop)
                    {
                        portalPos = new Vector3(cx + 0.5f, py + 1.1f, cz + 0.5f);
                        portalNormal = Vector3.Normalize(new Vector3(dx, 0.0f, dz));
                        dropMeters = airDrop;
                        return true;
                    }
                }
            }
        }

        // Fallback when hero is on flat terrain without an immediate cliff inside search radius:
        // open an elevated sky-rift portal at search edge facing away from hero.
        float fallbackAngle = _prng.NextFloat01() * MathF.PI * 2.0f;
        Vector3 fallbackDir = new(MathF.Cos(fallbackAngle), 0.0f, MathF.Sin(fallbackAngle));
        portalPos = heroPosition + fallbackDir * MathF.Min(12.0f, settings.CliffDumpSearchRadiusM * 0.5f) + new Vector3(0.0f, 3.0f, 0.0f);
        portalNormal = fallbackDir;
        dropMeters = settings.CliffDumpMinDropMeters;
        return true;
    }

    private void EnqueueForCliffDump(MaterialId material, long count)
    {
        // Merge with matching tail entry if already queued to avoid unnecessary queue churn
        for (int i = 0; i < _dumpCount; i++)
        {
            int slot = (_dumpHead + i) % MaxPendingDumpQueue;
            if (_pendingDumpQueue[slot].Material == material)
            {
                _pendingDumpQueue[slot].Count += count;
                return;
            }
        }

        if (_dumpCount == MaxPendingDumpQueue)
        {
            // Drop oldest entry if saturated
            _dumpHead = (_dumpHead + 1) % MaxPendingDumpQueue;
            _dumpCount--;
        }

        int tail = (_dumpHead + _dumpCount) % MaxPendingDumpQueue;
        _pendingDumpQueue[tail] = new OrbDumpQueueEntry { Material = material, Count = count };
        _dumpCount++;
    }

    private OrbDumpQueueEntry DequeuePendingDump()
    {
        OrbDumpQueueEntry entry = _pendingDumpQueue[_dumpHead];
        _dumpHead = (_dumpHead + 1) % MaxPendingDumpQueue;
        _dumpCount--;
        return entry;
    }

    private void PushEjectionEvent(in OrbCliffEjectionEvent evt)
    {
        if (_ejectCount == MaxEjectionEvents)
        {
            _ejectHead = (_ejectHead + 1) % MaxEjectionEvents;
            _ejectCount--;
        }
        int tail = (_ejectHead + _ejectCount) % MaxEjectionEvents;
        _ejectionEvents[tail] = evt;
        _ejectCount++;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static OrbKeepCategory ClassifyMaterial(MaterialId material)
    {
        ushort id = (ushort)material;
        if (id >= 1 && id <= 49) return OrbKeepCategory.SoilsAndSediment;
        if (id >= 50 && id <= 99) return OrbKeepCategory.SedimentaryRock;
        if (id >= 100 && id <= 149) return OrbKeepCategory.MetamorphicRock;
        if (id >= 150 && id <= 249) return OrbKeepCategory.IgneousRock;
        if (id >= 250 && id <= 349) return OrbKeepCategory.MetalsAndOres;
        if (id >= 350 && id <= 449) return OrbKeepCategory.GemsAndSpecial;
        if (id >= 450 && id <= 499) return OrbKeepCategory.WoodAndFlora;
        return OrbKeepCategory.OtherMaterials;
    }
}
