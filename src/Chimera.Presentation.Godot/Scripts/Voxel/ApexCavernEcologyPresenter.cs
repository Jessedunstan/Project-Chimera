using System;
using Godot;
using Chimera.Core.Ecology;
using Chimera.Core.Ecology.Behavior;
using Chimera.Core.Ecology.FoodWeb;
using Chimera.Core.Ecology.Kinematics;
using Chimera.Core.Physics;
using Chimera.Core.Voxels;
using Chimera.Core.WorldGen.CavernBiomes;
using GColor = Godot.Color;
using GVector3 = Godot.Vector3;
using NVector3 = System.Numerics.Vector3;

namespace Chimera.Presentation.Godot.Voxel;

/// <summary>
/// Specialized Multi-Limb 3D Voxel Rig &amp; Presentation Node for Rain World's 4 Apex Species:
/// 1. <see cref="DropbugAmbushEngine"/>: Inverted ceiling stalker, 35-deg frustum cone, parabolic drop &amp; mandible clamp.
/// 2. <see cref="CentipedeKinematicsEngine"/>: 8-segment bi-directional Verlet chain, armored chitin plates &amp; bio-electric arc.
/// 3. <see cref="VultureKinematicsAndHarpoonEngine"/>: 1.5Hz flapping wings, detachable bone mask &amp; twin pneumatic harpoons.
/// 4. <see cref="ScavengerTribeAndBallisticsEngine"/>: 3-slot spear/pearl/bomb inventory, tribal karma stance &amp; spear ballistics.
/// </summary>
public partial class ApexCavernEcologyPresenter : Node3D
{
    /// <summary>Translates presenter-local integer voxel coordinates into world-space <see cref="IVoxelVolume"/> queries.</summary>
    private sealed class LocalAnchorVoxelVolume : IVoxelVolume
    {
        public IVoxelVolume WorldVolume;
        public int OffsetX;
        public int OffsetY;
        public int OffsetZ;

        public LocalAnchorVoxelVolume(IVoxelVolume worldVolume, int offsetX, int offsetY, int offsetZ)
        {
            WorldVolume = worldVolume;
            OffsetX = offsetX;
            OffsetY = offsetY;
            OffsetZ = offsetZ;
        }

        public Chimera.Core.Voxels.Voxel GetVoxel(int x, int y, int z)
            => WorldVolume.GetVoxel(x + OffsetX, y + OffsetY, z + OffsetZ);
    }

    private DropbugAmbushEngine _dropbugEngine = null!;
    private CentipedeKinematicsEngine _centipedeEngine = null!;
    private VultureKinematicsAndHarpoonEngine _vultureEngine = null!;
    private ScavengerTribeAndBallisticsEngine _scavengerEngine = null!;
    private ScavengerTollOutpostAndHarpoonCombatEngine _tollOutpostEngine = null!;

    private IVoxelVolume? _voxelVolume;
    private LocalAnchorVoxelVolume? _localVolume;
    private FoodWebEcosystem? _fallbackFoodWeb;
    private float _centipedeSurfaceHintY;
    private float _dropbugAnchorCeilingY = 5.5f;
    private bool _dropbugHasRealCeiling;
    private int _centipedeTurnCooldownTicks;
    private int _vultureHarpoonCooldownTicks;
    private NVector3 _scavengerLocalPos = new(2.2f, 0.0f, 2.2f);
    private float _scavengerYaw;
    private KinematicBodyState _vultureCollider;

    private Node3D _dropbugRig = null!;
    private Node3D[] _centipedeSegmentNodes = null!;
    private Node3D _vultureRig = null!;
    private Node3D _vultureLeftWing = null!;
    private Node3D _vultureRightWing = null!;
    private Node3D _scavengerRig = null!;
    private Node3D _outpostNode = null!;
    private Label3D _ecologyLabel = null!;

    private ulong _microTick;
    private readonly NVector3[] _preyPositions = new NVector3[1];
    private readonly NVector3[] _preyVelocities = new NVector3[1];
    private readonly ulong[] _preyIds = { 101UL };

    public IVoxelVolume? VoxelWorld
    {
        get => _voxelVolume;
        set
        {
            _voxelVolume = value;
            SyncLocalVolumeAdapter();
        }
    }

    public FoodWebEcosystem? FoodWeb { get; set; }
    public float? Daylight01Override { get; set; }
    public ulong WorldMicroTickOffset { get; set; }
    public float CurrentDaylight01 { get; private set; } = 1.0f;

    public DropbugAmbushEngine Dropbug => _dropbugEngine;
    public CentipedeKinematicsEngine Centipede => _centipedeEngine;
    public VultureKinematicsAndHarpoonEngine Vulture => _vultureEngine;
    public ScavengerTribeAndBallisticsEngine Scavenger => _scavengerEngine;

    public void SetEnvironmentContext(ulong worldMicroTick, float? daylight01 = null, FoodWebEcosystem? foodWeb = null)
    {
        WorldMicroTickOffset = worldMicroTick > _microTick ? worldMicroTick - _microTick : 0UL;
        Daylight01Override = daylight01;
        if (foodWeb != null)
        {
            FoodWeb = foodWeb;
        }
    }

    public void InitializeAtPosition(GVector3 worldAnchor, IVoxelVolume? voxelVolume, FoodWebEcosystem? foodWeb)
    {
        if (foodWeb != null)
        {
            FoodWeb = foodWeb;
        }
        InitializeAtPosition(worldAnchor, voxelVolume);
    }

