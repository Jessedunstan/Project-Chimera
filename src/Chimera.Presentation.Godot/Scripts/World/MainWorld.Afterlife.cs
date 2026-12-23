using Godot;
using Chimera.Core.Macro.Anatomy;
using Chimera.Core.Macro.History;
using Chimera.Core.Macro.Items;
using Chimera.Core.MathEngine;
using Chimera.Core.Micro.AI;
using Chimera.Core.Micro.Anatomy;
using Chimera.Core.Micro.Fantasy;
using Chimera.Core.Micro.Kinematics;
using Chimera.Core.Micro.Society;
using Chimera.Core.Micro.Thoughts;
using Chimera.Core.Physics;
using Chimera.Core.Presentation;
using Chimera.Narrative;
using Chimera.Presentation.Godot.Camera;
using Chimera.Presentation.Godot.UI;
using Chimera.Presentation.Godot.Voxel;
using SVector3 = System.Numerics.Vector3;

namespace Chimera.Presentation.Godot.World;

/// <summary>
/// The fate of the Hero (<see cref="HeroFateMachine"/>): a mortal wound does not respawn the Hero at once. The Hero lies
/// dying, then the Earth Forge (the deity of the Hero's faith, the power of the altar) speaks and offers two paths: the
/// Ember-Heart Amulet (the body mends and wakes where it fell) or the spirit (the body stays dead; the spirit floats and
/// can enter a companion and walk in it). Both paths give the healing touch [H]. The simulation worker steps the machine;
/// the main thread shows the encounter, the amulet, the corpse and the spirit, and drives the spirit body.
/// Chat: /fate (status) | amulet | spirit | rest | enter [name] | leave | host [name] | heal [name] | drop | take | wound (debug).
/// </summary>
public partial class MainWorld
{
    private const float FateLineSeconds = 2.5f;      // UI display time of one deity line
    private const float FateBannerSeconds = 6.0f;    // UI display time
    private const float AmuletShowScale = 2.0f;      // UI size of the worn amulet model on the rig (a 6 cm amulet is not visible at a normal view distance)
    private const float AmuletGlowRange = 1.2f;      // UI light range of the ember
    private const float SpiritGlowRange = 4.0f;      // UI light range of the spirit
    private const float SpiritLabelHeight = 0.6f;    // UI offset of the spirit label above the spirit eye
    private const float HostLegSwingPerMeter = 2.4f; // the walk cycle of the Hero rig (CameraController.UpdateHeroRigArticulation)
    private const float HostLegSwingAmplitude = 0.65f;

    /// <summary>The Earth Forge speaks: original lines of this game, one at a time.</summary>
    private static readonly string[] EarthForgeLines =
    {
        "The rock under you is warm. You know this heat. It is my forge.",
        "Your blood runs into my stone, child of the deep. I tasted it at the altar.",
        "Do not close your eyes. Your part in this world is not finished.",
        "Choose. Wear my ember and mend, as iron mends in the fire. Or leave this broken shell and walk as breath among the living."
    };

    /// <summary>The published state of the fate for the main thread (the worker owns the machine).</summary>
    private readonly record struct FateView(
        HeroFateState State, HeroFatePath Path, HeroTrueDeathCause Cause, int TicksInState, int RecoveryTicksTotal, int MendCount,
        int HostIndex, bool HostAttached, int TrueDeaths, AmuletHolder AmuletHolder, SVector3 AmuletPosition, int AmuletPerson,
        SVector3 BodyPosition, SVector3 SpiritAnchor, int HealCooldownTicks, double HeroFaithPower, string Killer)
    {
        public bool BodyLiesDown => State is HeroFateState.Dying or HeroFateState.Encounter or HeroFateState.Recovering or HeroFateState.TrueDeath;
        public bool IsSpiritForm => State is HeroFateState.Spirit or HeroFateState.Possessing;
    }

    // Simulation worker
    private HeroFateSettings _fateSettings;
    private HeroFateMachine _fate = HeroFateMachine.CreateAlive();
    private FateAmulet _fateAmulet;
    private SimItemInstanceRecord _fateAmuletItem;
    private int _fateHealCooldownTicks;
    private SVector3 _fateBodyPosition;
    private SVector3 _fateSpiritAnchor;
    private string _fateKiller = "unknown";
    private ulong _fateKillerId;
    private float _fateHostWalkPhase;
    private int _amuletThiefTargetIndex = -1;
    private SVector3 _amuletThiefPosition;
    private SVector3 _amuletThiefVelocity;
    private float _amuletThiefVerticalVelocity;
    private ulong _amuletThiefNextPathTick;
    private readonly UnifiedHumanoidLocomotionEngine _amuletThiefLocomotion = new();

    // Main thread -> simulation worker
    private int _pendingFateChoice;          // HeroFateChoice (Interlocked)
    private int _pendingFateEnterHost = -1;  // companion index (Interlocked)
    private volatile bool _pendingFateLeaveHost;
    private int _pendingFateHealTarget = int.MinValue; // int.MinValue none, -1 self, else companion index (Interlocked)
    private volatile bool _pendingAmuletDrop, _pendingAmuletTake, _pendingFateWound;
    private volatile bool _autoSaveEventPending;  // worker -> main thread: save after this fate event
    private float _fateHostYaw;                    // main thread writes, worker reads (one float: no torn value)

    private readonly object _fateViewLock = new();
    private FateView _fateView = new(HeroFateState.Alive, HeroFatePath.None, HeroTrueDeathCause.None, 0, 0, 0, -1, false, 0, AmuletHolder.Nobody, default, -1, default, default, 0, 0, "unknown");

    // Main thread
    private CanvasLayer? _fateCanvas;
    private PanelContainer? _fateEncounterPanel;
    private Label? _fateEncounterText;
    private Label? _fateStatusLabel;
    private Button? _fateAmuletButton, _fateSpiritButton;
    private int _fateLinesShown;
    private HumanoidVoxelRigNode? _fateCorpseRig;
    private MeshInstance3D? _fateWornAmulet;
    private MeshInstance3D? _fatePersonAmulet;
    private Node3D? _fateGroundAmulet;
    private Node3D? _fateSpiritGlow;
    private int _fateSeenHost = -1;
    private HeroFateState _fateSeenState = HeroFateState.Alive;
    private bool _fateMouseFreed;

    /// <summary>Main thread: a consistent copy of the fate state from the last worker tick.</summary>
    private FateView ReadFateView()
    {
        lock (_fateViewLock) return _fateView;
    }

    /// <summary>_Ready, after the slider overrides: the fate settings (sliders 1090-1103 and 1017 read the command line bank).</summary>
    private void SetupHeroFate()
    {
        _fateSettings = HeroFateSettings.FromBank(_commandLineSliderBank);
        _hostSettings = HeroHostSettings.FromBank(_commandLineSliderBank);
    }

    /// <summary>True when the Hero body (or the host body) can move and act. A dying, recovering or dead Hero lies still.</summary>
    private bool HeroBodyCanAct(in FateView fate) => fate.State == HeroFateState.Possessing || (fate.State == HeroFateState.Alive && !HeroHealthView().IsDead);

