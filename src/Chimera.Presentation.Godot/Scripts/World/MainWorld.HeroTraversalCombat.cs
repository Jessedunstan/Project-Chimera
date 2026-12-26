using System;
using System.Numerics;
using Godot;
using Chimera.Core.Combat;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Micro.Combat;
using Chimera.Core.Micro.Magic;
using Chimera.Core.Physics;
using Chimera.Core.Physics.Traversal;
using Chimera.Core.Presentation;
using Chimera.Core.Voxels;
using GColor = Godot.Color;
using GVector3 = Godot.Vector3;
using SVector3 = System.Numerics.Vector3;

namespace Chimera.Presentation.Godot.World;

/// <summary>
/// Presentation &amp; simulation bridge for Phase E1 — Pillar 7A (<c>CD-1</c>–<c>CD-4</c>: Hero Physical Traversal &amp; Combat).
/// Wires <see cref="HeroTraversalCombatEngine"/> into <see cref="MainWorld"/> with lock-free
/// <see cref="DoubleBufferedSnapshot{TSnapshot}"/> telemetry, zero-allocation 60 Hz ticks,
/// <see cref="UniversalPhysicsEngine"/> lattice elemental injection, and <see cref="ImmediateMesh"/>
/// procedural voxel/ribbon rendering (zero <c>BoxMesh</c>/<c>SphereMesh</c> mockups).
/// </summary>
public partial class MainWorld
{
    public sealed class PhaseEHeroCombatSnapshotPacket
    {
        public HeroTraversalCombatTelemetry Telemetry;
        public readonly ElementalProjectileRenderItem[] Projectiles =
            new ElementalProjectileRenderItem[HeroTraversalCombatEngine.MaxActiveProjectiles];
        public int ProjectileCount;
    }

    private readonly object _phaseEHeroCombatLock = new();
    private readonly HeroTraversalCombatEngine _phaseECombatEngine = new();
    private readonly PhaseEHeroCombatSnapshotPacket[] _phaseECombatSnapshotPackets =
    {
        new PhaseEHeroCombatSnapshotPacket(),
        new PhaseEHeroCombatSnapshotPacket()
    };
    private int _phaseECombatSnapshotBufIdx;
    private DoubleBufferedSnapshot<PhaseEHeroCombatSnapshotPacket>? _phaseECombatSnapshotBuffer;
    private bool _phaseEHeroCombatInitialized;

    // Main-thread procedural ImmediateMesh presenter (zero BoxMesh/SphereMesh mockups)
    private ImmediateMesh? _phaseEOverlayImmediateMesh;
    private MeshInstance3D? _phaseEOverlayMeshInstance;

    /// <summary>Latest lock-free telemetry snapshot for Pillar 7A (<c>CD-1</c>–<c>CD-4</c>).</summary>
    public HeroTraversalCombatTelemetry PhaseEHeroTraversalCombatTelemetry =>
        _phaseECombatSnapshotBuffer != null
            ? _phaseECombatSnapshotBuffer.Current.Telemetry
            : default;

    internal bool TryGetPhaseECollisionTargets(
        out bool bossActive,
        out SVector3 bossFeetPos,
        out float bossRadius,
        out bool targetActive,
        out SVector3 targetFeetPos,
        out float targetRadius)
    {
        if (!_phaseEHeroCombatInitialized || _phaseECombatSnapshotBuffer == null)
        {
            bossActive = false;
            bossFeetPos = default;
            bossRadius = 0.0f;
            targetActive = false;
            targetFeetPos = default;
            targetRadius = 0.0f;
            return false;
        }

        ref readonly HeroTraversalCombatTelemetry t = ref _phaseECombatSnapshotBuffer.Current.Telemetry;
        bossActive = t.BossPhase != BossGauntletPhase.Defeated && t.BossHp > 0.0f;
        bossFeetPos = t.BossPosition;
        bossRadius = 1.05f;
        targetActive = t.GrappleTargetAlive != 0;
        targetFeetPos = t.GrappleTargetPosition;
        targetRadius = 0.58f;
        return bossActive || targetActive;
    }

