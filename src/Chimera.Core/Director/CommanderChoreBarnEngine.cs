using System;
using System.Text;

namespace Chimera.Core.Director;

public enum CompanionChoreType : byte
{
    Idle = 0,
    Mine = 1,
    Haul = 2,
    Forge = 3,
    Farm = 4,
    Patrol = 5,
    CouncilBriefing = 6
}

public struct CompanionChoreSlot
{
    public uint CompanionId;
    public string Name;
    public CompanionChoreType Chore;
    public float PosX;
    public float PosY;
    public float PosZ;
    public float Productivity;
    public float Morale;
    public float HoursSinceSocial;
}

/// <summary>
/// Pure C# 60Hz Commander Chore Barn &amp; 7-Companion Council Summon engine.
/// Implements @Tristen_OBrien Priority 2 (#3 Chore Barn + Council Summon) and Priority 3 (#5 Morale Coupling).
/// </summary>
public sealed class CommanderChoreBarnEngine
{
    public const int MaxCompanions = 7;

    private static readonly string[] DefaultNames =
    {
        "Urist", "Doren", "Kaelen", "Bram", "Lyra", "Thrain", "Sera"
    };

    private readonly CompanionChoreSlot[] _slots = new CompanionChoreSlot[MaxCompanions];
    private bool _councilActive;

    public bool IsCouncilActive => _councilActive;

    public CommanderChoreBarnEngine()
    {
        for (int i = 0; i < MaxCompanions; i++)
        {
            _slots[i] = new CompanionChoreSlot
            {
                CompanionId = (uint)(101 + i),
                Name = DefaultNames[i],
                Chore = (CompanionChoreType)((i % 5) + 1),
                Morale = 0.82f,
                Productivity = 0.0f,
                HoursSinceSocial = 0.0f
            };
        }
    }

    public ReadOnlySpan<CompanionChoreSlot> Slots => _slots;

    public bool AssignChore(int index, CompanionChoreType chore)
    {
        if ((uint)index >= MaxCompanions) return false;
        _slots[index].Chore = chore;
        if (chore != CompanionChoreType.CouncilBriefing)
        {
            _councilActive = false;
        }
        return true;
    }

    /// <summary>
    /// Gathers all 7 pledged companions into a semicircular council ring around (rallyX, rallyY, rallyZ).
    /// </summary>
    public string SummonCouncil(float rallyX, float rallyY, float rallyZ)
    {
        _councilActive = true;
        const float radius = 4.2f;
        for (int i = 0; i < MaxCompanions; i++)
        {
            float angle = -MathF.PI * 0.42f + (i / (float)(MaxCompanions - 1)) * (MathF.PI * 0.84f);
            _slots[i].PosX = rallyX + MathF.Sin(angle) * radius;
            _slots[i].PosY = rallyY;
            _slots[i].PosZ = rallyZ - MathF.Cos(angle) * radius;
            _slots[i].Chore = CompanionChoreType.CouncilBriefing;
            // Council gathering counts as social interaction, restoring isolation morale
            _slots[i].HoursSinceSocial = 0.0f;
            _slots[i].Morale = MathF.Min(1.0f, _slots[i].Morale + 0.08f);
        }
        return FormatBriefing();
    }

    /// <summary>
    /// 60Hz zero-allocation update: advances chore productivity and productivity-vs-isolation morale coupling.
    /// </summary>
    public void Step(float dtSeconds)
    {
        float hours = dtSeconds / 3600.0f;
        for (int i = 0; i < MaxCompanions; i++)
        {
            ref var s = ref _slots[i];
            if (s.Chore == CompanionChoreType.CouncilBriefing || s.Chore == CompanionChoreType.Idle)
            {
                s.HoursSinceSocial = MathF.Max(0.0f, s.HoursSinceSocial - hours * 2.0f);
                continue;
            }

            s.Productivity += dtSeconds * 0.15f * Math.Clamp(s.Morale, 0.25f, 1.25f);
            s.HoursSinceSocial += hours * 120.0f; // Accelerated sim-day clock
            if (s.HoursSinceSocial > 6.0f)
            {
                // High output with zero social contact decays morale
                s.Morale = MathF.Max(0.15f, s.Morale - dtSeconds * 0.008f);
            }
        }
    }

    public string FormatBriefing()
    {
        var sb = new StringBuilder("COUNCIL BRIEFING (7 Companions): ");
        for (int i = 0; i < MaxCompanions; i++)
        {
            if (i > 0) sb.Append(" | ");
            ref readonly var s = ref _slots[i];
            sb.Append($"{s.Name}[{s.Chore},M={s.Morale:P0}]");
        }
        return sb.ToString();
    }
}
