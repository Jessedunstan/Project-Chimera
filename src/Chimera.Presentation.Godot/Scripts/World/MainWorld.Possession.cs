using System.Collections.Concurrent;
using Godot;
using Chimera.Core.Ecology;
using Chimera.Core.Ecology.Possession;
using Chimera.Core.Macro.Evolution;
using Chimera.Core.Micro.Races;
using Chimera.Core.Physics;
using Chimera.Narrative;
using Chimera.Presentation.Godot.Camera;
using SVector3 = System.Numerics.Vector3;

namespace Chimera.Presentation.Godot.World;

/// <summary>
/// Creature possession: the player plays as a creature (<see cref="CreaturePossession"/>). Commands: <c>/possess</c>
/// (nearest), <c>/possess white lizard</c>, <c>/possess off</c>, <c>/possess status</c>, <c>/adapt size</c>,
/// <c>/adapt smaller</c>, <c>/offspring</c>.
/// Threads: the simulation worker owns the possession and the creature body; it serves the queued requests, steps the
/// controlled body instead of the creature AI, and publishes a <see cref="PossessionView"/>. The main thread routes the
/// keys to the creature (the Hero body stands idle in the world), drives the third-person camera and the HUD strip.
/// The Hero session save reads the Hero body only (<see cref="SavePlayerSession"/>), so possession cannot move it.
/// </summary>
public partial class MainWorld
{
    /// <summary>The creature slot whose body (<c>_whiteLizardBody</c>) the possession can drive in this slice.</summary>
    private const int PossessableWhiteLizardSlot = 8;

    private enum PossessionRequestKind : byte { Begin, Release, AdaptLarger, AdaptSmaller, Offspring }

    /// <summary>Worker to main thread: the state of the controlled creature after one tick.</summary>
    private readonly record struct PossessionView(
        bool Active, ulong Tick, PossessedCreatureState State, KinematicBodyState Body, CreatureLocomotionProfile Profile,
        float BodySize, float AdultBodySize, float Hunger, int PreyIndex, float PreyDistance, SVector3 PreyPosition);

    private readonly CreaturePossession _possession = new(CreaturePossessionSettings.Default); // simulation worker only
    private readonly ConcurrentQueue<PossessionRequestKind> _possessionRequests = new();
    private readonly PublishedValue<PossessionIntent> _possessionIntent = new();   // main thread -> worker
    private readonly PublishedValue<PossessionView> _publishedPossessionView = new(); // worker -> main thread

    // Main thread only.
    private PossessionView _possessionView;
    private bool _possessionFollowOn;
    private SVector3? _possessionScriptedTarget; // proof and self-test: steer toward this point instead of the keys
    private bool _possessionScriptedSprint;

    private bool TryHandlePossessionCommand(string verb, string[] parts)
    {
        switch (verb)
        {
            case "/possess":
            {
                string target = parts.Length > 1 ? string.Join(' ', parts, 1, parts.Length - 1).ToLowerInvariant() : "nearest";
                if (target == "off" || target == "release")
                {
                    _possessionIntent.Publish(default);
                    _possessionRequests.Enqueue(PossessionRequestKind.Release);
                }
                else if (target == "status")
                {
                    _commandChat?.AddLogMessage(_possessionView.Active
                        ? $"[color=#a5d6a7]🦎 Possession:[/color] {PossessionStatusText(in _possessionView)}"
                        : "[color=#b0bec5]🦎 Possession: off. Type /possess to play as the nearest creature.[/color]");
                }
                else if (target is "nearest" or "lizard" or "white lizard" or "whitelizard" or "white")
                {
                    _possessionIntent.Publish(default);
                    _possessionRequests.Enqueue(PossessionRequestKind.Begin);
                }
                else if (target.Contains("crab", System.StringComparison.Ordinal))
                {
                    _commandChat?.AddLogMessage("[color=#ffb74d]🦀 The giant crab cannot be possessed yet: its body is a voxel deck on legs (GiantCrabWalker), not one collision box. Use /crab go to ride it.[/color]");
                }
                else
                {
                    _commandChat?.AddLogMessage($"[color=#ffb74d]🦎 '{target}' cannot be possessed yet. Possessable now: the White Lizard (/possess or /possess white lizard).[/color]");
                }
                return true;
            }
            case "/adapt":
            {
                string trait = parts.Length > 1 ? parts[1].ToLowerInvariant() : "";
                if (trait is "size" or "larger" or "bigger") _possessionRequests.Enqueue(PossessionRequestKind.AdaptLarger);
                else if (trait is "smaller") _possessionRequests.Enqueue(PossessionRequestKind.AdaptSmaller);
                else _commandChat?.AddLogMessage("[color=#b0bec5]🧬 Usage: /adapt size (larger body) or /adapt smaller. The lineage genome of the White Lizard has one gene: BodySize.[/color]");
                return true;
            }
            case "/offspring":
                _possessionRequests.Enqueue(PossessionRequestKind.Offspring);
                return true;
            default:
                return false;
        }
    }