    /// <summary>
    /// Initializes Phase E1 Hero Traversal &amp; Combat state around the procedural shelter terrain,
    /// scans/seeds subterranean <see cref="MaterialId.OreSkyStone"/> veins, and prepares the lock-free snapshot buffer.
    /// </summary>
    public void InitPhaseEHeroTraversalCombat()
    {
        _phaseECombatSnapshotBuffer ??= new DoubleBufferedSnapshot<PhaseEHeroCombatSnapshotPacket>(_phaseECombatSnapshotPackets[0]);

        SVector3 origin;
        float heroMassKg;
        GrappleHookState grappleCopy;
        ClimberState climberCopy;
        ClimbOutcome climbOutcomeCopy;

        lock (_heroInputLock)
        {
            origin = _heroKinematicBody.Position != SVector3.Zero
                ? _heroKinematicBody.Position
                : new SVector3(_shelterCenterPos.X, _shelterCenterPos.Y + 1.6f, _shelterCenterPos.Z);
            heroMassKg = HeroTotalMassKg();
            grappleCopy = _heroGrapple;
            climberCopy = _heroClimber;
            climbOutcomeCopy = _lastHeroClimbOutcome;
        }

        int surfaceY = _stratigraphy != null
            ? _stratigraphy.GetSurfaceElevation((int)MathF.Floor(origin.X), (int)MathF.Floor(origin.Z))
            : (int)MathF.Floor(_shelterCenterPos.Y);

        lock (_phaseEHeroCombatLock)
        {
            _phaseECombatEngine.Reset(origin, heroMassKg);
            if (_voxelWorld != null)
            {
                bool found = _phaseECombatEngine.ScanOrSeedSubterraneanSkyStoneVein(
                    _voxelWorld,
                    origin,
                    surfaceY,
                    _config.Seed,
                    seedProceduralVeinIfMissing: true);
                if (found)
                {
                    RequestRemesh(RemeshWriter.Spells);
                }
            }

            PublishPhaseECombatSnapshotLocked(0UL, in grappleCopy, in climberCopy, climbOutcomeCopy);
            _phaseEHeroCombatInitialized = true;
        }

        EnsurePhaseEOverlayNode();
        GD.Print($"[Chimera.PhaseE1] Initialized HeroTraversalCombatEngine at ({origin.X:F1}, {origin.Y:F1}, {origin.Z:F1}), SkyStoneVein={_phaseECombatEngine.SkyStoneState.VeinLocated}.");
    }

