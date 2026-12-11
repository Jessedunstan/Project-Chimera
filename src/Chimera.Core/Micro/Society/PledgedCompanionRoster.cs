using System;
using System.Collections.Generic;
using System.Numerics;
using Chimera.Core.Macro.Anatomy;
using Chimera.Core.Macro.Architecture;
using Chimera.Core.Macro.Flora;
using Chimera.Core.Macro.Materials;
using Chimera.Core.MathEngine;
using Chimera.Core.Micro.AI;
using Chimera.Core.Micro.Anatomy;
using Chimera.Core.Micro.Kinematics;
using Chimera.Core.Navigation;
using Chimera.Core.Physics;
using Chimera.Core.Voxels;
using Chimera.Core.Micro.Needs;
using Chimera.Core.Micro.Psychology;
using Chimera.Core.Micro.Thoughts;

namespace Chimera.Core.Micro.Society;

/// <summary>The oath state of a companion toward the Hero.</summary>
public enum CompanionOathState : byte
{
    Stranger = 0,
    Acquainted = 1,
    Pledged = 2,
    OathBroken = 3
}

/// <summary>What a companion does now.</summary>
public enum CompanionActivity : byte
{
    /// <summary>Not pledged (or the oath is broken): the companion does no work for the Hero.</summary>
    Idle = 0,
    Working = 1,
    WalkingToRest = 2,
    Resting = 3,
    WalkingToMeal = 4,
    /// <summary>The food need is at 0 and the stockpile has no food: the companion stops work until food comes.</summary>
    Hungry = 5,
    /// <summary>Back to work: the companion walks to its crew builder; the builder starts work when it arrives.</summary>
    WalkingToWork = 6,
    /// <summary>Hungry with no food in the stockpile surplus: the companion walks to a mature Plump Helmet crop.</summary>
    WalkingToForage = 7
}

/// <summary>Real game events that change the opinion of a companion about the Hero.</summary>
public enum CompanionEvent : byte
{
    Chitchat = 0,
    DeepTalk = 1,
    KindWords = 2,
    Slighted = 3,
    Insulted = 4,
    SocialFight = 5,
    /// <summary>A Serenity blessing of the faith reservoir.</summary>
    Blessed = 6,
    /// <summary>A Mending blessing or a heal.</summary>
    Mended = 7,
    /// <summary>The companion saw the Hero defeat a hostile creature.</summary>
    HeroDefended = 8,
    /// <summary>The companion saw someone of the colony die.</summary>
    WitnessedDeath = 9,
    /// <summary>The companion saw the Hero fall. Grief: a mood thought, no opinion change (it does not blame the Hero).</summary>
    HeroFell = 10,
    /// <summary>The companion saw the Hero come back after a fall. Relief: a mood thought, no opinion change.</summary>
    HeroReturned = 11
}

public enum CompanionPledgeAnswerKind : byte
{
    Accepted = 0,
    RenewedOath = 1,
    AlreadyPledged = 2,
    DoNotKnowYou = 3,
    NotYet = 4
}

/// <summary>The answer of a companion when the Hero asks for the oath.</summary>
public readonly record struct CompanionPledgeAnswer(
    CompanionPledgeAnswerKind Kind,
    float Opinion,
    float Threshold,
    ThoughtMemoryDefId StrongestMemory,
    float StrongestMemoryOpinion);

/// <summary>A copy of the state of one companion for the main thread.</summary>
public readonly record struct CompanionStatus(
    string Name,
    CompanionOathState Oath,
    float Opinion,
    float PledgeThreshold,
    PawnTraitFlags Traits,
    CompanionActivity Activity,
    string Home,
    float Rest,
    float Food,
    StagedThoughtDefId LastRestThought,
    StagedThoughtDefId LastMealThought,
    Vector3 Position);

/// <summary>The slider values of the companion roster (sliders 890-909).</summary>
public readonly struct PledgedCompanionSettings
{
    public readonly int Capacity;
    public readonly int PledgedAtStart;
    public readonly float OpinionBaseline;
    public readonly float PledgeBaseThreshold;
    public readonly float PledgePersonalityWeight;
    public readonly float PledgeTraitWeight;
    public readonly float OathBreakThreshold;
    public readonly float OathBreakSeconds;
    public readonly float NeedSeekThreshold;
    public readonly float WalkSpeed;
    private readonly float _chitchat, _deepTalk, _kindWords, _slighted, _insulted, _socialFight, _blessed, _mended, _heroDefended, _witnessedDeath;

    private PledgedCompanionSettings(ContinuousParameterBank bank)
    {
        Capacity = Math.Clamp((int)MathF.Round(bank.GetSliderValue(SliderId.CompanionRosterCapacity)), 1, PledgedCompanionRoster.MaxCompanions);
        PledgedAtStart = Math.Clamp((int)MathF.Round(bank.GetSliderValue(SliderId.CompanionsPledgedAtStart)), 0, Capacity);
        OpinionBaseline = bank.GetSliderValue(SliderId.CompanionOpinionBaseline);
        PledgeBaseThreshold = bank.GetSliderValue(SliderId.CompanionPledgeBaseThreshold);
        PledgePersonalityWeight = bank.GetSliderValue(SliderId.CompanionPledgePersonalityWeight);
        PledgeTraitWeight = bank.GetSliderValue(SliderId.CompanionPledgeTraitWeight);
        OathBreakThreshold = bank.GetSliderValue(SliderId.CompanionOathBreakThreshold);
        OathBreakSeconds = bank.GetSliderValue(SliderId.CompanionOathBreakSeconds);
        NeedSeekThreshold = bank.GetSliderValue(SliderId.CompanionNeedSeekThreshold);
        WalkSpeed = bank.GetSliderValue(SliderId.CompanionWalkSpeed);
        _chitchat = bank.GetSliderValue(SliderId.CompanionOpinionChitchat);
        _deepTalk = bank.GetSliderValue(SliderId.CompanionOpinionDeepTalk);
        _kindWords = bank.GetSliderValue(SliderId.CompanionOpinionKindWords);
        _slighted = bank.GetSliderValue(SliderId.CompanionOpinionSlighted);
        _insulted = bank.GetSliderValue(SliderId.CompanionOpinionInsulted);
        _socialFight = bank.GetSliderValue(SliderId.CompanionOpinionSocialFight);
        _blessed = bank.GetSliderValue(SliderId.CompanionOpinionBlessed);
        _mended = bank.GetSliderValue(SliderId.CompanionOpinionMended);
        _heroDefended = bank.GetSliderValue(SliderId.CompanionOpinionHeroDefended);
        _witnessedDeath = bank.GetSliderValue(SliderId.CompanionOpinionWitnessedDeath);
    }

    public static PledgedCompanionSettings Default { get; } = FromBank(new ContinuousParameterBank());

    public static PledgedCompanionSettings FromBank(ContinuousParameterBank bank)
    {
        ArgumentNullException.ThrowIfNull(bank);
        return new PledgedCompanionSettings(bank);
    }

    /// <summary>The opinion change (slider value) of one event.</summary>
    public float GetOpinionDelta(CompanionEvent e) => e switch
    {
        CompanionEvent.Chitchat => _chitchat,
        CompanionEvent.DeepTalk => _deepTalk,
        CompanionEvent.KindWords => _kindWords,
        CompanionEvent.Slighted => _slighted,
        CompanionEvent.Insulted => _insulted,
        CompanionEvent.SocialFight => _socialFight,
        CompanionEvent.Blessed => _blessed,
        CompanionEvent.Mended => _mended,
        CompanionEvent.HeroDefended => _heroDefended,
        CompanionEvent.WitnessedDeath => _witnessedDeath,
        _ => 0.0f
    };
}

