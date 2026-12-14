using System;
using System.Numerics;
using Chimera.Core.Macro.Anatomy;
using Chimera.Core.MathEngine;
using Chimera.Core.Micro.Anatomy;

namespace Chimera.Core.Micro.Fantasy;

/// <summary>Where the Hero is on the road between life and death.</summary>
public enum HeroFateState : byte
{
    Alive = 0,
    /// <summary>A mortal wound: the Hero lies on the ground and cannot act. The world goes on.</summary>
    Dying = 1,
    /// <summary>The deity of the Hero speaks and waits for the choice.</summary>
    Encounter = 2,
    /// <summary>The amulet mended the body: the Hero lies and the wounds close, then the Hero wakes.</summary>
    Recovering = 3,
    /// <summary>The body is dead. The player is a floating spirit.</summary>
    Spirit = 4,
    /// <summary>The spirit controls a living humanoid (the host).</summary>
    Possessing = 5,
    /// <summary>The Hero is dead for good. A new life starts after the respawn delay.</summary>
    TrueDeath = 6
}

/// <summary>The path that the Hero chose in the encounter (it stays for the rest of this life).</summary>
public enum HeroFatePath : byte { None = 0, Amulet = 1, Spirit = 2 }

/// <summary>A choice of the player in the encounter.</summary>
public enum HeroFateChoice : byte { None = 0, Amulet = 1, Spirit = 2, LetGo = 3 }

/// <summary>Why the Hero died for good.</summary>
public enum HeroTrueDeathCause : byte
{
    None = 0,
    /// <summary>The head or the neck was cut off. No amulet and no deity can undo it.</summary>
    Decapitated = 1,
    /// <summary>The Hero chose the amulet once, and then died without it.</summary>
    AmuletNotWorn = 2,
    /// <summary>The player let go in the encounter.</summary>
    LetGo = 3,
    /// <summary>The deity waited (slider AfterlifeChoiceSeconds) and no choice came.</summary>
    ChoiceTimedOut = 4,
    /// <summary>The fate feature is off (slider AfterlifeEnabled = 0): the old respawn rule.</summary>
    FateDisabled = 5
}

/// <summary>What one tick of the fate machine did. The game reacts to each event once.</summary>
public enum HeroFateEvent : byte
{
    None = 0,
    MortalWound = 1,
    EncounterBegins = 2,
    AmuletChosen = 3,
    SpiritChosen = 4,
    /// <summary>A worn amulet mends a later mortal wound (no encounter).</summary>
    AmuletMends = 5,
    Woke = 6,
    TrueDeath = 7,
    EnteredHost = 8,
    LeftHost = 9,
    HostAttached = 10,
    /// <summary>The host died or was knocked out: the spirit is thrown out (<see cref="HeroHostRules.CanHoldSpirit"/>).</summary>
    HostLost = 11,
    /// <summary>The body lives again before the choice (a debug heal or a healer): the Hero is alive.</summary>
    Revived = 12
}