    public void InitializeAtPosition(GVector3 worldAnchor, IVoxelVolume? voxelVolume = null)
    {
        Position = worldAnchor;
        if (voxelVolume != null)
        {
            _voxelVolume = voxelVolume;
        }
        ResolveVoxelVolume();
        _ = ResolveFoodWeb();

        float dropGroundY = TryProbeGroundSurfaceY(_localVolume, 0.0f, 0.0f, 0.0f, 2, out float dGround)
            ? dGround
            : 0.0f;
        _dropbugHasRealCeiling = TryProbeCeilingSurfaceY(_localVolume, 0.0f, dropGroundY + 2.0f, 0.0f, out float ceilY, maxSearchUp: 14);
        float dropInitY = _dropbugHasRealCeiling ? (ceilY - 0.25f) : (dropGroundY + 5.5f);
        _dropbugAnchorCeilingY = dropInitY;

        float centipedeInitY = TryProbeGroundSurfaceY(_localVolume, -3.0f, 0.0f, 1.5f, 1, out float centGroundY)
            ? centGroundY + 0.28f
            : 0.45f;
        _centipedeSurfaceHintY = centipedeInitY;

        float vultureInitY = TryProbeGroundSurfaceY(_localVolume, 2.8f, 0.0f, -1.2f, 2, out float vultGroundY)
            ? vultGroundY + 3.8f
            : 3.8f;

        // 1. Initialize Core Engines
        _dropbugEngine = new DropbugAmbushEngine(new NVector3(0.0f, dropInitY, 0.0f));
        _centipedeEngine = new CentipedeKinematicsEngine();
        _centipedeEngine.Initialize(new NVector3(-3.0f, centipedeInitY, 1.5f), segmentCount: 8, chunkRadius: 0.28f, segmentSpacing: 0.42f);
        _vultureEngine = new VultureKinematicsAndHarpoonEngine(new NVector3(2.8f, vultureInitY, -1.2f));
        _vultureCollider = new KinematicBodyState(
            feetPosition: new NVector3(2.8f, vultureInitY - 0.35f, -1.2f),
            halfExtents: new NVector3(0.65f, 0.35f, 0.65f));
        _vultureEngine.FireHarpoons(new NVector3(0.0f, 0.5f, 1.5f), targetEntityId: 101UL);
        _scavengerEngine = new ScavengerTribeAndBallisticsEngine(initialKarma: 35.0f);
        _tollOutpostEngine = new ScavengerTollOutpostAndHarpoonCombatEngine(new NVector3(2.2f, 0.0f, 2.2f));
        _tollOutpostEngine.TryBarterPearlForTool(_scavengerEngine, requestExplosiveBomb: true, out _);

        BuildDropbugRig();
        BuildCentipedeRig();
        BuildKingVultureRig();
        BuildScavengerRig();
        BuildScavengerTollOutpostVisuals();

        if (TryProbeGroundSurfaceY(_localVolume, 2.2f, 0.0f, 2.2f, 2, out float scavGroundY))
        {
            _scavengerLocalPos = new NVector3(2.2f, scavGroundY, 2.2f);
        }
        else
        {
            _scavengerLocalPos = new NVector3(2.2f, 0.0f, 2.2f);
        }
        if (_scavengerRig != null)
        {
            _scavengerRig.Position = new GVector3(_scavengerLocalPos.X, _scavengerLocalPos.Y, _scavengerLocalPos.Z);
        }
        if (_outpostNode != null && TryProbeGroundSurfaceY(_localVolume, 3.4f, 0.0f, 1.6f, 2, out float outpostGroundY))
        {
            _outpostNode.Position = new GVector3(3.4f, outpostGroundY, 1.6f);
        }

        _ecologyLabel = new Label3D
        {
            Position = new GVector3(0.0f, 4.8f, 0.0f),
            PixelSize = 0.008f,
            FontSize = 30,
            OutlineSize = 8,
            Modulate = new GColor(0.55f, 1.0f, 0.72f),
            Billboard = BaseMaterial3D.BillboardModeEnum.Enabled,
            Text = "[APEX ECOLOGY MULTI-LIMB RIGS]",
            Visible = false // Default OFF to prevent overlapping courtyard text; toggled via [B]
        };
        AddChild(_ecologyLabel);
    }

    public void SetOverlayLabelsVisible(bool visible)
    {
        if (_ecologyLabel != null)
            _ecologyLabel.Visible = visible;
    }

    public override void _Process(double delta)
    {
        if (_dropbugEngine == null) return;
        ResolveVoxelVolume();

        _microTick++;
        ulong effectiveTick = WorldMicroTickOffset + _microTick;
        float t = _microTick / 60.0f;

        float daylight01 = Daylight01Override.HasValue
            ? Math.Clamp(Daylight01Override.Value, 0.0f, 1.0f)
            : CavernAtmosphereBlender.EvaluateDayNight(effectiveTick).Daylight01;
        CurrentDaylight01 = daylight01;

        FoodWebEcosystem activeFoodWeb = ResolveFoodWeb();
        if (FoodWeb == null && effectiveTick > 0UL && (effectiveTick % 3600UL) == 0UL)
        {
            activeFoodWeb.StepMacroCycle(seasonalScarcityFactor: 0.05f);
        }

        // Simulated moving prey passing beneath the Dropbug's ambush cone on real terrain
        float preyX = MathF.Sin(t * 0.8f) * 1.4f;
        float preyZ = MathF.Cos(t * 0.8f) * 1.4f;
        float preyY = TryProbeGroundSurfaceY(_localVolume, preyX, 0.0f, preyZ, 1, out float preyGroundY)
            ? preyGroundY + 0.5f
            : 0.5f;
        _preyPositions[0] = new NVector3(preyX, preyY, preyZ);
        _preyVelocities[0] = new NVector3(MathF.Cos(t * 0.8f) * 1.1f, 0.0f, -MathF.Sin(t * 0.8f) * 1.1f);

        // 1. Step Dropbug Ambush Engine with nocturnal circadian cycle, FoodWeb & VoxelWorld
        StepDropbugPresentation(effectiveTick, t, daylight01, activeFoodWeb);

        // 2. Step Centipede Bi-Directional Verlet Engine with nocturnal circadian cycle, FoodWeb & VoxelWorld
        StepCentipedePresentation(effectiveTick, t, daylight01, activeFoodWeb);

        // 3. Step King Vulture Aerodynamics, Harpoons, diurnal roosting, FoodWeb & VoxelWorld
        StepVulturePresentation(effectiveTick, t, daylight01, activeFoodWeb);

        // 4. Step Scavenger diurnal somatic behavior, foraging, karma decay & VoxelWorld grounding
        StepScavengerPresentation(effectiveTick, t, daylight01, activeFoodWeb);

        if (_ecologyLabel != null && _ecologyLabel.Visible)
        {
            _ecologyLabel.Text =
                $"[APEX ECOLOGY, SCAVENGER TOLL OUTPOST & HARPOON COMBAT | Day:{daylight01:F2} | Fed:{activeFoodWeb.TotalRealTimeConsumedKg:F1}kg]\n" +
                $"Dropbug: {_dropbugEngine.State}/{_dropbugEngine.Somatic.BehaviorMode} | Centipede #{_centipedeEngine.ActiveLeadSegmentIndex}: {_centipedeEngine.Somatic.BehaviorMode} ({_centipedeEngine.BioChargeLevel01 * 100f:F0}% kV)\n" +
                $"Vulture: {_vultureEngine.Somatic.BehaviorMode} | Scavenger: {_scavengerEngine.Somatic.BehaviorMode} (Pearls: {_tollOutpostEngine.Outpost.TreasuryPearlCount} | Karma {_scavengerEngine.TribalKarmaScore:+0;-0})";
        }
    }

