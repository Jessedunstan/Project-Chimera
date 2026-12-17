using System;
using System.Numerics;
using Chimera.Core.Ecology.Agents;
using Chimera.Core.Ecology.FoodWeb;
using Chimera.Core.Macro.Geology;
using Chimera.Core.MathEngine;
using Chimera.Core.MathEngine.Biology;
using Chimera.Core.Micro.Races;
using Chimera.Core.Physics;
using Chimera.Core.Presentation;
using Chimera.Core.Voxels;

namespace Chimera.Core.Ecology.Possession;

/// <summary>The player's movement intent for a possessed creature: direction in world X/Z, jump, dive and sprint (Shift).</summary>
public readonly record struct PossessionIntent(Vector2 MoveDirection, bool Jump, bool Dive, bool Sprint);

/// <summary>
/// The lineage data of a possessed individual: the spawn body size that the lineage gene scales, the body size gene
/// (relative: adult size = spawn size x (1 + gene)), the legal gene range of the genome, and the individual seed.
/// </summary>
public readonly record struct PossessionLineage(float SpawnBodySize, float BodySizeGene, float GeneMin, float GeneMax, ulong LineageSeed);

/// <summary>
/// The food that the controlled creature can walk to: the prey slot, the path length and the next waypoint (feet point).
/// <see cref="PreyIndex"/> is -1 when no prey is reachable inside the search box. <see cref="FailedPlans"/> counts the
/// routes that the body could not follow (no progress); at the slider limit the planner reports no route.
/// </summary>
public readonly record struct FoodRoute(int PreyIndex, int PathCells, Vector3 NextWaypoint, int FailedPlans = 0);

/// <summary>The result of one <c>/adapt</c> step.</summary>
public enum AdaptOutcome : byte
{
    Adapted = 0,
    NotPossessing = 1,
    NotEnoughPoints = 2,
    AtGeneLimit = 3,
    /// <summary>The body has this trait already (<c>/adapt wings</c> on a winged body).</summary>
    AlreadyHasTrait = 4,
}

/// <summary>The progress of the possessed individual: lineage, growth, adaptation points and food balance.</summary>
public struct PossessedCreatureState
{
    public int AgentIndex;
    public ulong EntityId;
    public CreatureSpeciesId Species;
    public float SpawnBodySize;
    public float BodySizeGene;
    public float GeneMin;
    public float GeneMax;
    public ulong LineageSeed;
    /// <summary>0 = hatchling, 1 = adult.</summary>
    public float GrowthStage01;
    public float AdaptationPoints;
    /// <summary>Hunger removed by meals (the "consumed" part of the caloric intake ratio).</summary>
    public float FoodEaten;
    /// <summary>Hunger added by the metabolism (the "required" part of the caloric intake ratio).</summary>
    public float FoodBurned;
    public int MealsEaten;
    /// <summary>1 = the individual that the player possessed first; +1 for each <c>/offspring</c>.</summary>
    public uint Generation;
    public float SurvivedSeconds;
    /// <summary>Seconds in a row at zero energy (hunger 100%).</summary>
    public float StarvingSeconds;
    /// <summary>True after the creature starved: the agent is dead and the caller ends the possession.</summary>
    public bool StarvedToDeath;
    /// <summary>The body colour that its own player sees (camouflage changes only what other creatures see).</summary>
    public Vector3 TrueColorRgb;
    /// <summary>
    /// The forelimbs are wings (<c>/adapt wings</c>). It mirrors the wing trait of the agent's genome (<see cref="CreatureAgent.Traits"/>):
    /// <see cref="CreaturePossession.Begin"/> reads it, each step and <see cref="CreaturePossession.Release"/> write it back,
    /// and an offspring draws it from the genome (<see cref="CreaturePossession.BecomeOffspring"/>).
    /// </summary>
    public bool HasWings;
}

/// <summary>
/// The player controls one creature of the creature agent array. While active, the player intent drives the creature
/// body through the creature's own limits (<see cref="CreatureLocomotionProfile"/>) and the same voxel collider as
/// every body (<see cref="AabbVoxelCollider"/>); the caller does not run the creature AI for the controlled slot
/// (<see cref="Controls"/>). The needs are the agent's own <see cref="CreatureAgent.Hunger"/>; the creature eats prey of
/// the food web (<see cref="IsPrey"/>), grows, earns adaptation points, spends them on its lineage body size gene, and
/// passes the gene to an offspring through <see cref="MetabolismMath.CalculateNextGenerationSize"/>.
/// One owner thread (the simulation worker). <see cref="Step"/> allocates nothing.
/// </summary>
public sealed class CreaturePossession
{
    private const float Dt = AabbVoxelCollider.Dt;
    private const float SecondsPerMinute = 60.0f;
    private const float KleiberExponent = 0.75f; // metabolic rate ∝ mass^0.75 (Kleiber 1932), as AbstractCreature
    private const float HeadingMinSpeedSq = 1e-4f;
    private const ulong OffspringSalt = 0x4F4646535052494EUL; // "OFFSPRIN": the offspring mutation seed stream
    private const int MaxFoodTargets = 64;     // buffer capacity: prey candidates of one food search
    private const int FoodSearchMaxNodes = 8192; // buffer capacity: cells one food search visits
    private const int MaxProbeReplans = 8;       // budget: searches again in one plan after a probed edge fails
    private const int MaxProbedEdges = 32;       // budget: the route edges checked with the collider in one plan
    private const int ChainedProbeEdges = 2;     // budget: the edges after the waypoint followed from the real arrival state
    private const float ProbeCentreRadius = 0.15f; // m: the body stands at the centre of its cell
    private const int ProbeCacheCapacity = 128;  // buffer capacity: route edges that passed the collider check
    private const int ProbeSettleTicks = 20;     // idle collider ticks that put a probe body on the floor of a node
    private const float ProbeArriveBelowFloor = 0.5f; // the feet at the node floor, or up to the node cell (a swimmer floats there)
    private const float ProbeArriveAboveFloor = 0.5f;

    private readonly CreaturePossessionSettings _s;
    private readonly SmallBodyPathSearch _foodSearch;
    private PossessedCreatureState _state;
    private PossessedCreatureState _lastReleased;
    private bool _active;