/// <summary>Fate parameters from the slider bank (no fixed values in the machine).</summary>
public readonly struct HeroFateSettings
{
    public const int TicksPerSecond = 60; // the fixed simulation rate (60 Hz)

    public bool Enabled { get; }
    public int DyingTicks { get; }
    public int ChoiceTicks { get; }
    public int RecoveryTicks { get; }
    public float RecoveryGrowth { get; }
    public float MendPartFloor { get; }
    public float MendBloodLossCeiling { get; }
    public float HealCost { get; }
    public int HealCooldownTicks { get; }
    public float HealStrength { get; }
    public float TouchReachMeters { get; }
    public float SpiritSpeedMs { get; }
    public float SpiritLeashMeters { get; }
    /// <summary>0 = a host never attaches.</summary>
    public int HostAttachTicks { get; }

    public HeroFateSettings(
        bool enabled, float dyingSeconds, float choiceSeconds, float recoverySeconds, float recoveryGrowth,
        float mendPartFloor, float mendBloodLossCeiling, float healCost, float healCooldownSeconds, float healStrength,
        float touchReachMeters, float spiritSpeedMs, float spiritLeashMeters, float hostAttachSeconds)
    {
        Enabled = enabled;
        DyingTicks = ToTicks(dyingSeconds);
        ChoiceTicks = ToTicks(choiceSeconds);
        RecoveryTicks = ToTicks(recoverySeconds);
        RecoveryGrowth = MathF.Max(0.0f, recoveryGrowth);
        MendPartFloor = Math.Clamp(mendPartFloor, 0.0f, 1.0f);
        MendBloodLossCeiling = Math.Clamp(mendBloodLossCeiling, 0.0f, 1.0f);
        HealCost = MathF.Max(0.0f, healCost);
        HealCooldownTicks = ToTicks(healCooldownSeconds);
        HealStrength = Math.Clamp(healStrength, 0.0f, 1.0f);
        TouchReachMeters = MathF.Max(0.0f, touchReachMeters);
        SpiritSpeedMs = MathF.Max(0.0f, spiritSpeedMs);
        SpiritLeashMeters = MathF.Max(0.0f, spiritLeashMeters);
        HostAttachTicks = ToTicks(hostAttachSeconds);
    }

    private static int ToTicks(float seconds) => (int)MathF.Round(MathF.Max(0.0f, seconds) * TicksPerSecond);

    public static HeroFateSettings FromBank(ContinuousParameterBank bank)
    {
        ArgumentNullException.ThrowIfNull(bank);
        return new HeroFateSettings(
            bank.GetSliderValue(SliderId.AfterlifeEnabled) >= 0.5f,
            bank.GetSliderValue(SliderId.AfterlifeDyingSeconds),
            bank.GetSliderValue(SliderId.AfterlifeChoiceSeconds),
            bank.GetSliderValue(SliderId.AfterlifeRecoverySeconds),
            bank.GetSliderValue(SliderId.AfterlifeRecoveryGrowth),
            bank.GetSliderValue(SliderId.AfterlifeMendPartFloor),
            bank.GetSliderValue(SliderId.AfterlifeMendBloodLossCeiling),
            bank.GetSliderValue(SliderId.AfterlifeHealCost),
            bank.GetSliderValue(SliderId.AfterlifeHealCooldownSeconds),
            bank.GetSliderValue(SliderId.AfterlifeHealStrength),
            bank.GetSliderValue(SliderId.AfterlifeTouchReach),
            bank.GetSliderValue(SliderId.AfterlifeSpiritSpeed),
            bank.GetSliderValue(SliderId.AfterlifeSpiritLeash),
            bank.GetSliderValue(SliderId.AfterlifeHostAttachSeconds));
    }
}

/// <summary>The facts that one tick of the fate machine reads.</summary>
public struct HeroFateTickInput
{
    /// <summary>The Hero body is dead (PawnHealthSet.IsDead).</summary>
    public bool BodyDead;
    /// <summary>The head or the neck of the Hero is cut off (<see cref="HeroFateRules.IsDecapitated"/>).</summary>
    public bool Decapitated;
    /// <summary>The Hero wears the amulet.</summary>
    public bool AmuletWorn;
    /// <summary>The choice of the player in this tick (None = no choice).</summary>
    public HeroFateChoice Choice;
    /// <summary>The spirit enters this host (index), or -1.</summary>
    public int EnterHost;
    /// <summary>The player asks to leave the host.</summary>
    public bool LeaveHost;
    /// <summary>The current host can hold the spirit: alive and conscious (<see cref="HeroHostRules.CanHoldSpirit"/>).</summary>
    public bool HostAlive;

    public static HeroFateTickInput Living => new() { EnterHost = -1, HostAlive = true };
}

/// <summary>
/// The fate of the Hero as a deterministic state machine on the fixed 60 Hz tick: Alive -> Dying -> Encounter -> the
/// choice -> Recovering (amulet) or Spirit. A worn amulet mends a later mortal wound without a new encounter. Death is
/// final when the head or neck is cut off, when the Hero dies without the amulet after the amulet path, when the
/// player lets go, or when the choice time runs out. Pause stops the ticks, so pause holds every state.
/// </summary>
public struct HeroFateMachine
{
    public HeroFateState State;
    public HeroFatePath Path;
    public HeroTrueDeathCause Cause;
    public int TicksInState;
    /// <summary>The recovery time of the current mend, ticks.</summary>
    public int RecoveryTicksTotal;
    /// <summary>Amulet mends in this life (each later mend takes longer: slider AfterlifeRecoveryGrowth).</summary>
    public int MendCount;
    public int HostIndex;
    public bool HostAttached;
    /// <summary>True deaths since the start (for the backup offer).</summary>
    public int TrueDeathCount;

