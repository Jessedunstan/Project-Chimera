using System;
using System.Collections.Concurrent;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Physics;
using Chimera.Core.Voxels;
using Chimera.Staging.MagicSliders;
using Godot;
using SVector3 = System.Numerics.Vector3;

namespace Chimera.Presentation.Godot.World;

/// <summary>
/// Global Hero ballistic spell simulation (PhysicalSpellEngine), CloudburstCall 0-7 water injection,
/// and procedural CW-wound ArrayMesh MultiMeshInstance3D spell-orb tracers across TEST SEED 3249654f4f44954.
/// </summary>
public partial class MainWorld
{
    private readonly record struct PendingSpellCast(
        SpellCastKind Kind,
        SVector3 Origin,
        SVector3 Dir,
        bool HasTensor,
        SpellTensorDescriptor Tensor);

    private readonly record struct PendingSpellImpactFx(
        Vector3 HitWorldPos,
        Vector3 Dir,
        SpellTensorDescriptor Tensor,
        bool DidMutateVoxel,
        MaterialId DebrisMaterial,
        int VoxelsMutatedCount,
        bool AddCameraTrauma,
        string NarrativeFeedback);

    private readonly PhysicalSpellEngine _physicalSpellEngine = new();
    private readonly ConcurrentQueue<PendingSpellCast> _pendingSpellCasts = new();
    private readonly ConcurrentQueue<FluidVfxImpulseGpu> _pendingSpellVfxImpulses = new();
    private readonly ConcurrentQueue<PendingSpellImpactFx> _pendingSpellImpactFx = new();
    private readonly bool[] _workerSlotHasTensor = new bool[PhysicalSpellEngine.MaxActiveProjectiles];
    private readonly SpellTensorDescriptor[] _workerSlotTensors = new SpellTensorDescriptor[PhysicalSpellEngine.MaxActiveProjectiles];
    private readonly bool[] _workerWasProjectileActive = new bool[PhysicalSpellEngine.MaxActiveProjectiles];
    private readonly FluidVfxImpulseGpu[] _workerSpellImpulseScratch = new FluidVfxImpulseGpu[PhysicalSpellEngine.MaxEmittedImpulsesPerTick];
    private readonly ActiveSpellProjectile[] _publishedSpellProjectiles = new ActiveSpellProjectile[PhysicalSpellEngine.MaxActiveProjectiles];
    private readonly ActiveSpellProjectile[] _renderSpellProjectilesScratch = new ActiveSpellProjectile[PhysicalSpellEngine.MaxActiveProjectiles];
    private readonly object _spellSnapshotLock = new();
    private readonly object _superJumpLock = new();
    private SuperJumpBuffState _publishedSuperJumpState = new() { FallDamageMultiplier = 1.0f };

    private MultiMeshInstance3D? _globalSpellOrbsInstance;
    private MultiMesh? _globalSpellOrbsMultiMesh;
    private float _globalSpellOrbPulseTime;

    public void ActivateHeroAetherVault(float durationSeconds = SuperJumpBuffEngine.DefaultDurationSeconds)
    {
        lock (_superJumpLock)
        {
            _physicalSpellEngine.ActivateHeroSuperJump(durationSeconds);
            _publishedSuperJumpState = _physicalSpellEngine.HeroSuperJumpBuff;
        }
    }

    public SuperJumpBuffState GetHeroSuperJumpState()
    {
        lock (_superJumpLock)
        {
            return _publishedSuperJumpState;
        }
    }

    public float GetHeroFallDamageMultiplier()
    {
        lock (_superJumpLock)
        {
            return _publishedSuperJumpState.IsLandingCushionActive
                ? _publishedSuperJumpState.FallDamageMultiplier
                : 1.0f;
        }
    }