    // The food route that the player follows (PlanFood) and its no-progress guard (Step).
    private FoodRoute _route = new(-1, 0, Vector3.Zero);
    private Vector3 _routeFrom, _routeEdgeTo; // the first edge of the route (path nodes 0 and 1)
    private bool _routeHasEdge;
    private int _routeBestCells = int.MaxValue;
    private float _routeStuckSeconds;
    private int _failedPlans;
    private bool _replanRequested;
    private bool _lastSprint; // the player's last gait: the route probe moves with it
    private readonly (int X, int Y, int Z, int Nx, int Ny, int Nz)[] _passedEdges = new (int, int, int, int, int, int)[ProbeCacheCapacity];
    private int _passedCount, _passedNext;
    private Vector3 _passedHalfExtents; // the body box and gait the cached edges were checked with
    private bool _passedSprint;

    // Flight (CreatureFlight): the result of the last tick.
    private FlightTick _flight;

    // Wall and ceiling walking (SurfaceCling).
    private SurfaceGrip _grip = SurfaceGrip.None;
    private Vector3 _gripHalfExtents; // the body box of the last step (the model stands on the held face)
    private bool _canCling;

    public CreaturePossession(in CreaturePossessionSettings settings)
    {
        _s = settings;
        _foodSearch = new SmallBodyPathSearch((int)MathF.Ceiling(settings.FoodSearchRadiusMeters), (int)MathF.Ceiling(settings.FoodSearchHeightMeters), FoodSearchMaxNodes);
        _state.AgentIndex = -1;
        _lastReleased.AgentIndex = -1;
    }

    public bool IsActive => _active;

    /// <summary>The player (or <c>/cling off</c>) can switch wall and ceiling walking off; on by default.</summary>
    public bool ClingEnabled { get; set; } = true;

    /// <summary>The surface that the controlled body holds (no hold: <see cref="SurfaceGrip.IsHolding"/> is false).</summary>
    public SurfaceGrip Grip => _grip;

    /// <summary>The toe pads of the body carry its weight now (<see cref="SurfaceCling.CanCling"/>), from the last step.</summary>
    public bool CanCling => _canCling;
    public ref readonly PossessedCreatureState State => ref _state;

    /// <summary>What the wings did in the last step (<see cref="FlightMode.None"/>: the walk step moved the body).</summary>
    public FlightTick Flight => _flight;

    /// <summary>The wings of the controlled body now, for its current mass (the agent's <see cref="CreatureAgent.MassKg"/>).</summary>
    public WingProfile WingsFor(float massKg) => WingProfile.For(Profile.BodyHeight, massKg, Profile.Gravity, in _s);
    public CreaturePossessionSettings Settings => _s;

    /// <summary>True when the player controls this slot: the caller must not run the creature AI for it.</summary>
    public bool Controls(int agentIndex) => _active && _state.AgentIndex == agentIndex;

    /// <summary>Adult body size of the lineage: spawn size x (1 + gene), inside the legal body size range.</summary>
    public float AdultBodySize => Math.Clamp(_state.SpawnBodySize * (1.0f + _state.BodySizeGene), _s.BodySizeMin, _s.BodySizeMax);

    /// <summary>Body size now: from the hatchling fraction to the adult size with the growth stage.</summary>
    public float CurrentBodySize
    {
        get
        {
            float fraction = _s.HatchlingSizeFraction + ((1.0f - _s.HatchlingSizeFraction) * Math.Clamp(_state.GrowthStage01, 0.0f, 1.0f));
            return Math.Clamp(AdultBodySize * fraction, _s.BodySizeMin, _s.BodySizeMax);
        }
    }

    public CreatureLocomotionProfile Profile => CreatureLocomotionProfile.For(CreatureSpeciesCatalog.GetRecord(_state.Species), CurrentBodySize, in _s);

    /// <summary>
    /// Takes control of the agent in slot <paramref name="agentIndex"/>. An existing creature is an adult (growth 1),
    /// generation 1. If the player released this same individual before, its progress comes back.
    /// <paramref name="trueColorRgb"/> is the body colour without camouflage (the player sees its own body clearly).
    /// </summary>
    public void Begin(int agentIndex, in CreatureAgent agent, in PossessionLineage lineage, Vector3 trueColorRgb)
    {
        if (_lastReleased.AgentIndex == agentIndex && _lastReleased.EntityId == agent.EntityId)
        {
            _state = _lastReleased;
        }
        else
        {
            _state = new PossessedCreatureState
            {
                AgentIndex = agentIndex,
                EntityId = agent.EntityId,
                Species = (CreatureSpeciesId)agent.SpeciesId,
                SpawnBodySize = lineage.SpawnBodySize,
                BodySizeGene = Math.Clamp(lineage.BodySizeGene, lineage.GeneMin, lineage.GeneMax),
                GeneMin = lineage.GeneMin,
                GeneMax = lineage.GeneMax,
                LineageSeed = lineage.LineageSeed,
                GrowthStage01 = 1.0f,
                Generation = 1,
                TrueColorRgb = trueColorRgb,
            };
        }
        _state.HasWings = (agent.Traits & CreatureGenomeTraits.Wings) != 0; // the genome of the individual has the trait
        _active = true;
        _grip = SurfaceGrip.None;
        _flight = default;
        CreatureLocomotionProfile profile = Profile;
        _canCling = CanClingNow(agent.MassKg, profile.HalfExtents, in profile);
        ResetRoute();
    }

    /// <summary>True when the guard failed the route edge: the caller plans the food route again now.</summary>
    public bool RouteReplanRequested => _replanRequested;

    /// <summary>The food route from the last <see cref="PlanFood"/>.</summary>
    public FoodRoute Route => _route;

    private void ResetRoute()
    {
        _passedCount = 0;
        _passedNext = 0;
        _foodSearch.ClearFailedEdges();
        _route = new FoodRoute(-1, 0, Vector3.Zero);
        _routeHasEdge = false;
        _routeBestCells = int.MaxValue;
        _routeStuckSeconds = 0.0f;
        _failedPlans = 0;
        _replanRequested = false;
    }

    /// <summary>
    /// Gives the creature back to its AI. The progress stays for a later <see cref="Begin"/> of the same individual. With
    /// <paramref name="agents"/>, the traits of the body go into the agent's genome first (a trait bought in this tick).
    /// </summary>
    public void Release(Span<CreatureAgent> agents = default)
    {
        if (!_active) return;
        if (_state.AgentIndex >= 0 && _state.AgentIndex < agents.Length) WriteGenome(ref agents[_state.AgentIndex]);
        _lastReleased = _state;
        _active = false;
        _grip = SurfaceGrip.None;
    }

    /// <summary>The wing trait of the controlled body goes into the agent's genome (<see cref="CreatureAgent.Traits"/>).</summary>
    private void WriteGenome(ref CreatureAgent agent) =>
        agent.Traits = _state.HasWings ? agent.Traits | CreatureGenomeTraits.Wings : agent.Traits & ~CreatureGenomeTraits.Wings;

