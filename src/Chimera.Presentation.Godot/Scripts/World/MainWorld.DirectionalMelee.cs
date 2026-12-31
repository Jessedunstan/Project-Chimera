using System;
using System.Collections.Concurrent;
using System.Globalization;
using Godot;
using Chimera.Core.Combat;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Presentation;
using Chimera.Core.Voxels;
using Chimera.Presentation.Godot.Camera;
using GColor = Godot.Color;
using GVector2 = Godot.Vector2;
using GVector3 = Godot.Vector3;
using SVector2 = System.Numerics.Vector2;
using SVector3 = System.Numerics.Vector3;

namespace Chimera.Presentation.Godot.World;

/// <summary>
/// Presentation &amp; 60 Hz simulation bridge for Phase 10A: Tactile Directional Melee, Kick &amp; Sandbox Throwables.
/// Wires mouse-vector swing detection, hold-LMB charge, physical kick (<c>[F]</c> or <c>/kick</c>),
/// timed block/parry (<c>RMB</c>), directional evade, and off-hand throwables (<c>[X]</c> or <c>/throw</c>)
/// through <see cref="DirectionalMeleeAndThrowablesEngine"/> and lock-free
/// <see cref="DoubleBufferedSnapshot{T}"/>. Renders procedural CW-wound <see cref="ArrayMesh"/> knives,
/// flasks, runic scrolls, sparring targets, and hazard rings using multi-octave procedural bump shaders
/// (<c>cull_back</c>, <c>depth_draw_opaque</c>, <c>CastShadow = On</c>).
/// </summary>
public partial class MainWorld
{
    private enum DirectionalMeleeCmdKind : byte
    {
        Swing = 0,
        Kick = 1,
        ParryBegin = 2,
        ParryEnd = 3,
        Evade = 4,
        ThrowOffHand = 5,
        SelectThrowable = 6,
        CycleThrowable = 7,
        SpawnTargets = 8,
        Reset = 9
    }

    private readonly record struct DirectionalMeleeRequest(
        DirectionalMeleeCmdKind Kind,
        MeleeSwingDirection SwingDir,
        ThrowableKind Throwable,
        SVector3 Origin,
        SVector3 Direction,
        SVector2 MoveVec,
        float ScalarA);

    private readonly object _directionalMeleeLock = new();
    private readonly DirectionalMeleeAndThrowablesEngine _directionalMeleeEngine = new();
    private readonly ConcurrentQueue<DirectionalMeleeRequest> _pendingDirectionalMeleeRequests = new();
    private bool _directionalMeleeInitialized;

    // Input tracking (main thread)
    private bool _meleeLmbHeld;
    private GVector2 _meleeMouseDeltaAccum;
    private ulong _meleeLmbPressTick;

    // Procedural CW-wound meshes & bump shaders (main thread)
    private Node3D? _directionalMeleeRoot;
    private ArrayMesh? _meleeKnifeMesh;
    private ArrayMesh? _meleeFlaskMesh;
    private ArrayMesh? _meleeScrollMesh;
    private ArrayMesh? _meleeTargetMesh;
    private ArrayMesh? _meleeHazardRingMesh;
    private ArrayMesh? _meleeSwingArcMesh;

    private readonly MeshInstance3D?[] _meleeThrowableMeshes = new MeshInstance3D?[DirectionalMeleeAndThrowablesEngine.MaxActiveThrowables];
    private readonly ShaderMaterial?[] _meleeThrowableMaterials = new ShaderMaterial?[DirectionalMeleeAndThrowablesEngine.MaxActiveThrowables];
    private readonly MeshInstance3D?[] _meleeHazardMeshes = new MeshInstance3D?[DirectionalMeleeAndThrowablesEngine.MaxActiveHazardZones];
    private readonly ShaderMaterial?[] _meleeHazardMaterials = new ShaderMaterial?[DirectionalMeleeAndThrowablesEngine.MaxActiveHazardZones];
    private readonly MeshInstance3D?[] _meleeTargetMeshes = new MeshInstance3D?[DirectionalMeleeAndThrowablesEngine.MaxCombatants];
    private readonly ShaderMaterial?[] _meleeTargetMaterials = new ShaderMaterial?[DirectionalMeleeAndThrowablesEngine.MaxCombatants];
    private readonly Label3D?[] _meleeTargetLabels = new Label3D?[DirectionalMeleeAndThrowablesEngine.MaxCombatants];

    private MeshInstance3D? _meleeSwingArcInstance;
    private ShaderMaterial? _meleeSwingArcMaterial;
    private ulong _lastRenderedSwingTick;

    public DoubleBufferedSnapshot<DirectionalMeleeSnapshot> DirectionalMeleeSnapshotBuffer =>
        _directionalMeleeEngine.SnapshotBuffer;

    public DirectionalMeleeSnapshot LatestDirectionalMeleeSnapshot =>
        _directionalMeleeEngine.SnapshotBuffer.Current;

    // =========================================================================
    // Partial Integration Hooks (Wired by Integrator)
    // =========================================================================

    public void InitDirectionalMelee()
    {
        SVector3 heroPos;
        lock (_heroInputLock)
        {
            heroPos = _heroKinematicBody.Position != SVector3.Zero
                ? _heroKinematicBody.Position
                : new SVector3(_shelterCenterPos.X, _shelterCenterPos.Y + 1.5f, _shelterCenterPos.Z);
        }

        lock (_directionalMeleeLock)
        {
            _directionalMeleeEngine.AttachFluxBus(_causalFluxBus);
            _directionalMeleeEngine.AttachDfThermodynamics(_workOrderDfThermo, new SVector3(_shelterCenterPos.X, _shelterCenterPos.Y, _shelterCenterPos.Z));
            _directionalMeleeEngine.Reset(heroPos, HeroTotalMassKg(), DirectionalMeleeAndThrowablesEngine.DefaultHeroStamina);
            SeedSandboxSparringTargetsLocked(heroPos);
            _directionalMeleeEngine.Step(0UL, _voxelWorld, heroPos, -SVector3.UnitZ, SVector3.Zero);
            _directionalMeleeInitialized = true;
        }

        GD.Print($"[Chimera.Phase10A] Initialized DirectionalMeleeAndThrowablesEngine at ({heroPos.X:F1}, {heroPos.Y:F1}, {heroPos.Z:F1}) with {_directionalMeleeEngine.ActiveTargetCount} sparring targets.");
    }

    public void StepDirectionalMelee(ulong microTick)
    {
        if (!_directionalMeleeInitialized)
        {
            InitDirectionalMelee();
        }

        SVector3 heroPos;
        lock (_heroInputLock)
        {
            heroPos = _heroKinematicBody.Position;
        }

        SVector3 heroFwd = -SVector3.UnitZ;
        if (_cameraController?.Camera != null && IsInstanceValid(_cameraController.Camera))
        {
            GVector3 camFwd = -_cameraController.Camera.GlobalTransform.Basis.Z;
            heroFwd = new SVector3(camFwd.X, camFwd.Y, camFwd.Z);
        }

        SVector3 windVel = _snapshotBuffer?.Current?.Environment.WindVelocity ?? SVector3.Zero;

        lock (_directionalMeleeLock)
        {
            DrainDirectionalMeleeRequestsLocked(microTick, heroPos, heroFwd);
            int worldMutations = _directionalMeleeEngine.Step(microTick, _voxelWorld, heroPos, heroFwd, windVel);
            if (worldMutations > 0)
            {
                RequestRemesh(RemeshWriter.Spells);
            }
        }
    }