    /// <summary>True when the player uses tools (mining, placing, items): in the living Hero body or in a host (Core rule).</summary>
    private bool HeroCanUseTools(in FateView fate) => HeroHostRules.CanUseTools(fate.State, HeroHealthView().IsDead);

    private string FateVoiceName => _heroFaith.Meme == FaithMemeKind.EarthForge ? "the Earth Forge" : _heroFaith.Meme.ToString();

    // ---------------------------------------------------------------------------------------------------------------
    // Simulation worker
    // ---------------------------------------------------------------------------------------------------------------

    /// <summary>Simulation worker: who struck the Hero last (the chronicle names the killer).</summary>
    private void NoteHeroStriker(string name, ulong entityId)
    {
        _fateKiller = name;
        _fateKillerId = entityId;
    }

    /// <summary>Simulation worker, each tick after the bleeding step: one tick of the fate machine and its events.</summary>
    private void StepHeroFate(ulong microTick)
    {
        if (_pendingFateWound)
        {
            _pendingFateWound = false; // debug: a mortal wound to the heart (Command Chat /fate wound, the self-test)
            NoteHeroStriker("a test wound (/fate wound)", 0);
            _heroHealth.InflictDamage(PawnBodyPartIndex.Heart, PawnBodyPartRegistry.GetPart(PawnBodyPartIndex.Heart).MaxHp);
        }

        StepCompanionBodies(); // the host's wounds bleed: a host can die or pass out in this tick
        int host = _fate.HostIndex;
        var roster = _companionRoster;
        var input = new HeroFateTickInput
        {
            BodyDead = _heroHealth.IsDead,
            Decapitated = _heroHealth.IsDead && HeroFateRules.IsDecapitated(_heroCombatAnatomy, in _heroHealth),
            AmuletWorn = _fateAmulet.WornByHero,
            Choice = (HeroFateChoice)System.Threading.Interlocked.Exchange(ref _pendingFateChoice, 0),
            EnterHost = System.Threading.Interlocked.Exchange(ref _pendingFateEnterHost, -1),
            LeaveHost = _pendingFateLeaveHost,
            HostAlive = host < 0 || roster == null || HeroHostRules.CanHoldSpirit(in roster.GetHealth(host), in _hostSettings)
        };
        _pendingFateLeaveHost = false;
        if (input.EnterHost >= 0 && (roster == null || input.EnterHost >= roster.Count || !HeroHostRules.CanHoldSpirit(in roster.GetHealth(input.EnterHost), in _hostSettings))) input.EnterHost = -1;

        HeroFateEvent e = _fate.Step(in _fateSettings, in input);
        if (e != HeroFateEvent.None) OnHeroFateEvent(e, input, host, microTick);

        HeroFateRules.StepCooldown(ref _fateHealCooldownTicks);
        ServiceFateHealRequest();
        ServiceAmuletRequests();
        StepAmuletThiefRule((long)microTick);
        StepAmuletOnPerson();
        PublishFateView();
        PublishCompanionHealthViews();
    }

    private void OnHeroFateEvent(HeroFateEvent e, in HeroFateTickInput input, int previousHost, ulong microTick)
    {
        SVector3 hero;
        lock (_heroInputLock) hero = _heroKinematicBody.Position;
        switch (e)
        {
            case HeroFateEvent.MortalWound:
                _fateBodyPosition = hero;
                FateLog($"☠ Mortal wound ({_fateKiller}). You fall and lie dying. The world goes on around you.", new Color(0.95f, 0.3f, 0.25f));
                RecordFateChronicle(HistoricalEventType.HeroMortallyWounded, $"Hero mortally wounded by {_fateKiller}");
                break;
            case HeroFateEvent.EncounterBegins:
                FateLog($"✦ The stone grows warm under you. {FateVoiceName} is here.", new Color(1.0f, 0.75f, 0.35f));
                break;
            case HeroFateEvent.AmuletChosen:
                _fateAmuletItem = SimItemOwnershipEngine.CreateInstance(SimItemArchetypeId.EmberHeartAmulet, crafterEntityId: 0, ownerEntityId: HeroCombatEntityId, microTick: microTick);
                _fateAmulet.GiveToHero();
                MendHeroBody();
                FateSay("Then wear it, and stand when the fire has done its work.");
                FateLog($"✦ The Ember-Heart Amulet hangs on your neck (item #{_fateAmuletItem.InstanceId}). Your wounds close slowly; you wake in {_fate.RecoveryTicksTotal / (float)HeroFateSettings.TicksPerSecond:F0} s. Gift: the healing touch [H].", new Color(1.0f, 0.8f, 0.4f));
                break;
            case HeroFateEvent.AmuletMends:
                MendHeroBody();
                FateLog($"✦ The amulet burns on your chest. The Forge mends you again (mend {_fate.MendCount}); you wake in {_fate.RecoveryTicksTotal / (float)HeroFateSettings.TicksPerSecond:F0} s.", new Color(1.0f, 0.8f, 0.4f));
                break;
            case HeroFateEvent.Woke:
                _autoSaveEventPending = true;
                FateLog("✦ You wake where you fell. Your wounds still heal.", new Color(0.65f, 0.9f, 0.6f));
                break;
            case HeroFateEvent.SpiritChosen:
                _fateSpiritAnchor = _fateBodyPosition;
                FateSay("Then go, light as smoke. A body is only a tool. Borrow one.");
                FateLog($"👻 You leave your body. It lies dead with your items. You float ([Space] up, [Ctrl] down) up to {_fateSettings.SpiritLeashMeters:F0} m from it. [G] enters a living person within {_fateSettings.TouchReachMeters:F1} m. Gift: the healing touch [H] in a host.", new Color(0.7f, 0.85f, 1.0f));
                break;
            case HeroFateEvent.EnteredHost:
                string name = _companionRoster?.GetName(_fate.HostIndex) ?? "?";
                FateLog($"👻 You enter {name}. You walk with the normal controls. {name} keeps their own memories and needs. [G] leaves.", new Color(0.7f, 0.85f, 1.0f));
                break;
            case HeroFateEvent.LeftHost:
            case HeroFateEvent.HostLost:
                ReleaseFateHost(previousHost, hero);
                _fateSpiritAnchor = hero;
                _autoSaveEventPending = e == HeroFateEvent.LeftHost;
                FateLog(e == HeroFateEvent.LeftHost
                    ? $"👻 You leave {_companionRoster?.GetName(previousHost)}. They act on their own again."
                    : $"👻 Your host {_companionRoster?.GetName(previousHost)} {(_companionRoster != null && _companionRoster.GetHealth(previousHost).IsDead ? "died" : "was knocked out")}. You are thrown out; you can enter another person.", new Color(0.7f, 0.85f, 1.0f));
                break;
            case HeroFateEvent.HostAttached:
                FateLog($"👻 You and {_companionRoster?.GetName(_fate.HostIndex)} have grown together. You cannot leave this body now.", new Color(0.8f, 0.7f, 1.0f));
                break;
            case HeroFateEvent.Revived:
                FateLog("✦ Your body lives again before the choice.", new Color(0.65f, 0.9f, 0.6f));
                break;
            case HeroFateEvent.TrueDeath:
                if (previousHost >= 0) ReleaseFateHost(previousHost, hero);
                _heroHealth.IsDead = true; // the amulet held a recovering body; without it the body dies
                if (_fateAmulet.WornByHero) _fateAmulet.PutOnGround(_fateBodyPosition == default ? hero : _fateBodyPosition);
                string why = _fate.Cause switch
                {
                    HeroTrueDeathCause.Decapitated => "Your head is cut off. Not even the Forge can mend that.",
                    HeroTrueDeathCause.AmuletNotWorn => "You die without the amulet. The Forge has nothing to hold you with.",
                    HeroTrueDeathCause.LetGo => "You let go. The stone keeps what it is given.",
                    HeroTrueDeathCause.ChoiceTimedOut => "The forge cools. You slip into the stone.",
                    _ => "You die."
                };
                FateLog($"☠ {why} ({_fateKiller})", new Color(0.95f, 0.25f, 0.2f));
                RecordFateChronicle(HistoricalEventType.HeroTrulyDied, $"Hero slain for good by {_fateKiller}");
                break;
        }
        GD.Print($"[Fate] {e}: state {_fate.State}, path {_fate.Path}, cause {_fate.Cause}, mends {_fate.MendCount}, recovery {_fate.RecoveryTicksTotal} ticks, host {_fate.HostIndex}, amulet {_fateAmulet.Holder}, killer {_fateKiller}, tick {microTick}.");
    }

