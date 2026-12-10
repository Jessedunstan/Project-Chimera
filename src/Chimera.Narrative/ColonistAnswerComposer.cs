using System;
using System.Globalization;
using System.Text;
using Chimera.Core.Micro.AI;
using Chimera.Core.Micro.Anatomy;
using Chimera.Core.Micro.Psychology;
using Chimera.Core.Micro.Thoughts;

namespace Chimera.Narrative;

/// <summary>What the player asks a colonist.</summary>
public enum ColonistQuestion : byte
{
    General = 0,
    Greeting = 1,
    Feeling = 2,
    Needs = 3,
    Job = 4,
    Wounds = 5,
    Opinion = 6
}

/// <summary>
/// The real simulation state of one colonist, copied on the main thread for one answer.
/// All fractions are 0 to 1. <see cref="OpinionOfHero"/> is -100 to 100 (the social matrix range).
/// </summary>
public readonly record struct ColonistSpeechState(
    string Name,
    TraitPsychologyProfile Profile,
    float Mood,
    bool IsInMentalBreak,
    float FoodSaturation,
    float RestEnergy,
    float JoyLevel,
    float ComfortLevel,
    PawnJobKind Job,
    float HealthFraction,
    float Pain,
    int LostParts,
    int WoundedParts,
    float OpinionOfHero,
    ThoughtMemoryDefId StrongestThought,
    float StrongestThoughtMood)
{
    /// <summary>Counts the body parts with no function (lost) and with less than full function (wounded).</summary>
    public static void CountParts(in PawnHealthSet health, out int lost, out int wounded)
    {
        lost = 0;
        wounded = 0;
        for (int p = 0; p < PawnBodyPartRegistry.TotalParts; p++)
        {
            float efficiency = health.GetPartEfficiency((PawnBodyPartIndex)p);
            if (efficiency <= 0.0f) lost++;
            else if (efficiency < 1.0f) wounded++;
        }
    }
}

/// <summary>A composed answer: the text, a tone name for the speech bubble, and the question it answers.</summary>
public readonly record struct ColonistAnswer(string Text, string Tone, ColonistQuestion Question);

/// <summary>
/// Deterministic colonist answer composer. The real state of the colonist chooses the facts; the continuous
/// personality and mood values choose and shape the words (warmth, length, opener, closer). No random text:
/// the same state and question always give the same answer.
/// </summary>
public static class ColonistAnswerComposer
{
    private const float OpinionRange = 100.0f; // the social matrix clamps opinion to -100..100

    // Word ladders: a continuous value from 0 to 1 selects one word. The first word is the lowest value.
    private static readonly string[] MoodWords = { "miserable", "low", "uneasy", "fair", "content", "happy", "glad as a full keg" };
    private static readonly string[] HungerWords = { "starving", "very hungry", "hungry", "a bit peckish", "fed", "full" };
    private static readonly string[] RestWords = { "dead on my feet", "worn out", "tired", "rested", "fresh" };
    private static readonly string[] JoyWords = { "bored stiff", "bored", "fine for fun", "well amused" };
    private static readonly string[] ComfortWords = { "aching all over", "stiff", "comfortable enough", "comfortable" };
    private static readonly string[] HealthWords = { "I am near death.", "I am badly hurt.", "I am hurt.", "Only some bruises.", "Not a scratch on me." };
    private static readonly string[] PainWords = { "a dull ache", "a sharp pain", "a terrible pain" };
    private static readonly string[] OpinionWords = { "I cannot stand you.", "I do not trust you.", "You are all right, I suppose.", "I like you.", "You are a true friend." };
    private static readonly string[] Openers = { "What do you want?", "Hmph.", "Hail.", "Well met.", "Ah, my friend!" };
    private static readonly string[] Closers = { "Now leave me be.", "Is that all?", "Mind the deep shafts.", "Stone keep you.", "Good to see you!" };
    private static readonly string[] Tones = { "Hostile", "Sour", "Reserved", "Friendly", "Warm" };

    private static readonly string[] WoundWords = { "hurt", "wound", "wounds", "injured", "injury", "injuries", "health", "bleeding", "pain", "hurting" };
    private static readonly string[] NeedWords = { "need", "needs", "want", "hungry", "tired", "thirsty", "eat", "sleep" };
    private static readonly string[] JobWords = { "doing", "job", "work", "working", "busy", "task" };
    private static readonly string[] OpinionPhrases = { "think of me", "like me", "about me", "trust me", "of me" };
    private static readonly string[] FeelingWords = { "feel", "feeling", "mood", "happy", "sad", "okay", "ok", "how are you" };
    private static readonly string[] GreetingWords = { "hello", "hi", "hail", "greetings", "hey", "well met", "good morning", "good day" };

