using System;
using System.Collections.Generic;
using Godot;
using Chimera.Core.Macro.Anatomy;
using Chimera.Core.Macro.Beasts;
using Chimera.Core.MathEngine;
using Chimera.Core.Micro.Anatomy;
using Chimera.Core.Micro.Fantasy;
using Chimera.Core.Micro.Psychology;
using Chimera.Core.Micro.Social;
using Chimera.Core.Micro.SocialWeb;
using Chimera.Core.Micro.Thoughts;
using Chimera.Core.Presentation;
using Chimera.Presentation.Godot.Camera;
using Chimera.Presentation.Godot.Voxel;

namespace Chimera.Presentation.Godot.World;

/// <summary>
/// Anatomical combat damage on the Hero. A physical attack of a Forgotten Beast (bite, claw, gore, tail) is a
/// real strike: <see cref="AnatomicalCombatResolver"/> selects a body part, <see cref="DfAnatomicalDamageEvaluator"/>
/// cuts or crushes the tissue layers, and the wound goes into the Hero <see cref="PawnHealthSet"/> (part health,
/// amputation, blood loss). Simulation worker only.
/// </summary>
public partial class MainWorld
{
    private static readonly string[] WoundDepthNames = { "deflected", "skin cut", "cut into fat", "cut into muscle", "cut to the bone" };
    private const float WoundBannerSeconds = 5.0f; // UI display time
    private const ulong HeroCombatEntityId = 1; // the Hero entity id (the same id as in the social memory pool)

    private AnatomicalCombatSettings _combatSettings = AnatomicalCombatSettings.FromBank(new ContinuousParameterBank());
    private readonly HumanoidCombatAnatomy _heroCombatAnatomy = new();
    private HumanoidCombatAnatomy _colonistCombatAnatomy = new();

    private void SetupAnatomicalCombat()
    {
        _combatSettings = AnatomicalCombatSettings.FromBank(_commandLineSliderBank);
        _colonistCombatAnatomy = new HumanoidCombatAnatomy(in _combatSettings);
    }

    // Simulation worker -> main thread: limbs that the Hero rig or colonist/companion rigs must lose.
    private readonly System.Collections.Concurrent.ConcurrentQueue<(byte RigPartId, Vector3 LinearVelocity, Vector3 AngularVelocity)> _pendingHeroLimbLoss = new();
    private readonly System.Collections.Concurrent.ConcurrentQueue<SeveredLimbRenderEvent> _pendingColonistLimbLoss = new();
    private readonly System.Collections.Concurrent.ConcurrentQueue<(ulong ColonistEntityId, BrawlStrikeType StrikeType, ulong Seed)> _pendingDialogueBrawlStrikes = new();
    private readonly List<SeveredLimbRenderEvent> _workerSeveredLimbsScratch = new();

    /// <summary>The rig limb that goes with a body part (HumanoidVoxelRigNode: 1 head, 2/3 arms, 4/5 legs, 6/7 ears). 0 = not mapped.</summary>
    private static byte RigLimbIdFor(PawnBodyPartIndex part) => AnatomicalCombatResolver.RigLimbIdFor(part);

    private const int MaxCommandedStrikes = 64; // UI bound for one /beast strike command
    private const long NoCommandedSeed = -1;
    private int _pendingCommandedBeastStrikes; // Command Chat (main thread) -> simulation worker
    private long _commandedStrikeSeed = NoCommandedSeed; // optional seed of /beast strike, for a repeatable strike
    private volatile bool _commandedStrikePinned;           // /beast strike ... pinned: the Hero is held against a wall (test)
    private const int AnyCommandedStrikePart = -1;
    // Proof (main thread) -> simulation worker: the next commanded strike happens only if its seed still hits this body part.
    // The main thread picks a seed from a health copy that can be one tick old; the worker owns the true health.
    private int _commandedStrikeRequiredPart = AnyCommandedStrikePart;

    /// <summary>The seed of a strike in normal play: one value for each beast and tick.</summary>
    private static ulong BeastStrikeSeed(in DfBeastInstance beast, ulong microTick) => ((ulong)beast.EntityId << 32) ^ microTick;
    private int _heroRigLimbsLost;             // main thread