    public static HeroFateMachine CreateAlive() => new() { HostIndex = -1 };

    /// <summary>True while the Hero body lies on the ground and cannot act (dying, encounter, recovery, true death).</summary>
    public readonly bool BodyLiesDown => State is HeroFateState.Dying or HeroFateState.Encounter or HeroFateState.Recovering or HeroFateState.TrueDeath;

    /// <summary>True while the player is a spirit (free or in a host): the Hero body stays dead on the ground.</summary>
    public readonly bool IsSpiritForm => State is HeroFateState.Spirit or HeroFateState.Possessing;

    /// <summary>True when the player holds the healing gift and has a body to touch with (Alive or in a host).</summary>
    public readonly bool CanUseHealingGift => Path != HeroFatePath.None && State is HeroFateState.Alive or HeroFateState.Possessing;

    /// <summary>One 60 Hz tick. Returns the event of the tick (at most one).</summary>
    public HeroFateEvent Step(in HeroFateSettings settings, in HeroFateTickInput input)
    {
        if (TicksInState < int.MaxValue) TicksInState++;
        switch (State)
        {
            case HeroFateState.Alive:
                return input.BodyDead ? OnMortalWound(in settings, in input) : HeroFateEvent.None;

            case HeroFateState.Dying:
                if (input.Decapitated) return Die(HeroTrueDeathCause.Decapitated);
                if (!input.BodyDead) return Revive();
                if (TicksInState < settings.DyingTicks) return HeroFateEvent.None;
                if (input.AmuletWorn) return BeginRecovery(in settings, HeroFateEvent.AmuletMends);
                if (Path == HeroFatePath.Amulet) return Die(HeroTrueDeathCause.AmuletNotWorn);
                Enter(HeroFateState.Encounter);
                return HeroFateEvent.EncounterBegins;

            case HeroFateState.Encounter:
                if (input.Decapitated) return Die(HeroTrueDeathCause.Decapitated);
                if (!input.BodyDead) return Revive();
                switch (input.Choice)
                {
                    case HeroFateChoice.Amulet:
                        Path = HeroFatePath.Amulet;
                        return BeginRecovery(in settings, HeroFateEvent.AmuletChosen);
                    case HeroFateChoice.Spirit:
                        Path = HeroFatePath.Spirit;
                        Enter(HeroFateState.Spirit);
                        return HeroFateEvent.SpiritChosen;
                    case HeroFateChoice.LetGo:
                        return Die(HeroTrueDeathCause.LetGo);
                }
                return TicksInState >= settings.ChoiceTicks ? Die(HeroTrueDeathCause.ChoiceTimedOut) : HeroFateEvent.None;

            case HeroFateState.Recovering:
                if (input.Decapitated) return Die(HeroTrueDeathCause.Decapitated);
                if (!input.AmuletWorn) return Die(HeroTrueDeathCause.AmuletNotWorn);
                if (input.BodyDead) return OnMortalWound(in settings, in input);
                if (TicksInState < RecoveryTicksTotal) return HeroFateEvent.None;
                Enter(HeroFateState.Alive);
                return HeroFateEvent.Woke;

            case HeroFateState.Spirit:
                if (input.Choice == HeroFateChoice.LetGo) return Die(HeroTrueDeathCause.LetGo);
                if (input.EnterHost < 0) return HeroFateEvent.None;
                HostIndex = input.EnterHost;
                HostAttached = false;
                Enter(HeroFateState.Possessing);
                return HeroFateEvent.EnteredHost;

            case HeroFateState.Possessing:
                if (input.Choice == HeroFateChoice.LetGo && !HostAttached) return Die(HeroTrueDeathCause.LetGo);
                if (!input.HostAlive)
                {
                    HostIndex = -1;
                    Enter(HeroFateState.Spirit);
                    return HeroFateEvent.HostLost;
                }
                if (!HostAttached && settings.HostAttachTicks > 0 && TicksInState >= settings.HostAttachTicks)
                {
                    HostAttached = true;
                    return HeroFateEvent.HostAttached;
                }
                if (input.LeaveHost && !HostAttached)
                {
                    HostIndex = -1;
                    Enter(HeroFateState.Spirit);
                    return HeroFateEvent.LeftHost;
                }
                return HeroFateEvent.None;

            default:
                return HeroFateEvent.None;
        }
    }