    /// <summary>
    /// The toe pads, and with wings also the folded wing hands (<see cref="WingProfile.GripAreaM2"/>), carry the body and
    /// the wing weight (<see cref="WingProfile.MassKg"/>).
    /// </summary>
    private bool CanClingNow(float bodyMassKg, Vector3 halfExtents, in CreatureLocomotionProfile profile)
    {
        if (!_state.HasWings) return SurfaceCling.CanCling(bodyMassKg, halfExtents, profile.Gravity, _s.ClingAdhesionPascals);
        WingProfile wing = WingProfile.For(profile.BodyHeight, bodyMassKg, profile.Gravity, in _s);
        return SurfaceCling.CanCling(wing.MassKg, halfExtents, profile.Gravity, _s.ClingAdhesionPascals, wing.GripAreaM2);
    }

    /// <summary>
    /// One 60 Hz tick of the controlled creature: body size and collision box, movement, metabolism, growth, points and
    /// eating. Returns the slot of the eaten prey, or -1. Zero heap allocation.
    /// Movement: on the floor and in the air the collider step. With wall walking on and toe pads that carry the weight,
    /// a walk into a wall (on the main key axis) takes hold of it, and a walk off a drop deeper than the step height holds
    /// the drop face; on a wall or a ceiling <see cref="SurfaceCling.Step"/> moves the body. Jump (Space) lets go.
    /// While a chunk under the body is not resident (<see cref="BodyChunkResidency"/>) the creature waits: the body state,
    /// the needs and the growth stay as they are until the chunk loads.
    /// </summary>
    public int Step(IVoxelVolume world, ref KinematicBodyState body, Span<CreatureAgent> agents, in PossessionIntent intent, GeologicalStratigraphyGenerator? stratigraphy = null)
    {
        if (!_active || _state.AgentIndex < 0 || _state.AgentIndex >= agents.Length) return -1;
        WriteGenome(ref agents[_state.AgentIndex]);
        if (BodyChunkResidency.MustWait(world, in body))
        {
            _flight = _flight with { StrokeWorkJoules = 0.0f }; // no flap work while it waits
            return -1;
        }
        ref CreatureAgent self = ref agents[_state.AgentIndex];

        CreatureLocomotionProfile profile = Profile;
        TryResizeBody(world, ref body, profile.HalfExtents, stratigraphy);
        Move(world, ref body, in profile, self.MassKg, self.Hunger < 1.0f, in intent, stratigraphy);
        self.Position = body.Position;
        if (intent.MoveDirection.LengthSquared() > 0.0f) _lastSprint = intent.Sprint;
        if (!_grip.IsHolding) GuardRouteProgress(in intent); // the food route does not climb: no route progress on a wall
        float horizontalSq = (body.Velocity.X * body.Velocity.X) + (body.Velocity.Z * body.Velocity.Z);
        if (horizontalSq > HeadingMinSpeedSq) self.HeadingRadians = MathF.Atan2(body.Velocity.X, body.Velocity.Z);

        // Metabolism: the burn grows with size^0.75 and with the activity (speed / sprint speed; a climb counts too).
        float speedSq = _grip.IsHolding ? body.Velocity.LengthSquared() : horizontalSq;
        float activity = profile.SprintSpeed > 0.0f ? MathF.Min(1.0f, MathF.Sqrt(speedSq) / profile.SprintSpeed) : 0.0f;
        float hungerBefore = self.Hunger;
        self.Hunger = MathF.Min(1.0f, self.Hunger + (_s.HungerPerSecond * MathF.Pow(CurrentBodySize, KleiberExponent) * (1.0f + activity) * Dt));
        // A flap costs food energy: the stroke work over the energy that a full stomach holds for this body mass.
        if (_flight.StrokeWorkJoules > 0.0f && _s.FlightEnergyJoulesPerKg > 0.0f)
        {
            self.Hunger = MathF.Min(1.0f, self.Hunger + (_flight.StrokeWorkJoules / (MathF.Max(self.MassKg, float.Epsilon) * _s.FlightEnergyJoulesPerKg)));
        }
        _state.FoodBurned += self.Hunger - hungerBefore;

        if (self.Hunger < 1.0f)
        {
            _state.SurvivedSeconds += Dt;
            _state.AdaptationPoints += _s.PointsPerSurvivedMinute * Dt / SecondsPerMinute;
            _state.StarvingSeconds = 0.0f;
        }
        else
        {
            // Zero energy: after the starvation time the creature dies.
            _state.StarvingSeconds += Dt;
            if (_state.StarvingSeconds >= _s.StarvationSeconds)
            {
                self.IsAlive = false;
                _state.StarvedToDeath = true;
                return -1;
            }
        }
        if (self.Hunger <= _s.GrowthMaxHunger && _state.GrowthStage01 < 1.0f && _s.GrowthSecondsToAdult > 0.0f)
        {
            _state.GrowthStage01 = MathF.Min(1.0f, _state.GrowthStage01 + (Dt / _s.GrowthSecondsToAdult));
        }

        int eaten = TryEat(agents, ref self, profile.BodyHeight);
        self.BodySizeSlider = CurrentBodySize;
        if (eaten >= 0) ResetRoute(); // a new place: every edge may be tried again
        return eaten;
    }

