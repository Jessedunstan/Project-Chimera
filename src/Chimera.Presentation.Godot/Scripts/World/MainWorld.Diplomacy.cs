using System;
using Chimera.Core.Macro.Diplomacy;
using Chimera.Core.Macro.History;

namespace Chimera.Presentation.Godot.World;

/// <summary>
/// Authoritative pairwise civilization diplomacy graph bridge for MainWorld.
/// </summary>
public partial class MainWorld
{
    private DfCivilizationDiplomacyGraph? _diplomacyGraph;
    private DfHistoricalLedger? _diplomacyLedger;
    private float _lastSyncedElvenFriction;

    private void EnsureDiplomacyGraphInitialized(ulong microTick)
    {
        if (_diplomacyGraph != null) return;

        _diplomacyLedger ??= new DfHistoricalLedger();
        var graph = new DfCivilizationDiplomacyGraph();
        var civs = _chronicleGenerator.Civilizations;
        for (int i = 0; i < civs.Length; i++)
        {
            ref readonly var c = ref civs[i];
            var kind = MapSpeciesToCivilizationKind(c.SpeciesId);
            var ethics = CreateEthicsForKind(kind);
            uint pop = c.IsActive != 0 ? 400u : 0u;
            uint mil = c.IsActive != 0 ? 80u : 0u;
            graph.TryRegisterCivilization((ushort)c.CivilizationId, kind, c.Name.ToString().AsSpan(), ethics, pop, mil, microTick);
        }

        if (civs.Length >= 2)
        {
            ref var dwarvesElves = ref graph.GetOrCreateRelation((ushort)civs[0].CivilizationId, (ushort)civs[1].CivilizationId);
            dwarvesElves.State = DiplomaticState.AtPeace;
        }
        if (civs.Length >= 3)
        {
            ref var dwarvesHumans = ref graph.GetOrCreateRelation((ushort)civs[0].CivilizationId, (ushort)civs[2].CivilizationId);
            dwarvesHumans.State = DiplomaticState.TradePartners;
        }
        if (civs.Length >= 4)
        {
            graph.AddDiplomaticFriction((ushort)civs[0].CivilizationId, (ushort)civs[3].CivilizationId, 60.0f);
        }

        _diplomacyGraph = graph;
    }

    private void StepDiplomacyGraph(ulong microTick)
    {
        EnsureDiplomacyGraphInitialized(microTick);
        if (_diplomacyGraph == null) return;

        float frictionDelta = _elvenDiplomaticFriction - _lastSyncedElvenFriction;
        if (MathF.Abs(frictionDelta) > 0.001f && _chronicleGenerator.Civilizations.Length >= 2)
        {
            ushort dwarfId = (ushort)_chronicleGenerator.Civilizations[0].CivilizationId;
            ushort elfId = (ushort)_chronicleGenerator.Civilizations[1].CivilizationId;
            _diplomacyGraph.AddDiplomaticFriction(dwarfId, elfId, frictionDelta);
            _lastSyncedElvenFriction = _elvenDiplomaticFriction;
        }

        _diplomacyGraph.StepDiplomacy(microTick, _diplomacyLedger);

        if (_chronicleGenerator.Civilizations.Length >= 2)
        {
            ushort dwarfId = (ushort)_chronicleGenerator.Civilizations[0].CivilizationId;
            ushort elfId = (ushort)_chronicleGenerator.Civilizations[1].CivilizationId;
            ref readonly var rel = ref _diplomacyGraph.GetOrCreateRelation(dwarfId, elfId);
            if (rel.State == DiplomaticState.TotalWar)
            {
                _isAtWarWithElves = true;
            }
        }
    }

    private bool TryHandleDiplomacyCommand(string verb, string[] parts)
    {
        if (verb != "/diplomacy") return false;
        EnsureDiplomacyGraphInitialized(0);
        if (_diplomacyGraph == null) return true;

        if (parts.Length >= 4 && parts[1].Equals("friction", StringComparison.OrdinalIgnoreCase)
            && ushort.TryParse(parts[2], out ushort civB)
            && float.TryParse(parts[3], out float delta))
        {
            ushort civA = _chronicleGenerator.Civilizations.Length > 0 ? (ushort)_chronicleGenerator.Civilizations[0].CivilizationId : (ushort)1;
            _diplomacyGraph.AddDiplomaticFriction(civA, civB, delta);
            _commandChat?.AddLogMessage($"[color=#ffb74d]⚖ Diplomacy:[/color] Adjusted friction Civ #{civA} ↔ Civ #{civB} by {delta:+0.0;-0.0}.");
            return true;
        }

        Span<CivilizationRecord> civBuf = stackalloc CivilizationRecord[DfCivilizationDiplomacyGraph.MaxCivilizations];
        int civCount = _diplomacyGraph.CopyCivilizations(civBuf);
        Span<DiplomaticRelationRecord> relBuf = stackalloc DiplomaticRelationRecord[DfCivilizationDiplomacyGraph.MaxRelations];
        int relCount = _diplomacyGraph.CopyRelations(relBuf);

        _commandChat?.AddLogMessage($"[color=#ffd54f]⚖ Civilization Diplomacy Graph ({civCount} realms, {relCount} relations):[/color]");
        for (int i = 0; i < relCount; i++)
        {
            ref readonly var r = ref relBuf[i];
            _commandChat?.AddLogMessage($"  • Civ #{r.CivIdA} ↔ Civ #{r.CivIdB}: [b]{r.State}[/b] (Friction {r.DiplomaticFriction:F1}/100 | Battles: {r.BattlesFought} | Casualties: {r.TotalCasualties})");
        }
        _commandChat?.AddLogMessage("[color=#b0bec5]Usage: /diplomacy [friction <civId> <delta>][/color]");
        return true;
    }

    private static CivilizationKind MapSpeciesToCivilizationKind(byte speciesId) => speciesId switch
    {
        0 => CivilizationKind.DwarvenMountainhome,
        1 => CivilizationKind.ElvenForestRetreat,
        2 => CivilizationKind.HumanKingdom,
        3 => CivilizationKind.GoblinDarkFortress,
        _ => CivilizationKind.NecromancerSpireCoven
    };

    private static DfEntityEthicProfile CreateEthicsForKind(CivilizationKind kind) => kind switch
    {
        CivilizationKind.DwarvenMountainhome => DfEntityEthicProfile.CreateDwarvenEthics(),
        CivilizationKind.ElvenForestRetreat => DfEntityEthicProfile.CreateElvenEthics(),
        CivilizationKind.HumanKingdom => DfEntityEthicProfile.CreateHumanEthics(),
        _ => DfEntityEthicProfile.CreateHumanEthics()
    };
}
