using System.Collections.Concurrent;
using Godot;
using Chimera.Core.Ecology;
using Chimera.Core.Ecology.Agents;
using Chimera.Core.Ecology.Appearance;
using Chimera.Core.Ecology.Possession;
using Chimera.Core.Macro.Evolution;
using Chimera.Core.Micro.Fantasy;
using Chimera.Core.Micro.Races;
using Chimera.Core.Physics;
using Chimera.Core.Voxels;
using Chimera.Narrative;
using Chimera.Presentation.Godot.Camera;
using SVector3 = System.Numerics.Vector3;

namespace Chimera.Presentation.Godot.World;

/// <summary>
/// Creature possession: the player plays as a creature (<see cref="CreaturePossession"/>). Commands: <c>/possess</c>
/// (the nearest possessable creature), <c>/possess white|red|cyan</c>, <c>/possess off</c>, <c>/possess status</c>,
/// <c>/adapt size</c>, <c>/adapt smaller</c>, <c>/adapt wings</c>, <c>/offspring</c>, <c>/cling on|off|status</c> (wall and ceiling walking, debug),
/// <c>/fly status|on|off</c> (flight, MainWorld.CreatureFlight.cs).
/// One slot rule for every possessable creature: a slot with its own collision body (<see cref="PossessableBody"/>).
/// Threads: the simulation worker owns the possession and the creature bodies; it serves the queued requests, steps the
/// controlled body instead of the creature AI, searches the food route, and publishes a <see cref="PossessionView"/>.
/// The main thread routes the keys to the creature (the Hero body stands idle in the world), drives the third-person
/// camera and the HUD strip. The Hero session save reads the Hero body only (<see cref="SavePlayerSession"/>).
/// </summary>
public partial class MainWorld
{
    private const int RedLizardSlot = 0;
    private const int WhiteLizardSlot = 8;
    private const int CyanLizardSlot = 9;
    private const ulong PossessionFoodSearchIntervalTicks = 15; // the food route is searched again 4 times a second (60 Hz ticks)
    private const int PossessionChunkLoadsPerTick = 8;          // buffer capacity: collision chunks of the controlled body loaded at once in one tick

    private enum PossessionRequestKind : byte { Begin, Release, AdaptLarger, AdaptSmaller, Offspring, ClingOn, ClingOff, AdaptWings, WingsOn, WingsOff }

    /// <summary>Main thread to worker. <see cref="Species"/> is 0 for "the nearest possessable creature".</summary>
    private readonly record struct PossessionRequest(PossessionRequestKind Kind, CreatureSpeciesId Species = 0);

    /// <summary>Worker to main thread: the state of the controlled creature after one tick.</summary>
    private readonly record struct PossessionView(
        bool Active, ulong Tick, PossessedCreatureState State, KinematicBodyState Body, CreatureLocomotionProfile Profile,
        float BodySize, float AdultBodySize, float Hunger, int PreyIndex, float PreyDistance, SVector3 PreyPosition, FoodRoute Food, CreatureSpeciesId FoodSpecies,
        SurfaceGrip Grip, bool ClingEnabled, bool CanCling, float StepMaxMs, float StepMeanMs, int StepCount,
        WingProfile Wings, FlightTick Flight, double FlapJoules);

    private readonly CreaturePossession _possession = new(CreaturePossessionSettings.Default); // simulation worker only
    private readonly ConcurrentQueue<PossessionRequest> _possessionRequests = new();
    private readonly PublishedValue<PossessionIntent> _possessionIntent = new();   // main thread -> worker
    private readonly PublishedValue<PossessionView> _publishedPossessionView = new(); // worker -> main thread
    private FoodRoute _possessionFood = new(-1, 0, SVector3.Zero); // simulation worker only
    private ulong _possessionFoodTick;                              // simulation worker only
    private SVector3 _possessionAiHalfExtents;                      // simulation worker only: the AI collision box, back on release
    private float _possessionStepMaxMs;                             // simulation worker only: the possession step cost since /possess or /cling on
    private double _possessionStepSumMs;
    private int _possessionStepCount;