    /// <summary>Simulation worker, each tick before the creatures step.</summary>
    private void ServicePossessionRequestsOnWorker(ulong microTick)
    {
        while (_possessionRequests.TryDequeue(out PossessionRequestKind request))
        {
            switch (request)
            {
                case PossessionRequestKind.Begin:
                    BeginPossessionOnWorker(microTick);
                    break;
                case PossessionRequestKind.Release:
                    if (!_possession.IsActive) { PossessionReply("Possession is off."); break; }
                    SVector3 at = _whiteLizardBody.Position;
                    _possession.Release();
                    _publishedPossessionView.Publish(default);
                    PossessionReply($"released the {_possession.State.Species} at ({at.X:F1}, {at.Y:F1}, {at.Z:F1}); its AI runs again. Back to the Hero.");
                    break;
                case PossessionRequestKind.AdaptLarger:
                case PossessionRequestKind.AdaptSmaller:
                    AdaptPossessedCreatureOnWorker(request == PossessionRequestKind.AdaptLarger ? 1 : -1);
                    break;
                case PossessionRequestKind.Offspring:
                    BecomeOffspringOnWorker();
                    break;
            }
        }
    }

    private void BeginPossessionOnWorker(ulong microTick)
    {
        if (_possession.IsActive) { PossessionReply($"already controlling the {_possession.State.Species}. Type /possess off first."); return; }
        int slot = PossessableWhiteLizardSlot;
        if (_creatureAgents.Length <= slot || !_creatureAgents[slot].IsAlive || _creatureAgents[slot].SpeciesId != (ushort)CreatureSpeciesId.WhiteLizard)
        {
            PossessionReply("no live White Lizard to possess.");
            return;
        }

        PossessionLineage lineage = WhiteLizardLineage(in _creatureAgents[slot]);
        _possession.Begin(slot, in _creatureAgents[slot], in lineage);
        PublishPossessionView(microTick, in _whiteLizardBody);
        var view = BuildPossessionView(microTick, in _whiteLizardBody);
        PossessionReply($"now playing as the White Lizard {_creatureAgents[slot].EntityId} at ({view.Body.Position.X:F1}, {view.Body.Position.Y:F1}, {view.Body.Position.Z:F1}). {PossessionStatusText(in view)} Keys: WASD move, Shift sprint, Space jump, V views. Eat prey by touch. /possess off returns to the Hero.");
    }

    /// <summary>The lineage gene of this White Lizard: the same seeded sample that set its body size at start-up.</summary>
    private PossessionLineage WhiteLizardLineage(in Chimera.Core.Ecology.Agents.CreatureAgent agent)
    {
        ulong seed = ElvenGenome.Mix(_config.Seed ^ LizardGenomeSalt, agent.EntityId);
        EvolvedLineages? lineages = _evolvedLineages;
        int pop = LineagePopulationPlanner.FindFirst(_evolutionPopulations, LineageSpecies.CavernLizard);
        if (lineages == null || pop < 0) return new PossessionLineage(agent.BodySizeSlider, 0f, 0f, 0f, seed); // no lineage: no gene to adapt
        float gene = lineages.Engine.SampleIndividualGenome(pop, seed).Genes[0];
        return new PossessionLineage(agent.BodySizeSlider / (1.0f + gene), gene,
            lineages.Engine.GetGeneMin(LineageSpecies.CavernLizard, 0), lineages.Engine.GetGeneMax(LineageSpecies.CavernLizard, 0), seed);
    }

