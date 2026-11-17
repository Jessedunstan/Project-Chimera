using System;
using System.Runtime.InteropServices;

namespace Chimera.Core.Macro.History;

/// <summary>
/// Unmanaged synoptic streamgraph sample representing relative civilizational/faction power
/// at a discrete historical snapshot.
/// Guarantees exact normalized partition of unity (sum = 1.0f) and 0-byte GC allocations.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public readonly struct SynopticStreamSample : IEquatable<SynopticStreamSample>
{
    public long WorldTick { get; }
    public float DwarvenShare { get; }
    public float ElvenShare { get; }
    public float GoblinShare { get; }
    public float HumanShare { get; }

    public SynopticStreamSample(long worldTick, float dwarven, float elven, float goblin, float human)
    {
        WorldTick = worldTick;
        float total = dwarven + elven + goblin + human;
        if (total > 0.0001f)
        {
            float inv = 1.0f / total;
            DwarvenShare = dwarven * inv;
            ElvenShare = elven * inv;
            GoblinShare = goblin * inv;
            HumanShare = 1.0f - (DwarvenShare + ElvenShare + GoblinShare); // Exact residual conservation
        }
        else
        {
            DwarvenShare = 0.25f;
            ElvenShare = 0.25f;
            GoblinShare = 0.25f;
            HumanShare = 0.25f;
        }
    }

    public float GetShare(int factionIndex) => factionIndex switch
    {
        0 => DwarvenShare,
        1 => ElvenShare,
        2 => GoblinShare,
        3 => HumanShare,
        _ => 0.0f
    };

    public bool Equals(SynopticStreamSample other)
    {
        return WorldTick == other.WorldTick &&
               MathF.Abs(DwarvenShare - other.DwarvenShare) < 0.0001f &&
               MathF.Abs(ElvenShare - other.ElvenShare) < 0.0001f &&
               MathF.Abs(GoblinShare - other.GoblinShare) < 0.0001f &&
               MathF.Abs(HumanShare - other.HumanShare) < 0.0001f;
    }

    public override bool Equals(object? obj) => obj is SynopticStreamSample other && Equals(other);

    public override int GetHashCode() => HashCode.Combine(WorldTick, DwarvenShare, ElvenShare, GoblinShare, HumanShare);
}