/// <summary>
/// The pledged companions of the Hero: the 7 builders of the colony as people. Each companion has a name, a
/// personality from the seed, needs, thought memories and an opinion of the Hero. The oath is earned: a companion
/// pledges when the Hero asks and the opinion is at or above a threshold that comes from their own traits. An oath
/// breaks when the opinion stays below a lower threshold for a sustained time. A pledged companion claims a resting
/// place in a finished building, walks there when the rest need is low, and walks to a dining place when the food
/// need is low. Step on the simulation worker only; the tick makes no heap allocation.
/// </summary>
public sealed class PledgedCompanionRoster
{
    /// <summary>Buffer capacity: one companion for each builder slot of the crew (BlueprintBuilderCrew.MaxBuilders).</summary>
    public const int MaxCompanions = 7;

    /// <summary>The entity id of the Hero in the social model of the game (MainWorld uses 1 for the Hero).</summary>
    public const ulong HeroEntityId = 1;

    private const int MicroTicksPerSecond = 60; // fixed simulation rate
    private const float ArrivalRadius = 1.0f;   // one voxel
    public const float EyeHeightMeters = 1.5f; // eye height of a humanoid pawn above its feet (body geometry)
    private const float LineOfSightStepsPerMeter = 4.0f; // a quarter voxel: no voxel is skipped
    /// <summary>The food of a meal: one unit of the harvested crop of the colony from the stockpile.</summary>
    public const MaterialId FoodMaterial = MaterialId.FloraPlumpHelmet;
    private const float MinOpinion = -100.0f;   // opinion range of the social model
    private const float MaxOpinion = 100.0f;

    private static readonly PawnTraitFlags[] TraitChoices =
    {
        PawnTraitFlags.Kind, PawnTraitFlags.Steadfast, PawnTraitFlags.Abrasive, PawnTraitFlags.Greedy,
        PawnTraitFlags.Jealous, PawnTraitFlags.Nervous, PawnTraitFlags.Volatile, PawnTraitFlags.IronWilled,
        PawnTraitFlags.Brawler, PawnTraitFlags.Undergrounder, PawnTraitFlags.NightOwl, PawnTraitFlags.Gourmand
    };
    private const PawnTraitFlags ProudOrWary = PawnTraitFlags.Abrasive | PawnTraitFlags.Greedy | PawnTraitFlags.Jealous | PawnTraitFlags.Volatile | PawnTraitFlags.Nervous;
    private const PawnTraitFlags Loyal = PawnTraitFlags.Kind | PawnTraitFlags.Steadfast;

    private sealed class Companion
    {
        public string Name = "";
        public TraitPsychologyProfile Profile;
        public readonly ThoughtMemoryPool Memory = new();
        public PawnNeedTracker Needs = null!;
        public CompanionOathState Oath;
        public CompanionActivity Activity;
        public int PledgeSequence = -1;
        public int BelowBreakSeconds;
        public float Opinion;
        public Vector3 Position;
        public Vector3 Target;
        public int TargetPlace = -1;
        public int RestPlace = -1;
        public StagedThoughtDefId LastRestThought;
        public StagedThoughtDefId LastMealThought;
        public float BedQuality;   // the need tracker default: the comfort of a real resting place
        public readonly UnifiedHumanoidLocomotionEngine Locomotion = new();
        public PawnHealthSet Health = PawnHealthSet.CreateFresh();
        public readonly HumanoidCombatAnatomy Anatomy = new(); // the tissue layers and open wounds of the body
        public Vector3 Velocity;
        public float VerticalVelocity;
        public float LegSwing;
        public float ArmSwing;
        public bool BuilderEnabledSent = true; // the crew starts with every builder enabled
        public Vector3 CrewPosition;           // the position of this companion's crew builder (last sync)
        public bool CrewCarrying;              // the crew builder still carries units back to the stockpile
        public bool HasForageClaim;            // this companion walks to the crop in ForageCell; no other companion takes it
        public int ForageX, ForageY, ForageZ;  // the claimed crop cell
    }

    private readonly Companion[] _companions;
    private int _foodSurplus;
    private CavernFloraSimEngine? _flora; // set by each Step
    private IVoxelVolume? _world;          // set by each Step

    /// <summary>
    /// The farthest crop a companion tries: the radius of the floor area that one path search can cover
    /// (<see cref="BlueprintBuilderCrew.PathSearchNodeBudget"/> cells on a flat floor: about 51 m).
    /// </summary>
    public static readonly float ForageRangeMeters = MathF.Sqrt(BlueprintBuilderCrew.PathSearchNodeBudget / MathF.PI);
    private const float ForageReachMeters = 1.5f; // arm reach to a crop in the next cell (body geometry)

    /// <summary>The number of crops that companions harvested, and that they planted again.</summary>
    public int ForagedCrops { get; private set; }
    public int ReplantedCrops { get; private set; }
    private ulong _pathSearchTick = ulong.MaxValue; // the tick of the last path search (at most one in each tick)

    /// <summary>The number of path searches since the start (at most one in each tick).</summary>
    public int PathSearchCount { get; private set; } // pantry food units minus the units that active sites still need (once per second)

    /// <summary>The units of a material that the steps not yet done of the active sites still need. No allocation.</summary>
    public static int OpenDemand(ColonyConstructionLedger ledger, MaterialId material)
    {
        ArgumentNullException.ThrowIfNull(ledger);
        int units = 0;
        for (int s = 0; s < ledger.ActiveSiteCount; s++)
        {
            var site = ledger.GetActiveSite(s);
            if (site == null) continue;
            var steps = site.Steps;
            for (int i = 0; i < steps.Length; i++)
            {
                if (steps[i].Material == material && steps[i].Action == BlueprintBuildAction.PlaceSolid && !site.IsStepDone(i)) units++;
            }
        }
        return units;
    }
    private readonly VoxelPathfinder _pathfinder = new(BlueprintBuilderCrew.PathSearchNodeBudget); // same budget as the crew
    private int _nextPledgeSequence;