    public void RenderDirectionalMelee()
    {
        if (System.Environment.CurrentManagedThreadId != _mainThreadId) return;

        EnsureDirectionalMeleeVisuals();
        if (_directionalMeleeRoot == null) return;

        DirectionalMeleeSnapshot snap = _directionalMeleeEngine.SnapshotBuffer.Current;

        // 1. Render active thrown knives, splash flasks, and runic scrolls
        for (int i = 0; i < DirectionalMeleeAndThrowablesEngine.MaxActiveThrowables; i++)
        {
            MeshInstance3D? mi = _meleeThrowableMeshes[i];
            ShaderMaterial? mat = _meleeThrowableMaterials[i];
            if (mi == null || mat == null) continue;

            if (i >= snap.ThrowableCount || snap.Throwables[i].Active == 0)
            {
                mi.Visible = false;
                continue;
            }

            ref readonly ThrowableRenderItem item = ref snap.Throwables[i];
            mi.Visible = true;
            mi.Position = new GVector3(item.Position.X, item.Position.Y, item.Position.Z);

            ArrayMesh? targetMesh = item.Kind switch
            {
                ThrowableKind.SteelKnife or ThrowableKind.FireRunedKnife or ThrowableKind.FrostRunedKnife => _meleeKnifeMesh,
                ThrowableKind.RunicScroll => _meleeScrollMesh,
                _ => _meleeFlaskMesh
            };
            if (mi.Mesh != targetMesh)
            {
                mi.Mesh = targetMesh;
            }

            GVector3 vel = new(item.Velocity.X, item.Velocity.Y, item.Velocity.Z);
            if (vel.LengthSquared() > 1e-4f)
            {
                GVector3 fwd = vel.Normalized();
                GVector3 up = MathF.Abs(fwd.Y) < 0.92f ? GVector3.Up : GVector3.Right;
                Basis orient = Basis.LookingAt(fwd, up);
                mi.Transform = new Transform3D(orient.Rotated(GVector3.Right, item.SpinRadians), mi.Position);
            }

            ConfigureThrowableShaderUniforms(mat, item.Kind, snap.Telemetry.MicroTick);
        }

        // 2. Render active alchemical splash hazard rings
        for (int i = 0; i < DirectionalMeleeAndThrowablesEngine.MaxActiveHazardZones; i++)
        {
            MeshInstance3D? mi = _meleeHazardMeshes[i];
            ShaderMaterial? mat = _meleeHazardMaterials[i];
            if (mi == null || mat == null) continue;

            if (i >= snap.HazardZoneCount || snap.HazardZones[i].Active == 0)
            {
                mi.Visible = false;
                continue;
            }

            ref readonly HazardZoneRenderItem zone = ref snap.HazardZones[i];
            mi.Visible = true;
            mi.Position = new GVector3(zone.Center.X, zone.Center.Y + 0.08f, zone.Center.Z);
            float scale = MathF.Max(0.4f, zone.RadiusMeters);
            mi.Scale = new GVector3(scale, 1.0f, scale);
            ConfigureHazardShaderUniforms(mat, zone.Kind, zone.Intensity01, snap.Telemetry.MicroTick);
        }

        // 3. Render sparring/duelist physical combatant silhouettes & status labels
        for (int i = 0; i < DirectionalMeleeAndThrowablesEngine.MaxCombatants; i++)
        {
            MeshInstance3D? mi = _meleeTargetMeshes[i];
            ShaderMaterial? mat = _meleeTargetMaterials[i];
            Label3D? lbl = _meleeTargetLabels[i];
            if (mi == null || mat == null) continue;

            if (i >= snap.CombatantCount || snap.Combatants[i].Active == 0)
            {
                mi.Visible = false;
                if (lbl != null) lbl.Visible = false;
                continue;
            }

            ref readonly CombatantRenderItem c = ref snap.Combatants[i];
            mi.Visible = true;
            mi.Position = new GVector3(c.Position.X, c.Position.Y, c.Position.Z);
            GVector3 face = new(c.FacingForward.X, 0.0f, c.FacingForward.Z);
            if (face.LengthSquared() > 1e-4f)
            {
                mi.Transform = new Transform3D(Basis.LookingAt(face.Normalized(), GVector3.Up), mi.Position);
            }

            GColor tint = c.IsGuardBroken != 0
                ? new GColor(1.0f, 0.35f, 0.25f)
                : c.IsStaggered != 0
                    ? new GColor(0.95f, 0.78f, 0.24f)
                    : c.IsWindingUpStrike != 0
                        ? new GColor(1.0f, 0.52f, 0.14f)
                        : c.IsGuarding != 0
                            ? new GColor(0.32f, 0.72f, 0.96f)
                            : new GColor(0.68f, 0.64f, 0.58f);

            mat.SetShaderParameter("u_tint_color", new GVector3(tint.R, tint.G, tint.B));
            mat.SetShaderParameter("u_glow_strength", c.IsBurning != 0 ? 1.2f : (c.IsWindingUpStrike != 0 ? 0.75f : 0.0f));

            if (lbl != null)
            {
                lbl.Visible = true;
                lbl.Position = mi.Position + new GVector3(0.0f, c.HeightM + 0.35f, 0.0f);
                string stance = c.IsGuardBroken != 0 ? "GUARD BROKEN" :
                    c.IsStaggered != 0 ? "STAGGERED" :
                    c.IsWindingUpStrike != 0 ? "WINDUP!" :
                    c.IsGuarding != 0 ? "GUARDING" : "READY";
                lbl.Text = $"Duelist #{c.EntityId} | HP {c.Hp:F0}/{c.MaxHp:F0} | {stance}";
            }
        }

        // 4. Render crisp transient swing arc ribbon when a strike occurs
        if (_meleeSwingArcInstance != null && _meleeSwingArcMaterial != null)
        {
            ref readonly SwingArcEvent arc = ref snap.Telemetry.LastSwingArc;
            ulong ageTicks = snap.Telemetry.MicroTick >= arc.EmittedMicroTick
                ? snap.Telemetry.MicroTick - arc.EmittedMicroTick
                : 999UL;

            if (arc.EmittedMicroTick > 0 && ageTicks <= 16UL && arc.Forward.LengthSquared() > 1e-4f)
            {
                _meleeSwingArcInstance.Visible = true;
                GVector3 origin = new(arc.Origin.X, arc.Origin.Y, arc.Origin.Z);
                GVector3 fwd = new(arc.Forward.X, arc.Forward.Y, arc.Forward.Z);
                Basis b = Basis.LookingAt(fwd.Normalized(), GVector3.Up);
                float roll = arc.Direction switch
                {
                    MeleeSwingDirection.OverheadCleave => MathF.PI * 0.5f,
                    MeleeSwingDirection.DiagonalChop => MathF.PI * 0.25f,
                    _ => 0.0f
                };
                _meleeSwingArcInstance.Transform = new Transform3D(b.Rotated(GVector3.Forward, roll), origin + (fwd.Normalized() * 0.85f));
                float fade = 1.0f - (ageTicks / 16.0f);
                _meleeSwingArcMaterial.SetShaderParameter("u_glow_strength", (arc.WasChargedHeavy != 0 ? 1.8f : 1.0f) * fade);
                _lastRenderedSwingTick = arc.EmittedMicroTick;
            }
            else if (_lastRenderedSwingTick != 0)
            {
                _meleeSwingArcInstance.Visible = false;
            }
        }
    }