    private void StepDropbugPresentation(ulong effectiveTick, float t, float daylight01, FoodWebEcosystem foodWeb)
    {
        _dropbugEngine.StepSimulation(
            effectiveTick,
            _preyPositions,
            _preyVelocities,
            _preyIds,
            voxelVolume: _localVolume,
            gravity: 9.81f,
            daylight01: daylight01,
            foodWeb: foodWeb,
            preySpeciesId: null,
            preyBodyMassKg: 15.0f);

        // Keep open-sky WallAscent bounded if there is no cavern ceiling above the courtyard
        if (_dropbugEngine.State == DropbugState.WallAscent && !_dropbugHasRealCeiling)
        {
            var dp = _dropbugEngine.Position;
            if (!TryProbeCeilingSurfaceY(_localVolume, dp.X, dp.Y, dp.Z, out _, maxSearchUp: 6) && dp.Y > _dropbugAnchorCeilingY)
            {
                _dropbugEngine.Position = new NVector3(dp.X, _dropbugAnchorCeilingY, dp.Z);
            }
        }

        // Prevent Dropbug rig from sitting inside solid terrain voxels
        if (_localVolume != null)
        {
            var dp = _dropbugEngine.Position;
            if (IsSolidAt(_localVolume, dp.X, dp.Y, dp.Z))
            {
                float nudgeY = _dropbugEngine.State == DropbugState.CeilingStalking ? -0.35f : 0.35f;
                _dropbugEngine.Position = new NVector3(dp.X, dp.Y + nudgeY, dp.Z);
            }
        }

        if (_dropbugRig == null) return;

        var pos = _dropbugEngine.Position;
        _dropbugRig.Position = new GVector3(pos.X, pos.Y, pos.Z);

        float sizeScale = Math.Clamp(_dropbugEngine.Somatic.SizeScale, 0.55f, 2.2f);
        float circadian = Math.Clamp(_dropbugEngine.Somatic.CircadianActivity01, 0.15f, 1.0f);
        float roll = _dropbugEngine.State == DropbugState.CeilingStalking ? MathF.PI : 0.0f;

        NVector3 toPrey = _preyPositions[0] - pos;
        float preyYaw = MathF.Atan2(toPrey.X, toPrey.Z);

        switch (_dropbugEngine.Somatic.BehaviorMode)
        {
            case CreatureBehaviorMode.Resting:
                _dropbugRig.Scale = new GVector3(1.06f, 0.68f, 0.90f) * sizeScale;
                _dropbugRig.Rotation = new GVector3(0.0f, MathF.Sin(t * 0.6f) * 0.12f, roll);
                break;

            case CreatureBehaviorMode.Hunting:
            {
                float pitch = _dropbugEngine.State == DropbugState.AmbushDescent
                    ? -0.40f
                    : (_dropbugEngine.State == DropbugState.MandibularClamp ? MathF.Sin(t * 28.0f) * 0.14f : 0.12f);
                _dropbugRig.Scale = new GVector3(1.12f, 1.08f, 1.15f) * sizeScale;
                _dropbugRig.Rotation = new GVector3(pitch, preyYaw, roll);
                break;
            }

            case CreatureBehaviorMode.Fleeing:
                _dropbugRig.Scale = new GVector3(0.88f, 1.14f, 0.95f) * sizeScale;
                _dropbugRig.Rotation = new GVector3(-0.22f, preyYaw + MathF.PI + MathF.Sin(t * 18.0f) * 0.25f, roll);
                break;

            default: // Foraging / Patrolling
            {
                float scanYaw = t * (0.25f + 0.45f * circadian);
                _dropbugRig.Scale = GVector3.One * sizeScale;
                _dropbugRig.Rotation = new GVector3(0.0f, scanYaw, roll);
                break;
            }
        }
    }

    private void StepCentipedePresentation(ulong effectiveTick, float t, float daylight01, FoodWebEcosystem foodWeb)
    {
        if (_centipedeTurnCooldownTicks > 0) _centipedeTurnCooldownTicks--;

        var leadChunk = _centipedeEngine.Chunks[_centipedeEngine.ActiveLeadSegmentIndex];
        NVector3 leadPos = leadChunk.Position;
        NVector3 toPrey = _preyPositions[0] - leadPos;
        NVector3 toPreyHoriz = new NVector3(toPrey.X, 0.0f, toPrey.Z);
        float preyDist = toPrey.Length();

        NVector3 centipedeDir;
        float targetSpeed;
        var mode = _centipedeEngine.Somatic.BehaviorMode;

        switch (mode)
        {
            case CreatureBehaviorMode.Resting:
                centipedeDir = NVector3.Zero;
                targetSpeed = 0.0f;
                break;

            case CreatureBehaviorMode.Hunting:
                centipedeDir = toPreyHoriz.LengthSquared() > 0.01f
                    ? NVector3.Normalize(toPreyHoriz)
                    : new NVector3(MathF.Cos(t * 1.1f), 0.0f, MathF.Sin(t * 1.1f));
                targetSpeed = 2.8f;

                if (preyDist <= 1.35f && _centipedeEngine.BioChargeLevel01 >= 0.5f)
                {
                    _centipedeEngine.TryDischargeElectrocution(
                        _preyPositions[0],
                        targetRadius: 0.65f,
                        out _,
                        out _,
                        isSubmergedInFluid: false,
                        preyMassKg: 8.0f,
                        foodWeb: foodWeb,
                        preySpeciesId: null,
                        microTickIndex: effectiveTick);
                }
                break;

            case CreatureBehaviorMode.Fleeing:
                centipedeDir = toPreyHoriz.LengthSquared() > 0.01f
                    ? -NVector3.Normalize(toPreyHoriz)
                    : new NVector3(-MathF.Cos(t * 1.5f), 0.0f, -MathF.Sin(t * 1.5f));
                targetSpeed = 3.4f;
                if (_centipedeTurnCooldownTicks == 0)
                {
                    _centipedeEngine.ReverseLocomotionDirection();
                    _centipedeTurnCooldownTicks = 90;
                }
                break;

            case CreatureBehaviorMode.Foraging:
                centipedeDir = new NVector3(MathF.Cos(t * 0.85f), 0.0f, MathF.Sin(t * 0.85f));
                targetSpeed = 2.2f;
                break;

            default: // Patrolling
                centipedeDir = new NVector3(MathF.Cos(t * 0.65f), 0.0f, MathF.Sin(t * 0.65f));
                targetSpeed = 1.6f;
                break;
        }

        // Respect VoxelWorld wall occupancy ahead of the lead segment
        if (centipedeDir.LengthSquared() > 0.01f && _localVolume != null)
        {
            NVector3 probePos = leadPos + centipedeDir * 0.75f;
            if (IsSolidAt(_localVolume, probePos.X, probePos.Y + 0.2f, probePos.Z) &&
                IsSolidAt(_localVolume, probePos.X, probePos.Y + 1.1f, probePos.Z))
            {
                centipedeDir = new NVector3(-centipedeDir.Z, 0.0f, centipedeDir.X);
                if (_centipedeTurnCooldownTicks == 0)
                {
                    _centipedeEngine.ReverseLocomotionDirection();
                    _centipedeTurnCooldownTicks = 60;
                }
            }
        }
        else if (mode != CreatureBehaviorMode.Resting && (_microTick % 240UL) == 0UL)
        {
            _centipedeEngine.ReverseLocomotionDirection();
        }

        _centipedeEngine.StepSimulation(
            centipedeDir,
            targetSpeed: targetSpeed,
            voxelVolume: _localVolume,
            gravity: -9.81f,
            microTickIndex: effectiveTick,
            daylight01: daylight01,
            foodWeb: foodWeb);

        var chunks = _centipedeEngine.Chunks;
        float sizeScale = Math.Clamp(_centipedeEngine.Somatic.SizeScale, 0.55f, 2.2f);
        float circadian = Math.Clamp(_centipedeEngine.Somatic.CircadianActivity01, 0.15f, 1.0f);
        GVector3 segScale = mode switch
        {
            CreatureBehaviorMode.Resting => new GVector3(1.08f, 0.68f, 1.08f) * sizeScale,
            CreatureBehaviorMode.Hunting => new GVector3(1.05f, 1.12f, 1.05f) * sizeScale,
            CreatureBehaviorMode.Fleeing => new GVector3(0.92f, 1.10f, 0.96f) * sizeScale,
            _ => GVector3.One * sizeScale
        };
        float wiggleAmp = mode switch
        {
            CreatureBehaviorMode.Resting => 0.0f,
            CreatureBehaviorMode.Hunting => 0.18f,
            CreatureBehaviorMode.Fleeing => 0.28f,
            _ => 0.10f * circadian
        };
        float wiggleFreq = mode == CreatureBehaviorMode.Fleeing ? 20.0f : (mode == CreatureBehaviorMode.Hunting ? 14.0f : 7.0f);

        for (int i = 0; i < chunks.Length && i < _centipedeSegmentNodes.Length; i++)
        {
            var cPos = chunks[i].Position;
            var node = _centipedeSegmentNodes[i];
            node.Position = new GVector3(cPos.X, cPos.Y, cPos.Z);
            node.Scale = segScale;

            NVector3 fwd = i > 0
                ? chunks[i - 1].Position - cPos
                : (chunks.Length > 1 ? cPos - chunks[1].Position : NVector3.UnitZ);
            float yaw = (fwd.X * fwd.X + fwd.Z * fwd.Z) > 1e-4f ? MathF.Atan2(fwd.X, fwd.Z) : 0.0f;
            float wiggle = MathF.Sin(t * wiggleFreq + i * 0.65f) * wiggleAmp;
            node.Rotation = new GVector3(0.0f, yaw + wiggle, wiggle * 0.35f);
        }
    }