    /// <summary>The respawn after a true death: a new Hero life. The new Hero has no path yet (a new encounter can come).</summary>
    public void BeginNewLife()
    {
        int deaths = TrueDeathCount;
        this = CreateAlive();
        TrueDeathCount = deaths;
    }

    private HeroFateEvent OnMortalWound(in HeroFateSettings settings, in HeroFateTickInput input)
    {
        if (!settings.Enabled) return Die(HeroTrueDeathCause.FateDisabled);
        if (input.Decapitated) return Die(HeroTrueDeathCause.Decapitated);
        if (Path == HeroFatePath.Amulet && !input.AmuletWorn) return Die(HeroTrueDeathCause.AmuletNotWorn);
        Enter(HeroFateState.Dying);
        return HeroFateEvent.MortalWound;
    }

    private HeroFateEvent Revive()
    {
        Enter(HeroFateState.Alive);
        return HeroFateEvent.Revived;
    }

    private HeroFateEvent BeginRecovery(in HeroFateSettings settings, HeroFateEvent e)
    {
        RecoveryTicksTotal = (int)MathF.Round(settings.RecoveryTicks * (1.0f + (settings.RecoveryGrowth * MendCount)));
        MendCount++;
        Enter(HeroFateState.Recovering);
        return e;
    }

    private HeroFateEvent Die(HeroTrueDeathCause cause)
    {
        Cause = cause;
        TrueDeathCount++;
        HostIndex = -1;
        Enter(HeroFateState.TrueDeath);
        return HeroFateEvent.TrueDeath;
    }

    private void Enter(HeroFateState state)
    {
        State = state;
        TicksInState = 0;
    }
}

/// <summary>Why a healing touch did not happen.</summary>
public enum HealingTouchResult : byte
{
    Healed = 0,
    NoGift = 1,
    CoolingDown = 2,
    OutOfReach = 3,
    NotEnoughPower = 4,
    TargetDead = 5
}

/// <summary>The rules of the fate: decapitation, the amulet mend and the healing touch. Pure functions, no allocation.</summary>
public static class HeroFateRules
{
    /// <summary>True when the head or the neck is cut off the body (the anatomy model severs Neck and Head).</summary>
    public static bool IsDecapitated(HumanoidCombatAnatomy anatomy, in PawnHealthSet health) =>
        AnatomicalCombatResolver.GetPartCondition(anatomy, in health, PawnBodyPartIndex.Head) == HumanoidPartCondition.Severed;

    /// <summary>
    /// The amulet mend: the body comes back to the edge of life. Each destroyed part that is not cut off gets the slider
    /// fraction of its full health (a severed limb does not grow back), all open wounds stop bleeding, the blood loss
    /// falls to the slider ceiling, and the body is alive. The wounds then heal through the normal wound model
    /// (<see cref="AnatomicalCombatResolver.StepHealing"/>): this is not a full heal.
    /// </summary>
    /// <remarks>A body with no tissue model (<paramref name="anatomy"/> null) has no severed part.</remarks>
    public static unsafe void ApplyAmuletMend(ref PawnHealthSet health, HumanoidCombatAnatomy? anatomy, in HeroFateSettings settings)
    {
        for (int i = 0; i < PawnBodyPartRegistry.TotalParts; i++)
        {
            var part = (PawnBodyPartIndex)i;
            if (anatomy != null) anatomy.GetPart(part).CurrentBleedRateMlPerTick = 0.0f;
            if (health.PartHealth[i] > 0.0f) continue;
            if (anatomy != null && AnatomicalCombatResolver.GetPartCondition(anatomy, in health, part) == HumanoidPartCondition.Severed) continue;
            health.PartHealth[i] = PawnBodyPartRegistry.GetPart(part).MaxHp * settings.MendPartFloor;
        }
        health.BloodLoss = MathF.Min(health.BloodLoss, settings.MendBloodLossCeiling);
        health.IsDead = false;
    }

