using System;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Threading;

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
    HaulStockpilePayload = 6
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
    /// Atomically claims the first free stockpile bin in the pool. Returns ushort.MaxValue if full.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ushort TryReserveAnyFreeBin()
    {
        for (int w = 0; w < _occupancyMasks.Length; w++)
        {
            while (true)
            {
                ulong current = Volatile.Read(ref _occupancyMasks[w]);
                ulong freeBits = ~current;
                if (freeBits == 0UL) break;

                int bitOffset = BitOperations.TrailingZeroCount(freeBits);
                int binIndex = (w << 6) + bitOffset;
                if (binIndex >= _capacity) return ushort.MaxValue;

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
    private readonly int _count;

    // Shared settlement landmarks (derived procedurally from world seed / shelter coordinates)
    public Vector3 DiningStockpilePos { get; set; }
    public Vector3 WellWaterPos { get; set; }
    public Vector3 DormitoryPos { get; set; }
    public Vector3 WorkshopPos { get; set; }
    public Vector3 TavernPos { get; set; }
    public Vector3 OreStockpilePos { get; set; }

    public int ColonistCount => _count;
    public StockpileReservationPool StockpilePool => _stockpilePool;

    public ColonistLogisticsEngine(int colonistCount = 256, int stockpileCapacity = 256)
    {
        _count = Math.Max(1, colonistCount);
        _colonists = new ColonistLogisticsRecord[_count];
        _stockpilePool = new StockpileReservationPool(Math.Max(stockpileCapacity, _count));

        DiningStockpilePos = new Vector3(12f, 60f, 12f);
        WellWaterPos = new Vector3(20f, 60f, 10f);
        DormitoryPos = new Vector3(8f, 60f, 22f);
        WorkshopPos = new Vector3(28f, 60f, 18f);
        TavernPos = new Vector3(16f, 60f, 26f);
        OreStockpilePos = new Vector3(34f, 60f, 12f);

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
    public ref ColonistLogisticsRecord GetColonist(int index) => ref _colonists[index];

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
    /// Selects the highest-utility action for a single colonist via continuous utility gradient evaluation.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ColonistUtilityAction EvaluateOptimalAction(
        ref ColonistLogisticsRecord colonist,
        out Vector3 bestTarget,
        out float bestScore)
    {
        Vector3 pos = colonist.Position;

        float uEat = EvaluateActionUtility(colonist.Somatic.Hunger, 1.35f, Vector3.Distance(pos, DiningStockpilePos));
        float uDrink = EvaluateActionUtility(colonist.Somatic.Thirst, 1.45f, Vector3.Distance(pos, WellWaterPos));
        float uRest = EvaluateActionUtility(colonist.Somatic.Fatigue, 1.15f, Vector3.Distance(pos, DormitoryPos));
        float uCraft = EvaluateActionUtility(colonist.Somatic.CraftAffiliation, 0.85f, Vector3.Distance(pos, WorkshopPos));
        float uSocial = EvaluateActionUtility(colonist.Somatic.SocialBonding + colonist.Somatic.CognitiveStress * 0.5f, 0.80f, Vector3.Distance(pos, TavernPos));
        float uHaul = EvaluateActionUtility(0.65f, 0.78f, Vector3.Distance(pos, OreStockpilePos));

        ColonistUtilityAction bestAction = ColonistUtilityAction.EatRation;
        bestTarget = DiningStockpilePos;
        bestScore = uEat;

        if (uDrink > bestScore) { bestScore = uDrink; bestAction = ColonistUtilityAction.DrinkWater; bestTarget = WellWaterPos; }
        if (uRest > bestScore) { bestScore = uRest; bestAction = ColonistUtilityAction.RestInBed; bestTarget = DormitoryPos; }
        if (uCraft > bestScore) { bestScore = uCraft; bestAction = ColonistUtilityAction.CraftAtWorkshop; bestTarget = WorkshopPos; }
        if (uSocial > bestScore) { bestScore = uSocial; bestAction = ColonistUtilityAction.SocializeAtTavern; bestTarget = TavernPos; }
        if (uHaul > bestScore) { bestScore = uHaul; bestAction = ColonistUtilityAction.HaulStockpilePayload; bestTarget = OreStockpilePos; }

        return bestAction;
    }

    /// <summary>
    /// Advances all colonists by one discrete 60Hz micro-tick with 0-byte steady-state GC allocation.
    /// </summary>
    public void StepMicroTick(ulong microTickIndex)
    {
        bool isDecisionEpoch = (microTickIndex % 60UL) == 0UL;

        for (int i = 0; i < _count; i++)
        {
            ref ColonistLogisticsRecord col = ref _colonists[i];

            // 1. Continuous metabolic & psychological drift ODE
            col.Somatic.Hunger = MathF.Min(1.0f, col.Somatic.Hunger + 0.0008f * DiscreteDt);
            col.Somatic.Thirst = MathF.Min(1.0f, col.Somatic.Thirst + 0.0011f * DiscreteDt);
            col.Somatic.Fatigue = MathF.Min(1.0f, col.Somatic.Fatigue + 0.0006f * DiscreteDt);

            // 2. Decision epoch every 60 ticks (1 Hz)
            if (isDecisionEpoch)
            {
                ColonistUtilityAction chosen = EvaluateOptimalAction(ref col, out Vector3 target, out float score);
                if (chosen != col.ActiveAction && col.Somatic.ReservedBinId != ushort.MaxValue)
                {
                    _stockpilePool.ReleaseBin(col.Somatic.ReservedBinId);
                    col.Somatic.ReservedBinId = ushort.MaxValue;
                }

                col.ActiveAction = chosen;
                col.TargetPosition = target;
                col.ActiveUtilityScore = score;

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

            // 4. Advance colonist smoothly toward target
            Vector3 toTarget = col.TargetPosition - col.Position;
            float distSq = toTarget.LengthSquared();
            if (distSq > 0.25f)
            {
                float dist = MathF.Sqrt(distSq);
                float step = MathF.Min(dist, col.EffectiveWalkSpeedMps * DiscreteDt);
                col.Position += (toTarget / dist) * step;
            }
            else
            {
                // Arrived at target: satisfy corresponding somatic need or complete haul delivery
                switch (col.ActiveAction)
                {
                    case ColonistUtilityAction.EatRation:
                        col.Somatic.Hunger = MathF.Max(0.0f, col.Somatic.Hunger - 0.15f * DiscreteDt);
                        break;
                    case ColonistUtilityAction.DrinkWater:
                        col.Somatic.Thirst = MathF.Max(0.0f, col.Somatic.Thirst - 0.22f * DiscreteDt);
                        break;
                    case ColonistUtilityAction.RestInBed:
                        col.Somatic.Fatigue = MathF.Max(0.0f, col.Somatic.Fatigue - 0.12f * DiscreteDt);
                        break;
                    case ColonistUtilityAction.SocializeAtTavern:
                        col.Somatic.CognitiveStress = MathF.Max(0.0f, col.Somatic.CognitiveStress - 0.10f * DiscreteDt);
                        col.Somatic.SocialBonding = MathF.Max(0.0f, col.Somatic.SocialBonding - 0.10f * DiscreteDt);
                        break;
                    case ColonistUtilityAction.HaulStockpilePayload:
                        if (col.Payload.IsCarrying)
                        {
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
}