    /// <summary>
    /// The player move of one tick: on a held wall or ceiling the cling step; a winged body in the air the flight step
    /// (Space flaps while the creature has food energy, the crouch key folds the wings); else the collider step (see <see cref="Step"/>).
    /// </summary>
    private void Move(IVoxelVolume world, ref KinematicBodyState body, in CreatureLocomotionProfile profile, float massKg, bool hasEnergy, in PossessionIntent intent, GeologicalStratigraphyGenerator? stratigraphy)
    {
        bool wasFlying = _flight.Mode != FlightMode.None;
        _flight = default;
        _canCling = CanClingNow(massKg, body.HalfExtents, in profile);
        _gripHalfExtents = body.HalfExtents;
        bool cling = ClingEnabled && _canCling && !intent.Jump;
        float reach = profile.BodyHeight * _s.GripReachPerBodyHeight;
        if (_grip.IsHolding)
        {
            if (cling)
            {
                float speed = (intent.Sprint ? profile.SprintSpeed : profile.TrotSpeed) * _s.ClimbSpeedPerGaitSpeed;
                SurfaceCling.Step(world, ref body, ref _grip, intent.MoveDirection, speed, reach);
                return;
            }
            SurfaceCling.Release(ref body, ref _grip); // Space, /cling off, or a body too heavy for its toe pads
        }

        if (_state.HasWings)
        {
            WingProfile wing = WingProfile.For(profile.BodyHeight, massKg, profile.Gravity, in _s);
            // The wings open after Space, in flight, or over a drop deeper than a step (not for a step down or a slip on a slope).
            bool opens = wasFlying || intent.Jump || !SurfaceCling.FloorWithin(world, in body, profile.StepHeight);
            if (opens && CreatureFlight.CanFlyNow(world, in body, in wing))
            {
                _flight = CreatureFlight.Step(world, ref body, in wing, intent.MoveDirection, intent.Jump && hasEnergy, intent.Dive, profile.StepHeight, stratigraphy);
                return;
            }
        }

        KinematicBodyState before = body;
        MoveBody(world, ref body, in profile, massKg, intent.MoveDirection, intent.Jump, intent.Dive, intent.Sprint, stratigraphy);
        Vector2 d = intent.MoveDirection;
        if (!cling || !before.IsGrounded || body.InFluid || d.LengthSquared() == 0.0f) return;
        bool alongX = MathF.Abs(d.X) >= MathF.Abs(d.Y);
        if (alongX ? body.HitWallX : body.HitWallZ)
        {
            // Inside corner: the wall on the main key axis stopped the walk (higher than the step-up).
            var normal = alongX ? new Vector3(-MathF.Sign(d.X), 0.0f, 0.0f) : new Vector3(0.0f, 0.0f, -MathF.Sign(d.Y));
            SurfaceCling.TryGrab(world, ref body, ref _grip, normal, reach);
        }
        else if (!body.IsGrounded && !SurfaceCling.FloorWithin(world, in body, profile.StepHeight))
        {
            // Outside corner: the floor ended under the feet over a drop deeper than a step: hold the drop face.
            SurfaceCling.TryGrabOverEdge(world, ref body, ref _grip, body.Position - before.Position, reach);
        }
    }

    /// <summary>The one collider move of the controlled body (the player step and the route probe use it).</summary>
    private static void MoveBody(IVoxelVolume world, ref KinematicBodyState body, in CreatureLocomotionProfile profile, float massKg,
        Vector2 direction, bool jump, bool dive, bool sprint, GeologicalStratigraphyGenerator? stratigraphy)
    {
        float speed = sprint ? profile.SprintSpeed : profile.TrotSpeed;
        var input = new KinematicInput(direction, jump, dive, speed, profile.JumpVelocity, profile.Gravity);
        AabbVoxelCollider.Step(world, ref body, in input, stratigraphy, bodyDryMassKg: massKg, stepHeight: profile.StepHeight);
    }

    /// <summary>
    /// No-progress guard: while the player walks, the route to the prey must get shorter (in cells). If it does not for
    /// the slider time, the first route edge counts as failed and the caller plans again (<see cref="RouteReplanRequested"/>).
    /// </summary>
    private void GuardRouteProgress(in PossessionIntent intent)
    {
        if (!_routeHasEdge || intent.MoveDirection.LengthSquared() == 0.0f) return;
        _routeStuckSeconds += Dt;
        if (_routeStuckSeconds < _s.RouteStuckSeconds) return;
        _foodSearch.FailEdge(_routeFrom, _routeEdgeTo);
        _failedPlans++;
        _replanRequested = true;
        _routeHasEdge = false;
        _routeBestCells = int.MaxValue; // the route around is longer: count progress from it
        _routeStuckSeconds = 0.0f;
    }

    /// <summary>
    /// The food web rule: a predator (secondary consumer or apex predator) eats a live, lower-level consumer that is
    /// not a pawn. In the TEST SEED world the cavern lizards hunt the Green Lizard and the Batfly in the same way.
    /// </summary>
    public static bool IsPrey(in CreatureAgent predator, in CreatureAgent prey)
    {
        bool predatorHunts = predator.Trophic == TrophicLevel.SecondaryConsumer || predator.Trophic == TrophicLevel.ApexPredator;
        bool preyIsConsumer = prey.Trophic == TrophicLevel.PrimaryConsumer || prey.Trophic == TrophicLevel.SecondaryConsumer;
        return predatorHunts && preyIsConsumer && prey.Trophic < predator.Trophic &&
               prey.IsAlive && !prey.IsPawn && prey.EntityId != predator.EntityId;
    }

    /// <summary>The nearest live prey of the controlled creature, or -1. Zero heap allocation.</summary>
    public int FindNearestPrey(ReadOnlySpan<CreatureAgent> agents, out float distance)
    {
        distance = float.MaxValue;
        if (!_active || _state.AgentIndex < 0 || _state.AgentIndex >= agents.Length) return -1;
        ref readonly CreatureAgent self = ref agents[_state.AgentIndex];
        int best = -1;
        for (int i = 0; i < agents.Length; i++)
        {
            if (i == _state.AgentIndex || !IsPrey(in self, in agents[i])) continue;
            float d = Vector3.Distance(self.Position, agents[i].Position);
            if (d < distance)
            {
                distance = d;
                best = i;
            }
        }
        return best;
    }

    /// <summary>
    /// The nearest prey (by path) that the controlled body can walk, climb or swim to, with the creature's own body
    /// height and climb (step-up or jump apex, whole cells). The goal is a cell in bite reach of the prey, so a prey on a
    /// low ledge counts. Zero heap allocation.
    /// </summary>
    public FoodRoute FindFood(IVoxelVolume world, in KinematicBodyState body, ReadOnlySpan<CreatureAgent> agents, GeologicalStratigraphyGenerator? stratigraphy = null)
    {
        if (!_active || _state.AgentIndex < 0 || _state.AgentIndex >= agents.Length) return new FoodRoute(-1, 0, body.Position);
        ref readonly CreatureAgent self = ref agents[_state.AgentIndex];
        Span<Vector3> targets = stackalloc Vector3[MaxFoodTargets];
        Span<int> slots = stackalloc int[MaxFoodTargets];
        int n = 0;
        for (int i = 0; i < agents.Length && n < MaxFoodTargets; i++)
        {
            if (i == _state.AgentIndex || !IsPrey(in self, in agents[i])) continue;
            targets[n] = agents[i].Position;
            slots[n++] = i;
        }
        return SearchFood(world, in body, targets[..n], slots[..n], stratigraphy);
    }

    /// <summary>The route to one prey slot (for a report of each prey), or PreyIndex -1. Zero heap allocation.</summary>
    public FoodRoute FindRouteTo(IVoxelVolume world, in KinematicBodyState body, ReadOnlySpan<CreatureAgent> agents, int preySlot, GeologicalStratigraphyGenerator? stratigraphy = null)
    {
        if (!_active || preySlot < 0 || preySlot >= agents.Length) return new FoodRoute(-1, 0, body.Position);
        Span<Vector3> target = stackalloc Vector3[1] { agents[preySlot].Position };
        Span<int> slot = stackalloc int[1] { preySlot };
        return SearchFood(world, in body, target, slot, stratigraphy);
    }