    private void AdaptPossessedCreatureOnWorker(int direction)
    {
        float sizeBefore = _possession.AdultBodySize;
        CreatureLocomotionProfile before = _possession.Profile;
        float geneBefore = _possession.State.BodySizeGene;
        AdaptOutcome outcome = _possession.TryAdaptBodySize(direction);
        CreatureLocomotionProfile after = _possession.Profile;
        var s = _possession.Settings;
        string text = outcome switch
        {
            AdaptOutcome.Adapted => $"adapted BodySize gene {geneBefore:+0.000;-0.000} -> {_possession.State.BodySizeGene:+0.000;-0.000} (legal {_possession.State.GeneMin:+0.00;-0.00} .. {_possession.State.GeneMax:+0.00;-0.00}). Adult size {sizeBefore:F3} -> {_possession.AdultBodySize:F3}, height {before.BodyHeight:F3} -> {after.BodyHeight:F3} m, trot {before.TrotSpeed:F2} -> {after.TrotSpeed:F2} m/s, sprint {before.SprintSpeed:F2} -> {after.SprintSpeed:F2} m/s. Points left {_possession.State.AdaptationPoints:F1}.",
            AdaptOutcome.NotEnoughPoints => $"not enough adaptation points: {_possession.State.AdaptationPoints:F1} of {s.AdaptCostPoints:F1}. Eat prey and survive to earn points.",
            AdaptOutcome.AtGeneLimit => $"the BodySize gene is at its legal limit ({_possession.State.BodySizeGene:+0.000;-0.000}, range {_possession.State.GeneMin:+0.00;-0.00} .. {_possession.State.GeneMax:+0.00;-0.00}).",
            _ => "no creature is possessed. Type /possess first.",
        };
        PossessionReply(text);
    }

    private void BecomeOffspringOnWorker()
    {
        if (!_possession.IsActive) { PossessionReply("no creature is possessed. Type /possess first."); return; }
        int slot = _possession.State.AgentIndex;
        float parentGene = _possession.State.BodySizeGene;
        float parentAdult = _possession.AdultBodySize;
        float intake = _possession.State.FoodBurned > 0f ? _possession.State.FoodEaten / _possession.State.FoodBurned : 1f;
        _possession.BecomeOffspring(ref _creatureAgents[slot], _config.Seed);
        PossessionReply($"generation {_possession.State.Generation}: a hatchling takes the parent's place. Parent gene {parentGene:+0.000;-0.000} (adult {parentAdult:F3}), food intake ratio {intake:F2} -> child gene {_possession.State.BodySizeGene:+0.000;-0.000} (adult {_possession.AdultBodySize:F3}), hatchling size {_possession.CurrentBodySize:F3}. It grows while fed.");
    }

    /// <summary>
    /// Simulation worker, in the creature step. True when the player controls this slot: the possession stepped the
    /// body and the caller skips the AI. False: the caller runs the AI.
    /// </summary>
    private bool StepPossessedBody(int slot, ref KinematicBodyState body, ulong microTick)
    {
        if (!_possession.Controls(slot)) return false;
        _possessionIntent.TryRead(out PossessionIntent intent);
        int eaten = _possession.Step(_voxelWorld, ref body, _creatureAgents, in intent, _stratigraphy);
        if (eaten >= 0)
        {
            var prey = _creatureAgents[eaten];
            PossessionReply($"ate the {(CreatureSpeciesId)prey.SpeciesId} {prey.EntityId} ({prey.MassKg:F1} kg). Hunger {_creatureAgents[slot].Hunger * 100f:F0}%, meals {_possession.State.MealsEaten}, adaptation points {_possession.State.AdaptationPoints:F1}.");
        }
        PublishPossessionView(microTick, in body);
        return true;
    }

    private PossessionView BuildPossessionView(ulong microTick, in KinematicBodyState body)
    {
        int prey = _possession.FindNearestPrey(_creatureAgents, out float preyDistance);
        return new PossessionView(true, microTick + 1, _possession.State, body, _possession.Profile, _possession.CurrentBodySize,
            _possession.AdultBodySize, _creatureAgents[_possession.State.AgentIndex].Hunger, prey, preyDistance,
            prey >= 0 ? _creatureAgents[prey].Position : SVector3.Zero);
    }

    private void PublishPossessionView(ulong microTick, in KinematicBodyState body) => _publishedPossessionView.Publish(BuildPossessionView(microTick, in body));

    private void PossessionReply(string text)
    {
        GD.Print($"[MainWorld] Possession: {text}");
        _commandChat?.AddLogMessage($"[color=#a5d6a7]🦎 Possession:[/color] {text}");
    }

