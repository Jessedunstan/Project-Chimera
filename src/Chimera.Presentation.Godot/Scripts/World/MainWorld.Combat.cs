using Godot;
using Chimera.Core.Macro.Anatomy;
using Chimera.Core.Macro.Beasts;
using Chimera.Core.MathEngine;
using Chimera.Core.Micro.Anatomy;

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
    private int _pendingCommandedBeastStrikes; // Command Chat (main thread) -> simulation worker

    /// <summary>/beast strike [count]: the first Forgotten Beast strikes the Hero with its natural weapon (test command).</summary>
    private void HandleBeastStrikeCommand(string[] parts)
    {
        if (_activeBeastCount == 0)
        {
            _commandChat?.AddLogMessage("[color=#ff8a65]👹 /beast strike:[/color] No Forgotten Beast is awake. Use /beast spawn <seed>.");
            return;
        }
        int count = parts.Length >= 3 && int.TryParse(parts[2], out int n) ? System.Math.Clamp(n, 1, MaxCommandedStrikes) : 1;
        System.Threading.Interlocked.Add(ref _pendingCommandedBeastStrikes, count);
        _commandChat?.AddLogMessage($"[color=#ff8a65]👹 /beast strike {count}:[/color] Forgotten Beast #{_forgottenBeasts[0].EntityId} strikes the Hero. Each strike hits one body part.");
    }

    /// <summary>Simulation worker: does the strikes that /beast strike asked for.</summary>
    private void ServiceCommandedBeastStrikes(in DfBeastInstance beast, in System.Numerics.Vector3 heroPosition, ulong microTick)
    {
        int count = System.Threading.Interlocked.Exchange(ref _pendingCommandedBeastStrikes, 0);
        var contact = new BeastAttackOutcome { Triggered = 1, AttackVector = DfBeastAttackVector.None };
        for (int i = 0; i < count && !_heroHealth.IsDead; i++)
        {
            TryResolveBeastStrikeOnHero(in beast, in contact, in heroPosition, microTick + (ulong)i);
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
                _voxelPresentation.SeverLimbOnRig(rig, HeroCombatEntityId, loss.RigPartId, loss.LinearVelocity, loss.AngularVelocity);
            }
        }
    }

    /// <summary>Returns true when the attack was a physical strike and this method applied it.</summary>
    private bool TryResolveBeastStrikeOnHero(in DfBeastInstance beast, in BeastAttackOutcome attack, in System.Numerics.Vector3 heroPosition, ulong microTick)
    {
        if (attack.AttackVector is DfBeastAttackVector.FireBreath or DfBeastAttackVector.FrostBreath or DfBeastAttackVector.ParalyzingBreath)
        {
            return false; // breath attacks are not a contact strike
        }

        var striker = AnatomicalCombatResolver.CreateNaturalWeaponStriker(in beast.Descriptor, in _combatSettings);
        ulong strikeSeed = ((ulong)beast.EntityId << 32) ^ microTick;
        AnatomicalStrikeReport report = AnatomicalCombatResolver.ResolveStrike(in striker, strikeSeed, in _combatSettings, _heroCombatAnatomy, ref _heroHealth);

        string depth = WoundDepthNames[System.Math.Clamp(report.DeepestLayer + 1, 0, WoundDepthNames.Length - 1)];
        string bone = report.Severed ? ", SEVERED" : (report.BoneFractured ? ", bone broken" : string.Empty);
        string vector = attack.AttackVector == DfBeastAttackVector.None ? "strike" : attack.AttackVector.ToString();
        _lastMiningFeedback = $"FORGOTTEN BEAST #{beast.EntityId} {vector} -> {report.Part}: {depth}{bone} | blood -{report.BloodLossAdded * 100f:F1}% | Hero Health: {_heroHealth.GetOverallHealthFraction():P0}";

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
