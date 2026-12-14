using System;
using Godot;
using Chimera.Core.Macro.Materials;
using Chimera.Core.MathEngine;
using Chimera.Core.Physics;
using Chimera.Core.Physics.Traversal;
using Chimera.Presentation.Godot.Camera;
using Chimera.Presentation.Godot.Voxel;
using SVector3 = System.Numerics.Vector3;

namespace Chimera.Presentation.Godot.World;

/// <summary>
/// Grapple hook and surface-friction climbing of the Hero (CD-1).
/// Bindings in Hero mode: [J] throw/release grapple, [K] reel in, [L] slack/pay out, [U] toggle climb.
/// Command Chat: /grapple throw|reel|slack|hold|release, /climb.
/// The hook, the rope and the climb step on the main thread in _PhysicsProcess, under _heroInputLock, just before
/// the Hero's AabbVoxelCollider.Step (the same thread and lock as the Hero body). The rope renders via
/// <see cref="GrappleRopePresenter"/> using ImmediateMesh triangle ribbons.
/// </summary>
public partial class MainWorld
{
    private GrappleSettings _grappleSettings = GrappleSettings.FromBank(new ContinuousParameterBank());
    private ClimbSettings _climbSettings = ClimbSettings.FromBank(new ContinuousParameterBank());
    private GrappleHookState _heroGrapple;
    private ClimberState _heroClimber = ClimberState.Fresh;
    private ClimbOutcome _lastHeroClimbOutcome;
    private GrappleRopePresenter? _grappleRopePresenter;

    private void SetupGrappleAndClimb()
    {
        _grappleSettings = GrappleSettings.FromBank(_commandLineSliderBank);
        _climbSettings = ClimbSettings.FromBank(_commandLineSliderBank);

        if (_grappleRopePresenter == null)
        {
            _grappleRopePresenter = new GrappleRopePresenter
            {
                Name = "GrappleRopePresenter",
                FramePollCallback = UpdateGrappleRopePresentation
            };
            AddChild(_grappleRopePresenter);
        }
    }

    private void UpdateGrappleRopePresentation(GrappleRopePresenter presenter)
    {
        presenter.UpdateFromState(in _heroGrapple, GrappleHookEngine.BodyRopePoint(in _heroKinematicBody));
    }

    /// <summary>
    /// Physical Hero traversal bindings (Law VIII immutable keys preserved):
    /// [J] or Middle Mouse throw/release grapple, [K] reel in (hold), [L] pay out slack (hold), [U] toggle wall climb.
    /// </summary>
    private bool TryHandleGrappleInput(InputEvent @event)
    {
        if (_cameraController?.Mode != CameraMode.HeroFirstPerson || !HeroBodyCanAct(ReadFateView()))
        {
            return false;
        }

        if (@event is InputEventMouseButton mb && mb.Pressed && mb.ButtonIndex == MouseButton.Middle)
        {
            ToggleHeroGrappleThrowOrRelease();
            return true;
        }

        if (@event is not InputEventKey key)
        {
            return false;
        }

        if (key.Keycode == Key.J)
        {
            if (!key.Pressed || key.Echo) return false;
            ToggleHeroGrappleThrowOrRelease();
            return true;
        }

        if (key.Keycode == Key.K)
        {
            if (key.Pressed && !key.Echo)
            {
                lock (_heroInputLock) _heroGrapple.Command = RopeCommand.ReelIn;
                return true;
            }
            if (!key.Pressed)
            {
                lock (_heroInputLock)
                {
                    if (_heroGrapple.Command == RopeCommand.ReelIn) _heroGrapple.Command = RopeCommand.Hold;
                }
                return true;
            }
            return false;
        }

        if (key.Keycode == Key.L)
        {
            if (key.Pressed && !key.Echo)
            {
                lock (_heroInputLock) _heroGrapple.Command = RopeCommand.PayOut;
                return true;
            }
            if (!key.Pressed)
            {
                lock (_heroInputLock)
                {
                    if (_heroGrapple.Command == RopeCommand.PayOut) _heroGrapple.Command = RopeCommand.Hold;
                }
                return true;
            }
            return false;
        }

        if (key.Keycode == Key.U && key.Pressed && !key.Echo)
        {
            lock (_heroInputLock) ToggleHeroClimb();
            return true;
        }

        return false;
    }