    /// <summary>Simulation worker: the amulet mend on the Hero body (Core rule), and the rig keeps its lost limbs.</summary>
    private void MendHeroBody()
    {
        HeroFateRules.ApplyAmuletMend(ref _heroHealth, _heroCombatAnatomy, in _fateSettings);
        _heroTicksDead = 0;
    }

    /// <summary>Simulation worker: the host walks into its crew again from where the player left it.</summary>
    private void ReleaseFateHost(int host, SVector3 at)
    {
        if (host < 0 || _companionRoster == null) return;
        _companionRoster.HoldAt(host, at);
        if (_builderCrewReady && host < _builderCrew!.BuilderCount)
        {
            _builderCrew.PlaceBuilder(host, at);
            _builderCrew.SetBuilderEnabled(host, _companionRoster.IsBuilderWorking(host));
        }
    }

    /// <summary>Simulation worker, in StepCompanions after the builder gate: the possessed host goes where the player walks.</summary>
    private void HoldPossessedHost(PledgedCompanionRoster roster, Chimera.Core.Micro.AI.BlueprintBuilderCrew crew)
    {
        if (_fate.State != HeroFateState.Possessing) return;
        int host = _fate.HostIndex;
        SVector3 at;
        lock (_heroInputLock) at = _heroKinematicBody.Position;
        roster.HoldAt(host, at);
        if (host < crew.BuilderCount)
        {
            crew.SetBuilderEnabled(host, false);
            crew.PlaceBuilder(host, at);
        }
    }

    /// <summary>Simulation worker, after the crew writes its pawns: the possessed host is drawn at the controlled body.</summary>
    private void OverridePossessedHostPawn(PawnRenderState[] pawns)
    {
        if (_fate.State != HeroFateState.Possessing) return;
        int slot = pawns.Length - Chimera.Core.Micro.AI.BlueprintBuilderCrew.MaxBuilders + _fate.HostIndex;
        if (_fate.HostIndex >= Chimera.Core.Micro.AI.BlueprintBuilderCrew.MaxBuilders || slot < 0) return;
        SVector3 at, velocity;
        lock (_heroInputLock)
        {
            at = _heroKinematicBody.Position;
            velocity = _heroKinematicBody.Velocity;
        }
        float speed = System.MathF.Sqrt((velocity.X * velocity.X) + (velocity.Z * velocity.Z));
        _fateHostWalkPhase = speed > 0.15f ? (_fateHostWalkPhase + (speed * HostLegSwingPerMeter / HeroFateSettings.TicksPerSecond)) % System.MathF.Tau : 0.0f;
        float leg = System.MathF.Sin(_fateHostWalkPhase) * HostLegSwingAmplitude * System.Math.Clamp(speed / 6.2f, 0.25f, 1.15f);
        pawns[slot] = pawns[slot] with { Position = at, RotationEuler = new SVector3(0.0f, _fateHostYaw + System.MathF.PI, 0.0f), LegSwingAngleRad = leg, ArmSwingAngleRad = leg * 0.85f };
    }

    /// <summary>Simulation worker: the healing touch request ([H] or /fate heal): self, or a companion within the touch reach.</summary>
    private void ServiceFateHealRequest()
    {
        int target = System.Threading.Interlocked.Exchange(ref _pendingFateHealTarget, int.MinValue);
        if (target == int.MinValue) return;
        SVector3 hero;
        lock (_heroInputLock) hero = _heroKinematicBody.Position;
        ref FaithPowerReservoir reservoir = ref _faithReservoirs[(int)_heroFaith.Meme];
        double powerBefore = reservoir.Power;
        HealingTouchResult result;
        float healed;
        string who;
        if (target < 0)
        {
            // Self: the Hero's own body. In a host, the host body is the companion (its own tissue model).
            if (_fate.State == HeroFateState.Possessing && _companionRoster != null)
            {
                who = _companionRoster.GetName(_fate.HostIndex);
                result = HeroFateRules.TryHealingTouch(_fate.CanUseHealingGift, ref _fateHealCooldownTicks, 0.0f, ref reservoir, in _fateSettings, in _faithSettings, ref _companionRoster.GetHealth(_fate.HostIndex), _companionRoster.GetCombatAnatomy(_fate.HostIndex), out healed);
            }
            else
            {
                who = "yourself";
                result = HeroFateRules.TryHealingTouch(_fate.CanUseHealingGift, ref _fateHealCooldownTicks, 0.0f, ref reservoir, in _fateSettings, in _faithSettings, ref _heroHealth, _heroCombatAnatomy, out healed);
            }
        }
        else if (_companionRoster != null && target < _companionRoster.Count)
        {
            who = _companionRoster.GetName(target);
            float distance = SVector3.Distance(hero, _companionRoster.GetPosition(target));
            result = HeroFateRules.TryHealingTouch(_fate.CanUseHealingGift, ref _fateHealCooldownTicks, distance, ref reservoir, in _fateSettings, in _faithSettings, ref _companionRoster.GetHealth(target), _companionRoster.GetCombatAnatomy(target), out healed);
        }
        else return;

        string line = result switch
        {
            HealingTouchResult.Healed => $"✚ Healing touch on {who}: {healed:F1} part health back, the bleeding stops. {FateVoiceName} power {powerBefore:F1} -> {reservoir.Power:F1}. Next touch in {_fateSettings.HealCooldownTicks / (float)HeroFateSettings.TicksPerSecond:F0} s.",
            HealingTouchResult.NoGift => "✚ You have no healing gift. It comes from the choice before the Forge.",
            HealingTouchResult.CoolingDown => $"✚ The gift is not ready: {_fateHealCooldownTicks / (float)HeroFateSettings.TicksPerSecond:F0} s.",
            HealingTouchResult.OutOfReach => $"✚ {who} is too far. Touch them (within {_fateSettings.TouchReachMeters:F1} m).",
            HealingTouchResult.NotEnoughPower => $"✚ Not enough faith power: {reservoir.Power:F1} of {_fateSettings.HealCost:F1}. Pray or sacrifice at the altar.",
            _ => $"✚ {who} is dead. A touch cannot heal the dead."
        };
        _commandChat?.AddLogMessage($"[color=#a5d6a7]{line}[/color]");
        GD.Print($"[Fate] Heal {result}: {line}");
    }

