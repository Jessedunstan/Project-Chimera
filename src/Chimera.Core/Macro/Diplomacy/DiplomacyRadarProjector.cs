using System;
using Chimera.Core.Macro.History;

namespace Chimera.Core.Macro.Diplomacy;

/// <summary>
/// High-performance 0-allocation cartographic diplomacy &amp; territorial radar projector.
/// Evaluates spatial bearings, peripheral perimeter clamping, civilizational sovereignty boundaries,
/// and frontier battle skirmishes for the HUD minimap radar.
/// Enforces Law I (Pure C# Core), Law IV (Voxel Primacy), and Law XI (DF Living History).
/// </summary>
public static class DiplomacyRadarProjector
{
    public const int MaxProjectedBlips = 32;

    /// <summary>
    /// Builds the radar beacons from the world history, zero allocation. Order: the present-day realms (a living realm is a capital,
    /// a realm in ruins is a ruin marker), the spires, the newest frontier battles while the count is below <paramref name="battleLimit"/>,
    /// then the other ruin sites from the newest fall back. Returns the number of beacons written.
    /// </summary>
    public static int BuildHistoryBeacons(
        ReadOnlySpan<HistoricalCivilizationRecord> civs,
        ReadOnlySpan<NecromancerSpireRecord> spires,
        ReadOnlySpan<HistoricalRuinSite> ruins,
        HistoricalLedger? ledger,
        int battleLimit,
        Span<DiplomacyRadarBeacon> output)
    {
        int n = 0;
        for (int i = 0; i < civs.Length && n < output.Length; i++)
        {
            var kind = civs[i].IsActive != 0 ? RadarBeaconKind.CivilizationCapital : RadarBeaconKind.RuinSite;
            output[n++] = new DiplomacyRadarBeacon(kind, (byte)civs[i].CivilizationId, civs[i].CapitalX, civs[i].CapitalY, civs[i].CapitalZ, civs[i].Name);
        }

        for (int i = 0; i < spires.Length && n < output.Length; i++)
        {
            output[n++] = new DiplomacyRadarBeacon(
                RadarBeaconKind.NecromancerSpire,
                5, // Necromancer Coven
                spires[i].LocationX, spires[i].LocationY, spires[i].LocationZ,
                spires[i].TowerName);
        }

        if (ledger != null)
        {
            for (int i = ledger.Count - 1; i >= 0 && n < Math.Min(battleLimit, output.Length); i--) // the newest battles first
            {
                ref readonly var evt = ref ledger.GetEvent(i);
                if (evt.EventType == HistoricalEventType.FieldBattle)
                {
                    output[n++] = new DiplomacyRadarBeacon(
                        RadarBeaconKind.FrontierBattlefield,
                        (byte)evt.PrimaryEntityId,
                        evt.LocationX, evt.LocationY, evt.LocationZ,
                        new FixedString64("Frontier Battle"));
                }
            }
        }

        for (int r = ruins.Length - 1; r >= 0 && n < output.Length; r--)
        {
            ref readonly var ruin = ref ruins[r];
            bool shown = false;
            for (int i = 0; i < civs.Length && !shown; i++)
            {
                shown = civs[i].IsActive == 0 && civs[i].CapitalX == ruin.X && civs[i].CapitalZ == ruin.Z;
            }
            if (shown) continue;
            output[n++] = new DiplomacyRadarBeacon(RadarBeaconKind.RuinSite, (byte)ruin.LineageId, ruin.X, ruin.Y, ruin.Z, ruin.RealmName);
        }
        return n;
    }