    /// <summary>
    /// 60 Hz simulation step for Pillar 7A (<c>CD-1</c>–<c>CD-4</c>):
    /// evaluates grapple voxel shear retention, thermal gliding + Sky-Stone spring lift,
    /// combat grapple-throw wall-slam fractures, boss gauntlet momentum parries,
    /// and wind-deflected elemental ballistics with <see cref="UniversalPhysicsEngine"/> lattice coupling.
    /// Zero steady-state heap allocations.
    /// </summary>
    public void StepPhaseEHeroTraversalCombat(ulong microTick)
    {
        if (!_phaseEHeroCombatInitialized)
        {
            InitPhaseEHeroTraversalCombat();
        }

        SVector3 heroPos;
        SVector3 heroVel;
        GrappleHookState grappleCopy;
        ClimberState climberCopy;
        ClimbOutcome climbOutcomeCopy;
        Chimera.Core.Voxels.Voxel anchorVoxel = Chimera.Core.Voxels.Voxel.Air;
        bool checkAnchorShear = false;

        lock (_heroInputLock)
        {
            heroPos = _heroKinematicBody.Position;
            heroVel = _heroKinematicBody.Velocity;
            grappleCopy = _heroGrapple;
            climberCopy = _heroClimber;
            climbOutcomeCopy = _lastHeroClimbOutcome;

            if (_heroGrapple.IsAnchored && _heroGrapple.RopeTaut && _voxelWorld != null)
            {
                SVector3 probe = _heroGrapple.Anchor - (_heroGrapple.AnchorNormal * 0.05f);
                anchorVoxel = _voxelWorld.GetVoxel(
                    (int)MathF.Floor(probe.X),
                    (int)MathF.Floor(probe.Y),
                    (int)MathF.Floor(probe.Z));
                checkAnchorShear = true;
            }
        }

        EnvironmentalRenderState env = _snapshotBuffer?.Current?.Environment ?? default;
        SVector3 latticeOrigin = new(_shelterCenterPos.X - 8.0f, _shelterCenterPos.Y - 8.0f, _shelterCenterPos.Z - 8.0f);

        lock (_phaseEHeroCombatLock)
        {
            if (checkAnchorShear)
            {
                var shearResult = _phaseECombatEngine.EvaluateVoxelAnchorShearRetention(
                    in anchorVoxel,
                    ref grappleCopy,
                    grappleCopy.LastTensionN);
                if (shearResult.ToreOut != 0)
                {
                    lock (_heroInputLock)
                    {
                        _heroGrapple = grappleCopy;
                    }
                }
            }

            int worldMutations = _phaseECombatEngine.StepTick(
                microTick,
                _voxelWorld,
                _universalPhysicsEngine,
                latticeOrigin,
                in env,
                heroPos,
                heroVel);

            if (worldMutations > 0)
            {
                RequestRemesh(RemeshWriter.Spells);
            }

            // Mirror glider & Sky-Stone lift back onto MainWorld's glider bridge field when deployed
            if (_phaseECombatEngine.GliderState.IsGliderDeployed != 0)
            {
                _heroGliderState = _phaseECombatEngine.GliderState;
            }

            PublishPhaseECombatSnapshotLocked(microTick, in grappleCopy, in climberCopy, climbOutcomeCopy);
        }
    }

