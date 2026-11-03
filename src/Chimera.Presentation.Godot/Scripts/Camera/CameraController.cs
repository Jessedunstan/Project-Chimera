using System;
using Godot;
using Chimera.Core.Physics;
using Chimera.Core.Presentation;
using Chimera.Core.Voxels;
using Chimera.Presentation.Godot.Game;
using Chimera.Presentation.Godot.Voxel;
using SVector3 = System.Numerics.Vector3;
using SVector2 = System.Numerics.Vector2;

namespace Chimera.Presentation.Godot.Camera;

public enum CameraMode
{
    CommanderOrbit,
    HeroFirstPerson,
    HeroThirdPerson
}

/// <summary>
/// Tri-mode camera controller supporting:
/// 1. 1st Person Hero Mode (Minecraft Java style: mouse look, WASD avatar walk, Space jump, Shift sprint).
/// 2. 3rd Person Hero Mode (Over-the-shoulder / orbital chase camera with articulated HumanoidVoxelRigNode, procedural walk/mine swings, MouseWheel zoom, and voxel spring-arm anti-clipping).
/// 3. Dwarf Fortress Commander Orbit / RTS Mode (WASD planar pan, Middle-Mouse/Alt-Right orbit, mouse wheel zoom, Z-slice via Q/E).
/// Toggle all 3 modes with [Tab] or [H], or toggle 1st/3rd person directly with [F5].
/// All hero kinematics advance via Simulation-Authoritative streaming to Chimera.Core AabbVoxelCollider at 60Hz.
/// </summary>
public partial class CameraController : Node3D
{
    [Export] public CameraMode Mode { get; set; } = CameraMode.HeroFirstPerson;

    // --- Commander Orbit Parameters ---
    [Export] public float PanSpeed { get; set; } = 25.0f;
    [Export] public float ElevationSpeed { get; set; } = 15.0f;
    [Export] public float ZoomSpeed { get; set; } = 4.0f;
    [Export] public float MinZoom { get; set; } = 5.0f;
    [Export] public float MaxZoom { get; set; } = 160.0f;
    [Export] public float OrbitSensitivity { get; set; } = 0.005f;
    [Export] public bool IsometricFocusLock { get; set; } = false; // Locks pitch to ~58° to prevent underground cave clipping!

    // --- Minecraft Java / Better MC Grounded Kinematics Constants ---
    public const float PlayerWidth = 0.58f;
    public const float PlayerHeight = 1.55f;
    public const float PlayerEyeHeight = 1.38f;
    public const float DefaultGravity = 28.0f;

    [Export] public float HeroMoveSpeed { get; set; } = 4.6f;        // m/s walk speed
    [Export] public float HeroSprintSpeed { get; set; } = 6.2f;      // m/s sprint speed
    [Export] public float HeroJumpVelocity { get; set; } = 8.65f;    // ~1.33 blocks, cleanly clearing 1-block steps
    [Export] public float MouseSensitivity { get; set; } = 0.003f;

    // --- Third-Person Chase Camera Parameters ---
    [Export] public float ThirdPersonDistance { get; set; } = 4.2f;
    [Export] public float MinThirdPersonDistance { get; set; } = 1.8f;
    [Export] public float MaxThirdPersonDistance { get; set; } = 10.0f;

    /// <summary>
    /// Possession Ride-Along flag: when swapping to a pawn/hero, camera rides along with AI until user inputs movement/action.
    /// </summary>
    public bool FollowingAI { get; set; } = true;

    // Child components
    public Camera3D Camera { get; private set; } = null!;
    public CharacterBody3D HeroAvatar { get; private set; } = null!;
    public HumanoidVoxelRigNode HeroRig => _heroRig;
    public IVoxelVolume? VoxelWorld { get; set; }

    public KinematicBodyState KinematicBody => _kinematicBody;
    public bool IsGrounded => _kinematicBody.IsGrounded;
    public Vector3 HeroPosition => HeroAvatar.GlobalPosition;
    public Vector3 HeroVelocity => new(_kinematicBody.Velocity.X, _kinematicBody.Velocity.Y, _kinematicBody.Velocity.Z);

    private HumanoidVoxelRigNode _heroRig = null!;
    private KinematicBodyState _kinematicBody;

