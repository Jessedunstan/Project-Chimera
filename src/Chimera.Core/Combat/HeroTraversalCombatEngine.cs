using System;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Micro.Combat;
using Chimera.Core.Micro.Magic;
using Chimera.Core.Physics;
using Chimera.Core.Physics.Traversal;
using Chimera.Core.Presentation;
using Chimera.Core.Voxels;

namespace Chimera.Core.Combat;

/// <summary>
/// Result of evaluating static voxel-face shear retention for a grappling hook (Pillar 7A.R1).
/// Ensures hooks tear out of low-shear materials (sand, snow, warm ice) under tension.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct VoxelGrappleShearRetentionResult
{
    public float MaterialShearYieldKPa;
    public float EffectiveHoldCapacityN;
    public float AppliedTensionN;
    public byte Retained;
    public byte ToreOut;
}

/// <summary>
/// Subterranean Magnetic Sky-Stone (<see cref="MaterialId.OreSkyStone"/>) discovery, reverse-engineering,
/// and altitude-locked spring equilibrium state (Pillar 7A.R2 &amp; CD-2):
/// $$F_y = k_{\text{mag}}(Y_{\text{eq}} - y) \cdot \text{shutter}$$
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct SkyStoneOreDiscoveryState
{
    public float DiscoveredOreKg;
    public float ReverseEngineeringProgress01;
    public float MagneticSpringK;
    public float TargetEquilibriumY;
    public float LastMagneticForceYNewtons;
    public int NearestVeinX;
    public int NearestVeinY;
    public int NearestVeinZ;
    public byte VeinLocated;
    public byte HarnessUnlocked;
}

/// <summary>
/// Combat grapple &amp; wall-slam target entity state (Pillar 7A.R1 &amp; CD-3).
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct CombatGrappleTargetState
{
    public ulong EntityId;
    public Vector3 Position;
    public Vector3 Velocity;
    public float MassKg;
    public float RadiusM;
    public float MaxHp;
    public float Hp;
    public float StaggerGauge;
    public PhysicalGrappleJoint Joint;
    public byte IsAlive;
    public byte IsGrappled;
    public byte IsThrown;
    public byte LastWallSlamFractured;
    public int WallSlamFractureCount;
    public float LastWallSlamDamage;
}

/// <summary>
/// Deterministic action phase of the Multi-Phase Arena Boss Gauntlet (Pillar 7A.CD-3).
/// </summary>
public enum BossGauntletActionPhase : byte
{
    Idle = 0,
    Windup = 1,
    ActiveStrike = 2,
    Recovery = 3,
    Staggered = 4,
    Defeated = 5,
}

/// <summary>
/// Full stateful Boss Gauntlet arena combatant coupled to <see cref="MomentumParryAndBossGauntletEngine"/>.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct BossGauntletArenaState
{
    public BossGauntletState Core;
    public Vector3 Position;
    public Vector3 Velocity;
    public Vector3 StrikeVelocity;
    public float MassKg;
    public float RadiusM;
    public float StrikeDamage;
    public BossGauntletActionPhase ActionPhase;
    public int PhaseTimerTicks;
    public ulong LastAttackStartTick;
    public byte StrikeEvaluatedThisSwing;
}

/// <summary>
/// Wind-deflected elemental ballistic projectile carrying combinatorial rune payload (Pillar 7A.R3 &amp; CD-4).
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct ElementalBallisticProjectile
{
    public CrossbowBoltState Bolt;
    public ElementalInjectionKind PrimaryElement;
    public ElementalInjectionKind SecondaryElement;
    public RuneDeliveryShape DeliveryShape;
    public RuneSynergyKind Synergy;
    public float Power;
    public float BlastRadiusM;
    public ushort ThermalDeltaK;
    public byte Active;
}

/// <summary>
/// Multi-slot combinatorial <see cref="SimRuneCoreRecord"/> loadout (Primary + Modifier + Catalyst).
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct MultiSlotRuneLoadout
{
    public SimRuneCoreRecord Primary;
    public SimRuneCoreRecord Modifier;
    public SimRuneCoreRecord Catalyst;
    public MergedRuneAbility LastMerged;
    public float HeroEnergy;
    public float MaxHeroEnergy;
    public int CooldownTicksRemaining;
}

/// <summary>
/// Lock-free unmanaged telemetry snapshot of Pillar 7A (<c>CD-1</c>.. <c>CD-4</c>) state
/// for presentation rendering and HUD/diagnostic consumption (0-byte steady-state GC).
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct HeroTraversalCombatTelemetry
{
    public ulong MicroTick;
    public Vector3 HeroPosition;
    public Vector3 HeroVelocity;
    public float GrappleTensionN;
    public int GrappleShearRipOutCount;
    public float ClimbStamina01;
    public float ClimbGripRatio;
    public ClimbOutcome ClimbOutcome;
    public byte GrappleAnchored;
    public byte GrappleTaut;

    public byte GliderDeployed;
    public byte SkyStoneHarnessUnlocked;
    public float SkyStoneShutter01;
    public float SkyStoneForceYNewtons;
    public float SkyStoneEquilibriumY;
    public float SkyStoneReverseEngineering01;
    public Vector3 SkyStoneNearestVein;
    public byte SkyStoneVeinLocated;

    public Vector3 BossPosition;
    public BossGauntletPhase BossPhase;
    public BossGauntletActionPhase BossActionPhase;
    public float BossHp;
    public float BossMaxHp;
    public float BossStagger;
    public float BossMaxStagger;
    public byte BossFinisherVulnerable;
    public byte LastParryDeflected;
    public byte LastParryPerfect;
    public int CounterWindowTicksRemaining;
    public int TotalParriesSucceeded;
    public int TotalFinishersExecuted;

    public Vector3 GrappleTargetPosition;
    public Vector3 GrappleTargetVelocity;
    public byte GrappleTargetAlive;
    public byte GrappleTargetGrappled;
    public byte GrappleTargetThrown;
    public int WallSlamFractureCount;

    public int ActiveProjectileCount;
    public int FrozenWaterCellsTotal;
    public int MeltedIceCellsTotal;
    public int LatticeInjectionsTotal;
    public RuneSynergyKind LastMergedSynergy;
    public float LastMergedPower;
    public float HeroEnergy;
}

/// <summary>
/// Lightweight render descriptor for an active elemental ballistic projectile (value type for fixed buffers).
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct ElementalProjectileRenderItem
{
    public Vector3 Position;
    public Vector3 Velocity;
    public ElementalInjectionKind PrimaryElement;
    public RuneSynergyKind Synergy;
    public byte Active;
}

/// <summary>
/// Pure C# simulation engine for Pillar 7A (<c>CD-1</c>–<c>CD-4</c> + prerequisites <c>R1</c>–<c>R3</c>):
/// <list type="bullet">
/// <item><c>R1 / CD-1</c>: Static voxel-face shear-retention checks &amp; entity-to-entity grapple throw impulses.</item>
/// <item><c>R2 / CD-2</c>: Subterranean <see cref="MaterialId.OreSkyStone"/> discovery, reverse-engineering, and altitude-locked spring lift (<c>F_y = k_mag * (Y_eq - y)</c>) coupled with thermal gliding.</item>
/// <item><c>R1 / CD-3</c>: Combat grapple-to-throw, wall-slam voxel fracture via <see cref="UniversalKineticStrikerEngine"/>, momentum parry, counter windows, finishers, and multi-phase Boss Gauntlet.</item>
/// <item><c>R3 / CD-4</c>: Wind-deflected elemental ballistics, water-freezing ice bridges via <see cref="BallisticElementalCoupler"/>, lattice thermal/phase/stress injection into <see cref="UniversalPhysicsEngine"/>, and multi-slot <see cref="SimRuneCoreRecord"/> merging.</item>
/// </list>
/// Zero Godot references, zero <see cref="System.Random"/>, fixed 60 Hz ticks, 0-byte steady-state GC allocation.
/// </summary>
public sealed class HeroTraversalCombatEngine
{
    public const float TickSeconds = 1.0f / 60.0f;
    public const int MaxActiveProjectiles = 32;
    public const float DefaultSkyStoneSpringK = 68.0f;
    public const float DefaultParryWindowSeconds = 0.25f;
    public const int ParryWindowTicks = 15; // 0.25s at 60 Hz