    /// <summary>
    /// Main-thread frame presentation for Pillar 7A (<c>CD-1</c>–<c>CD-4</c>).
    /// Consumes the lock-free <see cref="PhaseEHeroCombatSnapshotPacket"/> and draws procedural
    /// <see cref="ImmediateMesh"/> triangle geometry (zero <c>BoxMesh</c>/<c>SphereMesh</c> mockups).
    /// </summary>
    public void RenderPhaseEHeroTraversalCombat()
    {
        if (_phaseECombatSnapshotBuffer == null)
        {
            return;
        }

        EnsurePhaseEOverlayNode();
        if (_phaseEOverlayImmediateMesh == null || _phaseEOverlayMeshInstance == null)
        {
            return;
        }

        PhaseEHeroCombatSnapshotPacket packet = _phaseECombatSnapshotBuffer.Current;
        ref readonly HeroTraversalCombatTelemetry t = ref packet.Telemetry;

        _phaseEOverlayImmediateMesh.ClearSurfaces();

        bool hasAnythingToDraw =
            t.GliderDeployed != 0 ||
            t.BossPhase != BossGauntletPhase.Defeated ||
            t.GrappleTargetAlive != 0 ||
            t.SkyStoneVeinLocated != 0 ||
            packet.ProjectileCount > 0;

        if (!hasAnythingToDraw)
        {
            _phaseEOverlayMeshInstance.Visible = false;
            return;
        }

        _phaseEOverlayMeshInstance.Visible = true;
        _phaseEOverlayImmediateMesh.SurfaceBegin(Mesh.PrimitiveType.Triangles);

        // 1. CD-2 Thermal Glider swept delta wings & Sky-Stone diamagnetic ring
        if (t.GliderDeployed != 0)
        {
            GVector3 hPos = ToGodotVec(t.HeroPosition) + new GVector3(0.0f, 1.55f, 0.0f);
            GColor wingColor = t.SkyStoneHarnessUnlocked != 0
                ? new GColor(0.25f, 0.88f, 0.96f, 0.92f)
                : new GColor(0.84f, 0.72f, 0.45f, 0.92f);

            GVector3 nose = hPos + new GVector3(0.0f, 0.12f, -1.15f);
            GVector3 tail = hPos + new GVector3(0.0f, 0.05f, 0.45f);
            GVector3 leftTip = hPos + new GVector3(-1.45f, -0.08f, 0.65f);
            GVector3 rightTip = hPos + new GVector3(1.45f, -0.08f, 0.65f);
            EmitPhaseETriangle(_phaseEOverlayImmediateMesh, nose, leftTip, tail, wingColor);
            EmitPhaseETriangle(_phaseEOverlayImmediateMesh, nose, tail, rightTip, wingColor);

            if (t.SkyStoneShutter01 > 0.01f)
            {
                GColor skyRing = new(0.20f, 0.95f, 1.0f, 0.85f);
                EmitPhaseEHexRing(_phaseEOverlayImmediateMesh, hPos - new GVector3(0.0f, 0.35f, 0.0f), 0.75f + (t.SkyStoneShutter01 * 0.35f), 0.045f, skyRing);
            }
        }

        // 2. CD-3 Multi-Phase Boss Gauntlet Guardian (faceted voxelized golem + telegraph/stagger ring)
        if (t.BossPhase != BossGauntletPhase.Defeated)
        {
            GVector3 bPos = ToGodotVec(t.BossPosition);
            GColor bossBodyColor = t.BossActionPhase switch
            {
                BossGauntletActionPhase.Windup => new GColor(1.0f, 0.65f, 0.15f, 1.0f),
                BossGauntletActionPhase.ActiveStrike => new GColor(1.0f, 0.22f, 0.22f, 1.0f),
                BossGauntletActionPhase.Staggered => new GColor(0.35f, 0.85f, 1.0f, 1.0f),
                _ => t.BossPhase switch
                {
                    BossGauntletPhase.Phase2Enraged => new GColor(0.88f, 0.32f, 0.22f, 1.0f),
                    BossGauntletPhase.Phase3Desperation => new GColor(0.85f, 0.12f, 0.45f, 1.0f),
                    _ => new GColor(0.62f, 0.66f, 0.74f, 1.0f),
                },
            };

            // Torso + helm + pauldrons assembled as discrete micro-voxel prisms
            EmitPhaseEVoxelCube(_phaseEOverlayImmediateMesh, bPos + new GVector3(0.0f, 0.95f, 0.0f), new GVector3(0.55f, 0.70f, 0.42f), bossBodyColor);
            EmitPhaseEVoxelCube(_phaseEOverlayImmediateMesh, bPos + new GVector3(0.0f, 1.95f, 0.0f), new GVector3(0.34f, 0.34f, 0.34f), bossBodyColor * 1.15f);
            EmitPhaseEVoxelCube(_phaseEOverlayImmediateMesh, bPos + new GVector3(-0.78f, 1.25f, 0.0f), new GVector3(0.24f, 0.45f, 0.26f), bossBodyColor);
            EmitPhaseEVoxelCube(_phaseEOverlayImmediateMesh, bPos + new GVector3(0.78f, 1.25f, 0.0f), new GVector3(0.24f, 0.45f, 0.26f), bossBodyColor);

            // Stagger / finisher vulnerability halo
            GColor haloColor = t.BossFinisherVulnerable != 0
                ? new GColor(1.0f, 0.92f, 0.22f, 1.0f)
                : new GColor(0.45f, 0.75f, 0.95f, 0.85f);
            EmitPhaseEHexRing(_phaseEOverlayImmediateMesh, bPos + new GVector3(0.0f, 0.08f, 0.0f), 1.45f, 0.06f, haloColor);
        }

        // 3. CD-3 Grapple-Throw Combat Target & Physical Tension Tether
        if (t.GrappleTargetAlive != 0)
        {
            GVector3 tPos = ToGodotVec(t.GrappleTargetPosition);
            GColor targetColor = t.GrappleTargetThrown != 0
                ? new GColor(1.0f, 0.50f, 0.18f, 1.0f)
                : t.GrappleTargetGrappled != 0
                    ? new GColor(0.35f, 0.95f, 0.78f, 1.0f)
                    : new GColor(0.78f, 0.52f, 0.35f, 1.0f);

            EmitPhaseEVoxelCube(_phaseEOverlayImmediateMesh, tPos + new GVector3(0.0f, 0.75f, 0.0f), new GVector3(0.36f, 0.58f, 0.30f), targetColor);
            EmitPhaseEVoxelCube(_phaseEOverlayImmediateMesh, tPos + new GVector3(0.0f, 1.52f, 0.0f), new GVector3(0.24f, 0.24f, 0.24f), targetColor * 1.1f);

            if (t.GrappleTargetGrappled != 0)
            {
                GVector3 hMid = ToGodotVec(t.HeroPosition) + new GVector3(0.0f, 1.0f, 0.0f);
                EmitPhaseERibbon(_phaseEOverlayImmediateMesh, hMid, tPos + new GVector3(0.0f, 0.9f, 0.0f), 0.025f, new GColor(0.45f, 0.95f, 0.85f, 1.0f));
            }
        }

        // 4. R2 Subterranean Sky-Stone Ore Vein Resonance Beacon
        if (t.SkyStoneVeinLocated != 0)
        {
            GVector3 veinPos = ToGodotVec(t.SkyStoneNearestVein) + new GVector3(0.5f, 0.5f, 0.5f);
            EmitPhaseEHexRing(_phaseEOverlayImmediateMesh, veinPos, 0.85f, 0.045f, new GColor(0.30f, 0.92f, 1.0f, 0.95f));
        }

        // 5. CD-4 Active Wind-Deflected Elemental Ballistic Projectiles
        for (int i = 0; i < packet.ProjectileCount; i++)
        {
            ref readonly var proj = ref packet.Projectiles[i];
            if (proj.Active == 0) continue;

            GVector3 pPos = ToGodotVec(proj.Position);
            GVector3 dir = proj.Velocity.LengthSquared() > 1e-4f
                ? ToGodotVec(SVector3.Normalize(proj.Velocity))
                : new GVector3(0.0f, 0.0f, -1.0f);

            GColor elemColor = proj.PrimaryElement switch
            {
                ElementalInjectionKind.Cryo => new GColor(0.35f, 0.88f, 1.0f, 1.0f),
                ElementalInjectionKind.Fire => new GColor(1.0f, 0.45f, 0.12f, 1.0f),
                ElementalInjectionKind.Lightning => new GColor(0.75f, 0.45f, 1.0f, 1.0f),
                _ => new GColor(0.72f, 0.58f, 0.34f, 1.0f),
            };

            EmitPhaseERibbon(_phaseEOverlayImmediateMesh, pPos - (dir * 0.55f), pPos + (dir * 0.25f), 0.032f, elemColor);
            EmitPhaseEVoxelCube(_phaseEOverlayImmediateMesh, pPos, new GVector3(0.09f, 0.09f, 0.09f), elemColor);
        }

        _phaseEOverlayImmediateMesh.SurfaceEnd();
    }