    private void StepVulturePresentation(ulong effectiveTick, float t, float daylight01, FoodWebEcosystem foodWeb)
    {
        if (_vultureHarpoonCooldownTicks > 0) _vultureHarpoonCooldownTicks--;

        var preVulturePos = _vultureEngine.TorsoPosition;
        float terrainBelowVulture = TryProbeGroundSurfaceY(_localVolume, preVulturePos.X, preVulturePos.Y, preVulturePos.Z, 2, out float vGround)
            ? vGround
            : 0.0f;

        var mode = _vultureEngine.Somatic.BehaviorMode;
        bool isRoosting = mode == CreatureBehaviorMode.Resting;
        float desiredAltitude = mode switch
        {
            CreatureBehaviorMode.Resting => terrainBelowVulture + 0.80f,
            CreatureBehaviorMode.Fleeing => terrainBelowVulture + 6.50f,
            CreatureBehaviorMode.Hunting => terrainBelowVulture + 3.20f,
            _ => terrainBelowVulture + 3.80f
        };

        float altError = desiredAltitude - preVulturePos.Y;
        float desiredVertBias = Math.Clamp(altError * 0.32f, -0.65f, 0.75f);

        if (isRoosting)
        {
            _vultureEngine.WingFlapMultiplier = preVulturePos.Y < terrainBelowVulture + 0.60f ? 0.55f : 0.25f;
        }
        else if (mode == CreatureBehaviorMode.Fleeing)
        {
            _vultureEngine.WingFlapMultiplier = 1.45f;
        }
        else if (preVulturePos.Y > terrainBelowVulture + 5.5f)
        {
            _vultureEngine.WingFlapMultiplier = 0.35f;
        }
        else if (preVulturePos.Y < terrainBelowVulture + 2.2f)
        {
            _vultureEngine.WingFlapMultiplier = 1.25f;
        }
        else
        {
            _vultureEngine.WingFlapMultiplier = mode == CreatureBehaviorMode.Hunting ? 1.20f : 1.0f;
        }

        // Compute horizontal flight vector from somatic state + anchor tether
        NVector3 horizFromAnchor = new NVector3(preVulturePos.X - 2.8f, 0.0f, preVulturePos.Z + 1.2f);
        NVector3 orbitDir = new NVector3(-MathF.Sin(t * 0.6f), 0.0f, MathF.Cos(t * 0.6f));
        NVector3 horizDir = orbitDir;
        float targetSpeed = 1.8f;

        if (mode == CreatureBehaviorMode.Resting)
        {
            horizDir = -horizFromAnchor * 0.35f;
            targetSpeed = 0.45f;
        }
        else if (mode == CreatureBehaviorMode.Hunting)
        {
            NVector3 toPrey = new NVector3(_preyPositions[0].X - preVulturePos.X, 0.0f, _preyPositions[0].Z - preVulturePos.Z);
            horizDir = toPrey.LengthSquared() > 0.25f ? NVector3.Normalize(toPrey) : orbitDir;
            targetSpeed = 2.6f;

            if (_vultureHarpoonCooldownTicks == 0 &&
                !_vultureEngine.LeftHarpoon.IsFired &&
                NVector3.Distance(preVulturePos, _preyPositions[0]) < 16.0f)
            {
                _vultureEngine.TryFireHarpoon(_preyPositions[0] - new NVector3(0.0f, 0.6f, 0.0f), _preyIds[0], useLeftPylon: (effectiveTick & 1UL) == 0UL);
                _vultureHarpoonCooldownTicks = 180;
            }
        }
        else if (mode == CreatureBehaviorMode.Fleeing)
        {
            NVector3 away = new NVector3(preVulturePos.X - _preyPositions[0].X, 0.0f, preVulturePos.Z - _preyPositions[0].Z);
            horizDir = away.LengthSquared() > 0.04f ? NVector3.Normalize(away) : orbitDir;
            targetSpeed = 3.4f;
        }

        if (horizFromAnchor.LengthSquared() > 64.0f && mode != CreatureBehaviorMode.Fleeing)
        {
            horizDir -= NVector3.Normalize(horizFromAnchor) * 0.75f;
        }

        NVector3 flightDir = new NVector3(horizDir.X, desiredVertBias, horizDir.Z);
        _vultureEngine.StepFlightSimulation(
            effectiveTick,
            flightDir,
            targetSpeed: targetSpeed,
            gravity: -9.81f,
            voxelVolume: _localVolume,
            daylight01: daylight01,
            foodWeb: foodWeb,
            preySpeciesId: null,
            preyMassKg: 25.0f);

        if (_vultureRig != null)
        {
            var vp = _vultureEngine.TorsoPosition;
            var vel = _vultureEngine.Velocity;
            _vultureRig.Position = new GVector3(vp.X, vp.Y, vp.Z);

            float sizeScale = Math.Clamp(_vultureEngine.Somatic.SizeScale, 0.55f, 2.2f);
            bool perched = isRoosting && vp.Y <= terrainBelowVulture + 1.35f;
            _vultureRig.Scale = perched
                ? new GVector3(0.92f, 0.96f, 0.90f) * sizeScale
                : GVector3.One * sizeScale;

            float yaw = (vel.X * vel.X + vel.Z * vel.Z) > 0.04f
                ? MathF.Atan2(vel.X, vel.Z)
                : MathF.Atan2(horizDir.X, horizDir.Z);
            float pitch = perched
                ? -0.26f
                : Math.Clamp(-vel.Y * 0.14f + (mode == CreatureBehaviorMode.Hunting ? 0.14f : 0.0f), -0.45f, 0.45f);
            float roll = mode == CreatureBehaviorMode.Fleeing ? MathF.Sin(t * 3.5f) * 0.35f : MathF.Sin(t * 0.6f) * 0.12f;
            _vultureRig.Rotation = new GVector3(pitch, yaw, roll);

            float wingOffsetY = _vultureEngine.LeftWingPosition.Y - vp.Y;
            float flapAngle = perched
                ? -0.82f
                : Math.Clamp((wingOffsetY - 0.2f) * 1.35f, -0.75f, 0.75f);
            if (_vultureLeftWing != null) _vultureLeftWing.Rotation = new GVector3(0, 0, flapAngle);
            if (_vultureRightWing != null) _vultureRightWing.Rotation = new GVector3(0, 0, -flapAngle);
        }
    }