    /// <summary>One tick of the healing touch cool-down.</summary>
    public static void StepCooldown(ref int cooldownTicksLeft)
    {
        if (cooldownTicksLeft > 0) cooldownTicksLeft--;
    }

    /// <summary>
    /// The healing touch, the gift of both fate paths: it spends the slider cost from the faith reservoir of the Hero and
    /// mends the target with the Faith Mending rule (<see cref="FaithPowerEngine.ApplyMending"/>) at the slider strength.
    /// The open wounds of the target stop bleeding. The target must be within the touch reach (contact, Law IX).
    /// Nothing changes when the touch is refused.
    /// </summary>
    public static HealingTouchResult TryHealingTouch(
        bool hasGift, ref int cooldownTicksLeft, float distanceMeters,
        ref FaithPowerReservoir reservoir, in HeroFateSettings settings, in FaithPowerSettings faith,
        ref PawnHealthSet target, HumanoidCombatAnatomy? targetAnatomy, out float healed)
    {
        healed = 0.0f;
        if (!hasGift) return HealingTouchResult.NoGift;
        if (cooldownTicksLeft > 0) return HealingTouchResult.CoolingDown;
        if (distanceMeters > settings.TouchReachMeters) return HealingTouchResult.OutOfReach;
        if (target.IsDead) return HealingTouchResult.TargetDead;
        if (reservoir.Power < settings.HealCost) return HealingTouchResult.NotEnoughPower;

        reservoir.Power -= settings.HealCost;
        reservoir.TotalSpent += settings.HealCost;
        healed = FaithPowerEngine.ApplyMending(ref target, in faith, settings.HealStrength);
        if (targetAnatomy != null)
        {
            for (int i = 0; i < PawnBodyPartRegistry.TotalParts; i++) targetAnatomy.GetPart((PawnBodyPartIndex)i).CurrentBleedRateMlPerTick = 0.0f;
        }
        cooldownTicksLeft = settings.HealCooldownTicks;
        return HealingTouchResult.Healed;
    }

    /// <summary>
    /// One tick of the floating spirit: it moves along the input direction at the slider speed (no gravity, no collision:
    /// a spirit cannot touch the world) and stays within the leash distance of its anchor (its body or its last host).
    /// </summary>
    public static Vector3 StepSpirit(Vector3 position, Vector3 direction, Vector3 anchor, in HeroFateSettings settings)
    {
        if (direction.LengthSquared() > 1.0f) direction = Vector3.Normalize(direction);
        Vector3 next = position + (direction * (settings.SpiritSpeedMs / HeroFateSettings.TicksPerSecond));
        Vector3 offset = next - anchor;
        float leash = settings.SpiritLeashMeters;
        return offset.LengthSquared() > leash * leash ? anchor + (Vector3.Normalize(offset) * leash) : next;
    }
}

/// <summary>Who holds the amulet now.</summary>
public enum AmuletHolder : byte
{
    /// <summary>No amulet exists yet (no Hero has chosen it).</summary>
    Nobody = 0,
    Hero = 1,
    /// <summary>On the ground, or on a dead body (lootable).</summary>
    Ground = 2,
    /// <summary>A person of the world wears it (index in its roster).</summary>
    Person = 3
}

/// <summary>A person who can see the amulet: the data of the thief rule.</summary>
public readonly record struct AmuletWitness(int Index, float DistanceMeters, bool Greedy, float OpinionOfHero);

/// <summary>The one amulet of the world, as a world item: worn by the Hero, on the ground, or worn by a person.</summary>
public struct FateAmulet
{
    public AmuletHolder Holder;
    public Vector3 GroundPosition;
    public int PersonIndex;

    public readonly bool Exists => Holder != AmuletHolder.Nobody;
    public readonly bool WornByHero => Holder == AmuletHolder.Hero;

