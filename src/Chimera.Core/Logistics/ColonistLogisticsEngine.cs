using System;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Threading;
using Chimera.Core.Ecology;
using Chimera.Core.Macro.Architecture;
using Chimera.Core.Macro.Flora;
using Chimera.Core.Macro.Geology;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Presentation;
using Chimera.Core.Voxels;

namespace Chimera.Core.Logistics;

/// <summary>
/// Action targets scored via continuous somatic utility gradient descent (Phase 10 Pillar III).
/// </summary>
public enum ColonistUtilityAction : byte
{
    Idle = 0,
    EatRation = 1,
    DrinkWater = 2,
    RestInBed = 3,
    CraftAtWorkshop = 4,
    SocializeAtTavern = 5,
    HaulStockpilePayload = 6,
    ForageFood = 7
}

/// <summary>
/// Unmanaged 32-byte continuous somatic need tensor for a Dwarf / Colonist (DF Standard).
/// Replaces brittle hierarchical finite state machines with continuous utility gradient descent.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct ColonistSomaticTensor
{
    public float Hunger;           // [0, 1]: 0 = Sated, 1 = Starving
    public float Thirst;           // [0, 1]: 0 = Quenched, 1 = Dehydrated
    public float Fatigue;          // [0, 1]: 0 = Energized, 1 = Exhausted
    public float CognitiveStress;  // [0, 1]: 0 = Joyous, 1 = Tantrum / Meltdown
    public float CraftAffiliation; // [0, 1]: Yearning for smithing / sculpting
    public float SocialBonding;    // [0, 1]: Desire for tavern storytelling
    public float MoraleMomentum;   // [-1, 1]: Continuous mood velocity (cache-line 32B alignment)
    public ushort CurrentJobId;    // Active job reservation ID (0 = none)
    public ushort ReservedBinId;   // Reserved stockpile slot index (0xFFFF = none)

    public static ColonistSomaticTensor CreateHealthy() => new()
    {
        Hunger = 0.12f,
        Thirst = 0.15f,
        Fatigue = 0.10f,
        CognitiveStress = 0.08f,
        CraftAffiliation = 0.65f,
        SocialBonding = 0.35f,
        CurrentJobId = 0,
        ReservedBinId = ushort.MaxValue
    };
}

/// <summary>
/// Physical carried payload buffer enforcing conservation of mass (no teleporting inventory).
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct HaulPayloadRecord
{
    public float CarriedMassKg;
    public ushort MaterialCode;
    public ushort SourceBinId;
    public ushort TargetBinId;
    public byte TransportAssistMode; // 0 = BareHands (mu=0.60), 1 = Wheelbarrow (mu=0.05), 2 = Minecart (mu=0.015)
    public byte ActiveFlag;

    public bool IsCarrying => ActiveFlag != 0 && CarriedMassKg > 0.001f;
}

/// <summary>
/// Unmanaged colonist spatial & logistics record for contiguous cache-friendly 60Hz ticking.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct ColonistLogisticsRecord
{
    public Vector3 Position;
    public Vector3 TargetPosition;
    public float BodyMassKg;
    public float BaseWalkSpeedMps;
    public float EffectiveWalkSpeedMps;
    public ColonistSomaticTensor Somatic;
    public HaulPayloadRecord Payload;
    public ColonistUtilityAction ActiveAction;
    public float ActiveUtilityScore;
}

/// <summary>
/// Lock-free atomic bitmask stockpile reservation pool.
/// Prevents race conditions where two colonists claim the same ration or ore chunk simultaneously.
/// Zero steady-state heap allocations.
/// </summary>
public sealed class StockpileReservationPool
{
    private readonly ulong[] _occupancyMasks;
    private readonly int _capacity;

    public int Capacity => _capacity;

    public StockpileReservationPool(int capacity = 256)
    {
        _capacity = Math.Max(64, capacity);
        int wordCount = (_capacity + 63) / 64;
        _occupancyMasks = new ulong[wordCount];
    }

    /// <summary>
    /// Atomically reserves a specific stockpile bin via lock-free CAS.
    /// Returns true if this caller won exclusive ownership; false if already reserved.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool TryReserveBin(int binIndex)
    {
        if ((uint)binIndex >= (uint)_capacity) return false;

        int wordIdx = binIndex >> 6;
        ulong bit = 1UL << (binIndex & 63);

        while (true)
        {
            ulong current = Volatile.Read(ref _occupancyMasks[wordIdx]);
            if ((current & bit) != 0UL)
            {
                return false; // Already reserved by another colonist
            }

            ulong desired = current | bit;
            if (Interlocked.CompareExchange(ref _occupancyMasks[wordIdx], desired, current) == current)
            {
                return true;
            }
        }
    }

    /// <summary>
    /// Atomically claims the first free stockpile bin in [0, maxCount). Returns ushort.MaxValue if none are free.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ushort TryReserveAnyFreeBin(int maxCount)
    {
        int limit = Math.Min(_capacity, Math.Max(0, maxCount));
        if (limit <= 0) return ushort.MaxValue;

        for (int w = 0; w < _occupancyMasks.Length; w++)
        {
            if ((w << 6) >= limit) break;
            while (true)
            {
                ulong current = Volatile.Read(ref _occupancyMasks[w]);
                ulong freeBits = ~current;
                if (freeBits == 0UL) break;

                int bitOffset = BitOperations.TrailingZeroCount(freeBits);
                int binIndex = (w << 6) + bitOffset;
                if (binIndex >= limit) return ushort.MaxValue;

                ulong desired = current | (1UL << bitOffset);
                if (Interlocked.CompareExchange(ref _occupancyMasks[w], desired, current) == current)
                {
                    return (ushort)binIndex;
                }
            }
        }

        return ushort.MaxValue;
    }

    /// <summary>
    /// Atomically claims the first free stockpile bin in the pool. Returns ushort.MaxValue if full.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ushort TryReserveAnyFreeBin() => TryReserveAnyFreeBin(_capacity);