    private void ToggleHeroGrappleThrowOrRelease()
    {
        lock (_heroInputLock)
        {
            if (_heroGrapple.Phase == GrapplePhase.Stowed)
            {
                ThrowHeroGrapple();
            }
            else
            {
                GrappleHookEngine.Release(ref _heroGrapple);
                _commandChat?.AddLogMessage("[color=#80cbc4]🪝 You let go of the rope.[/color]");
            }
        }
    }

    private bool TryHandleGrappleCommand(string verb, string[] parts)
    {
        switch (verb)
        {
            case "/grapple":
            {
                string sub = parts.Length >= 2 ? parts[1].ToLowerInvariant() : "";
                lock (_heroInputLock)
                {
                    switch (sub)
                    {
                        case "throw":
                            ThrowHeroGrapple();
                            break;
                        case "reel":
                            _heroGrapple.Command = RopeCommand.ReelIn;
                            _commandChat?.AddLogMessage("[color=#80cbc4]🪝 Reeling in the rope.[/color]");
                            break;
                        case "slack":
                            _heroGrapple.Command = RopeCommand.PayOut;
                            _commandChat?.AddLogMessage("[color=#80cbc4]🪝 Paying out the rope.[/color]");
                            break;
                        case "hold":
                            _heroGrapple.Command = RopeCommand.Hold;
                            _commandChat?.AddLogMessage("[color=#80cbc4]🪝 Holding the rope length.[/color]");
                            break;
                        case "release":
                            GrappleHookEngine.Release(ref _heroGrapple);
                            _commandChat?.AddLogMessage("[color=#80cbc4]🪝 You let go of the rope.[/color]");
                            break;
                        default: // no argument too: a bare /grapple does not throw the hook
                            _commandChat?.AddLogMessage("[color=#ffeb3b]Use /grapple throw, /grapple reel, /grapple slack, /grapple hold or /grapple release.[/color]");
                            break;
                    }
                }
                return true;
            }
            case "/climb":
                lock (_heroInputLock) ToggleHeroClimb();
                return true;
            default:
                return false;
        }
    }

    private void ThrowHeroGrapple()
    {
        if (_cameraController?.Camera == null) return;
        Vector3 forward = -_cameraController.Camera.GlobalTransform.Basis.Z;
        var hand = GrappleHookEngine.BodyRopePoint(in _heroKinematicBody);
        GrappleHookEngine.Throw(ref _heroGrapple, hand, new SVector3(forward.X, forward.Y, forward.Z), _heroKinematicBody.Velocity, in _grappleSettings);
        _commandChat?.AddLogMessage($"[color=#80cbc4]🪝 Hook thrown at {_grappleSettings.LaunchSpeedMs:F0} m/s, rope {_grappleSettings.MaxRopeLengthM:F0} m.[/color]");
    }

    private void ToggleHeroClimb()
    {
        if (_heroClimber.IsClimbing)
        {
            _heroClimber.IsClimbing = false;
            _commandChat?.AddLogMessage($"[color=#a5d6a7]🧗 You let go of the wall. Stamina {_heroClimber.Stamina01 * 100f:F0}%.[/color]");
            return;
        }
        if (_voxelWorld == null || !SurfaceFrictionClimbEngine.TryFindWall(_voxelWorld, in _heroKinematicBody, out var wall, out var faceCell, out var normal))
        {
            _commandChat?.AddLogMessage("[color=#ffeb3b]🧗 No wall touches you. Walk into a cliff face, then type /climb.[/color]");
            return;
        }
        float wetness = SurfaceFrictionClimbEngine.EvaluateSurfaceWetness(in wall, in faceCell);
        float mu = SurfaceFrictionClimbEngine.EvaluateFrictionCoefficient(wall.Material, wetness);
        float ratio = SurfaceFrictionClimbEngine.EvaluateGripRatio(mu, _climbSettings.GripNormalForceN, HeroTotalMassKg(), normal);
        _heroClimber.IsClimbing = true;
        _lastHeroClimbOutcome = ClimbOutcome.NotClimbing;
        _commandChat?.AddLogMessage($"[color=#a5d6a7]🧗 Climbing {MaterialRegistry.GetMaterialName(wall.Material)}: friction {mu:F2} (wet {wetness * 100f:F0}%), grip {ratio:F2} x your weight of {HeroTotalMassKg():F0} kg, stamina {_heroClimber.Stamina01 * 100f:F0}%. Move forward to climb up, back or dive to climb down, jump to let go.[/color]");
    }