    /// <summary>
    /// The food route that the player follows: the tracked prey while it is reachable, else the nearest reachable prey.
    /// The route agrees with the collider: the real body is stepped from where it stands to the next waypoint, and the
    /// next route edges are stepped from their nodes, with the same collider move and the player's jump rule (jump at a
    /// wall). A failed edge is left out and the route is searched again. After the slider number of routes that the
    /// body could not follow, the result is "no route" (<see cref="FoodRoute.FailedPlans"/>). Zero heap allocation.
    /// </summary>
    public FoodRoute PlanFood(IVoxelVolume world, in KinematicBodyState body, ReadOnlySpan<CreatureAgent> agents, GeologicalStratigraphyGenerator? stratigraphy = null)
    {
        _replanRequested = false;
        if (!_active || _state.AgentIndex < 0 || _state.AgentIndex >= agents.Length) return _route = new FoodRoute(-1, 0, body.Position);
        if (_failedPlans >= (int)_s.RouteMaxFailedPlans) return _route = new FoodRoute(-1, 0, body.Position, _failedPlans);

        ref readonly CreatureAgent self = ref agents[_state.AgentIndex];
        for (int attempt = 0; attempt <= MaxProbeReplans; attempt++)
        {
            int tracked = _route.PreyIndex;
            FoodRoute r = tracked >= 0 && tracked < agents.Length && IsPrey(in self, in agents[tracked])
                ? FindRouteTo(world, in body, agents, tracked, stratigraphy)
                : new FoodRoute(-1, 0, body.Position);
            if (r.PreyIndex < 0) r = FindFood(world, in body, agents, stratigraphy);
            if (r.PreyIndex < 0) break;
            int steer = ProbeRouteStart(world, in body, self.MassKg, stratigraphy);
            if (steer < 0) continue; // a failed edge is now left out

            ReadOnlySpan<Vector3> path = _foodSearch.Path;
            if (r.PreyIndex != _route.PreyIndex) _routeBestCells = int.MaxValue;
            if (r.PathCells < _routeBestCells)
            {
                _routeBestCells = r.PathCells;
                _routeStuckSeconds = 0.0f;
            }
            _routeHasEdge = path.Length > 1;
            if (_routeHasEdge)
            {
                _routeFrom = path[0];
                _routeEdgeTo = path[1];
            }
            if (_routeHasEdge) r = r with { NextWaypoint = path[steer] };
            return _route = r with { FailedPlans = _failedPlans };
        }
        _routeHasEdge = false;
        return _route = new FoodRoute(-1, 0, body.Position, _failedPlans);
    }

    /// <summary>
    /// Steps a copy of the body with the collider along the last path: from the body to the waypoint that the player
    /// steers to (or, when that fails from where the body stands, first to the centre of its cell), then the next edges
    /// from the state the body really arrives in, then every later edge from its node, up to the budget. Returns the
    /// path index to steer to, or -1 after it marks the first edge that fails.
    /// </summary>
    private int ProbeRouteStart(IVoxelVolume world, in KinematicBodyState body, float massKg, GeologicalStratigraphyGenerator? stratigraphy)
    {
        ReadOnlySpan<Vector3> path = _foodSearch.Path;
        ReadOnlySpan<float> floor = _foodSearch.PathFloor;
        if (path.Length < 2) return 0; // the prey is in bite reach from here
        CreatureLocomotionProfile profile = Profile;
        int ahead = LookAhead(path);
        int steer = ahead;
        KinematicBodyState b = body;
        if (!ProbeSegment(world, ref b, path[ahead], floor[ahead], false, in profile, massKg, _lastSprint, stratigraphy))
        {
            b = body;
            if (!ProbeSegment(world, ref b, path[0], floor[0], true, in profile, massKg, _lastSprint, stratigraphy) ||
                !ProbeSegment(world, ref b, path[ahead], floor[ahead], false, in profile, massKg, _lastSprint, stratigraphy))
            {
                _foodSearch.FailEdge(path[0], path[1]);
                return -1;
            }
            steer = 0; // the way on starts at the cell centre
        }

        // The next edges from the state the body really arrives in, as the player follows the route.
        int chainEnd = Math.Min(ahead + ChainedProbeEdges, path.Length - 1);
        for (int k = ahead; k < chainEnd; k++)
        {
            if (!ProbeSegment(world, ref b, path[k + 1], floor[k + 1], false, in profile, massKg, _lastSprint, stratigraphy))
            {
                _foodSearch.FailEdge(path[k], path[k + 1]);
                return -1;
            }
        }
        // Every later edge (up to the budget) from its node: a route must not lead into a place the body cannot leave.
        if (_passedHalfExtents != body.HalfExtents || _passedSprint != _lastSprint)
        {
            _passedCount = 0;
            _passedNext = 0;
            _passedHalfExtents = body.HalfExtents;
            _passedSprint = _lastSprint;
        }
        int last = Math.Min(ahead + MaxProbedEdges, path.Length - 1);
        for (int k = chainEnd; k < last; k++)
        {
            var edge = EdgeKey(path[k], path[k + 1]);
            if (EdgePassed(edge)) continue;
            KinematicBodyState start = BodyAtNode(world, path[k], body.HalfExtents, in profile, massKg, stratigraphy);
            if (!ProbeSegment(world, ref start, path[k + 1], floor[k + 1], false, in profile, massKg, _lastSprint, stratigraphy))
            {
                _foodSearch.FailEdge(path[k], path[k + 1]);
                return -1;
            }
            _passedEdges[_passedNext] = edge;
            _passedNext = (_passedNext + 1) % ProbeCacheCapacity;
            _passedCount = Math.Min(_passedCount + 1, ProbeCacheCapacity);
        }
        return steer;
    }

    private static (int, int, int, int, int, int) EdgeKey(Vector3 from, Vector3 to) =>
        ((int)MathF.Floor(from.X), (int)MathF.Round(from.Y), (int)MathF.Floor(from.Z), (int)MathF.Floor(to.X), (int)MathF.Round(to.Y), (int)MathF.Floor(to.Z));

    private bool EdgePassed((int, int, int, int, int, int) edge)
    {
        for (int i = 0; i < _passedCount; i++)
        {
            if (_passedEdges[i] == edge) return true;
        }
        return false;
    }