    /// <summary>
    /// Atomically releases a previously reserved stockpile bin.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void ReleaseBin(int binIndex)
    {
        if ((uint)binIndex >= (uint)_capacity) return;

        int wordIdx = binIndex >> 6;
        ulong clearMask = ~(1UL << (binIndex & 63));

        while (true)
        {
            ulong current = Volatile.Read(ref _occupancyMasks[wordIdx]);
            ulong desired = current & clearMask;
            if (Interlocked.CompareExchange(ref _occupancyMasks[wordIdx], desired, current) == current)
            {
                return;
            }
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool IsReserved(int binIndex)
    {
        if ((uint)binIndex >= (uint)_capacity) return false;
        return (Volatile.Read(ref _occupancyMasks[binIndex >> 6]) & (1UL << (binIndex & 63))) != 0UL;
    }

    public int CountReserved()
    {
        int total = 0;
        for (int i = 0; i < _occupancyMasks.Length; i++)
        {
            total += BitOperations.PopCount(Volatile.Read(ref _occupancyMasks[i]));
        }
        return total;
    }
}

/// <summary>
/// Phase 10 Pillar III: High-throughput Dwarf Fortress Colonist Logistics & Somatic Utility Engine.
/// Evaluates continuous utility gradient descent (U = sum(w_k * S_k^2) - lambda * D_travel),
/// kinematic mass burden locomotion dampening (SliderId.LocomotionMass), and lock-free atomic
/// stockpile reservations across up to 256+ concurrent colonists with 0-byte GC allocation.
/// </summary>
public sealed class ColonistLogisticsEngine
{
    public const float DiscreteDt = 1.0f / 60.0f;
    public const float DragFrictionCoeff = 0.60f;
    public const float WheelbarrowRollFrictionCoeff = 0.05f;
    public const float MinecartRailFrictionCoeff = 0.015f;

    private readonly ColonistLogisticsRecord[] _colonists;
    private readonly StockpileReservationPool _stockpilePool;
    private readonly StockpileReservationPool _bedPool;
    private readonly ushort[] _claimedBedId;
    private readonly int _count;
    private int _discoveredWorldBeds;

    // Recipe 8 (SIMD Acceleration): Contiguous SoA scratch lanes for AVX2/SSE2 Vector<float> evaluation (0B GC)
    private readonly float[] _soaHunger;
    private readonly float[] _soaThirst;
    private readonly float[] _soaFatigue;
    private readonly float[] _soaDistEat;
    private readonly float[] _soaDistDrink;
    private readonly float[] _soaDistRest;
    private readonly float[] _soaUtilEat;
    private readonly float[] _soaUtilDrink;
    private readonly float[] _soaUtilRest;
    private readonly float[] _socialSeekBias;
    private readonly float[] _taskOutputDelta;
    private readonly float[] _tavernSocialDelta;
    private readonly byte[] _mealTicksRemaining;
    private readonly byte[] _forageTicksAccumulated;

    // Shared settlement landmarks (derived procedurally from world seed / shelter coordinates)
    public Vector3 DiningStockpilePos { get; set; }
    public Vector3 WellWaterPos { get; set; }
    public Vector3 DormitoryPos { get; set; }
    public Vector3 WorkshopPos { get; set; }
    public Vector3 TavernPos { get; set; }
    public Vector3 OreStockpilePos { get; set; }
    public Vector3 ForageGroundsPos { get; set; }

    public int ColonistCount => _count;
    public StockpileReservationPool StockpilePool => _stockpilePool;
    public StockpileReservationPool BedPool => _bedPool;
    public int ClaimedBedCount => _bedPool.CountReserved();
    public IVoxelVolume? WorldVolume { get; set; }
    public GeologicalStratigraphyGenerator? Stratigraphy { get; set; }
    public ConstructionMaterialStockpile? ColonyStockpile { get; set; }
    public CavernFloraSimEngine? FloraEngine { get; set; }
    public int DormitoryBedCount { get; set; }
    public int FoodStoreUnits { get; private set; }

    private float _daylight01 = 1.0f;
    private bool _hasExternalDaylightOverride;

    public float Daylight01
    {
        get => _daylight01;
        set
        {
            _daylight01 = Math.Clamp(value, 0.0f, 1.0f);
            _hasExternalDaylightOverride = true;
        }
    }

    public void ClearDaylightOverride() => _hasExternalDaylightOverride = false;
    public int TotalFoodConsumed { get; private set; }
    public int TotalForagedUnits { get; private set; }

    /// <summary>Total real food units available across the attached <see cref="ColonyStockpile"/> and local pantry buffer.</summary>
    public int AvailableFoodUnits => FoodStoreUnits + GetStockpileFoodUnits();

    public void RestockFood(int units)
    {
        if (units > 0) FoodStoreUnits += units;
    }

    /// <summary>Withdraws up to <paramref name="maxUnits"/> real food units from the stockpile/pantry. Returns actual units withdrawn.</summary>
    public int WithdrawFoodUnits(int maxUnits)
    {
        if (maxUnits <= 0) return 0;
        int withdrawn = 0;
        if (ColonyStockpile != null && !ColonyStockpile.IsUnlimited)
        {
            withdrawn += ColonyStockpile.Withdraw(MaterialId.FloraPlumpHelmet, maxUnits - withdrawn);
            if (withdrawn < maxUnits) withdrawn += ColonyStockpile.Withdraw(MaterialId.FloraCaveWheat, maxUnits - withdrawn);
            if (withdrawn < maxUnits) withdrawn += ColonyStockpile.Withdraw(MaterialId.FloraSporeCap, maxUnits - withdrawn);
        }

        if (withdrawn < maxUnits && FoodStoreUnits > 0)
        {
            int localTake = Math.Min(FoodStoreUnits, maxUnits - withdrawn);
            FoodStoreUnits -= localTake;
            withdrawn += localTake;
        }
        return withdrawn;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private int GetStockpileFoodUnits()
    {
        if (ColonyStockpile == null || ColonyStockpile.IsUnlimited) return 0;
        return ColonyStockpile.GetUnits(MaterialId.FloraPlumpHelmet)
             + ColonyStockpile.GetUnits(MaterialId.FloraCaveWheat)
             + ColonyStockpile.GetUnits(MaterialId.FloraSporeCap);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private bool TryConsumeOneFoodUnit()
    {
        if (WithdrawFoodUnits(1) == 1)
        {
            TotalFoodConsumed++;
            return true;
        }
        return false;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void DepositForagedSurplus(int units)
    {
        if (units <= 0) return;
        if (ColonyStockpile != null && !ColonyStockpile.IsUnlimited)
        {
            ColonyStockpile.Deposit(MaterialId.FloraPlumpHelmet, units);
        }
        else
        {
            FoodStoreUnits += units;
        }
    }

    public ColonistLogisticsEngine(int colonistCount = 256, int stockpileCapacity = 256)
    {
        _count = Math.Max(1, colonistCount);
        _colonists = new ColonistLogisticsRecord[_count];
        _stockpilePool = new StockpileReservationPool(Math.Max(stockpileCapacity, _count));
        _bedPool = new StockpileReservationPool(Math.Max(64, _count));
        _claimedBedId = new ushort[_count];
        Array.Fill(_claimedBedId, ushort.MaxValue);

        _soaHunger = new float[_count];
        _soaThirst = new float[_count];
        _soaFatigue = new float[_count];
        _soaDistEat = new float[_count];
        _soaDistDrink = new float[_count];
        _soaDistRest = new float[_count];
        _soaUtilEat = new float[_count];
        _soaUtilDrink = new float[_count];
        _soaUtilRest = new float[_count];
        _socialSeekBias = new float[_count];
        _taskOutputDelta = new float[_count];
        _tavernSocialDelta = new float[_count];
        _mealTicksRemaining = new byte[_count];
        _forageTicksAccumulated = new byte[_count];
        DormitoryBedCount = 0;

        DiningStockpilePos = new Vector3(12f, 60f, 12f);
        WellWaterPos = new Vector3(20f, 60f, 10f);
        DormitoryPos = new Vector3(8f, 60f, 22f);
        WorkshopPos = new Vector3(28f, 60f, 18f);
        TavernPos = new Vector3(16f, 60f, 26f);
        OreStockpilePos = new Vector3(34f, 60f, 12f);
        ForageGroundsPos = new Vector3(-4f, 60f, -2f);

        for (int i = 0; i < _count; i++)
        {
            float angle = i * 2.3999632f; // Golden angle deterministic spiral distribution
            float radius = 2.0f + (i % 16) * 1.25f;
            _colonists[i] = new ColonistLogisticsRecord
            {
                Position = new Vector3(16f + MathF.Cos(angle) * radius, 60f, 16f + MathF.Sin(angle) * radius),
                TargetPosition = WorkshopPos,
                BodyMassKg = 75.0f + (i % 7) * 4.0f,
                BaseWalkSpeedMps = 4.2f,
                EffectiveWalkSpeedMps = 4.2f,
                Somatic = ColonistSomaticTensor.CreateHealthy(),
                Payload = default,
                ActiveAction = ColonistUtilityAction.CraftAtWorkshop,
                ActiveUtilityScore = 0.25f
            };
            // Deterministic varied initial needs so colonists immediately exhibit diverse autonomous behavior
            _colonists[i].Somatic.Hunger = 0.10f + ((i * 13) % 70) * 0.01f;
            _colonists[i].Somatic.Thirst = 0.10f + ((i * 17) % 65) * 0.01f;
            _colonists[i].Somatic.Fatigue = 0.08f + ((i * 23) % 60) * 0.01f;
            _colonists[i].Somatic.CraftAffiliation = 0.35f + ((i * 11) % 60) * 0.01f;
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ushort GetClaimedBedSlot(int colonistIndex) =>
        (uint)colonistIndex < (uint)_count ? _claimedBedId[colonistIndex] : ushort.MaxValue;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ref ColonistLogisticsRecord GetColonist(int index) => ref _colonists[index];

    /// <summary>
    /// Reads the world-space position of colonist <paramref name="index"/> without exposing a mutable record ref (0B GC).
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool TryGetColonistPosition(int index, out Vector3 position)
    {
        if ((uint)index >= (uint)_count)
        {
            position = Vector3.Zero;
            return false;
        }

        position = _colonists[index].Position;
        return true;
    }

    /// <summary>
    /// Applies bounded visceral morale momentum and cognitive stress deltas to colonist <paramref name="index"/> (0B GC).
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void AddMoraleAndStress(int index, float moraleMomentumDelta, float cognitiveStressDelta)
    {
        if ((uint)index >= (uint)_count)
        {
            return;
        }

        ref var somatic = ref _colonists[index].Somatic;
        somatic.MoraleMomentum = Math.Clamp(somatic.MoraleMomentum + moraleMomentumDelta, -1.0f, 1.0f);
        somatic.CognitiveStress = Math.Clamp(somatic.CognitiveStress + cognitiveStressDelta, 0.0f, 1.0f);
    }

    /// <summary>
    /// Sets the emergent social/culture-seeking utility bias for a colonist (0 = baseline, &gt; 0 biases toward <see cref="ColonistUtilityAction.SocializeAtTavern"/>).
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void SetSocialSeekBias(int index, float bias)
    {
        if ((uint)index < (uint)_count)
        {
            _socialSeekBias[index] = Math.Clamp(bias, 0.0f, 1.5f);
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public float GetSocialSeekBias(int index) => (uint)index < (uint)_count ? _socialSeekBias[index] : 0.0f;

    /// <summary>
    /// Atomically reads and clears accumulated productive task output for <paramref name="index"/> since the last poll (0B GC).
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public float ConsumeTaskOutputDelta(int index)
    {
        if ((uint)index >= (uint)_count) return 0.0f;
        float val = _taskOutputDelta[index];
        _taskOutputDelta[index] = 0.0f;
        return val;
    }

    /// <summary>
    /// Atomically reads and clears accumulated tavern socializing ticks/progress for <paramref name="index"/> since the last poll (0B GC).
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public float ConsumeTavernSocialDelta(int index)
    {
        if ((uint)index >= (uint)_count) return 0.0f;
        float val = _tavernSocialDelta[index];
        _tavernSocialDelta[index] = 0.0f;
        return val;
    }

    /// <summary>
    /// Re-anchors all settlement landmarks and colonist starting positions around <paramref name="settlementCenter"/>
    /// so colonists physically inhabit and haul across the active procedural shelter settlement.
    /// </summary>
    public void ReanchorSettlement(Vector3 settlementCenter)
    {
        DiningStockpilePos = settlementCenter + new Vector3(-4f, 0f, -4f);
        WellWaterPos = settlementCenter + new Vector3(4f, 0f, -6f);
        DormitoryPos = settlementCenter + new Vector3(-8f, 0f, 6f);
        WorkshopPos = settlementCenter + new Vector3(12f, 0f, 2f);
        TavernPos = settlementCenter + new Vector3(0f, 0f, 10f);
        OreStockpilePos = settlementCenter + new Vector3(18f, 0f, -4f);
        ForageGroundsPos = settlementCenter + new Vector3(-16f, 0f, -14f);

        for (int i = 0; i < _count; i++)
        {
            float angle = i * 2.3999632f;
            float radius = 3.5f + (i % 16) * 1.45f;
            _colonists[i].Position = new Vector3(
                settlementCenter.X + MathF.Cos(angle) * radius,
                settlementCenter.Y,
                settlementCenter.Z + MathF.Sin(angle) * radius);
            _colonists[i].TargetPosition = WorkshopPos;
        }
    }

    /// <summary>
    /// Wave 2 Recipe 8: Projects active colonist transforms, facing yaw, somatic action, and physical
    /// haul payload states into <paramref name="dest"/> for DoubleBufferedSnapshot presentation (0B GC).
    /// </summary>
    public int ProjectRenderStates(
        Span<ColonistRenderState> dest,
        GeologicalStratigraphyGenerator? stratigraphy = null)
        => ProjectRenderStates(dest, stratigraphy ?? Stratigraphy, WorldVolume);

    /// <summary>
    /// Wave 2 Recipe 8: Projects active colonist transforms using optional <see cref="IVoxelVolume"/> solid
    /// surfaces (falling back to <paramref name="stratigraphy"/> when unloaded) with 0B steady-state GC.
    /// </summary>
    public int ProjectRenderStates(
        Span<ColonistRenderState> dest,
        GeologicalStratigraphyGenerator? stratigraphy,
        IVoxelVolume? world)
    {
        int n = Math.Min(_count, dest.Length);
        for (int i = 0; i < n; i++)
        {
            ref readonly var col = ref _colonists[i];
            Vector3 pos = col.Position;
            if (world != null && TrySampleVoxelSurfaceY(world, pos.X, pos.Z, pos.Y, out float voxelSurfaceY))
            {
                pos.Y = voxelSurfaceY + 0.02f;
            }
            else if (stratigraphy != null)
            {
                pos.Y = stratigraphy.GetContinuousSurfaceElevation(pos.X, pos.Z) + 0.02f;
            }

            Vector3 delta = col.TargetPosition - col.Position;
            float yaw = (delta.X * delta.X + delta.Z * delta.Z) > 1e-4f
                ? MathF.Atan2(delta.X, delta.Z)
                : 0.0f;

            dest[i] = new ColonistRenderState(
                ColonistId: i,
                Position: pos,
                YawRad: yaw,
                ActiveAction: (byte)col.ActiveAction,
                EffectiveWalkSpeedMps: col.EffectiveWalkSpeedMps,
                CarriedMassKg: col.Payload.CarriedMassKg,
                TransportAssistMode: col.Payload.TransportAssistMode,
                IsCarrying: col.Payload.IsCarrying);
        }

        return n;
    }

    /// <summary>
    /// Computes physical locomotion speed under carried mass burden (SliderId.LocomotionMass).
    /// Wheelbarrows (mu=0.05) and minecarts (mu=0.015) decouple carried mass from pedestrian slowdown.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float EvaluateEffectiveWalkSpeed(float baseSpeedMps, float bodyMassKg, in HaulPayloadRecord payload)
    {
        float safeBody = MathF.Max(20.0f, bodyMassKg);
        if (!payload.IsCarrying)
        {
            return baseSpeedMps;
        }

        float frictionScale = payload.TransportAssistMode switch
        {
            1 => WheelbarrowRollFrictionCoeff / DragFrictionCoeff,
            2 => MinecartRailFrictionCoeff / DragFrictionCoeff,
            _ => 1.0f
        };

        float effectiveCarriedMass = payload.CarriedMassKg * frictionScale;
        return baseSpeedMps * (safeBody / (safeBody + effectiveCarriedMass));
    }

    /// <summary>
    /// Evaluates continuous utility score U = w * S^2 - lambda * D_travel.
    /// Urgency squaring ensures critical survival needs smoothly override routine hauling.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float EvaluateActionUtility(float somaticNeed01, float weight, float travelDistanceM, float effortLambda = 0.0045f)
    {
        float s = Math.Clamp(somaticNeed01, 0.0f, 1.0f);
        return (weight * s * s) - (effortLambda * travelDistanceM);
    }

    /// <summary>
    /// Selects the highest-utility action for a colonist by index, incorporating emergent social-seeking bias (0B GC).
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ColonistUtilityAction EvaluateOptimalAction(
        int colonistIndex,
        out Vector3 bestTarget,
        out float bestScore)
        => EvaluateOptimalAction(colonistIndex, Daylight01, out bestTarget, out bestScore);

    /// <summary>
    /// Selects the highest-utility action for a colonist by index using explicit <paramref name="daylight01"/> circadian weighting (0B GC).
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ColonistUtilityAction EvaluateOptimalAction(
        int colonistIndex,
        float daylight01,
        out Vector3 bestTarget,
        out float bestScore)
    {
        float extraBias = (uint)colonistIndex < (uint)_count ? _socialSeekBias[colonistIndex] : 0.0f;
        return EvaluateOptimalAction(ref _colonists[colonistIndex], extraBias, daylight01, out bestTarget, out bestScore);
    }

    /// <summary>
    /// Selects the highest-utility action for a single colonist via continuous utility gradient evaluation.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ColonistUtilityAction EvaluateOptimalAction(
        ref ColonistLogisticsRecord colonist,
        out Vector3 bestTarget,
        out float bestScore)
        => EvaluateOptimalAction(ref colonist, Daylight01, out bestTarget, out bestScore);

    /// <summary>
    /// Selects the highest-utility action for a single colonist using explicit <paramref name="daylight01"/> circadian weighting.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ColonistUtilityAction EvaluateOptimalAction(
        ref ColonistLogisticsRecord colonist,
        float daylight01,
        out Vector3 bestTarget,
        out float bestScore)
    {
        float momentumBias = colonist.Somatic.MoraleMomentum < -0.15f
            ? MathF.Min(0.85f, -colonist.Somatic.MoraleMomentum * 0.75f)
            : 0.0f;
        return EvaluateOptimalAction(ref colonist, momentumBias, daylight01, out bestTarget, out bestScore);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private ColonistUtilityAction EvaluateOptimalAction(
        ref ColonistLogisticsRecord colonist,
        float socialSeekBias,
        float daylight01,
        out Vector3 bestTarget,
        out float bestScore)
    {
        Vector3 pos = colonist.Position;
        float clampedDaylight = Math.Clamp(daylight01, 0.0f, 1.0f);
        float circadianRestWeight = 1.15f + ((1.0f - clampedDaylight) * 0.85f);

        bool hasStockpileFood = AvailableFoodUnits > 0;
        ColonistUtilityAction foodAction = hasStockpileFood ? ColonistUtilityAction.EatRation : ColonistUtilityAction.ForageFood;
        Vector3 foodTarget = hasStockpileFood ? DiningStockpilePos : ForageGroundsPos;
        float uFood = EvaluateActionUtility(colonist.Somatic.Hunger, 1.35f, Vector3.Distance(pos, foodTarget));
        float uDrink = EvaluateActionUtility(colonist.Somatic.Thirst, 1.45f, Vector3.Distance(pos, WellWaterPos));
        float uRest = EvaluateActionUtility(colonist.Somatic.Fatigue, circadianRestWeight, Vector3.Distance(pos, DormitoryPos));
        float uCraft = EvaluateActionUtility(colonist.Somatic.CraftAffiliation, 0.85f, Vector3.Distance(pos, WorkshopPos));
        float socialDrive = colonist.Somatic.SocialBonding + (colonist.Somatic.CognitiveStress * 0.5f) + socialSeekBias;
        float socialWeight = 0.80f + (socialSeekBias > 0.01f ? 0.55f * MathF.Min(1.0f, socialSeekBias) : 0.0f);
        float uSocial = EvaluateActionUtility(socialDrive, socialWeight, Vector3.Distance(pos, TavernPos));
        float uHaul = EvaluateActionUtility(0.65f, 0.78f, Vector3.Distance(pos, OreStockpilePos));

        ColonistUtilityAction bestAction = foodAction;
        bestTarget = foodTarget;
        bestScore = uFood;

        if (uDrink > bestScore) { bestScore = uDrink; bestAction = ColonistUtilityAction.DrinkWater; bestTarget = WellWaterPos; }
        if (uRest > bestScore) { bestScore = uRest; bestAction = ColonistUtilityAction.RestInBed; bestTarget = DormitoryPos; }
        if (uCraft > bestScore) { bestScore = uCraft; bestAction = ColonistUtilityAction.CraftAtWorkshop; bestTarget = WorkshopPos; }
        if (uSocial > bestScore) { bestScore = uSocial; bestAction = ColonistUtilityAction.SocializeAtTavern; bestTarget = TavernPos; }
        if (uHaul > bestScore) { bestScore = uHaul; bestAction = ColonistUtilityAction.HaulStockpilePayload; bestTarget = OreStockpilePos; }

        return bestAction;
    }

    /// <summary>
    /// Recipe 8 (SIMD Acceleration): Vectorizes continuous metabolic drift integration
    /// S_k(t + dt) = min(1, S_k(t) + rate_k * dt) across contiguous SoA float spans using Vector&lt;float&gt; (0B GC).
    /// </summary>
    public static void IntegrateSomaticNeedsSimd(
        Span<float> hunger,
        Span<float> thirst,
        Span<float> fatigue,
        float dt)
    {
        int n = Math.Min(hunger.Length, Math.Min(thirst.Length, fatigue.Length));
        int vecWidth = Vector<float>.Count;
        int i = 0;

        float dHunger = 0.0008f * dt;
        float dThirst = 0.0011f * dt;
        float dFatigue = 0.0006f * dt;

        if (Vector.IsHardwareAccelerated && n >= vecWidth)
        {
            var vOne = Vector<float>.One;
            var vDH = new Vector<float>(dHunger);
            var vDT = new Vector<float>(dThirst);
            var vDF = new Vector<float>(dFatigue);

            for (; i <= n - vecWidth; i += vecWidth)
            {
                var vh = Vector.Min(vOne, new Vector<float>(hunger.Slice(i, vecWidth)) + vDH);
                var vt = Vector.Min(vOne, new Vector<float>(thirst.Slice(i, vecWidth)) + vDT);
                var vf = Vector.Min(vOne, new Vector<float>(fatigue.Slice(i, vecWidth)) + vDF);
                vh.CopyTo(hunger.Slice(i, vecWidth));
                vt.CopyTo(thirst.Slice(i, vecWidth));
                vf.CopyTo(fatigue.Slice(i, vecWidth));
            }
        }

        for (; i < n; i++)
        {
            hunger[i] = MathF.Min(1.0f, hunger[i] + dHunger);
            thirst[i] = MathF.Min(1.0f, thirst[i] + dThirst);
            fatigue[i] = MathF.Min(1.0f, fatigue[i] + dFatigue);
        }
    }

    /// <summary>
    /// Recipe 8 (SIMD Acceleration): Evaluates quadratic utility U = w * clamp(S, 0, 1)^2 - lambda * D
    /// across contiguous SoA spans via AVX2/SSE2 Vector&lt;float&gt; with 0-byte steady-state GC.
    /// </summary>
    public static void EvaluateQuadraticUtilitySimd(
        ReadOnlySpan<float> somaticNeeds01,
        ReadOnlySpan<float> travelDistancesM,
        Span<float> outUtilities,
        float weight,
        float effortLambda = 0.0045f)
    {
        int n = Math.Min(somaticNeeds01.Length, Math.Min(travelDistancesM.Length, outUtilities.Length));
        int vecWidth = Vector<float>.Count;
        int i = 0;

        if (Vector.IsHardwareAccelerated && n >= vecWidth)
        {
            var vZero = Vector<float>.Zero;
            var vOne = Vector<float>.One;
            var vWeight = new Vector<float>(weight);
            var vLambda = new Vector<float>(effortLambda);

            for (; i <= n - vecWidth; i += vecWidth)
            {
                var s = Vector.Min(vOne, Vector.Max(vZero, new Vector<float>(somaticNeeds01.Slice(i, vecWidth))));
                var d = new Vector<float>(travelDistancesM.Slice(i, vecWidth));
                var u = (vWeight * s * s) - (vLambda * d);
                u.CopyTo(outUtilities.Slice(i, vecWidth));
            }
        }

        for (; i < n; i++)
        {
            float s = Math.Clamp(somaticNeeds01[i], 0.0f, 1.0f);
            outUtilities[i] = (weight * s * s) - (effortLambda * travelDistancesM[i]);
        }
    }

    /// <summary>
    /// Advances all colonists by one discrete 60Hz micro-tick with 0-byte steady-state GC allocation
    /// using Recipe 8 AVX2/SSE2 SoA SIMD need integration and quadratic utility scoring.
    /// </summary>
    public void StepMicroTick(ulong microTickIndex)
        => StepMicroTick(microTickIndex, WorldVolume, Stratigraphy);

    /// <summary>
    /// Advances all colonists by one discrete 60Hz micro-tick using explicit <paramref name="daylight01"/> circadian rhythm (0B GC).
    /// </summary>
    public void StepMicroTick(ulong microTickIndex, float daylight01)
    {
        Daylight01 = Math.Clamp(daylight01, 0.0f, 1.0f);
        StepMicroTick(microTickIndex, WorldVolume, Stratigraphy);
    }

    /// <summary>
    /// Advances all colonists by one discrete 60Hz micro-tick with optional <see cref="IVoxelVolume"/>
    /// wall/surface collision and explicit <paramref name="daylight01"/> circadian rhythm (0B GC).
    /// </summary>
    public void StepMicroTick(
        ulong microTickIndex,
        IVoxelVolume? world,
        GeologicalStratigraphyGenerator? stratigraphy,
        float daylight01)
    {
        Daylight01 = Math.Clamp(daylight01, 0.0f, 1.0f);
        StepMicroTick(microTickIndex, world, stratigraphy);
    }

    /// <summary>
    /// Advances all colonists by one discrete 60Hz micro-tick with optional <see cref="IVoxelVolume"/>
    /// wall/surface collision and 1-block step-up (0-byte steady-state GC).
    /// </summary>
    public void StepMicroTick(
        ulong microTickIndex,
        IVoxelVolume? world,
        GeologicalStratigraphyGenerator? stratigraphy = null)
    {
        if (!_hasExternalDaylightOverride)
        {
            _daylight01 = WorldDaylightCycle.ComputeDaylight01(microTickIndex);
        }

        bool isDecisionEpoch = (microTickIndex % 60UL) == 0UL;
        float clampedDaylight = Math.Clamp(_daylight01, 0.0f, 1.0f);
        float circadianRestWeight = 1.15f + ((1.0f - clampedDaylight) * 0.85f);
        bool hasStockpileFood = AvailableFoodUnits > 0;
        Vector3 foodTargetPos = hasStockpileFood ? DiningStockpilePos : ForageGroundsPos;
        if (isDecisionEpoch && world != null)
        {
            _discoveredWorldBeds = CountPreparedBeds(world, DormitoryPos, _bedPool.Capacity);
        }
        int effectiveBedCount = Math.Min(_bedPool.Capacity, Math.Max(DormitoryBedCount, _discoveredWorldBeds));

        // 1. Gather SoA somatic lanes & SIMD-integrate metabolic drift across all colonists
        for (int i = 0; i < _count; i++)
        {
            ref ColonistLogisticsRecord col = ref _colonists[i];
            _soaHunger[i] = col.Somatic.Hunger;
            _soaThirst[i] = col.Somatic.Thirst;
            _soaFatigue[i] = col.Somatic.Fatigue;
        }

        IntegrateSomaticNeedsSimd(_soaHunger, _soaThirst, _soaFatigue, DiscreteDt);

        if (isDecisionEpoch)
        {
            for (int i = 0; i < _count; i++)
            {
                Vector3 pos = _colonists[i].Position;
                _soaDistEat[i] = Vector3.Distance(pos, foodTargetPos);
                _soaDistDrink[i] = Vector3.Distance(pos, WellWaterPos);
                _soaDistRest[i] = Vector3.Distance(pos, DormitoryPos);
            }

            EvaluateQuadraticUtilitySimd(_soaHunger, _soaDistEat, _soaUtilEat, 1.35f);
            EvaluateQuadraticUtilitySimd(_soaThirst, _soaDistDrink, _soaUtilDrink, 1.45f);
            EvaluateQuadraticUtilitySimd(_soaFatigue, _soaDistRest, _soaUtilRest, circadianRestWeight);
        }

        for (int i = 0; i < _count; i++)
        {
            ref ColonistLogisticsRecord col = ref _colonists[i];

            // Scatter SIMD-integrated somatic drift back to record
            col.Somatic.Hunger = _soaHunger[i];
            col.Somatic.Thirst = _soaThirst[i];
            col.Somatic.Fatigue = _soaFatigue[i];

            // 2. Decision epoch every 60 ticks (1 Hz) consuming SIMD survival utilities
            if (isDecisionEpoch)
            {
                Vector3 pos = col.Position;
                float uFood = _soaUtilEat[i];
                float uDrink = _soaUtilDrink[i];
                float uRest = _soaUtilRest[i];
                float uCraft = EvaluateActionUtility(col.Somatic.CraftAffiliation, 0.85f, Vector3.Distance(pos, WorkshopPos));
                float seekBias = _socialSeekBias[i];
                float socialDrive = col.Somatic.SocialBonding + (col.Somatic.CognitiveStress * 0.5f) + seekBias;
                float socialWeight = 0.80f + (seekBias > 0.01f ? 0.55f * MathF.Min(1.0f, seekBias) : 0.0f);
                float uSocial = EvaluateActionUtility(socialDrive, socialWeight, Vector3.Distance(pos, TavernPos));
                float uHaul = EvaluateActionUtility(0.65f, 0.78f, Vector3.Distance(pos, OreStockpilePos));

                ColonistUtilityAction chosen = hasStockpileFood ? ColonistUtilityAction.EatRation : ColonistUtilityAction.ForageFood;
                Vector3 target = foodTargetPos;
                float score = uFood;

                if (uDrink > score) { score = uDrink; chosen = ColonistUtilityAction.DrinkWater; target = WellWaterPos; }
                if (uRest > score) { score = uRest; chosen = ColonistUtilityAction.RestInBed; target = DormitoryPos; }
                if (uCraft > score) { score = uCraft; chosen = ColonistUtilityAction.CraftAtWorkshop; target = WorkshopPos; }
                if (uSocial > score) { score = uSocial; chosen = ColonistUtilityAction.SocializeAtTavern; target = TavernPos; }
                if (uHaul > score) { score = uHaul; chosen = ColonistUtilityAction.HaulStockpilePayload; target = OreStockpilePos; }

                if (chosen != col.ActiveAction && col.Somatic.ReservedBinId != ushort.MaxValue)
                {
                    _stockpilePool.ReleaseBin(col.Somatic.ReservedBinId);
                    col.Somatic.ReservedBinId = ushort.MaxValue;
                }

                if (chosen != ColonistUtilityAction.RestInBed && _claimedBedId[i] != ushort.MaxValue)
                {
                    _bedPool.ReleaseBin(_claimedBedId[i]);
                    _claimedBedId[i] = ushort.MaxValue;
                }

                col.ActiveAction = chosen;
                col.TargetPosition = target;
                col.ActiveUtilityScore = score;

                if (chosen == ColonistUtilityAction.RestInBed && _claimedBedId[i] == ushort.MaxValue && effectiveBedCount > 0)
                {
                    _claimedBedId[i] = _bedPool.TryReserveAnyFreeBin(effectiveBedCount);
                }

                if (chosen == ColonistUtilityAction.HaulStockpilePayload && col.Somatic.ReservedBinId == ushort.MaxValue)
                {
                    ushort bin = _stockpilePool.TryReserveAnyFreeBin();
                    col.Somatic.ReservedBinId = bin;
                    if (bin != ushort.MaxValue)
                    {
                        col.Payload.CarriedMassKg = 45.0f;
                        col.Payload.SourceBinId = bin;
                        col.Payload.TargetBinId = (ushort)((bin + 1) % _stockpilePool.Capacity);
                        col.Payload.TransportAssistMode = (byte)(i % 3); // Bare hands, wheelbarrow, or minecart
                        col.Payload.ActiveFlag = 1;
                    }
                }
            }

            // 3. Physical carried-mass locomotion speed evaluation
            col.EffectiveWalkSpeedMps = EvaluateEffectiveWalkSpeed(col.BaseWalkSpeedMps, col.BodyMassKg, in col.Payload);

            // 4. Advance colonist smoothly toward target (with IVoxelVolume wall/surface collision when available)
            Vector3 toTarget = col.TargetPosition - col.Position;
            float horizSq = (toTarget.X * toTarget.X) + (toTarget.Z * toTarget.Z);
            bool hasArrived = horizSq <= 0.25f && MathF.Abs(toTarget.Y) <= 1.75f;
            if (!hasArrived)
            {
                float step = col.EffectiveWalkSpeedMps * DiscreteDt;
                if (world != null)
                {
                    if (horizSq > 1e-4f)
                    {
                        float horizDist = MathF.Sqrt(horizSq);
                        float hStep = MathF.Min(horizDist, step);
                        AdvanceColonistWithVoxels(world, stratigraphy, ref col.Position, toTarget.X / horizDist, toTarget.Z / horizDist, hStep, (i & 1) == 0 ? 1.0f : -1.0f);
                    }
                    else
                    {
                        SettleColonistVertical(world, stratigraphy, ref col.Position);
                    }
                }
                else
                {
                    float dist = toTarget.Length();
                    col.Position += (toTarget / dist) * MathF.Min(dist, step);
                }
            }
            else
            {
                // Arrived at target: satisfy corresponding somatic need or complete haul delivery
                switch (col.ActiveAction)
                {
                    case ColonistUtilityAction.EatRation:
                        if (_mealTicksRemaining[i] > 0)
                        {
                            _mealTicksRemaining[i]--;
                            col.Somatic.Hunger = MathF.Max(0.0f, col.Somatic.Hunger - (0.55f / 60.0f));
                        }
                        else if (col.Somatic.Hunger > 0.05f)
                        {
                            if (TryConsumeOneFoodUnit())
                            {
                                _mealTicksRemaining[i] = 59;
                                col.Somatic.Hunger = MathF.Max(0.0f, col.Somatic.Hunger - (0.55f / 60.0f));
                            }
                            else
                            {
                                // Stockpile exhausted: transition to real foraging instead of magical hunger restore
                                col.ActiveAction = ColonistUtilityAction.ForageFood;
                                col.TargetPosition = TryLocateWildFlora(world, col.Position, out Vector3 floraPos)
                                    ? floraPos
                                    : ForageGroundsPos;
                                _forageTicksAccumulated[i] = 0;
                            }
                        }
                        break;
                    case ColonistUtilityAction.ForageFood:
                        if (TryForageWorldFlora(world, col.Position, out int harvestedUnits))
                        {
                            TotalForagedUnits += harvestedUnits;
                            TotalFoodConsumed++;
                            col.Somatic.Hunger = MathF.Max(0.0f, col.Somatic.Hunger - 0.55f);
                            DepositForagedSurplus(harvestedUnits - 1);
                            _forageTicksAccumulated[i] = 0;
                        }
                        else
                        {
                            _forageTicksAccumulated[i]++;
                            if (_forageTicksAccumulated[i] >= 90)
                            {
                                _forageTicksAccumulated[i] = 0;
                                if (TryLocateWildFlora(world, col.Position, out Vector3 nearbyFlora))
                                {
                                    col.TargetPosition = nearbyFlora;
                                }
                            }
                        }
                        break;
                    case ColonistUtilityAction.DrinkWater:
                        col.Somatic.Thirst = MathF.Max(0.0f, col.Somatic.Thirst - 0.22f * DiscreteDt);
                        break;
                    case ColonistUtilityAction.RestInBed:
                        if (_claimedBedId[i] == ushort.MaxValue && effectiveBedCount > 0)
                        {
                            _claimedBedId[i] = _bedPool.TryReserveAnyFreeBin(effectiveBedCount);
                        }
                        bool hasBedSlot = _claimedBedId[i] != ushort.MaxValue;
                        bool hasBed = hasBedSlot && (world == null || HasBedOrPreparedFloor(world, col.Position));
                        bool hasShelter = world == null || HasOverheadShelter(world, col.Position);
                        float bedFactor = hasBed ? 1.0f : 0.40f;
                        float shelterFactor = hasShelter ? 1.0f : 0.65f;
                        float circadianFactor = 0.70f + ((1.0f - clampedDaylight) * 0.65f);
                        float restRate = 0.14f * bedFactor * shelterFactor * circadianFactor;
                        float minFatigueFloor = hasBed ? 0.0f : 0.45f;
                        col.Somatic.Fatigue = MathF.Max(minFatigueFloor, col.Somatic.Fatigue - (restRate * DiscreteDt));
                        if (hasBed)
                        {
                            col.Somatic.CognitiveStress = MathF.Max(0.0f, col.Somatic.CognitiveStress - (0.03f * bedFactor * shelterFactor * circadianFactor * DiscreteDt));
                        }
                        else
                        {
                            // Ground-sleep penalty when no bed slot or prepared floor is available
                            col.Somatic.CognitiveStress = MathF.Min(1.0f, col.Somatic.CognitiveStress + (0.015f * DiscreteDt));
                        }
                        break;
                    case ColonistUtilityAction.CraftAtWorkshop:
                        _taskOutputDelta[i] += 1.0f * DiscreteDt;
                        break;
                    case ColonistUtilityAction.SocializeAtTavern:
                        col.Somatic.CognitiveStress = MathF.Max(0.0f, col.Somatic.CognitiveStress - 0.10f * DiscreteDt);
                        col.Somatic.SocialBonding = MathF.Max(0.0f, col.Somatic.SocialBonding - 0.10f * DiscreteDt);
                        col.Somatic.MoraleMomentum = MathF.Min(1.0f, col.Somatic.MoraleMomentum + 0.12f * DiscreteDt);
                        _tavernSocialDelta[i] += 1.0f * DiscreteDt;
                        break;
                    case ColonistUtilityAction.HaulStockpilePayload:
                        if (col.Payload.IsCarrying)
                        {
                            _taskOutputDelta[i] += 0.35f;
                            col.Payload.CarriedMassKg = 0f;
                            col.Payload.ActiveFlag = 0;
                            if (col.Somatic.ReservedBinId != ushort.MaxValue)
                            {
                                _stockpilePool.ReleaseBin(col.Somatic.ReservedBinId);
                                col.Somatic.ReservedBinId = ushort.MaxValue;
                            }
                        }
                        break;
                }
            }
        }
    }

    private static bool TrySampleVoxelSurfaceY(IVoxelVolume world, float worldX, float worldZ, float refY, out float surfaceY)
    {
        int ix = (int)MathF.Floor(worldX);
        int iz = (int)MathF.Floor(worldZ);
        int topY = (int)MathF.Floor(refY) + 2;
        int minY = topY - 6;

        for (int y = topY; y >= minY; y--)
        {
            if (world.GetVoxel(ix, y, iz).IsSolid &&
                !world.GetVoxel(ix, y + 1, iz).IsSolid &&
                !world.GetVoxel(ix, y + 2, iz).IsSolid)
            {
                surfaceY = y + 1.0f;
                return true;
            }
        }

        surfaceY = refY;
        return false;
    }

    private static void AdvanceColonistWithVoxels(
        IVoxelVolume world,
        GeologicalStratigraphyGenerator? stratigraphy,
        ref Vector3 pos,
        float dirX,
        float dirZ,
        float step,
        float sideSign)
    {
        // Try direct heading first, then axis slides, then perpendicular skirt around solid walls
        if (TryStepColonistHorizontal(world, stratigraphy, ref pos, dirX * step, dirZ * step, dirX, dirZ))
        {
            return;
        }
        if (MathF.Abs(dirX) > 0.05f && TryStepColonistHorizontal(world, stratigraphy, ref pos, dirX * step, 0f, MathF.Sign(dirX), 0f))
        {
            return;
        }
        if (MathF.Abs(dirZ) > 0.05f && TryStepColonistHorizontal(world, stratigraphy, ref pos, 0f, dirZ * step, 0f, MathF.Sign(dirZ)))
        {
            return;
        }

        float perpX = -dirZ * sideSign;
        float perpZ = dirX * sideSign;
        if (TryStepColonistHorizontal(world, stratigraphy, ref pos, perpX * step, perpZ * step, perpX, perpZ))
        {
            return;
        }

        TryStepColonistHorizontal(world, stratigraphy, ref pos, -perpX * step, -perpZ * step, -perpX, -perpZ);
    }

    private static bool TryStepColonistHorizontal(
        IVoxelVolume world,
        GeologicalStratigraphyGenerator? stratigraphy,
        ref Vector3 pos,
        float dx,
        float dz,
        float probeDirX,
        float probeDirZ)
    {
        const float bodyRadius = 0.25f;
        float nx = pos.X + dx;
        float nz = pos.Z + dz;
        int footY = (int)MathF.Floor(pos.Y + 0.1f);

        // Probe leading edge and cell center so colonist stops flush outside walls and steps cleanly onto 1-block ledges
        int leadX = (int)MathF.Floor(nx + probeDirX * bodyRadius);
        int leadZ = (int)MathF.Floor(nz + probeDirZ * bodyRadius);
        int cellX = (int)MathF.Floor(nx);
        int cellZ = (int)MathF.Floor(nz);

        if (!TryResolveColonistColumnHeight(world, leadX, leadZ, footY, out float leadY))
        {
            return false;
        }

        float finalY = leadY;
        if (cellX != leadX || cellZ != leadZ)
        {
            if (!TryResolveColonistColumnHeight(world, cellX, cellZ, footY, out float cellY))
            {
                return false;
            }
            finalY = MathF.Max(leadY, cellY);
        }

        if (float.IsNaN(finalY))
        {
            // Open column with no solid block within +/-1m: settle downward smoothly
            pos.X = nx;
            pos.Z = nz;
            SettleColonistVertical(world, stratigraphy, ref pos);
            return true;
        }

        pos = new Vector3(nx, finalY, nz);
        return true;
    }

    private static bool TryResolveColonistColumnHeight(IVoxelVolume world, int ix, int iz, int footY, out float resolvedY)
    {
        bool atFeet = world.GetVoxel(ix, footY, iz).IsSolid;
        bool atHead = world.GetVoxel(ix, footY + 1, iz).IsSolid;

        if (!atFeet && !atHead)
        {
            if (world.GetVoxel(ix, footY - 1, iz).IsSolid)
            {
                resolvedY = footY;
                return true;
            }
            if (world.GetVoxel(ix, footY - 2, iz).IsSolid)
            {
                resolvedY = footY - 1.0f;
                return true;
            }
            resolvedY = float.NaN;
            return true;
        }

        // 1-block step-up if footY is solid and 2 voxels above it (footY+1, footY+2) are clear
        if (atFeet && !atHead && !world.GetVoxel(ix, footY + 2, iz).IsSolid)
        {
            resolvedY = footY + 1.0f;
            return true;
        }

        resolvedY = 0f;
        return false;
    }

    private static void SettleColonistVertical(
        IVoxelVolume world,
        GeologicalStratigraphyGenerator? stratigraphy,
        ref Vector3 pos)
    {
        if (TrySampleVoxelSurfaceY(world, pos.X, pos.Z, pos.Y, out float voxelY))
        {
            pos.Y = voxelY;
            return;
        }

        if (stratigraphy != null)
        {
            pos.Y = stratigraphy.GetContinuousSurfaceElevation(pos.X, pos.Z);
        }
    }

    private static bool HasOverheadShelter(IVoxelVolume world, Vector3 pos)
    {
        int ix = (int)MathF.Floor(pos.X);
        int iy = (int)MathF.Floor(pos.Y);
        int iz = (int)MathF.Floor(pos.Z);
        for (int dy = 2; dy <= 10; dy++)
        {
            if (world.GetVoxel(ix, iy + dy, iz).IsSolid)
            {
                return true;
            }
        }
        return false;
    }

    internal static bool IsBedBlock(in Voxel voxel) =>
        voxel.IsSolid &&
        voxel.Material is MaterialId.WoodOak or MaterialId.WoodPine or MaterialId.WoodTowerCap;

    internal static int CountPreparedBeds(IVoxelVolume world, Vector3 dormPos, int maxBeds)
    {
        int ix = (int)MathF.Floor(dormPos.X);
        int iy = (int)MathF.Floor(dormPos.Y);
        int iz = (int)MathF.Floor(dormPos.Z);
        int count = 0;
        for (int dx = -3; dx <= 3 && count < maxBeds; dx++)
        {
            for (int dz = -3; dz <= 3 && count < maxBeds; dz++)
            {
                Voxel floor = world.GetVoxel(ix + dx, iy - 1, iz + dz);
                Voxel body = world.GetVoxel(ix + dx, iy, iz + dz);
                if (IsBedBlock(in floor) || IsBedBlock(in body))
                {
                    count++;
                }
            }
        }
        return count;
    }

    internal static bool HasBedOrPreparedFloor(IVoxelVolume world, Vector3 pos)
    {
        int ix = (int)MathF.Floor(pos.X);
        int iy = (int)MathF.Floor(pos.Y);
        int iz = (int)MathF.Floor(pos.Z);
        for (int dx = -1; dx <= 1; dx++)
        {
            for (int dz = -1; dz <= 1; dz++)
            {
                Voxel floor = world.GetVoxel(ix + dx, iy - 1, iz + dz);
                Voxel body = world.GetVoxel(ix + dx, iy, iz + dz);
                if (IsBedBlock(in floor) || IsBedBlock(in body))
                {
                    return true;
                }
            }
        }
        return false;
    }

    private bool TryLocateWildFlora(IVoxelVolume? world, Vector3 pos, out Vector3 floraPos)
    {
        floraPos = default;
        if (FloraEngine != null)
        {
            var crops = FloraEngine.Crops;
            float bestDistSq = float.PositiveInfinity;
            int bestIdx = -1;
            for (int i = 0; i < crops.Length; i++)
            {
                ref readonly var crop = ref crops[i];
                if (!crop.Active || crop.Stage != FungalGrowthStage.Mature) continue;
                float dSq = Vector3.DistanceSquared(pos, new Vector3(crop.WorldX + 0.5f, crop.WorldY, crop.WorldZ + 0.5f));
                if (dSq < bestDistSq)
                {
                    bestDistSq = dSq;
                    bestIdx = i;
                }
            }
            if (bestIdx >= 0)
            {
                ref readonly var chosen = ref crops[bestIdx];
                floraPos = new Vector3(chosen.WorldX + 0.5f, chosen.WorldY, chosen.WorldZ + 0.5f);
                return true;
            }
        }

        if (world == null) return false;

        int cx = (int)MathF.Floor(pos.X);
        int cy = (int)MathF.Floor(pos.Y);
        int cz = (int)MathF.Floor(pos.Z);
        for (int r = 1; r <= 12; r++)
        {
            for (int dx = -r; dx <= r; dx++)
            {
                for (int dz = -r; dz <= r; dz++)
                {
                    if (Math.Max(Math.Abs(dx), Math.Abs(dz)) != r) continue;
                    for (int dy = -2; dy <= 3; dy++)
                    {
                        int x = cx + dx, y = cy + dy, z = cz + dz;
                        MaterialId mat = world.GetVoxel(x, y, z).Material;
                        if (mat is MaterialId.FloraPlumpHelmet or MaterialId.FloraSporeCap or MaterialId.FloraCaveWheat)
                        {
                            floraPos = new Vector3(x + 0.5f, y, z + 0.5f);
                            return true;
                        }
                    }
                }
            }
        }
        return false;
    }

    private bool TryForageWorldFlora(IVoxelVolume? world, Vector3 pos, out int harvestedUnits)
    {
        harvestedUnits = 0;
        if (world is not VoxelWorld vw) return false;

        int cx = (int)MathF.Floor(pos.X);
        int cy = (int)MathF.Floor(pos.Y);
        int cz = (int)MathF.Floor(pos.Z);

        for (int r = 0; r <= 3; r++)
        {
            for (int dx = -r; dx <= r; dx++)
            {
                for (int dz = -r; dz <= r; dz++)
                {
                    if (Math.Max(Math.Abs(dx), Math.Abs(dz)) != r) continue;
                    for (int dy = -1; dy <= 2; dy++)
                    {
                        int x = cx + dx, y = cy + dy, z = cz + dz;
                        MaterialId mat = vw.GetVoxel(x, y, z).Material;
                        if (mat == MaterialId.FloraPlumpHelmet)
                        {
                            if (FloraEngine != null && FloraEngine.HarvestCrop(x, y, z, vw, out var yield) && yield.PlumpHelmets > 0)
                            {
                                harvestedUnits = (int)yield.PlumpHelmets;
                                return true;
                            }
                            vw.SetVoxel(x, y, z, Voxel.Air);
                            harvestedUnits = 1;
                            return true;
                        }
                        if (mat is MaterialId.FloraSporeCap or MaterialId.FloraCaveWheat)
                        {
                            if (FloraEngine != null && mat == MaterialId.FloraSporeCap && FloraEngine.HarvestCanopy(x, y, z, vw, out var canopy) && canopy.ForagedCaps > 0)
                            {
                                harvestedUnits = (int)canopy.ForagedCaps;
                                return true;
                            }
                            vw.SetVoxel(x, y, z, Voxel.Air);
                            harvestedUnits = 1;
                            return true;
                        }
                    }
                }
            }
        }
        return false;
    }
}