    public SuperJumpStepResult StepHeroSuperJump(
        float dt,
        bool jumpHeld,
        bool isGrounded,
        SVector3 position,
        ref SVector3 velocity,
        float gravityAccelMps2,
        float baseJumpSpeedMps,
        bool useRadialGravity = false,
        SVector3 radialCenter = default)
    {
        lock (_superJumpLock)
        {
            var res = _physicalSpellEngine.StepHeroSuperJump(
                dt,
                jumpHeld,
                isGrounded,
                position,
                ref velocity,
                gravityAccelMps2,
                baseJumpSpeedMps,
                useRadialGravity,
                radialCenter);
            _publishedSuperJumpState = _physicalSpellEngine.HeroSuperJumpBuff;
            return res;
        }
    }

    public string GetAetherVaultStatusText()
    {
        var sj = GetHeroSuperJumpState();
        if (!sj.IsActive && !sj.IsBoostedAirborne) return string.Empty;
        if (!sj.IsActive) return "⚡ Aether-Vault: Feather-Fall Cushion Active";
        return $"⚡ Aether-Vault {sj.RemainingSeconds:F1}s | Charge: {sj.ChargeRatio * 100.0f:F0}% [Safe Landing]";
    }

    private static SpellCastKind MapTensorToSpellCastKind(in SpellTensorDescriptor tensor)
    {
        if (Chimera.Presentation.Godot.Magic.ArcaneHotbarController.IsAetherVaultTensor(in tensor))
        {
            return SpellCastKind.AetherVault;
        }

        if (tensor.SubstanceCore == MagicSubstanceCore.Water)
        {
            return tensor.TemperatureKelvin < 273.15f
                ? SpellCastKind.RimeLance
                : SpellCastKind.CloudburstCall;
        }

        if (tensor.SubstanceCore == MagicSubstanceCore.Force ||
            tensor.SubstanceCore == MagicSubstanceCore.Void ||
            tensor.SubstanceCore == MagicSubstanceCore.Granite ||
            tensor.DestructiveYieldOverpressureKpa >= 4800.0f)
        {
            return SpellCastKind.ConcussiveOrb;
        }

        if (tensor.SubstanceCore == MagicSubstanceCore.Steam && tensor.TemperatureKelvin < 373.15f)
        {
            return SpellCastKind.GaleSurge;
        }

        return SpellCastKind.PyreBolt;
    }

    private void EnqueueHeroArcaneSpellProjectile(SVector3 origin, SVector3 dir, in SpellTensorDescriptor tensor)
    {
        SpellCastKind kind = MapTensorToSpellCastKind(in tensor);
        _pendingSpellCasts.Enqueue(new PendingSpellCast(kind, origin, dir, true, tensor));
    }

    private bool TryEnqueueSpellCastCommand(string cmd, Vector3 heroPos, Vector3 aimForward, out string feedback)
    {
        SpellCastKind kind;
        if (cmd.Equals("/vfx_heat", StringComparison.OrdinalIgnoreCase) || cmd.Equals("/cast pyre_bolt", StringComparison.OrdinalIgnoreCase))
        {
            kind = SpellCastKind.PyreBolt;
            feedback = "Cast [Pyre Bolt] (+440K HeatSlider): ignites dry ground & boils nearby moisture into steam!";
        }
        else if (cmd.Equals("/vfx_cold", StringComparison.OrdinalIgnoreCase) || cmd.Equals("/cast rime_lance", StringComparison.OrdinalIgnoreCase))
        {
            kind = SpellCastKind.RimeLance;
            feedback = "Cast [Rime Lance] (-115K Cryo + Moisture): crystallizes frost & freezes shallow water!";
        }
        else if (cmd.Equals("/vfx_blast", StringComparison.OrdinalIgnoreCase) || cmd.Equals("/cast concussive_orb", StringComparison.OrdinalIgnoreCase))
        {
            kind = SpellCastKind.ConcussiveOrb;
            feedback = "Cast [Concussive Orb] (+320K, 12 m/s blast): carves shock crater & kicks up dust plumes!";
        }
        else if (cmd.Equals("/vfx_rain", StringComparison.OrdinalIgnoreCase) || cmd.Equals("/cast cloudburst_call", StringComparison.OrdinalIgnoreCase))
        {
            kind = SpellCastKind.CloudburstCall;
            feedback = "Cast [Cloudburst Call]: launches saturated deluge orb injecting 0-7 pressurized water on impact!";
        }
        else if (cmd.Equals("/vfx_wind", StringComparison.OrdinalIgnoreCase) || cmd.Equals("/cast gale_surge", StringComparison.OrdinalIgnoreCase))
        {
            kind = SpellCastKind.GaleSurge;
            feedback = "Cast [Gale Surge]: aerodynamic gust wave!";
        }
        else if (cmd.Equals("/vfx_vault", StringComparison.OrdinalIgnoreCase) ||
                 cmd.Equals("/cast aether_vault", StringComparison.OrdinalIgnoreCase) ||
                 cmd.Equals("/cast aether-vault", StringComparison.OrdinalIgnoreCase) ||
                 cmd.Equals("/cast skyward_leap", StringComparison.OrdinalIgnoreCase))
        {
            kind = SpellCastKind.AetherVault;
            feedback = "Cast [Aether-Vault]: 60s Skyward Leap active! Hold [Space] to charge jump, release to vault skyward with safe landing cushion.";
        }
        else
        {
            feedback = string.Empty;
            return false;
        }

        SVector3 castOrigin = new(heroPos.X, heroPos.Y + 1.25f, heroPos.Z);
        SVector3 castDir = aimForward.LengthSquared() > 0.01f
            ? new SVector3(aimForward.X, aimForward.Y, aimForward.Z)
            : new SVector3(0.0f, -0.25f, -1.0f);
        _pendingSpellCasts.Enqueue(new PendingSpellCast(kind, castOrigin, castDir, false, default));
        return true;
    }

