using System;
using System.Numerics;
using System.Runtime.InteropServices;
using Chimera.Core.Macro.History;
using Chimera.Core.MathEngine;

namespace Chimera.Core.Portals;

/// <summary>
/// Categories of citizen-posted guild quests driven by live settlement deficits (REQ-PRT-03).
/// </summary>
public enum GuildQuestKind : byte
{
    ClearFarmPests = 0,
    HarvestAndRestockFarm = 1,
    RepairFarmIrrigation = 2,
    ReinforceShelterWall = 3,
    DeliverMedicalHerbs = 4,
    MineAndSmeltOre = 5
}

/// <summary>
/// Lifecycle status of a quest on the <see cref="CitizenQuestGuild"/> board.
/// </summary>
public enum GuildQuestStatus : byte
{
    Posted = 0,
    Accepted = 1,
    InProgress = 2,
    Completed = 3,
    Expired = 4
}

/// <summary>
/// Live settlement telemetry sampled each tick to drive procedural citizen quest posting.
/// </summary>
[StructLayout(LayoutKind.Sequential)]
public struct SettlementNeedSample
{
    public uint SettlementId;
    public float FoodSaturation01;     // 0 = starving, 1 = sated
    public float FarmPestPressure01;   // 0 = clean crops, 1 = severe swarm
    public float WaterSupply01;        // 0 = dry channels, 1 = irrigated
    public float ShelterIntegrity01;   // 0 = damaged, 1 = intact
    public float MedicalNeed01;        // 0 = healthy, 1 = critical injuries
    public float FuelAndOreNeed01;     // 0 = stocked, 1 = empty forge
    public int ActiveFarmPlots;
    public Vector3 FarmCenter;
    public Vector3 SettlementCenter;

    public static SettlementNeedSample CreateBalanced(Vector3 settlementCenter, Vector3 farmCenter) => new()
    {
        SettlementId = 1u,
        FoodSaturation01 = 0.80f,
        FarmPestPressure01 = 0.15f,
        WaterSupply01 = 0.80f,
        ShelterIntegrity01 = 0.90f,
        MedicalNeed01 = 0.10f,
        FuelAndOreNeed01 = 0.20f,
        ActiveFarmPlots = 1,
        FarmCenter = farmCenter,
        SettlementCenter = settlementCenter
    };
}

/// <summary>
/// A citizen-posted job or farm request stored on the <see cref="CitizenQuestGuild"/> board.
/// </summary>
[StructLayout(LayoutKind.Sequential)]
public struct CitizenQuestEntry
{
    public uint QuestId;
    public ulong IssuerEntityId;
    public FixedString64 IssuerName;
    public GuildQuestKind Kind;
    public GuildQuestStatus Status;
    public Vector3 TargetPosition;
    public float NeedUrgency01;
    public int TargetCount;
    public int CurrentCount;
    public float RewardGold;
    public float RewardReputation;
    public ulong AssigneeEntityId;
    public ulong PostedTick;
    public ulong CompletedTick;
    public bool IsActive;
    public FixedString64 Title;
}

/// <summary>
/// Physical farm pest entity spawned by live <see cref="GuildQuestKind.ClearFarmPests"/> quests.
/// </summary>
[StructLayout(LayoutKind.Sequential)]
public struct FarmPestTarget
{
    public uint PestId;
    public uint QuestId;
    public Vector3 Position;
    public Vector3 Velocity;
    public float Health01;
    public bool IsAlive;
}

/// <summary>
/// Summary state of the <see cref="CitizenQuestGuild"/>.
/// </summary>
[StructLayout(LayoutKind.Sequential)]
public struct CitizenQuestGuild
{
    public uint GuildId;
    public int OpenQuestCount;
    public int AcceptedQuestCount;
    public int CompletedQuestCount;
    public int ActivePestCount;
    public float CumulativeGoldPaid;
    public float HighestNeedUrgency01;
}

/// <summary>
/// Lock-free snapshot of the <see cref="CitizenQuestGuildEngine"/> state.
/// </summary>
[StructLayout(LayoutKind.Sequential)]
public struct CitizenQuestGuildSnapshot
{
    public CitizenQuestGuild QuestGuild;
    public SettlementNeedSample LatestNeeds;
    public ulong MicroTick;
}