    /// <summary>
    /// /beast strike [count] [seed]: the first Forgotten Beast strikes the Hero with its natural weapon (test
    /// command). With a seed, the same strike hits the same body part each time.
    /// </summary>
    private void HandleBeastStrikeCommand(string[] parts)
    {
        if (_activeBeastCount == 0)
        {
            _commandChat?.AddLogMessage("[color=#ff8a65]👹 /beast strike:[/color] No Forgotten Beast is awake. Use /beast spawn <seed>.");
            return;
        }
        int count = parts.Length >= 3 && int.TryParse(parts[2], out int n) ? System.Math.Clamp(n, 1, MaxCommandedStrikes) : 1;
        if (parts.Length >= 4 && long.TryParse(parts[3], out long seed) && seed >= 0)
        {
            System.Threading.Interlocked.Exchange(ref _commandedStrikeSeed, seed);
        }
        _commandedStrikePinned = parts.Length >= 5 && parts[4].Equals("pinned", System.StringComparison.OrdinalIgnoreCase);
        System.Threading.Interlocked.Add(ref _pendingCommandedBeastStrikes, count);
        _commandChat?.AddLogMessage($"[color=#ff8a65]👹 /beast strike {count}:[/color] Forgotten Beast #{_forgottenBeasts[0].EntityId} strikes the Hero. Each strike hits one body part.");
    }

    /// <summary>Simulation worker: does the strikes that /beast strike asked for, on the body that the player has (the Hero or a host).</summary>
    private void ServiceCommandedBeastStrikes(in DfBeastInstance beast, in System.Numerics.Vector3 heroPosition, ulong microTick)
    {
        int count = System.Threading.Interlocked.Exchange(ref _pendingCommandedBeastStrikes, 0);
        if (count == 0) return;
        bool pinned = _commandedStrikePinned;
        _commandedStrikePinned = false;
        long fixedSeed = System.Threading.Interlocked.Exchange(ref _commandedStrikeSeed, NoCommandedSeed);
        int requiredPart = System.Threading.Interlocked.Exchange(ref _commandedStrikeRequiredPart, AnyCommandedStrikePart);
        var contact = new BeastAttackOutcome { Triggered = 1, AttackVector = DfBeastAttackVector.None };
        PlayerBodyKind body = PlayerBodyOnWorker();
        ref PawnHealthSet target = ref PlayerBodyHealthOnWorker(body);
        for (int i = 0; i < count && body != PlayerBodyKind.None && !target.IsDead; i++)
        {
            ulong seed = fixedSeed >= 0 ? (ulong)fixedSeed + (ulong)i : BeastStrikeSeed(in beast, microTick + (ulong)i);
            if (requiredPart != AnyCommandedStrikePart && (int)AnatomicalCombatResolver.SelectStrikeZone(seed, in target) != requiredPart)
            {
                GD.Print($"[MainWorld] Commanded strike not done: seed {seed} no longer hits {(PawnBodyPartIndex)requiredPart}.");
                continue;
            }
            TryResolveBeastStrikeOnHero(in beast, in contact, in heroPosition, seed, pinned);
            _commandChat?.AddLogMessage($"[color=#ffab91]{_lastMiningFeedback}[/color]");
        }
    }

    /// <summary>Main thread: removes the severed limbs from the Hero rig. Each limb becomes a free voxel body.</summary>
    private void ApplyPendingHeroLimbLoss()
    {
        while (_pendingHeroLimbLoss.TryDequeue(out var loss))
        {
            if (_cameraController?.HeroRig is { } rig && IsInstanceValid(rig))
            {
                if (_voxelPresentation.SeverLimbOnRig(rig, HeroCombatEntityId, loss.RigPartId, loss.LinearVelocity, loss.AngularVelocity))
                {
                    _heroRigLimbsLost++;
                }
            }
        }
    }

    /// <summary>Main thread: applies severed-limb dismemberment events to colonist/companion HumanoidVoxelRigNodes.</summary>
    private void ApplyPendingColonistLimbLoss()
    {
        if (_voxelPresentation == null) return;
        while (_pendingColonistLimbLoss.TryDequeue(out var evt))
        {
            ApplySeveredLimbToColonistRig(in evt);
        }
    }

    private void ApplySeveredLimbToColonistRig(in SeveredLimbRenderEvent evt)
    {
        if (_voxelPresentation != null && _voxelPresentation.TryGetPawnRig(evt.VictimEntityId, out var rigNode) && rigNode is HumanoidVoxelRigNode rig && IsInstanceValid(rig))
        {
            _voxelPresentation.SeverLimbOnRig(
                rig,
                evt.VictimEntityId,
                evt.PartId,
                new Vector3(evt.LinearVelocity.X, evt.LinearVelocity.Y, evt.LinearVelocity.Z),
                new Vector3(evt.AngularVelocity.X, evt.AngularVelocity.Y, evt.AngularVelocity.Z));
        }
    }

    /// <summary>Simulation worker: emits a <see cref="SeveredLimbRenderEvent"/> for a colonist/companion appendage amputation.</summary>
    private void EmitColonistSeveredLimb(
        ulong victimEntityId,
        in AnatomicalStrikeReport report,
        in System.Numerics.Vector3 victimPosition,
        in System.Numerics.Vector3 strikerPosition,
        float strikeSpeedMs,
        in System.Numerics.Vector4 limbColor)
    {
        if (AnatomicalCombatResolver.TryCreateSeveredLimbEvent(victimEntityId, in report, victimPosition, strikerPosition, strikeSpeedMs, limbColor, out var evt))
        {
            _workerSeveredLimbsScratch.Add(evt);
            _pendingColonistLimbLoss.Enqueue(evt);
        }
    }