    /// <summary>Simulation worker (60Hz): steps PhysicalSpellEngine (Overworld or Radial Hollow Earth), evaluates ballistic spell voxel impacts, and publishes orb transforms.</summary>
    internal void StepPhysicalSpellsOnWorker()
    {
        bool useRadialGravity = IsRadialHollowEarthActive;
        VoxelWorld? activeVoxelWorld = useRadialGravity ? _radialHollowVoxelWorld : _voxelWorld;
        SVector3 radialCenter = _radialHollowConfig.SphereCenter;

        while (_pendingSpellCasts.TryDequeue(out var cast))
        {
            if (cast.Kind == SpellCastKind.AetherVault)
            {
                ActivateHeroAetherVault(SuperJumpBuffEngine.DefaultDurationSeconds);
                var vaultTensor = cast.HasTensor
                    ? cast.Tensor
                    : Chimera.Presentation.Godot.Magic.ArcaneHotbarController.CreateAetherVaultTensor();
                SVector3 upDir = SuperJumpBuffEngine.ComputeUpDirection(cast.Origin, useRadialGravity, radialCenter, SVector3.UnitY);
                _pendingSpellImpactFx.Enqueue(new PendingSpellImpactFx(
                    new Vector3(cast.Origin.X, cast.Origin.Y, cast.Origin.Z),
                    new Vector3(upDir.X, upDir.Y, upDir.Z),
                    vaultTensor,
                    DidMutateVoxel: false,
                    DebrisMaterial: MaterialId.None,
                    VoxelsMutatedCount: 0,
                    AddCameraTrauma: false,
                    NarrativeFeedback: "Aether-Vault invoked (60s)! Hold [Space] to charge leap, release to vault skyward with safe landing cushion."));
                continue;
            }

            var preCast = _physicalSpellEngine.Projectiles;
            int slotIdx = -1;
            for (int i = 0; i < PhysicalSpellEngine.MaxActiveProjectiles; i++)
            {
                if (!preCast[i].IsActive)
                {
                    slotIdx = i;
                    break;
                }
            }
            if (slotIdx < 0) slotIdx = 0;

            _physicalSpellEngine.CastSpell(cast.Kind, cast.Origin, cast.Dir);
            _workerSlotHasTensor[slotIdx] = cast.HasTensor;
            _workerSlotTensors[slotIdx] = cast.Tensor;
        }

        var preStep = _physicalSpellEngine.Projectiles;
        for (int i = 0; i < PhysicalSpellEngine.MaxActiveProjectiles && i < preStep.Length; i++)
        {
            _workerWasProjectileActive[i] = preStep[i].IsActive;
            if (!preStep[i].IsActive)
            {
                _workerSlotHasTensor[i] = false;
            }
        }

        _physicalSpellEngine.Step(
            1.0f / 60.0f,
            activeVoxelWorld,
            cpuField: null,
            useRadialGravity: useRadialGravity,
            radialCenter: radialCenter);

        int impCount = _physicalSpellEngine.DrainImpulses(_workerSpellImpulseScratch);
        for (int i = 0; i < impCount; i++)
        {
            _pendingSpellVfxImpulses.Enqueue(_workerSpellImpulseScratch[i]);
        }

        var postStep = _physicalSpellEngine.Projectiles;
        int impactScanIdx = 0;
        while (_physicalSpellEngine.TryDequeueSpellImpact(out var impact))
        {
            int matchedSlot = -1;
            for (int s = impactScanIdx; s < PhysicalSpellEngine.MaxActiveProjectiles && s < postStep.Length; s++)
            {
                if (_workerWasProjectileActive[s] && !postStep[s].IsActive && postStep[s].Kind == impact.Kind)
                {
                    matchedSlot = s;
                    impactScanIdx = s + 1;
                    break;
                }
            }

            bool hasTensor = false;
            SpellTensorDescriptor tensor = default;
            if (matchedSlot >= 0)
            {
                hasTensor = _workerSlotHasTensor[matchedSlot];
                if (hasTensor)
                {
                    tensor = _workerSlotTensors[matchedSlot];
                    _workerSlotHasTensor[matchedSlot] = false;
                }
            }

            if (!useRadialGravity)
            {
                _detonateEngine.WakeDebrisNear(impact.Position, MathF.Max(2.0f, impact.RadiusMeters));
            }

            if (hasTensor)
            {
                Vector3 godotDir = impact.VelocityMs.LengthSquared() > 1e-6f
                    ? new Vector3(impact.VelocityMs.X, impact.VelocityMs.Y, impact.VelocityMs.Z).Normalized()
                    : new Vector3(0.0f, 0.0f, -1.0f);

                if (impact.HitSolid && activeVoxelWorld != null)
                {
                    int vx = (int)MathF.Floor(impact.Position.X);
                    int vy = (int)MathF.Floor(impact.Position.Y);
                    int vz = (int)MathF.Floor(impact.Position.Z);

                    SVector3 fallbackUp = useRadialGravity
                        ? SuperJumpBuffEngine.ComputeUpDirection(impact.Position, true, radialCenter, SVector3.UnitY)
                        : SVector3.UnitY;
                    SVector3 backDir = impact.VelocityMs.LengthSquared() > 1e-6f
                        ? -SVector3.Normalize(impact.VelocityMs)
                        : fallbackUp;
                    SVector3 backPos = impact.Position + backDir;
                    int plX = (int)MathF.Floor(backPos.X);
                    int plY = (int)MathF.Floor(backPos.Y);
                    int plZ = (int)MathF.Floor(backPos.Z);
                    if (plX == vx && plY == vy && plZ == vz)
                    {
                        SVector3 backPos2 = impact.Position + backDir * 1.5f;
                        plX = (int)MathF.Floor(backPos2.X);
                        plY = (int)MathF.Floor(backPos2.Y);
                        plZ = (int)MathF.Floor(backPos2.Z);
                    }

                    var arcaneImpact = DynamicArcaneVoxelImpactEngine.EvaluateAndApplyImpact(
                        activeVoxelWorld,
                        vx, vy, vz,
                        plX, plY, plZ,
                        in tensor);

                    if (arcaneImpact.DidMutateVoxel)
                    {
                        if (useRadialGravity)
                        {
                            _radialHollowMeshDirty = true;
                        }
                        else
                        {
                            RequestRemesh(RemeshWriter.Spells);
                        }
                    }

                    bool addTrauma = arcaneImpact.DidMutateVoxel &&
                        (arcaneImpact.Effect == ArcaneVoxelImpactEffect.RadialShockwaveExcavation ||
                         arcaneImpact.Effect == ArcaneVoxelImpactEffect.CelestialMeteorCrater ||
                         tensor.DestructiveYieldOverpressureKpa >= 4800.0f);

                    _pendingSpellImpactFx.Enqueue(new PendingSpellImpactFx(
                        new Vector3(vx + 0.5f, vy + 0.5f, vz + 0.5f),
                        godotDir,
                        tensor,
                        arcaneImpact.DidMutateVoxel,
                        arcaneImpact.NewMaterial != MaterialId.None ? arcaneImpact.NewMaterial : MaterialId.RockGranite,
                        arcaneImpact.VoxelsMutatedCount,
                        addTrauma,
                        arcaneImpact.NarrativeFeedback));
                }
                else
                {
                    _pendingSpellImpactFx.Enqueue(new PendingSpellImpactFx(
                        new Vector3(impact.Position.X, impact.Position.Y, impact.Position.Z),
                        godotDir,
                        tensor,
                        false,
                        MaterialId.None,
                        0,
                        false,
                        string.Empty));
                }
            }
            else if (impact.Kind == SpellCastKind.CloudburstCall)
            {
                InjectCloudburstWaterOnWorker(in impact, activeVoxelWorld, useRadialGravity, radialCenter);
            }
        }

        var live = _physicalSpellEngine.Projectiles;
        lock (_spellSnapshotLock)
        {
            for (int i = 0; i < _publishedSpellProjectiles.Length && i < live.Length; i++)
            {
                _publishedSpellProjectiles[i] = live[i];
            }
        }
    }

