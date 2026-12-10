using System;
using System.Numerics;
using Chimera.Core.Ecology.Agents;
using Chimera.Core.Ecology.FoodWeb;
using Chimera.Core.Macro.Geology;
using Chimera.Core.MathEngine;
using Chimera.Core.MathEngine.Biology;
using Chimera.Core.Micro.Races;
using Chimera.Core.Physics;
using Chimera.Core.Voxels;

namespace Chimera.Core.Ecology.Possession;

/// <summary>The player's movement intent for a possessed creature: direction in world X/Z, jump, dive and sprint (Shift).</summary>
public readonly record struct PossessionIntent(Vector2 MoveDirection, bool Jump, bool Dive, bool Sprint);

/// <summary>
/// The lineage data of a possessed individual: the spawn body size that the lineage gene scales, the body size gene
/// (relative: adult size = spawn size x (1 + gene)), the legal gene range of the genome, and the individual seed.
/// </summary>
public readonly record struct PossessionLineage(float SpawnBodySize, float BodySizeGene, float GeneMin, float GeneMax, ulong LineageSeed);

/// <summary>The result of one <c>/adapt</c> step.</summary>
public enum AdaptOutcome : byte
{
    Adapted = 0,
    NotPossessing = 1,
    NotEnoughPoints = 2,
    AtGeneLimit = 3,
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

    private readonly CreaturePossessionSettings _s;
    private PossessedCreatureState _state;
    private PossessedCreatureState _lastReleased;
    private bool _active;

    public CreaturePossession(in CreaturePossessionSettings settings)
    {
        _s = settings;
        _state.AgentIndex = -1;
        _lastReleased.AgentIndex = -1;
    }