    /// <summary>
    /// Simulation worker: routes a social brawl strike (and optional Hero counter-strike) through
    /// <see cref="AnatomicalCombatResolver"/> rather than fixed damage, emitting <see cref="SeveredLimbRenderEvent"/>
    /// on appendage amputation.
    /// </summary>
    private void ResolveSocialBrawlExchangeOnWorker(ulong colonistEntityId, BrawlStrikeType strikeType, ulong strikeSeed, bool heroCounterStrikes)
    {
        float colonistMass = _creatureAgents.Length > 4 ? _creatureAgents[4].BaseMassKg : 70.0f;
        var colPos = _creatureAgents.Length > 4 ? _creatureAgents[4].Position : _heroKinematicBody.Position;
        var heroPos = _heroKinematicBody.Position;

        var brawl = new BrawlStrikeAttempt(
            attackerId: colonistEntityId,
            defenderId: HeroCombatEntityId,
            targetPartId: 0,
            strikeType: strikeType,
            attackerMassKg: colonistMass,
            attackerPhysicalProwess: 1.0f,
            hasBrawlerTrait: _colonistProfile.HasTrait(PawnTraitFlags.Brawler),
            hasBloodlustTrait: _colonistProfile.HasTrait(PawnTraitFlags.Bloodlust));

        var striker = AnatomicalCombatResolver.CreateBrawlStriker(in brawl);
        NoteHeroStriker($"Colonist #{colonistEntityId} (brawl)", colonistEntityId);
        PlayerBodyKind body = StrikePlayerBody(in striker, strikeSeed, pinned: false, out AnatomicalStrikeReport heroReport);
        if (body != PlayerBodyKind.None)
        {
            string depth = WoundDepthNames[System.Math.Clamp(heroReport.DeepestLayer + 1, 0, WoundDepthNames.Length - 1)];
            string bone = heroReport.Severed ? ", SEVERED" : (heroReport.BoneFractured ? ", bone broken" : string.Empty);
            _lastMiningFeedback = $"[BRAWL] Colonist #{colonistEntityId} {strikeType} -> {heroReport.Part}: {depth}{bone} | {PlayerBodyName(body)} Health: {PlayerBodyHealthOnWorker(body).GetOverallHealthFraction():P0}";

            if (heroReport.Severed)
            {
                if (body == PlayerBodyKind.Hero)
                {
                    byte rigLimb = RigLimbIdFor(heroReport.Part);
                    if (rigLimb != 0)
                    {
                        var away = heroPos - colPos;
                        away = away.LengthSquared() > float.Epsilon ? System.Numerics.Vector3.Normalize(away) : System.Numerics.Vector3.UnitZ;
                        float limbLengthM = System.MathF.Max(0.1f, PawnBodyPartRegistry.GetPart(heroReport.Part).LocalBoxSize.Y);
                        var spinAxis = System.Numerics.Vector3.Cross(System.Numerics.Vector3.UnitY, away);
                        _pendingHeroLimbLoss.Enqueue((rigLimb, new Vector3(away.X, away.Y, away.Z) * striker.VelocityMs, new Vector3(spinAxis.X, spinAxis.Y, spinAxis.Z) * (striker.VelocityMs / limbLengthM)));
                        if (AnatomicalCombatResolver.TryCreateSeveredLimbEvent(HeroCombatEntityId, in heroReport, heroPos, colPos, striker.VelocityMs, new System.Numerics.Vector4(0.85f, 0.72f, 0.62f, 1.0f), out var heroEvt))
                        {
                            _workerSeveredLimbsScratch.Add(heroEvt);
                        }
                    }
                }
                else if (body == PlayerBodyKind.Host)
                {
                    ulong hostEntityId = FirstBuilderEntityId + (ulong)_fate.HostIndex;
                    EmitColonistSeveredLimb(hostEntityId, in heroReport, in heroPos, in colPos, striker.VelocityMs, new System.Numerics.Vector4(BuilderTunicColorRgb, 1.0f));
                }
            }
        }

        if (heroCounterStrikes && body != PlayerBodyKind.None && !_heroHealth.IsDead && _creatureAgents.Length > 4 && _creatureAgents[4].IsAlive)
        {
            var counterAttempt = new BrawlStrikeAttempt(
                attackerId: HeroCombatEntityId,
                defenderId: colonistEntityId,
                targetPartId: 0,
                strikeType: BrawlStrikeType.HeavyHook,
                attackerMassKg: _combatSettings.HumanoidBodyMassKg,
                attackerPhysicalProwess: 1.05f,
                hasBrawlerTrait: _heroProfile.HasTrait(PawnTraitFlags.Brawler),
                hasBloodlustTrait: _heroProfile.HasTrait(PawnTraitFlags.Bloodlust));
            var colReport = SocialInteractionSimulator.ResolveSocialBrawlStrike(
                in counterAttempt,
                strikeSeed ^ 0x9E3779B97F4A7C15UL,
                in _combatSettings,
                _colonistCombatAnatomy,
                ref _colonistHealth);
            if (colReport.Severed)
            {
                var colColor = new System.Numerics.Vector4(_creatureAgents[4].BaseColorRgb, 1.0f);
                EmitColonistSeveredLimb(colonistEntityId, in colReport, in colPos, in heroPos, AnatomicalCombatResolver.CreateBrawlStriker(in counterAttempt).VelocityMs, in colColor);
            }
        }
    }