    /// <summary>Simulation worker: /fate drop and /fate take (contact pick-up within the touch reach).</summary>
    private void ServiceAmuletRequests()
    {
        SVector3 hero;
        lock (_heroInputLock) hero = _heroKinematicBody.Position;
        if (_pendingAmuletDrop)
        {
            _pendingAmuletDrop = false;
            if (_fateAmulet.WornByHero && HeroBodyCanActOnWorker())
            {
                _fateAmulet.PutOnGround(hero);
                RecordFateChronicle(HistoricalEventType.ArtifactLost, "Ember-Heart Amulet laid on the ground");
                FateLog($"✦ You take off the amulet and lay it down at ({hero.X:F0}, {hero.Y:F0}, {hero.Z:F0}). Without it, a mortal wound is your last.", new Color(1.0f, 0.75f, 0.45f));
            }
            else _commandChat?.AddLogMessage("[color=#ffcc80]✦ You do not wear the amulet.[/color]");
        }
        if (_pendingAmuletTake)
        {
            _pendingAmuletTake = false;
            if (HeroBodyCanActOnWorker() && _fate.State == HeroFateState.Alive && _fateAmulet.TryHeroPickUp(hero, _fateSettings.TouchReachMeters))
            {
                RecordFateChronicle(HistoricalEventType.ArtifactRecovered, "Ember-Heart Amulet taken up by the Hero");
                FateLog("✦ You put on the Ember-Heart Amulet.", new Color(1.0f, 0.8f, 0.4f));
            }
            else
            {
                string where = _fateAmulet.Holder switch
                {
                    AmuletHolder.Ground => $"it lies {SVector3.Distance(hero, _fateAmulet.GroundPosition):F1} m away (reach {_fateSettings.TouchReachMeters:F1} m)",
                    AmuletHolder.Person => $"{_companionRoster?.GetName(_fateAmulet.PersonIndex)} wears it",
                    AmuletHolder.Hero => "you wear it already",
                    _ => "no amulet exists yet"
                };
                _commandChat?.AddLogMessage($"[color=#ffcc80]✦ You cannot take the amulet: {where}.[/color]");
            }
        }
    }

    private bool HeroBodyCanActOnWorker() => !_heroHealth.IsDead && _fate.State == HeroFateState.Alive;

    /// <summary>
    /// Simulation worker: when the Hero is dead for good or has left the body as a spirit, a companion who sees the
    /// amulet on the ground becomes the pending thief (<see cref="_amuletThiefTargetIndex"/>) and walks to it each tick
    /// until within pickup reach (at most 2.0 m), then picks up and wears the amulet.
    /// </summary>
    private void StepAmuletThiefRule(long tick)
    {
        var roster = _companionRoster;
        if (roster == null || _voxelWorld == null || _fateAmulet.Holder != AmuletHolder.Ground
            || (_fate.State != HeroFateState.TrueDeath && !_fate.IsSpiritForm))
        {
            ClearAmuletThiefTarget();
            return;
        }

        if (_amuletThiefTargetIndex < 0)
        {
            if ((ulong)tick % (ulong)HeroFateSettings.TicksPerSecond != 0UL) return;
            float sight = _voiceParameterBank.GetSliderValue(SliderId.VoiceColonistTalkDistance);
            System.Span<AmuletWitness> witnesses = stackalloc AmuletWitness[PledgedCompanionRoster.MaxCompanions];
            int count = 0;
            var eye = new SVector3(0.0f, PledgedCompanionRoster.EyeHeightMeters, 0.0f);
            for (int i = 0; i < roster.Count && count < witnesses.Length; i++)
            {
                if (_fate.State == HeroFateState.Possessing && i == _fate.HostIndex) continue; // the player's own host does not steal
                if (roster.GetHealth(i).IsDead) continue;
                SVector3 p = roster.GetPosition(i);
                float d = SVector3.Distance(p, _fateAmulet.GroundPosition);
                if (d > sight || !PledgedCompanionRoster.HasLineOfSight(_voxelWorld, p + eye, _fateAmulet.GroundPosition + eye)) continue;
                witnesses[count++] = new AmuletWitness(i, d, roster.GetProfile(i).HasTrait(PawnTraitFlags.Greedy), roster.GetOpinion(i));
            }
            int thief = FateAmulet.ChooseThief(witnesses[..count]);
            if (thief < 0) return;
            _amuletThiefTargetIndex = thief;
            _amuletThiefPosition = roster.GetPosition(thief);
            _amuletThiefVelocity = SVector3.Zero;
            _amuletThiefVerticalVelocity = 0.0f;
            _amuletThiefNextPathTick = 0UL;
            _amuletThiefLocomotion.CancelPath();
        }

        int target = _amuletThiefTargetIndex;
        if (target >= roster.Count
            || (_fate.State == HeroFateState.Possessing && target == _fate.HostIndex)
            || roster.GetHealth(target).IsDead)
        {
            ClearAmuletThiefTarget();
            return;
        }

        float pickupReach = System.MathF.Min(_fateSettings.TouchReachMeters, FateAmulet.DefaultThiefPickupReachMeters);
        if (_fateAmulet.TryPersonPickUp(target, _amuletThiefPosition, pickupReach))
        {
            CompleteAmuletTheft(roster, target);
            return;
        }

        ulong microTick = (ulong)tick;
        if (!_amuletThiefLocomotion.HasActivePath && _pathfinder != null && microTick >= _amuletThiefNextPathTick)
        {
            _amuletThiefNextPathTick = microTick + 15UL;
            _amuletThiefLocomotion.RequestPath(_pathfinder, _voxelWorld, _amuletThiefPosition, _fateAmulet.GroundPosition, microTick, BlueprintBuilderCrew.PathSearchNodeBudget);
        }

        bool movedByPath = false;
        if (_amuletThiefLocomotion.HasActivePath)
        {
            movedByPath = _amuletThiefLocomotion.StepMicroTick(microTick, _voxelWorld, in roster.GetHealth(target), ref _amuletThiefPosition, ref _amuletThiefVelocity, out _, out _);
            AgentGravityGrounding.Step(_voxelWorld, ref _amuletThiefPosition, ref _amuletThiefVerticalVelocity);
        }

        if (!movedByPath && !_amuletThiefLocomotion.HasActivePath)
        {
            SVector3 nextPos = FateAmulet.StepHorizontalToward(_amuletThiefPosition, _fateAmulet.GroundPosition, roster.Settings.WalkSpeed / HeroFateSettings.TicksPerSecond);
            int footX = (int)System.MathF.Floor(nextPos.X);
            int footY = (int)System.MathF.Floor(_amuletThiefPosition.Y);
            int footZ = (int)System.MathF.Floor(nextPos.Z);
            if (_voxelWorld.GetVoxel(footX, footY, footZ).IsSolid)
            {
                if (!_voxelWorld.GetVoxel(footX, footY + 1, footZ).IsSolid && !_voxelWorld.GetVoxel(footX, footY + 2, footZ).IsSolid)
                {
                    nextPos.Y = footY + 1.0f;
                }
                else
                {
                    nextPos = _amuletThiefPosition;
                }
            }
            _amuletThiefPosition = nextPos;
            AgentGravityGrounding.Step(_voxelWorld, ref _amuletThiefPosition, ref _amuletThiefVerticalVelocity);
        }

        roster.HoldAt(target, _amuletThiefPosition);
        if (_builderCrewReady && target < _builderCrew!.BuilderCount)
        {
            _builderCrew.SetBuilderEnabled(target, false);
            _builderCrew.PlaceBuilder(target, _amuletThiefPosition);
        }

        if (_fateAmulet.TryPersonPickUp(target, _amuletThiefPosition, pickupReach))
        {
            CompleteAmuletTheft(roster, target);
        }
    }