    /// <summary>Body mass of the Hero plus the mass of all items in the backpack, kg.</summary>
    private float HeroTotalMassKg()
    {
        float mass = _combatSettings.HumanoidBodyMassKg;
        if (_heroBackpackView == null) return mass;
        for (int i = 0; i < _heroBackpackView.Capacity; i++)
        {
            if (_heroBackpackView.IsSlotOccupied(i)) mass += _heroBackpackView.GetSlot(i).MassKg;
        }
        return mass;
    }

    /// <summary>
    /// Hook from _PhysicsProcess (main thread, inside _heroInputLock), just before AabbVoxelCollider.Step of the Hero.
    /// Steps the hook flight, the climb and the rope, and returns the input for the collider step.
    /// </summary>
    private KinematicInput PrepareHeroTraversalStep(KinematicInput intent)
    {
        if (_voxelWorld == null) return intent;
        float massKg = HeroTotalMassKg();

        if (_heroGrapple.Phase == GrapplePhase.InFlight)
            ReportGrappleEvent(GrappleHookEngine.StepHook(ref _heroGrapple, _voxelWorld, GrappleHookEngine.BodyRopePoint(in _heroKinematicBody), in _grappleSettings));

        if (_heroClimber.IsClimbing)
        {
            if (intent.Jump)
            {
                _heroClimber.IsClimbing = false;
                _commandChat?.AddLogMessage("[color=#a5d6a7]🧗 You jump off the wall.[/color]");
                return intent;
            }
            float forwardDot = 0f;
            if (_cameraController != null)
            {
                float yaw = _cameraController.HeroYaw;
                forwardDot = (intent.MoveDirection.X * -MathF.Sin(yaw)) + (intent.MoveDirection.Y * -MathF.Cos(yaw));
            }
            float climbInput = intent.Dive ? -1f
                : MathF.Abs(forwardDot) > 0.1f ? Math.Clamp(forwardDot, -1f, 1f)
                : 0f;
            var outcome = SurfaceFrictionClimbEngine.PrepareClimbStep(ref _heroClimber, ref _heroKinematicBody, _voxelWorld, massKg, climbInput, in _climbSettings, ref intent);
            if (outcome != _lastHeroClimbOutcome) ReportClimbOutcome(outcome);
            _lastHeroClimbOutcome = outcome;
            if (outcome is ClimbOutcome.Holding or ClimbOutcome.Slipping) return intent; // the rope does not act while the Hero climbs
        }
        else
        {
            SurfaceFrictionClimbEngine.RecoverAtRest(ref _heroClimber, in _heroKinematicBody, in _climbSettings);
        }

        if (_heroGrapple.IsAnchored)
            ReportGrappleEvent(GrappleHookEngine.PrepareBodyForStep(ref _heroGrapple, ref _heroKinematicBody, _voxelWorld, massKg, in _grappleSettings, ref intent));
        return intent;
    }

    private void ReportClimbOutcome(ClimbOutcome outcome)
    {
        string line = outcome switch
        {
            ClimbOutcome.Holding => $"🧗 Grip holds ({_heroClimber.GripRatio:F2} x weight).",
            ClimbOutcome.Slipping => $"🧗 Slipping! Grip only {_heroClimber.GripRatio:F2} x weight.",
            ClimbOutcome.Fell => _heroClimber.Stamina01 <= 0f ? "🧗 Your arms give out. You fall." : $"🧗 You lose your grip ({_heroClimber.GripRatio:F2} x weight) and fall.",
            ClimbOutcome.NoWall => "🧗 No more wall here.",
            _ => "",
        };
        if (line.Length > 0) _commandChat?.AddLogMessage($"[color=#a5d6a7]{line}[/color]");
    }

