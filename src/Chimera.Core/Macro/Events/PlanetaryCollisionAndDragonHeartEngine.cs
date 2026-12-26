using System;
using System.Runtime.InteropServices;

namespace Chimera.Core.Macro.Events;

/// <summary>
/// Final resolution outcome of a Planetary Collision / Mirror Server-Merge endgame event.
/// </summary>
public enum PlanetaryCollisionOutcome : byte
{
    Pending = 0,
    HomeSurvivedMirrorCrumbled = 1,
    HomeCrumbled = 2
}

/// <summary>
/// Unmanaged 4-tribe alliance unification state governing whether the world can breach
/// the invading mirror planet's core anchor and withstand tidal/invader pressure.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct WorldTribeAllianceState
{
    public float DwarfPledge01;
    public float ElfPledge01;
    public float HumanPledge01;
    public float NomadPledge01;
    public float CombinedUnity01;

    /// <summary>
    /// Creates a baseline fragmented world alliance prior to diplomatic unification.
    /// </summary>
    public static WorldTribeAllianceState CreateDefault()
    {
        var state = new WorldTribeAllianceState
        {
            DwarfPledge01 = 0.20f,
            ElfPledge01 = 0.15f,
            HumanPledge01 = 0.18f,
            NomadPledge01 = 0.12f
        };
        state.RecomputeCombinedUnity();
        return state;
    }

    /// <summary>
    /// Creates a unified alliance with uniform tribe pledge levels in [0, 1].
    /// </summary>
    public static WorldTribeAllianceState CreateUnified(float pledge01 = 1.0f)
    {
        float p = Clamp01(pledge01);
        var state = new WorldTribeAllianceState
        {
            DwarfPledge01 = p,
            ElfPledge01 = p,
            HumanPledge01 = p,
            NomadPledge01 = p
        };
        state.RecomputeCombinedUnity();
        return state;
    }

    /// <summary>
    /// Applies pledge deltas to all four world tribes and recomputes <see cref="CombinedUnity01"/>.
    /// </summary>
    public void AdvancePledges(float dwarfDelta01, float elfDelta01, float humanDelta01, float nomadDelta01)
    {
        DwarfPledge01 = Clamp01(DwarfPledge01 + SanitizeDelta(dwarfDelta01));
        ElfPledge01 = Clamp01(ElfPledge01 + SanitizeDelta(elfDelta01));
        HumanPledge01 = Clamp01(HumanPledge01 + SanitizeDelta(humanDelta01));
        NomadPledge01 = Clamp01(NomadPledge01 + SanitizeDelta(nomadDelta01));
        RecomputeCombinedUnity();
    }

    /// <summary>
    /// Computes <see cref="CombinedUnity01"/> using both mean participation and weakest-link
    /// harmonic weighting so no single tribe can solo-bypass full alliance unity.
    /// </summary>
    public void RecomputeCombinedUnity()
    {
        DwarfPledge01 = Clamp01(DwarfPledge01);
        ElfPledge01 = Clamp01(ElfPledge01);
        HumanPledge01 = Clamp01(HumanPledge01);
        NomadPledge01 = Clamp01(NomadPledge01);

        float mean = 0.25f * (DwarfPledge01 + ElfPledge01 + HumanPledge01 + NomadPledge01);
        float minPledge = MathF.Min(MathF.Min(DwarfPledge01, ElfPledge01), MathF.Min(HumanPledge01, NomadPledge01));
        CombinedUnity01 = Clamp01((0.70f * mean) + (0.30f * minPledge));
    }

    private static float Clamp01(float v) =>
        float.IsNaN(v) || float.IsInfinity(v) ? 0.0f : Math.Clamp(v, 0.0f, 1.0f);

    private static float SanitizeDelta(float v) =>
        float.IsNaN(v) || float.IsInfinity(v) ? 0.0f : v;
}