    public PledgedCompanionSettings Settings { get; }
    public int Count => _companions.Length;

    /// <summary>
    /// Makes the roster. Names come from <paramref name="namePool"/> (the colonist given names of the game) in a
    /// seed order; the personalities come from the seed. The first <see cref="PledgedCompanionSettings.PledgedAtStart"/>
    /// companions start Pledged, the others start as Strangers.
    /// </summary>
    public PledgedCompanionRoster(ulong seed, IReadOnlyList<string> namePool, in PledgedCompanionSettings settings)
    {
        ArgumentNullException.ThrowIfNull(namePool);
        Settings = settings;
        int count = settings.Capacity;
        if (namePool.Count < count)
            throw new ArgumentException($"The name pool has {namePool.Count} names, but the roster needs {count}. Add 'name' lines to VoiceSynonyms.txt or lower slider CompanionRosterCapacity.", nameof(namePool));

        var order = new int[namePool.Count];
        for (int i = 0; i < order.Length; i++) order[i] = i;
        ulong state = seed ^ 0x636F6D70616E696FUL; // "companio": separates this stream from other seed users
        for (int i = order.Length - 1; i > 0; i--)
        {
            int j = (int)(NextRandom(ref state) % (ulong)(i + 1));
            (order[i], order[j]) = (order[j], order[i]);
        }

        _companions = new Companion[count];
        for (int i = 0; i < count; i++)
        {
            var profile = TraitPsychologyProfile.CreateDefault();
            profile.Neuroticism = NextUnit(ref state);
            profile.Agreeableness = NextUnit(ref state);
            profile.Conscientiousness = NextUnit(ref state);
            profile.Extraversion = NextUnit(ref state);
            profile.Openness = NextUnit(ref state);
            int first = (int)(NextRandom(ref state) % (ulong)TraitChoices.Length);
            int second = (first + 1 + (int)(NextRandom(ref state) % (ulong)(TraitChoices.Length - 1))) % TraitChoices.Length;
            profile.AddTrait(TraitChoices[first]);
            profile.AddTrait(TraitChoices[second]);

            var c = new Companion
            {
                Name = namePool[order[i]],
                Profile = profile,
                Needs = new PawnNeedTracker(FirstNeedTrackerEntityId + (ulong)i),
                Oath = i < settings.PledgedAtStart ? CompanionOathState.Pledged : CompanionOathState.Stranger,
                Opinion = Math.Clamp(settings.OpinionBaseline, MinOpinion, MaxOpinion)
            };
            c.BedQuality = c.Needs.BedQualityComfort;
            if (c.Oath == CompanionOathState.Pledged)
            {
                c.PledgeSequence = _nextPledgeSequence++;
                c.Activity = CompanionActivity.Working;
            }
            _companions[i] = c;
        }
    }

    /// <summary>Entity id of the need tracker of companion 0; only the need tracker reads it.</summary>
    private const ulong FirstNeedTrackerEntityId = 9001;

    // --- Read access ---
    public string GetName(int i) => _companions[i].Name;
    public CompanionOathState GetOath(int i) => _companions[i].Oath;
    public float GetOpinion(int i) => _companions[i].Opinion;
    public ref readonly TraitPsychologyProfile GetProfile(int i) => ref _companions[i].Profile;
    public PawnNeedTracker GetNeeds(int i) => _companions[i].Needs;
    public ThoughtMemoryPool GetMemory(int i) => _companions[i].Memory;
    public CompanionActivity GetActivity(int i) => _companions[i].Activity;
    public Vector3 GetPosition(int i) => _companions[i].Position;

    /// <summary>The body health of companion <paramref name="i"/> (a healing touch or an amulet mend changes it).</summary>
    public ref PawnHealthSet GetHealth(int i) => ref _companions[i].Health;

    /// <summary>The tissue model of companion <paramref name="i"/>: the layers that a strike cuts and the open wounds that bleed.</summary>
    public HumanoidCombatAnatomy GetCombatAnatomy(int i) => _companions[i].Anatomy;

    /// <summary>
    /// Holds companion <paramref name="i"/> at a place (a body that the player controls). The mind goes on: needs,
    /// memories and the opinion still step; only the place comes from outside.
    /// </summary>
    public void HoldAt(int i, Vector3 position)
    {
        var c = _companions[i];
        c.Position = position;
        c.CrewPosition = position;
        c.Velocity = Vector3.Zero;
        c.VerticalVelocity = 0.0f;
    }
    public int GetRestPlace(int i) => _companions[i].RestPlace;
    public StagedThoughtDefId GetLastRestThought(int i) => _companions[i].LastRestThought;
    public StagedThoughtDefId GetLastMealThought(int i) => _companions[i].LastMealThought;

    /// <summary>The opinion of the Hero at which this companion pledges. It comes from their own traits.</summary>
    public float GetPledgeThreshold(int i) => ComputePledgeThreshold(in _companions[i].Profile);

    /// <summary>
    /// The pledge threshold of a personality: base + personality weight x (neuroticism - agreeableness)
    /// + trait weight x (proud or wary traits - loyal traits). A loyal, agreeable person pledges sooner.
    /// </summary>
    public float ComputePledgeThreshold(in TraitPsychologyProfile profile)
    {
        float wary = (profile.Neuroticism - 0.5f) - (profile.Agreeableness - 0.5f); // -1..1 around the neutral 0.5
        int proud = System.Numerics.BitOperations.PopCount((uint)(profile.Traits & ProudOrWary));
        int loyal = System.Numerics.BitOperations.PopCount((uint)(profile.Traits & Loyal));
        return Settings.PledgeBaseThreshold + Settings.PledgePersonalityWeight * wary + Settings.PledgeTraitWeight * (proud - loyal);
    }

    /// <summary>
    /// True when the sentence asks the listener to follow or join the Hero ("follow me", "join me").
    /// With a companion name in the sentence this is the oath question. A negation ("do not follow me", "don't
    /// join me", "never follow me") is not.
    /// </summary>
    public static bool AsksToFollow(string sentence) =>
        !string.IsNullOrEmpty(sentence)
        && (sentence.Contains("follow me", StringComparison.OrdinalIgnoreCase) || sentence.Contains("join me", StringComparison.OrdinalIgnoreCase))
        && !IsNegated(sentence);