    public bool TryHandleDirectionalMeleeCommand(string cmd)
    {
        if (string.IsNullOrWhiteSpace(cmd)) return false;
        string[] parts = cmd.Trim().Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length == 0) return false;
        return TryHandleDirectionalMeleeCommand(parts[0].ToLowerInvariant(), parts);
    }

    public bool TryHandleDirectionalMeleeCommand(string verb, string[] parts)
    {
        switch (verb)
        {
            case "/kick":
            {
                GetHeroAimOriginAndForward(out SVector3 origin, out SVector3 fwd);
                _pendingDirectionalMeleeRequests.Enqueue(new DirectionalMeleeRequest(
                    DirectionalMeleeCmdKind.Kick, MeleeSwingDirection.None, ThrowableKind.SteelKnife, origin, fwd, SVector2.Zero, 0.0f));
                _commandChat?.AddLogMessage("[color=#ffca28]🥾 Kick:[/color] Executed physical kick impulse (guard-break & crate/door bash).");
                return true;
            }

            case "/throw":
            {
                GetHeroAimOriginAndForward(out SVector3 origin, out SVector3 fwd);
                if (parts.Length >= 2 && parts[1].Equals("cycle", StringComparison.OrdinalIgnoreCase))
                {
                    _pendingDirectionalMeleeRequests.Enqueue(new DirectionalMeleeRequest(
                        DirectionalMeleeCmdKind.CycleThrowable, MeleeSwingDirection.None, ThrowableKind.SteelKnife, origin, fwd, SVector2.Zero, 1.0f));
                    _commandChat?.AddLogMessage("[color=#80cbc4]🗡️ Off-Hand Throwable:[/color] Cycled throwable selection.");
                    return true;
                }

                ThrowableKind kind = parts.Length >= 2 && TryParseThrowableKind(parts[1], out ThrowableKind parsed)
                    ? parsed
                    : _directionalMeleeEngine.SelectedThrowable;

                float charge = parts.Length >= 3 && float.TryParse(parts[2], NumberStyles.Float, CultureInfo.InvariantCulture, out float c)
                    ? Math.Clamp(c, 0.0f, 1.0f)
                    : 0.75f;

                _pendingDirectionalMeleeRequests.Enqueue(new DirectionalMeleeRequest(
                    DirectionalMeleeCmdKind.ThrowOffHand, MeleeSwingDirection.None, kind, origin, fwd, SVector2.Zero, charge));
                _commandChat?.AddLogMessage($"[color=#80cbc4]🧪 Off-Hand Throw ({kind}):[/color] Launched ballistic projectile (charge {charge:P0}).");
                return true;
            }

            case "/melee":
            {
                GetHeroAimOriginAndForward(out SVector3 origin, out SVector3 fwd);
                string sub = parts.Length >= 2 ? parts[1].ToLowerInvariant() : "status";
                switch (sub)
                {
                    case "swing":
                    {
                        MeleeSwingDirection dir = parts.Length >= 3 ? parts[2].ToLowerInvariant() switch
                        {
                            "cleave" or "overhead" => MeleeSwingDirection.OverheadCleave,
                            "thrust" or "stab" => MeleeSwingDirection.ThrustStab,
                            "chop" or "diagonal" => MeleeSwingDirection.DiagonalChop,
                            _ => MeleeSwingDirection.HorizontalSlash
                        } : MeleeSwingDirection.HorizontalSlash;
                        float charge = parts.Length >= 4 && float.TryParse(parts[3], NumberStyles.Float, CultureInfo.InvariantCulture, out float ch)
                            ? Math.Clamp(ch, 0.0f, 1.0f)
                            : 0.5f;
                        _pendingDirectionalMeleeRequests.Enqueue(new DirectionalMeleeRequest(
                            DirectionalMeleeCmdKind.Swing, dir, ThrowableKind.SteelKnife, origin, fwd, SVector2.Zero, charge));
                        _commandChat?.AddLogMessage($"[color=#ef9a9a]⚔️ Melee Swing ({dir}):[/color] Dispatched directional strike (charge {charge:P0}).");
                        return true;
                    }

                    case "parry":
                        _pendingDirectionalMeleeRequests.Enqueue(new DirectionalMeleeRequest(
                            DirectionalMeleeCmdKind.ParryBegin, MeleeSwingDirection.None, ThrowableKind.SteelKnife, origin, fwd, SVector2.Zero, 0.0f));
                        _commandChat?.AddLogMessage("[color=#80deea]🛡️ Melee Parry:[/color] Raised blade for timed momentum parry.");
                        return true;

                    case "evade":
                    {
                        SVector2 mv = parts.Length >= 3 ? parts[2].ToLowerInvariant() switch
                        {
                            "fwd" or "forward" => new SVector2(0.0f, 1.0f),
                            "left" => new SVector2(-1.0f, 0.0f),
                            "right" => new SVector2(1.0f, 0.0f),
                            _ => new SVector2(0.0f, -1.0f)
                        } : new SVector2(0.0f, -1.0f);
                        _pendingDirectionalMeleeRequests.Enqueue(new DirectionalMeleeRequest(
                            DirectionalMeleeCmdKind.Evade, MeleeSwingDirection.None, ThrowableKind.SteelKnife, origin, fwd, mv, 0.0f));
                        _commandChat?.AddLogMessage("[color=#a5d6a7]💨 Directional Evade:[/color] Triggered agility/slope/wetness-scaled dodge impulse.");
                        return true;
                    }

                    case "spawn":
                        _pendingDirectionalMeleeRequests.Enqueue(new DirectionalMeleeRequest(
                            DirectionalMeleeCmdKind.SpawnTargets, MeleeSwingDirection.None, ThrowableKind.SteelKnife, origin, fwd, SVector2.Zero, 0.0f));
                        _commandChat?.AddLogMessage("[color=#ce93d8]🎯 Melee Sandbox:[/color] Respawned sparring duelist targets ahead of Hero.");
                        return true;

                    case "reset":
                        _pendingDirectionalMeleeRequests.Enqueue(new DirectionalMeleeRequest(
                            DirectionalMeleeCmdKind.Reset, MeleeSwingDirection.None, ThrowableKind.SteelKnife, origin, fwd, SVector2.Zero, 0.0f));
                        _commandChat?.AddLogMessage("[color=#ce93d8]🔄 Melee Sandbox:[/color] Reset directional melee & throwables.");
                        return true;

                    default:
                    {
                        ref readonly DirectionalMeleeTelemetry t = ref LatestDirectionalMeleeSnapshot.Telemetry;
                        _commandChat?.AddLogMessage(
                            $"[color=#ffe082]⚔️ Directional Melee:[/color] Stamina={t.HeroStamina:F0}/{t.HeroMaxStamina:F0} | Swing={t.ActiveSwingDirection} | OffHand={t.SelectedThrowable} | Swings={t.TotalSwingsExecuted} | GuardBreaks={t.TotalGuardBreaks} | Kicks={t.TotalKicksLanded} | Parries={t.TotalParriesSucceeded} | Throws={t.TotalThrowablesDetonated}");
                        return true;
                    }
                }
            }

            default:
                return false;
        }
    }

    // =========================================================================
    // Input & Physical Collision Hooks (MainWorld.Input / MainWorld.HeroPhysics)
    // =========================================================================

    public bool TryHandleDirectionalMeleeInput(InputEvent @event)
    {
        if (_cameraController?.Mode != CameraMode.HeroFirstPerson || _isPaused) return false;

        if (@event is InputEventMouseMotion mm && _meleeLmbHeld)
        {
            _meleeMouseDeltaAccum += mm.Relative;
            lock (_directionalMeleeLock)
            {
                _directionalMeleeEngine.UpdateSwingCharge(
                    new SVector2(mm.Relative.X, mm.Relative.Y),
                    GetHeroMoveVector2());
            }
            return false;
        }

        if (@event is InputEventMouseButton mb)
        {
            if (mb.ButtonIndex == MouseButton.Left)
            {
                if (mb.Pressed)
                {
                    _meleeLmbHeld = true;
                    _meleeMouseDeltaAccum = GVector2.Zero;
                    _meleeLmbPressTick = _currentSimMicroTick;
                    lock (_directionalMeleeLock)
                    {
                        _directionalMeleeEngine.BeginSwingCharge(SVector2.Zero, GetHeroMoveVector2());
                    }
                }
                else if (_meleeLmbHeld)
                {
                    _meleeLmbHeld = false;
                    GetHeroAimOriginAndForward(out SVector3 origin, out SVector3 fwd);
                    float charge01 = Math.Clamp((_currentSimMicroTick - _meleeLmbPressTick) / 75.0f, 0.0f, 1.0f);
                    MeleeSwingDirection dir = DirectionalMeleeAndThrowablesEngine.ClassifySwingDirection(
                        new SVector2(_meleeMouseDeltaAccum.X, _meleeMouseDeltaAccum.Y),
                        GetHeroMoveVector2(),
                        out _);
                    _pendingDirectionalMeleeRequests.Enqueue(new DirectionalMeleeRequest(
                        DirectionalMeleeCmdKind.Swing, dir, ThrowableKind.SteelKnife, origin, fwd, GetHeroMoveVector2(), charge01));
                    _cameraController.TriggerHeroActionSwing();
                }
                return false;
            }

            if (mb.ButtonIndex == MouseButton.Right)
            {
                GetHeroAimOriginAndForward(out SVector3 origin, out SVector3 fwd);
                _pendingDirectionalMeleeRequests.Enqueue(new DirectionalMeleeRequest(
                    mb.Pressed ? DirectionalMeleeCmdKind.ParryBegin : DirectionalMeleeCmdKind.ParryEnd,
                    MeleeSwingDirection.None, ThrowableKind.SteelKnife, origin, fwd, SVector2.Zero, 0.0f));
                return false;
            }
        }

        if (@event is InputEventKey key && key.Pressed && !key.Echo)
        {
            if (key.Keycode == Key.F)
            {
                GetHeroAimOriginAndForward(out SVector3 origin, out SVector3 fwd);
                _pendingDirectionalMeleeRequests.Enqueue(new DirectionalMeleeRequest(
                    DirectionalMeleeCmdKind.Kick, MeleeSwingDirection.None, ThrowableKind.SteelKnife, origin, fwd, SVector2.Zero, 0.0f));
                return true;
            }

            if (key.Keycode == Key.X && HeroBodyCanAct(ReadFateView()))
            {
                GetHeroAimOriginAndForward(out SVector3 origin, out SVector3 fwd);
                _pendingDirectionalMeleeRequests.Enqueue(new DirectionalMeleeRequest(
                    DirectionalMeleeCmdKind.ThrowOffHand, MeleeSwingDirection.None, _directionalMeleeEngine.SelectedThrowable, origin, fwd, SVector2.Zero, 0.85f));
                return true;
            }
        }

        return false;
    }

    public bool TryGetDirectionalMeleeCollisionTargets(
        Span<SVector3> outPositions,
        Span<float> outRadii,
        Span<float> outHeights,
        out int count)
    {
        count = 0;
        if (!_directionalMeleeInitialized) return false;

        DirectionalMeleeSnapshot snap = _directionalMeleeEngine.SnapshotBuffer.Current;
        int cap = Math.Min(snap.CombatantCount, Math.Min(outPositions.Length, Math.Min(outRadii.Length, outHeights.Length)));
        for (int i = 0; i < cap; i++)
        {
            ref readonly CombatantRenderItem c = ref snap.Combatants[i];
            if (c.Active == 0) continue;
            outPositions[count] = c.Position;
            outRadii[count] = c.RadiusM;
            outHeights[count] = c.HeightM;
            count++;
        }
        return count > 0;
    }

    public void ResolveDirectionalMeleeHeroCollision()
    {
        Span<SVector3> positions = stackalloc SVector3[DirectionalMeleeAndThrowablesEngine.MaxCombatants];
        Span<float> radii = stackalloc float[DirectionalMeleeAndThrowablesEngine.MaxCombatants];
        Span<float> heights = stackalloc float[DirectionalMeleeAndThrowablesEngine.MaxCombatants];
        if (!TryGetDirectionalMeleeCollisionTargets(positions, radii, heights, out int count)) return;

        for (int i = 0; i < count; i++)
        {
            ResolveHeroHorizontalEntitySeparation(positions[i], radii[i], heights[i]);
        }
    }

    // =========================================================================
    // Simulation Request Drain & Helpers
    // =========================================================================

    private void DrainDirectionalMeleeRequestsLocked(ulong microTick, SVector3 heroPos, SVector3 heroFwd)
    {
        while (_pendingDirectionalMeleeRequests.TryDequeue(out var req))
        {
            switch (req.Kind)
            {
                case DirectionalMeleeCmdKind.Swing:
                    _directionalMeleeEngine.BeginSwingCharge(
                        req.SwingDir switch
                        {
                            MeleeSwingDirection.OverheadCleave => new SVector2(0.0f, 30.0f),
                            MeleeSwingDirection.ThrustStab => new SVector2(0.0f, -10.0f),
                            MeleeSwingDirection.DiagonalChop => new SVector2(20.0f, 20.0f),
                            _ => new SVector2(30.0f, 0.0f)
                        },
                        req.MoveVec);
                    for (int t = 0; t < (int)MathF.Round(req.ScalarA * 75.0f); t++)
                    {
                        _directionalMeleeEngine.Step(microTick, null, heroPos, heroFwd, SVector3.Zero);
                    }
                    _directionalMeleeEngine.ReleaseSwing(req.Origin, req.Direction, microTick, _voxelWorld, out _, out _);
                    break;

                case DirectionalMeleeCmdKind.Kick:
                    _directionalMeleeEngine.TriggerPhysicalKick(req.Origin, req.Direction, microTick, _voxelWorld, out _, out _);
                    break;

                case DirectionalMeleeCmdKind.ParryBegin:
                    _directionalMeleeEngine.BeginBlock(microTick);
                    break;

                case DirectionalMeleeCmdKind.ParryEnd:
                    _directionalMeleeEngine.EndBlock();
                    break;

                case DirectionalMeleeCmdKind.Evade:
                {
                    float agility = 1.15f;
                    float slopeCos = 0.96f;
                    float wetness = 0.0f;
                    bool grounded;
                    lock (_heroInputLock)
                    {
                        grounded = _heroKinematicBody.IsGrounded;
                        if (_voxelWorld != null)
                        {
                            int gx = (int)MathF.Floor(heroPos.X);
                            int gy = (int)MathF.Floor(heroPos.Y - 0.1f);
                            int gz = (int)MathF.Floor(heroPos.Z);
                            wetness = _voxelWorld.GetVoxel(gx, gy, gz).Sliders.MoistureSlider;
                        }
                        if (_directionalMeleeEngine.TryTriggerDirectionalEvade(req.MoveVec, req.Direction, agility, slopeCos, wetness, grounded, microTick, out SVector3 evadeVel))
                        {
                            _heroKinematicBody.Velocity += evadeVel;
                        }
                    }
                    break;
                }

                case DirectionalMeleeCmdKind.ThrowOffHand:
                    _directionalMeleeEngine.TryThrowOffHand(req.Throwable, req.Origin, req.Direction, req.ScalarA, microTick);
                    break;

                case DirectionalMeleeCmdKind.SelectThrowable:
                    _directionalMeleeEngine.SelectedThrowable = req.Throwable;
                    break;

                case DirectionalMeleeCmdKind.CycleThrowable:
                    _directionalMeleeEngine.CycleSelectedThrowable((int)MathF.Round(req.ScalarA));
                    break;

                case DirectionalMeleeCmdKind.SpawnTargets:
                    SeedSandboxSparringTargetsLocked(heroPos);
                    break;

                case DirectionalMeleeCmdKind.Reset:
                    _directionalMeleeEngine.Reset(heroPos, HeroTotalMassKg(), DirectionalMeleeAndThrowablesEngine.DefaultHeroStamina);
                    SeedSandboxSparringTargetsLocked(heroPos);
                    break;
            }
        }
    }

    private void SeedSandboxSparringTargetsLocked(SVector3 heroPos)
    {
        float groundY = _stratigraphy != null
            ? _stratigraphy.GetSurfaceElevation((int)MathF.Floor(heroPos.X + 4.0f), (int)MathF.Floor(heroPos.Z - 4.0f)) + 1.0f
            : heroPos.Y;

        _directionalMeleeEngine.SpawnSparringTarget(
            101UL,
            new SVector3(heroPos.X + 3.5f, groundY, heroPos.Z - 3.5f),
            maxHp: 150.0f,
            massKg: 85.0f,
            startsGuarding: true,
            strikePeriodSeconds: 2.6f);

        _directionalMeleeEngine.SpawnSparringTarget(
            102UL,
            new SVector3(heroPos.X - 3.0f, groundY, heroPos.Z - 4.5f),
            maxHp: 120.0f,
            massKg: 76.0f,
            startsGuarding: false,
            strikePeriodSeconds: 3.1f);
    }

    private void GetHeroAimOriginAndForward(out SVector3 origin, out SVector3 forward)
    {
        if (_cameraController?.Camera != null && IsInstanceValid(_cameraController.Camera))
        {
            GVector3 p = _cameraController.Camera.GlobalPosition;
            GVector3 f = -_cameraController.Camera.GlobalTransform.Basis.Z;
            origin = new SVector3(p.X, p.Y, p.Z);
            forward = new SVector3(f.X, f.Y, f.Z);
            return;
        }

        lock (_heroInputLock)
        {
            origin = _heroKinematicBody.Position + new SVector3(0.0f, 1.38f, 0.0f);
        }
        forward = -SVector3.UnitZ;
    }

    private static SVector2 GetHeroMoveVector2()
    {
        float x = (Input.IsKeyPressed(Key.D) ? 1.0f : 0.0f) - (Input.IsKeyPressed(Key.A) ? 1.0f : 0.0f);
        float y = (Input.IsKeyPressed(Key.W) ? 1.0f : 0.0f) - (Input.IsKeyPressed(Key.S) ? 1.0f : 0.0f);
        return new SVector2(x, y);
    }

    private static bool TryParseThrowableKind(string token, out ThrowableKind kind)
    {
        switch (token.ToLowerInvariant())
        {
            case "steel":
            case "knife":
            case "steelknife":
                kind = ThrowableKind.SteelKnife;
                return true;
            case "fireknife":
            case "fire_knife":
                kind = ThrowableKind.FireRunedKnife;
                return true;
            case "frostknife":
            case "frost_knife":
                kind = ThrowableKind.FrostRunedKnife;
                return true;
            case "fire":
            case "fireflask":
                kind = ThrowableKind.FireFlask;
                return true;
            case "acid":
            case "acidflask":
            case "vitriol":
                kind = ThrowableKind.AcidFlask;
                return true;
            case "frost":
            case "frostflask":
                kind = ThrowableKind.FrostFlask;
                return true;
            case "smoke":
            case "smokeflask":
                kind = ThrowableKind.SmokeFlask;
                return true;
            case "silence":
            case "silenceflask":
                kind = ThrowableKind.SilenceFlask;
                return true;
            case "scroll":
            case "runicscroll":
                kind = ThrowableKind.RunicScroll;
                return true;
            default:
                kind = ThrowableKind.SteelKnife;
                return false;
        }
    }

    // =========================================================================
    // Procedural CW-Wound Meshes & Multi-Octave Bump Shaders (Law IV & Law X)
    // =========================================================================

    private void EnsureDirectionalMeleeVisuals()
    {
        if (_directionalMeleeRoot != null && IsInstanceValid(_directionalMeleeRoot)) return;

        _directionalMeleeRoot = new Node3D { Name = "DirectionalMeleeAndThrowablesRoot" };
        AddChild(_directionalMeleeRoot);

        _meleeKnifeMesh = BuildThrowingKnifeArrayMesh();
        _meleeFlaskMesh = BuildAlchemicalFlaskArrayMesh();
        _meleeScrollMesh = BuildRunicScrollArrayMesh();
        _meleeTargetMesh = BuildSparringDuelistArrayMesh();
        _meleeHazardRingMesh = BuildHazardRingArrayMesh(radius: 1.0f, thickness: 0.08f, segments: 24);
        _meleeSwingArcMesh = BuildSwingArcRibbonArrayMesh(radius: 1.25f, arcRad: 1.45f, width: 0.14f, segments: 14);

        for (int i = 0; i < DirectionalMeleeAndThrowablesEngine.MaxActiveThrowables; i++)
        {
            var mat = CreateProceduralMeleeBumpMaterial(metallic: 0.72f, roughness: 0.28f);
            _meleeThrowableMaterials[i] = mat;
            var mi = new MeshInstance3D
            {
                Name = $"MeleeThrowable_{i}",
                Mesh = _meleeKnifeMesh,
                MaterialOverride = mat,
                CastShadow = GeometryInstance3D.ShadowCastingSetting.On,
                Visible = false
            };
            _directionalMeleeRoot.AddChild(mi);
            _meleeThrowableMeshes[i] = mi;
        }

        for (int i = 0; i < DirectionalMeleeAndThrowablesEngine.MaxActiveHazardZones; i++)
        {
            var mat = CreateProceduralMeleeBumpMaterial(metallic: 0.05f, roughness: 0.65f);
            _meleeHazardMaterials[i] = mat;
            var mi = new MeshInstance3D
            {
                Name = $"MeleeHazardZone_{i}",
                Mesh = _meleeHazardRingMesh,
                MaterialOverride = mat,
                CastShadow = GeometryInstance3D.ShadowCastingSetting.On,
                Visible = false
            };
            _directionalMeleeRoot.AddChild(mi);
            _meleeHazardMeshes[i] = mi;
        }

        for (int i = 0; i < DirectionalMeleeAndThrowablesEngine.MaxCombatants; i++)
        {
            var mat = CreateProceduralMeleeBumpMaterial(metallic: 0.45f, roughness: 0.42f);
            _meleeTargetMaterials[i] = mat;
            var mi = new MeshInstance3D
            {
                Name = $"MeleeDuelistTarget_{i}",
                Mesh = _meleeTargetMesh,
                MaterialOverride = mat,
                CastShadow = GeometryInstance3D.ShadowCastingSetting.On,
                Visible = false
            };
            _directionalMeleeRoot.AddChild(mi);
            _meleeTargetMeshes[i] = mi;

            var lbl = new Label3D
            {
                Billboard = BaseMaterial3D.BillboardModeEnum.Enabled,
                FontSize = 18,
                OutlineSize = 3,
                Modulate = new GColor(0.98f, 0.88f, 0.64f),
                Visible = false
            };
            _directionalMeleeRoot.AddChild(lbl);
            _meleeTargetLabels[i] = lbl;
        }

        _meleeSwingArcMaterial = CreateProceduralMeleeBumpMaterial(metallic: 0.85f, roughness: 0.16f);
        _meleeSwingArcMaterial.SetShaderParameter("u_tint_color", new GVector3(0.95f, 0.84f, 0.48f));
        _meleeSwingArcInstance = new MeshInstance3D
        {
            Name = "MeleeSwingArcRibbon",
            Mesh = _meleeSwingArcMesh,
            MaterialOverride = _meleeSwingArcMaterial,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            Visible = false
        };
        _directionalMeleeRoot.AddChild(_meleeSwingArcInstance);
    }

    private static void ConfigureThrowableShaderUniforms(ShaderMaterial mat, ThrowableKind kind, ulong microTick)
    {
        (GVector3 tint, float glow, float metallic, float roughness) = kind switch
        {
            ThrowableKind.FireRunedKnife => (new GVector3(0.88f, 0.44f, 0.18f), 1.45f, 0.85f, 0.22f),
            ThrowableKind.FrostRunedKnife => (new GVector3(0.36f, 0.82f, 0.98f), 1.40f, 0.85f, 0.18f),
            ThrowableKind.FireFlask => (new GVector3(1.00f, 0.42f, 0.12f), 1.60f, 0.10f, 0.18f),
            ThrowableKind.AcidFlask => (new GVector3(0.45f, 0.96f, 0.22f), 1.25f, 0.10f, 0.16f),
            ThrowableKind.FrostFlask => (new GVector3(0.42f, 0.88f, 1.00f), 1.30f, 0.10f, 0.16f),
            ThrowableKind.SmokeFlask => (new GVector3(0.56f, 0.58f, 0.62f), 0.20f, 0.08f, 0.42f),
            ThrowableKind.SilenceFlask => (new GVector3(0.62f, 0.36f, 0.92f), 1.15f, 0.10f, 0.22f),
            ThrowableKind.RunicScroll => (new GVector3(0.96f, 0.84f, 0.46f), 1.75f, 0.12f, 0.54f),
            _ => (new GVector3(0.76f, 0.78f, 0.82f), 0.0f, 0.90f, 0.24f)
        };

        mat.SetShaderParameter("u_tint_color", tint);
        mat.SetShaderParameter("u_glow_strength", glow);
        mat.SetShaderParameter("u_metallic", metallic);
        mat.SetShaderParameter("u_roughness", roughness);
        mat.SetShaderParameter("u_sim_time", microTick / 60.0f);
    }

    private static void ConfigureHazardShaderUniforms(ShaderMaterial mat, MeleeHazardZoneKind kind, float intensity01, ulong microTick)
    {
        (GVector3 tint, float glow) = kind switch
        {
            MeleeHazardZoneKind.FireBlaze => (new GVector3(1.00f, 0.38f, 0.08f), 1.85f * intensity01),
            MeleeHazardZoneKind.VitriolAcid => (new GVector3(0.44f, 0.92f, 0.18f), 1.25f * intensity01),
            MeleeHazardZoneKind.RimeFrost => (new GVector3(0.48f, 0.88f, 1.00f), 1.20f * intensity01),
            MeleeHazardZoneKind.AlchemicalSmoke => (new GVector3(0.42f, 0.44f, 0.48f), 0.15f * intensity01),
            MeleeHazardZoneKind.SilencingMist => (new GVector3(0.58f, 0.32f, 0.88f), 1.10f * intensity01),
            _ => (new GVector3(0.7f, 0.7f, 0.7f), 0.0f)
        };

        mat.SetShaderParameter("u_tint_color", tint);
        mat.SetShaderParameter("u_glow_strength", glow);
        mat.SetShaderParameter("u_sim_time", microTick / 60.0f);
    }

    private static ShaderMaterial CreateProceduralMeleeBumpMaterial(float metallic, float roughness)
    {
        var mat = new ShaderMaterial
        {
            Shader = new Shader
            {
                Code = """
                    shader_type spatial;
                    render_mode depth_draw_opaque, cull_back, diffuse_burley;
                    uniform vec3 u_tint_color = vec3(0.78, 0.78, 0.82);
                    uniform float u_glow_strength = 0.0;
                    uniform float u_metallic = 0.65;
                    uniform float u_roughness = 0.32;
                    uniform float u_sim_time = 0.0;

                    varying vec3 v_local_pos;
                    varying vec3 v_tang_view;
                    varying vec3 v_bitang_view;

                    float forge_grain_h(vec3 p) {
                        float oct1 = sin(p.x * 24.0 + p.z * 19.0) * cos(p.y * 28.0);
                        float oct2 = 0.5 * cos(p.x * 57.0 - p.y * 49.0 + u_sim_time * 0.4);
                        float oct3 = 0.25 * sin(p.z * 93.0 + p.y * 81.0);
                        return oct1 * 0.55 + oct2 * 0.30 + oct3 * 0.15;
                    }

                    void vertex() {
                        v_local_pos = VERTEX;
                        vec3 n = normalize(NORMAL);
                        vec3 up_r = abs(n.y) < 0.92 ? vec3(0.0, 1.0, 0.0) : vec3(1.0, 0.0, 0.0);
                        vec3 tang = normalize(cross(up_r, n));
                        v_tang_view = normalize((MODELVIEW_MATRIX * vec4(tang, 0.0)).xyz);
                        v_bitang_view = normalize((MODELVIEW_MATRIX * vec4(cross(n, tang), 0.0)).xyz);
                    }

                    void fragment() {
                        float h0 = forge_grain_h(v_local_pos);
                        float hx = forge_grain_h(v_local_pos + vec3(0.005, 0.0, 0.0));
                        float hy = forge_grain_h(v_local_pos + vec3(0.0, 0.005, 0.0));
                        NORMAL = normalize(NORMAL - normalize(v_tang_view) * ((hx - h0) * 3.2)
                                                  - normalize(v_bitang_view) * ((hy - h0) * 3.2));

                        vec3 patina = u_tint_color * (0.86 + 0.24 * h0);
                        ALBEDO = patina;
                        METALLIC = u_metallic;
                        ROUGHNESS = clamp(u_roughness - h0 * 0.06, 0.08, 0.95);
                        SPECULAR = 0.72;
                        EMISSION = u_tint_color * u_glow_strength;
                    }
                    """
            }
        };
        mat.SetShaderParameter("u_metallic", metallic);
        mat.SetShaderParameter("u_roughness", roughness);
        return mat;
    }

    private static ArrayMesh BuildThrowingKnifeArrayMesh()
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);
        // Tapered double-edged blade along -Z, crossguard, and tang grip
        AddDirectionalCwPrism(st, new GVector3(0.0f, 0.0f, 0.14f), 0.020f, 0.016f, 0.14f);
        AddDirectionalCwBox(st, new GVector3(-0.055f, -0.014f, -0.01f), new GVector3(0.055f, 0.014f, 0.02f));
        AddDirectionalCwBox(st, new GVector3(-0.024f, -0.006f, -0.24f), new GVector3(0.024f, 0.006f, -0.01f));
        AddDirectionalCwBox(st, new GVector3(-0.012f, -0.004f, -0.34f), new GVector3(0.012f, 0.004f, -0.24f));
        return st.Commit();
    }

    private static ArrayMesh BuildAlchemicalFlaskArrayMesh()
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);
        // Faceted octagonal alchemical bulb + tapered neck + flanged collar + cork stopper
        AddDirectionalCwPrism(st, new GVector3(0.0f, -0.10f, 0.0f), 0.085f, 0.105f, 0.09f);
        AddDirectionalCwPrism(st, new GVector3(0.0f, -0.01f, 0.0f), 0.105f, 0.042f, 0.08f);
        AddDirectionalCwPrism(st, new GVector3(0.0f, 0.07f, 0.0f), 0.042f, 0.046f, 0.06f);
        AddDirectionalCwPrism(st, new GVector3(0.0f, 0.13f, 0.0f), 0.052f, 0.044f, 0.03f);
        return st.Commit();
    }

    private static ArrayMesh BuildRunicScrollArrayMesh()
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);
        // Rolled parchment cylinder + twin turned finials + wax seal clasp
        AddDirectionalCwBox(st, new GVector3(-0.14f, -0.036f, -0.036f), new GVector3(0.14f, 0.036f, 0.036f));
        AddDirectionalCwBox(st, new GVector3(-0.175f, -0.046f, -0.046f), new GVector3(-0.14f, 0.046f, 0.046f));
        AddDirectionalCwBox(st, new GVector3(0.14f, -0.046f, -0.046f), new GVector3(0.175f, 0.046f, 0.046f));
        AddDirectionalCwBox(st, new GVector3(-0.028f, -0.044f, -0.044f), new GVector3(0.028f, 0.044f, 0.044f));
        return st.Commit();
    }

    private static ArrayMesh BuildSparringDuelistArrayMesh()
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);
        // Plinth boots, greaves, armored torso, helm, pauldrons, and heater shield
        AddDirectionalCwBox(st, new GVector3(-0.24f, 0.0f, -0.14f), new GVector3(-0.05f, 0.72f, 0.14f));
        AddDirectionalCwBox(st, new GVector3(0.05f, 0.0f, -0.14f), new GVector3(0.24f, 0.72f, 0.14f));
        AddDirectionalCwPrism(st, new GVector3(0.0f, 0.72f, 0.0f), 0.28f, 0.34f, 0.68f);
        AddDirectionalCwPrism(st, new GVector3(0.0f, 1.42f, 0.0f), 0.19f, 0.17f, 0.34f);
        AddDirectionalCwBox(st, new GVector3(-0.46f, 1.04f, -0.16f), new GVector3(-0.28f, 1.38f, 0.16f));
        AddDirectionalCwBox(st, new GVector3(0.28f, 1.04f, -0.16f), new GVector3(0.46f, 1.38f, 0.16f));
        AddDirectionalCwBox(st, new GVector3(-0.52f, 0.74f, -0.32f), new GVector3(-0.42f, 1.32f, 0.04f));
        return st.Commit();
    }

    private static ArrayMesh BuildHazardRingArrayMesh(float radius, float thickness, int segments)
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);
        float innerR = MathF.Max(0.1f, radius - thickness);
        float outerR = radius;
        const float h = 0.06f;

        for (int i = 0; i < segments; i++)
        {
            float u0 = i / (float)segments;
            float u1 = (i + 1) / (float)segments;
            float a0 = u0 * MathF.Tau;
            float a1 = u1 * MathF.Tau;
            float mid = (a0 + a1) * 0.5f;

            var i0 = new GVector3(MathF.Cos(a0) * innerR, 0.0f, MathF.Sin(a0) * innerR);
            var i1 = new GVector3(MathF.Cos(a1) * innerR, 0.0f, MathF.Sin(a1) * innerR);
            var o0 = new GVector3(MathF.Cos(a0) * outerR, h, MathF.Sin(a0) * outerR);
            var o1 = new GVector3(MathF.Cos(a1) * outerR, h, MathF.Sin(a1) * outerR);
            var outward = new GVector3(MathF.Cos(mid), 0.75f, MathF.Sin(mid)).Normalized();

            AddDirectionalCwQuad(st, i0, new GVector2(u0, 0.0f), o0, new GVector2(u0, 1.0f), o1, new GVector2(u1, 1.0f), i1, new GVector2(u1, 0.0f), outward);
        }

        return st.Commit();
    }

    private static ArrayMesh BuildSwingArcRibbonArrayMesh(float radius, float arcRad, float width, int segments)
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);
        float halfArc = arcRad * 0.5f;
        float rIn = MathF.Max(0.2f, radius - width);

        for (int i = 0; i < segments; i++)
        {
            float u0 = i / (float)segments;
            float u1 = (i + 1) / (float)segments;
            float a0 = -halfArc + (u0 * arcRad);
            float a1 = -halfArc + (u1 * arcRad);

            var pIn0 = new GVector3(MathF.Sin(a0) * rIn, 0.0f, -MathF.Cos(a0) * rIn);
            var pIn1 = new GVector3(MathF.Sin(a1) * rIn, 0.0f, -MathF.Cos(a1) * rIn);
            var pOut0 = new GVector3(MathF.Sin(a0) * radius, 0.0f, -MathF.Cos(a0) * radius);
            var pOut1 = new GVector3(MathF.Sin(a1) * radius, 0.0f, -MathF.Cos(a1) * radius);

            AddDirectionalCwQuad(st, pIn0, new GVector2(u0, 0.0f), pOut0, new GVector2(u0, 1.0f), pOut1, new GVector2(u1, 1.0f), pIn1, new GVector2(u1, 0.0f), GVector3.Up);
        }

        return st.Commit();
    }

    private static void AddDirectionalCwPrism(SurfaceTool st, GVector3 baseCenter, float bottomR, float topR, float height)
    {
        const int sides = 8;
        float y0 = baseCenter.Y;
        float y1 = baseCenter.Y + height;
        var topCenter = new GVector3(baseCenter.X, y1, baseCenter.Z);
        var botCenter = new GVector3(baseCenter.X, y0, baseCenter.Z);

        for (int i = 0; i < sides; i++)
        {
            float u0 = i / (float)sides;
            float u1 = (i + 1) / (float)sides;
            float a0 = u0 * MathF.Tau;
            float a1 = u1 * MathF.Tau;
            float mid = (a0 + a1) * 0.5f;

            var b0 = new GVector3(baseCenter.X + (MathF.Cos(a0) * bottomR), y0, baseCenter.Z + (MathF.Sin(a0) * bottomR));
            var b1 = new GVector3(baseCenter.X + (MathF.Cos(a1) * bottomR), y0, baseCenter.Z + (MathF.Sin(a1) * bottomR));
            var t1 = new GVector3(baseCenter.X + (MathF.Cos(a1) * topR), y1, baseCenter.Z + (MathF.Sin(a1) * topR));
            var t0 = new GVector3(baseCenter.X + (MathF.Cos(a0) * topR), y1, baseCenter.Z + (MathF.Sin(a0) * topR));
            var outward = new GVector3(MathF.Cos(mid), 0.1f, MathF.Sin(mid)).Normalized();

            AddDirectionalCwQuad(st, b0, new GVector2(u0, 0.0f), b1, new GVector2(u1, 0.0f), t1, new GVector2(u1, 1.0f), t0, new GVector2(u0, 1.0f), outward);
            AddDirectionalCwTriangle(st, topCenter, new GVector2(0.5f, 0.5f), t0, new GVector2(u0, 1.0f), t1, new GVector2(u1, 1.0f), GVector3.Up);
            AddDirectionalCwTriangle(st, botCenter, new GVector2(0.5f, 0.5f), b1, new GVector2(u1, 0.0f), b0, new GVector2(u0, 0.0f), GVector3.Down);
        }
    }

    private static void AddDirectionalCwBox(SurfaceTool st, GVector3 min, GVector3 max)
    {
        var p000 = new GVector3(min.X, min.Y, min.Z);
        var p100 = new GVector3(max.X, min.Y, min.Z);
        var p110 = new GVector3(max.X, max.Y, min.Z);
        var p010 = new GVector3(min.X, max.Y, min.Z);
        var p001 = new GVector3(min.X, min.Y, max.Z);
        var p101 = new GVector3(max.X, min.Y, max.Z);
        var p111 = new GVector3(max.X, max.Y, max.Z);
        var p011 = new GVector3(min.X, max.Y, max.Z);

        var uv00 = new GVector2(0.0f, 0.0f);
        var uv10 = new GVector2(1.0f, 0.0f);
        var uv11 = new GVector2(1.0f, 1.0f);
        var uv01 = new GVector2(0.0f, 1.0f);

        AddDirectionalCwQuad(st, p000, uv00, p010, uv01, p110, uv11, p100, uv10, GVector3.Forward);
        AddDirectionalCwQuad(st, p101, uv00, p111, uv01, p011, uv11, p001, uv10, GVector3.Back);
        AddDirectionalCwQuad(st, p001, uv00, p011, uv01, p010, uv11, p000, uv10, GVector3.Left);
        AddDirectionalCwQuad(st, p100, uv00, p110, uv01, p111, uv11, p101, uv10, GVector3.Right);
        AddDirectionalCwQuad(st, p010, uv00, p011, uv01, p111, uv11, p110, uv10, GVector3.Up);
        AddDirectionalCwQuad(st, p001, uv00, p000, uv01, p100, uv11, p101, uv10, GVector3.Down);
    }

    private static void AddDirectionalCwQuad(
        SurfaceTool st,
        GVector3 v0, GVector2 uv0,
        GVector3 v1, GVector2 uv1,
        GVector3 v2, GVector2 uv2,
        GVector3 v3, GVector2 uv3,
        GVector3 outwardNormal)
    {
        AddDirectionalCwTriangle(st, v0, uv0, v1, uv1, v2, uv2, outwardNormal);
        AddDirectionalCwTriangle(st, v0, uv0, v2, uv2, v3, uv3, outwardNormal);
    }

    private static void AddDirectionalCwTriangle(
        SurfaceTool st,
        GVector3 a, GVector2 uva,
        GVector3 b, GVector2 uvb,
        GVector3 c, GVector2 uvc,
        GVector3 outwardNormal)
    {
        bool isCw = (b - a).Cross(c - a).Dot(outwardNormal) < 0.0f;
        st.SetNormal(outwardNormal);
        st.SetUV(uva);
        st.AddVertex(a);

        st.SetNormal(outwardNormal);
        st.SetUV(isCw ? uvb : uvc);
        st.AddVertex(isCw ? b : c);

        st.SetNormal(outwardNormal);
        st.SetUV(isCw ? uvc : uvb);
        st.AddVertex(isCw ? c : b);
    }
}