    private void InjectCloudburstWaterOnWorker(
        in SpellImpactEvent impact,
        VoxelWorld? targetWorld,
        bool useRadialGravity,
        SVector3 radialCenter)
    {
        if (targetWorld == null) return;

        int cx = (int)MathF.Floor(impact.Position.X);
        int cy = (int)MathF.Floor(impact.Position.Y);
        int cz = (int)MathF.Floor(impact.Position.Z);

        // If the projectile penetrated into a solid cell on the impact tick, step back slightly to surface air.
        if (targetWorld.GetVoxel(cx, cy, cz).IsSolid)
        {
            SVector3 localUp = useRadialGravity
                ? SuperJumpBuffEngine.ComputeUpDirection(impact.Position, true, radialCenter, SVector3.UnitY)
                : SVector3.UnitY;
            SVector3 stepUpPos = impact.Position + localUp;
            int ux = (int)MathF.Floor(stepUpPos.X);
            int uy = (int)MathF.Floor(stepUpPos.Y);
            int uz = (int)MathF.Floor(stepUpPos.Z);
            if (!targetWorld.GetVoxel(ux, uy, uz).IsSolid)
            {
                cx = ux;
                cy = uy;
                cz = uz;
            }
            else if (impact.VelocityMs.LengthSquared() > 1e-4f)
            {
                SVector3 back = impact.Position - SVector3.Normalize(impact.VelocityMs) * 0.85f;
                int bx = (int)MathF.Floor(back.X);
                int by = (int)MathF.Floor(back.Y);
                int bz = (int)MathF.Floor(back.Z);
                if (!targetWorld.GetVoxel(bx, by, bz).IsSolid)
                {
                    cx = bx;
                    cy = by;
                    cz = bz;
                }
            }
        }

        int rad = Math.Clamp((int)MathF.Ceiling(impact.RadiusMeters * 0.5f), 1, 3);
        int rSq = rad * rad;
        int injected = 0;

        for (int dy = -1; dy <= 1; dy++)
        {
            int wy = cy + dy;
            for (int dz = -rad; dz <= rad; dz++)
            {
                int wz = cz + dz;
                for (int dx = -rad; dx <= rad; dx++)
                {
                    if (dx * dx + dz * dz > rSq) continue;
                    int wx = cx + dx;

                    var cur = targetWorld.GetVoxel(wx, wy, wz);
                    if (cur.IsSolid) continue;
                    if (cur.IsFluid && cur.Material == MaterialId.LiquidWater && cur.FluidDepth1To7 >= 7) continue;

                    var water = Chimera.Core.Voxels.Voxel.CreateFluid(
                        MaterialId.LiquidWater,
                        Chimera.Core.Voxels.Voxel.StandardRoomTemperatureK,
                        0,
                        fluidDepth: 7);

                    if (targetWorld.SetVoxel(wx, wy, wz, water))
                    {
                        injected++;
                        targetWorld.MarkChunkDirty(VoxelWorld.WorldToChunk(wx, wy, wz, out _, out _, out _));

                        if (useRadialGravity)
                        {
                            _radialHollowLoop?.FluidSimulator.AddWater(wx, wy, wz, depth: 7);
                        }
                        else if (_hydrologyEngine != null)
                        {
                            int hx = wx - _hydrologyOffsetX;
                            int hy = wy - _hydrologyOffsetY;
                            int hz = wz - _hydrologyOffsetZ;
                            if (_hydrologyEngine.InBounds(hx, hy, hz))
                            {
                                _hydrologyEngine.SetSolid(hx, hy, hz, false);
                                _hydrologyEngine.AddWater(hx, hy, hz, 7);
                            }
                        }
                    }
                }
            }
        }

        if (injected > 0)
        {
            if (useRadialGravity)
            {
                _radialHollowMeshDirty = true;
            }
            else
            {
                RequestRemesh(RemeshWriter.Spells);
            }
        }
    }