/// <summary>
/// Pure C# 60Hz deterministic Citizen Quest Guild engine (REQ-PRT-03).
/// Citizens automatically post farm/job requests (e.g., clearing pests from farms, restocking food,
/// repairing irrigation, reinforcing walls) directly driven by live <see cref="SettlementNeedSample"/> deficits.
/// Zero Godot references; zero steady-state GC allocations.
/// </summary>
public sealed class CitizenQuestGuildEngine
{
    public const int MaxQuests = 32;
    public const int MaxFarmPests = 32;
    public const ulong NeedEvaluationIntervalTicks = 120UL; // 2s at 60Hz

    private static readonly string[] DefaultCitizenNames =
    {
        "Urist Farmer",
        "Datan Grovetender",
        "Bram Miller",
        "Elda Mason",
        "Kora Herbalist",
        "Orin Smelter"
    };

    private readonly CitizenQuestEntry[] _quests = new CitizenQuestEntry[MaxQuests];
    private readonly FarmPestTarget[] _pests = new FarmPestTarget[MaxFarmPests];

    private DeterministicPrng _prng;
    private CitizenQuestGuild _guild;
    private SettlementNeedSample _latestNeeds;
    private uint _nextQuestId = 1;
    private uint _nextPestId = 1;
    private ulong _lastNeedEvalTick;

    public CitizenQuestGuild Guild => _guild;

    public CitizenQuestGuildEngine()
    {
        Reset(1337UL, SettlementNeedSample.CreateBalanced(Vector3.Zero, new Vector3(12.0f, 0.0f, 12.0f)));
    }

    public void Reset(ulong worldSeed, in SettlementNeedSample initialNeeds)
    {
        ulong seed = worldSeed == 0 ? 1337UL : worldSeed;
        _prng = new DeterministicPrng(seed ^ 0x6011D003UL);
        _nextQuestId = 1;
        _nextPestId = 1;
        _lastNeedEvalTick = 0;
        _latestNeeds = initialNeeds;

        Array.Clear(_quests, 0, _quests.Length);
        Array.Clear(_pests, 0, _pests.Length);

        _guild = new CitizenQuestGuild
        {
            GuildId = 1u,
            OpenQuestCount = 0,
            AcceptedQuestCount = 0,
            CompletedQuestCount = 0,
            ActivePestCount = 0,
            CumulativeGoldPaid = 0.0f,
            HighestNeedUrgency01 = 0.0f
        };

        // Always inspect initial settlement needs immediately so day-one deficits post right away
        EvaluateLiveSettlementNeeds(in initialNeeds, 0UL);
    }

    /// <summary>
    /// Allows a citizen (or live settlement deficit evaluator) to post a job/farm request to the Quest Guild.
    /// </summary>
    public bool PostFarmRequest(
        ulong citizenEntityId,
        FixedString64 citizenName,
        GuildQuestKind kind,
        Vector3 targetPosition,
        float needUrgency01,
        int targetCount,
        ulong microTick,
        out uint questId)
    {
        questId = 0;
        int freeIdx = -1;
        for (int i = 0; i < MaxQuests; i++)
        {
            if (!_quests[i].IsActive)
            {
                freeIdx = i;
                break;
            }
        }
        if (freeIdx < 0) return false;

        int clampedCount = Math.Clamp(targetCount, 1, 16);
        float urgency = Math.Clamp(needUrgency01, 0.05f, 1.0f);
        questId = _nextQuestId++;

        FixedString64 title = kind switch
        {
            GuildQuestKind.ClearFarmPests => new FixedString64("Clear Pests from Settlement Farm"),
            GuildQuestKind.HarvestAndRestockFarm => new FixedString64("Harvest & Restock Colony Food"),
            GuildQuestKind.RepairFarmIrrigation => new FixedString64("Restore Farm Irrigation Flow"),
            GuildQuestKind.ReinforceShelterWall => new FixedString64("Reinforce Damaged Shelter Wall"),
            GuildQuestKind.DeliverMedicalHerbs => new FixedString64("Deliver Healing Herbs to Infirmary"),
            _ => new FixedString64("Smelt & Replenish Forge Ore")
        };

        _quests[freeIdx] = new CitizenQuestEntry
        {
            QuestId = questId,
            IssuerEntityId = citizenEntityId,
            IssuerName = citizenName.Equals(default) ? new FixedString64(DefaultCitizenNames[(int)kind % DefaultCitizenNames.Length]) : citizenName,
            Kind = kind,
            Status = GuildQuestStatus.Posted,
            TargetPosition = targetPosition,
            NeedUrgency01 = urgency,
            TargetCount = clampedCount,
            CurrentCount = 0,
            RewardGold = MathF.Round(25.0f + clampedCount * 12.0f + urgency * 40.0f),
            RewardReputation = 0.05f + urgency * 0.15f,
            AssigneeEntityId = 0UL,
            PostedTick = microTick,
            CompletedTick = 0UL,
            IsActive = true,
            Title = title
        };

        if (kind == GuildQuestKind.ClearFarmPests)
        {
            SpawnPestsForQuest(questId, targetPosition, clampedCount);
        }

        RecalculateGuildCounters();
        return true;
    }