    // =========================================================================
    // Public Gameplay & Command Bridge Methods (CD-1 .. CD-4)
    // =========================================================================

    public void TogglePhaseEGlider(bool deployed, float shutterOpen01)
    {
        lock (_phaseEHeroCombatLock)
        {
            float targetEqY = _phaseECombatEngine.SkyStoneState.TargetEquilibriumY > 0.0f
                ? _phaseECombatEngine.SkyStoneState.TargetEquilibriumY
                : _shelterCenterPos.Y + 24.0f;
            _phaseECombatEngine.ConfigureGliderAndSkyStone(deployed, shutterOpen01, targetEqY);
        }
    }

    public void TriggerPhaseEHeroParry()
    {
        lock (_phaseEHeroCombatLock)
        {
            _phaseECombatEngine.TriggerHeroParry(_currentSimMicroTick);
        }
    }

    public bool ExecutePhaseEHeroCounterOrFinisher()
    {
        lock (_phaseEHeroCombatLock)
        {
            return _phaseECombatEngine.ExecuteHeroCounterOrFinisher(_currentSimMicroTick);
        }
    }

    public bool TriggerPhaseEGrappleAndThrow(GVector3 throwDirection, float throwImpulseNs = 950.0f)
    {
        bool attached;
        bool thrown;
        SVector3 recoilVel = SVector3.Zero;

        lock (_phaseEHeroCombatLock)
        {
            attached = _phaseECombatEngine.CombatTarget.IsGrappled != 0 || _phaseECombatEngine.TryAttachCombatGrapple(HeroCombatEntityId);
            thrown = attached && _phaseECombatEngine.ReleaseCombatGrappleThrow(
                new SVector3(throwDirection.X, throwDirection.Y, throwDirection.Z),
                throwImpulseNs,
                out recoilVel);
        }

        if (thrown)
        {
            lock (_heroInputLock)
            {
                _heroKinematicBody.Velocity += recoilVel;
            }
        }

        return thrown;
    }