    private int _heroTicksDead;                // simulation worker
    private volatile bool _heroRespawnPending; // simulation worker -> main thread

    // Simulation worker -> main thread: a copy of the Hero health set after each tick. The worker owns _heroHealth
    // (strikes, bleeding, death, respawn); the main thread reads only this copy, under the lock (the struct has a
    // fixed buffer, so a copy is not atomic). The same lock-and-copy pattern as _heroInputLock for the Hero body.
    private readonly object _heroHealthViewLock = new();
    private PawnHealthSet _heroHealthView = PawnHealthSet.CreateFresh();

    /// <summary>Main thread: the Hero health set as the simulation worker published it at the end of its last tick.</summary>
    private PawnHealthSet HeroHealthView()
    {
        lock (_heroHealthViewLock) return _heroHealthView;
    }

    /// <summary>Simulation worker: publishes the Hero health set for the main thread.</summary>
    private void PublishHeroHealthView()
    {
        lock (_heroHealthViewLock) _heroHealthView = _heroHealth;
    }

    /// <summary>
    /// Simulation worker, each tick: a dead Hero waits for the respawn delay (slider CombatHeroRespawnDelay).
    /// Then the Hero has full health and no wounds, and the main thread moves the Hero to the shelter.
    /// </summary>
    private void StepHeroRespawn()
    {
        // The fate of the Hero (MainWorld.Afterlife.cs) holds a dead body until a true death: no respawn before that.
        if (_heroHealth.IsDead && _fate.State != HeroFateState.TrueDeath)
        {
            PublishHeroHealthView();
            return;
        }
        if (_heroHealth.IsDead && _heroTicksDead == 0)
        {
            string notice = $"☠ You are dead. You respawn at the shelter in {_combatSettings.RespawnDelaySeconds:F0} s.";
            TriggerAlertBanner(notice, _combatSettings.RespawnDelaySeconds, new Color(0.95f, 0.25f, 0.2f));
            _commandChat?.AddLogMessage($"[color=#ff5252]{notice}[/color]");
        }
        bool respawned = AnatomicalCombatResolver.StepRespawn(in _combatSettings, _heroCombatAnatomy, ref _heroHealth, ref _heroTicksDead);
        if (respawned)
        {
            _activeHeroSyndromeCount = 0;
            _fate.BeginNewLife();
            NoteHeroStriker("unknown", 0);
        }
        PublishHeroHealthView(); // before the respawn flag: the main thread then sees the healed Hero
        if (respawned) _heroRespawnPending = true;
    }

    /// <summary>Main thread: puts the limbs back on the Hero rig and moves the Hero to the shelter. The Hero keeps all items.</summary>
    private void ApplyPendingHeroRespawn()
    {
        if (!_heroRespawnPending) return;
        _heroRespawnPending = false;

        _pendingHeroLimbLoss.Clear();
        if (_cameraController?.HeroRig is { } rig && IsInstanceValid(rig)) rig.RestoreSeveredLimbs();
        _heroRigLimbsLost = 0;
        TeleportHero(ShelterFloorCentre());

        const string notice = "You are back at the shelter. Your wounds are healed.";
        TriggerAlertBanner(notice, WoundBannerSeconds, new Color(0.55f, 0.9f, 0.55f));
        _commandChat?.AddLogMessage($"[color=#a5d6a7]{notice}[/color]");
    }

    private volatile bool _pendingHeroBandage;  // Command Chat (main thread) -> simulation worker
    private volatile bool _pendingHeroFullHeal; // Command Chat (main thread) -> simulation worker