    private void StepScavengerPresentation(ulong effectiveTick, float t, float daylight01, FoodWebEcosystem foodWeb)
    {
        bool hasThreat = _dropbugEngine.State == DropbugState.AmbushDescent ||
                         _dropbugEngine.State == DropbugState.MandibularClamp ||
                         NVector3.DistanceSquared(_vultureEngine.TorsoPosition, _scavengerLocalPos) < 20.25f;

        var preMode = _scavengerEngine.Somatic.BehaviorMode;
        bool isExerting = preMode == CreatureBehaviorMode.Foraging ||
                          preMode == CreatureBehaviorMode.Hunting ||
                          preMode == CreatureBehaviorMode.Fleeing;

        _scavengerEngine.StepSimulation(
            effectiveTick,
            daylight01: daylight01,
            isExerting: isExerting,
            hasThreat: hasThreat,
            foodWeb: foodWeb,
            availableForageBiomassKg: 2.5f);
        _scavengerEngine.StepKarmaDecay(1.0f / 60.0f);

        var mode = _scavengerEngine.Somatic.BehaviorMode;
        const float dt = 1.0f / 60.0f;
        NVector3 homePos = new(2.2f, _scavengerLocalPos.Y, 2.2f);
        NVector3 shelterPos = new(3.4f, _scavengerLocalPos.Y, 1.6f);
        NVector3 moveDir = NVector3.Zero;
        float moveSpeed = 0.0f;

        switch (mode)
        {
            case CreatureBehaviorMode.Resting:
            {
                NVector3 toCamp = homePos - _scavengerLocalPos;
                toCamp.Y = 0.0f;
                if (toCamp.LengthSquared() > 0.16f)
                {
                    moveDir = NVector3.Normalize(toCamp);
                    moveSpeed = 1.1f;
                }
                break;
            }

            case CreatureBehaviorMode.Foraging:
            {
                NVector3 forageGoal = new(2.2f + MathF.Cos(t * 0.45f) * 1.8f, _scavengerLocalPos.Y, 2.2f + MathF.Sin(t * 0.45f) * 1.8f);
                NVector3 toGoal = forageGoal - _scavengerLocalPos;
                toGoal.Y = 0.0f;
                if (toGoal.LengthSquared() > 0.04f)
                {
                    moveDir = NVector3.Normalize(toGoal);
                    moveSpeed = 1.45f * _scavengerEngine.Somatic.SpeedScale;
                }
                break;
            }

            case CreatureBehaviorMode.Fleeing:
            {
                NVector3 toShelter = shelterPos - _scavengerLocalPos;
                toShelter.Y = 0.0f;
                if (toShelter.LengthSquared() > 0.09f)
                {
                    moveDir = NVector3.Normalize(toShelter);
                    moveSpeed = 2.6f * _scavengerEngine.Somatic.SpeedScale;
                }
                break;
            }

            case CreatureBehaviorMode.Hunting:
            {
                NVector3 toThreat = _preyPositions[0] - _scavengerLocalPos;
                toThreat.Y = 0.0f;
                if (toThreat.LengthSquared() > 2.25f)
                {
                    moveDir = NVector3.Normalize(toThreat);
                    moveSpeed = 1.8f * _scavengerEngine.Somatic.SpeedScale;
                }
                _scavengerYaw = MathF.Atan2(toThreat.X, toThreat.Z);
                break;
            }

            default: // Patrolling
            {
                NVector3 patrolGoal = new(2.2f + MathF.Sin(t * 0.30f) * 1.1f, _scavengerLocalPos.Y, 2.2f + MathF.Cos(t * 0.30f) * 1.1f);
                NVector3 toPatrol = patrolGoal - _scavengerLocalPos;
                toPatrol.Y = 0.0f;
                if (toPatrol.LengthSquared() > 0.04f)
                {
                    moveDir = NVector3.Normalize(toPatrol);
                    moveSpeed = 0.95f * _scavengerEngine.Somatic.SpeedScale;
                }
                break;
            }
        }

        // Apply terrain-grounded horizontal motion with 2-voxel headroom occupancy check
        if (moveSpeed > 0.01f && moveDir.LengthSquared() > 0.01f)
        {
            NVector3 nextPos = _scavengerLocalPos + moveDir * (moveSpeed * dt);
            bool walkable = true;
            if (_localVolume != null)
            {
                if (TryProbeGroundSurfaceY(_localVolume, nextPos.X, _scavengerLocalPos.Y, nextPos.Z, 2, out float nextGroundY, searchUp: 2, searchDown: 3)
                    && MathF.Abs(nextGroundY - _scavengerLocalPos.Y) <= 1.25f)
                {
                    nextPos.Y = nextGroundY;
                }
                else
                {
                    walkable = false;
                }
            }

            if (walkable)
            {
                _scavengerLocalPos = nextPos;
                if (mode != CreatureBehaviorMode.Hunting)
                {
                    _scavengerYaw = MathF.Atan2(moveDir.X, moveDir.Z);
                }
            }
        }
        else if (_localVolume != null &&
                 TryProbeGroundSurfaceY(_localVolume, _scavengerLocalPos.X, _scavengerLocalPos.Y, _scavengerLocalPos.Z, 2, out float groundedY, searchUp: 2, searchDown: 3))
        {
            _scavengerLocalPos.Y = groundedY;
        }

        if (_scavengerRig == null) return;

        float sizeScale = Math.Clamp(_scavengerEngine.Somatic.SizeScale, 0.55f, 2.2f);
        _scavengerRig.Position = new GVector3(_scavengerLocalPos.X, _scavengerLocalPos.Y, _scavengerLocalPos.Z);

        switch (mode)
        {
            case CreatureBehaviorMode.Resting:
                _scavengerRig.Scale = new GVector3(1.05f, 0.62f, 1.05f) * sizeScale;
                _scavengerRig.Rotation = new GVector3(0.36f, _scavengerYaw + MathF.Sin(t * 0.7f) * 0.08f, 0.0f);
                break;

            case CreatureBehaviorMode.Foraging:
                _scavengerRig.Scale = GVector3.One * sizeScale;
                _scavengerRig.Rotation = new GVector3(0.24f * MathF.Abs(MathF.Sin(t * 4.2f)), _scavengerYaw, 0.0f);
                break;

            case CreatureBehaviorMode.Hunting:
                _scavengerRig.Scale = new GVector3(1.05f, 0.88f, 1.05f) * sizeScale;
                _scavengerRig.Rotation = new GVector3(0.16f, _scavengerYaw, 0.0f);
                break;

            case CreatureBehaviorMode.Fleeing:
                _scavengerRig.Scale = new GVector3(0.95f, 0.94f, 0.95f) * sizeScale;
                _scavengerRig.Rotation = new GVector3(0.28f, _scavengerYaw + MathF.Sin(t * 10.0f) * 0.25f, 0.0f);
                break;

            default: // Patrolling
                _scavengerRig.Scale = GVector3.One * sizeScale;
                _scavengerRig.Rotation = new GVector3(0.0f, _scavengerYaw + MathF.Sin(t * 1.4f) * 0.35f, 0.0f);
                break;
        }
    }