    /// <summary>A body that stands on the floor of a path node: dropped from the node cell and settled by the collider.</summary>
    private static KinematicBodyState BodyAtNode(IVoxelVolume world, Vector3 node, Vector3 halfExtents, in CreatureLocomotionProfile profile, float massKg, GeologicalStratigraphyGenerator? stratigraphy)
    {
        var b = new KinematicBodyState(node, halfExtents);
        for (int t = 0; t < ProbeSettleTicks && !(b.IsGrounded || b.InFluid); t++)
        {
            MoveBody(world, ref b, in profile, massKg, Vector2.Zero, false, false, false, stratigraphy);
        }
        return b;
    }

    /// <summary>
    /// The player's way to a node (in the player's last gait): walk straight at it, jump when grounded (or swimming)
    /// against a wall. True when the body centre stands in the node column on the node floor (or, with
    /// <paramref name="toCentre"/>, at the column centre) within the time a trot and a few jumps take. The body state
    /// is left where the walk ends.
    /// </summary>
    private static bool ProbeSegment(IVoxelVolume world, ref KinematicBodyState b, Vector3 node, float nodeFloor, bool toCentre, in CreatureLocomotionProfile profile, float massKg, bool sprint, GeologicalStratigraphyGenerator? stratigraphy)
    {
        int tx = (int)MathF.Floor(node.X), tz = (int)MathF.Floor(node.Z);
        float distance = new Vector2(node.X - b.Position.X, node.Z - b.Position.Z).Length();
        float airSeconds = profile.Gravity > 0.0f ? 2.0f * profile.JumpVelocity / profile.Gravity : 0.0f;
        float seconds = ((distance + 1.0f) / MathF.Max(profile.TrotSpeed, 0.1f)) + (3.0f * airSeconds);
        int ticks = (int)MathF.Ceiling(seconds / Dt);
        for (int t = 0; t <= ticks; t++)
        {
            bool supported = b.IsGrounded || b.InFluid;
            var d = new Vector2(node.X - b.Position.X, node.Z - b.Position.Z);
            bool arrived = toCentre
                ? d.LengthSquared() <= ProbeCentreRadius * ProbeCentreRadius
                : (int)MathF.Floor(b.Position.X) == tx && (int)MathF.Floor(b.Position.Z) == tz &&
                  b.Position.Y >= nodeFloor - ProbeArriveBelowFloor && b.Position.Y <= MathF.Max(nodeFloor + ProbeArriveAboveFloor, node.Y);
            if (supported && arrived) return true;
            Vector2 dir = d.LengthSquared() > 1e-6f ? Vector2.Normalize(d) : Vector2.Zero;
            bool jump = supported && (b.HitWallX || b.HitWallZ);
            MoveBody(world, ref b, in profile, massKg, dir, jump, false, sprint, stratigraphy);
        }
        return false;
    }

    /// <summary>
    /// The waypoint index the player steers to: up to three cells ahead on level ground; at a step up or down only the
    /// next cell (a straight line over the edge would cut the corner and could drop the body into a pit beside the route).
    /// </summary>
    private static int LookAhead(ReadOnlySpan<Vector3> path)
    {
        int ahead = Math.Min(1, path.Length - 1);
        while (ahead < 3 && ahead + 1 < path.Length && path[ahead + 1].Y == path[0].Y && path[ahead].Y == path[0].Y) ahead++;
        return ahead;
    }

    private FoodRoute SearchFood(IVoxelVolume world, in KinematicBodyState body, ReadOnlySpan<Vector3> targets, ReadOnlySpan<int> slots, GeologicalStratigraphyGenerator? stratigraphy)
    {
        CreatureLocomotionProfile profile = Profile;
        // The apex of the collider's discrete jump (60 Hz, gravity before the move): v^2 / 2g less half a tick of rise.
        float jumpApex = profile.Gravity > 0.0f
            ? MathF.Max(0.0f, (profile.JumpVelocity * profile.JumpVelocity / (2.0f * profile.Gravity)) - (0.5f * profile.JumpVelocity * AabbVoxelCollider.Dt))
            : 0.0f;
        int hit = _foodSearch.Search(world, body.Position, body.HalfExtents, profile.StepHeight, jumpApex, targets, profile.BodyHeight * _s.BiteReachPerBodyHeight, stratigraphy);
        if (hit < 0) return new FoodRoute(-1, 0, body.Position);
        ReadOnlySpan<Vector3> path = _foodSearch.Path;
        Vector3 next = path.Length > 1 ? path[LookAhead(path)] : targets[hit];
        return new FoodRoute(slots[hit], _foodSearch.PathCells, next);
    }

    /// <summary>
    /// The player sees its own creature clearly: its render state is opaque with its true colours. The camouflage value
    /// of the agent (what other creatures perceive) does not change. Zero heap allocation.
    /// </summary>
    public void ApplyOwnerView(Span<PawnRenderState> pawns, int count)
    {
        if (!_active) return;
        for (int i = 0; i < count && i < pawns.Length; i++)
        {
            if (pawns[i].EntityId != _state.EntityId) continue;
            Vector3 c = _state.TrueColorRgb;
            pawns[i] = pawns[i] with { BaseColor = new Vector4(c.X, c.Y, c.Z, 1.0f) };
            if (_grip.IsHolding)
            {
                // On a wall or a ceiling the model turns its feet to the held face.
                pawns[i] = pawns[i] with
                {
                    Position = SurfaceCling.ModelFeet(pawns[i].Position, _gripHalfExtents, _grip.Normal),
                    RotationEuler = SurfaceCling.ModelEulerYxz(in _grip),
                };
            }
            return;
        }
    }

    /// <summary>
    /// Spends adaptation points on one step of the lineage body size gene (+1 larger, -1 smaller), inside the legal gene
    /// range of the genome.
    /// </summary>
    public AdaptOutcome TryAdaptBodySize(int direction)
    {
        if (!_active) return AdaptOutcome.NotPossessing;
        if (_state.AdaptationPoints < _s.AdaptCostPoints) return AdaptOutcome.NotEnoughPoints;
        float next = Math.Clamp(_state.BodySizeGene + (MathF.Sign(direction) * _s.AdaptGeneStep), _state.GeneMin, _state.GeneMax);
        if (next == _state.BodySizeGene) return AdaptOutcome.AtGeneLimit;
        _state.BodySizeGene = next;
        _state.AdaptationPoints -= _s.AdaptCostPoints;
        return AdaptOutcome.Adapted;
    }