    /// <summary>
    /// Simulation worker, each tick: a bandage or a full heal from the Command Chat, then the open wounds of the Hero
    /// bleed and clot, and the closed wounds heal. Death by blood loss is decided here, on the 60 Hz tick.
    /// </summary>
    private void StepHeroBleeding()
    {
        if (_pendingHeroBandage)
        {
            _pendingHeroBandage = false;
            ServiceHeroBandageOnWorker();
        }
        if (_pendingHeroFullHeal)
        {
            _pendingHeroFullHeal = false;
            AnatomicalCombatResolver.HealFully(_heroCombatAnatomy, ref _heroHealth);
            _heroTicksDead = 0;
            _activeHeroSyndromeCount = 0;
            _commandChat?.AddLogMessage("[color=#a5d6a7]✚ /heal: all wounds are healed (debug).[/color]");
        }

        AnatomicalCombatResolver.StepBleeding(_heroCombatAnatomy, in _combatSettings, ref _heroHealth);
        _heroHealth.CalculateCapacities(out _, out _, out _, out _, out _, out _, out _, out _); // blood loss can kill: IsDead
        AnatomicalCombatResolver.StepHealing(_heroCombatAnatomy, in _combatSettings, ref _heroHealth);
    }

    /// <summary>
    /// Simulation worker: /bandage. The worker also puts mined drops into the backpack, so it takes the cloth
    /// roll here. No cloth is used when no outside wound bleeds (a bandage cannot close an organ wound).
    /// </summary>
    private void ServiceHeroBandageOnWorker()
    {
        string notice;
        if (_heroHealth.IsDead)
        {
            notice = "🩹 /bandage: You are dead.";
        }
        else if (AnatomicalCombatResolver.BandageableBleedMlPerTick(_heroCombatAnatomy) <= 0.0f)
        {
            notice = _heroCombatAnatomy.ActiveBleedMlPerTick > 0.0f
                ? "🩹 /bandage: Only an organ bleeds, inside the body. A cloth roll cannot reach it. The cloth stays in your backpack."
                : "🩹 /bandage: No wound bleeds. The cloth stays in your backpack.";
        }
        else if (_heroBackpack == null || !AnatomicalCombatResolver.TryTakeBandageItem(_heroBackpack))
        {
            notice = "🩹 /bandage: You have no woven cloth roll in your backpack. You cannot bandage your wounds.";
        }
        else
        {
            float stoppedMlPerTick = AnatomicalCombatResolver.ApplyBandage(_heroCombatAnatomy);
            notice = $"🩹 Bandage: one woven cloth roll used ({AnatomicalCombatResolver.CountBandageItems(_heroBackpack)} left). The bleeding stops ({stoppedMlPerTick * 60f:F0} ml/s -> {_heroCombatAnatomy.ActiveBleedMlPerTick * 60f:F0} ml/s). Closed wounds heal with time.";
        }
        _commandChat?.AddLogMessage($"[color=#a5d6a7]{notice}[/color]");
        GD.Print($"[MainWorld] {notice}");
    }

    /// <summary>Command Chat: /wounds (wound list), /bandage (stop the bleeding), /heal (debug: full heal), plus Phase E1 combat/traversal hooks.</summary>
    private bool TryHandleCombatCommand(string verb, string[] parts)
    {
        if (TryHandlePhaseEHeroCombatCommand(verb, parts))
        {
            return true;
        }

        switch (verb)
        {
            case "/wounds":
            case "wounds":
                _commandChat?.AddLogMessage(BuildHeroWoundReport());
                return true;
            case "/bandage":
            case "bandage":
                _pendingHeroBandage = true; // the simulation worker checks the wounds and takes the cloth roll
                return true;
            case "/heal":
            case "heal":
                _pendingHeroFullHeal = true;
                _pendingHeroLimbLoss.Clear();
                if (_cameraController?.HeroRig is { } rig && IsInstanceValid(rig)) rig.RestoreSeveredLimbs();
                _heroRigLimbsLost = 0;
                return true;
            default:
                return false;
        }
    }

    // Body regions for the HUD: the first part of each region is the part that names it.
    private static readonly (string Name, PawnBodyPartIndex[] Parts)[] HeroBodyRegions =
    {
        ("Head", new[] { PawnBodyPartIndex.Head, PawnBodyPartIndex.Skull, PawnBodyPartIndex.Brain, PawnBodyPartIndex.LeftEye, PawnBodyPartIndex.RightEye, PawnBodyPartIndex.LeftEar, PawnBodyPartIndex.RightEar, PawnBodyPartIndex.Nose, PawnBodyPartIndex.Jaw }),
        ("Neck", new[] { PawnBodyPartIndex.Neck }),
        ("Torso", new[] { PawnBodyPartIndex.Torso, PawnBodyPartIndex.Spine, PawnBodyPartIndex.Ribcage, PawnBodyPartIndex.Heart, PawnBodyPartIndex.LeftLung, PawnBodyPartIndex.RightLung, PawnBodyPartIndex.Liver, PawnBodyPartIndex.Stomach, PawnBodyPartIndex.LeftKidney, PawnBodyPartIndex.RightKidney, PawnBodyPartIndex.Pelvis }),
        ("Left arm", new[] { PawnBodyPartIndex.LeftClavicle, PawnBodyPartIndex.LeftArm, PawnBodyPartIndex.LeftHand }),
        ("Right arm", new[] { PawnBodyPartIndex.RightClavicle, PawnBodyPartIndex.RightArm, PawnBodyPartIndex.RightHand }),
        ("Left leg", new[] { PawnBodyPartIndex.LeftLeg, PawnBodyPartIndex.LeftFoot }),
        ("Right leg", new[] { PawnBodyPartIndex.RightLeg, PawnBodyPartIndex.RightFoot }),
    };