    /// <summary>
    /// Projects active world beacons (capitals, battlefields, necromancer spires) onto the 2D radar disc.
    /// If a beacon is beyond <paramref name="radiusMeters"/>, it is clamped to the outer perimeter ring (unit circle).
    /// Operates with zero heap allocations.
    /// </summary>
    public static void ProjectBeacons(
        int playerX,
        int playerZ,
        float radiusMeters,
        ReadOnlySpan<DiplomacyRadarBeacon> beacons,
        Span<RadarProjectedBlip> output,
        out int writtenCount)
    {
        writtenCount = 0;
        if (beacons.IsEmpty || output.IsEmpty || radiusMeters <= 0.1f)
        {
            return;
        }

        int max = Math.Min(beacons.Length, output.Length);
        for (int i = 0; i < max; i++)
        {
            ref readonly var b = ref beacons[i];
            float dx = b.WorldX - playerX;
            float dz = b.WorldZ - playerZ;
            float dist = MathF.Sqrt((dx * dx) + (dz * dz));

            // Top of 2D radar is North (-Z in Godot 3D space); Bottom is South (+Z).
            // Right is East (+X); Left is West (-X).
            float normX;
            float normY;
            bool isPerimeter;

            if (dist <= radiusMeters)
            {
                // Landmark is inside radar disc
                normX = dx / radiusMeters;
                normY = dz / radiusMeters;
                isPerimeter = false;
            }
            else
            {
                // Landmark is on horizon; clamp to perimeter bezel
                float invDist = 1.0f / (dist > 0.001f ? dist : 0.001f);
                normX = dx * invDist;
                normY = dz * invDist;
                isPerimeter = true;
            }

            // Bearing angle from North (0 = North, PI/2 = East, PI = South, -PI/2 = West)
            float bearing = MathF.Atan2(dx, -dz);

            output[writtenCount++] = new RadarProjectedBlip(
                b.Kind,
                b.CivId,
                isPerimeter,
                normX,
                normY,
                dist,
                bearing,
                b.Label);
        }
    }

    /// <summary>
    /// Evaluates dominant territorial sovereignty and border friction at the player's 2D coordinates.
    /// Identifies contested frontier skirmish zones between Goblins and peaceful civilizations.
    /// </summary>
    public static void EvaluateTerritorialSovereignty(
        int playerX,
        int playerZ,
        ReadOnlySpan<HistoricalCivilizationRecord> civs,
        out byte dominantCivId,
        out float borderFriction,
        out string territoryName)
    {
        dominantCivId = 0;
        borderFriction = 0.0f;
        territoryName = "Wilderness Frontier";

        if (civs.IsEmpty)
        {
            return;
        }

        float nearestDistSq = float.MaxValue;
        float secondDistSq = float.MaxValue;
        int nearestIdx = 0;
        int secondIdx = 0;

        for (int i = 0; i < civs.Length; i++)
        {
            float dx = civs[i].CapitalX - playerX;
            float dz = civs[i].CapitalZ - playerZ;
            float dsq = (dx * dx) + (dz * dz);

            if (dsq < nearestDistSq)
            {
                secondDistSq = nearestDistSq;
                secondIdx = nearestIdx;
                nearestDistSq = dsq;
                nearestIdx = i;
            }
            else if (dsq < secondDistSq)
            {
                secondDistSq = dsq;
                secondIdx = i;
            }
        }

        dominantCivId = (byte)civs[nearestIdx].CivilizationId;
        float dist1 = MathF.Sqrt(nearestDistSq);
        float dist2 = MathF.Sqrt(secondDistSq);

        // Border friction increases when equidistant between two civilizations
        float deltaDist = MathF.Abs(dist1 - dist2);
        if (deltaDist < 90.0f)
        {
            // Close to the border boundary between two factions
            borderFriction = Math.Clamp(1.0f - (deltaDist / 90.0f), 0.0f, 1.0f);
            byte otherCiv = (byte)civs[secondIdx].CivilizationId;
            if (dominantCivId == 4 || otherCiv == 4)
            {
                territoryName = "Contested Goblin Warpath Frontier";
            }
            else
            {
                territoryName = "Neutral Frontier Border";
            }
        }
        else
        {
            territoryName = civs[nearestIdx].SpeciesId switch
            {
                1 => "Dwarven Bastion Domain",
                2 => "Elven Emerald Canopy",
                3 => "Kingdom of Golden Plains",
                4 => "Ash Pit Legion Marches",
                _ => "Sovereign Territory"
            };
        }
    }
}