    public void GiveToHero()
    {
        Holder = AmuletHolder.Hero;
        PersonIndex = -1;
    }

    /// <summary>The amulet falls at this place (dropped, or left on a dead body).</summary>
    public void PutOnGround(Vector3 position)
    {
        Holder = AmuletHolder.Ground;
        GroundPosition = position;
        PersonIndex = -1;
    }

    /// <summary>The Hero picks the amulet up from the ground: only by contact (within the reach). Returns true on success.</summary>
    public bool TryHeroPickUp(Vector3 heroPosition, float reachMeters)
    {
        if (Holder != AmuletHolder.Ground || Vector3.Distance(heroPosition, GroundPosition) > reachMeters) return false;
        GiveToHero();
        return true;
    }

    public const float DefaultThiefPickupReachMeters = 2.0f;

    public void GiveToPerson(int index)
    {
        Holder = AmuletHolder.Person;
        PersonIndex = index;
    }

    /// <summary>A person picks the amulet up from the ground: only by contact (within <paramref name="reachMeters"/>). Returns true on success.</summary>
    public bool TryPersonPickUp(int personIndex, Vector3 personPosition, float reachMeters)
    {
        if (personIndex < 0 || Holder != AmuletHolder.Ground || Vector3.Distance(personPosition, GroundPosition) > reachMeters) return false;
        GiveToPerson(personIndex);
        return true;
    }

    /// <summary>Steps a horizontal position toward <paramref name="target"/> by at most <paramref name="maxStepMeters"/>, keeping Y unchanged.</summary>
    public static Vector3 StepHorizontalToward(Vector3 current, Vector3 target, float maxStepMeters)
    {
        if (maxStepMeters <= 0.0f) return current;
        float dx = target.X - current.X;
        float dz = target.Z - current.Z;
        float distSq = (dx * dx) + (dz * dz);
        if (distSq <= 1e-10f) return current;
        float dist = MathF.Sqrt(distSq);
        float scale = MathF.Min(maxStepMeters, dist) / dist;
        return new Vector3(current.X + (dx * scale), current.Y, current.Z + (dz * scale));
    }

    /// <summary>
    /// Advances a pending thief one step toward <see cref="GroundPosition"/> (by at most <paramref name="maxStepMeters"/>)
    /// and picks up the amulet once within <paramref name="pickupReachMeters"/>. Returns true on the tick the amulet is
    /// picked up; false while still approaching or when preconditions are not met.
    /// </summary>
    public bool StepThiefApproach(int thiefIndex, ref Vector3 thiefPosition, float maxStepMeters, float pickupReachMeters)
    {
        if (thiefIndex < 0 || Holder != AmuletHolder.Ground) return false;
        if (TryPersonPickUp(thiefIndex, thiefPosition, pickupReachMeters)) return true;
        if (maxStepMeters > 0.0f)
        {
            Vector3 delta = GroundPosition - thiefPosition;
            float distance = delta.Length();
            if (distance > 1e-5f)
            {
                float step = MathF.Min(maxStepMeters, distance);
                thiefPosition += delta * (step / distance);
            }
        }
        return TryPersonPickUp(thiefIndex, thiefPosition, pickupReachMeters);
    }

    /// <summary>
    /// The thief rule, from the psychology data of the witnesses: a Greedy witness takes the amulet (the nearest one
    /// first); with no Greedy witness, the nearest witness who dislikes the Hero (opinion below 0) takes it. Witnesses
    /// who like the Hero leave it alone. Returns the index of the thief, or -1.
    /// </summary>
    public static int ChooseThief(ReadOnlySpan<AmuletWitness> witnesses)
    {
        int best = -1;
        float bestDistance = float.PositiveInfinity;
        bool bestGreedy = false;
        foreach (var w in witnesses)
        {
            if (!w.Greedy && w.OpinionOfHero >= 0.0f) continue;
            bool better = (w.Greedy && !bestGreedy) || (w.Greedy == bestGreedy && w.DistanceMeters < bestDistance);
            if (!better) continue;
            best = w.Index;
            bestDistance = w.DistanceMeters;
            bestGreedy = w.Greedy;
        }
        return best;
    }
}