    private static string PossessionStatusText(in PossessionView v) =>
        $"{v.State.Species} gen {v.State.Generation}: size {v.BodySize:F3} (adult {v.AdultBodySize:F3}, gene {v.State.BodySizeGene:+0.000;-0.000}), growth {v.State.GrowthStage01 * 100f:F0}%, hunger {v.Hunger * 100f:F0}%, points {v.State.AdaptationPoints:F1}, meals {v.State.MealsEaten}, trot {v.Profile.TrotSpeed:F2} / sprint {v.Profile.SprintSpeed:F2} m/s, jump {v.Profile.JumpVelocity:F2} m/s, step {v.Profile.StepHeight:F2} m, box {2f * v.Profile.HalfExtents.X:F2} x {2f * v.Profile.HalfExtents.Y:F2} m.";

    /// <summary>
    /// Main thread, in _PhysicsProcess. While the player controls a creature, the keys (or the proof script) go to the
    /// creature and the Hero gets the idle intent: it stands in the world (gravity still acts; it can be hurt).
    /// </summary>
    private KinematicInput RoutePossessionIntent(KinematicInput heroIntent)
    {
        if (!_possessionFollowOn) return heroIntent;
        PossessionIntent intent;
        if (_possessionScriptedTarget is SVector3 target)
        {
            SVector3 d = target - _possessionView.Body.Position;
            var flat = new System.Numerics.Vector2(d.X, d.Z);
            bool blocked = _possessionView.Body.IsGrounded && (_possessionView.Body.HitWallX || _possessionView.Body.HitWallZ); // a player jumps at a wall
            intent = new PossessionIntent(flat.LengthSquared() > 0f ? System.Numerics.Vector2.Normalize(flat) : flat, blocked, false, _possessionScriptedSprint);
        }
        else
        {
            intent = new PossessionIntent(heroIntent.MoveDirection, heroIntent.Jump, heroIntent.Dive, _cameraController?.IsSprinting ?? false);
        }
        _possessionIntent.Publish(in intent);
        return KinematicInput.Idle;
    }

    /// <summary>Main thread, in _UnhandledInput: while a creature is controlled, the Hero mouse actions (mine, place) are off.</summary>
    private bool TryHandlePossessionInput(InputEvent @event)
    {
        return _possessionFollowOn && _cameraController?.Mode == CameraMode.HeroFirstPerson &&
               @event is InputEventMouseButton { Pressed: true } mb &&
               (mb.ButtonIndex == MouseButton.Left || mb.ButtonIndex == MouseButton.Right);
    }

    /// <summary>Main thread, each frame after the compass: the follow camera and the creature HUD strip.</summary>
    private void UpdatePossessionFrame()
    {
        if (_cameraController == null) return;
        bool active = _publishedPossessionView.TryRead(out PossessionView view) && view.Active;
        _possessionView = view;
        if (active != _possessionFollowOn)
        {
            _possessionFollowOn = active;
            _cameraController.SetPossessionFollow(active);
            if (!active) _possessionScriptedTarget = null;
        }
        if (!active || _voxelWorld == null) return;
        if (_heroArm != null) _heroArm.Visible = false;
        if (_crosshairLabel != null) _crosshairLabel.Visible = false; // no Hero aim while the creature is played

        // Pivot above the creature, boom behind it; both come in before rock (the camera does not clip into terrain).
        var s = _possession.Settings; // immutable after construction
        float h = view.Profile.BodyHeight;
        float near = _cameraController.Camera.Near;
        SVector3 center = view.Body.Position + new SVector3(0f, 0.5f * h, 0f);
        float rise = PossessionCameraBoom.Resolve(_voxelWorld, center, SVector3.UnitY, h * (s.CameraHeightPerBodyHeight - 0.5f), 0f, near);
        SVector3 pivot = center + new SVector3(0f, rise, 0f);
        float boom = PossessionCameraBoom.Resolve(_voxelWorld, pivot, -_cameraController.LookDirection, h * s.CameraDistancePerBodyHeight, h, near);
        _cameraController.SetPossessionFollowTarget(new Vector3(pivot.X, pivot.Y, pivot.Z), view.Tick, boom);

        if (_landmarkCompassLabel != null)
        {
            string prey = view.PreyIndex >= 0 ? $"prey {view.PreyDistance:F0} m" : "no prey left";
            _landmarkCompassLabel.Text = $"🦎 {view.State.Species} (gen {view.State.Generation}) | Growth {view.State.GrowthStage01 * 100f:F0}% | Food {(1f - view.Hunger) * 100f:F0}% | Adaptation {view.State.AdaptationPoints:F1} pts | Size {view.BodySize:F2} | {prey} | /adapt size  /offspring  /possess off";
        }
    }
}