    private static bool IsNegated(string sentence)
    {
        foreach (string word in NegationWords)
        {
            int at = sentence.IndexOf(word, StringComparison.OrdinalIgnoreCase);
            while (at >= 0)
            {
                int end = at + word.Length;
                if ((at == 0 || !char.IsLetter(sentence[at - 1])) && (end >= sentence.Length || !char.IsLetter(sentence[end]))) return true;
                at = sentence.IndexOf(word, at + 1, StringComparison.OrdinalIgnoreCase);
            }
        }
        return false;
    }

    private static readonly string[] NegationWords = { "not", "don't", "dont", "never", "stop" };

    /// <summary>The roster index of a name (no case), or -1.</summary>
    public int FindByName(string name)
    {
        for (int i = 0; i < _companions.Length; i++)
        {
            if (string.Equals(_companions[i].Name, name, StringComparison.OrdinalIgnoreCase)) return i;
        }
        return -1;
    }

    /// <summary>The roster index of the first companion name that is a whole word of the sentence, or -1.</summary>
    public int FindNameIn(string sentence)
    {
        if (string.IsNullOrEmpty(sentence)) return -1;
        for (int i = 0; i < _companions.Length; i++)
        {
            string name = _companions[i].Name;
            int at = sentence.IndexOf(name, StringComparison.OrdinalIgnoreCase);
            while (at >= 0)
            {
                int end = at + name.Length;
                bool startOk = at == 0 || !char.IsLetter(sentence[at - 1]);
                bool endOk = end >= sentence.Length || !char.IsLetter(sentence[end]);
                if (startOk && endOk) return i;
                at = sentence.IndexOf(name, at + 1, StringComparison.OrdinalIgnoreCase);
            }
        }
        return -1;
    }

    // --- Builder mapping: builder slot i of the crew is companion i ---

    /// <summary>The roster index of a builder slot of the crew, or -1 when the slot has no companion.</summary>
    public int BuilderToCompanion(int builderIndex) => builderIndex >= 0 && builderIndex < _companions.Length ? builderIndex : -1;

    /// <summary>True when the companion of this builder slot is Pledged and at work. Only a Pledged companion builds.</summary>
    public bool IsBuilderWorking(int builderIndex)
    {
        int i = BuilderToCompanion(builderIndex);
        return i >= 0 && _companions[i].Oath == CompanionOathState.Pledged && _companions[i].Activity == CompanionActivity.Working && !_companions[i].Health.IsDead; // the dead do not work
    }

    /// <summary>The number of builder slots whose companion works now.</summary>
    public int CountWorkingBuilders(int builderCount)
    {
        int n = 0;
        for (int b = 0; b < builderCount; b++) if (IsBuilderWorking(b)) n++;
        return n;
    }

    /// <summary>
    /// Sends a change of "this builder may work" to the crew: true only for a Pledged companion at work. Calls
    /// <paramref name="setBuilderEnabled"/> (the crew seam SetBuilderEnabled) only when the value changes.
    /// </summary>
    public void SyncBuilderGate(int builderCount, Action<int, bool>? setBuilderEnabled, bool sendAll = false)
    {
        if (setBuilderEnabled == null) return;
        for (int b = 0; b < builderCount && b < _companions.Length; b++)
        {
            bool enabled = IsBuilderWorking(b);
            if (!sendAll && enabled == _companions[b].BuilderEnabledSent) continue; // sendAll: a new crew has its own state
            _companions[b].BuilderEnabledSent = enabled;
            setBuilderEnabled(b, enabled);
        }
    }

    /// <summary>
    /// When the companion of a builder slot is off work (walking to rest or to a meal, or resting), the renderer
    /// draws that rig at the companion position and limb swing, not at the crew position. Returns false at work.
    /// </summary>
    public bool TryGetOffWorkPose(int builderIndex, out Vector3 position, out float legSwing, out float armSwing)
    {
        int i = BuilderToCompanion(builderIndex);
        var c = i >= 0 ? _companions[i] : null;
        if (c == null || c.CrewCarrying || c.Activity is CompanionActivity.Working or CompanionActivity.Idle)
        {
            position = default; legSwing = 0f; armSwing = 0f; // the crew draws its own builder (a carrying builder walks to the stockpile)
            return false;
        }
        position = c.Position;
        legSwing = c.LegSwing;
        armSwing = c.ArmSwing;
        return true;
    }

    /// <summary>A working companion is where the crew puts its builder: the caller copies the builder position here.</summary>
    /// <summary>
    /// Simulation thread, each tick: the position and the carried units of companion <paramref name="i"/>'s crew
    /// builder. A working companion is where its builder is. While the builder carries units back to the stockpile
    /// (a disabled builder deposits them first), an off-work companion follows it and its walk waits.
    /// </summary>
    public void SyncCrewBuilder(int i, Vector3 crewPosition, int carriedUnits)
    {
        var c = _companions[i];
        c.CrewPosition = crewPosition;
        c.CrewCarrying = carriedUnits > 0;
        if (c.CrewCarrying || c.Activity is CompanionActivity.Working or CompanionActivity.Idle) c.Position = crewPosition;
    }

    /// <summary>The position of companion <paramref name="i"/>'s crew builder, with no carried units.</summary>
    public void SetWorkPosition(int i, Vector3 position) => SyncCrewBuilder(i, position, 0);

    /// <summary>
    /// An off-work companion goes back to work: it walks to its crew builder first, so the drawn rig does not jump to
    /// the builder when the gate turns the builder on.
    /// </summary>
    private static void ReturnToWork(Companion c)
    {
        c.TargetPlace = -1;
        c.Target = c.CrewPosition;
        c.Activity = Vector3.Distance(c.Position, c.CrewPosition) <= ArrivalRadius ? CompanionActivity.Working : CompanionActivity.WalkingToWork;
    }

    // --- Opinion events and the oath ---

    /// <summary>
    /// Records a real game event for one companion: a thought memory about the Hero with the slider opinion change.
    /// Only a direct meeting (the Hero speaks to the companion) makes a Stranger Acquainted.
    /// </summary>
    public void RecordEvent(int i, CompanionEvent e, long tick) => RecordEvent(i, e, tick, meeting: true);

    private void RecordEvent(int i, CompanionEvent e, long tick, bool meeting)
    {
        var c = _companions[i];
        StagedThoughtDefId staged = StagedFor(e);
        var meta = ThoughtDefRegistry.GetMetadata(staged);
        float mood = c.Profile.TransformThoughtMoodOffset(staged, meta.BaseMoodOffset);
        c.Memory.AddMemory(MemoryFor(e), mood, Settings.GetOpinionDelta(e), tick, meta.DefaultDurationTicks, meta.HalfLifeTicks, HeroEntityId);
        if (meeting && c.Oath == CompanionOathState.Stranger) c.Oath = CompanionOathState.Acquainted;
        c.Opinion = EvaluateOpinion(c, tick);
    }