    private Vector3 _commanderTarget = new(8.0f, 65.0f, 8.0f);
    private float _orbitYaw = Mathf.DegToRad(45.0f);
    private float _orbitPitch = Mathf.DegToRad(-50.0f);
    private float _orbitDistance = 45.0f;

    private float _heroYaw;
    private float _heroPitch;
    private float _walkSwingPhase;
    private float _actionArmSwingTimer;

    private bool _isMiddleMouseDown;
    private bool _isRightMouseDown;

    public override void _Ready()
    {
        Camera = new Camera3D();
        AddChild(Camera);

        // Build Hero Avatar CharacterBody3D with canonical Minecraft Java bounding box (0.58m x 1.55m)
        HeroAvatar = new CharacterBody3D();
        HeroAvatar.Name = "HeroAvatar";
        HeroAvatar.Position = new Vector3(8.0f, 70.0f, 8.0f);

        // Articulated 3D Voxel Humanoid Rig for Third-Person & Commander views
        _heroRig = new HumanoidVoxelRigNode
        {
            Name = "HeroVoxelRig"
        };
        HeroAvatar.AddChild(_heroRig);

        var colShape = new CollisionShape3D
        {
            Shape = new BoxShape3D { Size = new Vector3(PlayerWidth, PlayerHeight, PlayerWidth) },
            Position = new Vector3(0.0f, PlayerHeight * 0.5f, 0.0f)
        };
        HeroAvatar.AddChild(colShape);

        AddChild(HeroAvatar);

        // Initialize unmanaged kinematic body state matching pure Core
        _kinematicBody = new KinematicBodyState(
            feetPosition: new SVector3(8.0f, 70.0f, 8.0f),
            halfExtents: new SVector3(PlayerWidth * 0.5f, PlayerHeight * 0.5f, PlayerWidth * 0.5f)
        );

        Mode = GameManager.InitialCameraMode;
        ApplyModeCursorAndAvatarVisibility();
        UpdateCameraTransform();
    }

    /// <summary>
    /// Triggers a procedural right-arm strike/place swing visible in Third-Person and Commander views.
    /// </summary>
    public void TriggerHeroActionSwing()
    {
        _actionArmSwingTimer = 0.28f;
    }

    public override void _UnhandledInput(InputEvent @event)
    {
        // Toggle camera modes with Tab, H, or F5 (Minecraft 3rd-person shortcut)
        if (@event is InputEventKey keyEvent && keyEvent.Pressed && !keyEvent.Echo)
        {
            if (keyEvent.Keycode == Key.Tab || keyEvent.Keycode == Key.H)
            {
                CycleMode();
                return;
            }
            if (keyEvent.Keycode == Key.F5)
            {
                ToggleFirstThirdPerson();
                return;
            }
            if (keyEvent.Keycode == Key.L && Mode == CameraMode.CommanderOrbit)
            {
                IsometricFocusLock = !IsometricFocusLock;
                if (IsometricFocusLock)
                {
                    _orbitPitch = Mathf.DegToRad(-58.0f);
                }
                GD.Print($"Isometric Focus Lock: {IsometricFocusLock}");
                return;
            }
            if (keyEvent.Keycode == Key.Escape)
            {
                Input.MouseMode = Input.MouseModeEnum.Visible;
                return;
            }
        }

        if (Mode == CameraMode.CommanderOrbit)
        {
            HandleCommanderInput(@event);
        }
        else
        {
            if (@event is InputEventMouseButton mb && mb.Pressed)
            {
                if (Mode == CameraMode.HeroThirdPerson && !Input.IsKeyPressed(Key.Ctrl) && !Input.IsPhysicalKeyPressed(Key.Ctrl))
                {
                    if (mb.ButtonIndex == MouseButton.WheelUp)
                    {
                        ThirdPersonDistance = Mathf.Clamp(ThirdPersonDistance - 0.5f, MinThirdPersonDistance, MaxThirdPersonDistance);
                        return;
                    }
                    else if (mb.ButtonIndex == MouseButton.WheelDown)
                    {
                        ThirdPersonDistance = Mathf.Clamp(ThirdPersonDistance + 0.5f, MinThirdPersonDistance, MaxThirdPersonDistance);
                        return;
                    }
                }

                if (Input.MouseMode != Input.MouseModeEnum.Captured)
                {
                    Input.MouseMode = Input.MouseModeEnum.Captured;
                    return;
                }
            }

            HandleHeroInput(@event);
        }
    }