    private void CompleteAmuletTheft(PledgedCompanionRoster roster, int thief)
    {
        string name = roster.GetName(thief);
        string motive = roster.GetProfile(thief).HasTrait(PawnTraitFlags.Greedy) ? "greed" : $"no love for you (opinion {roster.GetOpinion(thief):F0})";
        ClearAmuletThiefTarget();
        RecordFateChronicle(HistoricalEventType.ArtifactStolen, $"{name} took the Ember-Heart Amulet");
        FateLog($"✦ {name} saw the amulet and took it, out of {motive}. {name} wears it now. (Hero killed by {_fateKiller}.)", new Color(1.0f, 0.6f, 0.3f));
    }

    private void ClearAmuletThiefTarget()
    {
        int previous = _amuletThiefTargetIndex;
        _amuletThiefTargetIndex = -1;
        _amuletThiefVelocity = SVector3.Zero;
        _amuletThiefVerticalVelocity = 0.0f;
        _amuletThiefNextPathTick = 0UL;
        _amuletThiefLocomotion.CancelPath();
        if (previous >= 0 && _companionRoster != null && _builderCrewReady && previous < _builderCrew!.BuilderCount)
        {
            _builderCrew.SetBuilderEnabled(previous, _companionRoster.IsBuilderWorking(previous));
        }
    }

    /// <summary>Simulation worker: the amulet works for whoever wears it. A dead wearer is mended (Core rule).</summary>
    private void StepAmuletOnPerson()
    {
        var roster = _companionRoster;
        if (roster == null || _fateAmulet.Holder != AmuletHolder.Person) return;
        ref PawnHealthSet health = ref roster.GetHealth(_fateAmulet.PersonIndex);
        if (!health.IsDead) return;
        HeroFateRules.ApplyAmuletMend(ref health, roster.GetCombatAnatomy(_fateAmulet.PersonIndex), in _fateSettings);
        FateLog($"✦ The amulet burns on {roster.GetName(_fateAmulet.PersonIndex)}'s chest and mends a mortal wound.", new Color(1.0f, 0.8f, 0.4f));
    }

    private void RecordFateChronicle(HistoricalEventType type, string summary)
    {
        SVector3 p = _fateBodyPosition;
        _historicalLedger.RecordEvent(type, _currentSimMicroTick, (int)HeroCombatEntityId, (int)_fateKillerId, (int)p.X, (int)p.Y, (int)p.Z, summary.AsSpan());
    }

    private void PublishFateView()
    {
        var view = new FateView(_fate.State, _fate.Path, _fate.Cause, _fate.TicksInState, _fate.RecoveryTicksTotal, _fate.MendCount,
            _fate.HostIndex, _fate.HostAttached, _fate.TrueDeathCount, _fateAmulet.Holder, _fateAmulet.GroundPosition, _fateAmulet.PersonIndex,
            _fateBodyPosition, _fateSpiritAnchor, _fateHealCooldownTicks, _faithReservoirs[(int)_heroFaith.Meme].Power, _fateKiller);
        lock (_fateViewLock) _fateView = view;
    }

    /// <summary>Any thread: a line in the chat and the banner (both go to the main thread by themselves), and the log.</summary>
    private void FateLog(string line, Color color)
    {
        _commandChat?.AddLogMessage($"[color=#{color.ToHtml(false)}]{ChatMarkup.EscapeBbcode(line)}[/color]");
        TriggerAlertBanner(line, FateBannerSeconds, color);
        GD.Print($"[Fate] {line}");
    }

    private void FateSay(string line) => FateLog($"{FateVoiceName}: \"{line}\"", new Color(1.0f, 0.78f, 0.4f));

    // ---------------------------------------------------------------------------------------------------------------
    // Main thread
    // ---------------------------------------------------------------------------------------------------------------

    /// <summary>Main thread: a choice from a button or the chat. The worker applies it in its next tick.</summary>
    private void RequestFateChoice(HeroFateChoice choice) => System.Threading.Interlocked.Exchange(ref _pendingFateChoice, (int)choice);

    /// <summary>Main thread: [H] or /fate heal: the healing touch on yourself (-1) or a companion (index).</summary>
    private void RequestHealingTouch(int target) => System.Threading.Interlocked.Exchange(ref _pendingFateHealTarget, target);

    /// <summary>Main thread: [G] or /fate enter|leave. In a host: leave. As a spirit: enter the nearest living companion in reach (a pledged one first).</summary>
    private void RequestSpiritHostToggle(string? name = null)
    {
        var fate = ReadFateView();
        if (fate.State == HeroFateState.Possessing)
        {
            if (fate.HostAttached) _commandChat?.AddLogMessage("[color=#b39ddb]👻 You are bound to this body now. You cannot leave it.[/color]");
            else _pendingFateLeaveHost = true;
            return;
        }
        if (fate.State != HeroFateState.Spirit)
        {
            _commandChat?.AddLogMessage("[color=#b0bec5]👻 Only a spirit can enter a body. Your path comes from the choice before the Forge.[/color]");
            return;
        }
        int host = FindSpiritHost(name, out string report);
        if (host >= 0) System.Threading.Interlocked.Exchange(ref _pendingFateEnterHost, host);
        _commandChat?.AddLogMessage($"[color=#b3e5fc]👻 {report}[/color]");
    }

    /// <summary>The living companion nearest to the spirit within the touch reach; a Pledged companion comes first.</summary>
    private int FindSpiritHost(string? name, out string report)
    {
        var roster = _companionRoster;
        if (roster == null)
        {
            report = "No person is near.";
            return -1;
        }
        SVector3 spirit;
        lock (_heroInputLock) spirit = _heroKinematicBody.Position;
        int best = -1;
        float bestDistance = float.PositiveInfinity;
        bool bestPledged = false;
        float nearest = float.PositiveInfinity;
        string nearestName = "nobody";
        for (int i = 0; i < roster.Count; i++)
        {
            if (!_companionStatus[i].TryRead(out var s)) continue;
            if (name != null && !s.Name.Equals(name, System.StringComparison.OrdinalIgnoreCase)) continue;
            float d = SVector3.Distance(spirit, s.Position);
            if (d < nearest) { nearest = d; nearestName = s.Name; }
            if (d > _fateSettings.TouchReachMeters) continue;
            bool pledged = s.Oath == CompanionOathState.Pledged;
            if ((pledged && !bestPledged) || (pledged == bestPledged && d < bestDistance))
            {
                best = i;
                bestDistance = d;
                bestPledged = pledged;
            }
        }
        report = best >= 0
            ? $"You reach for {roster.GetName(best)} ({bestDistance:F1} m)."
            : $"No living person within {_fateSettings.TouchReachMeters:F1} m. The nearest is {nearestName}, {nearest:F1} m away.";
        return best;
    }

