using System;
using System.Collections.Generic;
using Godot;
using Chimera.Core.Ecology;
using Chimera.Core.Ecology.Behavior;
using Chimera.Core.Ecology.FoodWeb;
using Chimera.Core.Ecology.Kinematics;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Physics;
using Chimera.Core.Presentation;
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
    private KinematicBodyState _scavengerCollider;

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
    public float? AvailableFloraBiomassKgOverride { get; set; }
    public ulong WorldMicroTickOffset { get; set; }
    public float CurrentDaylight01 { get; private set; } = 1.0f;

    public DropbugAmbushEngine Dropbug => _dropbugEngine;
    public CentipedeKinematicsEngine Centipede => _centipedeEngine;
    public VultureKinematicsAndHarpoonEngine Vulture => _vultureEngine;
    public ScavengerTribeAndBallisticsEngine Scavenger => _scavengerEngine;

    public void SetEnvironmentContext(
        ulong worldMicroTick,
        float? daylight01 = null,
        FoodWebEcosystem? foodWeb = null,
        float? availableFloraBiomassKg = null)
    {
        WorldMicroTickOffset = worldMicroTick > _microTick ? worldMicroTick - _microTick : 0UL;
        Daylight01Override = daylight01;
        AvailableFloraBiomassKgOverride = availableFloraBiomassKg;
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
        _scavengerCollider = new KinematicBodyState(
            feetPosition: _scavengerLocalPos,
            halfExtents: new NVector3(0.34f, 0.75f, 0.34f));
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
        if (_dropbugEngine.State == DropbugState.WallAscent && !_dropbugHasRealCeiling && _localVolume != null)
        {
            var dp = _dropbugEngine.Position;
            if (!VoxelRaycast.Cast(_localVolume, dp, NVector3.UnitY, 6.0f, out _) && dp.Y > _dropbugAnchorCeilingY)
            {
                _dropbugEngine.Position = new NVector3(dp.X, _dropbugAnchorCeilingY, dp.Z);
            }
        }

        // Prevent Dropbug rig from sitting inside solid terrain voxels via AabbVoxelCollider
        if (_localVolume != null)
        {
            var dp = _dropbugEngine.Position;
            var dropHalf = new NVector3(0.42f, 0.30f, 0.42f);
            var dropFeet = new NVector3(dp.X, dp.Y - dropHalf.Y, dp.Z);
            if (AabbVoxelCollider.Overlaps(_localVolume, Chimera.Core.Physics.Aabb.FromFeetCenter(dropFeet, dropHalf)))
            {
                float stepY = _dropbugEngine.State == DropbugState.CeilingStalking ? -0.45f : 0.45f;
                AabbVoxelCollider.MoveAlongAxis(_localVolume, ref dropFeet, dropHalf, 1, stepY);
                _dropbugEngine.Position = new NVector3(dropFeet.X, dropFeet.Y + dropHalf.Y, dropFeet.Z);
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

        // Respect VoxelWorld wall occupancy ahead of the lead segment via VoxelRaycast + AabbVoxelCollider
        if (centipedeDir.LengthSquared() > 0.01f && _localVolume != null)
        {
            NVector3 probeOrigin = leadPos + new NVector3(0.0f, 0.35f, 0.0f);
            NVector3 probeFeet = leadPos + centipedeDir * 0.65f;
            var probeHalf = new NVector3(0.32f, 0.55f, 0.32f);
            if (VoxelRaycast.Cast(_localVolume, probeOrigin, centipedeDir, maxDistance: 1.15f, out _) ||
                AabbVoxelCollider.Overlaps(_localVolume, Chimera.Core.Physics.Aabb.FromFeetCenter(probeFeet, probeHalf)))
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
        if (_localVolume != null && flightDir.LengthSquared() > 1e-4f &&
            VoxelRaycast.Cast(_localVolume, preVulturePos, NVector3.Normalize(flightDir), maxDistance: 2.5f, out var obstacleHit))
        {
            flightDir += obstacleHit.Normal * 1.25f;
        }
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

        if (_localVolume != null)
        {
            NVector3 vultFeet = _vultureEngine.TorsoPosition - new NVector3(0.0f, _vultureCollider.HalfExtents.Y, 0.0f);
            if (AabbVoxelCollider.Overlaps(_localVolume, Chimera.Core.Physics.Aabb.FromFeetCenter(vultFeet, _vultureCollider.HalfExtents)))
            {
                AabbVoxelCollider.MoveAlongAxis(_localVolume, ref vultFeet, _vultureCollider.HalfExtents, 1, 0.65f);
                _vultureEngine.TorsoPosition = vultFeet + new NVector3(0.0f, _vultureCollider.HalfExtents.Y, 0.0f);
            }
            _vultureCollider.Position = vultFeet;
            _vultureCollider.Velocity = _vultureEngine.Velocity;
        }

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

        float availableFloraKg = AvailableFloraBiomassKgOverride.HasValue
            ? Math.Max(0.0f, AvailableFloraBiomassKgOverride.Value)
            : (foodWeb.Nodes.TryGetValue("GlowShroom", out var shroom) ? shroom.CurrentBiomass : 0.0f);

        _scavengerEngine.StepSimulation(
            effectiveTick,
            daylight01: daylight01,
            isExerting: isExerting,
            hasThreat: hasThreat,
            foodWeb: foodWeb,
            availableForageBiomassKg: availableFloraKg);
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

        // Step Scavenger through swept AabbVoxelCollider (terrain, slopes, walls & ceilings) against VoxelWorld
        if (_localVolume != null)
        {
            if (moveSpeed > 0.01f && moveDir.LengthSquared() > 0.01f &&
                VoxelRaycast.Cast(_localVolume, _scavengerLocalPos + new NVector3(0f, 0.85f, 0f), moveDir, maxDistance: 1.0f, out var scavWall))
            {
                moveDir = new NVector3(scavWall.Normal.Z, 0.0f, -scavWall.Normal.X);
            }

            _scavengerCollider.Position = _scavengerLocalPos;
            var scavInput = new KinematicInput(
                moveDirection: new System.Numerics.Vector2(moveDir.X, moveDir.Z),
                jump: false,
                dive: false,
                moveSpeed: moveSpeed,
                jumpVelocity: 6.0f,
                gravity: 9.81f);
            AabbVoxelCollider.Step(_localVolume, ref _scavengerCollider, in scavInput);
            _scavengerLocalPos = _scavengerCollider.Position;

            if (moveSpeed > 0.01f && moveDir.LengthSquared() > 0.01f && mode != CreatureBehaviorMode.Hunting)
            {
                _scavengerYaw = MathF.Atan2(moveDir.X, moveDir.Z);
            }
        }
        else if (moveSpeed > 0.01f && moveDir.LengthSquared() > 0.01f)
        {
            _scavengerLocalPos += moveDir * (moveSpeed * dt);
            if (mode != CreatureBehaviorMode.Hunting)
            {
                _scavengerYaw = MathF.Atan2(moveDir.X, moveDir.Z);
            }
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
        var outpostNode = new Node3D { Name = "ScavengerTollOutpost", Position = new GVector3(3.4f, 0.0f, 1.6f) };
        _outpostNode = outpostNode;
        AddChild(outpostNode);

        // Tall Toll Totem Pole + Carved Crossbar + Horned Bone Skull Trophy (Law IV & Law X micro-voxels)
        const uint barkHi = 0xFF7A5230u, barkMid = 0xFF5C3D24u, barkLo = 0xFF382314u;
        const uint ironDark = 0xFF3C424Au, stoneMid = 0xFF50545Cu, stoneLo = 0xFF343840u;
        const uint boneHi = 0xFFF2EAD6u, boneMid = 0xFFE6DEC6u, boneLo = 0xFFB0A68Eu;

        var totem = new MicroVoxelGridSculptor(0.065f);
        totem.FillBox(-2, 2, 0, 1, -2, 2, stoneMid, MaterialId.RockBasalt);
        totem.FillBox(-2, 2, 0, 0, -2, 2, stoneLo, MaterialId.RockBasalt);
        for (int y = 2; y <= 40; y++)
        {
            uint col = (y % 5 == 0) ? barkHi : ((y % 3 == 0) ? barkLo : barkMid);
            totem.FillBox(-1, 1, y, y, -1, 1, col, MaterialId.WoodOak);
            if (y == 12 || y == 24 || y == 35)
                totem.FillBox(-1, 1, y, y, -1, 1, ironDark, MaterialId.MetalIron);
        }
        // Crossbar & hanging lashing points
        totem.FillBox(-10, 10, 36, 37, -1, 1, barkMid, MaterialId.WoodOak);
        totem.FillBox(-10, 10, 37, 37, 0, 1, barkHi, MaterialId.WoodOak);
        totem.Set(-9, 35, 0, ironDark, MaterialId.MetalIron);
        totem.Set(9, 35, 0, ironDark, MaterialId.MetalIron);

        // Horned Bone Skull Trophy mounted atop totem
        totem.FillBox(-3, 3, 40, 45, -2, 2, boneMid, MaterialId.Bone);
        totem.FillBox(-2, 2, 46, 46, -2, 2, boneHi, MaterialId.Bone);
        totem.FillBox(-2, 2, 39, 39, -1, 2, boneLo, MaterialId.Bone);
        totem.Remove(-2, 43, 2); totem.Remove(2, 43, 2); // Hollow eye sockets
        totem.Remove(0, 41, 2);                            // Nasal notch
        totem.Set(-1, 39, 2, boneHi, MaterialId.Bone);
        totem.Set(1, 39, 2, boneHi, MaterialId.Bone);
        for (int side = -1; side <= 1; side += 2)
        {
            totem.Set(side * 4, 44, 0, boneLo, MaterialId.Bone);
            totem.Set(side * 5, 45, 0, boneMid, MaterialId.Bone);
            totem.Set(side * 5, 46, -1, boneHi, MaterialId.Bone);
        }
        AddMicroVoxelMesh(outpostNode, "TotemPoleAndSkull", totem.ToArray(), GVector3.Zero,
            CreateVertexColorMaterial(roughness: 0.85f, metallic: 0.05f));

        // Open-cage wrought-iron Hanging Lanterns with glowing orange ember cores
        var cageGrid = new MicroVoxelGridSculptor(0.038f);
        cageGrid.FillBox(0, 0, 4, 6, 0, 0, ironDark, MaterialId.MetalIron);
        cageGrid.FillBox(-3, 3, 3, 3, -3, 3, ironDark, MaterialId.MetalIron);
        cageGrid.FillBox(-3, 3, -3, -3, -3, 3, ironDark, MaterialId.MetalIron);
        for (int y = -2; y <= 2; y++)
        {
            cageGrid.Set(-3, y, -3, ironDark, MaterialId.MetalIron);
            cageGrid.Set(3, y, -3, ironDark, MaterialId.MetalIron);
            cageGrid.Set(-3, y, 3, ironDark, MaterialId.MetalIron);
            cageGrid.Set(3, y, 3, ironDark, MaterialId.MetalIron);
        }
        ArrayMesh lanternCageMesh = VoxelToolMeshBuilder.BuildMesh(cageGrid.ToArray());

        var emberGrid = new MicroVoxelGridSculptor(0.038f);
        emberGrid.FillBox(-1, 1, -2, 1, -1, 1, 0xFFFF7A1Fu, MaterialId.GemRuby);
        emberGrid.Set(0, 2, 0, 0xFFFFD866u, MaterialId.GemRuby);
        ArrayMesh lanternEmberMesh = VoxelToolMeshBuilder.BuildMesh(emberGrid.ToArray());

        var ironMat = CreateVertexColorMaterial(roughness: 0.45f, metallic: 0.70f);
        var lanternMat = CreateVertexColorMaterial(
            roughness: 0.25f, metallic: 0.0f,
            emissive: true, emissionColor: new GColor(1.0f, 0.42f, 0.08f), emissionEnergy: 2.6f);

        AddPrebuiltMicroVoxelMesh(outpostNode, "LanternCageL", lanternCageMesh, new GVector3(-0.58f, 2.15f, 0), ironMat);
        AddPrebuiltMicroVoxelMesh(outpostNode, "LanternEmberL", lanternEmberMesh, new GVector3(-0.58f, 2.15f, 0), lanternMat);
        AddPrebuiltMicroVoxelMesh(outpostNode, "LanternCageR", lanternCageMesh, new GVector3(0.58f, 2.15f, 0), ironMat);
        AddPrebuiltMicroVoxelMesh(outpostNode, "LanternEmberR", lanternEmberMesh, new GVector3(0.58f, 2.15f, 0), lanternMat);

        // Pearl Barter Pedestal & Faceted Treasury Pearls
        var pedestal = new MicroVoxelGridSculptor(0.055f);
        pedestal.FillBox(-5, 5, 0, 1, -5, 5, barkLo, MaterialId.WoodOak);
        pedestal.FillBox(-4, 4, 2, 5, -4, 4, barkMid, MaterialId.WoodOak);
        pedestal.FillBox(-5, 5, 6, 6, -5, 5, barkHi, MaterialId.WoodOak);
        pedestal.FillBox(-3, 3, 6, 6, -3, 3, stoneLo, MaterialId.RockBasalt); // Recessed offering bowl
        AddMicroVoxelMesh(outpostNode, "BarterPedestal", pedestal.ToArray(), new GVector3(-0.75f, 0.0f, 0.35f),
            CreateVertexColorMaterial(roughness: 0.88f, metallic: 0.04f));

        ArrayMesh pearlMesh = BuildFacetedPearlMesh(0.036f, 0xFFBFF0FFu, 0xFF8CD8FAu);
        var pearlTreasuryMat = CreateVertexColorMaterial(
            roughness: 0.18f, metallic: 0.05f,
            emissive: true, emissionColor: new GColor(0.55f, 0.88f, 1.0f), emissionEnergy: 2.2f);
        AddPrebuiltMicroVoxelMesh(outpostNode, "TreasuryPearlL", pearlMesh, new GVector3(-0.85f, 0.42f, 0.35f), pearlTreasuryMat);
        AddPrebuiltMicroVoxelMesh(outpostNode, "TreasuryPearlR", pearlMesh, new GVector3(-0.65f, 0.42f, 0.35f), pearlTreasuryMat);
    }

    private void BuildDropbugRig()
    {
        _dropbugRig = new Node3D { Name = "DropbugRig", Position = new GVector3(0, 5.5f, 0) };
        AddChild(_dropbugRig);

        // Sculpted Chitinous Carapace, 6 Multi-Joint Grasping Legs, and Scythe Mandibles
        const uint chitinHi = 0xFF423A58u, chitinMid = 0xFF241E30u, chitinLo = 0xFF14101Au;
        const uint crimsonHi = 0xFFD93842u, crimsonLo = 0xFF8C1E26u;

        var body = new MicroVoxelGridSculptor(0.050f);
        // Contoured abdomen & cephalothorax
        body.FillBox(-4, 4, -1, 1, -7, 5, chitinMid, MaterialId.Bone);
        body.FillBox(-3, 3, 2, 2, -6, 4, chitinHi, MaterialId.Bone);
        body.FillBox(-3, 3, -2, -2, -6, 4, chitinLo, MaterialId.Bone);
        body.FillBox(-2, 2, 0, 1, -9, -8, chitinLo, MaterialId.Bone); // Tapered abdomen tip
        body.FillBox(-3, 3, 0, 1, 6, 7, chitinMid, MaterialId.Bone);   // Cephalothorax head
        // Dorsal warning chevrons
        body.Set(0, 2, -2, crimsonLo, MaterialId.Bone);
        body.Set(-1, 2, -3, crimsonLo, MaterialId.Bone);
        body.Set(1, 2, -3, crimsonLo, MaterialId.Bone);
        body.Set(0, 2, 1, crimsonLo, MaterialId.Bone);

        // Twin curved scythe mandibles
        for (int side = -1; side <= 1; side += 2)
        {
            body.FillBox(side * 3, side * 3, -1, 0, 8, 10, crimsonLo, MaterialId.Bone);
            body.Set(side * 2, -1, 11, crimsonHi, MaterialId.Bone);
            body.Set(side * 2, -1, 12, crimsonHi, MaterialId.Bone);
            body.Set(side * 1, -1, 13, crimsonHi, MaterialId.Bone);
        }

        // 6 Articulated Grasping Ceiling Legs (femur + downturned tibia claw)
        int[] legZ = { -5, 0, 4 };
        for (int l = 0; l < legZ.Length; l++)
        {
            int z = legZ[l];
            for (int side = -1; side <= 1; side += 2)
            {
                body.FillBox(Math.Min(side * 5, side * 8), Math.Max(side * 5, side * 8), 0, 0, z, z, chitinMid, MaterialId.Bone);
                body.Set(side * 8, -1, z, chitinLo, MaterialId.Bone);
                body.Set(side * 9, -2, z, chitinLo, MaterialId.Bone);
                body.Set(side * 8, -3, z, crimsonLo, MaterialId.Bone);
            }
        }
        AddMicroVoxelMesh(_dropbugRig, "DropbugCarapace", body.ToArray(), GVector3.Zero,
            CreateVertexColorMaterial(roughness: 0.42f, metallic: 0.12f));

        // Glowing predator ocelli
        var eyes = new MicroVoxelGridSculptor(0.035f);
        eyes.Set(-4, 1, 10, 0xFFFF3845u, MaterialId.GemRuby);
        eyes.Set(4, 1, 10, 0xFFFF3845u, MaterialId.GemRuby);
        AddMicroVoxelMesh(_dropbugRig, "DropbugEyes", eyes.ToArray(), GVector3.Zero,
            CreateVertexColorMaterial(roughness: 0.2f, metallic: 0.0f,
                emissive: true, emissionColor: new GColor(0.95f, 0.18f, 0.22f), emissionEnergy: 1.8f));
    }

    private void BuildCentipedeRig()
    {
        const uint bodyDark = 0xFF26262Au, bodyShadow = 0xFF16161Au;
        const uint armorHi = 0xFFFF8C30u, armorMid = 0xFFEB5C14u, armorLo = 0xFF9C2E08u;

        ToolMicroVoxel[] BuildSegmentVoxels(bool isHead, bool isTail)
        {
            var g = new MicroVoxelGridSculptor(0.042f);
            // Rounded dark inner body core
            g.FillBox(-3, 3, -2, 2, -3, 3, bodyDark, MaterialId.Bone);
            g.FillBox(-4, 4, -1, 1, -3, 3, bodyDark, MaterialId.Bone);
            g.FillBox(-3, 3, -2, -2, -2, 2, bodyShadow, MaterialId.Bone);
            // Dorsal orange chitinous carapace shell with hue-shifted ridge
            g.FillBox(-5, 5, 2, 2, -4, 4, armorLo, MaterialId.Bone);
            g.FillBox(-4, 4, 3, 3, -4, 4, armorMid, MaterialId.Bone);
            g.FillBox(-2, 2, 4, 4, -3, 3, armorHi, MaterialId.Bone);
            // Articulated lateral legs
            for (int side = -1; side <= 1; side += 2)
            {
                g.FillBox(Math.Min(side * 5, side * 7), Math.Max(side * 5, side * 7), -1, -1, 0, 0, bodyDark, MaterialId.Bone);
                g.Set(side * 7, -2, 0, bodyShadow, MaterialId.Bone);
                g.Set(side * 8, -3, 0, armorLo, MaterialId.Bone);
            }
            if (isHead || isTail)
            {
                int dirZ = isHead ? 1 : -1;
                g.FillBox(-4, 4, 0, 2, dirZ * 4, dirZ * 4, armorMid, MaterialId.Bone);
            }
            return g.ToArray();
        }

        ArrayMesh headMesh = VoxelToolMeshBuilder.BuildMesh(BuildSegmentVoxels(isHead: true, isTail: false));
        ArrayMesh midMesh = VoxelToolMeshBuilder.BuildMesh(BuildSegmentVoxels(isHead: false, isTail: false));
        ArrayMesh tailMesh = VoxelToolMeshBuilder.BuildMesh(BuildSegmentVoxels(isHead: false, isTail: true));

        var bodyMat = CreateVertexColorMaterial(roughness: 0.40f, metallic: 0.14f);
        var shockNodeMat = CreateVertexColorMaterial(
            roughness: 0.20f, metallic: 0.05f,
            emissive: true, emissionColor: new GColor(0.25f, 0.80f, 1.0f), emissionEnergy: 2.4f);

        var headElectrode = new MicroVoxelGridSculptor(0.036f);
        headElectrode.FillBox(-4, -3, 0, 1, 5, 9, 0xFF4DE0FFu, MaterialId.GemCrystal);
        headElectrode.FillBox(3, 4, 0, 1, 5, 9, 0xFF4DE0FFu, MaterialId.GemCrystal);
        headElectrode.Set(-3, 2, 10, 0xFFD0FAFFu, MaterialId.GemCrystal);
        headElectrode.Set(3, 2, 10, 0xFFD0FAFFu, MaterialId.GemCrystal);
        ArrayMesh headElectrodeMesh = VoxelToolMeshBuilder.BuildMesh(headElectrode.ToArray());

        var tailElectrode = new MicroVoxelGridSculptor(0.036f);
        tailElectrode.FillBox(-4, -3, 0, 1, -9, -5, 0xFF4DE0FFu, MaterialId.GemCrystal);
        tailElectrode.FillBox(3, 4, 0, 1, -9, -5, 0xFF4DE0FFu, MaterialId.GemCrystal);
        tailElectrode.Set(-3, 2, -10, 0xFFD0FAFFu, MaterialId.GemCrystal);
        tailElectrode.Set(3, 2, -10, 0xFFD0FAFFu, MaterialId.GemCrystal);
        ArrayMesh tailElectrodeMesh = VoxelToolMeshBuilder.BuildMesh(tailElectrode.ToArray());

        _centipedeSegmentNodes = new Node3D[8];
        for (int i = 0; i < 8; i++)
        {
            var seg = new Node3D { Name = $"CentipedeSeg_{i}" };
            AddChild(seg);

            ArrayMesh segMesh = i == 0 ? headMesh : (i == 7 ? tailMesh : midMesh);
            AddPrebuiltMicroVoxelMesh(seg, "SegmentBody", segMesh, GVector3.Zero, bodyMat);

            if (i == 0)
                AddPrebuiltMicroVoxelMesh(seg, "ShockElectrodes", headElectrodeMesh, GVector3.Zero, shockNodeMat);
            else if (i == 7)
                AddPrebuiltMicroVoxelMesh(seg, "ShockElectrodes", tailElectrodeMesh, GVector3.Zero, shockNodeMat);

            _centipedeSegmentNodes[i] = seg;
        }
    }

    private void BuildKingVultureRig()
    {
        _vultureRig = new Node3D { Name = "KingVultureRig", Position = new GVector3(2.8f, 3.8f, -1.2f) };
        AddChild(_vultureRig);

        const uint plumHi = 0xFF564A60u, plumMid = 0xFF423847u, plumLo = 0xFF26202Bu;
        const uint maskHi = 0xFFF5EFE0u, maskMid = 0xFFEBE0C7u, maskLo = 0xFFB8AB90u;
        const uint steelCol = 0xFF58606Eu, brassCol = 0xFFD49E48u;

        // Thoracic gas-sac body + feathered tail fan + sculpted cranial bone mask + twin pneumatic harpoon pylons
        var body = new MicroVoxelGridSculptor(0.070f);
        body.FillBox(-4, 4, -3, 3, -6, 5, plumMid, MaterialId.Bone);
        body.FillBox(-3, 3, 4, 4, -5, 4, plumHi, MaterialId.Bone);
        body.FillBox(-3, 3, -4, -4, -4, 4, plumLo, MaterialId.Bone);
        body.FillBox(-5, 5, -2, 2, -3, 2, plumMid, MaterialId.Bone); // Swelled thoracic gas-sac flanks
        // Tail fan feathers
        body.FillBox(-4, 4, 0, 1, -9, -7, plumLo, MaterialId.Bone);
        body.Set(-4, 0, -10, plumLo, MaterialId.Bone);
        body.Set(0, 1, -10, plumHi, MaterialId.Bone);
        body.Set(4, 0, -10, plumLo, MaterialId.Bone);
        // Tucked talons
        for (int side = -1; side <= 1; side += 2)
        {
            body.FillBox(side * 2, side * 2, -6, -4, -1, 0, maskLo, MaterialId.Bone);
            body.Set(side * 2, -6, 1, maskLo, MaterialId.Bone);
        }
        // Feathered neck & carved ivory bone mask
        body.FillBox(-2, 2, 1, 3, 6, 7, plumLo, MaterialId.Bone);
        body.FillBox(-3, 3, 1, 5, 8, 11, maskMid, MaterialId.Bone);
        body.FillBox(-2, 2, 5, 6, 8, 10, maskHi, MaterialId.Bone);
        body.Remove(-2, 3, 11); body.Remove(2, 3, 11); // Recessed eye sockets
        body.FillBox(-1, 1, 1, 2, 12, 13, maskLo, MaterialId.Bone); // Hooked beak
        body.Set(0, 0, 13, maskHi, MaterialId.Bone);
        // Twin pneumatic harpoon pylons
        for (int side = -1; side <= 1; side += 2)
        {
            body.FillBox(side * 6, side * 6, 3, 4, -1, 6, steelCol, MaterialId.MetalSteel);
            body.Set(side * 6, 3, 5, brassCol, MaterialId.MetalBrass);
        }
        AddMicroVoxelMesh(_vultureRig, "VultureTorsoAndMask", body.ToArray(), GVector3.Zero,
            CreateVertexColorMaterial(roughness: 0.70f, metallic: 0.12f));

        // Emissive crimson pneumatic harpoon tips & eye glints
        var accents = new MicroVoxelGridSculptor(0.050f);
        accents.FillBox(-9, -8, 4, 5, 9, 13, 0xFFF2382Eu, MaterialId.GemRuby);
        accents.FillBox(8, 9, 4, 5, 9, 13, 0xFFF2382Eu, MaterialId.GemRuby);
        accents.Set(-3, 4, 15, 0xFFFF5533u, MaterialId.GemRuby);
        accents.Set(3, 4, 15, 0xFFFF5533u, MaterialId.GemRuby);
        AddMicroVoxelMesh(_vultureRig, "VultureHarpoonTips", accents.ToArray(), GVector3.Zero,
            CreateVertexColorMaterial(roughness: 0.25f, metallic: 0.10f,
                emissive: true, emissionColor: new GColor(0.90f, 0.15f, 0.10f), emissionEnergy: 1.6f));

        // Articulated feathered micro-voxel wings (pivoting at shoulder joints)
        ToolMicroVoxel[] BuildWingVoxels(int dirX)
        {
            var w = new MicroVoxelGridSculptor(0.070f);
            for (int i = 0; i <= 21; i++)
            {
                int x = i * dirX;
                // Leading bone/muscle spar
                w.FillBox(x, x, 0, 1, 2, 3, i < 12 ? plumHi : plumMid, MaterialId.Bone);
                // Wing membrane & secondary feathers
                int rearZ = i < 14 ? -3 : (i < 18 ? -2 : -1);
                w.FillBox(x, x, 0, 0, rearZ, 1, plumMid, MaterialId.Bone);
                // Staggered primary flight feathers
                if ((i % 2) == 0 && i >= 4)
                    w.Set(x, 0, rearZ - 1, plumLo, MaterialId.Bone);
            }
            return w.ToArray();
        }

        var wingMat = CreateVertexColorMaterial(roughness: 0.75f, metallic: 0.05f);
        _vultureLeftWing = new Node3D { Name = "VultureLeftWing", Position = new GVector3(-0.40f, 0.15f, 0.0f) };
        _vultureRig.AddChild(_vultureLeftWing);
        AddMicroVoxelMesh(_vultureLeftWing, "LeftWingFeathers", BuildWingVoxels(-1), GVector3.Zero, wingMat);

        _vultureRightWing = new Node3D { Name = "VultureRightWing", Position = new GVector3(0.40f, 0.15f, 0.0f) };
        _vultureRig.AddChild(_vultureRightWing);
        AddMicroVoxelMesh(_vultureRightWing, "RightWingFeathers", BuildWingVoxels(1), GVector3.Zero, wingMat);
    }

    private void BuildScavengerRig()
    {
        _scavengerRig = new Node3D { Name = "ScavengerTribalRig", Position = new GVector3(2.2f, 0.0f, 2.2f) };
        AddChild(_scavengerRig);

        const uint furHi = 0xFFB08458u, furMid = 0xFF946B47u, furLo = 0xFF5C4028u;
        const uint antlerCol = 0xFFE2D8C0u;

        // Hunched torso, digitigrade legs, arms, skull/snout, and branching antlers
        var body = new MicroVoxelGridSculptor(0.045f);
        // Legs & feet
        for (int side = -1; side <= 1; side += 2)
        {
            body.FillBox(side * 3, side * 3, 0, 1, 0, 2, furLo, MaterialId.Bone);
            body.FillBox(side * 3, side * 3, 2, 9, -1, 0, furLo, MaterialId.Bone);
        }
        // Hunched fur torso & spine tufts
        body.FillBox(-4, 4, 10, 20, -3, 2, furMid, MaterialId.Bone);
        body.FillBox(-3, 3, 18, 21, -2, 3, furHi, MaterialId.Bone);
        body.FillBox(-3, 3, 10, 13, -3, -2, furLo, MaterialId.Bone);
        for (int y = 14; y <= 22; y += 2)
            body.Set(0, y, -4, furLo, MaterialId.Bone);
        // Arms reaching forward for spear & pearl
        body.FillBox(-6, -5, 15, 19, 0, 2, furMid, MaterialId.Bone);
        body.FillBox(-6, -6, 15, 16, 3, 4, furLo, MaterialId.Bone);
        body.FillBox(5, 6, 15, 19, 0, 2, furMid, MaterialId.Bone);
        body.FillBox(6, 6, 17, 18, 3, 5, furLo, MaterialId.Bone);
        // Hunched head & snout
        body.FillBox(-3, 3, 22, 28, -1, 5, furMid, MaterialId.Bone);
        body.FillBox(-2, 2, 28, 29, 0, 4, furHi, MaterialId.Bone);
        body.FillBox(-2, 2, 23, 25, 6, 7, furLo, MaterialId.Bone);
        // Branching tribal antlers
        for (int side = -1; side <= 1; side += 2)
        {
            body.FillBox(side * 3, side * 3, 29, 32, 0, 0, antlerCol, MaterialId.Bone);
            body.FillBox(side * 4, side * 4, 32, 35, -1, -1, antlerCol, MaterialId.Bone);
            body.Set(side * 5, 34, 0, antlerCol, MaterialId.Bone);
            body.Set(side * 2, 33, 1, antlerCol, MaterialId.Bone);
        }
        AddMicroVoxelMesh(_scavengerRig, "ScavengerBody", body.ToArray(), GVector3.Zero,
            CreateVertexColorMaterial(roughness: 0.85f, metallic: 0.04f));

        // Wide expressive glowing eyes
        var eyes = new MicroVoxelGridSculptor(0.032f);
        eyes.FillBox(-4, -3, 37, 38, 8, 8, 0xFFFFD833u, MaterialId.GemCrystal);
        eyes.FillBox(3, 4, 37, 38, 8, 8, 0xFFFFD833u, MaterialId.GemCrystal);
        AddMicroVoxelMesh(_scavengerRig, "ScavengerEyes", eyes.ToArray(), GVector3.Zero,
            CreateVertexColorMaterial(roughness: 0.2f, metallic: 0.0f,
                emissive: true, emissionColor: new GColor(1.0f, 0.75f, 0.10f), emissionEnergy: 2.0f));

        // Held Rebar Spear in right hand
        var spear = new MicroVoxelGridSculptor(0.032f);
        const uint rebarSteel = 0xFFB2B8C7u, rebarRust = 0xFF7D5C4Au, spearTip = 0xFFE2E8F5u;
        for (int z = -22; z <= 18; z++)
            spear.Set(0, 0, z, (z % 4 == 0) ? rebarRust : rebarSteel, MaterialId.MetalSteel);
        spear.FillBox(-1, 1, -1, 1, 19, 21, rebarSteel, MaterialId.MetalSteel);
        spear.FillBox(0, 0, 0, 0, 22, 25, spearTip, MaterialId.MetalSteel);
        AddMicroVoxelMesh(_scavengerRig, "RebarSpear", spear.ToArray(), new GVector3(0.32f, 0.82f, 0.25f),
            CreateVertexColorMaterial(roughness: 0.25f, metallic: 0.85f));

        // Glowing Data Pearl at belt
        ArrayMesh heldPearlMesh = BuildFacetedPearlMesh(0.032f, 0xFFF2F5FFu, 0xFFC0E0FFu);
        AddPrebuiltMicroVoxelMesh(_scavengerRig, "BeltDataPearl", heldPearlMesh, new GVector3(-0.28f, 0.72f, 0.12f),
            CreateVertexColorMaterial(roughness: 0.18f, metallic: 0.05f,
                emissive: true, emissionColor: new GColor(0.75f, 0.88f, 1.0f), emissionEnergy: 1.8f));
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

    private sealed class MicroVoxelGridSculptor
    {
        private readonly float _voxelSize;
        private readonly Dictionary<(int X, int Y, int Z), (uint ColorRgba, MaterialId Material)> _cells = new(256);

        public MicroVoxelGridSculptor(float voxelSize) => _voxelSize = voxelSize;

        public void Set(int x, int y, int z, uint colorRgba, MaterialId material)
            => _cells[(x, y, z)] = (colorRgba, material);

        public void Remove(int x, int y, int z)
            => _cells.Remove((x, y, z));

        public void FillBox(int x0, int x1, int y0, int y1, int z0, int z1, uint colorRgba, MaterialId material)
        {
            int minX = Math.Min(x0, x1), maxX = Math.Max(x0, x1);
            int minY = Math.Min(y0, y1), maxY = Math.Max(y0, y1);
            int minZ = Math.Min(z0, z1), maxZ = Math.Max(z0, z1);
            for (int y = minY; y <= maxY; y++)
                for (int z = minZ; z <= maxZ; z++)
                    for (int x = minX; x <= maxX; x++)
                        _cells[(x, y, z)] = (colorRgba, material);
        }

        public ToolMicroVoxel[] ToArray()
        {
            var result = new ToolMicroVoxel[_cells.Count];
            var size = new NVector3(_voxelSize, _voxelSize, _voxelSize);
            int idx = 0;
            foreach (var kvp in _cells)
            {
                result[idx++] = new ToolMicroVoxel(
                    new NVector3(kvp.Key.X * _voxelSize, kvp.Key.Y * _voxelSize, kvp.Key.Z * _voxelSize),
                    size,
                    kvp.Value.ColorRgba,
                    kvp.Value.Material);
            }
            return result;
        }
    }

    private static ArrayMesh BuildFacetedPearlMesh(float voxelSize, uint coreCol, uint facetCol)
    {
        var g = new MicroVoxelGridSculptor(voxelSize);
        g.FillBox(-1, 1, -1, 1, -1, 1, coreCol, MaterialId.GemOpal);
        g.Set(0, 2, 0, facetCol, MaterialId.GemOpal);
        g.Set(0, -2, 0, facetCol, MaterialId.GemOpal);
        g.Set(2, 0, 0, facetCol, MaterialId.GemOpal);
        g.Set(-2, 0, 0, facetCol, MaterialId.GemOpal);
        g.Set(0, 0, 2, facetCol, MaterialId.GemOpal);
        g.Set(0, 0, -2, facetCol, MaterialId.GemOpal);
        return VoxelToolMeshBuilder.BuildMesh(g.ToArray());
    }

    private static StandardMaterial3D CreateVertexColorMaterial(
        float roughness = 0.65f,
        float metallic = 0.08f,
        bool emissive = false,
        GColor emissionColor = default,
        float emissionEnergy = 1.0f)
    {
        var mat = new StandardMaterial3D
        {
            VertexColorUseAsAlbedo = true,
            Roughness = roughness,
            Metallic = metallic,
            CullMode = BaseMaterial3D.CullModeEnum.Back
        };
        if (emissive)
        {
            mat.EmissionEnabled = true;
            mat.Emission = emissionColor;
            mat.EmissionEnergyMultiplier = emissionEnergy;
        }
        return mat;
    }

    private static void AddMicroVoxelMesh(
        Node3D parent,
        string name,
        ToolMicroVoxel[] voxels,
        GVector3 localPos,
        StandardMaterial3D materialOverride)
    {
        AddPrebuiltMicroVoxelMesh(parent, name, VoxelToolMeshBuilder.BuildMesh(voxels), localPos, materialOverride);
    }

    private static void AddPrebuiltMicroVoxelMesh(
        Node3D parent,
        string name,
        ArrayMesh mesh,
        GVector3 localPos,
        StandardMaterial3D materialOverride)
    {
        materialOverride.CullMode = BaseMaterial3D.CullModeEnum.Back;
        var inst = new MeshInstance3D
        {
            Name = name,
            Mesh = mesh,
            Position = localPos,
            MaterialOverride = materialOverride
        };
        parent.AddChild(inst);
    }
}