    /// <summary>Records a real game event that each companion sees. It is not a meeting: a Stranger stays a Stranger.</summary>
    public void RecordEventForAll(CompanionEvent e, long tick)
    {
        for (int i = 0; i < _companions.Length; i++) RecordEvent(i, e, tick, meeting: false);
    }

    /// <summary>
    /// Records an event for each companion that can see <paramref name="point"/>: no solid voxel on the line from
    /// the companion's eyes to the point, and the point is not farther than <paramref name="maxDistance"/>. It is not
    /// a meeting. Returns the number of companions that saw it.
    /// </summary>
    public int RecordEventSeenFrom(CompanionEvent e, long tick, Vector3 point, IVoxelVolume world, float maxDistance = float.PositiveInfinity)
    {
        ArgumentNullException.ThrowIfNull(world);
        int seen = 0;
        for (int i = 0; i < _companions.Length; i++)
        {
            if (Vector3.Distance(_companions[i].Position, point) > maxDistance) continue;
            if (!HasLineOfSight(world, _companions[i].Position + new Vector3(0f, EyeHeightMeters, 0f), point + new Vector3(0f, EyeHeightMeters, 0f))) continue;
            RecordEvent(i, e, tick, meeting: false);
            seen++;
        }
        return seen;
    }

    /// <summary>True when no solid voxel lies on the straight line between two points (steps of a quarter voxel).</summary>
    public static bool HasLineOfSight(IVoxelVolume world, Vector3 from, Vector3 to)
    {
        Vector3 delta = to - from;
        float length = delta.Length();
        int steps = (int)MathF.Ceiling(length * LineOfSightStepsPerMeter);
        for (int s = 1; s < steps; s++)
        {
            Vector3 p = from + delta * ((float)s / steps);
            if (world.GetVoxel((int)MathF.Floor(p.X), (int)MathF.Floor(p.Y), (int)MathF.Floor(p.Z)).IsSolid) return false;
        }
        return true;
    }

    /// <summary>
    /// Records an event only for the companions within <paramref name="reachMeters"/> of one of two points (for a
    /// blessing: the altar and the Hero). It is not a meeting. Returns the number of companions it reached.
    /// </summary>
    public int RecordEventWithin(CompanionEvent e, long tick, Vector3 pointA, Vector3 pointB, float reachMeters)
    {
        float reachSq = reachMeters * reachMeters;
        int reached = 0;
        for (int i = 0; i < _companions.Length; i++)
        {
            var p = _companions[i].Position;
            if (Vector3.DistanceSquared(p, pointA) > reachSq && Vector3.DistanceSquared(p, pointB) > reachSq) continue;
            RecordEvent(i, e, tick, meeting: false);
            reached++;
        }
        return reached;
    }

    /// <summary>
    /// The Hero asks companion <paramref name="i"/> for the oath. A Stranger only gets to know the Hero. An Acquainted
    /// companion (or one whose oath broke) pledges when the opinion is at or above their own threshold.
    /// </summary>
    public CompanionPledgeAnswer AskForOath(int i, long tick)
    {
        var c = _companions[i];
        c.Opinion = EvaluateOpinion(c, tick);
        float threshold = GetPledgeThreshold(i);
        c.Memory.TryGetStrongestOpinionMemory(HeroEntityId, tick, out var strongest, out float strongestOpinion);
        CompanionPledgeAnswerKind kind;
        switch (c.Oath)
        {
            case CompanionOathState.Pledged:
                kind = CompanionPledgeAnswerKind.AlreadyPledged;
                break;
            case CompanionOathState.Stranger:
                c.Oath = CompanionOathState.Acquainted;
                kind = CompanionPledgeAnswerKind.DoNotKnowYou;
                break;
            default:
                if (c.Opinion < threshold)
                {
                    kind = CompanionPledgeAnswerKind.NotYet;
                    break;
                }
                kind = c.Oath == CompanionOathState.OathBroken ? CompanionPledgeAnswerKind.RenewedOath : CompanionPledgeAnswerKind.Accepted;
                c.Oath = CompanionOathState.Pledged;
                c.PledgeSequence = _nextPledgeSequence++;
                c.BelowBreakSeconds = 0;
                c.Activity = CompanionActivity.Working;
                break;
        }
        return new CompanionPledgeAnswer(kind, c.Opinion, threshold, strongest, strongestOpinion);
    }

    /// <summary>The line that the companion says: a fixed line chosen by the answer and the strongest memory.</summary>
    public static string ComposeAnswerLine(in CompanionPledgeAnswer a) => a.Kind switch
    {
        CompanionPledgeAnswerKind.Accepted => "I swear it. I build for you and I stand with you.",
        CompanionPledgeAnswerKind.RenewedOath => "I swear it again. Do not make me break it twice.",
        CompanionPledgeAnswerKind.AlreadyPledged => "I swore my oath already. I am with you.",
        CompanionPledgeAnswerKind.DoNotKnowYou => "I do not know you yet. Talk with me, then ask again.",
        _ => (a.StrongestMemoryOpinion < 0.0f ? a.StrongestMemory switch
        {
            ThoughtMemoryDefId.Insulted => "Not yet. You insulted me, and I remember it.",
            ThoughtMemoryDefId.Slighted => "Not yet. You slighted me.",
            ThoughtMemoryDefId.SocialFight => "Not yet. You raised your fists to me.",
            ThoughtMemoryDefId.WitnessedDeath => "Not yet. I saw one of us die, and you did not stop it.",
            _ => "Not yet. You have done too little for me to trust you."
        } : "Not yet. You have done too little for me to trust you.")
            + $" (opinion {a.Opinion:F0}, I need {a.Threshold:F0})"
    };

    // --- The tick ---

    /// <summary>
    /// Advances the companions by one micro tick (60 Hz). Walking moves each tick; needs, opinion, the oath break
    /// and the choice of place run once per second. <paramref name="groundPosition"/> is where a companion with no
    /// place sleeps and eats (the colony stockpile). No heap allocation.
    /// </summary>
    public void Step(ulong microTick, CompanionSettlementPlaces places, Vector3 groundPosition) =>
        Step(microTick, places, groundPosition, null);

    /// <summary>
    /// As <see cref="Step(ulong, CompanionSettlementPlaces, Vector3)"/>. With a world, a companion walks on a path of
    /// the voxel pathfinder (with gravity), and a place counts only while the world voxels still offer it. When no path
    /// exists, the companion stays: it sleeps on the ground where it stands (slower rest) or eats with no table.
    /// With no world (unit tests of the rules), the walk is a straight line.
    /// </summary>
    public void Step(ulong microTick, CompanionSettlementPlaces places, Vector3 groundPosition, IVoxelVolume? world) =>
        Step(microTick, places, groundPosition, world, null);