    private FoodWebEcosystem ResolveFoodWeb()
    {
        if (FoodWeb != null) return FoodWeb;
        if (_fallbackFoodWeb == null)
        {
            _fallbackFoodWeb = new FoodWebEcosystem();
            _fallbackFoodWeb.AddNode(new TrophicBiomassNode("GlowShroom", TrophicLevel.PrimaryProducer, 500f, 1000f, 0.5f, 400f, 0.08f));
            _fallbackFoodWeb.AddNode(new TrophicBiomassNode("CaveBeetle", TrophicLevel.PrimaryConsumer, 200f, 500f, 2.0f, 1200f, 0.04f));
            _fallbackFoodWeb.AddNode(new TrophicBiomassNode("CaveSkink", TrophicLevel.SecondaryConsumer, 150f, 400f, 12.0f, 2000f, 0.02f));
            _fallbackFoodWeb.AddPredationLink("CaveBeetle", "GlowShroom", 1.0f, 0.06f);
            _fallbackFoodWeb.AddPredationLink("CaveSkink", "CaveBeetle", 1.0f, 0.05f);
        }
        return _fallbackFoodWeb;
    }

    private static bool IsSolidAt(IVoxelVolume volume, float x, float y, float z)
        => volume.GetVoxel((int)MathF.Floor(x), (int)MathF.Floor(y), (int)MathF.Floor(z)).IsSolid;

    private static bool TryProbeCeilingSurfaceY(
        IVoxelVolume? volume,
        float x,
        float startY,
        float z,
        out float ceilingUndersideY,
        int maxSearchUp = 14)
    {
        ceilingUndersideY = startY;
        if (volume == null) return false;

        int vx = (int)MathF.Floor(x);
        int vz = (int)MathF.Floor(z);
        int minY = (int)MathF.Floor(startY);
        for (int y = minY; y <= minY + maxSearchUp; y++)
        {
            if (volume.GetVoxel(vx, y, vz).IsSolid && !volume.GetVoxel(vx, y - 1, vz).IsSolid)
            {
                ceilingUndersideY = y;
                return true;
            }
        }
        return false;
    }

    private void ResolveVoxelVolume()
    {
        if (_voxelVolume == null)
        {
            _voxelVolume = GetParent()?.GetNodeOrNull<VoxelWorldPresentation>("VoxelWorldPresentation")?.VoxelWorldVolume;
        }
        SyncLocalVolumeAdapter();
    }

    private void SyncLocalVolumeAdapter()
    {
        if (_voxelVolume == null)
        {
            _localVolume = null;
            return;
        }

        int ox = (int)MathF.Floor(Position.X);
        int oy = (int)MathF.Floor(Position.Y);
        int oz = (int)MathF.Floor(Position.Z);
        if (_localVolume == null)
        {
            _localVolume = new LocalAnchorVoxelVolume(_voxelVolume, ox, oy, oz);
        }
        else
        {
            _localVolume.WorldVolume = _voxelVolume;
            _localVolume.OffsetX = ox;
            _localVolume.OffsetY = oy;
            _localVolume.OffsetZ = oz;
        }
    }

    private static bool TryProbeGroundSurfaceY(
        IVoxelVolume? volume,
        float x,
        float hintY,
        float z,
        int headroomVoxels,
        out float surfaceY,
        int searchUp = 8,
        int searchDown = 16)
    {
        surfaceY = hintY;
        if (volume == null) return false;

        int vx = (int)MathF.Floor(x);
        int vz = (int)MathF.Floor(z);
        int baseY = (int)MathF.Floor(hintY);
        int maxY = baseY + searchUp;
        int minY = baseY - searchDown;

        bool found = false;
        float bestDist = float.MaxValue;
        for (int y = maxY; y >= minY; y--)
        {
            if (!volume.GetVoxel(vx, y, vz).IsSolid)
                continue;

            bool hasHeadroom = true;
            for (int h = 1; h <= headroomVoxels; h++)
            {
                if (volume.GetVoxel(vx, y + h, vz).IsSolid)
                {
                    hasHeadroom = false;
                    break;
                }
            }
            if (!hasHeadroom) continue;

            float candidateY = y + 1.0f;
            float dist = MathF.Abs(candidateY - hintY);
            if (!found || dist < bestDist)
            {
                found = true;
                bestDist = dist;
                surfaceY = candidateY;
            }
        }
        return found;
    }