    public bool FirePhaseEElementalRune(
        ElementalInjectionKind primary,
        ElementalInjectionKind modifier,
        RuneDeliveryShape shape,
        GVector3 origin,
        GVector3 aimDirection)
    {
        lock (_phaseEHeroCombatLock)
        {
            var p = new SimRuneCoreRecord
            {
                RuneCoreId = (ushort)(100 + (int)primary),
                Element = primary,
                DeliveryShape = shape,
                BasePower = 45.0f,
                EnergyCost = 12.0f,
                RangeMeters = 52.0f,
                CastDurationTicks = 15,
            };
            var m = new SimRuneCoreRecord
            {
                RuneCoreId = (ushort)(200 + (int)modifier),
                Element = modifier,
                DeliveryShape = shape,
                BasePower = 32.0f,
                EnergyCost = 8.0f,
                RangeMeters = 40.0f,
                CastDurationTicks = 10,
            };
            var c = _phaseECombatEngine.RuneLoadout.Catalyst;
            _phaseECombatEngine.SetRuneLoadout(in p, in m, in c);

            return _phaseECombatEngine.TryCastMergedRuneProjectile(
                new SVector3(origin.X, origin.Y, origin.Z),
                new SVector3(aimDirection.X, aimDirection.Y, aimDirection.Z),
                muzzleSpeedMs: 44.0f);
        }
    }

    public bool ScanPhaseESubterraneanSkyStone(bool seedIfMissing = false)
    {
        if (_voxelWorld == null) return false;
        SVector3 origin;
        lock (_heroInputLock)
        {
            origin = _heroKinematicBody.Position;
        }

        int surfaceY = _stratigraphy != null
            ? _stratigraphy.GetSurfaceElevation((int)MathF.Floor(origin.X), (int)MathF.Floor(origin.Z))
            : (int)MathF.Floor(_shelterCenterPos.Y);

        lock (_phaseEHeroCombatLock)
        {
            bool found = _phaseECombatEngine.ScanOrSeedSubterraneanSkyStoneVein(
                _voxelWorld,
                origin,
                surfaceY,
                _config.Seed,
                seedIfMissing);
            if (found)
            {
                _phaseECombatEngine.RecordSkyStoneOreDiscovery(6.5f, 1.0f, surfaceY + 24.0f);
                RequestRemesh(RemeshWriter.Spells);
            }
            return found;
        }
    }