    /// <summary>Main thread, _PhysicsProcess: one tick of the floating spirit (no gravity, no collision, on the leash).</summary>
    private void StepSpiritBody(in Chimera.Core.Physics.KinematicInput intent, in FateView fate)
    {
        var move = new SVector3(intent.MoveDirection.X, intent.Jump ? 1.0f : intent.Dive ? -1.0f : 0.0f, intent.MoveDirection.Y);
        if (_fateProofSpiritDirection != SVector3.Zero) move = _fateProofSpiritDirection;
        _heroKinematicBody.Position = HeroFateRules.StepSpirit(_heroKinematicBody.Position, move, fate.SpiritAnchor, in _fateSettings);
        _heroKinematicBody.Velocity = SVector3.Zero;
        _heroKinematicBody.Flags &= ~Chimera.Core.Physics.KinematicCollisionFlags.Grounded;
    }

    /// <summary>Main thread, each frame: the encounter panel, the status line, the amulet, the corpse, the spirit and the host.</summary>
    private void UpdateHeroFate()
    {
        if (_cameraController == null) return;
        var fate = ReadFateView();
        EnsureFateUi();
        _fateHostYaw = _cameraController.HeroYaw;

        // A new host: the controlled body goes into it (the host body is the Hero body from now on).
        if (fate.State == HeroFateState.Possessing && fate.HostIndex != _fateSeenHost && fate.HostIndex >= 0 && _companionStatus[fate.HostIndex].TryRead(out var hostStatus))
        {
            TeleportHero(new Vector3(hostStatus.Position.X, hostStatus.Position.Y, hostStatus.Position.Z));
        }
        _fateSeenHost = fate.State == HeroFateState.Possessing ? fate.HostIndex : -1;

        if (fate.State != _fateSeenState)
        {
            if (fate.State == HeroFateState.Encounter) _fateLinesShown = 0;
            if (fate.State == HeroFateState.Spirit && _fateSeenState == HeroFateState.Encounter) SpawnFateCorpse(fate.BodyPosition);
            if (!fate.IsSpiritForm) RemoveFateCorpse();
            _fateSeenState = fate.State;
        }

        UpdateFateEncounterPanel(in fate);
        UpdateFateStatusLine(in fate);
        UpdateFateVisuals(in fate);
    }

    private void EnsureFateUi()
    {
        if (_fateCanvas != null) return;
        _fateCanvas = new CanvasLayer { Name = "FateCanvas", Layer = 12 };
        AddChild(_fateCanvas);

        _fateStatusLabel = new Label { Name = "FateStatus", HorizontalAlignment = HorizontalAlignment.Center, Visible = false };
        _fateStatusLabel.SetAnchorsPreset(Control.LayoutPreset.CenterTop);
        _fateStatusLabel.Position = new Vector2(-420, 118);
        _fateStatusLabel.Size = new Vector2(840, 28);
        _fateStatusLabel.AddThemeFontSizeOverride("font_size", 16);
        _fateStatusLabel.AddThemeColorOverride("font_outline_color", new Color(0, 0, 0));
        _fateStatusLabel.AddThemeConstantOverride("outline_size", 6);
        _fateCanvas.AddChild(_fateStatusLabel);

        _fateEncounterPanel = new PanelContainer { Name = "FateEncounter", Visible = false };
        _fateEncounterPanel.SetAnchorsPreset(Control.LayoutPreset.Center);
        _fateEncounterPanel.Position = new Vector2(-330, -150);
        _fateEncounterPanel.CustomMinimumSize = new Vector2(660, 300);
        var style = new StyleBoxFlat { BgColor = new Color(0.12f, 0.06f, 0.03f, 0.88f), BorderColor = new Color(1.0f, 0.55f, 0.2f), CornerRadiusTopLeft = 8, CornerRadiusTopRight = 8, CornerRadiusBottomLeft = 8, CornerRadiusBottomRight = 8 };
        style.SetBorderWidthAll(2);
        style.SetContentMarginAll(16);
        _fateEncounterPanel.AddThemeStyleboxOverride("panel", style);
        var box = new VBoxContainer();
        box.AddThemeConstantOverride("separation", 10);
        _fateEncounterPanel.AddChild(box);
        var title = new Label { Text = $"🔥 {char.ToUpperInvariant(FateVoiceName[0])}{FateVoiceName[1..]} speaks", HorizontalAlignment = HorizontalAlignment.Center };
        title.AddThemeFontSizeOverride("font_size", 20);
        title.AddThemeColorOverride("font_color", new Color(1.0f, 0.75f, 0.35f));
        box.AddChild(title);
        _fateEncounterText = new Label { AutowrapMode = TextServer.AutowrapMode.WordSmart, CustomMinimumSize = new Vector2(620, 130) };
        _fateEncounterText.AddThemeFontSizeOverride("font_size", 15);
        box.AddChild(_fateEncounterText);
        var amulet = new Button { Text = "🔥 Take the Ember-Heart Amulet: mend and stay in your body", CustomMinimumSize = new Vector2(620, 36) };
        amulet.AddThemeFontSizeOverride("font_size", 14);
        amulet.Pressed += () => RequestFateChoice(HeroFateChoice.Amulet);
        box.AddChild(amulet);
        _fateAmuletButton = amulet;
        var spirit = new Button { Text = "👻 Leave your body as a spirit: float, and borrow a living body", CustomMinimumSize = new Vector2(620, 36) };
        spirit.AddThemeFontSizeOverride("font_size", 14);
        spirit.Pressed += () => RequestFateChoice(HeroFateChoice.Spirit);
        box.AddChild(spirit);
        _fateSpiritButton = spirit;
        var rest = new Button { Text = "Let go (die for good)", CustomMinimumSize = new Vector2(620, 26) };
        rest.AddThemeFontSizeOverride("font_size", 11);
        rest.Pressed += () => RequestFateChoice(HeroFateChoice.LetGo);
        box.AddChild(rest);
        _fateCanvas.AddChild(_fateEncounterPanel);
    }

