using Godot;
using Chimera.Core.Macro.Anatomy;
using Chimera.Core.Macro.Beasts;
using Chimera.Core.MathEngine;
using Chimera.Core.Micro.Anatomy;
using Chimera.Presentation.Godot.Camera;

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

    private readonly AnatomicalCombatSettings _combatSettings = AnatomicalCombatSettings.FromBank(new ContinuousParameterBank());
    private readonly HumanoidCombatAnatomy _heroCombatAnatomy = new();

    // Simulation worker -> main thread: limbs that the Hero rig must lose.
    private readonly System.Collections.Concurrent.ConcurrentQueue<(byte RigPartId, Vector3 LinearVelocity, Vector3 AngularVelocity)> _pendingHeroLimbLoss = new();

    /// <summary>The rig limb that goes with a body part (HumanoidVoxelRigNode: 1 head, 2/3 arms, 4/5 legs). 0 = the rig has no such limb.</summary>
    private static byte RigLimbIdFor(PawnBodyPartIndex part) => part switch
    {
        PawnBodyPartIndex.Neck or PawnBodyPartIndex.Head => 1,
        PawnBodyPartIndex.LeftClavicle or PawnBodyPartIndex.LeftArm => 2,
        PawnBodyPartIndex.RightClavicle or PawnBodyPartIndex.RightArm => 3,
        PawnBodyPartIndex.LeftLeg => 4,
        PawnBodyPartIndex.RightLeg => 5,
        _ => 0
    };

    private const int MaxCommandedStrikes = 64; // UI bound for one /beast strike command
    private const long NoCommandedSeed = -1;
    private int _pendingCommandedBeastStrikes; // Command Chat (main thread) -> simulation worker
    private long _commandedStrikeSeed = NoCommandedSeed; // optional seed of /beast strike, for a repeatable strike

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
        System.Threading.Interlocked.Add(ref _pendingCommandedBeastStrikes, count);
        _commandChat?.AddLogMessage($"[color=#ff8a65]👹 /beast strike {count}:[/color] Forgotten Beast #{_forgottenBeasts[0].EntityId} strikes the Hero. Each strike hits one body part.");
    }

    /// <summary>Simulation worker: does the strikes that /beast strike asked for.</summary>
    private void ServiceCommandedBeastStrikes(in DfBeastInstance beast, in System.Numerics.Vector3 heroPosition, ulong microTick)
    {
        int count = System.Threading.Interlocked.Exchange(ref _pendingCommandedBeastStrikes, 0);
        long fixedSeed = System.Threading.Interlocked.Exchange(ref _commandedStrikeSeed, NoCommandedSeed);
        var contact = new BeastAttackOutcome { Triggered = 1, AttackVector = DfBeastAttackVector.None };
        for (int i = 0; i < count && !_heroHealth.IsDead; i++)
        {
            ulong seed = fixedSeed >= 0 ? (ulong)fixedSeed + (ulong)i : BeastStrikeSeed(in beast, microTick + (ulong)i);
            TryResolveBeastStrikeOnHero(in beast, in contact, in heroPosition, seed);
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

    private int _heroTicksDead;                // simulation worker
    private volatile bool _heroRespawnPending; // simulation worker -> main thread

    /// <summary>
    /// Simulation worker, each tick: a dead Hero waits for the respawn delay (slider CombatHeroRespawnDelay).
    /// Then the Hero has full health and no wounds, and the main thread moves the Hero to the shelter.
    /// </summary>
    private void StepHeroRespawn()
    {
        if (_heroHealth.IsDead && _heroTicksDead == 0)
        {
            string notice = $"☠ You are dead. You respawn at the shelter in {_combatSettings.RespawnDelaySeconds:F0} s.";
            TriggerAlertBanner(notice, _combatSettings.RespawnDelaySeconds, new Color(0.95f, 0.25f, 0.2f));
            _commandChat?.AddLogMessage($"[color=#ff5252]{notice}[/color]");
        }
        if (AnatomicalCombatResolver.StepRespawn(in _combatSettings, _heroCombatAnatomy, ref _heroHealth, ref _heroTicksDead))
        {
            _activeHeroSyndromeCount = 0;
            _heroRespawnPending = true;
        }
    }

    /// <summary>Main thread: puts the limbs back on the Hero rig and moves the Hero to the shelter. The Hero keeps all items.</summary>
    private void ApplyPendingHeroRespawn()
    {
        if (!_heroRespawnPending) return;
        _heroRespawnPending = false;

        _pendingHeroLimbLoss.Clear();
        if (_cameraController?.HeroRig is { } rig && IsInstanceValid(rig)) rig.RestoreSeveredLimbs();
        _heroRigLimbsLost = 0;
        TeleportHero(_shelterCenterPos + new Vector3(0.0f, CameraController.PlayerEyeHeight, 0.0f));

        const string notice = "You are back at the shelter. Your wounds are healed.";
        TriggerAlertBanner(notice, WoundBannerSeconds, new Color(0.55f, 0.9f, 0.55f));
        _commandChat?.AddLogMessage($"[color=#a5d6a7]{notice}[/color]");
    }

    /// <summary>Simulation worker, each tick: the open wounds of the Hero bleed and clot.</summary>
    private void StepHeroBleeding() => AnatomicalCombatResolver.StepBleeding(_heroCombatAnatomy, in _combatSettings, ref _heroHealth);

    /// <summary>Returns true when the attack was a physical strike and this method applied it.</summary>
    private bool TryResolveBeastStrikeOnHero(in DfBeastInstance beast, in BeastAttackOutcome attack, in System.Numerics.Vector3 heroPosition, ulong strikeSeed)
    {
        if (attack.AttackVector is DfBeastAttackVector.FireBreath or DfBeastAttackVector.FrostBreath or DfBeastAttackVector.ParalyzingBreath)
        {
            return false; // breath attacks are not a contact strike
        }

        var striker = AnatomicalCombatResolver.CreateNaturalWeaponStriker(in beast.Descriptor, in _combatSettings);
        AnatomicalStrikeReport report = AnatomicalCombatResolver.ResolveStrike(in striker, strikeSeed, in _combatSettings, _heroCombatAnatomy, ref _heroHealth);

        string depth = WoundDepthNames[System.Math.Clamp(report.DeepestLayer + 1, 0, WoundDepthNames.Length - 1)];
        string bone = report.Severed ? ", SEVERED" : (report.BoneFractured ? ", bone broken" : string.Empty);
        string vector = attack.AttackVector == DfBeastAttackVector.None ? "strike" : attack.AttackVector.ToString();
        _lastMiningFeedback = $"FORGOTTEN BEAST #{beast.EntityId} {vector} -> {report.Part}: {depth}{bone} | bleeds {report.BleedRateAddedMlPerTick * 60f:F0} ml/s | Hero Health: {_heroHealth.GetOverallHealthFraction():P0}";

        byte rigLimb = report.Severed ? RigLimbIdFor(report.Part) : (byte)0;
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
        }

        if (report.Severed || report.PartDestroyed)
        {
            // These two calls go to the main thread by themselves.
            TriggerAlertBanner($"☠ {report.Part} {(report.Severed ? "SEVERED" : "DESTROYED")} by Forgotten Beast #{beast.EntityId}!", WoundBannerSeconds, new Color(0.95f, 0.25f, 0.2f));
            _commandChat?.AddLogMessage($"[color=#ff5252]☠ Forgotten Beast #{beast.EntityId} ({vector}): your {report.Part} is {(report.Severed ? "severed" : "destroyed")}.[/color]");
        }
        return true;
    }
}