    private void CycleMode()
    {
        Mode = Mode switch
        {
            CameraMode.HeroFirstPerson => CameraMode.HeroThirdPerson,
            CameraMode.HeroThirdPerson => CameraMode.CommanderOrbit,
            _ => CameraMode.HeroFirstPerson
        };
        FollowingAI = false;

        if (Mode == CameraMode.CommanderOrbit)
        {
            _commanderTarget = HeroAvatar.GlobalPosition;
        }

        ApplyModeCursorAndAvatarVisibility();
        GD.Print($"Camera Mode switched to: {Mode}");
    }

    private void ToggleFirstThirdPerson()
    {
        Mode = Mode == CameraMode.HeroFirstPerson ? CameraMode.HeroThirdPerson : CameraMode.HeroFirstPerson;
        FollowingAI = false;
        ApplyModeCursorAndAvatarVisibility();
        GD.Print($"Camera Mode toggled (F5): {Mode}");
    }

    private void ApplyModeCursorAndAvatarVisibility()
    {
        if (Mode == CameraMode.CommanderOrbit)
        {
            Input.MouseMode = Input.MouseModeEnum.Visible;
        }
        else
        {
            Input.MouseMode = Input.MouseModeEnum.Captured;
        }

        if (_heroRig != null)
        {
            _heroRig.Visible = Mode != CameraMode.HeroFirstPerson;
        }
    }

    private void HandleCommanderInput(InputEvent @event)
    {
        if (@event is InputEventMouseButton mb)
        {
            if (mb.ButtonIndex == MouseButton.Middle)
            {
                _isMiddleMouseDown = mb.Pressed;
            }
            else if (mb.ButtonIndex == MouseButton.Right && (Input.IsKeyPressed(Key.Alt) || Input.IsPhysicalKeyPressed(Key.Alt)))
            {
                _isRightMouseDown = mb.Pressed;
            }
            else if (mb.ButtonIndex == MouseButton.WheelUp && !Input.IsKeyPressed(Key.Ctrl) && !Input.IsPhysicalKeyPressed(Key.Ctrl))
            {
                _orbitDistance = Mathf.Clamp(_orbitDistance - ZoomSpeed, MinZoom, MaxZoom);
            }
            else if (mb.ButtonIndex == MouseButton.WheelDown && !Input.IsKeyPressed(Key.Ctrl) && !Input.IsPhysicalKeyPressed(Key.Ctrl))
            {
                _orbitDistance = Mathf.Clamp(_orbitDistance + ZoomSpeed, MinZoom, MaxZoom);
            }
        }
        else if (@event is InputEventMouseMotion mm && (_isMiddleMouseDown || _isRightMouseDown))
        {
            _orbitYaw -= mm.Relative.X * OrbitSensitivity;
            if (IsometricFocusLock)
            {
                _orbitPitch = Mathf.DegToRad(-58.0f);
            }
            else
            {
                _orbitPitch = Mathf.Clamp(_orbitPitch - (mm.Relative.Y * OrbitSensitivity), Mathf.DegToRad(-85.0f), Mathf.DegToRad(-10.0f));
            }
        }
    }

    private void HandleHeroInput(InputEvent @event)
    {
        if (@event is InputEventMouseMotion mm && Input.MouseMode == Input.MouseModeEnum.Captured)
        {
            _heroYaw -= mm.Relative.X * MouseSensitivity;
            _heroPitch = Mathf.Clamp(_heroPitch - (mm.Relative.Y * MouseSensitivity), Mathf.DegToRad(-89.0f), Mathf.DegToRad(89.0f));
        }
    }