    private static string PartConditionText(HumanoidPartCondition condition) => condition switch
    {
        HumanoidPartCondition.Severed => "SEVERED",
        HumanoidPartCondition.Destroyed => "DESTROYED",
        HumanoidPartCondition.Bleeding => "Bleeding",
        HumanoidPartCondition.Healing => "Healing",
        _ => "Intact"
    };

    /// <summary>The blood that the Hero loses now, ml/s: the open wounds, but not more than the heart flow.</summary>
    private float HeroBloodLossRateMlPerSecond() =>
        System.MathF.Min(_heroCombatAnatomy.ActiveBleedMlPerTick * 60f, AnatomicalCombatResolver.HeartOutputMlPerSecond(_heroCombatAnatomy, in _combatSettings));

    /// <summary>Main thread: the state of each body region of the Hero for the HUD (from the Hero health set).</summary>
    private string BuildHeroBodyStatusText()
    {
        PawnHealthSet health = HeroHealthView();
        var text = new System.Text.StringBuilder();
        foreach (var (name, regionParts) in HeroBodyRegions)
        {
            var worst = HumanoidPartCondition.Intact;
            float lowest = 1.0f;
            float bleedMlPerTick = 0.0f;
            var wounded = new System.Text.StringBuilder();
            foreach (PawnBodyPartIndex part in regionParts)
            {
                var condition = AnatomicalCombatResolver.GetPartCondition(_heroCombatAnatomy, in health, part);
                if (condition == HumanoidPartCondition.Intact) continue;
                if (condition > worst) worst = condition;
                lowest = System.MathF.Min(lowest, health.GetPartEfficiency(part));
                bleedMlPerTick += _heroCombatAnatomy.GetPart(part).CurrentBleedRateMlPerTick;
                wounded.Append(wounded.Length > 0 ? ", " : string.Empty).Append(part);
            }
            text.Append($"• {name}: {PartConditionText(worst)}");
            if (worst is HumanoidPartCondition.Bleeding or HumanoidPartCondition.Healing) text.Append($" {lowest * 100f:F0}%");
            if (bleedMlPerTick > 0.0f) text.Append($" ({bleedMlPerTick * 60f:F0} ml/s)");
            if (wounded.Length > 0) text.Append($" [{wounded}]");
            text.Append('\n');
        }
        text.Append($"Bleeding: {HeroBloodLossRateMlPerSecond():F0} ml/s");
        return text.ToString();
    }

    /// <summary>Main thread: the /wounds list. Each wounded part, its state, its bleed rate, and the blood volume.</summary>
    private string BuildHeroWoundReport()
    {
        PawnHealthSet health = HeroHealthView();
        float volumeMl = _combatSettings.HumanoidBloodVolumeMl;
        var text = new System.Text.StringBuilder();
        text.Append($"[color=#ff8a65]🩸 Wounds:[/color] blood {(1.0f - health.BloodLoss) * volumeMl:F0} of {volumeMl:F0} ml ({1.0f - health.BloodLoss:P0}), bleeding {HeroBloodLossRateMlPerSecond():F0} ml/s, pain {health.Pain:P0}{(health.IsDead ? ", DEAD" : string.Empty)}");
        int listed = 0;
        for (int i = 0; i < PawnBodyPartRegistry.TotalParts; i++)
        {
            var part = (PawnBodyPartIndex)i;
            var condition = AnatomicalCombatResolver.GetPartCondition(_heroCombatAnatomy, in health, part);
            if (condition == HumanoidPartCondition.Intact) continue;
            sbyte parent = PawnBodyPartRegistry.GetPart(part).ParentIndex;
            if (parent >= 0 && health.GetPartEfficiency((PawnBodyPartIndex)parent) <= 0.0f) continue; // lost with its parent part

            float bleedMlPerSecond = _heroCombatAnatomy.GetPart(part).CurrentBleedRateMlPerTick * 60f;
            text.Append($"\n  • {part}{(AnatomicalCombatResolver.IsOrgan(part) ? " (organ)" : string.Empty)}: {PartConditionText(condition)}, health {health.GetPartEfficiency(part):P0}");
            if (bleedMlPerSecond > 0.0f) text.Append($", bleeds {bleedMlPerSecond:F0} ml/s");
            listed++;
        }
        if (listed == 0) text.Append("\n  No wounds.");
        else if (AnatomicalCombatResolver.BandageableBleedMlPerTick(_heroCombatAnatomy) > 0.0f && !health.IsDead) text.Append("\n  Use /bandage to stop the bleeding.");
        return text.ToString();
    }

