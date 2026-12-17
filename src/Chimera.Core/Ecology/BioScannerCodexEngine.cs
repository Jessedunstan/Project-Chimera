using System;
using System.Collections.Generic;
using System.Numerics;
using Chimera.Core.Ecology.Anatomy;

namespace Chimera.Core.Ecology;

public readonly record struct MarineCodexEntry(
    CreatureSpeciesId SpeciesId,
    string CanonicalAssetId,
    string DisplayName,
    float RecordedDepthMeters,
    float BaseMassKg,
    int BoneCount,
    int TendonCount,
    int SeverPointCount);

/// <summary>
/// Pure C# Naturalist Bio-Scanner &amp; Marine Discovery Codex.
/// Scans nearest realized marine creature against <see cref="BasicCreatureRigCatalog"/>
/// and logs persistent anatomical &amp; ecological telemetry.
/// </summary>
public sealed class BioScannerCodexEngine
{
    private readonly Dictionary<CreatureSpeciesId, MarineCodexEntry> _discovered = new();
    public int DiscoveredCount => _discovered.Count;
    public IReadOnlyDictionary<CreatureSpeciesId, MarineCodexEntry> Discovered => _discovered;

    public bool TryScanNearest(
        Vector3 scannerPos,
        ReadOnlySpan<MarineCreatureRenderState> creatures,
        float maxRangeMeters,
        out MarineCodexEntry entry,
        out bool newlyDiscovered)
    {
        float bestDistSq = maxRangeMeters * maxRangeMeters;
        int bestIdx = -1;
        for (int i = 0; i < creatures.Length; i++)
        {
            float dSq = Vector3.DistanceSquared(scannerPos, creatures[i].Position);
            if (dSq < bestDistSq)
            {
                bestDistSq = dSq;
                bestIdx = i;
            }
        }

        if (bestIdx < 0)
        {
            entry = default;
            newlyDiscovered = false;
            return false;
        }

        var c = creatures[bestIdx];
        var all = BasicCreatureRigCatalog.AllBlueprints;
        CreatureRigBlueprint? matched = null;
        for (int i = 0; i < all.Length; i++)
        {
            if (all[i].SpeciesId == c.SpeciesId)
            {
                matched = all[i];
                break;
            }
        }

        entry = new MarineCodexEntry(
            SpeciesId: c.SpeciesId,
            CanonicalAssetId: matched?.AssetId ?? $"cre_marine_{c.SpeciesId.ToString().ToLowerInvariant()}_v1",
            DisplayName: matched?.DisplayName ?? c.SpeciesId.ToString(),
            RecordedDepthMeters: c.DepthMeters,
            BaseMassKg: matched?.BaseMassKg ?? 100f,
            BoneCount: matched?.Bones.Length ?? 0,
            TendonCount: matched?.Tendons.Length ?? 0,
            SeverPointCount: matched?.SeverPoints.Length ?? 0);

        newlyDiscovered = !_discovered.ContainsKey(c.SpeciesId);
        _discovered[c.SpeciesId] = entry;
        return true;
    }
}