    private void BuildScavengerTollOutpostVisuals()
    {
        var timberMat = new StandardMaterial3D { AlbedoColor = new GColor(0.36f, 0.24f, 0.14f), Roughness = 0.90f };
        var boneMat = new StandardMaterial3D { AlbedoColor = new GColor(0.90f, 0.86f, 0.76f), Roughness = 0.50f };
        var lanternMat = new StandardMaterial3D
        {
            AlbedoColor = new GColor(1.0f, 0.48f, 0.12f),
            EmissionEnabled = true,
            Emission = new GColor(1.0f, 0.42f, 0.08f),
            EmissionEnergyMultiplier = 2.6f
        };
        var pearlTreasuryMat = new StandardMaterial3D
        {
            AlbedoColor = new GColor(0.75f, 0.94f, 1.0f),
            EmissionEnabled = true,
            Emission = new GColor(0.55f, 0.88f, 1.0f),
            EmissionEnergyMultiplier = 2.2f
        };

        var outpostNode = new Node3D { Name = "ScavengerTollOutpost", Position = new GVector3(3.4f, 0.0f, 1.6f) };
        _outpostNode = outpostNode;
        AddChild(outpostNode);

        // Tall Toll Totem Pole + Crossbar + Bone Skull Trophy + Hanging Orange Lanterns + Pearl Treasury Bowl
        AddBox(outpostNode, new GVector3(0.22f, 2.8f, 0.22f), new GVector3(0, 1.4f, 0), timberMat);
        AddBox(outpostNode, new GVector3(1.40f, 0.16f, 0.16f), new GVector3(0, 2.45f, 0), timberMat);
        AddBox(outpostNode, new GVector3(0.42f, 0.38f, 0.42f), new GVector3(0, 2.85f, 0), boneMat);
        AddBox(outpostNode, new GVector3(0.24f, 0.32f, 0.24f), new GVector3(-0.58f, 2.15f, 0), lanternMat);
        AddBox(outpostNode, new GVector3(0.24f, 0.32f, 0.24f), new GVector3( 0.58f, 2.15f, 0), lanternMat);

        // Pearl Barter Pedestal & Treasury Pearls
        AddBox(outpostNode, new GVector3(0.65f, 0.35f, 0.65f), new GVector3(-0.75f, 0.18f, 0.35f), timberMat);
        AddBox(outpostNode, new GVector3(0.18f, 0.18f, 0.18f), new GVector3(-0.85f, 0.42f, 0.35f), pearlTreasuryMat);
        AddBox(outpostNode, new GVector3(0.18f, 0.18f, 0.18f), new GVector3(-0.65f, 0.42f, 0.35f), pearlTreasuryMat);
    }

    private void BuildDropbugRig()
    {
        var chitinMat = new StandardMaterial3D { AlbedoColor = new GColor(0.14f, 0.12f, 0.18f), Roughness = 0.45f };
        var mandibleMat = new StandardMaterial3D { AlbedoColor = new GColor(0.75f, 0.18f, 0.22f), Roughness = 0.35f };

        _dropbugRig = new Node3D { Name = "DropbugRig", Position = new GVector3(0, 5.5f, 0) };
        AddChild(_dropbugRig);

        // Chitinous arched carapace + 6 grasping ceiling legs + twin scythe mandibles
        AddBox(_dropbugRig, new GVector3(0.55f, 0.28f, 0.85f), GVector3.Zero, chitinMat);
        AddBox(_dropbugRig, new GVector3(0.08f, 0.12f, 0.45f), new GVector3(-0.18f, -0.05f, 0.55f), mandibleMat);
        AddBox(_dropbugRig, new GVector3(0.08f, 0.12f, 0.45f), new GVector3( 0.18f, -0.05f, 0.55f), mandibleMat);

        for (int leg = -1; leg <= 1; leg++)
        {
            AddBox(_dropbugRig, new GVector3(0.50f, 0.08f, 0.08f), new GVector3(-0.42f, -0.10f, leg * 0.28f), chitinMat);
            AddBox(_dropbugRig, new GVector3(0.50f, 0.08f, 0.08f), new GVector3( 0.42f, -0.10f, leg * 0.28f), chitinMat);
        }
    }

    private void BuildCentipedeRig()
    {
        var darkBodyMat = new StandardMaterial3D { AlbedoColor = new GColor(0.15f, 0.15f, 0.17f), Roughness = 0.6f };
        var armorPlateMat = new StandardMaterial3D { AlbedoColor = new GColor(0.92f, 0.36f, 0.08f), Roughness = 0.35f };
        var shockNodeMat = new StandardMaterial3D
        {
            AlbedoColor = new GColor(0.30f, 0.88f, 1.0f),
            EmissionEnabled = true,
            Emission = new GColor(0.25f, 0.80f, 1.0f),
            EmissionEnergyMultiplier = 2.4f
        };

        _centipedeSegmentNodes = new Node3D[8];
        for (int i = 0; i < 8; i++)
        {
            var seg = new Node3D { Name = $"CentipedeSeg_{i}" };
            AddChild(seg);

            // Inner segment core + dorsal orange chitinous carapace shell + lateral legs
            AddBox(seg, new GVector3(0.38f, 0.26f, 0.38f), GVector3.Zero, darkBodyMat);
            AddBox(seg, new GVector3(0.44f, 0.14f, 0.40f), new GVector3(0, 0.12f, 0), armorPlateMat);
            AddBox(seg, new GVector3(0.68f, 0.06f, 0.08f), new GVector3(0, -0.08f, 0), darkBodyMat);

            // Terminal bio-electric capacitor electrodes on both Head (0) and Tail (7)
            if (i == 0 || i == 7)
            {
                AddBox(seg, new GVector3(0.12f, 0.12f, 0.26f), new GVector3(-0.14f, 0.04f, 0.24f), shockNodeMat);
                AddBox(seg, new GVector3(0.12f, 0.12f, 0.26f), new GVector3( 0.14f, 0.04f, 0.24f), shockNodeMat);
            }

            _centipedeSegmentNodes[i] = seg;
        }
    }

    private void BuildKingVultureRig()
    {
        var plumageMat = new StandardMaterial3D { AlbedoColor = new GColor(0.26f, 0.22f, 0.28f), Roughness = 0.75f };
        var maskMat = new StandardMaterial3D { AlbedoColor = new GColor(0.92f, 0.88f, 0.78f), Roughness = 0.40f };
        var harpoonMat = new StandardMaterial3D
        {
            AlbedoColor = new GColor(0.95f, 0.22f, 0.18f),
            EmissionEnabled = true,
            Emission = new GColor(0.90f, 0.15f, 0.10f),
            EmissionEnergyMultiplier = 1.6f
        };

        _vultureRig = new Node3D { Name = "KingVultureRig", Position = new GVector3(2.8f, 3.8f, -1.2f) };
        AddChild(_vultureRig);

        // Thoracic gas-sac body + cranial bone mask + twin pneumatic harpoon pylons
        AddBox(_vultureRig, new GVector3(0.75f, 0.65f, 1.15f), GVector3.Zero, plumageMat);
        AddBox(_vultureRig, new GVector3(0.46f, 0.42f, 0.36f), new GVector3(0, 0.22f, 0.72f), maskMat);
        AddBox(_vultureRig, new GVector3(0.14f, 0.14f, 0.65f), new GVector3(-0.48f, 0.25f, 0.35f), harpoonMat);
        AddBox(_vultureRig, new GVector3(0.14f, 0.14f, 0.65f), new GVector3( 0.48f, 0.25f, 0.35f), harpoonMat);

        _vultureLeftWing = new Node3D { Position = new GVector3(-0.40f, 0.15f, 0.0f) };
        _vultureRig.AddChild(_vultureLeftWing);
        AddBox(_vultureLeftWing, new GVector3(1.65f, 0.10f, 0.65f), new GVector3(-0.82f, 0, 0), plumageMat);

        _vultureRightWing = new Node3D { Position = new GVector3(0.40f, 0.15f, 0.0f) };
        _vultureRig.AddChild(_vultureRightWing);
        AddBox(_vultureRightWing, new GVector3(1.65f, 0.10f, 0.65f), new GVector3(0.82f, 0, 0), plumageMat);
    }