    /// <summary>Main thread, each frame: a dead Hero rig lies on the ground, and the first-person view lies with it, until the respawn.</summary>
    private void ApplyHeroDeathPose()
    {
        if (_cameraController == null) return;
        var fate = ReadFateView();
        // A dying, recovering or truly dead body lies down. A spirit and a host do not (the corpse rig is the body then).
        bool dead = fate.BodyLiesDown || (fate.State == HeroFateState.Alive && HeroHealthView().IsDead);
        _cameraController.IsHeroDeadView = dead;
        if (_cameraController.HeroRig is { } rig && IsInstanceValid(rig)) rig.IsLyingDead = dead;
    }

    private const int GroundSearchDepthVoxels = 64; // search bound for the ground below a falling body part

    /// <summary>Simulation worker: true when a solid voxel behind the Hero stops the body (Core rule, slider CombatPinnedWallGap).</summary>
    private bool IsHeroPinnedAgainstVoxels(in System.Numerics.Vector3 heroPosition, in System.Numerics.Vector3 beastPosition) =>
        _voxelWorld != null && AnatomicalCombatResolver.IsPinnedAgainstVoxels(_voxelWorld, heroPosition, beastPosition, in _combatSettings);

    /// <summary>Main thread: the top of the first solid voxel below a point (world Y), for a severed part that falls.</summary>
    private float GroundHeightBelow(Vector3 point)
    {
        if (_voxelWorld == null) return point.Y - GroundSearchDepthVoxels;
        int x = Mathf.FloorToInt(point.X), z = Mathf.FloorToInt(point.Z), top = Mathf.FloorToInt(point.Y);
        for (int y = top; y > top - GroundSearchDepthVoxels; y--)
        {
            if (!_voxelWorld.GetVoxel(x, y, z).IsAir) return y + 1.0f;
        }
        return point.Y - GroundSearchDepthVoxels;
    }

    /// <summary>
    /// Simulation worker: a strike of a necromantic thrall on the Hero. It is a physical strike on one body part,
    /// as a beast strike. A thrall is small, so a strike that severs a body part of the Hero is rare.
    /// </summary>
    private void ResolveThrallStrikeOnHero(in Chimera.Core.Macro.History.DfReanimatedThrall thrall, ulong strikeSeed)
    {
        if (!thrall.IsActive || thrall.IsDestroyed) return;
        var striker = AnatomicalCombatResolver.CreateThrallStriker(in thrall, in _combatSettings);
        NoteHeroStriker($"thrall #{thrall.ThrallId} ({thrall.Kind})", thrall.ThrallId);
        PlayerBodyKind body = StrikePlayerBody(in striker, strikeSeed, false, out AnatomicalStrikeReport report);
        if (body == PlayerBodyKind.None) return; // a free spirit has no body to strike
        string depth = WoundDepthNames[System.Math.Clamp(report.DeepestLayer + 1, 0, WoundDepthNames.Length - 1)];
        string bone = report.Severed ? ", SEVERED" : (report.BoneFractured ? ", bone broken" : string.Empty);
        _lastMiningFeedback = $"NECROMANTIC THRALL #{thrall.ThrallId} ({thrall.Kind}) -> {report.Part}: {depth}{bone}{(report.OrganHit != PawnBodyPartIndex.Count ? $", {report.OrganHit} hit" : string.Empty)} | bleeds {report.BleedRateAddedMlPerTick * 60f:F0} ml/s | {PlayerBodyName(body)} Health: {PlayerBodyHealthOnWorker(body).GetOverallHealthFraction():P0}";

        if (report.Severed)
        {
            if (body == PlayerBodyKind.Hero)
            {
                byte rigLimb = RigLimbIdFor(report.Part);
                if (rigLimb != 0)
                {
                    _pendingHeroLimbLoss.Enqueue((rigLimb, Vector3.Zero, Vector3.Zero));
                    if (AnatomicalCombatResolver.TryCreateSeveredLimbEvent(HeroCombatEntityId, in report, _heroKinematicBody.Position, thrall.Position, striker.VelocityMs, new System.Numerics.Vector4(0.85f, 0.72f, 0.62f, 1.0f), out var heroEvt))
                    {
                        _workerSeveredLimbsScratch.Add(heroEvt);
                    }
                }
            }
            else if (body == PlayerBodyKind.Host)
            {
                ulong hostEntityId = FirstBuilderEntityId + (ulong)_fate.HostIndex;
                EmitColonistSeveredLimb(hostEntityId, in report, _heroKinematicBody.Position, thrall.Position, striker.VelocityMs, new System.Numerics.Vector4(BuilderTunicColorRgb, 1.0f));
            }
        }
        if (report.Severed || report.PartDestroyed)
        {
            TriggerAlertBanner($"☠ {report.Part} {(report.Severed ? "SEVERED" : "DESTROYED")} by Thrall #{thrall.ThrallId}!", WoundBannerSeconds, new Color(0.95f, 0.25f, 0.2f));
        }
    }