    // Main thread only.
    private PossessionView _possessionView;
    private bool _possessionFollowOn;
    private bool _possessionFateReleaseSent; // the Hero left the Alive state while a creature was possessed: release sent once
    private SVector3? _possessionScriptedTarget; // proof and self-test: steer toward this point instead of the keys
    private bool _possessionScriptedSprint;
    private bool _possessionScriptedRelease; // proof: hold Space (a held wall or ceiling is let go)

    /// <summary>The slots that the possession can drive: each has its own collision body.</summary>
    private static bool IsPossessableSlot(int slot) => slot is RedLizardSlot or WhiteLizardSlot or CyanLizardSlot;

    /// <summary>Simulation worker: the collision body of a possessable slot.</summary>
    private ref KinematicBodyState PossessableBody(int slot)
    {
        switch (slot)
        {
            case RedLizardSlot: return ref _redLizardBody;
            case WhiteLizardSlot: return ref _whiteLizardBody;
            case CyanLizardSlot: return ref _cyanLizardBody;
            default: throw new System.ArgumentOutOfRangeException(nameof(slot), slot, "Not a possessable creature slot. Use IsPossessableSlot first.");
        }
    }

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
                    _possessionRequests.Enqueue(new PossessionRequest(PossessionRequestKind.Release));
                }
                else if (target == "status")
                {
                    _commandChat?.AddLogMessage(_possessionView.Active
                        ? $"[color=#a5d6a7]🦎 Possession:[/color] {PossessionStatusText(in _possessionView)}"
                        : "[color=#b0bec5]🦎 Possession: off. Type /possess to play as the nearest creature.[/color]");
                }
                else if (ReadFateView().State != HeroFateState.Alive)
                {
                    _commandChat?.AddLogMessage($"[color=#ffb74d]🦎 Possession refused: the Hero is {ReadFateView().State}. Only a living Hero can possess a creature; a spirit enters a companion with [G].[/color]");
                }
                else if (target.Contains("crab", System.StringComparison.Ordinal))
                {
                    _commandChat?.AddLogMessage("[color=#ffb74d]🦀 The giant crab cannot be possessed yet: its body is a voxel deck on legs (GiantCrabWalker), not one collision box. Use /crab go to ride it.[/color]");
                }
                else if (TryParsePossessTarget(target, out CreatureSpeciesId species))
                {
                    _possessionIntent.Publish(default);
                    _possessionRequests.Enqueue(new PossessionRequest(PossessionRequestKind.Begin, species));
                }
                else
                {
                    _commandChat?.AddLogMessage($"[color=#ffb74d]🦎 '{target}' cannot be possessed yet. Possessable now: /possess (nearest), /possess white, /possess red, /possess cyan.[/color]");
                }
                return true;
            }
            case "/adapt":
            {
                string trait = parts.Length > 1 ? parts[1].ToLowerInvariant() : "";
                if (trait is "size" or "larger" or "bigger") _possessionRequests.Enqueue(new PossessionRequest(PossessionRequestKind.AdaptLarger));
                else if (trait is "smaller") _possessionRequests.Enqueue(new PossessionRequest(PossessionRequestKind.AdaptSmaller));
                else if (trait is "wings" or "wing") _possessionRequests.Enqueue(new PossessionRequest(PossessionRequestKind.AdaptWings));
                else _commandChat?.AddLogMessage("[color=#b0bec5]🧬 Usage: /adapt size (larger body), /adapt smaller, or /adapt wings (the forelimbs become wings). The evolved lineage genome of the White Lizards has one gene: BodySize.[/color]");
                return true;
            }
            case "/offspring":
                _possessionRequests.Enqueue(new PossessionRequest(PossessionRequestKind.Offspring));
                return true;
            case "/fly":
                HandleFlyCommand(parts);
                return true;
            case "/cling":
            {
                string mode = parts.Length > 1 ? parts[1].ToLowerInvariant() : "status";
                if (mode == "on") _possessionRequests.Enqueue(new PossessionRequest(PossessionRequestKind.ClingOn));
                else if (mode == "off") _possessionRequests.Enqueue(new PossessionRequest(PossessionRequestKind.ClingOff));
                else _commandChat?.AddLogMessage($"[color=#a5d6a7]🦎 Cling:[/color] {(_possessionView.Active ? ClingStatusText(in _possessionView) : "no creature is possessed. Type /possess first.")} Usage: /cling on|off|status.");
                return true;
            }
            default:
                return false;
        }
    }

    /// <summary>"nearest" gives species 0 (the nearest possessable creature to the Hero).</summary>
    private static bool TryParsePossessTarget(string target, out CreatureSpeciesId species)
    {
        species = target switch
        {
            "nearest" or "lizard" => 0,
            "white" or "white lizard" or "whitelizard" => CreatureSpeciesId.WhiteLizard,
            "red" or "red lizard" or "redlizard" => CreatureSpeciesId.RedLizardApex,
            "cyan" or "cyan lizard" or "cyanlizard" => CreatureSpeciesId.CyanLizard,
            _ => (CreatureSpeciesId)255,
        };
        return species != (CreatureSpeciesId)255;
    }

    /// <summary>Simulation worker, each tick before the creatures step.</summary>
    private void ServicePossessionRequestsOnWorker(ulong microTick)
    {
        // A controlled creature that died outside the possession step (an AI predator, the hazard) ends the possession.
        if (_possession.IsActive && !_creatureAgents[_possession.State.AgentIndex].IsAlive)
        {
            EndPossessionOnWorker($"the {_possession.State.Species} died. Back to the Hero.");
        }

        while (_possessionRequests.TryDequeue(out PossessionRequest request))
        {
            switch (request.Kind)
            {
                case PossessionRequestKind.Begin:
                    BeginPossessionOnWorker(microTick, request.Species);
                    break;
                case PossessionRequestKind.Release:
                    if (!_possession.IsActive) { PossessionReply("Possession is off."); break; }
                    SVector3 at = PossessableBody(_possession.State.AgentIndex).Position;
                    EndPossessionOnWorker($"released the {_possession.State.Species} at ({at.X:F1}, {at.Y:F1}, {at.Z:F1}); its AI runs again. Back to the Hero.");
                    break;
                case PossessionRequestKind.AdaptLarger:
                case PossessionRequestKind.AdaptSmaller:
                    AdaptPossessedCreatureOnWorker(request.Kind == PossessionRequestKind.AdaptLarger ? 1 : -1);
                    break;
                case PossessionRequestKind.Offspring:
                    BecomeOffspringOnWorker();
                    break;
                case PossessionRequestKind.ClingOn:
                case PossessionRequestKind.ClingOff:
                    _possession.ClingEnabled = request.Kind == PossessionRequestKind.ClingOn;
                    _possessionStepMaxMs = 0f; // the cost is measured again from here
                    _possessionStepSumMs = 0;
                    _possessionStepCount = 0;
                    PossessionReply($"wall and ceiling walking {(_possession.ClingEnabled ? "on: walk into a wall to climb it, Space lets go" : "off: walls stop the body, a held surface is let go")}.");
                    break;
                case PossessionRequestKind.AdaptWings:
                    AdaptWingsOnWorker();
                    break;
                case PossessionRequestKind.WingsOn:
                case PossessionRequestKind.WingsOff:
                    SetWingsOnWorker(request.Kind == PossessionRequestKind.WingsOn);
                    break;
            }
        }
    }

    private void EndPossessionOnWorker(string reason)
    {
        PossessableBody(_possession.State.AgentIndex).HalfExtents = _possessionAiHalfExtents; // the AI steps its own box again
        _possession.Release(_creatureAgents); // the traits of the body go into the agent's genome
        _publishedPossessionView.Publish(default);
        PossessionReply(reason);
    }

    private void BeginPossessionOnWorker(ulong microTick, CreatureSpeciesId species)
    {
        if (_possession.IsActive) { PossessionReply($"already controlling the {_possession.State.Species}. Type /possess off first."); return; }
        int slot = -1;
        float best = float.MaxValue;
        SVector3 hero = _heroKinematicBody.Position;
        for (int i = 0; i < _creatureAgents.Length; i++)
        {
            if (!IsPossessableSlot(i) || !_creatureAgents[i].IsAlive) continue;
            if (species != 0 && _creatureAgents[i].SpeciesId != (ushort)species) continue;
            float d = SVector3.Distance(_creatureAgents[i].Position, hero);
            if (d < best) { best = d; slot = i; }
        }
        if (slot < 0)
        {
            PossessionReply(species == 0 ? "no live creature to possess." : $"no live {species} to possess.");
            return;
        }

        ref CreatureAgent agent = ref _creatureAgents[slot];
        PossessionLineage lineage = PossessionLineageOf(in agent);
        // The player sees the own body in its true colours: the White Lizard's skin before the camouflage tint.
        SVector3 trueColor = agent.SpeciesId == (ushort)CreatureSpeciesId.WhiteLizard ? VoxelChromaticCamouflageEngine.UntintedSkinRgb : agent.BaseColorRgb;
        _possession.Begin(slot, in agent, in lineage, trueColor);
        _possessionFlapJoules = 0;
        _possessionStepMaxMs = 0f;
        _possessionStepSumMs = 0;
        _possessionStepCount = 0;
        ref KinematicBodyState body = ref PossessableBody(slot);
        _possessionAiHalfExtents = body.HalfExtents;
        _possessionFood = _possession.PlanFood(_voxelWorld, in body, _creatureAgents, _stratigraphy);
        _possessionFoodTick = microTick;
        PublishPossessionView(microTick, in body);
        var view = BuildPossessionView(microTick, in body);
        PossessionReply($"now playing as the {(CreatureSpeciesId)agent.SpeciesId} {agent.EntityId} at ({body.Position.X:F1}, {body.Position.Y:F1}, {body.Position.Z:F1}). {PossessionStatusText(in view)} Keys: WASD move, Shift sprint, Space jump (with wings: flap; the crouch key folds them), V views. Walk into a wall to climb it (on to the ceiling); Space lets go. Eat prey by touch. /possess off returns to the Hero.");
        LogPossessionFoodSurvey(in body);
    }

    /// <summary>One line for each prey of the controlled creature: where it is and whether the body can walk to it.</summary>
    private void LogPossessionFoodSurvey(in KinematicBodyState body)
    {
        ref readonly CreatureAgent self = ref _creatureAgents[_possession.State.AgentIndex];
        for (int i = 0; i < _creatureAgents.Length; i++)
        {
            if (i == _possession.State.AgentIndex || !CreaturePossession.IsPrey(in self, in _creatureAgents[i])) continue;
            FoodRoute route = _possession.FindRouteTo(_voxelWorld, in body, _creatureAgents, i, _stratigraphy);
            SVector3 p = _creatureAgents[i].Position;
            GD.Print($"[MainWorld] Possession food survey: slot {i} {(CreatureSpeciesId)_creatureAgents[i].SpeciesId} {_creatureAgents[i].MassKg:F1} kg at ({p.X:F1}, {p.Y:F1}, {p.Z:F1}), {SVector3.Distance(p, body.Position):F1} m: {(route.PreyIndex >= 0 ? $"reachable, path {route.PathCells} cells" : "NOT reachable for this body")}.");
        }
    }

    /// <summary>
    /// The lineage gene of this creature: the same seeded sample that set a White Lizard's body size at start-up. Only
    /// the White Lizards have an evolved lineage (the CavernLizard population); another species has no gene to adapt.
    /// </summary>
    private PossessionLineage PossessionLineageOf(in CreatureAgent agent)
    {
        ulong seed = ElvenGenome.Mix(_config.Seed ^ LizardGenomeSalt, agent.EntityId);
        EvolvedLineages? lineages = _evolvedLineages;
        int pop = LineagePopulationPlanner.FindFirst(_evolutionPopulations, LineageSpecies.CavernLizard);
        if (lineages == null || pop < 0 || agent.SpeciesId != (ushort)CreatureSpeciesId.WhiteLizard)
        {
            return new PossessionLineage(agent.BodySizeSlider, 0f, 0f, 0f, seed); // no lineage: no gene to adapt
        }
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
            AdaptOutcome.AtGeneLimit => _possession.State.GeneMin == _possession.State.GeneMax
                ? $"the {_possession.State.Species} has no evolved lineage gene to adapt (only the White Lizards have one)."
                : $"the BodySize gene is at its legal limit ({_possession.State.BodySizeGene:+0.000;-0.000}, range {_possession.State.GeneMin:+0.00;-0.00} .. {_possession.State.GeneMax:+0.00;-0.00}).",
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
        float energyBefore = 1f - _creatureAgents[slot].Hunger;
        long stepStart = System.Diagnostics.Stopwatch.GetTimestamp();
        LoadPossessedBodyChunksOnWorker(in body);
        int eaten = _possession.Step(_voxelWorld, ref body, _creatureAgents, in intent, _stratigraphy);
        float stepMs = (float)System.Diagnostics.Stopwatch.GetElapsedTime(stepStart).TotalMilliseconds;
        _possessionStepMaxMs = System.MathF.Max(_possessionStepMaxMs, stepMs);
        _possessionStepSumMs += stepMs;
        _possessionStepCount++;
        _possessionFlapJoules += _possession.Flight.StrokeWorkJoules;
        if (eaten >= 0)
        {
            var prey = _creatureAgents[eaten];
            PossessionReply($"ate the {(CreatureSpeciesId)prey.SpeciesId} {prey.EntityId} ({prey.MassKg:F1} kg). Energy {energyBefore * 100f:F0}% -> {(1f - _creatureAgents[slot].Hunger) * 100f:F0}%, meals {_possession.State.MealsEaten}, adaptation points {_possession.State.AdaptationPoints:F1}.");
        }
        if (_possession.State.StarvedToDeath)
        {
            EndPossessionOnWorker($"the {_possession.State.Species} starved: energy 0% for {_possession.Settings.StarvationSeconds:F0} s. It is dead. No offspring of it lives (/offspring replaces the parent), so you are back in the Hero body.");
            return true;
        }
        // In the air the route stays: the search starts from a floor, and a body in mid-jump cannot jump again.
        bool onFloor = body.IsGrounded || body.InFluid;
        if (eaten >= 0 || _possession.RouteReplanRequested || (onFloor && microTick - _possessionFoodTick >= PossessionFoodSearchIntervalTicks))
        {
            // The tracked prey while reachable, else the nearest; every edge the body steers along is checked with the
            // collider, and a route the body cannot follow is replaced (CreaturePossession.PlanFood).
            _possessionFood = _possession.PlanFood(_voxelWorld, in body, _creatureAgents, _stratigraphy);
            _possessionFoodTick = microTick;
        }
        PublishPossessionView(microTick, in body);
        return true;
    }

    /// <summary>
    /// Simulation worker: the controlled body does not wait for the streamer. The streamer loads the air chunks above the
    /// terrain last, so a flying body would wait in the air (<see cref="BodyChunkResidency"/>). The collision chunks of the
    /// body that are missing load at once, as the streamer loads a chunk (at most <see cref="PossessionChunkLoadsPerTick"/>).
    /// </summary>
    private void LoadPossessedBodyChunksOnWorker(in KinematicBodyState body)
    {
        System.Span<ChunkCoord> missing = stackalloc ChunkCoord[PossessionChunkLoadsPerTick];
        int n = System.Math.Min(missing.Length, BodyChunkResidency.MissingChunks(_voxelWorld, body.Position, body.HalfExtents, missing));
        for (int i = 0; i < n; i++)
        {
            _voxelWorld.GenerateSingleChunk(_stratigraphy, _cavernGen, missing[i], _macroGeometryGen, _fluvialDrainageGraph, -256, -256);
            FinishStreamedChunkLoad(missing[i]);
        }
    }

    private PossessionView BuildPossessionView(ulong microTick, in KinematicBodyState body)
    {
        int prey = _possession.FindNearestPrey(_creatureAgents, out float preyDistance);
        return new PossessionView(true, microTick + 1, _possession.State, body, _possession.Profile, _possession.CurrentBodySize,
            _possession.AdultBodySize, _creatureAgents[_possession.State.AgentIndex].Hunger, prey, preyDistance,
            prey >= 0 ? _creatureAgents[prey].Position : SVector3.Zero, _possessionFood,
            _possessionFood.PreyIndex >= 0 ? (CreatureSpeciesId)_creatureAgents[_possessionFood.PreyIndex].SpeciesId : 0,
            _possession.Grip, _possession.ClingEnabled, _possession.CanCling, _possessionStepMaxMs,
            _possessionStepCount > 0 ? (float)(_possessionStepSumMs / _possessionStepCount) : 0f, _possessionStepCount,
            _possession.WingsFor(_creatureAgents[_possession.State.AgentIndex].MassKg), _possession.Flight, _possessionFlapJoules);
    }

    private void PublishPossessionView(ulong microTick, in KinematicBodyState body) => _publishedPossessionView.Publish(BuildPossessionView(microTick, in body));

    private void PossessionReply(string text)
    {
        GD.Print($"[MainWorld] Possession: {text}");
        _commandChat?.AddLogMessage($"[color=#a5d6a7]🦎 Possession:[/color] {text}");
    }

    /// <summary>The surface that the body holds, or why it holds none.</summary>
    private static string ClingStatusText(in PossessionView v)
    {
        SVector3 n = v.Grip.Normal;
        string surface = !v.Grip.IsHolding ? "no hold" : n.Y < 0f ? "ceiling" : "wall";
        return $"wall walking {(v.ClingEnabled ? "on" : "off")}, toe pads {(v.CanCling ? "carry the body" : "too weak for this body")}, {surface}" +
               (v.Grip.IsHolding ? $" (face normal {n.X:+0;-0;0}/{n.Y:+0;-0;0}/{n.Z:+0;-0;0})" : "") + ".";
    }

    private static string PossessionStatusText(in PossessionView v) =>
        $"{v.State.Species} gen {v.State.Generation}: size {v.BodySize:F3} (adult {v.AdultBodySize:F3}, gene {v.State.BodySizeGene:+0.000;-0.000}), growth {v.State.GrowthStage01 * 100f:F0}%, energy {(1f - v.Hunger) * 100f:F0}%, points {v.State.AdaptationPoints:F1}, meals {v.State.MealsEaten}, trot {v.Profile.TrotSpeed:F2} / sprint {v.Profile.SprintSpeed:F2} m/s, jump {v.Profile.JumpVelocity:F2} m/s, step {v.Profile.StepHeight:F2} m, box {2f * v.Profile.HalfExtents.X:F2} x {2f * v.Profile.HalfExtents.Y:F2} m.";

    /// <summary>
    /// Main thread, in _PhysicsProcess. While the player controls a creature, the keys (or the proof script) go to the
    /// creature and the Hero gets the idle intent: it stands in the world (gravity still acts; it can be hurt).
    /// </summary>
    private KinematicInput RoutePossessionIntent(KinematicInput heroIntent)
    {
        if (!_possessionFollowOn) return heroIntent;
        if (ReadFateView().State != HeroFateState.Alive)
        {
            // The Hero is wounded, dying or a spirit: the player goes back to the Hero (the fate input is the Hero's).
            if (!_possessionFateReleaseSent)
            {
                _possessionIntent.Publish(default);
                _possessionRequests.Enqueue(new PossessionRequest(PossessionRequestKind.Release));
                _commandChat?.AddLogMessage($"[color=#ffb74d]🦎 Possession ended: the Hero is {ReadFateView().State}.[/color]");
                _possessionFateReleaseSent = true;
            }
            return heroIntent;
        }
        _possessionFateReleaseSent = false;
        PossessionIntent intent;
        if (_possessionScriptedTarget is SVector3 target)
        {
            SVector3 d = target - _possessionView.Body.Position;
            var flat = new System.Numerics.Vector2(d.X, d.Z);
            bool blocked = (_possessionView.Body.IsGrounded || _possessionView.Body.InFluid) && (_possessionView.Body.HitWallX || _possessionView.Body.HitWallZ); // a player jumps (or swims up) at a wall
            intent = new PossessionIntent(flat.LengthSquared() > 0f ? System.Numerics.Vector2.Normalize(flat) : flat, blocked, false, _possessionScriptedSprint);
        }
        else
        {
            intent = new PossessionIntent(heroIntent.MoveDirection, heroIntent.Jump, heroIntent.Dive, _cameraController?.IsSprinting ?? false);
        }
        if (_possessionScriptedRelease) intent = intent with { Jump = true };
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

    /// <summary>The up direction of the controlled body: the normal of the held wall or ceiling, else world up.</summary>
    private static SVector3 PossessedBodyUp(in PossessionView v) => v.Grip.IsHolding ? v.Grip.Normal : SVector3.UnitY;

    /// <summary>The centre of the controlled body (the camera looks at it).</summary>
    private static SVector3 PossessedBodyCentre(in PossessionView v) => v.Body.Position + new SVector3(0f, 0.5f * v.Profile.BodyHeight, 0f);

    /// <summary>
    /// The camera clearance: the half diagonal of the near plane plus the near distance, so the near plane never cuts
    /// into a voxel.
    /// </summary>
    private float PossessionCameraClearance()
    {
        Camera3D cam = _cameraController.Camera;
        float halfHeight = cam.Near * Mathf.Tan(Mathf.DegToRad(cam.Fov) * 0.5f);
        Vector2 size = GetViewport().GetVisibleRect().Size;
        float aspect = size.Y > 0f ? size.X / size.Y : 1f;
        return cam.Near + Mathf.Sqrt((halfHeight * halfHeight) * (1f + (aspect * aspect)));
    }

    /// <summary>Main thread, each frame after the compass: the follow camera and the creature HUD strip.</summary>
    private void UpdatePossessionFrame()
    {
        if (_cameraController == null) return;
        bool active = _publishedPossessionView.TryRead(out PossessionView view) && view.Active;
        _possessionView = view;
        UpdatePossessedWingModel(in view); // the wings are voxels of the creature model (also removed after the possession)
        if (active != _possessionFollowOn)
        {
            _possessionFollowOn = active;
            _cameraController.SetPossessionFollow(active);
            if (!active) _possessionScriptedTarget = null;
        }
        if (!active || _voxelWorld == null) return;
        if (_selfTestPossessionFollowsFood && view.Food.PreyIndex >= 0) _possessionScriptedTarget = view.Food.NextWaypoint;
        if (_heroArm != null) _heroArm.Visible = false;
        if (_crosshairLabel != null) _crosshairLabel.Visible = false; // no Hero aim while the creature is played

        // Main thread voxel reads: the main thread is the voxel reader (VoxelWorld reader epoch, ThreadAffinityContractTests).
        // The camera looks at the body centre from behind the mouse look direction; it rises or orbits before rock.
        var s = _possession.Settings; // immutable after construction
        float h = view.Profile.BodyHeight;
        SVector3 centre = PossessedBodyCentre(in view);
        // On a wall or under a ceiling the camera height is along the held face normal: out from the wall, below the ceiling.
        SVector3 preferred = (-_cameraController.LookDirection * (h * s.CameraDistancePerBodyHeight)) + (PossessedBodyUp(in view) * (h * s.CameraHeightPerBodyHeight));
        PossessionCameraBoom.ResolveView(_voxelWorld, centre, preferred, h * s.CameraMinDistancePerBodyHeight, PossessionCameraClearance(), out SVector3 offset);
        _cameraController.SetPossessionFollowTarget(new Vector3(centre.X, centre.Y, centre.Z), view.Tick, new Vector3(offset.X, offset.Y, offset.Z));

        if (_landmarkCompassLabel != null)
        {
            string food = view.Food.PreyIndex >= 0
                ? $"Food: {view.FoodSpecies} {view.Food.PathCells} m walk"
                : view.Food.FailedPlans >= (int)_possession.Settings.RouteMaxFailedPlans ? $"No route to food ({view.Food.FailedPlans} routes failed)"
                : view.PreyIndex >= 0 ? $"No food in reach (prey {view.PreyDistance:F0} m, out of reach)" : "No prey left";
            string cling = view.State.HasWings && !view.Grip.IsHolding ? FlightHudText(in view)
                : view.Grip.IsHolding ? (view.Grip.Normal.Y < 0f ? "On the ceiling (Space lets go)" : "On a wall (Space lets go)")
                : !view.ClingEnabled ? "Climb off (/cling on)" : view.CanCling ? "Walk into a wall to climb" : "Too heavy to climb";
            _landmarkCompassLabel.Text = $"🦎 {view.State.Species} (gen {view.State.Generation}) | Energy {(1f - view.Hunger) * 100f:F0}% | Growth {view.State.GrowthStage01 * 100f:F0}% | Adaptation {view.State.AdaptationPoints:F1} pts | {food} | {cling}{(view.State.HasWings ? $" | {WingLegsHudText(in view)}" : "")} | /adapt size{(view.State.HasWings ? "" : "  /adapt wings")}  /offspring  /possess off";
        }
    }
}