    /// <summary>Main thread: forwards worker spell impulses & impact VFX/audio/UI and updates global Hero spell-orb tracers.</summary>
    private void UpdateGlobalSpellOrbs(float delta)
    {
        var sj = GetHeroSuperJumpState();
        _arcaneHotbarController?.UpdateAetherVaultBuffStatus(sj.IsActive, sj.RemainingSeconds, sj.ChargeRatio);

        while (_pendingSpellImpactFx.TryDequeue(out var fx))
        {
            var fxTensor = fx.Tensor;
            _arcaneParticleEmitter?.TriggerSpellBurst(fx.HitWorldPos, fx.Dir, in fxTensor);

            if (fx.DidMutateVoxel)
            {
                _placementAudioPlayer?.Play();
                _lastMiningFeedback = fx.NarrativeFeedback;
                _arcaneParticleEmitter?.TriggerExcavationDebrisBurst(
                    fx.HitWorldPos,
                    fx.DebrisMaterial,
                    fx.VoxelsMutatedCount);

                if (fx.AddCameraTrauma)
                {
                    _cameraController?.AddTrauma(0.55f);
                }

                TriggerAlertBanner(fx.NarrativeFeedback, 3.5f, new Color(0.2f, 0.9f, 1.0f));
                _commandChat?.AddLogMessage($"[color=#00e5ff]✨ Arcane Impact:[/color] {fx.NarrativeFeedback}");
            }
            else if (!string.IsNullOrEmpty(fx.NarrativeFeedback))
            {
                _placementAudioPlayer?.Play();
                _lastMiningFeedback = fx.NarrativeFeedback;
                TriggerAlertBanner(fx.NarrativeFeedback, 3.5f, new Color(0.35f, 0.92f, 1.0f));
                _commandChat?.AddLogMessage($"[color=#40e0ff]⚡ Aether-Vault:[/color] {fx.NarrativeFeedback}");
            }
        }

        if (_fluidVfxSite != null && !IsRadialHollowEarthActive)
        {
            while (_pendingSpellVfxImpulses.TryDequeue(out var imp))
            {
                _fluidVfxSite.EnqueueExternalImpulse(in imp);
            }
        }
        else
        {
            while (_pendingSpellVfxImpulses.TryDequeue(out _)) { }
        }

        EnsureGlobalSpellOrbsInitialized();
        if (_globalSpellOrbsMultiMesh == null) return;

        _globalSpellOrbPulseTime += delta;

        lock (_spellSnapshotLock)
        {
            Array.Copy(_publishedSpellProjectiles, _renderSpellProjectilesScratch, _publishedSpellProjectiles.Length);
        }

        int vis = 0;
        for (int i = 0; i < _renderSpellProjectilesScratch.Length && vis < _globalSpellOrbsMultiMesh.InstanceCount; i++)
        {
            ref readonly var p = ref _renderSpellProjectilesScratch[i];
            if (!p.IsActive) continue;

            float pulse = 0.85f + 0.22f * MathF.Sin(_globalSpellOrbPulseTime * 18.0f + i);
            float scale = Math.Clamp(p.RadiusMeters * 0.065f, 0.18f, 0.42f) * pulse;
            var pos = new Vector3(p.Position.X, p.Position.Y, p.Position.Z);
            var col = new Color(p.ColorRgba.X, p.ColorRgba.Y, p.ColorRgba.Z, Math.Clamp(p.ColorRgba.W, 0.55f, 1.0f));
            var basis = Basis.Identity.Scaled(new Vector3(scale, scale, scale));

            _globalSpellOrbsMultiMesh.SetInstanceTransform(vis, new Transform3D(basis, pos));
            _globalSpellOrbsMultiMesh.SetInstanceColor(vis, col);
            vis++;
        }

        _globalSpellOrbsMultiMesh.VisibleInstanceCount = vis;
    }