    /// <summary>
    /// Spends the wing adaptation points: the forelimbs become wings (<see cref="PossessedCreatureState.HasWings"/>). The
    /// walk gait stays. Whether the wings lift the body is the weight rule of <see cref="WingProfile.CanTakeOff"/>.
    /// </summary>
    public AdaptOutcome TryAdaptWings()
    {
        if (!_active) return AdaptOutcome.NotPossessing;
        if (_state.HasWings) return AdaptOutcome.AlreadyHasTrait;
        if (_state.AdaptationPoints < _s.WingAdaptCostPoints) return AdaptOutcome.NotEnoughPoints;
        _state.HasWings = true;
        _state.AdaptationPoints -= _s.WingAdaptCostPoints;
        return AdaptOutcome.Adapted;
    }

    /// <summary>Debug override (Command Chat <c>/fly on|off</c>): gives or takes the wings without adaptation points.</summary>
    public void SetWingsForDebug(bool hasWings)
    {
        if (_active) _state.HasWings = hasWings;
    }

    /// <summary>
    /// The player continues as a hatchling of the controlled creature in the same slot. The child's adult body size comes
    /// from the generational size loop (<see cref="MetabolismMath.CalculateNextGenerationSize"/>): the parent's adult
    /// size (with its adapted gene), the parent's caloric intake ratio (food eaten / food burned) and a mutation drawn
    /// from the world seed, the lineage seed and the generation. The child gene stays inside the legal gene range.
    /// Unspent adaptation points stay with the player. The child's genome traits are drawn from the parent's genome
    /// (<see cref="CreatureAgent.Traits"/>): every trait passes, so the child of a winged parent has wings by its genome and
    /// keeps them under its AI after the player leaves it.
    /// </summary>
    public bool BecomeOffspring(ref CreatureAgent agent, ulong worldSeed)
    {
        if (!_active) return false;
        WriteGenome(ref agent);                       // the parent's genome
        agent.Traits = InheritedTraits(agent.Traits); // the child's genome, in the same slot
        _state.HasWings = (agent.Traits & CreatureGenomeTraits.Wings) != 0;
        float parentAdult = AdultBodySize;
        float intakeRatio = _state.FoodBurned > 0.0f ? _state.FoodEaten / _state.FoodBurned : 1.0f;
        ulong prng = ElvenGenome.Mix(worldSeed ^ OffspringSalt, _state.LineageSeed ^ _state.Generation);
        var rng = new MathEngine.DeterministicPrng(prng);
        float u1 = MathF.Max(float.Epsilon, rng.NextFloat01());
        float u2 = rng.NextFloat01();
        float gaussian = MathF.Sqrt(-2.0f * MathF.Log(u1)) * MathF.Cos(2.0f * MathF.PI * u2); // Box-Muller
        float childAdult = MetabolismMath.CalculateNextGenerationSize(
            parentAdult, intakeRatio, _s.GenerationalGrowthFactor, gaussian * _s.MutationSigma, _s.BodySizeMin, _s.BodySizeMax);

        _state.BodySizeGene = Math.Clamp((childAdult / _state.SpawnBodySize) - 1.0f, _state.GeneMin, _state.GeneMax);
        _state.Generation++;
        _state.GrowthStage01 = 0.0f;
        _state.FoodEaten = 0.0f;
        _state.FoodBurned = 0.0f;
        _state.MealsEaten = 0;
        _state.SurvivedSeconds = 0.0f;
        agent.Hunger = _s.OffspringStartHunger;
        agent.BodySizeSlider = CurrentBodySize;
        return true;
    }

    /// <summary>The traits a child draws from its parent's genome: the wing trait is dominant, so it always passes.</summary>
    public static CreatureGenomeTraits InheritedTraits(CreatureGenomeTraits parent) => parent & CreatureGenomeTraits.Wings;

    private int TryEat(Span<CreatureAgent> agents, ref CreatureAgent self, float bodyHeight)
    {
        if (self.Hunger < _s.EatMinHunger) return -1;
        float reach = bodyHeight * _s.BiteReachPerBodyHeight;
        for (int i = 0; i < agents.Length; i++)
        {
            if (i == _state.AgentIndex || !IsPrey(in self, in agents[i])) continue;
            if (Vector3.DistanceSquared(self.Position, agents[i].Position) > reach * reach) continue;

            float massRatio = agents[i].MassKg / MathF.Max(self.MassKg, float.Epsilon);
            float hungerBefore = self.Hunger;
            self.Hunger = MathF.Max(0.0f, self.Hunger - (massRatio * _s.MealSatiationPerMassRatio));
            _state.FoodEaten += hungerBefore - self.Hunger;
            _state.MealsEaten++;
            _state.AdaptationPoints += _s.PointsPerMeal;
            agents[i].IsAlive = false;
            return i;
        }
        return -1;
    }

    /// <summary>
    /// Applies a new collision box. A larger box waits until it fits (no growth into rock). Against a wall the body
    /// moves away from it by the growth (about 1 cm) when the box fits there.
    /// </summary>
    private static void TryResizeBody(IVoxelVolume world, ref KinematicBodyState body, Vector3 half, GeologicalStratigraphyGenerator? stratigraphy)
    {
        Vector3 old = body.HalfExtents;
        if (old == half) return;
        bool grows = half.X > old.X || half.Y > old.Y || half.Z > old.Z;
        if (grows)
        {
            float gx = MathF.Max(half.X - old.X, 0.0f), gz = MathF.Max(half.Z - old.Z, 0.0f);
            for (int i = 0; i < 9; i++)
            {
                var feet = new Vector3(body.Position.X + ((i % 3) - 1) * gx, body.Position.Y, body.Position.Z + ((i / 3) - 1) * gz);
                if (!GrowsIntoNoNewRock(world, body.Position, old, feet, half, stratigraphy)) continue;
                body.Position = feet;
                body.HalfExtents = half;
                return;
            }
            return;
        }
        body.HalfExtents = half;
    }