    private void BuildScavengerRig()
    {
        var furMat = new StandardMaterial3D { AlbedoColor = new GColor(0.58f, 0.42f, 0.28f), Roughness = 0.85f };
        var eyeMat = new StandardMaterial3D
        {
            AlbedoColor = new GColor(1.0f, 0.85f, 0.20f),
            EmissionEnabled = true,
            Emission = new GColor(1.0f, 0.75f, 0.10f),
            EmissionEnergyMultiplier = 2.0f
        };
        var spearMat = new StandardMaterial3D { AlbedoColor = new GColor(0.70f, 0.72f, 0.78f), Metallic = 0.85f, Roughness = 0.25f };
        var pearlMat = new StandardMaterial3D
        {
            AlbedoColor = new GColor(0.95f, 0.96f, 1.0f),
            EmissionEnabled = true,
            Emission = new GColor(0.75f, 0.88f, 1.0f),
            EmissionEnergyMultiplier = 1.8f
        };

        _scavengerRig = new Node3D { Name = "ScavengerTribalRig", Position = new GVector3(2.2f, 0.0f, 2.2f) };
        AddChild(_scavengerRig);

        // Hunched torso, head, wide expressive eyes, antlers, and 3-slot back/hand inventory (Spear + Data Pearl)
        AddBox(_scavengerRig, new GVector3(0.44f, 0.68f, 0.32f), new GVector3(0, 0.65f, 0), furMat);
        AddBox(_scavengerRig, new GVector3(0.38f, 0.36f, 0.38f), new GVector3(0, 1.18f, 0.08f), furMat);
        AddBox(_scavengerRig, new GVector3(0.10f, 0.10f, 0.06f), new GVector3(-0.11f, 1.22f, 0.26f), eyeMat);
        AddBox(_scavengerRig, new GVector3(0.10f, 0.10f, 0.06f), new GVector3( 0.11f, 1.22f, 0.26f), eyeMat);

        // Held Rebar Spear in right hand + Glowing Pearl at belt
        AddBox(_scavengerRig, new GVector3(0.06f, 0.06f, 1.55f), new GVector3(0.32f, 0.82f, 0.25f), spearMat);
        AddBox(_scavengerRig, new GVector3(0.16f, 0.16f, 0.16f), new GVector3(-0.28f, 0.72f, 0.12f), pearlMat);
    }

    public int CopyWorldColliderCapsules(Span<(NVector3 FeetPos, float Radius, float Height)> dest)
    {
        if (_dropbugEngine == null || dest.Length == 0) return 0;
        int n = 0;
        GVector3 anchor = GlobalPosition;
        if (n < dest.Length)
        {
            var dp = _dropbugEngine.Position;
            dest[n++] = (new NVector3(anchor.X + dp.X, anchor.Y + dp.Y - 0.25f, anchor.Z + dp.Z), 0.55f, 0.70f);
        }
        var chunks = _centipedeEngine.Chunks;
        for (int i = 0; i < chunks.Length && n < dest.Length; i++)
        {
            var cp = chunks[i].Position;
            float r = MathF.Max(0.25f, chunks[i].Radius);
            dest[n++] = (new NVector3(anchor.X + cp.X, anchor.Y + cp.Y - r, anchor.Z + cp.Z), r + 0.12f, r * 2.0f);
        }
        if (n < dest.Length && _vultureEngine != null)
        {
            var vp = _vultureEngine.TorsoPosition;
            dest[n++] = (new NVector3(anchor.X + vp.X, anchor.Y + vp.Y - 0.5f, anchor.Z + vp.Z), 0.85f, 1.15f);
        }
        if (n < dest.Length && _scavengerRig != null)
        {
            var sp = _scavengerRig.Position;
            dest[n++] = (new NVector3(anchor.X + sp.X, anchor.Y + sp.Y, anchor.Z + sp.Z), 0.40f, 1.50f);
        }
        return n;
    }

    private static void AddBox(Node3D parent, GVector3 size, GVector3 localPos, Material mat)
    {
        var inst = new MeshInstance3D
        {
            Mesh = BuildCwBoxArrayMesh(size),
            Position = localPos,
            MaterialOverride = mat
        };
        parent.AddChild(inst);
    }

    private static ArrayMesh BuildCwBoxArrayMesh(GVector3 size)
    {
        float hx = size.X * 0.5f;
        float hy = size.Y * 0.5f;
        float hz = size.Z * 0.5f;
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);

        static void Quad(SurfaceTool s, GVector3 a, GVector3 b, GVector3 c, GVector3 d, GVector3 n)
        {
            s.SetNormal(n); s.AddVertex(a);
            s.SetNormal(n); s.AddVertex(b);
            s.SetNormal(n); s.AddVertex(c);
            s.SetNormal(n); s.AddVertex(a);
            s.SetNormal(n); s.AddVertex(c);
            s.SetNormal(n); s.AddVertex(d);
        }

        // Godot CW front-facing winding
        Quad(st, new(-hx, -hy, hz), new(-hx, hy, hz), new(hx, hy, hz), new(hx, -hy, hz), new(0, 0, 1));
        Quad(st, new(hx, -hy, -hz), new(hx, hy, -hz), new(-hx, hy, -hz), new(-hx, -hy, -hz), new(0, 0, -1));
        Quad(st, new(hx, -hy, hz), new(hx, hy, hz), new(hx, hy, -hz), new(hx, -hy, -hz), new(1, 0, 0));
        Quad(st, new(-hx, -hy, -hz), new(-hx, hy, -hz), new(-hx, hy, hz), new(-hx, -hy, hz), new(-1, 0, 0));
        Quad(st, new(-hx, hy, hz), new(-hx, hy, -hz), new(hx, hy, -hz), new(hx, hy, hz), new(0, 1, 0));
        Quad(st, new(-hx, -hy, -hz), new(-hx, -hy, hz), new(hx, -hy, hz), new(hx, -hy, -hz), new(0, -1, 0));

        return st.Commit();
    }
}
