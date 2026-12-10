using System;
using System.Numerics;

namespace Chimera.Core.Macro.Settlements;

/// <summary>What an elf talks about. Each topic comes from the real state of the elf or of its settlement.</summary>
public enum ElvenSpeechTopic : byte
{
    ChildBorn = 0,
    ElderDied = 1,
    KinStarved = 2,
    Hungry = 3,
    Tired = 4,
    LongsForSong = 5,
    SingsTheStair = 6,
    SingsATalan = 7,
    SingsAChamber = 8,
    SingsABridge = 9,
    SingsWithTheChoir = 10,
    TendsTheTree = 11,
    Mourns = 12,
    KeepsWatch = 13,
    Forages = 14,
    Rests = 15,
    ChildPlays = 16,
    ChildAsks = 17
}

/// <summary>
/// A small fixed set of speech lines for the elves. <see cref="ChooseTopic"/> picks the topic from the state of one elf
/// with fixed rules (no random choice): a recent birth or death in the settlement first, then a need that is less than
/// half full (the strongest need speaks), then the current activity. The lines are constant strings (no allocation).
/// </summary>
public static class ElvenSpeech
{
    // A normalized need below the middle of its [0..1] range is the one an elf talks about.
    private const float NeedSpeaksBelow = 0.5f;

    private static readonly string[] Lines =
    {
        "A child is born in the grove! The trees sing with us.",
        "One of our elders has gone into the West. The grove is quieter.",
        "One of us died of hunger and weariness. Spare our trees.",
        "I am hungry. The leaves of this tree must feed me soon.",
        "I am weary. My chamber in the heartwood calls me.",
        "I have not sung the wood for too long.",
        "We sing a stair into the bark, so that you can climb to us.",
        "Hear it? The talan grows under our song.",
        "We open a chamber in the heartwood, one grain at a time.",
        "A bridge of living wood grows toward the next tree.",
        "There is nothing left to grow. We sing for the joy of it.",
        "This tree is wounded. I sing its wood whole again.",
        "We mourn the harm done to our trees.",
        "I watch the grove. Walk softly among the redwoods.",
        "The leaves here are sweet and many.",
        "Let me rest. The heartwood keeps me warm.",
        "I am small now, but one day I will sing a whole talan!",
        "Are you from beyond the forest? Your ears are so round!"
    };

    public static int TopicCount => Lines.Length;

    public static string GetLine(ElvenSpeechTopic topic) => Lines[(int)topic];

    /// <summary>
    /// Picks the topic of elf <paramref name="elfIndex"/> at <paramref name="tick"/>. A birth or death counts as recent
    /// for <paramref name="recentEventTicks"/> ticks.
    /// </summary>
    public static ElvenSpeechTopic ChooseTopic(ElvenSettlementEngine engine, int elfIndex, ulong tick, ulong recentEventTicks)
    {
        ArgumentNullException.ThrowIfNull(engine);

        if (engine.LastLifeEvent != ElvenLifeEvent.None && tick - engine.LastLifeEventTick <= recentEventTicks)
        {
            return engine.LastLifeEvent switch
            {
                ElvenLifeEvent.Birth => ElvenSpeechTopic.ChildBorn,
                ElvenLifeEvent.DeathOfAge => ElvenSpeechTopic.ElderDied,
                _ => ElvenSpeechTopic.KinStarved
            };
        }

        // X = rest, Y = satiety, Z = communion (song).
        Vector3 needs = engine.GetElfNeeds(elfIndex);
        float lowest = MathF.Min(needs.X, MathF.Min(needs.Y, needs.Z));
        if (lowest < NeedSpeaksBelow)
        {
            if (lowest == needs.Y)
            {
                return ElvenSpeechTopic.Hungry;
            }

            return lowest == needs.X ? ElvenSpeechTopic.Tired : ElvenSpeechTopic.LongsForSong;
        }

        if (engine.IsElfChild(elfIndex))
        {
            return engine.GetElfActivity(elfIndex) == ElvenActivity.Rest ? ElvenSpeechTopic.ChildPlays : ElvenSpeechTopic.ChildAsks;
        }

        switch (engine.GetElfActivity(elfIndex))
        {
            case ElvenActivity.SongShape:
            {
                int job = engine.GetElfTargetJob(elfIndex);
                if (job < 0)
                {
                    return ElvenSpeechTopic.SingsWithTheChoir;
                }

                return engine.Settlement.Jobs[job].Kind switch
                {
                    ElvenGrowthJobKind.Stair => ElvenSpeechTopic.SingsTheStair,
                    ElvenGrowthJobKind.Talan => ElvenSpeechTopic.SingsATalan,
                    ElvenGrowthJobKind.Landing => ElvenSpeechTopic.SingsAChamber,
                    _ => ElvenSpeechTopic.SingsABridge
                };
            }

            case ElvenActivity.Tend:
                return ElvenSpeechTopic.TendsTheTree;
            case ElvenActivity.Mourn:
                return ElvenSpeechTopic.Mourns;
            case ElvenActivity.Forage:
                return ElvenSpeechTopic.Forages;
            case ElvenActivity.Rest:
                return ElvenSpeechTopic.Rests;
            default:
                return ElvenSpeechTopic.KeepsWatch;
        }
    }

    /// <summary>
    /// Index of the elf nearest to <paramref name="listener"/> within <paramref name="rangeM"/>, or -1.
    /// </summary>
    public static int FindNearestElf(ElvenSettlementEngine engine, Vector3 listener, float rangeM)
    {
        ArgumentNullException.ThrowIfNull(engine);
        int best = -1;
        float bestDistSq = rangeM * rangeM;
        for (int i = 0; i < engine.Population; i++)
        {
            float distSq = Vector3.DistanceSquared(engine.GetElfPosition(i), listener);
            if (distSq <= bestDistSq)
            {
                bestDistSq = distSq;
                best = i;
            }
        }
        return best;
    }
}