    private readonly ElementalBallisticProjectile[] _projectiles = new ElementalBallisticProjectile[MaxActiveProjectiles];
    private uint _nextProjectileId = 1;

    private ThermalGliderHarnessState _gliderState;
    private SkyStoneOreDiscoveryState _skyStoneState;
    private CombatGrappleTargetState _combatTarget;
    private BossGauntletArenaState _bossArena;
    private MultiSlotRuneLoadout _runeLoadout;

    private ulong _parryWindowExpiresAtTick;
    private ulong _parryIssuedTick;
    private int _counterWindowTicksRemaining;
    private ParryExchangeOutcome _lastParryOutcome;
    private int _totalParriesSucceeded;
    private int _totalFinishersExecuted;
    private int _grappleShearRipOutCount;
    private int _frozenWaterCellsTotal;
    private int _meltedIceCellsTotal;
    private int _latticeInjectionsTotal;

    public ref readonly ThermalGliderHarnessState GliderState => ref _gliderState;
    public ref readonly SkyStoneOreDiscoveryState SkyStoneState => ref _skyStoneState;
    public ref readonly CombatGrappleTargetState CombatTarget => ref _combatTarget;
    public ref readonly BossGauntletArenaState BossArena => ref _bossArena;
    public ref readonly MultiSlotRuneLoadout RuneLoadout => ref _runeLoadout;
    public ref readonly ParryExchangeOutcome LastParryOutcome => ref _lastParryOutcome;

    public HeroTraversalCombatEngine()
    {
        Reset(Vector3.Zero);
    }

    /// <summary>
    /// Deterministic initialization around a terrain-derived arena origin (zero hardcoded coordinates).
    /// </summary>
    public void Reset(Vector3 arenaOrigin, float heroMassKg = 75.0f)
    {
        Array.Clear(_projectiles, 0, _projectiles.Length);
        _nextProjectileId = 1;

        _gliderState = new ThermalGliderHarnessState
        {
            Position = arenaOrigin,
            Velocity = Vector3.Zero,
            ForwardDirection = -Vector3.UnitZ,
            BodyMassKg = MathF.Max(30.0f, heroMassKg),
            SkyStoneBallastKg = 14.0f,
            ShutterOpen01 = 0.0f,
            WingAreaM2 = 6.5f,
            IsGliderDeployed = 0,
            HasSkyStoneHarnessUnlocked = 0,
        };

        _skyStoneState = new SkyStoneOreDiscoveryState
        {
            DiscoveredOreKg = 0.0f,
            ReverseEngineeringProgress01 = 0.0f,
            MagneticSpringK = DefaultSkyStoneSpringK,
            TargetEquilibriumY = arenaOrigin.Y + 24.0f,
            LastMagneticForceYNewtons = 0.0f,
            VeinLocated = 0,
            HarnessUnlocked = 0,
        };

        _combatTarget = new CombatGrappleTargetState
        {
            EntityId = 9001UL,
            Position = arenaOrigin + new Vector3(4.5f, 0.5f, 0.0f),
            Velocity = Vector3.Zero,
            MassKg = 82.0f,
            RadiusM = 0.65f,
            MaxHp = 180.0f,
            Hp = 180.0f,
            StaggerGauge = 0.0f,
            Joint = default,
            IsAlive = 1,
            IsGrappled = 0,
            IsThrown = 0,
            LastWallSlamFractured = 0,
            WallSlamFractureCount = 0,
            LastWallSlamDamage = 0.0f,
        };

        _bossArena = new BossGauntletArenaState
        {
            Core = new BossGauntletState
            {
                BossId = 1,
                MaxHp = 1000.0f,
                CurrentHp = 1000.0f,
                MaxStaggerGauge = 100.0f,
                StaggerGauge = 0.0f,
                PhaseEnteredMicroTick = 0UL,
                Phase = BossGauntletPhase.Phase1Opening,
                FinisherVulnerable = 0,
            },
            Position = arenaOrigin + new Vector3(0.0f, 0.5f, -9.0f),
            Velocity = Vector3.Zero,
            StrikeVelocity = Vector3.Zero,
            MassKg = 320.0f,
            RadiusM = 1.25f,
            StrikeDamage = 28.0f,
            ActionPhase = BossGauntletActionPhase.Idle,
            PhaseTimerTicks = 45,
            LastAttackStartTick = 0UL,
            StrikeEvaluatedThisSwing = 0,
        };

        _runeLoadout = new MultiSlotRuneLoadout
        {
            Primary = new SimRuneCoreRecord
            {
                RuneCoreId = 101,
                Element = ElementalInjectionKind.Cryo,
                DeliveryShape = RuneDeliveryShape.Projectile,
                BasePower = 42.0f,
                EnergyCost = 14.0f,
                RangeMeters = 48.0f,
                CastDurationTicks = 18,
            },
            Modifier = new SimRuneCoreRecord
            {
                RuneCoreId = 202,
                Element = ElementalInjectionKind.Fire,
                DeliveryShape = RuneDeliveryShape.Arc,
                BasePower = 30.0f,
                EnergyCost = 10.0f,
                RangeMeters = 36.0f,
                CastDurationTicks = 12,
            },
            Catalyst = new SimRuneCoreRecord
            {
                RuneCoreId = 303,
                Element = ElementalInjectionKind.Lightning,
                DeliveryShape = RuneDeliveryShape.Projectile,
                BasePower = 22.0f,
                EnergyCost = 8.0f,
                RangeMeters = 44.0f,
                CastDurationTicks = 10,
            },
            HeroEnergy = 100.0f,
            MaxHeroEnergy = 100.0f,
            CooldownTicksRemaining = 0,
        };
        MergeCurrentLoadout(out _);

        _parryWindowExpiresAtTick = 0UL;
        _parryIssuedTick = 0UL;
        _counterWindowTicksRemaining = 0;
        _lastParryOutcome = default;
        _totalParriesSucceeded = 0;
        _totalFinishersExecuted = 0;
        _grappleShearRipOutCount = 0;
        _frozenWaterCellsTotal = 0;
        _meltedIceCellsTotal = 0;
        _latticeInjectionsTotal = 0;
    }

    // =========================================================================
    // R1 / CD-1: Static Voxel-Face Material Shear-Retention & Rip-Out Check
    // =========================================================================