    /// <summary>Finds what the sentence asks. Matching ignores case and uses whole words.</summary>
    public static ColonistQuestion Classify(string sentence)
    {
        string text = " " + Normalize(sentence) + " ";
        if (ContainsAny(text, OpinionPhrases)) return ColonistQuestion.Opinion;
        if (ContainsAny(text, WoundWords)) return ColonistQuestion.Wounds;
        if (ContainsAny(text, NeedWords)) return ColonistQuestion.Needs;
        if (ContainsAny(text, JobWords)) return ColonistQuestion.Job;
        if (ContainsAny(text, FeelingWords)) return ColonistQuestion.Feeling;
        if (ContainsAny(text, GreetingWords)) return ColonistQuestion.Greeting;
        return ColonistQuestion.General;
    }

    /// <summary>Composes the answer of the colonist from the state.</summary>
    public static ColonistAnswer Compose(in ColonistSpeechState s, ColonistQuestion question)
    {
        if (s.IsInMentalBreak)
        {
            return new ColonistAnswer("Leave me alone! I can't take this anymore!", "Breaking", question);
        }

        float opinion01 = Math.Clamp((s.OpinionOfHero + OpinionRange) / (2.0f * OpinionRange), 0.0f, 1.0f);
        float warmth = (s.Profile.Agreeableness + s.Mood + opinion01) / 3.0f;
        // Talkative and happy colonists say more; a quiet or low colonist says one clause.
        float talk = s.Profile.Extraversion * (0.5f + 0.5f * s.Mood);
        int clauses = 1 + Index(talk, 3);

        var sb = new StringBuilder();
        bool warmOpen = question == ColonistQuestion.Greeting || clauses >= 3;
        if (warmOpen) Append(sb, Ladder(Openers, warmth));

        switch (question)
        {
            case ColonistQuestion.Greeting:
                Append(sb, $"{s.Name} here.");
                if (clauses >= 2) Append(sb, $"I feel {Ladder(MoodWords, s.Mood)}.");
                break;

            case ColonistQuestion.Needs:
            {
                LowestNeeds(in s, out int first, out int second);
                Append(sb, NeedSentence(in s, first));
                if (clauses >= 2) Append(sb, NeedSentence(in s, second));
                break;
            }

            case ColonistQuestion.Job:
                Append(sb, $"I am {JobPhrase(s.Job)}.");
                if (clauses >= 2) Append(sb, $"I feel {Ladder(MoodWords, s.Mood)} about it.");
                break;

            case ColonistQuestion.Wounds:
                if (s.LostParts > 0) Append(sb, s.LostParts == 1 ? "I have lost a body part." : $"I have lost {s.LostParts} body parts.");
                else Append(sb, Ladder(HealthWords, s.HealthFraction));
                if (s.Pain > 0.0f && clauses >= 2) Append(sb, $"I feel {Ladder(PainWords, s.Pain)}.");
                else if (s.WoundedParts > 0 && clauses >= 2) Append(sb, s.WoundedParts == 1 ? "One part is not right." : $"{s.WoundedParts} parts are not right.");
                break;

            case ColonistQuestion.Opinion:
                Append(sb, Ladder(OpinionWords, opinion01));
                break;

            default: // Feeling and General
            {
                Append(sb, $"I feel {Ladder(MoodWords, s.Mood)}.");
                if (clauses >= 2)
                {
                    if (s.StrongestThought != ThoughtMemoryDefId.None) Append(sb, ThoughtSentence(s.StrongestThought));
                    else
                    {
                        LowestNeeds(in s, out int first, out _);
                        Append(sb, NeedSentence(in s, first));
                    }
                }
                break;
            }
        }

        if (clauses >= 3) Append(sb, Ladder(Closers, warmth));
        return new ColonistAnswer(sb.ToString(), Ladder(Tones, warmth), question);
    }

    /// <summary>The facts and the personality values as one line, for the humanizer prompt.</summary>
    public static string DescribeFacts(in ColonistSpeechState s, ColonistQuestion question)
    {
        var c = CultureInfo.InvariantCulture;
        return string.Format(c,
            "name={0}; question={1}; mood={2:F2}; mental_break={3}; food={4:F2}; rest={5:F2}; joy={6:F2}; comfort={7:F2}; job={8}; health={9:F2}; pain={10:F2}; lost_parts={11}; wounded_parts={12}; opinion_of_player={13:F0}; recent_thought={14}; agreeableness={15:F2}; extraversion={16:F2}; neuroticism={17:F2}; conscientiousness={18:F2}; openness={19:F2}",
            s.Name, question, s.Mood, s.IsInMentalBreak ? "yes" : "no", s.FoodSaturation, s.RestEnergy, s.JoyLevel, s.ComfortLevel, s.Job,
            s.HealthFraction, s.Pain, s.LostParts, s.WoundedParts, s.OpinionOfHero, s.StrongestThought,
            s.Profile.Agreeableness, s.Profile.Extraversion, s.Profile.Neuroticism, s.Profile.Conscientiousness, s.Profile.Openness);
    }