    private void EnsureGlobalSpellOrbsInitialized()
    {
        if (_globalSpellOrbsMultiMesh != null) return;

        var orbMat = new StandardMaterial3D
        {
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            VertexColorUseAsAlbedo = true,
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            CullMode = BaseMaterial3D.CullModeEnum.Back
        };

        _globalSpellOrbsMultiMesh = new MultiMesh
        {
            TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
            UseColors = true,
            InstanceCount = PhysicalSpellEngine.MaxActiveProjectiles,
            VisibleInstanceCount = 0,
            Mesh = BuildProceduralSpellOrbArrayMesh(latSegs: 8, lonSegs: 12)
        };

        _globalSpellOrbsInstance = new MultiMeshInstance3D
        {
            Name = "GlobalHeroSpellOrbs",
            Multimesh = _globalSpellOrbsMultiMesh,
            MaterialOverride = orbMat,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
        };
        AddChild(_globalSpellOrbsInstance);
    }

    private static ArrayMesh BuildProceduralSpellOrbArrayMesh(int latSegs, int lonSegs)
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);

        for (int lat = 0; lat < latSegs; lat++)
        {
            float th0 = MathF.PI * lat / latSegs;
            float th1 = MathF.PI * (lat + 1) / latSegs;
            for (int lon = 0; lon < lonSegs; lon++)
            {
                float ph0 = 2.0f * MathF.PI * lon / lonSegs;
                float ph1 = 2.0f * MathF.PI * (lon + 1) / lonSegs;

                Vector3 p00 = new(MathF.Sin(th0) * MathF.Cos(ph0), MathF.Cos(th0), MathF.Sin(th0) * MathF.Sin(ph0));
                Vector3 p10 = new(MathF.Sin(th1) * MathF.Cos(ph0), MathF.Cos(th1), MathF.Sin(th1) * MathF.Sin(ph0));
                Vector3 p11 = new(MathF.Sin(th1) * MathF.Cos(ph1), MathF.Cos(th1), MathF.Sin(th1) * MathF.Sin(ph1));
                Vector3 p01 = new(MathF.Sin(th0) * MathF.Cos(ph1), MathF.Cos(th0), MathF.Sin(th0) * MathF.Sin(ph1));

                EmitSpellTriCw(st, p00, p01, p11);
                EmitSpellTriCw(st, p00, p11, p10);
            }
        }

        return st.Commit();
    }

    private static void EmitSpellTriCw(SurfaceTool st, Vector3 a, Vector3 b, Vector3 c)
    {
        Vector3 cross = (b - a).Cross(c - a);
        if (cross.LengthSquared() < 1e-10f) return;
        Vector3 hint = (a + b + c) / 3.0f;
        if (cross.Dot(hint) > 0.0f)
        {
            (b, c) = (c, b);
            cross = -cross;
        }
        Vector3 n = (-cross).Normalized();
        st.SetNormal(n); st.SetColor(Colors.White); st.AddVertex(a);
        st.SetNormal(n); st.SetColor(Colors.White); st.AddVertex(b);
        st.SetNormal(n); st.SetColor(Colors.White); st.AddVertex(c);
    }
}