    /// <summary>
    /// Evaluates whether a static voxel anchor retains the grappling hook under applied rope tension,
    /// using <see cref="MaterialTensorLookup"/> shear yield and <see cref="MaterialRegistry"/> properties
    /// so hooks tear out of loose sand, snow, or warm ice (Pillar 7A.R1).
    /// </summary>
    public VoxelGrappleShearRetentionResult EvaluateVoxelAnchorShearRetention(
        in Voxel anchorVoxel,
        ref GrappleHookState grapple,
        float appliedTensionN)
    {
        if (!anchorVoxel.IsSolid)
        {
            GrappleHookEngine.Release(ref grapple);
            return new VoxelGrappleShearRetentionResult
            {
                MaterialShearYieldKPa = 0.0f,
                EffectiveHoldCapacityN = 0.0f,
                AppliedTensionN = appliedTensionN,
                Retained = 0,
                ToreOut = 1,
            };
        }

        ref readonly var tensor = ref MaterialTensorLookup.GetTensor((ushort)anchorVoxel.Material);
        float shearKPa = MathF.Max(1.0f, tensor.ShearYieldKPa);
        if (MaterialRegistry.TryGetProperties(anchorVoxel.Material, out var props))
        {
            shearKPa = MathF.Min(shearKPa, MathF.Max(1.0f, props.ShearFracture));
        }

        // Bearing area of embedded tines (~12 cm^2 scaled by bite depth)
        float biteFactor = Math.Clamp(grapple.BiteDepthM / 0.045f, 0.25f, 1.5f);
        float effectiveBearingAreaM2 = 0.0012f * biteFactor;
        float shearCapacityN = shearKPa * 1000.0f * effectiveBearingAreaM2;

        // Combine grapple compressive hold strength and voxel shear retention
        float holdCapN = grapple.HoldStrengthN > 0.0f
            ? MathF.Min(grapple.HoldStrengthN, shearCapacityN)
            : shearCapacityN;

        bool torn = appliedTensionN > holdCapN;
        if (torn)
        {
            _grappleShearRipOutCount++;
            GrappleHookEngine.Release(ref grapple);
        }

        return new VoxelGrappleShearRetentionResult
        {
            MaterialShearYieldKPa = shearKPa,
            EffectiveHoldCapacityN = holdCapN,
            AppliedTensionN = appliedTensionN,
            Retained = torn ? (byte)0 : (byte)1,
            ToreOut = torn ? (byte)1 : (byte)0,
        };
    }

    // =========================================================================
    // R2 / CD-2: Subterranean Sky-Stone Ore Discovery & Altitude-Locked Lift
    // =========================================================================