/// <summary>
/// Unmanaged snapshot of the Planetary Collision / Mirror Server-Merge endgame and
/// the Heart-of-the-Planet Dragon Egg Second Sun state.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct CollidingPlanetState
{
    public bool IsActive;
    public bool IsMirrorServerMerge;
    public float ApproachDistanceKm;
    public float TidalQuakeIntensity01;
    public float HomeAnchorIntegrity01;
    public float MirrorAnchorIntegrity01;
    public bool AsteroidBeltFormed;
    public bool SecondSunDragonEggRevealed;
    public float SecondSunLuminosity01;
    public PlanetaryCollisionOutcome Outcome;
    public float InvaderPressure01;
    public float ApproachVelocityKmPerSec;
    public float BeltFormationProgress01;
    public float DragonHeartThermalFlux01;
    public ulong LastTickIndex;
    public int MirrorStrikeCount;

    /// <summary>
    /// Baseline dormant state prior to collision onset.
    /// </summary>
    public static CollidingPlanetState CreateDormant() => new()
    {
        IsActive = false,
        IsMirrorServerMerge = false,
        ApproachDistanceKm = PlanetaryCollisionAndDragonHeartEngine.DefaultInitialDistanceKm,
        TidalQuakeIntensity01 = 0.0f,
        HomeAnchorIntegrity01 = 1.0f,
        MirrorAnchorIntegrity01 = 1.0f,
        AsteroidBeltFormed = false,
        SecondSunDragonEggRevealed = false,
        SecondSunLuminosity01 = 0.0f,
        Outcome = PlanetaryCollisionOutcome.Pending,
        InvaderPressure01 = 0.0f,
        ApproachVelocityKmPerSec = 0.0f,
        BeltFormationProgress01 = 0.0f,
        DragonHeartThermalFlux01 = 0.0f,
        LastTickIndex = 0UL,
        MirrorStrikeCount = 0
    };
}

/// <summary>
/// Pure C# zero-allocation 60 Hz endgame simulation engine for Planetary Collision / Mirror Server-Merge
/// threats, 4-tribe alliance unification, mirror core anchor breaching, orbital Asteroid Belt formation,
/// and revealing the Heart-of-the-Planet Dragon Egg as a glowing Second Sun.
/// </summary>
public sealed class PlanetaryCollisionAndDragonHeartEngine
{
    public const float DefaultInitialDistanceKm = 18000.0f;
    public const float RocheContactDistanceKm = 650.0f;
    public const float MinUnityRequiredToBreach = 0.70f;
    public const float BaseApproachSpeedKmPerSec = 38.0f;
    public const float MaxApproachSpeedKmPerSec = 260.0f;

    private CollidingPlanetState _state = CollidingPlanetState.CreateDormant();
    private WorldTribeAllianceState _alliance = WorldTribeAllianceState.CreateDefault();
    private ulong _worldSeed = 0x3249654F4F44954UL;

    /// <summary>Read-only reference to the current colliding planet &amp; dragon heart state.</summary>
    public ref readonly CollidingPlanetState State => ref _state;

    /// <summary>Read-only reference to the current 4-tribe alliance unification state.</summary>
    public ref readonly WorldTribeAllianceState Alliance => ref _alliance;

    /// <summary>Seeded deterministic world identifier.</summary>
    public ulong WorldSeed => _worldSeed;

    /// <summary>
    /// Resets the engine to dormant baseline for the given deterministic world seed.
    /// </summary>
    public void Reset(ulong worldSeed)
    {
        _worldSeed = worldSeed != 0UL ? worldSeed : 0x3249654F4F44954UL;
        _state = CollidingPlanetState.CreateDormant();
        _alliance = WorldTribeAllianceState.CreateDefault();
    }

    /// <summary>
    /// Begins a Planetary Collision / Mirror Server-Merge endgame convergence.
    /// </summary>
    public void StartCollision(bool isMirrorServerMerge = true, float initialDistanceKm = DefaultInitialDistanceKm)
    {
        float dist = float.IsNaN(initialDistanceKm) || float.IsInfinity(initialDistanceKm)
            ? DefaultInitialDistanceKm
            : Math.Clamp(initialDistanceKm, RocheContactDistanceKm * 0.5f, DefaultInitialDistanceKm * 4.0f);

        _state = new CollidingPlanetState
        {
            IsActive = true,
            IsMirrorServerMerge = isMirrorServerMerge,
            ApproachDistanceKm = dist,
            TidalQuakeIntensity01 = 0.04f,
            HomeAnchorIntegrity01 = 1.0f,
            MirrorAnchorIntegrity01 = 1.0f,
            AsteroidBeltFormed = false,
            SecondSunDragonEggRevealed = false,
            SecondSunLuminosity01 = 0.0f,
            Outcome = PlanetaryCollisionOutcome.Pending,
            InvaderPressure01 = isMirrorServerMerge ? 0.12f : 0.04f,
            ApproachVelocityKmPerSec = BaseApproachSpeedKmPerSec,
            BeltFormationProgress01 = 0.0f,
            DragonHeartThermalFlux01 = 0.0f,
            LastTickIndex = _state.LastTickIndex,
            MirrorStrikeCount = 0
        };
    }