    /// <summary>
    /// As above. With a <paramref name="pantry"/>, a meal takes one <see cref="FoodMaterial"/> unit from it, and a
    /// hungry companion goes to eat only while the pantry holds food. With no pantry, a meal needs no food unit.
    /// </summary>
    public void Step(ulong microTick, CompanionSettlementPlaces places, Vector3 groundPosition, IVoxelVolume? world, ConstructionMaterialStockpile? pantry) =>
        Step(microTick, places, groundPosition, world, pantry, null);

    /// <summary>
    /// As above. With a <paramref name="ledger"/>, the units of <see cref="FoodMaterial"/> that the active sites still
    /// need are reserved for construction: companions eat only the surplus.
    /// </summary>
    public void Step(ulong microTick, CompanionSettlementPlaces places, Vector3 groundPosition, IVoxelVolume? world, ConstructionMaterialStockpile? pantry, ColonyConstructionLedger? ledger) =>
        Step(microTick, places, groundPosition, world, pantry, ledger, null);

    /// <summary>
    /// As above. With a <paramref name="flora"/> engine and a <see cref="VoxelWorld"/>, a companion whose food need is
    /// below the seek threshold while the stockpile has no surplus forages: it claims the nearest mature Plump Helmet
    /// crop that no other companion claims, walks there, harvests it (<see cref="CavernFloraSimEngine.HarvestCrop"/>:
    /// 1 Plump Helmet and 1 or 2 spores) and plants one spore in the same cell (<see cref="CavernFloraSimEngine.PlantCrop"/>,
    /// the Hero's planting call with its soil rule). It eats the unit, or puts it in the stockpile when it is no longer
    /// hungry. The flora engine must be stepped by its owner on the same thread.
    /// </summary>
    public void Step(ulong microTick, CompanionSettlementPlaces places, Vector3 groundPosition, IVoxelVolume? world, ConstructionMaterialStockpile? pantry, ColonyConstructionLedger? ledger, CavernFloraSimEngine? flora)
    {
        _flora = world is VoxelWorld ? flora : null;
        _world = world;
        long tick = (long)microTick;
        if (microTick % MicroTicksPerSecond == 0 && pantry != null)
        {
            _foodSurplus = pantry.GetUnits(FoodMaterial) - (ledger == null ? 0 : OpenDemand(ledger, FoodMaterial));
        }
        float stepMeters = Settings.WalkSpeed / MicroTicksPerSecond;
        for (int i = 0; i < _companions.Length; i++)
        {
            var c = _companions[i];
            if (c.CrewCarrying && c.Activity is not (CompanionActivity.Working or CompanionActivity.Idle))
            {
                c.Locomotion.CancelPath(); // the builder deposits first; the walk starts where the deposit ends
                continue;
            }
            if (c.Activity is CompanionActivity.Resting or CompanionActivity.Hungry)
            {
                // The roster owns the position of an off-work companion: gravity acts when its support is gone.
                if (world != null) AgentGravityGrounding.Step(world, ref c.Position, ref c.VerticalVelocity);
                continue;
            }
            if (c.Activity is not (CompanionActivity.WalkingToRest or CompanionActivity.WalkingToMeal or CompanionActivity.WalkingToWork or CompanionActivity.WalkingToForage)) continue;
            Vector3 toTarget = c.Target - c.Position;
            float distance = toTarget.Length();
            if (distance <= (c.Activity == CompanionActivity.WalkingToForage ? ForageReachMeters : ArrivalRadius))
            {
                Arrive(c, places, world, pantry, tick);
            }
            else if (world == null)
            {
                c.Position += toTarget * (MathF.Min(stepMeters, distance) / distance);
            }
            else
            {
                WalkOnPath(c, places, world, pantry, microTick);
            }
        }

        if (microTick % MicroTicksPerSecond < (ulong)_companions.Length) ClaimRestPlaces(places, world); // before each choice
        for (int i = 0; i < _companions.Length; i++)
        {
            // Once per second for each companion, on its own tick of the second (companion i on tick i): the choices,
            // and so the path searches, are spread over the ticks.
            if (microTick % MicroTicksPerSecond != (ulong)i) continue;
            var c = _companions[i];
            c.Needs.IsSleeping = c.Activity == CompanionActivity.Resting;
            c.Needs.StepSimulationTicks(microTick / MicroTicksPerSecond, 1);
            c.Opinion = EvaluateOpinion(c, tick);
            StepOath(c, places);
            ChooseActivity(c, places, groundPosition, world, pantry);
            if ((tick - i) % (MicroTicksPerSecond * 500L) == 0) c.Memory.CleanExpired(tick); // same cadence as EntityPsychologyTracker
        }
    }

    private void WalkOnPath(Companion c, CompanionSettlementPlaces places, IVoxelVolume world, ConstructionMaterialStockpile? pantry, ulong microTick)
    {
        if (!c.Locomotion.HasActivePath)
        {
            // A companion in the air falls first: a path search from an air cell fails, and it must not rest in the air.
            if (!AgentGravityGrounding.Step(world, ref c.Position, ref c.VerticalVelocity)) return;
            if (_pathSearchTick == microTick) return; // one path search in each tick: this companion waits one tick
            _pathSearchTick = microTick;
            PathSearchCount++;
        }
        if (!c.Locomotion.HasActivePath
            && !c.Locomotion.RequestPath(_pathfinder, world, c.Position, c.Target, microTick, BlueprintBuilderCrew.PathSearchNodeBudget))
        {
            // No path: the companion stays where it is.
            c.TargetPlace = -1;
            c.Target = c.Position;
            Arrive(c, places, world, pantry, (long)microTick);
            return;
        }
        c.Locomotion.StepMicroTick(microTick, world, in c.Health, ref c.Position, ref c.Velocity, out c.LegSwing, out c.ArmSwing);
        float beforeY = c.Position.Y;
        bool grounded = AgentGravityGrounding.Step(world, ref c.Position, ref c.VerticalVelocity);
        // A fall, or a height change that the path does not contain, makes the waypoints wrong: search again.
        // A step up or down to the height of the next waypoint is part of the path.
        bool offPathHeight = MathF.Abs(c.Position.Y - beforeY) > 0.05f && MathF.Abs(c.Position.Y - c.Locomotion.CurrentTarget.Y) > 0.5f;
        if (!grounded || offPathHeight) c.Locomotion.CancelPath();
    }