    private bool TryHandlePhaseEHeroCombatCommand(string verb, string[] parts)
    {
        switch (verb)
        {
            case "/parry":
            case "parry":
                TriggerPhaseEHeroParry();
                _commandChat?.AddLogMessage("[color=#80deea]🛡️ Phase E1 Parry:[/color] Hero parry window triggered.");
                return true;

            case "/finisher":
            case "/counter":
            {
                bool hit = ExecutePhaseEHeroCounterOrFinisher();
                var tel = PhaseEHeroTraversalCombatTelemetry;
                _commandChat?.AddLogMessage($"[color=#ffab91]⚔️ Phase E1 Counter/Finisher:[/color] Executed={hit} | BossPhase={tel.BossPhase}");
                return true;
            }

            case "/glider":
            {
                bool deploy = parts.Length < 2 || !parts[1].Equals("off", StringComparison.OrdinalIgnoreCase);
                float shutter = parts.Length >= 3 && float.TryParse(parts[2], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float parsedShutter)
                    ? Math.Clamp(parsedShutter, 0.0f, 1.0f)
                    : (deploy ? 0.75f : 0.0f);
                TogglePhaseEGlider(deploy, shutter);
                var tel = PhaseEHeroTraversalCombatTelemetry;
                _commandChat?.AddLogMessage($"[color=#80e5ff]🪂 Phase E1 Glider:[/color] Deployed={deploy} | Shutter={shutter:P0} | EqY={tel.SkyStoneEquilibriumY:F1}");
                return true;
            }

            case "/skystone":
            {
                bool seed = parts.Length >= 2 && parts[1].Equals("seed", StringComparison.OrdinalIgnoreCase);
                bool found = ScanPhaseESubterraneanSkyStone(seed);
                var tel = PhaseEHeroTraversalCombatTelemetry;
                _commandChat?.AddLogMessage($"[color=#4dd0e1]💎 Phase E1 Sky-Stone:[/color] VeinLocated={found} | Nearest=({tel.SkyStoneNearestVein.X:F0}, {tel.SkyStoneNearestVein.Y:F0}, {tel.SkyStoneNearestVein.Z:F0})");
                return true;
            }

            case "/rune":
            {
                ElementalInjectionKind elem = parts.Length >= 2 ? parts[1].ToLowerInvariant() switch
                {
                    "cryo" => ElementalInjectionKind.Cryo,
                    "lightning" => ElementalInjectionKind.Lightning,
                    "earth" => ElementalInjectionKind.Earth,
                    _ => ElementalInjectionKind.Fire,
                } : ElementalInjectionKind.Fire;

                Camera3D? cam = _cameraController?.Camera;
                GVector3 origin = cam != null && IsInstanceValid(cam)
                    ? cam.GlobalPosition
                    : new GVector3(_heroKinematicBody.Position.X, _heroKinematicBody.Position.Y + 1.4f, _heroKinematicBody.Position.Z);
                GVector3 aim = cam != null && IsInstanceValid(cam)
                    ? -cam.GlobalTransform.Basis.Z
                    : new GVector3(0.0f, 0.0f, -1.0f);
                bool fired = FirePhaseEElementalRune(elem, ElementalInjectionKind.Earth, RuneDeliveryShape.Projectile, origin, aim);
                _commandChat?.AddLogMessage($"[color=#ce93d8]✨ Phase E1 Elemental Rune ({elem}):[/color] Fired={fired}");
                return true;
            }

            default:
                return false;
        }
    }

    // =========================================================================
    // Snapshot & ImmediateMesh Helpers (0-Byte Steady-State GC)
    // =========================================================================

    private void PublishPhaseECombatSnapshotLocked(
        ulong microTick,
        in GrappleHookState grapple,
        in ClimberState climber,
        ClimbOutcome climbOutcome)
    {
        if (_phaseECombatSnapshotBuffer == null) return;

        _phaseECombatSnapshotBufIdx ^= 1;
        PhaseEHeroCombatSnapshotPacket packet = _phaseECombatSnapshotPackets[_phaseECombatSnapshotBufIdx];
        packet.Telemetry = _phaseECombatEngine.BuildTelemetry(microTick, in grapple, in climber, climbOutcome);
        packet.ProjectileCount = _phaseECombatEngine.CopyActiveProjectiles(packet.Projectiles.AsSpan());
        _phaseECombatSnapshotBuffer.Publish(packet);
    }

    private void EnsurePhaseEOverlayNode()
    {
        if (System.Environment.CurrentManagedThreadId != _mainThreadId)
        {
            return;
        }

        if (_phaseEOverlayMeshInstance != null && IsInstanceValid(_phaseEOverlayMeshInstance))
        {
            return;
        }

        _phaseEOverlayImmediateMesh = new ImmediateMesh();
        var material = new StandardMaterial3D
        {
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            VertexColorUseAsAlbedo = true,
            CullMode = BaseMaterial3D.CullModeEnum.Disabled,
            NoDepthTest = false,
        };

        _phaseEOverlayMeshInstance = new MeshInstance3D
        {
            Name = "PhaseEHeroTraversalCombatMesh",
            Mesh = _phaseEOverlayImmediateMesh,
            MaterialOverride = material,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            Visible = false,
        };
        AddChild(_phaseEOverlayMeshInstance);
    }