    /// <summary>The encounter: the lines come one at a time, then the choice. The mouse is free while the panel shows.</summary>
    private void UpdateFateEncounterPanel(in FateView fate)
    {
        if (_fateEncounterPanel == null || _fateEncounterText == null || _cameraController == null) return;
        bool show = fate.State == HeroFateState.Encounter;
        if (show)
        {
            int due = System.Math.Min(EarthForgeLines.Length, 1 + (int)(fate.TicksInState / (FateLineSeconds * HeroFateSettings.TicksPerSecond)));
            while (_fateLinesShown < due)
            {
                FateSay(EarthForgeLines[_fateLinesShown]);
                _fateLinesShown++;
            }
            var text = new System.Text.StringBuilder();
            for (int i = 0; i < _fateLinesShown; i++) text.Append('"').Append(EarthForgeLines[i]).Append("\"\n");
            float left = (_fateSettings.ChoiceTicks - fate.TicksInState) / (float)HeroFateSettings.TicksPerSecond;
            text.Append($"\n(The Forge waits {left:F0} s. Chat: /fate amulet, /fate spirit, /fate rest.)");
            _fateEncounterText.Text = text.ToString();
        }
        _fateEncounterPanel.Visible = show;
        if (show && !_fateMouseFreed && !_isPaused)
        {
            _fateMouseFreed = true;
            Input.MouseMode = Input.MouseModeEnum.Visible;
        }
        else if (!show && _fateMouseFreed)
        {
            _fateMouseFreed = false;
            if (!_isPaused && !(_commandChat?.IsOpen ?? false) && _cameraController.Mode != CameraMode.CommanderOrbit) Input.MouseMode = Input.MouseModeEnum.Captured;
        }
    }

    private void UpdateFateStatusLine(in FateView fate)
    {
        if (_fateStatusLabel == null || _fateCanvas == null) return;
        _fateCanvas.Visible = !_isAutomatedCaptureRun || _autoCaptureAfterlifeProof || _autoCaptureAfterlifeHostProof || _autoSelfTest;
        float seconds = fate.TicksInState / (float)HeroFateSettings.TicksPerSecond;
        string gift = fate.Path != HeroFatePath.None
            ? fate.HealCooldownTicks > 0 ? $" · Healing touch [H]: {fate.HealCooldownTicks / (float)HeroFateSettings.TicksPerSecond:F0} s" : $" · Healing touch [H]: ready (power {fate.HeroFaithPower:F1})"
            : string.Empty;
        string amulet = fate.AmuletHolder == AmuletHolder.Hero ? " · Ember-Heart Amulet worn" : string.Empty;
        string text = fate.State switch
        {
            HeroFateState.Dying => $"☠ You lie dying ({seconds:F0} s). [P] pauses.",
            HeroFateState.Encounter => $"🔥 {FateVoiceName} speaks.",
            HeroFateState.Recovering => $"✦ The amulet mends you: you wake in {(fate.RecoveryTicksTotal - fate.TicksInState) / (float)HeroFateSettings.TicksPerSecond:F0} s.",
            HeroFateState.Spirit => $"👻 Spirit · {SVector3.Distance(_heroKinematicBody.Position, fate.SpiritAnchor):F0} of {_fateSettings.SpiritLeashMeters:F0} m from your anchor · [G] enter a person within {_fateSettings.TouchReachMeters:F1} m",
            HeroFateState.Possessing => $"👻 In {(_companionRoster != null && fate.HostIndex >= 0 ? _companionRoster.GetName(fate.HostIndex) : "?")} · health {ControlledBodyHealthView().GetOverallHealthFraction():P0}{(fate.HostAttached ? " (bound)" : " · [G] leave")}{gift}",
            HeroFateState.TrueDeath => $"☠ Dead for good ({fate.Cause}). A new life starts at the shelter.",
            _ => fate.Path != HeroFatePath.None || fate.AmuletHolder == AmuletHolder.Hero ? $"{fate.Path} path{amulet}{gift}" : string.Empty
        };
        _fateStatusLabel.Text = text;
        _fateStatusLabel.Visible = text.Length > 0;
    }

    /// <summary>The worn amulet on the Hero rig chest, the amulet on the ground, the corpse and the spirit glow.</summary>
    private void UpdateFateVisuals(in FateView fate)
    {
        var rig = _cameraController!.HeroRig;
        if (rig != null && IsInstanceValid(rig))
        {
            if (_fateWornAmulet == null)
            {
                _fateWornAmulet = new MeshInstance3D { Name = "WornAmulet", Mesh = MicroVoxelItemCatalog.GetMesh("ember_heart_amulet"), Scale = Vector3.One * AmuletShowScale, Position = new Vector3(0.0f, 1.12f, 0.17f) };
                _fateWornAmulet.AddChild(new OmniLight3D { LightColor = new Color(1.0f, 0.45f, 0.15f), LightEnergy = 1.2f, OmniRange = AmuletGlowRange, Position = new Vector3(0.0f, 0.04f, 0.05f) });
                rig.AddChild(_fateWornAmulet);
            }
            _fateWornAmulet.Visible = fate.AmuletHolder == AmuletHolder.Hero;
            if (fate.IsSpiritForm) rig.Visible = false; // the player is a spirit: the corpse rig is the body
        }

        bool onGround = fate.AmuletHolder == AmuletHolder.Ground;
        if (onGround && _fateGroundAmulet == null)
        {
            _fateGroundAmulet = new Node3D { Name = "GroundAmulet" };
            _fateGroundAmulet.AddChild(new MeshInstance3D { Mesh = MicroVoxelItemCatalog.GetMesh("ember_heart_amulet"), Scale = Vector3.One * AmuletShowScale, RotationDegrees = new Vector3(-90, 0, 0) });
            _fateGroundAmulet.AddChild(new OmniLight3D { LightColor = new Color(1.0f, 0.45f, 0.15f), LightEnergy = 1.5f, OmniRange = AmuletGlowRange * 1.5f, Position = new Vector3(0, 0.15f, 0) });
            AddChild(_fateGroundAmulet);
        }
        if (_fateGroundAmulet != null)
        {
            _fateGroundAmulet.Visible = onGround;
            if (onGround) _fateGroundAmulet.Position = new Vector3(fate.AmuletPosition.X, GroundHeightBelow(new Vector3(fate.AmuletPosition.X, fate.AmuletPosition.Y + 0.5f, fate.AmuletPosition.Z)) + 0.02f, fate.AmuletPosition.Z);
        }

        bool onPerson = fate.AmuletHolder == AmuletHolder.Person && fate.AmuletPerson >= 0;
        HumanoidVoxelRigNode? personRig = null;
        bool hasPersonRig = onPerson
            && _voxelPresentation != null
            && _voxelPresentation.TryGetPawnRig(FirstBuilderEntityId + (ulong)fate.AmuletPerson, out personRig)
            && personRig != null
            && IsInstanceValid(personRig);
        if (hasPersonRig)
        {
            if (_fatePersonAmulet == null || !IsInstanceValid(_fatePersonAmulet))
            {
                _fatePersonAmulet = new MeshInstance3D { Name = "PersonAmulet", Mesh = MicroVoxelItemCatalog.GetMesh("ember_heart_amulet"), Scale = Vector3.One * AmuletShowScale, Position = new Vector3(0.0f, 1.12f, 0.17f) };
                _fatePersonAmulet.AddChild(new OmniLight3D { LightColor = new Color(1.0f, 0.45f, 0.15f), LightEnergy = 1.2f, OmniRange = AmuletGlowRange, Position = new Vector3(0.0f, 0.04f, 0.05f) });
            }
            if (_fatePersonAmulet.GetParent() != personRig)
            {
                _fatePersonAmulet.GetParent()?.RemoveChild(_fatePersonAmulet);
                personRig!.AddChild(_fatePersonAmulet);
                _fatePersonAmulet.Position = new Vector3(0.0f, 1.12f, 0.17f);
                _fatePersonAmulet.Rotation = Vector3.Zero;
            }
            _fatePersonAmulet.Visible = true;
        }
        else if (_fatePersonAmulet != null && IsInstanceValid(_fatePersonAmulet))
        {
            _fatePersonAmulet.Visible = false;
        }

        bool floating = fate.State == HeroFateState.Spirit;
        if (floating && _fateSpiritGlow == null)
        {
            _fateSpiritGlow = new Node3D { Name = "SpiritGlow" };
            _fateSpiritGlow.AddChild(new OmniLight3D { LightColor = new Color(0.6f, 0.8f, 1.0f), LightEnergy = 2.5f, OmniRange = SpiritGlowRange });
            _fateSpiritGlow.AddChild(new Label3D { Text = "✧ spirit of the Hero ✧", Billboard = BaseMaterial3D.BillboardModeEnum.Enabled, FontSize = 40, PixelSize = 0.006f, OutlineSize = 8, Modulate = new Color(0.75f, 0.88f, 1.0f), Position = new Vector3(0, SpiritLabelHeight, 0) });
            AddChild(_fateSpiritGlow);
        }
        if (_fateSpiritGlow != null)
        {
            _fateSpiritGlow.Visible = floating;
            if (floating) _fateSpiritGlow.Position = _cameraController.HeroPosition + new Vector3(0, CameraController.PlayerEyeHeight, 0);
        }
    }

