using System;
using Godot;
using GColor = Godot.Color;
using GVector3 = Godot.Vector3;
using GBasis = Godot.Basis;
using SVector3 = System.Numerics.Vector3;
using Chimera.Core.Physics;
using Chimera.Core.Voxels;

namespace Chimera.Presentation.Godot.Voxel;

/// <summary>
/// Independent rigid body node representing a detached, flying anatomical limb or body part.
/// Spawned dynamically when dismemberment (DfWoundOutcome.SeveredLimb) occurs.
/// Simulates 60Hz swept AABB collision against VoxelWorld, tumbles with angular momentum,
/// and applies the concentric severed tissue cap shader to the amputation wound interface.
/// </summary>
public partial class SeveredVoxelLimbNode : Node3D
{
    private MeshInstance3D _limbMesh = null!;
    private MeshInstance3D _capMesh = null!;
    private StandardMaterial3D _skinMaterial = null!;
    private ShaderMaterial _capMaterial = null!;

    private SeveredVoxelGibEntity _gib;
    private GVector3 _linearVelocity = GVector3.Zero;
    private GVector3 _angularVelocity = GVector3.Zero;
    private GVector3 _extents = new GVector3(0.2f, 0.7f, 0.25f);
    private bool _isGrounded = false;
    private float _lifetimeSeconds = 0.0f;
    private const float MaxLifetimeSeconds = 60.0f; // Remains as persistent battlefield gore
    private const float Gravity = 28.0f; // Minecraft Java / Project Chimera standard gravity (m/s^2)
    private const float Restitution = 0.32f; // Bounciness against rock/dirt voxels
    private const float GroundFriction = 0.75f;
    private const float AirDrag = 0.985f;

    public byte PartId { get; private set; }

    /// <summary>Authoritative Core voxel volume for swept AABB gib collision.</summary>
    public IVoxelVolume? VoxelWorld { get; set; }

    /// <summary>Fallback ground height (world Y) when VoxelWorld is unavailable.</summary>
    public System.Func<GVector3, float>? GroundHeightAt { get; set; }
    public ulong VictimEntityId { get; private set; }

    public void Initialize(
        ulong victimId,
        byte partId,
        GVector3 position,
        GVector3 linearVelocity,
        GVector3 angularVelocity,
        GVector3 extents,
        GColor baseColor,
        Shader capShader)
    {
        VictimEntityId = victimId;
        PartId = partId;
        Position = position;
        _linearVelocity = linearVelocity;
        _angularVelocity = angularVelocity;
        _extents = extents;
        _gib = new SeveredVoxelGibEntity(
            victimId,
            partId,
            new SVector3(position.X, position.Y, position.Z),
            new SVector3(linearVelocity.X, linearVelocity.Y, linearVelocity.Z),
            new SVector3(extents.X * 0.5f, extents.Y * 0.5f, extents.Z * 0.5f));
        if (angularVelocity.LengthSquared() > 1e-4f)
        {
            _gib.AngularVelocity = new SVector3(angularVelocity.X, angularVelocity.Y, angularVelocity.Z);
        }

        // 1. Limb Body Material
        _skinMaterial = new StandardMaterial3D
        {
            AlbedoColor = baseColor,
            Roughness = 0.75f
        };

        // 2. Severed Tissue Cap Material
        _capMaterial = new ShaderMaterial
        {
            Shader = capShader
        };
        _capMaterial.SetShaderParameter("u_skin_color", baseColor);
        _capMaterial.SetShaderParameter("u_bleed_intensity", 1.5f);

        // 3. Limb Cuboid Mesh
        _limbMesh = new MeshInstance3D
        {
            Name = "SeveredLimbMesh",
            Mesh = new BoxMesh { Size = _extents },
            MaterialOverride = _skinMaterial
        };
        AddChild(_limbMesh);

        // 4. Wound Cap Mesh attached to top/severed cross-section interface
        // Slightly offset along +Y of the limb to seal the severed junction
        float capY = _extents.Y * 0.5f + 0.002f;
        _capMesh = new MeshInstance3D
        {
            Name = "SeveredTissueCap",
            Mesh = new QuadMesh { Size = new Vector2(_extents.X, _extents.Z), Orientation = PlaneMesh.OrientationEnum.Y },
            Position = new GVector3(0.0f, capY, 0.0f),
            MaterialOverride = _capMaterial
        };
        AddChild(_capMesh);
    }

    public override void _PhysicsProcess(double delta)
    {
        float dt = (float)delta;
        _lifetimeSeconds += dt;

        if (_lifetimeSeconds > MaxLifetimeSeconds)
        {
            QueueFree();
            return;
        }

        if (VoxelWorld != null)
        {
            if (_gib.IsSettled == 1)
                return;

            float bloodMl = _gib.StepPhysics(VoxelWorld, dt, Gravity);
            Position = new GVector3(_gib.Position.X, _gib.Position.Y, _gib.Position.Z);
            if (bloodMl > 0f && _capMaterial != null)
            {
                _capMaterial.SetShaderParameter("u_bleed_intensity", 0.4f + Math.Clamp(_gib.RemainingBloodMl / 120.0f, 0f, 1f) * 1.4f);
            }
            var ang = _gib.AngularVelocity;
            float angLen = ang.Length();
            if (angLen > 1e-4f)
            {
                var axis = new GVector3(ang.X / angLen, ang.Y / angLen, ang.Z / angLen);
                Basis = Basis.Rotated(axis, angLen * dt);
            }
            return;
        }

        // Fallback when VoxelWorld is unavailable
        if (_isGrounded && _linearVelocity.LengthSquared() < 0.01f && _angularVelocity.LengthSquared() < 0.01f)
        {
            return;
        }

        // 1. Apply Gravity and Aerodynamic Drag
        _linearVelocity.Y -= Gravity * dt;
        _linearVelocity *= AirDrag;
        _angularVelocity *= AirDrag;

        // 2. Predict next position
        GVector3 currentPos = Position;
        GVector3 nextPos = currentPos + (_linearVelocity * dt);

        // 3. Swept ground / voxel collision check
        // Basic terrain floor check at Y = 0 or against underlying terrain
        float halfHeight = _extents.Y * 0.5f;
        float floorY = GroundHeightAt?.Invoke(nextPos) ?? 0.0f;
        if (nextPos.Y - halfHeight <= floorY)
        {
            nextPos.Y = floorY + halfHeight;
            if (_linearVelocity.Y < 0.0f)
            {
                // Invert vertical velocity with restitution
                _linearVelocity.Y = -_linearVelocity.Y * Restitution;

                // Apply surface friction to lateral momentum
                _linearVelocity.X *= (1.0f - GroundFriction);
                _linearVelocity.Z *= (1.0f - GroundFriction);

                // Dampen tumbling spin on impact
                _angularVelocity *= 0.4f;

                if (MathF.Abs(_linearVelocity.Y) < 0.2f)
                {
                    _linearVelocity.Y = 0.0f;
                    _isGrounded = true;
                }
            }
        }

        Position = nextPos;

        // 4. Angular tumbling integration
        if (!_isGrounded || _angularVelocity.LengthSquared() > 0.01f)
        {
            float angle = _angularVelocity.Length() * dt;
            if (angle > 1e-4f)
            {
                GVector3 axis = _angularVelocity.Normalized();
                Basis = Basis.Rotated(axis, angle);
            }
        }
    }
}