    /// <summary>
    /// True when the larger box at <paramref name="newFeet"/> overlaps no solid voxel that the current box (at
    /// <paramref name="feet"/>) does not overlap already.
    /// On the smooth natural surface the collider lets the box stand a little inside the voxels of the slope: those
    /// voxels do not stop the growth, a ceiling or a wall that only the larger box reaches does.
    /// </summary>
    private static bool GrowsIntoNoNewRock(IVoxelVolume world, Vector3 feet, Vector3 old, Vector3 newFeet, Vector3 half, GeologicalStratigraphyGenerator? stratigraphy)
    {
        const float skin = 0.001f; // a box face on a voxel face does not overlap the voxel
        int x0 = (int)MathF.Floor(newFeet.X - half.X + skin), x1 = (int)MathF.Floor(newFeet.X + half.X - skin);
        int y0 = (int)MathF.Floor(newFeet.Y + skin), y1 = (int)MathF.Floor(newFeet.Y + (2.0f * half.Y) - skin);
        int z0 = (int)MathF.Floor(newFeet.Z - half.Z + skin), z1 = (int)MathF.Floor(newFeet.Z + half.Z - skin);
        int ox0 = (int)MathF.Floor(feet.X - old.X + skin), ox1 = (int)MathF.Floor(feet.X + old.X - skin);
        int oy1 = (int)MathF.Floor(feet.Y + (2.0f * old.Y) - skin);
        int oz0 = (int)MathF.Floor(feet.Z - old.Z + skin), oz1 = (int)MathF.Floor(feet.Z + old.Z - skin);
        for (int y = y0; y <= y1; y++)
        {
            for (int z = z0; z <= z1; z++)
            {
                for (int x = x0; x <= x1; x++)
                {
                    bool inOldBox = x >= ox0 && x <= ox1 && y <= oy1 && z >= oz0 && z <= oz1;
                    if (inOldBox) continue;
                    Voxels.Voxel v = world.GetVoxel(x, y, z);
                    if (!v.IsSolid) continue;
                    if (stratigraphy == null || Voxels.GreedyVoxelMesher.IsArchitecturalVoxel(in v)) return false;

                    // On smooth stratigraphy terrain, sample the SDF at the new-box intersection (above ankle height)
                    // so sub-surface slope voxels do not falsely block growth while real walls/ceilings still do.
                    float sx = Math.Clamp(newFeet.X, x + skin, x + 1f - skin);
                    float sy = Math.Clamp(newFeet.Y + MathF.Max(half.Y, 0.15f), y + skin, y + 1f - skin);
                    float sz = Math.Clamp(newFeet.Z, z + skin, z + 1f - skin);
                    if (Voxels.SmoothVoxelSdfEvaluator.SampleDensity(world, stratigraphy, sx, sy, sz) > Voxels.SmoothVoxelSdfEvaluator.IsoLevel)
                        return false;
                }
            }
        }
        return true;
    }
}

/// <summary>
/// The third-person camera of a possessed creature. The camera wants the preferred offset from the target (the body
/// centre). When a solid voxel is between them, it comes in to the hit point minus a clearance; if that is closer than
/// the minimum distance, or the camera point has a solid voxel within the clearance (the near plane would cut into it),
/// it rises and orbits around the target until the line to the target is clear. It never ends inside a voxel.
/// </summary>
public static class PossessionCameraBoom
{
    private const int RiseSteps = 6;                            // pitch steps upward
    private static readonly float RiseStepRad = MathF.PI / 15f; // 12 degrees per rise step
    private static readonly float MaxElevationRad = MathF.PI * 0.45f; // 81 degrees: not straight down (the look-at needs a horizontal part)
    private static readonly float[] OrbitRad = { 0f, MathF.PI / 6f, -MathF.PI / 6f, MathF.PI / 3f, -MathF.PI / 3f, MathF.PI / 2f, -MathF.PI / 2f, MathF.PI * 0.75f, -MathF.PI * 0.75f, MathF.PI };

    /// <summary>
    /// The camera offset from <paramref name="target"/>. Returns false when no candidate reaches the minimum distance
    /// (a tight cave): then the offset is the clear candidate with the longest distance, or, with none, the steepest
    /// view (81 degrees) at the minimum distance on the preferred side.
    /// Zero heap allocation.
    /// </summary>
    public static bool ResolveView(IVoxelVolume world, Vector3 target, Vector3 preferredOffset, float minimumDistance, float clearance, out Vector3 offset)
    {
        float length = preferredOffset.Length();
        if (length < minimumDistance) length = minimumDistance;
        Vector3 dir = preferredOffset.LengthSquared() > 1e-8f ? Vector3.Normalize(preferredOffset) : Vector3.UnitY;
        float elevation = MathF.Asin(Math.Clamp(dir.Y, -1f, 1f));
        float yaw = MathF.Atan2(dir.X, dir.Z);
        Vector3 best = Vector3.Zero;
        float bestDistance = 0f;
        for (int rise = 0; rise <= RiseSteps; rise++)
        {
            float e = MathF.Min(MaxElevationRad, elevation + (rise * RiseStepRad));
            for (int o = 0; o < OrbitRad.Length; o++)
            {
                float a = yaw + OrbitRad[o];
                var d = new Vector3(MathF.Cos(e) * MathF.Sin(a), MathF.Sin(e), MathF.Cos(e) * MathF.Cos(a));
                float distance = length;
                if (VoxelRaycast.Cast(world, target, d, length + clearance, out VoxelRaycastHit hit)) distance = hit.Distance - clearance;
                if (distance <= clearance) continue;
                Vector3 camera = target + (d * distance);
                if (!IsClear(world, camera, clearance)) continue;
                if (distance >= minimumDistance)
                {
                    offset = d * distance;
                    return true;
                }
                if (distance > bestDistance)
                {
                    bestDistance = distance;
                    best = d * distance;
                }
            }
        }
        offset = bestDistance > 0f
            ? best
            : new Vector3(MathF.Cos(MaxElevationRad) * MathF.Sin(yaw), MathF.Sin(MaxElevationRad), MathF.Cos(MaxElevationRad) * MathF.Cos(yaw)) * minimumDistance;
        return false;
    }

    /// <summary>True when no solid voxel is at the corners or the centre of a cube of half size <paramref name="clearance"/>.</summary>
    public static bool IsClear(IVoxelVolume world, Vector3 point, float clearance)
    {
        if (Solid(world, point)) return false;
        for (int i = 0; i < 8; i++)
        {
            var corner = new Vector3(
                point.X + ((i & 1) == 0 ? -clearance : clearance),
                point.Y + ((i & 2) == 0 ? -clearance : clearance),
                point.Z + ((i & 4) == 0 ? -clearance : clearance));
            if (Solid(world, corner)) return false;
        }
        return true;
    }

    /// <summary>True when the straight line from <paramref name="from"/> to <paramref name="to"/> crosses no solid voxel.</summary>
    public static bool LineIsClear(IVoxelVolume world, Vector3 from, Vector3 to)
    {
        Vector3 d = to - from;
        float length = d.Length();
        return length < 1e-4f || !VoxelRaycast.Cast(world, from, d / length, length, out _);
    }

    private static bool Solid(IVoxelVolume world, Vector3 p) =>
        world.GetVoxel((int)MathF.Floor(p.X), (int)MathF.Floor(p.Y), (int)MathF.Floor(p.Z)).IsSolid;
}