    /// <summary>
    /// Evaluates live settlement need metrics and automatically triggers citizen-posted quests when thresholds cross.
    /// </summary>
    public void EvaluateLiveSettlementNeeds(in SettlementNeedSample needs, ulong microTick)
    {
        _latestNeeds = needs;

        // 1. Farm pest infestation -> ClearFarmPests
        if (needs.FarmPestPressure01 >= 0.25f && !HasOpenQuestOfKind(GuildQuestKind.ClearFarmPests))
        {
            int pestCount = Math.Clamp((int)MathF.Ceiling(needs.FarmPestPressure01 * 6.0f), 2, 8);
            PostFarmRequest(
                citizenEntityId: 0xC1712E01UL,
                citizenName: new FixedString64(DefaultCitizenNames[0]),
                kind: GuildQuestKind.ClearFarmPests,
                targetPosition: needs.FarmCenter,
                needUrgency01: needs.FarmPestPressure01,
                targetCount: pestCount,
                microTick: microTick,
                out _);
        }

        // 2. Low food saturation -> HarvestAndRestockFarm
        if (needs.FoodSaturation01 < 0.65f && !HasOpenQuestOfKind(GuildQuestKind.HarvestAndRestockFarm))
        {
            float deficit = Math.Clamp(1.0f - needs.FoodSaturation01, 0.2f, 1.0f);
            int rations = Math.Clamp((int)MathF.Ceiling(deficit * 6.0f), 2, 8);
            PostFarmRequest(
                citizenEntityId: 0xC1712E02UL,
                citizenName: new FixedString64(DefaultCitizenNames[2]),
                kind: GuildQuestKind.HarvestAndRestockFarm,
                targetPosition: needs.FarmCenter,
                needUrgency01: deficit,
                targetCount: rations,
                microTick: microTick,
                out _);
        }

        // 3. Dry irrigation -> RepairFarmIrrigation
        if (needs.WaterSupply01 < 0.55f && !HasOpenQuestOfKind(GuildQuestKind.RepairFarmIrrigation))
        {
            float deficit = Math.Clamp(1.0f - needs.WaterSupply01, 0.2f, 1.0f);
            PostFarmRequest(
                citizenEntityId: 0xC1712E03UL,
                citizenName: new FixedString64(DefaultCitizenNames[1]),
                kind: GuildQuestKind.RepairFarmIrrigation,
                targetPosition: needs.FarmCenter,
                needUrgency01: deficit,
                targetCount: 3,
                microTick: microTick,
                out _);
        }

        // 4. Damaged shelter -> ReinforceShelterWall
        if (needs.ShelterIntegrity01 < 0.70f && !HasOpenQuestOfKind(GuildQuestKind.ReinforceShelterWall))
        {
            float deficit = Math.Clamp(1.0f - needs.ShelterIntegrity01, 0.2f, 1.0f);
            PostFarmRequest(
                citizenEntityId: 0xC1712E04UL,
                citizenName: new FixedString64(DefaultCitizenNames[3]),
                kind: GuildQuestKind.ReinforceShelterWall,
                targetPosition: needs.SettlementCenter,
                needUrgency01: deficit,
                targetCount: 4,
                microTick: microTick,
                out _);
        }

        // 5. Medical need -> DeliverMedicalHerbs
        if (needs.MedicalNeed01 >= 0.35f && !HasOpenQuestOfKind(GuildQuestKind.DeliverMedicalHerbs))
        {
            PostFarmRequest(
                citizenEntityId: 0xC1712E05UL,
                citizenName: new FixedString64(DefaultCitizenNames[4]),
                kind: GuildQuestKind.DeliverMedicalHerbs,
                targetPosition: needs.SettlementCenter,
                needUrgency01: needs.MedicalNeed01,
                targetCount: 3,
                microTick: microTick,
                out _);
        }

        // 6. Fuel/ore shortfall -> MineAndSmeltOre
        if (needs.FuelAndOreNeed01 >= 0.45f && !HasOpenQuestOfKind(GuildQuestKind.MineAndSmeltOre))
        {
            PostFarmRequest(
                citizenEntityId: 0xC1712E06UL,
                citizenName: new FixedString64(DefaultCitizenNames[5]),
                kind: GuildQuestKind.MineAndSmeltOre,
                targetPosition: needs.SettlementCenter,
                needUrgency01: needs.FuelAndOreNeed01,
                targetCount: 4,
                microTick: microTick,
                out _);
        }
    }