    /// <summary>
    /// Captures the player's movement intent into a pure C# <see cref="KinematicInput"/> struct.
    /// In Commander mode, produces Idle input so the hero continues stepping with gravity on the sim worker.
    /// In Hero 1st or 3rd Person mode, computes horizontal direction from camera yaw, checks sprint (Shift), and jump (Space).
    /// </summary>
    public KinematicInput GetHeroInputIntent()
    {
        if (Mode == CameraMode.CommanderOrbit)
        {
            return KinematicInput.Idle;
        }

        Vector3 forward = new Vector3(-Mathf.Sin(_heroYaw), 0f, -Mathf.Cos(_heroYaw)).Normalized();
        Vector3 right = new Vector3(Mathf.Cos(_heroYaw), 0f, -Mathf.Sin(_heroYaw)).Normalized();

        Vector3 inputDir = Vector3.Zero;
        if (Input.IsKeyPressed(Key.W) || Input.IsPhysicalKeyPressed(Key.W) || Input.IsKeyPressed(Key.Up)) inputDir += forward;
        if (Input.IsKeyPressed(Key.S) || Input.IsPhysicalKeyPressed(Key.S) || Input.IsKeyPressed(Key.Down)) inputDir -= forward;
        if (Input.IsKeyPressed(Key.D) || Input.IsPhysicalKeyPressed(Key.D) || Input.IsKeyPressed(Key.Right)) inputDir += right;
        if (Input.IsKeyPressed(Key.A) || Input.IsPhysicalKeyPressed(Key.A) || Input.IsKeyPressed(Key.Left)) inputDir -= right;

        bool jump = Input.IsKeyPressed(Key.Space) || Input.IsPhysicalKeyPressed(Key.Space);
        bool sprint = Input.IsKeyPressed(Key.Shift) || Input.IsPhysicalKeyPressed(Key.Shift);
        float speed = sprint ? HeroSprintSpeed : HeroMoveSpeed;

        if (GameManager.IsCreativeMode)
        {
            speed *= sprint ? 2.2f : 1.5f;
        }

        FollowingAI = false;

        SVector2 moveDir = SVector2.Zero;
        if (inputDir != Vector3.Zero)
        {
            inputDir = inputDir.Normalized();
            moveDir = new SVector2(inputDir.X, inputDir.Z);
        }

        return new KinematicInput(
            moveDirection: moveDir,
            jump: jump,
            moveSpeed: speed,
            jumpVelocity: HeroJumpVelocity,
            gravity: DefaultGravity
        );
    }

    /// <summary>
    /// Applies authoritative simulation position and collision flags received from the 60Hz worker thread snapshot.
    /// </summary>
    public void ApplyAuthoritativeHeroState(in KinematicBodyState state)
    {
        _kinematicBody = state;
        HeroAvatar.GlobalPosition = new Vector3(state.Position.X, state.Position.Y, state.Position.Z);
    }

    public override void _PhysicsProcess(double delta)
    {
        float dt = (float)delta;

        if (Mode == CameraMode.CommanderOrbit)
        {
            ProcessCommanderMovement(dt);
        }

        UpdateHeroRigArticulation(dt);
        UpdateCameraTransform();
    }

    private void UpdateHeroRigArticulation(float dt)
    {
        if (_heroRig == null)
        {
            return;
        }

        float horizSpeed = MathF.Sqrt((_kinematicBody.Velocity.X * _kinematicBody.Velocity.X) + (_kinematicBody.Velocity.Z * _kinematicBody.Velocity.Z));
        float legSwing = 0.0f;
        float armSwing = 0.0f;

        if (horizSpeed > 0.15f)
        {
            _walkSwingPhase += dt * horizSpeed * 2.4f;
            if (_walkSwingPhase > MathF.PI * 2.0f)
            {
                _walkSwingPhase -= MathF.PI * 2.0f;
            }
            float amp = Math.Clamp(horizSpeed / HeroSprintSpeed, 0.25f, 1.15f) * 0.65f;
            legSwing = MathF.Sin(_walkSwingPhase) * amp;
            armSwing = legSwing * 0.85f;
        }
        else
        {
            _walkSwingPhase = 0.0f;
        }

        if (_actionArmSwingTimer > 0.0f)
        {
            _actionArmSwingTimer = MathF.Max(0.0f, _actionArmSwingTimer - dt);
            float pulse = MathF.Sin((_actionArmSwingTimer / 0.28f) * MathF.PI);
            armSwing = -pulse * 1.35f;
        }

        var renderState = new PawnRenderState(
            EntityId: 0,
            Position: SVector3.Zero,
            RotationEuler: new SVector3(0.0f, _heroYaw + MathF.PI, 0.0f),
            Scale: new SVector3(0.92f, 0.92f, 0.92f),
            BaseColor: new System.Numerics.Vector4(0.15f, 0.68f, 0.88f, 1.0f), // Hero cyan adventurer tunic
            BioluminescenceIntensity: 0.0f,
            StressLevel: 0.0f,
            IsInMentalBreak: false,
            LegSwingAngleRad: legSwing,
            ArmSwingAngleRad: armSwing,
            IsHumanoid: true
        );

        _heroRig.UpdateFromRenderState(in renderState);
    }