    /// <summary>
    /// Computes the exact altitude-locked Magnetic Sky-Stone restoring spring force:
    /// $$F_y = k_{\text{mag}}(Y_{\text{eq}} - y) \cdot \text{shutter}$$
    /// Returns 0 when harness is locked or shutter is closed.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float EvaluateAltitudeLockedSkyStoneForceY(
        in SkyStoneOreDiscoveryState skyStone,
        float currentAltitudeY,
        float shutterOpen01)
    {
        if (skyStone.HarnessUnlocked == 0)
        {
            return 0.0f;
        }

        float shutter = Math.Clamp(shutterOpen01, 0.0f, 1.0f);
        if (shutter <= 1e-4f)
        {
            return 0.0f;
        }

        float kMag = MathF.Max(0.0f, skyStone.MagneticSpringK);
        float rawForceY = kMag * (skyStone.TargetEquilibriumY - currentAltitudeY) * shutter;
        return Math.Clamp(rawForceY, -2400.0f, 2400.0f);
    }

    /// <summary>
    /// Scans subterranean voxels below surface elevation for <see cref="MaterialId.OreSkyStone"/> veins.
    /// If <paramref name="seedProceduralVeinIfMissing"/> is true and the world is writable, seeds a deterministic
    /// subterranean Sky-Stone ore cluster derived from <paramref name="worldSeed"/> (no hardcoded coords).
    /// </summary>
    public bool ScanOrSeedSubterraneanSkyStoneVein(
        VoxelWorld? world,
        Vector3 probeCenter,
        int surfaceElevationY,
        ulong worldSeed,
        bool seedProceduralVeinIfMissing = false)
    {
        if (world == null)
        {
            return false;
        }

        int cx = (int)MathF.Floor(probeCenter.X);
        int cz = (int)MathF.Floor(probeCenter.Z);
        int maxScanY = Math.Max(4, surfaceElevationY - 4);
        int minScanY = Math.Max(2, surfaceElevationY - 28);

        for (int y = maxScanY; y >= minScanY; y -= 2)
        {
            for (int dz = -10; dz <= 10; dz += 2)
            {
                for (int dx = -10; dx <= 10; dx += 2)
                {
                    var v = world.GetVoxel(cx + dx, y, cz + dz);
                    if (v.IsSolid && v.Material == MaterialId.OreSkyStone)
                    {
                        _skyStoneState.VeinLocated = 1;
                        _skyStoneState.NearestVeinX = cx + dx;
                        _skyStoneState.NearestVeinY = y;
                        _skyStoneState.NearestVeinZ = cz + dz;
                        return true;
                    }
                }
            }
        }

        if (!seedProceduralVeinIfMissing)
        {
            return false;
        }

        // Deterministic hash offset from worldSeed (zero System.Random, zero hardcoded coordinates)
        ulong h = Mix64(worldSeed ^ (ulong)(uint)cx ^ ((ulong)(uint)cz << 32));
        int offsetX = (int)(h % 13UL) - 6;
        int offsetZ = (int)((h >> 8) % 13UL) - 6;
        int veinY = Math.Clamp(surfaceElevationY - 8 - (int)((h >> 16) % 7UL), 4, Math.Max(5, surfaceElevationY - 4));
        int veinX = cx + offsetX;
        int veinZ = cz + offsetZ;

        for (int dy = -1; dy <= 1; dy++)
        {
            for (int dz = -1; dz <= 1; dz++)
            {
                for (int dx = -1; dx <= 1; dx++)
                {
                    if ((dx * dx + dy * dy + dz * dz) <= 1)
                    {
                        world.SetVoxel(
                            veinX + dx,
                            veinY + dy,
                            veinZ + dz,
                            Voxel.CreateSolid(MaterialId.OreSkyStone, temperatureK: 285, bioluminescence: 48));
                    }
                }
            }
        }

        _skyStoneState.VeinLocated = 1;
        _skyStoneState.NearestVeinX = veinX;
        _skyStoneState.NearestVeinY = veinY;
        _skyStoneState.NearestVeinZ = veinZ;
        return true;
    }

    /// <summary>
    /// Advances Sky-Stone ore discovery &amp; reverse-engineering when mining/studying <see cref="MaterialId.OreSkyStone"/>
    /// or learning from Sky Nomad traders, unlocking the shuttered lift harness at 1.0 progress.
    /// </summary>
    public bool RecordSkyStoneOreDiscovery(float oreMassKg, float reverseEngineeringDelta01, float equilibriumAltitudeY)
    {
        _skyStoneState.DiscoveredOreKg += MathF.Max(0.0f, oreMassKg);
        _skyStoneState.ReverseEngineeringProgress01 = Math.Clamp(
            _skyStoneState.ReverseEngineeringProgress01 + MathF.Max(0.0f, reverseEngineeringDelta01),
            0.0f,
            1.0f);
        if (equilibriumAltitudeY > 0.0f)
        {
            _skyStoneState.TargetEquilibriumY = equilibriumAltitudeY;
        }

        if (_skyStoneState.ReverseEngineeringProgress01 >= 1.0f)
        {
            _skyStoneState.HarnessUnlocked = 1;
            _gliderState.HasSkyStoneHarnessUnlocked = 1;
            return true;
        }

        return false;
    }

    public void ConfigureGliderAndSkyStone(bool deployed, float shutterOpen01, float equilibriumY, float ballastKg = 14.0f)
    {
        _gliderState.IsGliderDeployed = deployed ? (byte)1 : (byte)0;
        _gliderState.ShutterOpen01 = Math.Clamp(shutterOpen01, 0.0f, 1.0f);
        _gliderState.SkyStoneBallastKg = MathF.Max(0.0f, ballastKg);
        if (equilibriumY > 0.0f)
        {
            _skyStoneState.TargetEquilibriumY = equilibriumY;
        }
    }

    /// <summary>
    /// Steps thermal gliding + <see cref="AtmosphericThermalColumnSampler"/> wind/thermals +
    /// altitude-locked Sky-Stone spring force (<c>F_y = k_mag * (Y_eq - y) * shutter</c>).
    /// </summary>
    public void StepGliderAndSkyStone(
        VoxelWorld? world,
        in EnvironmentalRenderState environment,
        Vector3 position,
        Vector3 velocity,
        float dt)
    {
        float safeDt = Math.Clamp(dt, 1e-4f, 0.05f);
        _gliderState.Position = position;
        _gliderState.Velocity = velocity;

        Vector3 windAndThermal = AtmosphericThermalColumnSampler.SampleWindAndThermalVelocity(world, in environment, position);
        ThermalGliderAndSkyStoneEngine.StepGliderTick(ref _gliderState, windAndThermal, safeDt);

        float springForceY = EvaluateAltitudeLockedSkyStoneForceY(in _skyStoneState, _gliderState.Position.Y, _gliderState.ShutterOpen01);
        _skyStoneState.LastMagneticForceYNewtons = springForceY;

        if (MathF.Abs(springForceY) > 1e-4f)
        {
            float totalMass = MathF.Max(20.0f, _gliderState.BodyMassKg + _gliderState.SkyStoneBallastKg);
            float accelY = springForceY / totalMass;
            _gliderState.Velocity = new Vector3(_gliderState.Velocity.X, _gliderState.Velocity.Y + (accelY * safeDt), _gliderState.Velocity.Z);
            _gliderState.Position = new Vector3(_gliderState.Position.X, _gliderState.Position.Y + (accelY * safeDt * safeDt * 0.5f), _gliderState.Position.Z);
        }
    }

    // =========================================================================
    // R1 / CD-3: Combat Grapple-Throw, Wall-Slam Fracture & Boss Gauntlet
    // =========================================================================

    public void RespawnCombatTarget(Vector3 position, float maxHp = 180.0f, float massKg = 82.0f)
    {
        _combatTarget.Position = position;
        _combatTarget.Velocity = Vector3.Zero;
        _combatTarget.MassKg = MathF.Max(15.0f, massKg);
        _combatTarget.MaxHp = MathF.Max(20.0f, maxHp);
        _combatTarget.Hp = _combatTarget.MaxHp;
        _combatTarget.StaggerGauge = 0.0f;
        _combatTarget.IsAlive = 1;
        _combatTarget.IsGrappled = 0;
        _combatTarget.IsThrown = 0;
        _combatTarget.LastWallSlamFractured = 0;
        _combatTarget.LastWallSlamDamage = 0.0f;
        _combatTarget.Joint = default;
    }

    public bool TryAttachCombatGrapple(ulong heroEntityId = 1UL, float maxRangeMeters = 14.0f)
    {
        if (_combatTarget.IsAlive == 0)
        {
            return false;
        }

        float dist = Vector3.Distance(_gliderState.Position, _combatTarget.Position);
        if (dist > maxRangeMeters)
        {
            return false;
        }

        _combatTarget.Joint = new PhysicalGrappleJoint(
            attackerEntityId: heroEntityId,
            defenderEntityId: _combatTarget.EntityId,
            attackerSocketId: 10,
            defenderSocketId: 5,
            restDistanceMeters: Math.Clamp(dist * 0.65f, 1.2f, 4.5f),
            springStiffnessK: 420.0f,
            dampingCoefficient: 28.0f,
            maxTensionBreakForce: 2800.0f);
        _combatTarget.IsGrappled = 1;
        _combatTarget.IsThrown = 0;
        return true;
    }

    /// <summary>
    /// Releases an active entity grapple with a momentum-conserving throw impulse via
    /// <see cref="PhysicalGrappleJoint.ReleaseThrowImpulse"/> and returns Hero recoil velocity.
    /// </summary>
    public bool ReleaseCombatGrappleThrow(
        Vector3 throwDirection,
        float throwImpulseNs,
        out Vector3 heroRecoilVelocity)
    {
        if (_combatTarget.IsAlive == 0 || _combatTarget.IsGrappled == 0)
        {
            heroRecoilVelocity = Vector3.Zero;
            return false;
        }

        _combatTarget.Joint.ReleaseThrowImpulse(
            throwImpulseNs,
            in throwDirection,
            _gliderState.BodyMassKg,
            _combatTarget.MassKg,
            out heroRecoilVelocity,
            out Vector3 targetThrowVel);

        _combatTarget.Velocity += targetThrowVel;
        _combatTarget.IsGrappled = 0;
        _combatTarget.IsThrown = 1;
        _combatTarget.LastWallSlamFractured = 0;
        return true;
    }

    /// <summary>
    /// Steps grappled/thrown combat target kinematics and evaluates swept wall-slam voxel fracture
    /// through <see cref="VoxelWorld.MineVoxelWithStriker"/> (<see cref="UniversalKineticStrikerEngine"/>).
    /// </summary>
    public int StepCombatGrappleTarget(VoxelWorld? world, Vector3 heroPos, Vector3 heroVel, float dt)
    {
        if (_combatTarget.IsAlive == 0)
        {
            return 0;
        }

        float safeDt = Math.Clamp(dt, 1e-4f, 0.05f);
        int mutatedVoxels = 0;

        if (_combatTarget.IsGrappled != 0 && _combatTarget.Joint.IsActive != 0)
        {
            Vector3 forceOnTarget = _combatTarget.Joint.EvaluateTension(
                in heroPos,
                in heroVel,
                in _combatTarget.Position,
                in _combatTarget.Velocity,
                out _);

            _combatTarget.Joint.CalculateDisplacements(
                in forceOnTarget,
                _gliderState.BodyMassKg,
                _combatTarget.MassKg,
                safeDt,
                out _,
                out Vector3 dispTarget);

            _combatTarget.Velocity += forceOnTarget * (safeDt / MathF.Max(1.0f, _combatTarget.MassKg));
            _combatTarget.Position += dispTarget;
            if (_combatTarget.Joint.IsActive == 0)
            {
                _combatTarget.IsGrappled = 0;
            }
        }

        if (_combatTarget.IsThrown != 0)
        {
            _combatTarget.Velocity += new Vector3(0.0f, -CrossbowBallisticEngine.StandardGravity * safeDt, 0.0f);
        }

        Vector3 stepDelta = _combatTarget.Velocity * safeDt;
        float stepDist = stepDelta.Length();

        if (world != null && stepDist > 1e-4f)
        {
            Vector3 dir = stepDelta / stepDist;
            if (VoxelRaycast.Cast(world, _combatTarget.Position, dir, stepDist + _combatTarget.RadiusM, out var hit, hitFluids: false))
            {
                float impactSpeed = _combatTarget.Velocity.Length();
                float normalImpactSpeed = MathF.Max(0.0f, -Vector3.Dot(_combatTarget.Velocity, hit.Normal));

                if (_combatTarget.IsThrown != 0 && normalImpactSpeed >= 4.5f)
                {
                    // Construct real StrikerGeometry from thrown body mass & velocity for wall-slam fracture
                    var slamStriker = new StrikerGeometry(
                        massKg: _combatTarget.MassKg,
                        velocityMs: normalImpactSpeed,
                        contactAreaMm2: 1800.0f,
                        sharpnessRatio: 0.45f,
                        strikerMaterial: MaterialId.Bone);

                    if (world.MineVoxelWithStriker(
                            hit.VoxelX,
                            hit.VoxelY,
                            hit.VoxelZ,
                            in slamStriker,
                            out _,
                            out var excOutcome,
                            macroWorkScale: 1.0f))
                    {
                        mutatedVoxels++;
                        _combatTarget.WallSlamFractureCount++;
                        _combatTarget.LastWallSlamFractured = 1;
                    }
                    else if (excOutcome.StrikeType == DfStrikeResultType.PlasticDeformation)
                    {
                        mutatedVoxels++;
                    }

                    float slamDamage = MathF.Max(12.0f, 0.5f * _combatTarget.MassKg * normalImpactSpeed * normalImpactSpeed * 0.025f);
                    _combatTarget.LastWallSlamDamage = slamDamage;
                    _combatTarget.Hp = MathF.Max(0.0f, _combatTarget.Hp - slamDamage);
                    _combatTarget.StaggerGauge = MathF.Min(100.0f, _combatTarget.StaggerGauge + normalImpactSpeed * 5.0f);
                    if (_combatTarget.Hp <= 0.0f)
                    {
                        _combatTarget.IsAlive = 0;
                    }
                }

                // Rebound / slide along wall normal
                float vn = Vector3.Dot(_combatTarget.Velocity, hit.Normal);
                if (vn < 0.0f)
                {
                    _combatTarget.Velocity -= 1.25f * vn * hit.Normal;
                }
                _combatTarget.Velocity *= 0.55f;
                Vector3 hitPoint = _combatTarget.Position + (dir * hit.Distance);
                _combatTarget.Position = hitPoint + (hit.Normal * _combatTarget.RadiusM);
                _combatTarget.IsThrown = 0;
                return mutatedVoxels;
            }
        }

        _combatTarget.Position += stepDelta;
        _combatTarget.Velocity *= MathF.Exp(-2.2f * safeDt);
        if (_combatTarget.IsThrown != 0 && _combatTarget.Velocity.LengthSquared() < 0.25f)
        {
            _combatTarget.IsThrown = 0;
        }

        return mutatedVoxels;
    }

    public void TriggerHeroParry(ulong microTick)
    {
        _parryIssuedTick = microTick;
        _parryWindowExpiresAtTick = microTick + ParryWindowTicks;
    }

    /// <summary>
    /// Executes a Hero counter-strike or finisher on the Arena Boss Gauntlet when in counter window or finisher-vulnerable.
    /// </summary>
    public bool ExecuteHeroCounterOrFinisher(ulong microTick, float baseWeaponDamage = 55.0f)
    {
        if (_bossArena.Core.Phase == BossGauntletPhase.Defeated)
        {
            return false;
        }

        bool isFinisher = _bossArena.Core.FinisherVulnerable != 0;
        bool isCounter = _counterWindowTicksRemaining > 0;
        if (!isFinisher && !isCounter)
        {
            return false;
        }

        float effectiveDamage = isFinisher ? baseWeaponDamage * 2.25f : baseWeaponDamage * 1.45f;
        float staggerDelta = isFinisher ? 0.0f : 32.0f;

        MomentumParryAndBossGauntletEngine.StepBossGauntletHit(
            ref _bossArena.Core,
            effectiveDamage,
            staggerDelta,
            microTick);

        if (isFinisher)
        {
            _totalFinishersExecuted++;
            _bossArena.ActionPhase = _bossArena.Core.Phase == BossGauntletPhase.Defeated
                ? BossGauntletActionPhase.Defeated
                : BossGauntletActionPhase.Recovery;
            _bossArena.PhaseTimerTicks = 40;
        }

        if (isCounter)
        {
            _counterWindowTicksRemaining = 0;
        }

        // Apply physical knockback impulse along hero -> boss vector
        Vector3 away = _bossArena.Position - _gliderState.Position;
        away.Y = 0.0f;
        Vector3 dir = away.LengthSquared() > 1e-4f ? Vector3.Normalize(away) : -Vector3.UnitZ;
        _bossArena.Velocity += dir * (isFinisher ? 9.5f : 5.0f);
        return true;
    }

    public void StepBossGauntlet(ulong microTick, Vector3 heroPos, float dt)
    {
        if (_bossArena.Core.Phase == BossGauntletPhase.Defeated)
        {
            _bossArena.ActionPhase = BossGauntletActionPhase.Defeated;
            return;
        }

        if (_counterWindowTicksRemaining > 0)
        {
            _counterWindowTicksRemaining--;
        }

        float safeDt = Math.Clamp(dt, 1e-4f, 0.05f);
        _bossArena.Position += _bossArena.Velocity * safeDt;
        _bossArena.Velocity *= MathF.Exp(-4.5f * safeDt);

        float phaseSpeedScale = _bossArena.Core.Phase switch
        {
            BossGauntletPhase.Phase2Enraged => 1.25f,
            BossGauntletPhase.Phase3Desperation => 1.50f,
            _ => 1.0f,
        };

        if (_bossArena.Core.FinisherVulnerable != 0 && _bossArena.ActionPhase != BossGauntletActionPhase.Staggered)
        {
            _bossArena.ActionPhase = BossGauntletActionPhase.Staggered;
            _bossArena.PhaseTimerTicks = 120;
        }

        if (_bossArena.PhaseTimerTicks > 0)
        {
            _bossArena.PhaseTimerTicks--;
        }

        switch (_bossArena.ActionPhase)
        {
            case BossGauntletActionPhase.Idle:
                if (_bossArena.PhaseTimerTicks <= 0)
                {
                    _bossArena.ActionPhase = BossGauntletActionPhase.Windup;
                    _bossArena.PhaseTimerTicks = Math.Max(14, (int)MathF.Round(26 / phaseSpeedScale));
                    _bossArena.LastAttackStartTick = microTick;
                    _bossArena.StrikeEvaluatedThisSwing = 0;
                    Vector3 toHero = heroPos - _bossArena.Position;
                    Vector3 dir = toHero.LengthSquared() > 1e-4f ? Vector3.Normalize(toHero) : Vector3.UnitZ;
                    _bossArena.StrikeVelocity = dir * (14.0f * phaseSpeedScale);
                }
                break;

            case BossGauntletActionPhase.Windup:
                if (_bossArena.PhaseTimerTicks <= 0)
                {
                    _bossArena.ActionPhase = BossGauntletActionPhase.ActiveStrike;
                    _bossArena.PhaseTimerTicks = 10;
                }
                break;

            case BossGauntletActionPhase.ActiveStrike:
                if (_bossArena.StrikeEvaluatedThisSwing == 0)
                {
                    _bossArena.StrikeEvaluatedThisSwing = 1;
                    bool parryActive = microTick <= _parryWindowExpiresAtTick;
                    float timingError = parryActive
                        ? MathF.Abs((long)microTick - (long)_parryIssuedTick) * TickSeconds
                        : DefaultParryWindowSeconds + 0.25f;

                    MomentumParryAndBossGauntletEngine.EvaluateMomentumParry(
                        in _bossArena.StrikeVelocity,
                        _bossArena.MassKg,
                        _gliderState.BodyMassKg,
                        timingError,
                        DefaultParryWindowSeconds,
                        out _lastParryOutcome);

                    if (_lastParryOutcome.Deflected != 0)
                    {
                        _totalParriesSucceeded++;
                        _counterWindowTicksRemaining = _lastParryOutcome.CounterWindowTicks;
                        float staggerGain = _lastParryOutcome.IsPerfectMomentumParry != 0 ? 45.0f : 25.0f;
                        MomentumParryAndBossGauntletEngine.StepBossGauntletHit(
                            ref _bossArena.Core,
                            incomingDamage: _lastParryOutcome.IsPerfectMomentumParry != 0 ? 18.0f : 8.0f,
                            staggerDelta: staggerGain,
                            microTick);

                        Vector3 recoilDir = _bossArena.StrikeVelocity.LengthSquared() > 1e-4f
                            ? -Vector3.Normalize(_bossArena.StrikeVelocity)
                            : -Vector3.UnitZ;
                        _bossArena.Velocity += recoilDir * (_lastParryOutcome.AttackerRecoilImpulseNs / MathF.Max(1.0f, _bossArena.MassKg));

                        if (_bossArena.Core.FinisherVulnerable != 0)
                        {
                            _bossArena.ActionPhase = BossGauntletActionPhase.Staggered;
                            _bossArena.PhaseTimerTicks = 120;
                            break;
                        }
                    }
                }

                if (_bossArena.PhaseTimerTicks <= 0)
                {
                    _bossArena.ActionPhase = BossGauntletActionPhase.Recovery;
                    _bossArena.PhaseTimerTicks = Math.Max(18, (int)MathF.Round(30 / phaseSpeedScale));
                }
                break;

            case BossGauntletActionPhase.Recovery:
                if (_bossArena.PhaseTimerTicks <= 0)
                {
                    _bossArena.ActionPhase = BossGauntletActionPhase.Idle;
                    _bossArena.PhaseTimerTicks = Math.Max(16, (int)MathF.Round(35 / phaseSpeedScale));
                }
                break;

            case BossGauntletActionPhase.Staggered:
                if (_bossArena.PhaseTimerTicks <= 0)
                {
                    _bossArena.Core.FinisherVulnerable = 0;
                    _bossArena.Core.StaggerGauge = 0.0f;
                    _bossArena.ActionPhase = BossGauntletActionPhase.Idle;
                    _bossArena.PhaseTimerTicks = 24;
                }
                break;
        }
    }

    // =========================================================================
    // R3 / CD-4: Wind-Deflected Elemental Ballistics, Lattice Injection & Runes
    // =========================================================================

    public void SetRuneLoadout(
        in SimRuneCoreRecord primary,
        in SimRuneCoreRecord modifier,
        in SimRuneCoreRecord catalyst)
    {
        _runeLoadout.Primary = primary;
        _runeLoadout.Modifier = modifier;
        _runeLoadout.Catalyst = catalyst;
        MergeCurrentLoadout(out _);
    }

    /// <summary>
    /// Merges the 3-slot <see cref="SimRuneCoreRecord"/> loadout using <see cref="SimRuneCoreEngine.MergeRuneCores"/>
    /// plus Catalyst slot scaling into <see cref="MergedRuneAbility"/>.
    /// </summary>
    public void MergeCurrentLoadout(out MergedRuneAbility merged)
    {
        SimRuneCoreEngine.MergeRuneCores(in _runeLoadout.Primary, in _runeLoadout.Modifier, out merged);

        // Apply 3rd slot (Catalyst) power/range/energy modulation deterministically
        float catalystFactor = 1.0f + Math.Clamp(_runeLoadout.Catalyst.BasePower / 100.0f, 0.05f, 0.50f);
        merged.CombinedPower *= catalystFactor;
        merged.RangeMeters = MathF.Max(merged.RangeMeters, _runeLoadout.Catalyst.RangeMeters);
        merged.CombinedEnergyCost = MathF.Max(2.0f, merged.CombinedEnergyCost + (_runeLoadout.Catalyst.EnergyCost * 0.35f));

        _runeLoadout.LastMerged = merged;
    }

    public bool TryCastMergedRuneProjectile(
        Vector3 muzzlePosition,
        Vector3 aimDirection,
        float muzzleSpeedMs = 46.0f,
        bool bypassCooldownAndEnergy = false)
    {
        if (aimDirection.LengthSquared() <= 1e-6f)
        {
            return false;
        }

        MergeCurrentLoadout(out var merged);
        if (!bypassCooldownAndEnergy)
        {
            if (_runeLoadout.CooldownTicksRemaining > 0 || _runeLoadout.HeroEnergy < merged.CombinedEnergyCost)
            {
                return false;
            }
            _runeLoadout.HeroEnergy = MathF.Max(0.0f, _runeLoadout.HeroEnergy - merged.CombinedEnergyCost);
            _runeLoadout.CooldownTicksRemaining = Math.Max(8, merged.CombinedCastTicks);
        }

        int slot = FindFreeProjectileSlot();
        if (slot < 0)
        {
            return false;
        }

        Vector3 dir = Vector3.Normalize(aimDirection);
        var bolt = new CrossbowBoltState(
            _nextProjectileId++,
            muzzlePosition,
            dir * MathF.Max(8.0f, muzzleSpeedMs),
            massKg: 0.085f,
            tipMaterial: MaterialId.MetalSteel,
            shaftMaterial: MaterialId.WoodOak);
        // Slightly larger drag area so atmospheric crosswind deflection is physical and visible
        bolt.DragCoefficient = 0.28f;
        bolt.CrossSectionalAreaM2 = 0.0012f;

        _projectiles[slot] = new ElementalBallisticProjectile
        {
            Bolt = bolt,
            PrimaryElement = merged.PrimaryElement,
            SecondaryElement = merged.SecondaryElement,
            DeliveryShape = merged.DeliveryShape,
            Synergy = merged.Synergy,
            Power = merged.CombinedPower,
            BlastRadiusM = merged.DeliveryShape == RuneDeliveryShape.Nova ? 2.5f : 1.5f,
            ThermalDeltaK = 140,
            Active = 1,
        };
        return true;
    }

    /// <summary>
    /// Steps all active elemental projectiles with wind-deflected relative air drag, swept voxel collision
    /// (including <c>hitFluids: true</c> so Cryo bolts freeze water into walkable <see cref="MaterialId.SolidIce"/> bridges),
    /// <see cref="BallisticElementalCoupler"/> world updates, and <see cref="UniversalPhysicsEngine"/> lattice injection (<c>R3</c>).
    /// </summary>
    public int StepElementalProjectiles(
        VoxelWorld? voxelWorld,
        UniversalPhysicsEngine? physicsLattice,
        Vector3 latticeOriginWorld,
        in EnvironmentalRenderState environment,
        ulong microTick,
        float dt)
    {
        float safeDt = Math.Clamp(dt, 1e-4f, 0.05f);
        if (_runeLoadout.CooldownTicksRemaining > 0)
        {
            _runeLoadout.CooldownTicksRemaining--;
        }
        _runeLoadout.HeroEnergy = MathF.Min(_runeLoadout.MaxHeroEnergy, _runeLoadout.HeroEnergy + (12.0f * safeDt));

        Vector3 windVel = environment.WindVelocity;
        int totalWorldMutations = 0;

        for (int i = 0; i < _projectiles.Length; i++)
        {
            ref var proj = ref _projectiles[i];
            if (proj.Active == 0 || !proj.Bolt.IsInFlight)
            {
                proj.Active = 0;
                continue;
            }

            // Wind-deflected aerodynamic drag: F_drag = -0.5 * rho * |v_rel| * v_rel * Cd * A
            Vector3 relVel = proj.Bolt.Velocity - windVel;
            float relSpeed = relVel.Length();
            Vector3 dragAccel = Vector3.Zero;
            if (relSpeed > 1e-3f)
            {
                float dragForce = 0.5f * CrossbowBallisticEngine.StandardAirDensity * relSpeed * relSpeed *
                                  proj.Bolt.DragCoefficient * proj.Bolt.CrossSectionalAreaM2;
                dragAccel = -(relVel / relSpeed) * (dragForce / MathF.Max(0.01f, proj.Bolt.MassKg));
            }

            Vector3 gravityAccel = new(0.0f, -CrossbowBallisticEngine.StandardGravity, 0.0f);
            Vector3 netAccel = gravityAccel + dragAccel;

            Vector3 startPos = proj.Bolt.Position;
            Vector3 disp = (proj.Bolt.Velocity * safeDt) + (0.5f * netAccel * safeDt * safeDt);
            float dispLen = disp.Length();

            // Check Boss / CombatTarget proximity impact first
            if (_combatTarget.IsAlive != 0 &&
                Vector3.DistanceSquared(startPos, _combatTarget.Position) <= (_combatTarget.RadiusM + 0.6f) * (_combatTarget.RadiusM + 0.6f))
            {
                _combatTarget.Hp = MathF.Max(0.0f, _combatTarget.Hp - proj.Power * 0.6f);
                if (_combatTarget.Hp <= 0.0f) _combatTarget.IsAlive = 0;
                InjectIntoUniversalPhysicsLattice(physicsLattice, latticeOriginWorld, startPos, proj.PrimaryElement, proj.ThermalDeltaK);
                proj.Active = 0;
                continue;
            }

            if (_bossArena.Core.Phase != BossGauntletPhase.Defeated &&
                Vector3.DistanceSquared(startPos, _bossArena.Position) <= (_bossArena.RadiusM + 0.7f) * (_bossArena.RadiusM + 0.7f))
            {
                MomentumParryAndBossGauntletEngine.StepBossGauntletHit(
                    ref _bossArena.Core,
                    proj.Power * 0.55f,
                    staggerDelta: 12.0f,
                    microTick);
                InjectIntoUniversalPhysicsLattice(physicsLattice, latticeOriginWorld, startPos, proj.PrimaryElement, proj.ThermalDeltaK);
                proj.Active = 0;
                continue;
            }

            // Swept voxel hit (hitFluids: true so Cryo bolts hit water and freeze ice bridges!)
            if (voxelWorld != null && dispLen > 1e-4f)
            {
                Vector3 sweepDir = disp / dispLen;
                if (VoxelRaycast.Cast(voxelWorld, startPos, sweepDir, dispLen, out var hit, hitFluids: true))
                {
                    int radius = proj.DeliveryShape == RuneDeliveryShape.Nova ? 2 : 1;
                    int primaryDelta = BallisticElementalCoupler.InjectElementalImpact(
                        voxelWorld,
                        hit.VoxelX,
                        hit.VoxelY,
                        hit.VoxelZ,
                        proj.PrimaryElement,
                        radius,
                        proj.ThermalDeltaK);

                    int secondaryDelta = proj.SecondaryElement != proj.PrimaryElement
                        ? BallisticElementalCoupler.InjectElementalImpact(
                            voxelWorld,
                            hit.VoxelX,
                            hit.VoxelY,
                            hit.VoxelZ,
                            proj.SecondaryElement,
                            Math.Max(0, radius - 1),
                            (ushort)(proj.ThermalDeltaK / 2))
                        : 0;

                    if (proj.PrimaryElement == ElementalInjectionKind.Cryo || proj.SecondaryElement == ElementalInjectionKind.Cryo)
                    {
                        _frozenWaterCellsTotal += primaryDelta + secondaryDelta;
                    }
                    else if (proj.PrimaryElement == ElementalInjectionKind.Fire || proj.SecondaryElement == ElementalInjectionKind.Fire)
                    {
                        _meltedIceCellsTotal += primaryDelta + secondaryDelta;
                    }

                    totalWorldMutations += primaryDelta + secondaryDelta;
                    Vector3 hitPoint = startPos + (sweepDir * hit.Distance);

                    InjectIntoUniversalPhysicsLattice(
                        physicsLattice,
                        latticeOriginWorld,
                        hitPoint,
                        proj.PrimaryElement,
                        proj.ThermalDeltaK);

                    if (proj.SecondaryElement != proj.PrimaryElement)
                    {
                        InjectIntoUniversalPhysicsLattice(
                            physicsLattice,
                            latticeOriginWorld,
                            hitPoint,
                            proj.SecondaryElement,
                            (ushort)(proj.ThermalDeltaK / 2));
                    }

                    proj.Bolt.Position = hitPoint;
                    proj.Bolt.Velocity = Vector3.Zero;
                    proj.Bolt.Flags = 0x02;
                    proj.Active = 0;
                    continue;
                }
            }

            proj.Bolt.Position = startPos + disp;
            proj.Bolt.Velocity += netAccel * safeDt;
            proj.Bolt.FlightTimeSeconds += safeDt;
            proj.Bolt.KineticEnergyJoules = 0.5f * proj.Bolt.MassKg * proj.Bolt.Velocity.LengthSquared();

            if (proj.Bolt.FlightTimeSeconds > 6.0f)
            {
                proj.Active = 0;
            }
        }

        return totalWorldMutations;
    }

    /// <summary>
    /// R3 Lattice Elemental Injection: injects thermal, phase, and mechanical stress deltas directly into
    /// <see cref="UniversalPhysicsEngine"/> cells at the impact coordinate.
    /// </summary>
    public int InjectIntoUniversalPhysicsLattice(
        UniversalPhysicsEngine? lattice,
        Vector3 latticeOriginWorld,
        Vector3 impactWorldPos,
        ElementalInjectionKind element,
        ushort thermalDeltaK = 140)
    {
        if (lattice == null)
        {
            return 0;
        }

        int cx = (int)MathF.Floor(impactWorldPos.X - latticeOriginWorld.X);
        int cy = (int)MathF.Floor(impactWorldPos.Y - latticeOriginWorld.Y);
        int cz = (int)MathF.Floor(impactWorldPos.Z - latticeOriginWorld.Z);

        // Clamp onto lattice interior if impact occurred nearby so local thermal lattice always registers the impulse
        cx = Math.Clamp(cx, 1, lattice.DimX - 2);
        cy = Math.Clamp(cy, 1, lattice.DimY - 2);
        cz = Math.Clamp(cz, 1, lattice.DimZ - 2);

        int injected = 0;
        for (int dy = -1; dy <= 1; dy++)
        {
            for (int dz = -1; dz <= 1; dz++)
            {
                for (int dx = -1; dx <= 1; dx++)
                {
                    int lx = cx + dx;
                    int ly = cy + dy;
                    int lz = cz + dz;
                    if (!lattice.InBounds(lx, ly, lz))
                    {
                        continue;
                    }

                    UniversalCellState cell = lattice.GetCell(lx, ly, lz);
                    if (cell.IsEmpty)
                    {
                        cell = new UniversalCellState(
                            element == ElementalInjectionKind.Cryo
                                ? (ushort)MaterialId.LiquidWater
                                : (ushort)MaterialId.RockSandstone,
                            element == ElementalInjectionKind.Cryo
                                ? UniversalCellPhase.Liquid
                                : UniversalCellPhase.Solid,
                            massQuantity: 4,
                            temperatureK: 293);
                    }

                    switch (element)
                    {
                        case ElementalInjectionKind.Cryo:
                            cell.TemperatureK = (ushort)Math.Max(150, cell.TemperatureK - thermalDeltaK);
                            if (cell.MaterialCode == (ushort)MaterialId.LiquidWater && cell.TemperatureK < 273)
                            {
                                cell.MaterialCode = (ushort)MaterialId.SolidIce;
                                cell.PhaseState = UniversalCellPhase.Solid;
                            }
                            break;

                        case ElementalInjectionKind.Fire:
                            cell.TemperatureK = (ushort)Math.Min(3500, cell.TemperatureK + thermalDeltaK);
                            cell.Flags |= CellFlags.Ignited;
                            if (cell.MaterialCode == (ushort)MaterialId.SolidIce && cell.TemperatureK >= 273)
                            {
                                cell.MaterialCode = (ushort)MaterialId.LiquidWater;
                                cell.PhaseState = UniversalCellPhase.Liquid;
                            }
                            break;

                        case ElementalInjectionKind.Lightning:
                            cell.TemperatureK = (ushort)Math.Min(3500, cell.TemperatureK + (thermalDeltaK / 2));
                            cell.InternalStressKPa += 180.0f;
                            break;

                        case ElementalInjectionKind.Earth:
                            cell.InternalStressKPa += 420.0f;
                            cell.Velocity += new Vector3(0.0f, -2.5f, 0.0f);
                            break;
                    }

                    lattice.SetCell(lx, ly, lz, cell);
                    injected++;
                }
            }
        }

        _latticeInjectionsTotal += injected;
        return injected;
    }

    // =========================================================================
    // Unified 60Hz Step & Zero-GC Snapshot Projection
    // =========================================================================

    public int StepTick(
        ulong microTickIndex,
        VoxelWorld? voxelWorld,
        UniversalPhysicsEngine? physicsLattice,
        Vector3 latticeOriginWorld,
        in EnvironmentalRenderState environment,
        Vector3 heroPosition,
        Vector3 heroVelocity)
    {
        StepGliderAndSkyStone(voxelWorld, in environment, heroPosition, heroVelocity, TickSeconds);
        int worldMutations = StepCombatGrappleTarget(voxelWorld, heroPosition, heroVelocity, TickSeconds);
        StepBossGauntlet(microTickIndex, heroPosition, TickSeconds);
        worldMutations += StepElementalProjectiles(voxelWorld, physicsLattice, latticeOriginWorld, in environment, microTickIndex, TickSeconds);
        return worldMutations;
    }

    public int CopyActiveProjectiles(Span<ElementalProjectileRenderItem> destination)
    {
        int written = 0;
        for (int i = 0; i < _projectiles.Length && written < destination.Length; i++)
        {
            ref readonly var p = ref _projectiles[i];
            if (p.Active == 0) continue;
            destination[written++] = new ElementalProjectileRenderItem
            {
                Position = p.Bolt.Position,
                Velocity = p.Bolt.Velocity,
                PrimaryElement = p.PrimaryElement,
                Synergy = p.Synergy,
                Active = 1,
            };
        }
        return written;
    }

    public HeroTraversalCombatTelemetry BuildTelemetry(
        ulong microTick,
        in GrappleHookState heroGrapple,
        in ClimberState heroClimber,
        ClimbOutcome climbOutcome)
    {
        int activeProj = 0;
        for (int i = 0; i < _projectiles.Length; i++)
        {
            if (_projectiles[i].Active != 0) activeProj++;
        }

        return new HeroTraversalCombatTelemetry
        {
            MicroTick = microTick,
            HeroPosition = _gliderState.Position,
            HeroVelocity = _gliderState.Velocity,
            GrappleTensionN = heroGrapple.LastTensionN,
            GrappleShearRipOutCount = _grappleShearRipOutCount,
            ClimbStamina01 = heroClimber.Stamina01,
            ClimbGripRatio = heroClimber.GripRatio,
            ClimbOutcome = climbOutcome,
            GrappleAnchored = heroGrapple.IsAnchored ? (byte)1 : (byte)0,
            GrappleTaut = heroGrapple.RopeTaut ? (byte)1 : (byte)0,

            GliderDeployed = _gliderState.IsGliderDeployed,
            SkyStoneHarnessUnlocked = _skyStoneState.HarnessUnlocked,
            SkyStoneShutter01 = _gliderState.ShutterOpen01,
            SkyStoneForceYNewtons = _skyStoneState.LastMagneticForceYNewtons,
            SkyStoneEquilibriumY = _skyStoneState.TargetEquilibriumY,
            SkyStoneReverseEngineering01 = _skyStoneState.ReverseEngineeringProgress01,
            SkyStoneNearestVein = new Vector3(_skyStoneState.NearestVeinX, _skyStoneState.NearestVeinY, _skyStoneState.NearestVeinZ),
            SkyStoneVeinLocated = _skyStoneState.VeinLocated,

            BossPosition = _bossArena.Position,
            BossPhase = _bossArena.Core.Phase,
            BossActionPhase = _bossArena.ActionPhase,
            BossHp = _bossArena.Core.CurrentHp,
            BossMaxHp = _bossArena.Core.MaxHp,
            BossStagger = _bossArena.Core.StaggerGauge,
            BossMaxStagger = _bossArena.Core.MaxStaggerGauge,
            BossFinisherVulnerable = _bossArena.Core.FinisherVulnerable,
            LastParryDeflected = _lastParryOutcome.Deflected,
            LastParryPerfect = _lastParryOutcome.IsPerfectMomentumParry,
            CounterWindowTicksRemaining = _counterWindowTicksRemaining,
            TotalParriesSucceeded = _totalParriesSucceeded,
            TotalFinishersExecuted = _totalFinishersExecuted,

            GrappleTargetPosition = _combatTarget.Position,
            GrappleTargetVelocity = _combatTarget.Velocity,
            GrappleTargetAlive = _combatTarget.IsAlive,
            GrappleTargetGrappled = _combatTarget.IsGrappled,
            GrappleTargetThrown = _combatTarget.IsThrown,
            WallSlamFractureCount = _combatTarget.WallSlamFractureCount,

            ActiveProjectileCount = activeProj,
            FrozenWaterCellsTotal = _frozenWaterCellsTotal,
            MeltedIceCellsTotal = _meltedIceCellsTotal,
            LatticeInjectionsTotal = _latticeInjectionsTotal,
            LastMergedSynergy = _runeLoadout.LastMerged.Synergy,
            LastMergedPower = _runeLoadout.LastMerged.CombinedPower,
            HeroEnergy = _runeLoadout.HeroEnergy,
        };
    }

    private int FindFreeProjectileSlot()
    {
        for (int i = 0; i < _projectiles.Length; i++)
        {
            if (_projectiles[i].Active == 0)
            {
                return i;
            }
        }
        return -1;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static ulong Mix64(ulong z)
    {
        z += 0x9E3779B97F4A7C15UL;
        z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9UL;
        z = (z ^ (z >> 27)) * 0x94D049BB133111EBUL;
        return z ^ (z >> 31);
    }
}