    private void StepOath(Companion c, CompanionSettlementPlaces places)
    {
        if (c.Oath != CompanionOathState.Pledged) return;
        c.BelowBreakSeconds = c.Opinion < Settings.OathBreakThreshold ? c.BelowBreakSeconds + 1 : 0;
        if (c.BelowBreakSeconds < Settings.OathBreakSeconds) return;
        c.Oath = CompanionOathState.OathBroken;
        c.Activity = CompanionActivity.Idle;
        c.PledgeSequence = -1;
        if (c.RestPlace >= 0) places.SetOwner(c.RestPlace, CompanionSettlementPlaces.NoOwner);
        c.RestPlace = -1;
    }

    /// <summary>Pledged companions with no resting place claim one, first by oath order.</summary>
    private void ClaimRestPlaces(CompanionSettlementPlaces places, IVoxelVolume? world)
    {
        for (int seq = 0; seq < _nextPledgeSequence; seq++)
        {
            for (int i = 0; i < _companions.Length; i++)
            {
                var c = _companions[i];
                if (c.PledgeSequence != seq || c.Oath != CompanionOathState.Pledged || c.RestPlace >= 0) continue;
                int free = places.FindFreeRestPlace(world);
                if (free < 0) return;
                places.SetOwner(free, i);
                c.RestPlace = free;
            }
        }
    }

    private void ChooseActivity(Companion c, CompanionSettlementPlaces places, Vector3 groundPosition, IVoxelVolume? world, ConstructionMaterialStockpile? pantry)
    {
        if (c.Oath != CompanionOathState.Pledged)
        {
            c.Activity = CompanionActivity.Idle;
            return;
        }
        switch (c.Activity)
        {
            case CompanionActivity.Idle:
                c.Locomotion.CancelPath();
                c.Activity = CompanionActivity.Working;
                break;
            case CompanionActivity.Resting:
                if (c.Needs.RestEnergy >= 1.0f) ReturnToWork(c); // full rest
                break;
            case CompanionActivity.Hungry:
            case CompanionActivity.Working:
                if (c.Needs.RestEnergy < Settings.NeedSeekThreshold)
                {
                    c.TargetPlace = c.RestPlace;
                    c.Target = c.RestPlace >= 0 ? places.Get(c.RestPlace).Position : groundPosition;
                    c.Activity = CompanionActivity.WalkingToRest;
                }
                else if (c.Needs.FoodSaturation < Settings.NeedSeekThreshold && (pantry == null || _foodSurplus > 0))
                {
                    c.TargetPlace = places.FindNearestDiningPlace(c.Position, world);
                    c.Target = c.TargetPlace >= 0 ? places.Get(c.TargetPlace).Position : groundPosition;
                    c.Activity = CompanionActivity.WalkingToMeal;
                }
                else if (c.Needs.FoodSaturation < Settings.NeedSeekThreshold && TryClaimNearestCrop(c))
                {
                    c.TargetPlace = -1;
                    c.Target = new Vector3(c.ForageX + 0.5f, c.ForageY, c.ForageZ + 0.5f);
                    c.Activity = CompanionActivity.WalkingToForage;
                }
                else if (c.Needs.FoodSaturation <= 0.0f)
                {
                    c.Activity = CompanionActivity.Hungry; // no food in stock and no crop: off work until food comes
                }
                else if (c.Activity == CompanionActivity.Hungry)
                {
                    ReturnToWork(c);
                }
                break;
        }
    }

    private void Arrive(Companion c, CompanionSettlementPlaces places, IVoxelVolume? world, ConstructionMaterialStockpile? pantry, long tick)
    {
        c.Locomotion.CancelPath();
        c.Velocity = Vector3.Zero;
        c.LegSwing = 0f;
        c.ArmSwing = 0f;
        if (world == null) c.Position = c.Target;
        if (c.Activity == CompanionActivity.WalkingToWork)
        {
            c.Activity = CompanionActivity.Working;
            return;
        }
        if (c.Activity == CompanionActivity.WalkingToForage)
        {
            ForageAtCrop(c, pantry, tick);
            return;
        }
        if (c.TargetPlace >= 0 && world != null && !places.IsUsable(world, c.TargetPlace))
        {
            // The place is gone (mined away or filled): it is no longer this companion's place.
            if (c.TargetPlace == c.RestPlace)
            {
                places.SetOwner(c.RestPlace, CompanionSettlementPlaces.NoOwner);
                c.RestPlace = -1;
            }
            c.TargetPlace = -1;
        }
        if (c.Activity == CompanionActivity.WalkingToRest)
        {
            c.Needs.BedQualityComfort = c.TargetPlace >= 0 ? c.BedQuality : 0.0f; // 0 = no bed: the rest need recovers slower
            StagedThoughtDefId thought = StagedThoughtDefId.SleptOnGround;
            if (c.TargetPlace >= 0)
            {
                thought = places.CountOwnedRestPlaces(places.Get(c.TargetPlace).BuildingId) > 1
                    ? StagedThoughtDefId.SleptInBarracks
                    : StagedThoughtDefId.DecentBedroom;
            }
            c.LastRestThought = thought;
            AddMoodThought(c, thought, tick);
            c.Activity = CompanionActivity.Resting;
            c.Needs.IsSleeping = true;
            return;
        }

        bool atTable = c.TargetPlace >= 0;
        ReturnToWork(c);
        if (pantry != null)
        {
            if (_foodSurplus <= 0 || pantry.Withdraw(FoodMaterial, 1) < 1) return; // construction needs the rest, or it is gone
            _foodSurplus--;
        }
        c.Needs.IngestFood(1.0f - c.Needs.FoodSaturation); // a meal fills the food need
        c.LastMealThought = atTable ? StagedThoughtDefId.None : StagedThoughtDefId.AteWithoutTable;
        if (!atTable) AddMoodThought(c, StagedThoughtDefId.AteWithoutTable, tick);
    }

    /// <summary>Claims the nearest mature crop in range that no other companion claims. No allocation.</summary>
    private bool TryClaimNearestCrop(Companion c)
    {
        if (_flora == null) return false;
        var crops = _flora.Crops;
        float best = ForageRangeMeters * ForageRangeMeters;
        int found = -1;
        for (int k = 0; k < crops.Length; k++)
        {
            ref readonly var crop = ref crops[k];
            if (crop.IsActive == 0 || crop.Stage != FungalGrowthStage.Mature || IsCropClaimed(crop.WorldX, crop.WorldY, crop.WorldZ)) continue;
            float d = Vector3.DistanceSquared(c.Position, new Vector3(crop.WorldX + 0.5f, crop.WorldY, crop.WorldZ + 0.5f));
            if (d >= best) continue;
            best = d;
            found = k;
        }
        if (found < 0) return false;
        c.HasForageClaim = true;
        c.ForageX = crops[found].WorldX;
        c.ForageY = crops[found].WorldY;
        c.ForageZ = crops[found].WorldZ;
        return true;
    }