    public bool AcceptQuest(uint questId, ulong assigneeEntityId)
    {
        int idx = FindQuestIndex(questId);
        if (idx < 0) return false;
        ref CitizenQuestEntry q = ref _quests[idx];
        if (q.Status != GuildQuestStatus.Posted) return false;

        q.Status = GuildQuestStatus.Accepted;
        q.AssigneeEntityId = assigneeEntityId;
        RecalculateGuildCounters();
        return true;
    }

    public bool ReportQuestProgress(uint questId, int deltaCount, ulong microTick)
    {
        int idx = FindQuestIndex(questId);
        if (idx < 0 || deltaCount <= 0) return false;

        ref CitizenQuestEntry q = ref _quests[idx];
        if (q.Status == GuildQuestStatus.Completed || q.Status == GuildQuestStatus.Expired) return false;

        if (q.Status == GuildQuestStatus.Posted)
        {
            q.Status = GuildQuestStatus.InProgress;
        }
        else if (q.Status == GuildQuestStatus.Accepted)
        {
            q.Status = GuildQuestStatus.InProgress;
        }

        q.CurrentCount = Math.Min(q.TargetCount, q.CurrentCount + deltaCount);
        if (q.CurrentCount >= q.TargetCount)
        {
            q.Status = GuildQuestStatus.Completed;
            q.CompletedTick = microTick;
            _guild.CompletedQuestCount++;
            _guild.CumulativeGoldPaid += q.RewardGold;
        }

        RecalculateGuildCounters();
        return true;
    }

    /// <summary>
    /// Strikes any live farm pest within <paramref name="radiusMeters"/> of <paramref name="strikePosition"/>,
    /// advancing and potentially completing its owning <see cref="GuildQuestKind.ClearFarmPests"/> quest.
    /// </summary>
    public int TryStrikeFarmPestAt(Vector3 strikePosition, float radiusMeters, float damage01, ulong microTick, out uint affectedQuestId)
    {
        affectedQuestId = 0;
        float rSq = radiusMeters * radiusMeters;
        int killed = 0;

        for (int i = 0; i < MaxFarmPests; i++)
        {
            ref FarmPestTarget pest = ref _pests[i];
            if (!pest.IsAlive) continue;
            if (Vector3.DistanceSquared(pest.Position, strikePosition) > rSq) continue;

            pest.Health01 -= Math.Clamp(damage01, 0.1f, 2.0f);
            if (pest.Health01 <= 0.0f)
            {
                pest.Health01 = 0.0f;
                pest.IsAlive = false;
                killed++;
                affectedQuestId = pest.QuestId;
                ReportQuestProgress(pest.QuestId, 1, microTick);
            }
        }

        RecalculateGuildCounters();
        return killed;
    }