    /// <summary>
    /// Replaces the tracked 4-tribe alliance state after normalizing pledge bounds.
    /// </summary>
    public void SetAlliance(in WorldTribeAllianceState alliance)
    {
        _alliance = alliance;
        _alliance.RecomputeCombinedUnity();
    }

    /// <summary>
    /// Advances individual tribe pledges and updates unified alliance readiness.
    /// </summary>
    public void AdvanceTribePledges(float dwarfDelta01, float elfDelta01, float humanDelta01, float nomadDelta01)
    {
        _alliance.AdvancePledges(dwarfDelta01, elfDelta01, humanDelta01, nomadDelta01);
    }

    /// <summary>
    /// Steps 60 Hz deterministic collision approach, tidal quake resonance, invader vanguard
    /// pressure, and home anchor integrity erosion. Zero heap allocation.
    /// </summary>
    public void StepCollisionTick(ulong microTickIndex, in WorldTribeAllianceState alliance, float dtSeconds)
    {
        _state.LastTickIndex = microTickIndex;
        _alliance = alliance;
        _alliance.RecomputeCombinedUnity();

        float dt = (float.IsNaN(dtSeconds) || float.IsInfinity(dtSeconds))
            ? 0.0f
            : Math.Clamp(dtSeconds, 0.0f, 0.25f);

        if (!_state.IsActive)
        {
            StepPostCollisionResidual(microTickIndex, dt);
            return;
        }

        if (_state.Outcome != PlanetaryCollisionOutcome.Pending)
        {
            _state.IsActive = false;
            return;
        }

        float unity = _alliance.CombinedUnity01;
        float distNorm = Math.Clamp(_state.ApproachDistanceKm / DefaultInitialDistanceKm, 0.0f, 1.0f);
        float proximity01 = 1.0f - distNorm;

        // Gravitational infall accelerates as separation shrinks; united tribes stabilize ley-anchors.
        float gravityFactor = 1.0f + (4.2f * proximity01 * proximity01);
        float unityBraking = 1.0f - (0.42f * unity);
        float speed = Math.Clamp(BaseApproachSpeedKmPerSec * gravityFactor * unityBraking, 12.0f, MaxApproachSpeedKmPerSec);
        _state.ApproachVelocityKmPerSec = speed;
        _state.ApproachDistanceKm = MathF.Max(0.0f, _state.ApproachDistanceKm - (speed * dt));

        // Recompute proximity after approach advance.
        distNorm = Math.Clamp(_state.ApproachDistanceKm / DefaultInitialDistanceKm, 0.0f, 1.0f);
        proximity01 = 1.0f - distNorm;

        // Deterministic tidal resonance seeded by worldSeed + microTickIndex.
        float seedPhase = ((_worldSeed ^ 0x9E3779B97F4A7C15UL) & 0xFFFFUL) * 0.0001f;
        float harmonic = 0.5f + (0.5f * MathF.Sin((microTickIndex * 0.045f) + seedPhase));
        float tidalBase = (0.06f + (0.78f * MathF.Pow(proximity01, 1.65f))) * (0.82f + (0.18f * harmonic));
        _state.TidalQuakeIntensity01 = Math.Clamp(tidalBase, 0.0f, 1.0f);

        // Mirror Server-Merge increases cross-realm vanguard invader pressure; high unity counters it.
        float mergeMultiplier = _state.IsMirrorServerMerge ? 1.35f : 0.75f;
        float rawPressure = (0.10f + (0.85f * proximity01)) * mergeMultiplier;
        float defenseMitigation = 1.0f - (0.55f * unity);
        _state.InvaderPressure01 = Math.Clamp(rawPressure * defenseMitigation, 0.0f, 1.0f);

        // Home anchor erosion intensifies inside Roche contact distance or under sustained pressure.
        float rocheBreachFactor = _state.ApproachDistanceKm <= RocheContactDistanceKm
            ? 1.0f + ((RocheContactDistanceKm - _state.ApproachDistanceKm) / RocheContactDistanceKm) * 2.4f
            : 0.25f * proximity01;
        float anchorShield = 1.0f - (0.62f * unity);
        float erosionPerSec = (0.0045f + (0.032f * _state.TidalQuakeIntensity01) + (0.028f * _state.InvaderPressure01))
                              * rocheBreachFactor
                              * anchorShield;

        _state.HomeAnchorIntegrity01 = MathF.Max(0.0f, _state.HomeAnchorIntegrity01 - (erosionPerSec * dt));

        if (_state.HomeAnchorIntegrity01 <= 0.0f)
        {
            _state.HomeAnchorIntegrity01 = 0.0f;
            _state.Outcome = PlanetaryCollisionOutcome.HomeCrumbled;
            _state.IsActive = false;
            _state.ApproachVelocityKmPerSec = 0.0f;
            _state.SecondSunDragonEggRevealed = false;
            _state.SecondSunLuminosity01 = 0.0f;
        }
    }