    public bool IsActive => _active;
    public ref readonly PossessedCreatureState State => ref _state;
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
    /// </summary>
    public void Begin(int agentIndex, in CreatureAgent agent, in PossessionLineage lineage)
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
            };
        }
        _active = true;
    }

    /// <summary>Gives the creature back to its AI. The progress stays for a later <see cref="Begin"/> of the same individual.</summary>
    public void Release()
    {
        if (!_active) return;
        _lastReleased = _state;
        _active = false;
    }

    /// <summary>
    /// One 60 Hz tick of the controlled creature: body size and collision box, movement, metabolism, growth, points and
    /// eating. Returns the slot of the eaten prey, or -1. Zero heap allocation.
    /// </summary>
    public int Step(IVoxelVolume world, ref KinematicBodyState body, Span<CreatureAgent> agents, in PossessionIntent intent, GeologicalStratigraphyGenerator? stratigraphy = null)
    {
        if (!_active || _state.AgentIndex < 0 || _state.AgentIndex >= agents.Length) return -1;
        ref CreatureAgent self = ref agents[_state.AgentIndex];

        CreatureLocomotionProfile profile = Profile;
        TryResizeBody(world, ref body, profile.HalfExtents);
        float speed = intent.Sprint ? profile.SprintSpeed : profile.TrotSpeed;
        var input = new KinematicInput(intent.MoveDirection, intent.Jump, intent.Dive, speed, profile.JumpVelocity, profile.Gravity);
        AabbVoxelCollider.Step(world, ref body, in input, stratigraphy, bodyDryMassKg: self.MassKg, stepHeight: profile.StepHeight);
        self.Position = body.Position;
        float horizontalSq = (body.Velocity.X * body.Velocity.X) + (body.Velocity.Z * body.Velocity.Z);
        if (horizontalSq > HeadingMinSpeedSq) self.HeadingRadians = MathF.Atan2(body.Velocity.X, body.Velocity.Z);

        // Metabolism: the burn grows with size^0.75 and with the activity (speed / sprint speed).
        float activity = profile.SprintSpeed > 0.0f ? MathF.Min(1.0f, MathF.Sqrt(horizontalSq) / profile.SprintSpeed) : 0.0f;
        float hungerBefore = self.Hunger;
        self.Hunger = MathF.Min(1.0f, self.Hunger + (_s.HungerPerSecond * MathF.Pow(CurrentBodySize, KleiberExponent) * (1.0f + activity) * Dt));
        _state.FoodBurned += self.Hunger - hungerBefore;

        if (self.Hunger < 1.0f)
        {
            _state.SurvivedSeconds += Dt;
            _state.AdaptationPoints += _s.PointsPerSurvivedMinute * Dt / SecondsPerMinute;
        }
        if (self.Hunger <= _s.GrowthMaxHunger && _state.GrowthStage01 < 1.0f && _s.GrowthSecondsToAdult > 0.0f)
        {
            _state.GrowthStage01 = MathF.Min(1.0f, _state.GrowthStage01 + (Dt / _s.GrowthSecondsToAdult));
        }

        int eaten = TryEat(agents, ref self, profile.BodyHeight);
        self.BodySizeSlider = CurrentBodySize;
        return eaten;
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
    /// The player continues as a hatchling of the controlled creature in the same slot. The child's adult body size comes
    /// from the generational size loop (<see cref="MetabolismMath.CalculateNextGenerationSize"/>): the parent's adult
    /// size (with its adapted gene), the parent's caloric intake ratio (food eaten / food burned) and a mutation drawn
    /// from the world seed, the lineage seed and the generation. The child gene stays inside the legal gene range.
    /// Unspent adaptation points stay with the player.
    /// </summary>
    public bool BecomeOffspring(ref CreatureAgent agent, ulong worldSeed)
    {
        if (!_active) return false;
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

    /// <summary>Applies a new collision box. A larger box waits until it fits (no growth into rock).</summary>
    private static void TryResizeBody(IVoxelVolume world, ref KinematicBodyState body, Vector3 half)
    {
        Vector3 old = body.HalfExtents;
        if (old == half) return;
        bool grows = half.X > old.X || half.Y > old.Y || half.Z > old.Z;
        if (grows && !FitsAtFeet(world, body.Position, half)) return;
        body.HalfExtents = half;
    }

    /// <summary>
    /// True when the box at these feet overlaps no solid voxel. A feet cell that is solid is the smooth terrain surface
    /// under the body (the collider lets the feet sink into it), so the test starts one cell higher there.
    /// </summary>
    private static bool FitsAtFeet(IVoxelVolume world, Vector3 feet, Vector3 half)
    {
        bool feetCellSolid = world.GetVoxel((int)MathF.Floor(feet.X), (int)MathF.Floor(feet.Y), (int)MathF.Floor(feet.Z)).IsSolid;
        float minY = feetCellSolid ? MathF.Floor(feet.Y) + 1.0f : feet.Y;
        float maxY = feet.Y + (2.0f * half.Y);
        if (maxY <= minY) return true;
        var box = new Aabb(new Vector3(feet.X - half.X, minY, feet.Z - half.Z), new Vector3(feet.X + half.X, maxY, feet.Z + half.Z));
        return !AabbVoxelCollider.Overlaps(world, in box);
    }
}

/// <summary>
/// The third-person camera boom: the camera stays at the wanted distance unless a solid voxel is between the pivot and
/// the camera; then it comes in to the hit point minus a clearance (it does not go into the terrain).
/// </summary>
public static class PossessionCameraBoom
{
    public static float Resolve(IVoxelVolume world, Vector3 pivot, Vector3 towardCamera, float desiredDistance, float minimumDistance, float clearance)
    {
        if (desiredDistance <= 0.0f) return 0.0f;
        if (VoxelRaycast.Cast(world, pivot, towardCamera, desiredDistance + clearance, out VoxelRaycastHit hit))
        {
            return MathF.Max(minimumDistance, MathF.Min(desiredDistance, hit.Distance - clearance));
        }
        return desiredDistance;
    }
}