    private void ProcessCommanderMovement(float dt)
    {
        Vector3 forward = new Vector3(-Mathf.Sin(_orbitYaw), 0f, -Mathf.Cos(_orbitYaw)).Normalized();
        Vector3 right = new Vector3(Mathf.Cos(_orbitYaw), 0f, -Mathf.Sin(_orbitYaw)).Normalized();

        Vector3 move = Vector3.Zero;
        if (Input.IsKeyPressed(Key.W) || Input.IsKeyPressed(Key.Up)) move += forward;
        if (Input.IsKeyPressed(Key.S) || Input.IsKeyPressed(Key.Down)) move -= forward;
        if (Input.IsKeyPressed(Key.D) || Input.IsKeyPressed(Key.Right)) move += right;
        if (Input.IsKeyPressed(Key.A) || Input.IsKeyPressed(Key.Left)) move -= right;
        if (Input.IsKeyPressed(Key.Pageup)) move += Vector3.Up;
        if (Input.IsKeyPressed(Key.Pagedown)) move -= Vector3.Up;

        if (move != Vector3.Zero)
        {
            _commanderTarget += move.Normalized() * PanSpeed * dt;
        }
    }

    public void SetHeroPosition(Vector3 position)
    {
        HeroAvatar.GlobalPosition = position;
        _commanderTarget = position;
        _kinematicBody = new KinematicBodyState(
            feetPosition: new SVector3(position.X, position.Y, position.Z),
            halfExtents: new SVector3(PlayerWidth * 0.5f, PlayerHeight * 0.5f, PlayerWidth * 0.5f)
        );
    }

    private void UpdateCameraTransform()
    {
        if (Mode == CameraMode.CommanderOrbit)
        {
            float cosPitch = Mathf.Cos(_orbitPitch);
            float sinPitch = Mathf.Sin(_orbitPitch);
            float cosYaw = Mathf.Cos(_orbitYaw);
            float sinYaw = Mathf.Sin(_orbitYaw);

            Vector3 offset = new Vector3(
                _orbitDistance * cosPitch * sinYaw,
                -_orbitDistance * sinPitch,
                _orbitDistance * cosPitch * cosYaw
            );

            Camera.GlobalPosition = _commanderTarget + offset;
            Camera.LookAt(_commanderTarget, Vector3.Up);
        }
        else if (Mode == CameraMode.HeroFirstPerson)
        {
            // First Person: Camera placed at canonical Minecraft Java eye height (1.38m above feet)
            Vector3 eyePos = HeroAvatar.GlobalPosition + new Vector3(0f, PlayerEyeHeight, 0f);
            Camera.GlobalPosition = eyePos;
            Camera.Rotation = new Vector3(_heroPitch, _heroYaw, 0f);
        }
        else if (Mode == CameraMode.HeroThirdPerson)
        {
            // Third Person: Over-the-shoulder / chase camera looking at hero head pivot with voxel spring-arm anti-clipping
            Vector3 pivotPos = HeroAvatar.GlobalPosition + new Vector3(0f, PlayerEyeHeight + 0.22f, 0f);
            var rotBasis = Basis.FromEuler(new Vector3(_heroPitch, _heroYaw, 0f));
            Vector3 lookForward = -rotBasis.Z; // Direction player is aiming
            Vector3 backDir = -lookForward;    // Direction from pivot toward third-person camera

            float actualDist = ThirdPersonDistance;
            if (VoxelWorld != null)
            {
                var rayOrigin = new SVector3(pivotPos.X, pivotPos.Y, pivotPos.Z);
                var rayDir = new SVector3(backDir.X, backDir.Y, backDir.Z);
                if (VoxelRaycast.Cast(VoxelWorld, rayOrigin, rayDir, ThirdPersonDistance, out var hit))
                {
                    actualDist = MathF.Max(0.65f, hit.Distance - 0.35f);
                }
            }

            Camera.GlobalPosition = pivotPos + (backDir * actualDist);
            Camera.Rotation = new Vector3(_heroPitch, _heroYaw, 0f);
        }
    }
}