    /// <summary>Returns true when the attack was a physical strike and this method applied it.</summary>
    private bool TryResolveBeastStrikeOnHero(in DfBeastInstance beast, in BeastAttackOutcome attack, in System.Numerics.Vector3 heroPosition, ulong strikeSeed, bool forcePinned = false)
    {
        NoteHeroStriker($"Forgotten Beast #{beast.EntityId}", beast.EntityId);
        if (attack.AttackVector is DfBeastAttackVector.FireBreath or DfBeastAttackVector.FrostBreath or DfBeastAttackVector.ParalyzingBreath)
        {
            return false; // breath attacks are not a contact strike
        }

        var striker = AnatomicalCombatResolver.CreateNaturalWeaponStriker(in beast.Descriptor, in _combatSettings);
        bool pinned = forcePinned || IsHeroPinnedAgainstVoxels(in heroPosition, in beast.Position);
        PlayerBodyKind body = StrikePlayerBody(in striker, strikeSeed, pinned, out AnatomicalStrikeReport report);
        if (body == PlayerBodyKind.None) return true; // a free spirit has no body to strike

        string depth = WoundDepthNames[System.Math.Clamp(report.DeepestLayer + 1, 0, WoundDepthNames.Length - 1)];
        string bone = report.Severed ? ", SEVERED" : (report.BoneFractured ? ", bone broken" : string.Empty);
        string vector = attack.AttackVector == DfBeastAttackVector.None ? "strike" : attack.AttackVector.ToString();
        string who = PlayerBodyName(body);
        _lastMiningFeedback = $"FORGOTTEN BEAST #{beast.EntityId} {vector}{(pinned ? $" ({who} pinned)" : string.Empty)} -> {report.Part}: {depth}{bone} | bleeds {report.BleedRateAddedMlPerTick * 60f:F0} ml/s | {who} Health: {PlayerBodyHealthOnWorker(body).GetOverallHealthFraction():P0}";

        if (report.Severed)
        {
            if (body == PlayerBodyKind.Hero)
            {
                byte rigLimb = RigLimbIdFor(report.Part);
                if (rigLimb != 0)
                {
                    // The limb leaves in the direction of the strike. It turns about the horizontal axis across that direction.
                    var heroPos = new System.Numerics.Vector3(heroPosition.X, heroPosition.Y, heroPosition.Z);
                    var away = heroPos - beast.Position;
                    away = away.LengthSquared() > float.Epsilon ? System.Numerics.Vector3.Normalize(away) : System.Numerics.Vector3.UnitZ;
                    float limbLengthM = PawnBodyPartRegistry.GetPart(report.Part).LocalBoxSize.Y;
                    var spinAxis = System.Numerics.Vector3.Cross(System.Numerics.Vector3.UnitY, away);
                    float spinRate = striker.VelocityMs / limbLengthM;
                    _pendingHeroLimbLoss.Enqueue((
                        rigLimb,
                        new Vector3(away.X, away.Y, away.Z) * striker.VelocityMs,
                        new Vector3(spinAxis.X, spinAxis.Y, spinAxis.Z) * spinRate));
                    if (AnatomicalCombatResolver.TryCreateSeveredLimbEvent(HeroCombatEntityId, in report, heroPos, beast.Position, striker.VelocityMs, new System.Numerics.Vector4(0.85f, 0.72f, 0.62f, 1.0f), out var heroEvt))
                    {
                        _workerSeveredLimbsScratch.Add(heroEvt);
                    }
                }
            }
            else if (body == PlayerBodyKind.Host)
            {
                ulong hostEntityId = FirstBuilderEntityId + (ulong)_fate.HostIndex;
                EmitColonistSeveredLimb(hostEntityId, in report, in heroPosition, in beast.Position, striker.VelocityMs, new System.Numerics.Vector4(BuilderTunicColorRgb, 1.0f));
            }
        }

        if (report.Severed || report.PartDestroyed)
        {
            // These two calls go to the main thread by themselves.
            TriggerAlertBanner($"☠ {report.Part} {(report.Severed ? "SEVERED" : "DESTROYED")} by Forgotten Beast #{beast.EntityId}!", WoundBannerSeconds, new Color(0.95f, 0.25f, 0.2f));
            _commandChat?.AddLogMessage($"[color=#ff5252]☠ Forgotten Beast #{beast.EntityId} ({vector}): {(body == PlayerBodyKind.Host ? $"{who}'s" : "your")} {report.Part} is {(report.Severed ? "severed" : "destroyed")}.[/color]");
        }
        return true;
    }
}