    public void StepMicroTick(ulong microTick, in SettlementNeedSample liveNeeds)
    {
        _latestNeeds = liveNeeds;

        // Deterministic micro-motion of active farm pests around farm plots (0B GC)
        for (int i = 0; i < MaxFarmPests; i++)
        {
            ref FarmPestTarget pest = ref _pests[i];
            if (!pest.IsAlive) continue;

            if ((microTick & 31UL) == (ulong)(i & 31))
            {
                float angle = _prng.NextFloat01() * MathF.Tau;
                pest.Velocity = new Vector3(MathF.Cos(angle) * 0.85f, 0.0f, MathF.Sin(angle) * 0.85f);
            }

            pest.Position += pest.Velocity * (1.0f / 60.0f);

            // Tether pests loosely to farm center so they stay on crops
            Vector3 offset = pest.Position - liveNeeds.FarmCenter;
            offset.Y = 0.0f;
            float dist = offset.Length();
            if (dist > 8.5f)
            {
                Vector3 inward = Vector3.Normalize(offset);
                pest.Position -= inward * (dist - 8.5f);
                pest.Velocity = -inward * 0.7f;
            }
        }

        if (microTick > _lastNeedEvalTick && (microTick - _lastNeedEvalTick) >= NeedEvaluationIntervalTicks)
        {
            _lastNeedEvalTick = microTick;
            EvaluateLiveSettlementNeeds(in liveNeeds, microTick);
        }
    }

    public int CopyQuests(Span<CitizenQuestEntry> dest)
    {
        int written = 0;
        for (int i = 0; i < MaxQuests && written < dest.Length; i++)
        {
            if (_quests[i].IsActive)
            {
                dest[written++] = _quests[i];
            }
        }
        return written;
    }

    public int CopyActivePests(Span<FarmPestTarget> dest)
    {
        int written = 0;
        for (int i = 0; i < MaxFarmPests && written < dest.Length; i++)
        {
            if (_pests[i].IsAlive)
            {
                dest[written++] = _pests[i];
            }
        }
        return written;
    }

    public void CopySnapshotTo(ref CitizenQuestGuildSnapshot dest, ulong microTick)
    {
        RecalculateGuildCounters();
        dest = new CitizenQuestGuildSnapshot
        {
            QuestGuild = _guild,
            LatestNeeds = _latestNeeds,
            MicroTick = microTick
        };
    }

    private void SpawnPestsForQuest(uint questId, Vector3 farmCenter, int count)
    {
        int spawned = 0;
        for (int i = 0; i < MaxFarmPests && spawned < count; i++)
        {
            if (_pests[i].IsAlive) continue;
            float angle = _prng.NextFloat01() * MathF.Tau;
            float r = 1.5f + _prng.NextFloat01() * 5.0f;
            _pests[i] = new FarmPestTarget
            {
                PestId = _nextPestId++,
                QuestId = questId,
                Position = farmCenter + new Vector3(MathF.Cos(angle) * r, 0.25f, MathF.Sin(angle) * r),
                Velocity = Vector3.Zero,
                Health01 = 1.0f,
                IsAlive = true
            };
            spawned++;
        }
    }

    private bool HasOpenQuestOfKind(GuildQuestKind kind)
    {
        for (int i = 0; i < MaxQuests; i++)
        {
            if (_quests[i].IsActive &&
                _quests[i].Kind == kind &&
                _quests[i].Status != GuildQuestStatus.Completed &&
                _quests[i].Status != GuildQuestStatus.Expired)
            {
                return true;
            }
        }
        return false;
    }

    private int FindQuestIndex(uint questId)
    {
        if (questId == 0) return -1;
        for (int i = 0; i < MaxQuests; i++)
        {
            if (_quests[i].IsActive && _quests[i].QuestId == questId)
            {
                return i;
            }
        }
        return -1;
    }

    private void RecalculateGuildCounters()
    {
        int open = 0;
        int accepted = 0;
        float maxUrgency = 0.0f;

        for (int i = 0; i < MaxQuests; i++)
        {
            if (!_quests[i].IsActive) continue;
            if (_quests[i].Status == GuildQuestStatus.Posted) open++;
            else if (_quests[i].Status is GuildQuestStatus.Accepted or GuildQuestStatus.InProgress) accepted++;

            if (_quests[i].Status != GuildQuestStatus.Completed && _quests[i].NeedUrgency01 > maxUrgency)
            {
                maxUrgency = _quests[i].NeedUrgency01;
            }
        }

        int pests = 0;
        for (int i = 0; i < MaxFarmPests; i++)
        {
            if (_pests[i].IsAlive) pests++;
        }

        _guild.OpenQuestCount = open;
        _guild.AcceptedQuestCount = accepted;
        _guild.ActivePestCount = pests;
        _guild.HighestNeedUrgency01 = maxUrgency;
    }
}