    private static GVector3 ToGodotVec(SVector3 v) => new(v.X, v.Y, v.Z);

    private static void EmitPhaseETriangle(ImmediateMesh mesh, GVector3 a, GVector3 b, GVector3 c, GColor color)
    {
        mesh.SurfaceSetColor(color);
        mesh.SurfaceAddVertex(a);
        mesh.SurfaceAddVertex(b);
        mesh.SurfaceAddVertex(c);
    }

    private static void EmitPhaseERibbon(ImmediateMesh mesh, GVector3 a, GVector3 b, float halfWidth, GColor color)
    {
        GVector3 d = b - a;
        if (d.LengthSquared() < 1e-8f) return;

        GVector3 up = MathF.Abs(d.Normalized().Y) < 0.9f ? GVector3.Up : GVector3.Right;
        GVector3 side = d.Cross(up).Normalized() * halfWidth;

        EmitPhaseETriangle(mesh, a - side, a + side, b + side, color);
        EmitPhaseETriangle(mesh, a - side, b + side, b - side, color);
    }

    private static void EmitPhaseEHexRing(ImmediateMesh mesh, GVector3 center, float radius, float thickness, GColor color)
    {
        const int segments = 6;
        for (int i = 0; i < segments; i++)
        {
            float a0 = i * (MathF.Tau / segments);
            float a1 = (i + 1) * (MathF.Tau / segments);
            GVector3 p0 = center + new GVector3(MathF.Cos(a0) * radius, 0.0f, MathF.Sin(a0) * radius);
            GVector3 p1 = center + new GVector3(MathF.Cos(a1) * radius, 0.0f, MathF.Sin(a1) * radius);
            EmitPhaseERibbon(mesh, p0, p1, thickness, color);
        }
    }

    private static void EmitPhaseEVoxelCube(ImmediateMesh mesh, GVector3 center, GVector3 halfExtents, GColor color)
    {
        float x0 = center.X - halfExtents.X, x1 = center.X + halfExtents.X;
        float y0 = center.Y - halfExtents.Y, y1 = center.Y + halfExtents.Y;
        float z0 = center.Z - halfExtents.Z, z1 = center.Z + halfExtents.Z;

        GVector3 p000 = new(x0, y0, z0);
        GVector3 p100 = new(x1, y0, z0);
        GVector3 p110 = new(x1, y1, z0);
        GVector3 p010 = new(x0, y1, z0);
        GVector3 p001 = new(x0, y0, z1);
        GVector3 p101 = new(x1, y0, z1);
        GVector3 p111 = new(x1, y1, z1);
        GVector3 p011 = new(x0, y1, z1);

        // Front / Back
        EmitPhaseETriangle(mesh, p001, p101, p111, color);
        EmitPhaseETriangle(mesh, p001, p111, p011, color);
        EmitPhaseETriangle(mesh, p100, p000, p010, color);
        EmitPhaseETriangle(mesh, p100, p010, p110, color);
        // Left / Right
        EmitPhaseETriangle(mesh, p000, p001, p011, color * 0.92f);
        EmitPhaseETriangle(mesh, p000, p011, p010, color * 0.92f);
        EmitPhaseETriangle(mesh, p101, p100, p110, color * 0.92f);
        EmitPhaseETriangle(mesh, p101, p110, p111, color * 0.92f);
        // Top / Bottom
        EmitPhaseETriangle(mesh, p011, p111, p110, color * 1.08f);
        EmitPhaseETriangle(mesh, p011, p110, p010, color * 1.08f);
        EmitPhaseETriangle(mesh, p000, p100, p101, color * 0.80f);
        EmitPhaseETriangle(mesh, p000, p101, p001, color * 0.80f);
    }
}