    private void ReportGrappleEvent(GrappleEvent evt)
    {
        if (evt == GrappleEvent.None) return;
        var g = _heroGrapple;
        float distance = SVector3.Distance(g.Anchor, GrappleHookEngine.BodyRopePoint(in _heroKinematicBody));
        string line = evt switch
        {
            GrappleEvent.Bit => $"🪝 Hook bit {MaterialRegistry.GetMaterialName(g.AnchorMaterial)} {distance:F1} m away, {g.BiteDepthM * 1000f:F0} mm deep, hold {g.HoldStrengthN / 1000f:F1} kN.",
            GrappleEvent.Bounced => "🪝 The hook bounced off.",
            GrappleEvent.RopeAtFullLength => "🪝 The rope is at full length. The hook falls.",
            GrappleEvent.Missed => "🪝 The hook found no hold.",
            GrappleEvent.RopeTaut => $"🪝 Rope taut, tension {g.LastTensionN / 1000f:F1} kN of hold {g.HoldStrengthN / 1000f:F1} kN.",
            GrappleEvent.AnchorTornOut => $"🪝 The anchor tore out ({g.LastTensionN / 1000f:F1} kN > hold {g.HoldStrengthN / 1000f:F1} kN).",
            GrappleEvent.RopeBroke => $"🪝 The rope broke at {g.LastTensionN / 1000f:F1} kN.",
            GrappleEvent.RopeSnaggedOnTerrain => "🪝 The rope caught on rock and jerked the hook free.",
            GrappleEvent.AnchorLost => "🪝 The rock that held the hook is gone. The hook falls free.",
            _ => "",
        };
        if (line.Length > 0) _commandChat?.AddLogMessage($"[color=#80cbc4]{line}[/color]");
    }

    /// <summary>
    /// /test grapple_climb: the foot of the highest cliff near the shelter. A cliff is the largest surface
    /// elevation step between two neighbour columns (terrain query; no fixed coordinates).
    /// </summary>
    private Vector3? ResolveGrappleCliffSpawn()
    {
        if (_stratigraphy == null) return null;
        const int searchRadius = 96; // search bound around the shelter, m
        const int searchStep = 2;    // sample spacing of the search, m
        int cx = (int)_shelterCenterPos.X, cz = (int)_shelterCenterPos.Z;
        int bestStep = 0, bestX = cx, bestZ = cz, bestDx = 0, bestDz = 0, bestLow = 0;
        for (int x = cx - searchRadius; x <= cx + searchRadius; x += searchStep)
        {
            for (int z = cz - searchRadius; z <= cz + searchRadius; z += searchStep)
            {
                int h = _stratigraphy.GetSurfaceElevation(x, z);
                int hx = _stratigraphy.GetSurfaceElevation(x + 1, z);
                int hz = _stratigraphy.GetSurfaceElevation(x, z + 1);
                if (System.Math.Abs(hx - h) > bestStep) { bestStep = System.Math.Abs(hx - h); bestX = x; bestZ = z; bestDx = 1; bestDz = 0; bestLow = System.Math.Min(h, hx); }
                if (System.Math.Abs(hz - h) > bestStep) { bestStep = System.Math.Abs(hz - h); bestX = x; bestZ = z; bestDx = 0; bestDz = 1; bestLow = System.Math.Min(h, hz); }
            }
        }
        if (bestStep == 0) return null;
        // Stand on the low column of the pair, at the foot of the cliff face.
        bool lowIsFirst = _stratigraphy.GetSurfaceElevation(bestX, bestZ) == bestLow;
        int footX = lowIsFirst ? bestX : bestX + bestDx;
        int footZ = lowIsFirst ? bestZ : bestZ + bestDz;
        _commandChat?.AddLogMessage($"[color=#a5d6a7]🧗 Cliff of {bestStep} m found. Walk into the face and type /climb, or look up and type /grapple throw.[/color]");
        return new Vector3(footX + 0.5f, bestLow + 1.6f, footZ + 0.5f);
    }
}