    private bool IsCropClaimed(int x, int y, int z)
    {
        for (int i = 0; i < _companions.Length; i++)
        {
            var o = _companions[i];
            if (o.HasForageClaim && o.ForageX == x && o.ForageY == y && o.ForageZ == z) return true;
        }
        return false;
    }

    /// <summary>At the crop: harvest it, plant one spore again, and eat the unit (or put it in the stockpile).</summary>
    private void ForageAtCrop(Companion c, ConstructionMaterialStockpile? pantry, long tick)
    {
        c.HasForageClaim = false;
        var cropCenter = new Vector3(c.ForageX + 0.5f, c.ForageY, c.ForageZ + 0.5f);
        if (_flora != null && _world is VoxelWorld world
            && Vector3.Distance(c.Position, cropCenter) <= ForageReachMeters
            && _flora.HarvestCrop(c.ForageX, c.ForageY, c.ForageZ, world, out var yield) && yield.PlumpHelmets > 0)
        {
            ForagedCrops++;
            if (yield.Spores > 0 && _flora.PlantCrop(c.ForageX, c.ForageY, c.ForageZ, world)) ReplantedCrops++;
            if (c.Needs.FoodSaturation < Settings.NeedSeekThreshold)
            {
                c.Needs.IngestFood(1.0f - c.Needs.FoodSaturation); // the harvested unit is the meal
                c.LastMealThought = StagedThoughtDefId.AteWithoutTable;
                AddMoodThought(c, StagedThoughtDefId.AteWithoutTable, tick);
            }
            else
            {
                pantry?.Deposit(FoodMaterial, (int)yield.PlumpHelmets); // not hungry any more: the unit goes to the stockpile
            }
            ReturnToWork(c);
            return;
        }
        // The crop is gone, not mature any more, or out of reach (no path).
        if (c.Needs.FoodSaturation <= 0.0f) c.Activity = CompanionActivity.Hungry;
        else ReturnToWork(c);
    }

    private static void AddMoodThought(Companion c, StagedThoughtDefId staged, long tick)
    {
        var meta = ThoughtDefRegistry.GetMetadata(staged);
        float mood = c.Profile.TransformThoughtMoodOffset(staged, meta.BaseMoodOffset);
        c.Memory.AddMemory(MemoryFor(staged), mood, 0.0f, tick, meta.DefaultDurationTicks, meta.HalfLifeTicks);
    }

    private float EvaluateOpinion(Companion c, long tick) =>
        Math.Clamp(Settings.OpinionBaseline + c.Memory.GetAggregateOpinionOffset(HeroEntityId, tick), MinOpinion, MaxOpinion);

    /// <summary>A copy of the state of one companion for the main thread.</summary>
    public CompanionStatus GetStatus(int i, CompanionSettlementPlaces places)
    {
        var c = _companions[i];
        string home = c.RestPlace >= 0 ? places.GetBuildingName(places.Get(c.RestPlace).BuildingId) : "the ground by the stockpile";
        return new CompanionStatus(c.Name, c.Oath, c.Opinion, GetPledgeThreshold(i), c.Profile.Traits, c.Activity, home,
            c.Needs.RestEnergy, c.Needs.FoodSaturation, c.LastRestThought, c.LastMealThought, c.Position);
    }

    private static StagedThoughtDefId StagedFor(CompanionEvent e) => e switch
    {
        CompanionEvent.Chitchat => StagedThoughtDefId.Chitchat,
        CompanionEvent.DeepTalk => StagedThoughtDefId.DeepTalk,
        CompanionEvent.KindWords => StagedThoughtDefId.KindWords,
        CompanionEvent.Slighted => StagedThoughtDefId.Slighted,
        CompanionEvent.Insulted => StagedThoughtDefId.Insulted,
        CompanionEvent.SocialFight => StagedThoughtDefId.Insulted,
        CompanionEvent.Blessed => StagedThoughtDefId.KindWords,
        CompanionEvent.Mended => StagedThoughtDefId.RescuedByAlly,
        CompanionEvent.HeroDefended => StagedThoughtDefId.DefeatedHostileEntity,
        CompanionEvent.WitnessedDeath => StagedThoughtDefId.WitnessedDeath,
        CompanionEvent.HeroFell => StagedThoughtDefId.MyFriendDied,
        CompanionEvent.HeroReturned => StagedThoughtDefId.RescuedByAlly,
        _ => StagedThoughtDefId.None
    };

    private static ThoughtMemoryDefId MemoryFor(CompanionEvent e) => e switch
    {
        CompanionEvent.Chitchat => ThoughtMemoryDefId.Chitchat,
        CompanionEvent.DeepTalk => ThoughtMemoryDefId.DeepTalk,
        CompanionEvent.KindWords => ThoughtMemoryDefId.KindWords,
        CompanionEvent.Slighted => ThoughtMemoryDefId.Slighted,
        CompanionEvent.Insulted => ThoughtMemoryDefId.Insulted,
        CompanionEvent.SocialFight => ThoughtMemoryDefId.SocialFight,
        CompanionEvent.Blessed => ThoughtMemoryDefId.DivineBlessing,
        CompanionEvent.Mended => ThoughtMemoryDefId.RescuedMe,
        CompanionEvent.HeroDefended => ThoughtMemoryDefId.DefendedByHero,
        CompanionEvent.WitnessedDeath => ThoughtMemoryDefId.WitnessedDeath,
        CompanionEvent.HeroFell => ThoughtMemoryDefId.HeroFellGrief,
        CompanionEvent.HeroReturned => ThoughtMemoryDefId.HeroReturnedRelief,
        _ => ThoughtMemoryDefId.None
    };

    private static ThoughtMemoryDefId MemoryFor(StagedThoughtDefId staged) => staged switch
    {
        StagedThoughtDefId.SleptOnGround => ThoughtMemoryDefId.SleptOnGround,
        StagedThoughtDefId.SleptInBarracks => ThoughtMemoryDefId.SleptInBarracks,
        StagedThoughtDefId.DecentBedroom => ThoughtMemoryDefId.DecentBedroom,
        StagedThoughtDefId.AteWithoutTable => ThoughtMemoryDefId.AteWithoutTable,
        _ => ThoughtMemoryDefId.None
    };

    private static ulong NextRandom(ref ulong state)
    {
        // SplitMix64: a standard 64-bit mixing function.
        ulong z = state += 0x9E3779B97F4A7C15UL;
        z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9UL;
        z = (z ^ (z >> 27)) * 0x94D049BB133111EBUL;
        return z ^ (z >> 31);
    }

    private static float NextUnit(ref ulong state) => (NextRandom(ref state) >> 40) / (float)(1UL << 24);
}