    /// <summary>
    /// Strikes the approaching mirror planet's core anchor. Requires <see cref="WorldTribeAllianceState.CombinedUnity01"/>
    /// at or above <see cref="MinUnityRequiredToBreach"/> to pierce its harmonic barrier.
    /// Shattering the mirror anchor crumbles the mirror planet into an orbital Asteroid Belt and
    /// reveals the smaller Heart-of-the-Planet Dragon Egg glowing as a Second Sun.
    /// </summary>
    public bool StrikeMirrorCoreAnchor(float strikePower, in WorldTribeAllianceState alliance)
    {
        _alliance = alliance;
        _alliance.RecomputeCombinedUnity();

        if (!_state.IsActive || _state.Outcome != PlanetaryCollisionOutcome.Pending)
        {
            return false;
        }

        if (float.IsNaN(strikePower) || float.IsInfinity(strikePower) || strikePower <= 0.0f)
        {
            return false;
        }

        float unity = _alliance.CombinedUnity01;
        if (unity < MinUnityRequiredToBreach)
        {
            // Insufficient 4-tribe unity: mirror core resonant shield deflects the strike.
            return false;
        }

        float clampedPower = Math.Clamp(strikePower, 0.0f, 5.0f);
        float unityAmplifier = 0.65f + (0.75f * unity);
        float breachDamage = clampedPower * unityAmplifier;

        _state.MirrorAnchorIntegrity01 = MathF.Max(0.0f, _state.MirrorAnchorIntegrity01 - breachDamage);
        _state.MirrorStrikeCount++;

        if (_state.MirrorAnchorIntegrity01 <= 0.0f)
        {
            _state.MirrorAnchorIntegrity01 = 0.0f;
            _state.AsteroidBeltFormed = true;
            _state.BeltFormationProgress01 = 1.0f;
            _state.SecondSunDragonEggRevealed = true;
            _state.SecondSunLuminosity01 = 1.0f;
            _state.DragonHeartThermalFlux01 = 1.0f;
            _state.ApproachVelocityKmPerSec = 0.0f;
            _state.InvaderPressure01 = 0.0f;
            _state.TidalQuakeIntensity01 = MathF.Min(_state.TidalQuakeIntensity01, 0.12f);
            _state.Outcome = PlanetaryCollisionOutcome.HomeSurvivedMirrorCrumbled;
            _state.IsActive = false;
        }

        return true;
    }

    private void StepPostCollisionResidual(ulong microTickIndex, float dt)
    {
        if (_state.Outcome == PlanetaryCollisionOutcome.HomeSurvivedMirrorCrumbled)
        {
            _state.TidalQuakeIntensity01 = MathF.Max(0.0f, _state.TidalQuakeIntensity01 - (0.20f * dt));
            _state.BeltFormationProgress01 = Math.Clamp(_state.BeltFormationProgress01 + (0.50f * dt), 0.0f, 1.0f);
            float pulse = 0.92f + (0.08f * (0.5f + 0.5f * MathF.Sin(microTickIndex * 0.06f)));
            _state.SecondSunLuminosity01 = pulse;
            _state.DragonHeartThermalFlux01 = 0.88f + (0.12f * pulse);
        }
        else if (_state.Outcome == PlanetaryCollisionOutcome.HomeCrumbled)
        {
            _state.TidalQuakeIntensity01 = MathF.Max(0.0f, _state.TidalQuakeIntensity01 - (0.15f * dt));
            _state.SecondSunLuminosity01 = 0.0f;
        }
    }
}
