using System;
using System.Runtime.InteropServices;
using System.Threading;
using Chimera.Core.Macro.History;

namespace Chimera.Core.Macro.Diplomacy;

public enum DiplomaticState : byte
{
    AtPeace = 0,
    TradePartners = 1,
    TenseStrained = 2,
    TotalWar = 3,
    Armistice = 4
}

public enum CivilizationKind : byte
{
    DwarvenMountainhome = 0,
    ElvenForestRetreat = 1,
    HumanKingdom = 2,
    GoblinDarkFortress = 3,
    NecromancerSpireCoven = 4
}

[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct CivilizationRecord
{
    public ushort CivId;
    public CivilizationKind Kind;
    public byte Flags;
    public DfFixedString64 Name;
    public DfEntityEthicProfile Ethics;
    public uint Population;
    public uint MilitaryStrength;
    public ulong FoundationMicroTick;

    public CivilizationRecord(
        ushort civId,
        CivilizationKind kind,
        ReadOnlySpan<char> name,
        DfEntityEthicProfile ethics,
        uint population,
        uint militaryStrength,
        ulong microTick)
    {
        CivId = civId;
        Kind = kind;
        Flags = 1; // 1 = Active
        Name = new DfFixedString64(name);
        Ethics = ethics;
        Population = population;
        MilitaryStrength = militaryStrength;
        FoundationMicroTick = microTick;
    }
}

[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct DiplomaticRelationRecord
{
    public ushort CivIdA;
    public ushort CivIdB;
    public DiplomaticState State;
    public byte Flags;
    public float DiplomaticFriction;
    public ulong WarStartMicroTick;
    public uint BattlesFought;
    public uint TotalCasualties;

    public DiplomaticRelationRecord(ushort civA, ushort civB, DiplomaticState state = DiplomaticState.AtPeace)
    {
        CivIdA = Math.Min(civA, civB);
        CivIdB = Math.Max(civA, civB);
        State = state;
        Flags = 0;
        DiplomaticFriction = 0.0f;
        WarStartMicroTick = 0;
        BattlesFought = 0;
        TotalCasualties = 0;
    }
}

/// <summary>
/// Unmanaged pairwise diplomacy graph tracking inter-civilization relations,
/// friction thresholds, war declarations, and emergent battle recording.
/// Enforces Law I (Pure C# Core), Law V (Zero Hardcoding), and Law XI (DF Living History).
/// Zero steady-state GC heap allocations.
/// </summary>
public sealed unsafe class DfCivilizationDiplomacyGraph : IDisposable
{
    public const int MaxCivilizations = 32;
    public const int MaxRelations = (MaxCivilizations * (MaxCivilizations - 1)) / 2; // 496 relations
    public const float WarThresholdFriction = 100.0f;
    public const float ArmisticeThresholdFriction = 20.0f;

    private readonly CivilizationRecord* _civs;
    private readonly DiplomaticRelationRecord* _relations;
    private int _civCount;
    private int _relationCount;
    private bool _isDisposed;

    public int CivilizationCount => _civCount;
    public int RelationCount => _relationCount;

    /// <summary>Copies active civilization records into a caller-provided span. Zero heap allocations.</summary>
    public int CopyCivilizations(Span<CivilizationRecord> destination)
    {
        ObjectDisposedException.ThrowIf(_isDisposed, this);
        int count = Math.Min(_civCount, destination.Length);
        new ReadOnlySpan<CivilizationRecord>(_civs, count).CopyTo(destination);
        return count;
    }

    /// <summary>Copies active pairwise diplomatic relation records into a caller-provided span. Zero heap allocations.</summary>
    public int CopyRelations(Span<DiplomaticRelationRecord> destination)
    {
        ObjectDisposedException.ThrowIf(_isDisposed, this);
        int count = Math.Min(_relationCount, destination.Length);
        new ReadOnlySpan<DiplomaticRelationRecord>(_relations, count).CopyTo(destination);
        return count;
    }

    public DfCivilizationDiplomacyGraph()
    {
        _civs = (CivilizationRecord*)NativeMemory.AllocZeroed((nuint)MaxCivilizations * (nuint)sizeof(CivilizationRecord));
        _relations = (DiplomaticRelationRecord*)NativeMemory.AllocZeroed((nuint)MaxRelations * (nuint)sizeof(DiplomaticRelationRecord));
        _civCount = 0;
        _relationCount = 0;
    }

    /// <summary>
    /// Registers a new civilization into the graph. Zero heap allocations.
    /// </summary>
    public bool TryRegisterCivilization(
        ushort civId,
        CivilizationKind kind,
        ReadOnlySpan<char> name,
        DfEntityEthicProfile ethics,
        uint population,
        uint militaryStrength,
        ulong microTick)
    {
        ObjectDisposedException.ThrowIf(_isDisposed, this);
        if (_civCount >= MaxCivilizations) return false;

        _civs[_civCount] = new CivilizationRecord(civId, kind, name, ethics, population, militaryStrength, microTick);
        _civCount++;
        return true;
    }

    /// <summary>
    /// Finds or creates a diplomatic relation record between two civilizations.
    /// </summary>
    public ref DiplomaticRelationRecord GetOrCreateRelation(ushort civA, ushort civB)
    {
        ObjectDisposedException.ThrowIf(_isDisposed, this);
        ushort minId = Math.Min(civA, civB);
        ushort maxId = Math.Max(civA, civB);

        for (int i = 0; i < _relationCount; i++)
        {
            if (_relations[i].CivIdA == minId && _relations[i].CivIdB == maxId)
            {
                return ref _relations[i];
            }
        }

        if (_relationCount >= MaxRelations)
        {
            throw new InvalidOperationException("Diplomacy graph relation capacity exceeded.");
        }

        int index = _relationCount++;
        _relations[index] = new DiplomaticRelationRecord(minId, maxId);
        return ref _relations[index];
    }

    /// <summary>
    /// Adds diplomatic friction between two civilizations and evaluates immediate tension states.
    /// </summary>
    public void AddDiplomaticFriction(ushort civA, ushort civB, float delta)
    {
        ref var rel = ref GetOrCreateRelation(civA, civB);
        rel.DiplomaticFriction = MathF.Max(0.0f, rel.DiplomaticFriction + delta);

        if (rel.State == DiplomaticState.AtPeace && rel.DiplomaticFriction >= 50.0f)
        {
            rel.State = DiplomaticState.TenseStrained;
        }
    }

    /// <summary>
    /// Steps diplomatic relations, evaluates war thresholds, and generates historical events into DfHistoricalLedger.
    /// Zero heap allocations.
    /// </summary>
    public void StepDiplomacy(ulong microTick, DfHistoricalLedger? ledger)
    {
        ObjectDisposedException.ThrowIf(_isDisposed, this);

        Span<char> descBuffer = stackalloc char[64];

        for (int i = 0; i < _relationCount; i++)
        {
            ref var rel = ref _relations[i];

            // 1. Friction evaluation: Total War declaration
            if (rel.State != DiplomaticState.TotalWar && rel.DiplomaticFriction >= WarThresholdFriction)
            {
                rel.State = DiplomaticState.TotalWar;
                rel.WarStartMicroTick = microTick;

                if (ledger != null)
                {
                    int w = 0;
                    "War erupted between civ #".AsSpan().CopyTo(descBuffer);
                    w += 25;
                    if (rel.CivIdA.TryFormat(descBuffer[w..], out int aLen)) w += aLen;
                    if (w < 63) descBuffer[w++] = ' ';
                    if (w < 63) descBuffer[w++] = '&';
                    if (w < 63) descBuffer[w++] = ' ';
                    if (rel.CivIdB.TryFormat(descBuffer[w..], out int bLen)) w += bLen;

                    ledger.TryRecordEvent(
                        microTick,
                        DfHistoricalEventType.WarDeclared,
                        rel.CivIdA,
                        rel.CivIdB,
                        descBuffer[..w],
                        out _
                    );
                }
            }

            // 2. Active war engagement: Emergent battle generation every 6000 microTicks after war start
            if (rel.State == DiplomaticState.TotalWar && microTick > rel.WarStartMicroTick && (microTick - rel.WarStartMicroTick) % 6000 == 0)
            {
                rel.BattlesFought++;
                uint battleCasualties = 25 + (rel.BattlesFought * 10);
                rel.TotalCasualties += battleCasualties;

                if (ledger != null)
                {
                    int bw = 0;
                    "Battle fought: ".AsSpan().CopyTo(descBuffer);
                    bw += 15;
                    if (battleCasualties.TryFormat(descBuffer[bw..], out int casLen)) bw += casLen;
                    " casualties".AsSpan().CopyTo(descBuffer[bw..]);
                    bw += 11;

                    ledger.TryRecordEvent(
                        microTick,
                        DfHistoricalEventType.BattleFought,
                        rel.CivIdA,
                        rel.CivIdB,
                        descBuffer[..bw],
                        out _
                    );
                }

                // Natural war fatigue: friction decreases slightly as armies exhaust each other
                rel.DiplomaticFriction = MathF.Max(0.0f, rel.DiplomaticFriction - 15.0f);
                if (rel.DiplomaticFriction < ArmisticeThresholdFriction)
                {
                    rel.State = DiplomaticState.Armistice;
                }
            }
        }
    }

    public void Dispose()
    {
        if (!_isDisposed)
        {
            NativeMemory.Free(_civs);
            NativeMemory.Free(_relations);
            _isDisposed = true;
        }
        GC.SuppressFinalize(this);
    }

    ~DfCivilizationDiplomacyGraph()
    {
        Dispose();
    }
}