    private static void LowestNeeds(in ColonistSpeechState s, out int first, out int second)
    {
        // 0 = food, 1 = rest, 2 = joy, 3 = comfort. Ties keep this order.
        Span<float> v = stackalloc float[] { s.FoodSaturation, s.RestEnergy, s.JoyLevel, s.ComfortLevel };
        first = 0;
        for (int i = 1; i < v.Length; i++) if (v[i] < v[first]) first = i;
        second = first == 0 ? 1 : 0;
        for (int i = 0; i < v.Length; i++) if (i != first && v[i] < v[second]) second = i;
    }

    private static string NeedSentence(in ColonistSpeechState s, int need) => need switch
    {
        0 => $"Food: I am {Ladder(HungerWords, s.FoodSaturation)}.",
        1 => $"Sleep: I am {Ladder(RestWords, s.RestEnergy)}.",
        2 => $"Fun: I am {Ladder(JoyWords, s.JoyLevel)}.",
        _ => $"Comfort: I am {Ladder(ComfortWords, s.ComfortLevel)}."
    };

    private static string ThoughtSentence(ThoughtMemoryDefId thought) => thought switch
    {
        ThoughtMemoryDefId.KindWords => "Someone spoke kindly to me.",
        ThoughtMemoryDefId.Chitchat => "A little chat cheered me.",
        ThoughtMemoryDefId.DeepTalk => "I had a good deep talk.",
        ThoughtMemoryDefId.Slighted => "I was slighted, and I remember it.",
        ThoughtMemoryDefId.Insulted => "I was insulted, and I remember it.",
        ThoughtMemoryDefId.SocialFight => "I was in a fight.",
        ThoughtMemoryDefId.AteLavishMeal => "I ate a fine meal.",
        ThoughtMemoryDefId.WitnessedDeath => "I saw someone die.",
        ThoughtMemoryDefId.ObservedCorpse => "I saw a corpse.",
        ThoughtMemoryDefId.Catharsis => "I let it all out, and I feel lighter.",
        ThoughtMemoryDefId.RescuedMe => "Someone rescued me.",
        _ => $"I keep thinking about it: {thought}."
    };

    private static string JobPhrase(PawnJobKind job) => job switch
    {
        PawnJobKind.Idle => "idle, waiting for work",
        PawnJobKind.SeekFood => "going to eat",
        PawnJobKind.SeekBed => "going to my bed",
        PawnJobKind.SeekRecreation => "taking a break for some fun",
        PawnJobKind.ExecuteBreakDirective => "not myself right now",
        PawnJobKind.FleeHazard => "running from danger",
        PawnJobKind.MineVoxel => "mining",
        PawnJobKind.ClearSilt => "clearing silt",
        PawnJobKind.FellFlora => "cutting down plants",
        PawnJobKind.SmoothRock => "smoothing rock",
        PawnJobKind.ConstructStructure => "building",
        PawnJobKind.HarvestCrop => "harvesting crops",
        PawnJobKind.HaulToStockpile => "hauling to the stockpile",
        _ => job.ToString()
    };

    private static int Index(float value01, int count) => Math.Clamp((int)(Math.Clamp(value01, 0.0f, 1.0f) * count), 0, count - 1);

    private static string Ladder(string[] words, float value01) => words[Index(value01, words.Length)];

    private static void Append(StringBuilder sb, string clause)
    {
        if (sb.Length > 0) sb.Append(' ');
        sb.Append(clause);
    }

    private static string Normalize(string sentence)
    {
        var sb = new StringBuilder(sentence.Length);
        bool space = false;
        foreach (char ch in sentence.ToLowerInvariant())
        {
            if (char.IsLetterOrDigit(ch))
            {
                sb.Append(ch);
                space = false;
            }
            else if (!space)
            {
                sb.Append(' ');
                space = true;
            }
        }
        return sb.ToString().Trim();
    }

    private static bool ContainsAny(string paddedText, string[] phrases)
    {
        foreach (string p in phrases)
        {
            if (paddedText.Contains(" " + p + " ", StringComparison.Ordinal)) return true;
        }
        return false;
    }
}