    /// <summary>The Hero body stays where it fell when the player leaves it: a rig that lies dead there.</summary>
    private void SpawnFateCorpse(SVector3 at)
    {
        RemoveFateCorpse();
        _fateCorpseRig = new HumanoidVoxelRigNode { Name = "HeroCorpse" };
        AddChild(_fateCorpseRig);
        _fateCorpseRig.IsLyingDead = true;
        var state = new PawnRenderState(0, at, new SVector3(0.0f, _cameraController!.HeroYaw + System.MathF.PI, 0.0f), new SVector3(0.92f, 0.92f, 0.92f),
            new System.Numerics.Vector4(0.15f, 0.68f, 0.88f, 1.0f), 0.0f, 0.0f, false, IsHumanoid: true);
        _fateCorpseRig.UpdateFromRenderState(in state);
        PawnHealthSet health = HeroHealthView();
        for (int i = 0; i < PawnBodyPartRegistry.TotalParts; i++)
        {
            var part = (PawnBodyPartIndex)i;
            if (AnatomicalCombatResolver.GetPartCondition(_heroCombatAnatomy, in health, part) != HumanoidPartCondition.Severed) continue;
            byte rigPartId = RigLimbIdFor(part);
            if (rigPartId != 0) _fateCorpseRig.TrySeverLimb(rigPartId, out _, out _, out _);
        }
        GD.Print($"[Fate] The Hero body lies at {at}: a corpse rig (lying {_fateCorpseRig.IsLyingDead}).");
    }

    private void RemoveFateCorpse()
    {
        if (_fateCorpseRig == null) return;
        _fateCorpseRig.QueueFree();
        _fateCorpseRig = null;
        if (_cameraController?.HeroRig is { } rig && IsInstanceValid(rig)) rig.Visible = _cameraController.Mode == CameraMode.CommanderOrbit;
    }

    /// <summary>Keys of the fate: [H] healing touch, [G] enter or leave a host. A body that cannot act takes no other key or click.</summary>
    private bool TryHandleFateInput(InputEvent @event)
    {
        var fate = ReadFateView();
        if (@event is InputEventKey key && key.Pressed && !key.Echo)
        {
            if (key.Keycode == Key.H && fate.Path != HeroFatePath.None)
            {
                RequestHealingTouch(-1);
                return true;
            }
            if (key.Keycode == Key.G && fate.IsSpiritForm)
            {
                RequestSpiritHostToggle();
                return true;
            }
        }
        if (HeroCanUseTools(in fate)) return false;
        // Dying, recovering, dead, or a free spirit (cannot touch the world): no tool, item or block action.
        return @event is InputEventMouseButton || (@event is InputEventKey k && k.Pressed && k.Keycode is >= Key.Key0 and <= Key.Key9 or Key.R or Key.F or Key.Q);
    }

    /// <summary>Command Chat: /fate ...</summary>
    private bool TryHandleFateCommand(string verb, string[] parts)
    {
        if (verb is not ("/fate" or "fate")) return false;
        string sub = parts.Length > 1 ? parts[1].ToLowerInvariant() : "status";
        string? arg = parts.Length > 2 ? parts[2] : null;
        switch (sub)
        {
            case "amulet": RequestFateChoice(HeroFateChoice.Amulet); break;
            case "spirit": RequestFateChoice(HeroFateChoice.Spirit); break;
            case "rest":
            case "letgo": RequestFateChoice(HeroFateChoice.LetGo); break;
            case "enter": RequestSpiritHostToggle(arg); break;
            case "leave": RequestSpiritHostToggle(); break;
            case "heal":
                int target = -1;
                if (arg != null && _companionRoster != null) target = _companionRoster.FindNameIn(arg);
                RequestHealingTouch(arg != null && target < 0 ? int.MinValue : target);
                if (arg != null && target < 0) _commandChat?.AddLogMessage($"[color=#ffcc80]✚ No companion is called '{ChatMarkup.EscapeBbcode(arg)}'.[/color]");
                break;
            case "drop": _pendingAmuletDrop = true; break;
            case "take": _pendingAmuletTake = true; break;
            case "wound": _pendingFateWound = true; break;
            case "backup": RequestBackupRestore(); break;
            case "host": _commandChat?.AddLogMessage($"[color=#b3e5fc]{ChatMarkup.EscapeBbcode(BuildHostStatusText(arg))}[/color]"); break;
            default:
                var f = ReadFateView();
                string holder = f.AmuletHolder switch
                {
                    AmuletHolder.Hero => "you wear it",
                    AmuletHolder.Ground => $"on the ground at ({f.AmuletPosition.X:F0}, {f.AmuletPosition.Y:F0}, {f.AmuletPosition.Z:F0})",
                    AmuletHolder.Person => $"{_companionRoster?.GetName(f.AmuletPerson)} wears it",
                    _ => "not made yet"
                };
                _commandChat?.AddLogMessage($"[color=#ffcc80]🔥 Fate:[/color] {f.State}, path {f.Path}, mends {f.MendCount}, true deaths {f.TrueDeaths}, last killer {ChatMarkup.EscapeBbcode(f.Killer)} | amulet: {holder} | healing touch {(f.Path != HeroFatePath.None ? f.HealCooldownTicks > 0 ? $"in {f.HealCooldownTicks / 60f:F0} s" : "ready" : "not given")}, {FateVoiceName} power {f.HeroFaithPower:F1} | {DescribeBackupOffer()}");
                _commandChat?.AddLogMessage("[color=#b0bec5]/fate amulet | spirit | rest | enter [name] | leave | host [name] | heal [name] | drop | take | backup | wound (debug)[/color]");
                break;
        }
        return true;
    }
}
