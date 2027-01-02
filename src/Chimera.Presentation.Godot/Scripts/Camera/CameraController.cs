using System;
using Godot;
using Chimera.Core.HollowEarthRadial;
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
    HeroFirstPerson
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

    // --- Locked 2.5D Isometric Diorama Constants ---
    public static readonly float IsometricDioramaPitchDeg = -Mathf.RadToDeg(Mathf.Asin(Mathf.Tan(Mathf.DegToRad(30.0f)))); // -35.26439°
    public const float IsometricDioramaYawDeg = 45.0f;
    private static readonly float IsometricDioramaPitchRad = Mathf.DegToRad(IsometricDioramaPitchDeg);
    private static readonly float IsometricDioramaYawRad = Mathf.DegToRad(IsometricDioramaYawDeg);

    // --- Minecraft Java / Better MC Grounded Kinematics Constants ---
    public const float PlayerWidth = 0.58f;
    public const float PlayerHeight = 1.55f;
    public const float PlayerEyeHeight = 1.38f;
    public const float DefaultGravity = 28.0f;

    [Export] public float HeroMoveSpeed { get; set; } = 4.6f;        // m/s walk speed
    [Export] public float HeroSprintSpeed { get; set; } = 6.2f;      // m/s sprint speed
    [Export] public float HeroJumpVelocity { get; set; } = 8.65f;    // ~1.33 blocks, cleanly clearing 1-block steps
    [Export] public float MouseSensitivity { get; set; } = 0.003f;

    /// <summary>Live held-item mass/quality locomotion multiplier from ActiveRagdollLimbEngine.</summary>
    public float HeldMassSpeedFactor { get; set; } = 1.0f;

    /// <summary>Live held-item mass/quality jump impulse multiplier from ActiveRagdollLimbEngine.</summary>
    public float HeldMassJumpFactor { get; set; } = 1.0f;

    /// <summary>Optional live active-ragdoll arm/torso snapshot to drive avatar articulation.</summary>
    public ActiveRagdollArmSnapshot? RagdollOverride { get; set; }

    [Export] public float RideAlongDistance { get; set; } = 3.6f;
    [Export] public float RideAlongMinDistance { get; set; } = 1.8f;
    [Export] public float RideAlongMaxDistance { get; set; } = 6.5f;
    [Export] public float RideAlongShoulderOffset { get; set; } = 0.45f;

    /// <summary>
    /// Bot Ride-Along flag: camera rides along with AI across mode switches and mouse look until user inputs movement/action.
    /// </summary>
    public bool FollowingAI { get; set; } = false;

    /// <summary>Fired when camera switches between HeroFirstPerson and CommanderOrbit.</summary>
    public event Action<CameraMode>? ModeChanged;

    // Child components
    public Camera3D Camera { get; private set; } = null!;
    public CharacterBody3D HeroAvatar { get; private set; } = null!;
    public HumanoidVoxelRigNode HeroRig => _heroRig;
    private Node3D? _heroMorphRoot;
    private MeshInstance3D? _heroMorphMesh;
    private StandardMaterial3D? _heroMorphSkinMat;

    private const float DeadEyeHeight = 0.2f;              // eye height of a body that lies on the ground, m (view bound)
    private const float DeadViewRoll = Mathf.Pi * 0.45f;   // the view of a body on its side, rad (view bound)

    /// <summary>True while the Hero is dead: the first-person view lies on the ground. Key bindings do not change.</summary>
    public bool IsHeroDeadView { get; set; }
    public IVoxelVolume? VoxelWorld { get; set; }

    public KinematicBodyState KinematicBody => _kinematicBody;
    public bool IsGrounded => _kinematicBody.IsGrounded;
    public bool IsSprinting => Input.IsKeyPressed(Key.Shift);
    private Vector3 _lastValidHeroPosition = new(8.0f, 70.0f, 8.0f);
    private readonly int _mainThreadId = System.Environment.CurrentManagedThreadId; // this node is made on the main thread
    public Vector3 HeroPosition
    {
        get
        {
            try
            {
                // A scene node is read on the main thread only. Other threads get the cached position.
                if (System.Environment.CurrentManagedThreadId == _mainThreadId && HeroAvatar != null && IsInstanceValid(HeroAvatar) && HeroAvatar.IsInsideTree())
                {
                    _lastValidHeroPosition = HeroAvatar.GlobalPosition;
                }
            }
            catch
            {
                // Thread-safety fallback: return cached position when called from background narrative/director threads
            }
            return _lastValidHeroPosition;
        }
    }
    public Vector3 HeroVelocity => new(_kinematicBody.Velocity.X, _kinematicBody.Velocity.Y, _kinematicBody.Velocity.Z);
    public Vector3 CommanderTarget => _commanderTarget;
    public float CommanderDistance => _orbitDistance;
    public float HeroYaw => _heroYaw;
    public float HeroPitch => _heroPitch;
    public bool IsCameraLocked { get; set; }

    private HumanoidVoxelRigNode _heroRig = null!;
    private KinematicBodyState _kinematicBody;

    private Vector3 _commanderTarget = new(8.0f, 65.0f, 8.0f);
    private bool _commanderFollowActive;
    private Vector3 _commanderFollowGoal;
    private bool _isometricDioramaEnabled = true;
    private float _orbitYaw = IsometricDioramaYawRad;
    private float _orbitPitch = IsometricDioramaPitchRad;
    private float _orbitDistance = 45.0f;

    /// <summary>
    /// True while Locked 2.5D Isometric Diorama mode is active in Commander Mode
    /// (Orthogonal projection, locked 45° yaw and -35.26439° true isometric pitch, zero swing).
    /// Defaults to true when entering Commander Mode via [V]/[F5]; toggleable with [L].
    /// </summary>
    public bool IsIsometricDioramaActive => Mode == CameraMode.CommanderOrbit && _isometricDioramaEnabled;

    /// <summary>True while Commander Orbit is locked onto a clicked entity.</summary>
    public bool IsCommanderFollowActive => _commanderFollowActive && Mode == CameraMode.CommanderOrbit;

    /// <summary>Fired when Commander Orbit follow is cancelled by WASD pan, [V] mode toggle, or explicit release.</summary>
    public event Action? CommanderFollowReleased;

    /// <summary>Starts or stops smooth Commander Orbit follow tracking toward a live world position.</summary>
    public void SetCommanderFollowActive(bool active, Vector3 initialPosition = default)
    {
        if (active && Mode == CameraMode.CommanderOrbit)
        {
            _commanderFollowActive = true;
            _commanderFollowGoal = initialPosition;
        }
        else
        {
            CancelCommanderFollow(notify: true);
        }
    }

    /// <summary>Updates the live 3D target position tracked smoothly by Commander Orbit each frame.</summary>
    public void UpdateCommanderFollowPosition(Vector3 worldPos)
    {
        if (_commanderFollowActive && Mode == CameraMode.CommanderOrbit)
        {
            _commanderFollowGoal = worldPos;
        }
    }

    /// <summary>Cancels Commander Orbit entity follow cleanly.</summary>
    public void CancelCommanderFollow(bool notify = true)
    {
        if (!_commanderFollowActive) return;
        _commanderFollowActive = false;
        if (notify)
        {
            CommanderFollowReleased?.Invoke();
        }
    }

    private float _heroYaw;
    private float _heroPitch;
    private float _walkSwingPhase;
    private float _actionArmSwingTimer;

    // Radial Hollow Earth parallel-transport orientation frame (up = -gDir toward Dragon Sun)
    private bool _radialFrameActive;
    private Vector3 _radialUp = Vector3.Up;
    private Vector3 _radialBaseForward = Vector3.Forward;
    private Vector3 _radialBaseRight = Vector3.Right;
    private Vector3 _radialCamForward = Vector3.Forward;
    private Vector3 _radialCamRight = Vector3.Right;
    private Vector3 _radialCamUp = Vector3.Up;

    public bool IsRadialFrameActive => _radialFrameActive;
    public Vector3 RadialUp => _radialUp;
    public Vector3 RadialForward => _radialCamForward;
    public Vector3 RadialRight => _radialCamRight;

    public static readonly float HeroMaxPitchRad = Mathf.DegToRad(88.0f);

    /// <summary>Normalized camera pitch in <c>[-1, +1]</c> across <c>±88°</c>.</summary>
    public float HeroPitchNormalized => Mathf.Clamp(_heroPitch / HeroMaxPitchRad, -1.0f, 1.0f);

    /// <summary>Proportional mount pitch steering outside the <c>±30%</c> free-look deadzone.</summary>
    public float MountPitchExcess => RadialFlyingMount.ComputeExcessPitchInput(HeroPitchNormalized);

    /// <summary>
    /// Optional explicit override indicating whether the hero is piloting a flying mount.
    /// When null, inferred automatically from radial body kinematics and mount proximity.
    /// </summary>
    public bool? FlyingMountOverride { get; set; }

    /// <summary>True when plane-style flying mount controls are active (free-look L/R, &gt;30% pitch, A/D bank+turn, W/S throttle).</summary>
    public bool IsFlyingMountActive => FlyingMountOverride ?? _inferredFlyingMountActive;

    private bool _inferredFlyingMountActive;
    private ulong _prevMountInferTick;
    private Vector3 _prevMountInferVel;
    private int _mountNonGravityTicks;
    private int _mountFreeFallTicks;
    private int _mountNodeLookupCooldown;
    private Node3D? _cachedFlyingMountNode;

    // Sub-Tick Render Interpolation State (eliminates 60Hz sim-to-monitor micro-stutter)
    private Vector3 _prevHeroPosition = new(8.0f, 70.0f, 8.0f);
    private Vector3 _targetHeroPosition = new(8.0f, 70.0f, 8.0f);
    private Vector3 _visualHeroPosition = new(8.0f, 70.0f, 8.0f);
    private float _timeSinceLastSimTick;
    private const float SimTickDuration = 1.0f / 60.0f; // 0.0166667f
    private ulong _lastAppliedMicroTick;

    // Creature possession: third-person follow camera. MainWorld.Possession.cs gives the pivot and the camera offset.
    private bool _possessionFollow;
    private Vector3 _possessionPrevPivot;
    private Vector3 _possessionTargetPivot;
    private Vector3 _possessionVisualPivot;
    private Vector3 _possessionOffset;
    private float _possessionTimeSinceTick;
    private ulong _possessionLastTick;
    private float _possessionHeroYaw;

    /// <summary>True while the camera follows a possessed creature (third person) instead of the Hero eye.</summary>
    public bool IsPossessionFollowActive => _possessionFollow;

    // SimBot observer: non-interrupting Hero third-person follow camera.
    private bool _simBotObserverFollow;
    private Vector3 _simBotObserverPrevPivot;
    private Vector3 _simBotObserverTargetPivot;
    private Vector3 _simBotObserverVisualPivot;
    private Vector3 _simBotObserverOffset;
    private float _simBotObserverTimeSinceTick;
    private ulong _simBotObserverLastTick;

    /// <summary>True while the camera follows an autonomous SimBot in Hero 3rd-person observer mode.</summary>
    public bool IsThirdPersonSimBotFollowActive => _simBotObserverFollow;

    /// <summary>Fired when Hero 3rd-person SimBot observer follow starts or stops (e.g. via [V] or [F5]).</summary>
    public event Action<bool>? ThirdPersonSimBotFollowChanged;

    /// <summary>Starts or stops non-interrupting Hero 3rd-person SimBot observer follow.</summary>
    public void SetThirdPersonSimBotFollow(bool active)
    {
        if (_simBotObserverFollow == active) return;
        _simBotObserverFollow = active;
        _simBotObserverLastTick = 0;
        if (active)
        {
            IsCameraLocked = false;
            if (Mode != CameraMode.HeroFirstPerson)
            {
                Mode = CameraMode.HeroFirstPerson;
                FollowingAI = false;
            }
        }
        ApplyModeCursorAndAvatarVisibility();
        UpdateCameraTransform();
        ThirdPersonSimBotFollowChanged?.Invoke(active);
    }

    /// <summary>
    /// Updates the read-only SimBot pivot and voxel-resolved 3rd-person camera offset for tick <paramref name="tick"/>.
    /// </summary>
    public void SetThirdPersonSimBotFollowTarget(Vector3 pivot, ulong tick, Vector3 cameraOffset)
    {
        _simBotObserverOffset = cameraOffset;
        if (tick == _simBotObserverLastTick) return;
        bool jump = _simBotObserverLastTick == 0 || _simBotObserverTargetPivot.DistanceSquaredTo(pivot) > 4.0f;
        _simBotObserverPrevPivot = jump ? pivot : _simBotObserverTargetPivot;
        _simBotObserverTargetPivot = pivot;
        if (jump) _simBotObserverVisualPivot = pivot;
        _simBotObserverTimeSinceTick = 0f;
        _simBotObserverLastTick = tick;
    }

    /// <summary>The look direction of the mouse yaw and pitch (the possession camera sits behind the pivot on it).</summary>
    public SVector3 LookDirection => new(-MathF.Sin(_heroYaw) * MathF.Cos(_heroPitch), MathF.Sin(_heroPitch), -MathF.Cos(_heroYaw) * MathF.Cos(_heroPitch));

    /// <summary>Starts or stops the third-person follow camera. The idle Hero body is shown while it is on.</summary>
    public void SetPossessionFollow(bool active)
    {
        if (_possessionFollow == active) return;
        _possessionFollow = active;
        _possessionHeroYaw = _heroYaw;
        _possessionLastTick = 0;
        ApplyModeCursorAndAvatarVisibility();
    }

    /// <summary>
    /// The pivot (the creature's body centre) of simulation tick <paramref name="tick"/> and the camera offset from it for
    /// this frame (resolved clear of voxels by PossessionCameraBoom.ResolveView).
    /// </summary>
    public void SetPossessionFollowTarget(Vector3 pivot, ulong tick, Vector3 cameraOffset)
    {
        _possessionOffset = cameraOffset;
        if (tick == _possessionLastTick) return;
        bool jump = _possessionLastTick == 0 || _possessionTargetPivot.DistanceSquaredTo(pivot) > 4.0f;
        _possessionPrevPivot = jump ? pivot : _possessionTargetPivot;
        _possessionTargetPivot = pivot;
        if (jump) _possessionVisualPivot = pivot;
        _possessionTimeSinceTick = 0f;
        _possessionLastTick = tick;
    }

    // Camera Trauma & Screen Shake (Continuous polynomial stress model)
    private float _trauma;
    private float _shakeTime;
    private float _seismicTremorIntensity;

    public float Trauma => _trauma;
    public float SeismicTremorIntensity
    {
        get => _seismicTremorIntensity;
        set => _seismicTremorIntensity = Mathf.Clamp(value, 0.0f, 1.0f);
    }

    public void AddTrauma(float amount)
    {
        _trauma = Mathf.Clamp(_trauma + amount, 0.0f, 1.0f);
    }

    private bool _isMiddleMouseDown;
    private bool _isRightMouseDown;

    public override void _Ready()
    {
        Camera = new Camera3D();
        Camera.Current = true;
        AddChild(Camera);

        // Build Hero Avatar CharacterBody3D with canonical Minecraft Java bounding box (0.58m x 1.55m)
        HeroAvatar = new CharacterBody3D();
        HeroAvatar.Name = "HeroAvatar";
        HeroAvatar.Position = new Vector3(8.0f, 70.0f, 8.0f);

        // Articulated 3D Voxel Humanoid Rig for Commander view
        _heroRig = new HumanoidVoxelRigNode
        {
            Name = "HeroVoxelRig"
        };
        HeroAvatar.AddChild(_heroRig);

        // CC0 MakeHuman Morphable Humanoid Mesh for HeroAvatar
        _heroMorphRoot = Chimera.Presentation.Godot.Voxel.Cc0PbrAssetLibrary.InstantiateHumanoid(
            out _heroMorphMesh,
            out _heroMorphSkinMat);
        if (_heroMorphRoot != null)
        {
            _heroMorphRoot.Name = "HeroCc0MorphMesh";
            HeroAvatar.AddChild(_heroMorphRoot);
            _heroRig.Visible = false;
        }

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

        _prevHeroPosition = new Vector3(8.0f, 70.0f, 8.0f);
        _visualHeroPosition = new Vector3(8.0f, 70.0f, 8.0f);
        _targetHeroPosition = new Vector3(8.0f, 70.0f, 8.0f);
        _timeSinceLastSimTick = 0f;
        _lastAppliedMicroTick = 0;

        Mode = GameManager.InitialCameraMode;
        if (Mode == CameraMode.CommanderOrbit && _isometricDioramaEnabled)
        {
            _orbitYaw = IsometricDioramaYawRad;
            _orbitPitch = IsometricDioramaPitchRad;
        }
        ApplyModeCursorAndAvatarVisibility();
        ApplyCommanderProjection();
        UpdateCameraTransform();
    }

    /// <summary>
    /// Triggers a procedural right-arm strike/place swing visible in Commander view.
    /// </summary>
    /// <summary>When true (e.g. Pause Menu or Inventory modal open), camera ignores input and never recaptures the mouse cursor.</summary>
    public bool IsUiModalOpen { get; set; }

    public void TriggerHeroActionSwing()
    {
        _actionArmSwingTimer = 0.28f;
    }

    public override void _Input(InputEvent @event)
    {
        if (IsUiModalOpen)
        {
            return;
        }

        // Universal Camera Mode Toggle: [V] (or [F5]) toggles between Hero First-Person and Commander Orbit.
        // Frees up [Tab] and [H] for scene switching and standard gameplay menus.
        if (@event is InputEventKey keyEvent && keyEvent.Pressed && !keyEvent.Echo)
        {
            if (keyEvent.Keycode == Key.V || keyEvent.Keycode == Key.F5)
            {
                if (keyEvent.Keycode == Key.F5 && _simBotObserverFollow)
                {
                    SetThirdPersonSimBotFollow(false);
                    return;
                }
                CycleMode();
                return;
            }
            if (keyEvent.Keycode == Key.L && Mode == CameraMode.CommanderOrbit)
            {
                SetIsometricDioramaMode(!_isometricDioramaEnabled);
                GD.Print($"2.5D Isometric Diorama Mode: {IsIsometricDioramaActive}");
                return;
            }
        }

        if (Mode == CameraMode.CommanderOrbit)
        {
            HandleCommanderInput(@event);
        }
        else
        {
            HandleHeroInput(@event);
        }
    }

    public override void _UnhandledInput(InputEvent @event)
    {
        if (IsUiModalOpen || Mode == CameraMode.CommanderOrbit)
        {
            return;
        }

        // Re-capture mouse only in _UnhandledInput AFTER UI Buttons have had first priority in _GuiInput
        if (@event is InputEventMouseButton mb && mb.Pressed)
        {
            if (Input.MouseMode != Input.MouseModeEnum.Captured)
            {
                Input.MouseMode = Input.MouseModeEnum.Captured;
                GetViewport().SetInputAsHandled();
            }
        }
    }

    public void CycleMode()
    {
        bool wasObserver = _simBotObserverFollow;
        _simBotObserverFollow = false;
        _simBotObserverLastTick = 0;
        CancelCommanderFollow(notify: true);

        Mode = Mode == CameraMode.HeroFirstPerson ? CameraMode.CommanderOrbit : CameraMode.HeroFirstPerson;

        if (Mode == CameraMode.CommanderOrbit)
        {
            _commanderTarget = HeroAvatar.GlobalPosition;
            _isometricDioramaEnabled = true;
            _orbitYaw = IsometricDioramaYawRad;
            _orbitPitch = IsometricDioramaPitchRad;
            _isMiddleMouseDown = false;
            _isRightMouseDown = false;
        }

        ApplyModeCursorAndAvatarVisibility();
        ApplyCommanderProjection();
        UpdateCameraTransform();
        if (wasObserver)
        {
            ThirdPersonSimBotFollowChanged?.Invoke(false);
        }
        GD.Print($"Camera Mode switched to: {Mode} (2.5D Iso: {IsIsometricDioramaActive})");
    }

    /// <summary>
    /// Enables or disables Locked 2.5D Isometric Diorama mode in Commander Mode.
    /// When enabled in Commander Mode, locks yaw=45°, pitch=-35.26439°, zero swing, and switches to Orthogonal projection.
    /// When disabled, restores Perspective projection for free 3D Commander orbit.
    /// </summary>
    public void SetIsometricDioramaMode(bool enabled)
    {
        _isometricDioramaEnabled = enabled;
        if (enabled)
        {
            if (Mode == CameraMode.CommanderOrbit)
            {
                _orbitYaw = IsometricDioramaYawRad;
                _orbitPitch = IsometricDioramaPitchRad;
                _isMiddleMouseDown = false;
                _isRightMouseDown = false;
            }
        }
        else
        {
            IsometricFocusLock = false;
        }

        ApplyCommanderProjection();
        UpdateCameraTransform();
    }

    private float ComputeIsometricOrthographicSize()
    {
        return Mathf.Clamp(_orbitDistance * 0.85f, 10.0f, 120.0f);
    }

    private void ApplyCommanderProjection()
    {
        if (Camera == null || !IsInstanceValid(Camera))
        {
            return;
        }

        if (IsIsometricDioramaActive)
        {
            if (Camera.Projection != Camera3D.ProjectionType.Orthogonal)
            {
                Camera.Projection = Camera3D.ProjectionType.Orthogonal;
            }
            float targetSize = ComputeIsometricOrthographicSize();
            if (Mathf.Abs(Camera.Size - targetSize) > 0.0001f)
            {
                Camera.Size = targetSize;
            }
        }
        else if (Camera.Projection != Camera3D.ProjectionType.Perspective)
        {
            Camera.Projection = Camera3D.ProjectionType.Perspective;
        }
    }

    public void SetBotRideAlong(bool enabled)
    {
        FollowingAI = enabled;
        if (enabled && Mode == CameraMode.CommanderOrbit)
        {
            CancelCommanderFollow(notify: true);
            Mode = CameraMode.HeroFirstPerson;
        }
        ApplyModeCursorAndAvatarVisibility();
        UpdateCameraTransform();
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

        bool showAvatar = Mode == CameraMode.CommanderOrbit || _possessionFollow || _simBotObserverFollow || FollowingAI;
        if (_heroRig != null)
        {
            _heroRig.Visible = showAvatar;
        }
        if (HeroAvatar != null)
        {
            HeroAvatar.Visible = showAvatar;
        }

        ModeChanged?.Invoke(Mode);
    }

    private void HandleCommanderInput(InputEvent @event)
    {
        if (@event is InputEventMouseButton mb)
        {
            if (mb.ButtonIndex == MouseButton.Middle)
            {
                _isMiddleMouseDown = !IsIsometricDioramaActive && mb.Pressed;
            }
            else if (mb.ButtonIndex == MouseButton.Right && (!mb.Pressed || Input.IsKeyPressed(Key.Alt) || Input.IsPhysicalKeyPressed(Key.Alt)))
            {
                _isRightMouseDown = !IsIsometricDioramaActive && mb.Pressed;
            }
            else if (mb.ButtonIndex == MouseButton.WheelUp && !Input.IsKeyPressed(Key.Ctrl) && !Input.IsPhysicalKeyPressed(Key.Ctrl))
            {
                _orbitDistance = Mathf.Clamp(_orbitDistance - ZoomSpeed, MinZoom, MaxZoom);
                ApplyCommanderProjection();
                UpdateCameraTransform();
            }
            else if (mb.ButtonIndex == MouseButton.WheelDown && !Input.IsKeyPressed(Key.Ctrl) && !Input.IsPhysicalKeyPressed(Key.Ctrl))
            {
                _orbitDistance = Mathf.Clamp(_orbitDistance + ZoomSpeed, MinZoom, MaxZoom);
                ApplyCommanderProjection();
                UpdateCameraTransform();
            }
        }
        else if (@event is InputEventMouseMotion mm && !IsIsometricDioramaActive && (_isMiddleMouseDown || _isRightMouseDown))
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
            UpdateCameraTransform();
        }
    }

    private void HandleHeroInput(InputEvent @event)
    {
        if (@event is InputEventMouseMotion mm && Input.MouseMode == Input.MouseModeEnum.Captured)
        {
            // Ignore OS cursor-warp spikes (>160px jump in a single frame) on capture/focus transitions
            if (mm.Relative.LengthSquared() > 25600.0f) return;
            _heroYaw -= mm.Relative.X * MouseSensitivity;
            _heroPitch = Mathf.Clamp(_heroPitch - (mm.Relative.Y * MouseSensitivity), -HeroMaxPitchRad, HeroMaxPitchRad);
            UpdateCameraTransform();
        }
        else if (FollowingAI && @event is InputEventMouseButton mb && mb.Pressed)
        {
            if (mb.ButtonIndex == MouseButton.WheelUp)
            {
                RideAlongDistance = Mathf.Clamp(RideAlongDistance - 0.35f, RideAlongMinDistance, RideAlongMaxDistance);
                UpdateCameraTransform();
            }
            else if (mb.ButtonIndex == MouseButton.WheelDown)
            {
                RideAlongDistance = Mathf.Clamp(RideAlongDistance + 0.35f, RideAlongMinDistance, RideAlongMaxDistance);
                UpdateCameraTransform();
            }
        }
    }

    /// <summary>
    /// Captures the player's movement intent into a pure C# <see cref="KinematicInput"/> struct.
    /// In Commander mode, produces Idle input so the hero continues stepping with gravity on the sim worker.
    /// In Hero mode, computes horizontal direction from camera yaw, checks sprint (Shift), and jump (Space).
    /// </summary>
    public KinematicInput GetHeroInputIntent()
    {
        if (IsUiModalOpen || Mode == CameraMode.CommanderOrbit)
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
        bool dive = Input.IsKeyPressed(Key.Ctrl) || Input.IsPhysicalKeyPressed(Key.Ctrl) || Input.IsKeyPressed(Key.C) || Input.IsPhysicalKeyPressed(Key.C);
        IsCrouching = dive;
        bool sprint = !dive && (Input.IsKeyPressed(Key.Shift) || Input.IsPhysicalKeyPressed(Key.Shift));
        float massSpeedMul = Mathf.Clamp(HeldMassSpeedFactor, 0.35f, 1.15f);
        float massJumpMul = Mathf.Clamp(HeldMassJumpFactor, 0.45f, 1.10f);
        float speed = (sprint ? HeroSprintSpeed : (dive ? HeroMoveSpeed * 0.55f : HeroMoveSpeed)) * massSpeedMul;

        if (GameManager.IsCreativeMode)
        {
            speed *= sprint ? 2.2f : 1.5f;
        }

        if (inputDir != Vector3.Zero || jump || dive)
        {
            if (FollowingAI)
            {
                FollowingAI = false;
                ApplyModeCursorAndAvatarVisibility();
            }
        }
        else if (FollowingAI)
        {
            return KinematicInput.Idle;
        }

        SVector2 moveDir = SVector2.Zero;
        if (inputDir != Vector3.Zero)
        {
            inputDir = inputDir.Normalized();
            moveDir = new SVector2(inputDir.X, inputDir.Z);
        }

        return new KinematicInput(
            moveDirection: moveDir,
            jump: jump,
            dive: dive,
            moveSpeed: speed,
            jumpVelocity: HeroJumpVelocity * massJumpMul,
            gravity: DefaultGravity
        );
    }

    /// <summary>
    /// Applies authoritative simulation position and collision flags received from the 60Hz worker thread snapshot.
    /// Supports sub-tick render interpolation between 60Hz simulation snapshots to eliminate walking/jumping jitter.
    /// </summary>
    public void ApplyAuthoritativeHeroState(in KinematicBodyState state, ulong microTickIndex = 0)
    {
        _kinematicBody = state;
        Vector3 newPos = new(state.Position.X, state.Position.Y, state.Position.Z);

        if (_lastAppliedMicroTick == 0 || _targetHeroPosition.DistanceSquaredTo(newPos) > 4.0f)
        {
            _prevHeroPosition = newPos;
            _visualHeroPosition = newPos;
            _targetHeroPosition = newPos;
            _timeSinceLastSimTick = 0f;
            HeroAvatar.GlobalPosition = newPos;
            _lastValidHeroPosition = newPos;
            _lastAppliedMicroTick = microTickIndex == 0 ? 1 : microTickIndex;
            return;
        }

        _prevHeroPosition = _targetHeroPosition;
        _targetHeroPosition = newPos;
        _timeSinceLastSimTick = 0f;
        _lastAppliedMicroTick = microTickIndex;
    }

    public override void _Process(double delta)
    {
        float dt = (float)delta;

        // Synchronized sub-tick render interpolation between 60Hz physics ticks:
        // Guarantees immediate zero-latency movement at 120Hz/144Hz with zero jitter.
        _timeSinceLastSimTick += dt;
        float alpha = Mathf.Clamp(_timeSinceLastSimTick / SimTickDuration, 0.0f, 1.0f);
        _visualHeroPosition = _prevHeroPosition.Lerp(_targetHeroPosition, alpha);

        HeroAvatar.GlobalPosition = _visualHeroPosition;
        _lastValidHeroPosition = _visualHeroPosition;
        if (_possessionFollow)
        {
            _possessionTimeSinceTick += dt;
            _possessionVisualPivot = _possessionPrevPivot.Lerp(_possessionTargetPivot, Mathf.Clamp(_possessionTimeSinceTick / SimTickDuration, 0.0f, 1.0f));
        }
        if (_simBotObserverFollow)
        {
            _simBotObserverTimeSinceTick += dt;
            _simBotObserverVisualPivot = _simBotObserverPrevPivot.Lerp(_simBotObserverTargetPivot, Mathf.Clamp(_simBotObserverTimeSinceTick / SimTickDuration, 0.0f, 1.0f));
        }

        if (!IsUiModalOpen && Mode == CameraMode.CommanderOrbit)
        {
            ProcessCommanderMovement(dt);
        }

        if (_trauma > 0.0f || _seismicTremorIntensity > 0.01f)
        {
            if (_trauma > 0.0f)
            {
                _trauma = Mathf.Max(0.0f, _trauma - (dt * 0.9f));
            }
            _shakeTime += dt * 25.0f;
        }

        UpdateHeroRigArticulation(dt);
        float targetEye = IsCrouching ? 0.85f : PlayerEyeHeight;
        _currentEyeHeight = Mathf.Lerp(_currentEyeHeight, targetEye, Mathf.Clamp(dt * 14.0f, 0.0f, 1.0f));
        UpdateCameraTransform();
    }

    public bool IsCrouching { get; private set; }
    private float _currentEyeHeight = PlayerEyeHeight;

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

        if (_radialFrameActive && HeroAvatar != null)
        {
            HeroAvatar.GlobalBasis = new Basis(_radialBaseRight, _radialUp, -_radialBaseForward);
        }

        float torsoYaw = (FollowingAI && horizSpeed > 0.15f)
            ? MathF.Atan2(_kinematicBody.Velocity.X, _kinematicBody.Velocity.Z)
            : ((_possessionFollow ? _possessionHeroYaw : _heroYaw) + MathF.PI);
        if (RagdollOverride is { } rag && rag.Phase != ActiveSwingPhase.Idle)
        {
            armSwing = rag.ShoulderPitchRad * 1.35f;
            torsoYaw += rag.TorsoTwistRad;
        }

        var renderState = new PawnRenderState(
            EntityId: 0,
            Position: SVector3.Zero,
            RotationEuler: new SVector3(0.0f, torsoYaw, 0.0f),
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
        Vector3 up = _radialFrameActive ? _radialUp : Vector3.Up;
        Vector3 forward = _radialFrameActive
            ? (_radialBaseForward * Mathf.Cos(_orbitYaw) - _radialBaseRight * Mathf.Sin(_orbitYaw)).Normalized()
            : new Vector3(-Mathf.Sin(_orbitYaw), 0f, -Mathf.Cos(_orbitYaw)).Normalized();
        Vector3 right = _radialFrameActive
            ? forward.Cross(up).Normalized()
            : new Vector3(Mathf.Cos(_orbitYaw), 0f, -Mathf.Sin(_orbitYaw)).Normalized();

        Vector3 move = Vector3.Zero;
        if (Input.IsKeyPressed(Key.W) || Input.IsPhysicalKeyPressed(Key.W) || Input.IsKeyPressed(Key.Up)) move += forward;
        if (Input.IsKeyPressed(Key.S) || Input.IsPhysicalKeyPressed(Key.S) || Input.IsKeyPressed(Key.Down)) move -= forward;
        if (Input.IsKeyPressed(Key.D) || Input.IsPhysicalKeyPressed(Key.D) || Input.IsKeyPressed(Key.Right)) move += right;
        if (Input.IsKeyPressed(Key.A) || Input.IsPhysicalKeyPressed(Key.A) || Input.IsKeyPressed(Key.Left)) move -= right;
        if (Input.IsKeyPressed(Key.Pageup)) move += up;
        if (Input.IsKeyPressed(Key.Pagedown)) move -= up;

        if (move != Vector3.Zero)
        {
            if (_commanderFollowActive)
            {
                CancelCommanderFollow(notify: true);
            }
            _commanderTarget += move.Normalized() * PanSpeed * dt;
        }
        else if (_commanderFollowActive)
        {
            if (_commanderTarget.DistanceSquaredTo(_commanderFollowGoal) > 2500.0f)
            {
                _commanderTarget = _commanderFollowGoal;
            }
            else
            {
                float blend = 1.0f - Mathf.Exp(-10.0f * dt);
                _commanderTarget = _commanderTarget.Lerp(_commanderFollowGoal, blend);
            }
        }
    }

    public void SetRadialFrameActive(bool active)
    {
        _radialFrameActive = active;
        if (!active)
        {
            _radialUp = Vector3.Up;
            _radialBaseForward = Vector3.Forward;
            _radialBaseRight = Vector3.Right;
            _radialCamForward = Vector3.Forward;
            _radialCamRight = Vector3.Right;
            _radialCamUp = Vector3.Up;
            _inferredFlyingMountActive = false;
            _prevMountInferTick = 0;
            _mountNonGravityTicks = 0;
            _mountFreeFallTicks = 0;
        }
        UpdateCameraTransform();
    }

    private void UpdateRadialMountInference(in RadialBodyState body, Vector3 up, ulong microTickIndex)
    {
        if (body.IsGrounded || body.IsInWater || body.HitWall || body.HitCeiling || body.SteppedUp)
        {
            _inferredFlyingMountActive = false;
            _mountNonGravityTicks = 0;
            _mountFreeFallTicks = 0;
            _prevMountInferTick = microTickIndex;
            _prevMountInferVel = new Vector3(body.Velocity.X, body.Velocity.Y, body.Velocity.Z);
            return;
        }

        // Fast-path proximity check against the summoned wyvern node when inside the scene tree.
        if ((_cachedFlyingMountNode == null || !IsInstanceValid(_cachedFlyingMountNode)) && _mountNodeLookupCooldown <= 0)
        {
            _cachedFlyingMountNode = GetParent()?.FindChild("RadialFlyingMountWyvern", recursive: true, owned: false) as Node3D;
            _mountNodeLookupCooldown = 30;
        }
        else if (_mountNodeLookupCooldown > 0)
        {
            _mountNodeLookupCooldown--;
        }

        bool nearMountNode = false;
        if (_cachedFlyingMountNode != null && IsInstanceValid(_cachedFlyingMountNode) && _cachedFlyingMountNode.Visible)
        {
            Vector3 bodyPos = new(body.Position.X, body.Position.Y, body.Position.Z);
            if (_cachedFlyingMountNode.GlobalPosition.DistanceSquaredTo(bodyPos) <= 1.25f * 1.25f)
            {
                nearMountNode = true;
                _inferredFlyingMountActive = true;
                _mountFreeFallTicks = 0;
            }
        }

        Vector3 currVel = new(body.Velocity.X, body.Velocity.Y, body.Velocity.Z);
        if (microTickIndex > _prevMountInferTick && _prevMountInferTick != 0)
        {
            float dtTicks = (microTickIndex - _prevMountInferTick) * SimTickDuration;
            if (dtTicks > 0.001f && dtTicks < 0.25f)
            {
                float dvUp = currVel.Dot(up) - _prevMountInferVel.Dot(up);
                float expectedFallDv = -RadialGravityCollider.DefaultGravityAccel * dtTicks;
                float gravDiff = MathF.Abs(dvUp - expectedFallDv);

                if (gravDiff > 0.14f || currVel.Length() > 7.5f)
                {
                    _mountFreeFallTicks = 0;
                    _mountNonGravityTicks++;
                    if (_mountNonGravityTicks >= 2)
                    {
                        _inferredFlyingMountActive = true;
                    }
                }
                else if (gravDiff <= 0.08f && !nearMountNode)
                {
                    _mountNonGravityTicks = 0;
                    _mountFreeFallTicks++;
                    if (_mountFreeFallTicks >= 3)
                    {
                        _inferredFlyingMountActive = false;
                    }
                }
            }
        }

        _prevMountInferTick = microTickIndex;
        _prevMountInferVel = currVel;
    }

    /// <summary>
    /// Updates the radial Hero body pose and parallel-transported local frame (up = -gDir, forward, right)
    /// from <see cref="RadialGravityCollider"/> on the 60Hz simulation loop.
    /// </summary>
    public void ApplyAuthoritativeRadialBody(in RadialBodyState body, ulong microTickIndex = 0)
    {
        _radialFrameActive = true;

        Vector3 up = new(body.Up.X, body.Up.Y, body.Up.Z);
        if (up.LengthSquared() < 1e-6f) up = Vector3.Up;
        up = up.Normalized();

        Vector3 fwd = new(body.Forward.X, body.Forward.Y, body.Forward.Z);
        fwd -= up * fwd.Dot(up);
        if (fwd.LengthSquared() < 1e-6f)
        {
            Vector3 fallback = MathF.Abs(up.Y) < 0.9f ? Vector3.Up : Vector3.Right;
            fwd = fallback - (up * fallback.Dot(up));
        }
        fwd = fwd.Normalized();

        // Enforce strict right-handed Godot basis: X = right = forward x up, Y = up, Z = -forward (det = +1)
        Vector3 right = fwd.Cross(up).Normalized();
        fwd = up.Cross(right).Normalized();

        _radialUp = up;
        _radialBaseForward = fwd;
        _radialBaseRight = right;
        UpdateRadialMountInference(in body, up, microTickIndex);

        var flags = body.IsGrounded ? KinematicCollisionFlags.Grounded : KinematicCollisionFlags.None;
        var equiv = new KinematicBodyState(
            feetPosition: body.Position,
            halfExtents: new SVector3(PlayerWidth * 0.5f, PlayerHeight * 0.5f, PlayerWidth * 0.5f))
        {
            Velocity = body.Velocity,
            Flags = flags
        };

        ApplyAuthoritativeHeroState(in equiv, microTickIndex);
        if (HeroAvatar != null)
        {
            HeroAvatar.GlobalBasis = new Basis(_radialBaseRight, _radialUp, -_radialBaseForward);
        }
        UpdateCameraTransform();
    }

    /// <summary>
    /// Captures WASD + Space + Shift player intent in the radial camera's tangent plane
    /// and projects it into <see cref="RadialBodyState"/> (Right, Forward) coordinates.
    /// </summary>
    public RadialInput GetRadialInputIntent(in RadialBodyState body)
    {
        if (IsUiModalOpen || Mode == CameraMode.CommanderOrbit)
        {
            return RadialInput.Idle;
        }

        Vector3 lookFwdHoriz = (_radialBaseForward * Mathf.Cos(_heroYaw) - _radialBaseRight * Mathf.Sin(_heroYaw)).Normalized();
        Vector3 camRight = lookFwdHoriz.Cross(_radialUp).Normalized();

        // While piloting the flying mount, mouse L/R free-looks around the mount without rotating W/S/A/D controls:
        // W/S = forward throttle / decelerate, A/D = bank & coordinated turn relative to mount heading.
        Vector3 moveFwd = IsFlyingMountActive ? _radialBaseForward : lookFwdHoriz;
        Vector3 moveRight = IsFlyingMountActive ? _radialBaseRight : camRight;

        Vector3 inputDir = Vector3.Zero;
        if (Input.IsKeyPressed(Key.W) || Input.IsPhysicalKeyPressed(Key.W) || Input.IsKeyPressed(Key.Up)) inputDir += moveFwd;
        if (Input.IsKeyPressed(Key.S) || Input.IsPhysicalKeyPressed(Key.S) || Input.IsKeyPressed(Key.Down)) inputDir -= moveFwd;
        if (Input.IsKeyPressed(Key.D) || Input.IsPhysicalKeyPressed(Key.D) || Input.IsKeyPressed(Key.Right)) inputDir += moveRight;
        if (Input.IsKeyPressed(Key.A) || Input.IsPhysicalKeyPressed(Key.A) || Input.IsKeyPressed(Key.Left)) inputDir -= moveRight;

        bool jump = Input.IsKeyPressed(Key.Space) || Input.IsPhysicalKeyPressed(Key.Space);
        bool crouch = Input.IsKeyPressed(Key.Ctrl) || Input.IsPhysicalKeyPressed(Key.Ctrl) || Input.IsKeyPressed(Key.C) || Input.IsPhysicalKeyPressed(Key.C);
        IsCrouching = crouch;
        bool sprint = Input.IsKeyPressed(Key.Shift) || Input.IsPhysicalKeyPressed(Key.Shift);
        float speed = sprint ? HeroSprintSpeed : HeroMoveSpeed;
        if (GameManager.IsCreativeMode)
        {
            speed *= sprint ? 2.2f : 1.5f;
        }

        if (inputDir != Vector3.Zero || jump)
        {
            if (FollowingAI)
            {
                FollowingAI = false;
                ApplyModeCursorAndAvatarVisibility();
            }
        }
        else if (FollowingAI)
        {
            return RadialInput.Idle;
        }

        SVector2 moveDir = SVector2.Zero;
        if (inputDir.LengthSquared() > 1e-6f)
        {
            inputDir = inputDir.Normalized();
            var wDir = new SVector3(inputDir.X, inputDir.Y, inputDir.Z);
            moveDir = new SVector2(
                SVector3.Dot(wDir, body.Right),
                SVector3.Dot(wDir, body.Forward));
        }

        return new RadialInput(
            moveDirection: moveDir,
            jump: jump,
            moveSpeed: speed,
            jumpSpeed: RadialInput.DefaultJumpSpeed);
    }

    public void SetHeroPosition(Vector3 position)
    {
        _lastValidHeroPosition = position;
        _prevHeroPosition = position;
        _visualHeroPosition = position;
        _targetHeroPosition = position;
        _timeSinceLastSimTick = 0f;
        _lastAppliedMicroTick = 0;
        HeroAvatar.GlobalPosition = position;
        _commanderTarget = position;
        _kinematicBody = new KinematicBodyState(
            feetPosition: new SVector3(position.X, position.Y, position.Z),
            halfExtents: new SVector3(PlayerWidth * 0.5f, PlayerHeight * 0.5f, PlayerWidth * 0.5f)
        );
        UpdateCameraTransform();
    }

    public void ApplyHeroMorphWeights(in Chimera.Core.Macro.Anatomy.HumanoidMorphWeights weights)
    {
        if (_heroMorphRoot != null && IsInstanceValid(_heroMorphRoot))
        {
            if (_heroMorphSkinMat != null)
            {
                _heroMorphSkinMat.AlbedoColor = weights.Race switch
                {
                    Chimera.Core.Macro.Anatomy.HumanoidRace.Elf => new Color(0.92f, 0.85f, 0.76f),
                    Chimera.Core.Macro.Anatomy.HumanoidRace.Dwarf => new Color(0.84f, 0.64f, 0.50f),
                    Chimera.Core.Macro.Anatomy.HumanoidRace.Goblin => new Color(0.45f, 0.64f, 0.36f),
                    Chimera.Core.Macro.Anatomy.HumanoidRace.Giant => new Color(0.70f, 0.68f, 0.72f),
                    _ => new Color(0.86f, 0.69f, 0.56f)
                };
            }
            if (_heroMorphMesh != null)
            {
                Chimera.Presentation.Godot.Voxel.HumanoidMorphPresenter.ApplyToMesh(_heroMorphMesh, _heroMorphRoot, in weights);
            }
        }

        if (_heroRig == null || !IsInstanceValid(_heroRig)) return;
        float yScale = weights.HeightMeters / 1.75f;
        float xzScale = (weights.ShoulderScale + weights.HipScale) * 0.5f;
        _heroRig.Scale = new Vector3(xzScale, yScale, xzScale);
        foreach (Node child in _heroRig.GetChildren())
        {
            if (child is MeshInstance3D mi)
            {
                Chimera.Presentation.Godot.Voxel.HumanoidMorphPresenter.ApplyToMesh(mi, null, in weights);
            }
        }
    }

    public void SetHeroOrientation(float yawRad, float pitchRad = 0.0f)
    {
        _heroYaw = yawRad;
        _heroPitch = pitchRad;
        UpdateCameraTransform();
    }

    public void SetCommanderOrbitView(Vector3 target, float distance = 32.0f)
    {
        bool wasObserver = _simBotObserverFollow;
        _simBotObserverFollow = false;
        _simBotObserverLastTick = 0;
        CancelCommanderFollow(notify: true);
        IsCameraLocked = false;
        Mode = CameraMode.CommanderOrbit;
        _commanderTarget = target;
        _orbitDistance = distance;
        if (_isometricDioramaEnabled)
        {
            _orbitYaw = IsometricDioramaYawRad;
            _orbitPitch = IsometricDioramaPitchRad;
        }
        ApplyModeCursorAndAvatarVisibility();
        ApplyCommanderProjection();
        UpdateCameraTransform();
        if (wasObserver)
        {
            ThirdPersonSimBotFollowChanged?.Invoke(false);
        }
    }

    public void SetExplicitCameraView(Vector3 eyePos, Vector3 lookTarget)
    {
        IsCameraLocked = true;
        if (Camera != null)
        {
            if (Camera.Projection != Camera3D.ProjectionType.Perspective)
            {
                Camera.Projection = Camera3D.ProjectionType.Perspective;
            }
            Camera.GlobalPosition = eyePos;
            Camera.LookAt(lookTarget, Vector3.Up);
        }
    }

    private void UpdateCameraTransform()
    {
        if (IsCameraLocked) return;

        ApplyCommanderProjection();

        if (Mode == CameraMode.CommanderOrbit)
        {
            if (_isometricDioramaEnabled)
            {
                _orbitYaw = IsometricDioramaYawRad;
                _orbitPitch = IsometricDioramaPitchRad;
            }

            float effectiveDistance = IsIsometricDioramaActive
                ? Mathf.Max(_orbitDistance, 45.0f)
                : _orbitDistance;

            if (_radialFrameActive)
            {
                Vector3 fwd = (_radialBaseForward * Mathf.Cos(_orbitYaw) - _radialBaseRight * Mathf.Sin(_orbitYaw)).Normalized();
                Vector3 flatOffset = fwd * (Mathf.Cos(_orbitPitch) * effectiveDistance) + (_radialUp * (-Mathf.Sin(_orbitPitch) * effectiveDistance));
                Camera.GlobalPosition = _commanderTarget + flatOffset;
                Camera.LookAt(_commanderTarget, _radialUp);
            }
            else
            {
                float cosPitch = Mathf.Cos(_orbitPitch);
                float sinPitch = Mathf.Sin(_orbitPitch);
                float cosYaw = Mathf.Cos(_orbitYaw);
                float sinYaw = Mathf.Sin(_orbitYaw);

                Vector3 offset = new Vector3(
                    effectiveDistance * cosPitch * sinYaw,
                    -effectiveDistance * sinPitch,
                    effectiveDistance * cosPitch * cosYaw
                );

                Camera.GlobalPosition = _commanderTarget + offset;
                Camera.LookAt(_commanderTarget, Vector3.Up);
            }
        }
        else if (Mode == CameraMode.HeroFirstPerson && _possessionFollow)
        {
            // Third person: the resolved offset from the creature's body centre, looking at it.
            Camera.GlobalPosition = _possessionVisualPivot + _possessionOffset;
            if (_possessionOffset.LengthSquared() > 1e-6f) Camera.LookAt(_possessionVisualPivot, Vector3.Up); // no offset before the first frame of the follow
        }
        else if (Mode == CameraMode.HeroFirstPerson && _simBotObserverFollow && _simBotObserverLastTick != 0)
        {
            // Third-person SimBot observer: camera orbits behind LookDirection at the voxel-safe boom offset.
            Camera.GlobalPosition = _simBotObserverVisualPivot + _simBotObserverOffset;
            if (_simBotObserverOffset.LengthSquared() > 1e-6f) Camera.LookAt(_simBotObserverVisualPivot, Vector3.Up);
        }
        else if (Mode == CameraMode.HeroFirstPerson && _radialFrameActive)
        {
            // Radial Hollow Earth First Person: camera & child viewmodel oriented to (up = -gDir, forward, right).
            Vector3 lookFwdHoriz = (_radialBaseForward * Mathf.Cos(_heroYaw) - _radialBaseRight * Mathf.Sin(_heroYaw)).Normalized();
            Vector3 camRight = lookFwdHoriz.Cross(_radialUp).Normalized();
            Vector3 camForward = (lookFwdHoriz * Mathf.Cos(_heroPitch) + _radialUp * Mathf.Sin(_heroPitch)).Normalized();
            Vector3 camUp = camRight.Cross(camForward).Normalized();

            _radialCamForward = camForward;
            _radialCamRight = camRight;
            _radialCamUp = camUp;

            Vector3 eyePos = _visualHeroPosition + (_radialUp * (IsHeroDeadView ? DeadEyeHeight : _currentEyeHeight));
            Camera.GlobalPosition = eyePos;
            Camera.GlobalBasis = IsHeroDeadView
                ? new Basis(camUp, -camRight, -lookFwdHoriz)
                : new Basis(camRight, camUp, -camForward);
        }
        else if (Mode == CameraMode.HeroFirstPerson && FollowingAI)
        {
            // Bot Ride-Along Over-The-Shoulder Chase Camera with VoxelRaycast Spring-Arm Anti-Clipping
            Vector3 eyePos = _visualHeroPosition + new Vector3(0f, PlayerEyeHeight, 0f);
            Basis viewBasis = Basis.FromEuler(new Vector3(_heroPitch, _heroYaw, 0f));
            Vector3 forwardDir = -viewBasis.Z;
            Vector3 rightDir = viewBasis.X;

            Vector3 shoulderPivot = eyePos + rightDir * RideAlongShoulderOffset + Vector3.Up * 0.14f;
            float clippedDist = RideAlongDistance;

            if (VoxelWorld != null)
            {
                var rayOrigin = new SVector3(shoulderPivot.X, shoulderPivot.Y, shoulderPivot.Z);
                var rayDir = new SVector3(-forwardDir.X, -forwardDir.Y, -forwardDir.Z);
                if (VoxelRaycast.Cast(VoxelWorld, rayOrigin, rayDir, RideAlongDistance + 0.25f, out var hit))
                {
                    clippedDist = Mathf.Clamp(hit.Distance - 0.28f, 0.45f, RideAlongDistance);
                }
            }

            Camera.GlobalPosition = shoulderPivot - forwardDir * clippedDist;
            Camera.Rotation = new Vector3(_heroPitch, _heroYaw, 0f);
        }
        else if (Mode == CameraMode.HeroFirstPerson)
        {
            // First Person: Camera placed at canonical eye height (smoothly lowers to 0.85m when crouching with Ctrl)
            Vector3 eyePos = _visualHeroPosition + new Vector3(0f, _currentEyeHeight, 0f);
            Camera.GlobalPosition = eyePos;
            Camera.Rotation = new Vector3(_heroPitch, _heroYaw, 0f);
            if (IsHeroDeadView)
            {
                // The dead Hero lies on the ground: the eye is near the ground and the view is turned on its side.
                Camera.GlobalPosition = _visualHeroPosition + new Vector3(0f, DeadEyeHeight, 0f);
                Camera.Rotation = new Vector3(0f, _heroYaw, DeadViewRoll);
            }
        }

        // Apply dynamic trauma shake + subtle continuous seismic tremor micro-shake to final camera transform
        float microShake = _seismicTremorIntensity * _seismicTremorIntensity * 0.14f;
        float shake = Mathf.Clamp((_trauma * _trauma) + microShake, 0.0f, 1.0f);
        if (shake > 0.0001f)
        {
            float yawShake = Mathf.Sin(_shakeTime * 1.3f) * 0.045f * shake;
            float pitchShake = Mathf.Cos(_shakeTime * 1.7f) * 0.035f * shake;
            float rollShake = Mathf.Sin(_shakeTime * 2.1f) * 0.025f * shake;
            float offsetShake = Mathf.Sin(_shakeTime * 1.5f) * 0.12f * shake;

            if (_radialFrameActive)
            {
                Basis shakeBasis = new Basis(_radialCamUp, yawShake) * new Basis(_radialCamRight, pitchShake) * new Basis(-_radialCamForward, rollShake);
                Camera.GlobalBasis = shakeBasis * Camera.GlobalBasis;
            }
            else
            {
                Camera.Rotation += new Vector3(pitchShake, yawShake, rollShake);
            }
            Camera.GlobalPosition += new Vector3(offsetShake, -Mathf.Abs(offsetShake), offsetShake * 0.7f);
        }
    }
}
