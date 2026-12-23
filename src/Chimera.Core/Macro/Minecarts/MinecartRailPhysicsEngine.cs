using System;
using System.Collections.Generic;
using System.Numerics;
using Chimera.Core.Macro.Materials;

namespace Chimera.Core.Macro.Minecarts;

/// <summary>
/// Authoritative 60Hz discrete tick physics engine for Dwarven rail networks, roller boosters,
/// steep gravity slopes, and centrifugal derailment dynamics.
/// Pure C# model with zero steady-state heap allocations in inner loop.
/// </summary>
public sealed class MinecartRailPhysicsEngine
{
    public const float GravityConstant = 9.81f;
    public const float FixedDeltaTime = 1.0f / 60.0f;
    public const float CriticalDerailmentSpeed = 16.5f; // m/s on sharp 90-degree 1-voxel radius curves
    public const float RestitutionBumper = 0.55f;

    private readonly Dictionary<(int X, int Y, int Z), RailTrackPiece> _railNetwork = new(512);
    private readonly MinecartState[] _carts = new MinecartState[32];
    private int _cartCount = 0;

    public int CartCount => _cartCount;

    public void ClearTracks()
    {
        _railNetwork.Clear();
    }

    public void AddTrack(RailTrackPiece track)
    {
        _railNetwork[(track.X, track.Y, track.Z)] = track;
    }

    public DfTrackType ResolveAndAddTrack(int x, int y, int z)
    {
        DfTrackType resolved = DynamicTrackConnectionEngine.ResolveTrackTypeAt(x, y, z, HasTrack);
        TrackDirection dir = resolved switch
        {
            DfTrackType.FlatNorthSouth => TrackDirection.NorthSouth,
            DfTrackType.FlatEastWest => TrackDirection.EastWest,
            DfTrackType.TurnNorthEast => TrackDirection.CurveNorthEast,
            DfTrackType.TurnNorthWest => TrackDirection.CurveNorthWest,
            DfTrackType.TurnSouthEast => TrackDirection.CurveSouthEast,
            DfTrackType.TurnSouthWest => TrackDirection.CurveSouthWest,
            DfTrackType.SlopeDownNorth => TrackDirection.SlopeSouthUp,
            DfTrackType.SlopeDownSouth => TrackDirection.SlopeNorthUp,
            DfTrackType.SlopeDownEast => TrackDirection.SlopeWestUp,
            DfTrackType.SlopeDownWest => TrackDirection.SlopeEastUp,
            _ => TrackDirection.EastWest
        };
        AddTrack(RailTrackPiece.CreateStandard(x, y, z, dir));
        return resolved;
    }

    public float EvaluateCartElevation(int cartIndex, out Vector3 slopeNormal)
    {
        ref readonly var cart = ref GetCart(cartIndex);
        int tx = (int)MathF.Floor(cart.Position.X);
        int ty = (int)MathF.Floor(cart.Position.Y);
        int tz = (int)MathF.Floor(cart.Position.Z);
        if (!TryGetTrack(tx, ty, tz, out var track))
        {
            slopeNormal = Vector3.UnitY;
            return cart.Position.Y;
        }
        DfTrackType dfType = track.Direction switch
        {
            TrackDirection.SlopeSouthUp => DfTrackType.SlopeDownNorth,
            TrackDirection.SlopeNorthUp => DfTrackType.SlopeDownSouth,
            TrackDirection.SlopeWestUp => DfTrackType.SlopeDownEast,
            TrackDirection.SlopeEastUp => DfTrackType.SlopeDownWest,
            _ => DfTrackType.FlatEastWest
        };
        return DynamicTrackConnectionEngine.CalculateCartElevationOnTrack(
            dfType, ty, cart.Position.X - tx, cart.Position.Z - tz, out slopeNormal);
    }

    public bool HasTrack(int x, int y, int z) => _railNetwork.ContainsKey((x, y, z));

    public bool TryGetTrack(int x, int y, int z, out RailTrackPiece track) => _railNetwork.TryGetValue((x, y, z), out track);

    public int RegisterCart(Vector3 startPos, float baseMassKg = 150.0f)
    {
        if (_cartCount >= _carts.Length) return -1;
        int id = _cartCount++;
        _carts[id] = new MinecartState
        {
            CartId = (ulong)(id + 1),
            Position = startPos,
            Velocity = Vector3.Zero,
            YawRad = 0f,
            PitchRad = 0f,
            BaseMassKg = baseMassKg,
            CargoMassKg = 0f,
            CargoMaterial = MaterialId.None,
            CargoVoxelCount = 0,
            IsOnRail = 1,
            IsBraked = 0,
            DerailmentRisk = 0f
        };
        return id;
    }

    public ref MinecartState GetCart(int index)
    {
        if (index < 0 || index >= _cartCount)
            throw new ArgumentOutOfRangeException(nameof(index));
        return ref _carts[index];
    }

    public void LoadCargo(int cartIndex, MaterialId material, ushort voxelUnits, float unitDensityKgM3 = 2600.0f)
    {
        if (cartIndex < 0 || cartIndex >= _cartCount) return;
        ref var cart = ref _carts[cartIndex];
        cart.CargoMaterial = material;
        cart.CargoVoxelCount = voxelUnits;
        // Each voxel unit is 0.008 m^3 (20cm micro-voxel box)
        float totalVolumeM3 = voxelUnits * 0.008f;
        cart.CargoMassKg = totalVolumeM3 * unitDensityKgM3;
    }

    public void ApplyImpulse(int cartIndex, Vector3 impulseNs)
    {
        if (cartIndex < 0 || cartIndex >= _cartCount) return;
        ref var cart = ref _carts[cartIndex];
        float mass = cart.TotalMassKg;
        if (mass > 0.001f)
        {
            cart.Velocity += impulseNs / mass;
        }
    }

    public void StepSimulation()
    {
        float dt = FixedDeltaTime;

        for (int i = 0; i < _cartCount; i++)
        {
            ref var cart = ref _carts[i];

            if (cart.IsOnRail == 1)
            {
                StepCartOnRail(ref cart, dt);
            }
            else
            {
                StepCartBallistic(ref cart, dt);
            }
        }
    }

    private void StepCartOnRail(ref MinecartState cart, float dt)
    {
        // Find track piece directly beneath or at current integer voxel coordinate
        int tx = (int)MathF.Floor(cart.Position.X);
        int ty = (int)MathF.Floor(cart.Position.Y);
        int tz = (int)MathF.Floor(cart.Position.Z);

        if (!_railNetwork.TryGetValue((tx, ty, tz), out RailTrackPiece track))
        {
            // Check 1 block below in case cart is riding on top of rail block
            if (!_railNetwork.TryGetValue((tx, ty - 1, tz), out track))
            {
                // Off track! Derailed
                cart.IsOnRail = 0;
                cart.DerailmentRisk = 1.0f;
                return;
            }
            ty = ty - 1;
        }

        // Apply track physics based on direction
        switch (track.Direction)
        {
            case TrackDirection.NorthSouth:
                // Velocity constrained strictly to Z axis
                cart.Velocity.X = 0f;
                cart.Velocity.Y = 0f;
                cart.YawRad = cart.Velocity.Z < 0f ? 0f : MathF.PI;
                cart.PitchRad = 0f;

                // Rolling friction: a_friction = mu * g
                float frictionDecelZ = track.FrictionCoefficient * GravityConstant;
                if (cart.Velocity.Z > 0f)
                {
                    cart.Velocity.Z = MathF.Max(0f, cart.Velocity.Z - frictionDecelZ * dt);
                }
                else if (cart.Velocity.Z < 0f)
                {
                    cart.Velocity.Z = MathF.Min(0f, cart.Velocity.Z + frictionDecelZ * dt);
                }

                // Powered roller acceleration
                if (track.IsPoweredRoller == 1)
                {
                    float speed = MathF.Abs(cart.Velocity.Z);
                    if (speed < 0.1f)
                    {
                        // Default push north if stationary
                        cart.Velocity.Z = -track.RollerAcceleration * dt;
                    }
                    else if (speed < track.RollerSpeedLimit)
                    {
                        float sign = MathF.Sign(cart.Velocity.Z);
                        cart.Velocity.Z += sign * track.RollerAcceleration * dt;
                    }
                }
                break;

            case TrackDirection.EastWest:
                // Velocity constrained strictly to X axis
                cart.Velocity.Z = 0f;
                cart.Velocity.Y = 0f;
                cart.YawRad = cart.Velocity.X > 0f ? MathF.PI * 0.5f : -MathF.PI * 0.5f;
                cart.PitchRad = 0f;

                float frictionDecelX = track.FrictionCoefficient * GravityConstant;
                if (cart.Velocity.X > 0f)
                {
                    cart.Velocity.X = MathF.Max(0f, cart.Velocity.X - frictionDecelX * dt);
                }
                else if (cart.Velocity.X < 0f)
                {
                    cart.Velocity.X = MathF.Min(0f, cart.Velocity.X + frictionDecelX * dt);
                }

                if (track.IsPoweredRoller == 1)
                {
                    float speed = MathF.Abs(cart.Velocity.X);
                    if (speed < 0.1f)
                    {
                        cart.Velocity.X = track.RollerAcceleration * dt;
                    }
                    else if (speed < track.RollerSpeedLimit)
                    {
                        float sign = MathF.Sign(cart.Velocity.X);
                        cart.Velocity.X += sign * track.RollerAcceleration * dt;
                    }
                }
                break;

            case TrackDirection.SlopeNorthUp:
                // 45 degree slope: sin(45) = 0.7071
                // Moving north climbs (+Y, -Z), moving south descends (-Y, +Z)
                // Downward gravity pulls toward south (+Z, -Y)
                float slopeGravityZ = GravityConstant * 0.7071f;
                cart.Velocity.Z += slopeGravityZ * dt;
                cart.Velocity.Y = -cart.Velocity.Z; // Sloped vector
                cart.Velocity.X = 0f;
                cart.PitchRad = -0.7854f;
                break;

            case TrackDirection.SlopeSouthUp:
                // Moving south climbs (+Y, +Z), moving north descends (-Y, -Z)
                // Downward gravity pulls toward north (-Z, -Y)
                float slopeGravityNorth = GravityConstant * 0.7071f;
                cart.Velocity.Z -= slopeGravityNorth * dt;
                cart.Velocity.Y = cart.Velocity.Z;
                cart.Velocity.X = 0f;
                cart.PitchRad = 0.7854f;
                break;

            case TrackDirection.CurveNorthEast:
            case TrackDirection.CurveNorthWest:
            case TrackDirection.CurveSouthEast:
            case TrackDirection.CurveSouthWest:
                // Centrifugal force check
                float turnSpeed = cart.Speed;
                cart.DerailmentRisk = MathF.Min(1.0f, turnSpeed / CriticalDerailmentSpeed);

                if (turnSpeed > CriticalDerailmentSpeed)
                {
                    // DERAILMENT! Kinetic projectile launched off track
                    cart.IsOnRail = 0;
                    // Carry forward velocity tangent off track
                    cart.Velocity.Y += 1.5f; // Slight upward ramp hop from wheel flange breach
                    return;
                }

                // Redirect velocity along curve smoothly
                if (track.Direction == TrackDirection.CurveNorthEast)
                {
                    // If entered heading north (-Z), redirect east (+X)
                    if (cart.Velocity.Z < -0.1f)
                    {
                        cart.Velocity = new Vector3(turnSpeed, 0f, 0f);
                        cart.YawRad = MathF.PI * 0.5f;
                    }
                    // If entered heading west (-X), redirect south (+Z)
                    else if (cart.Velocity.X < -0.1f)
                    {
                        cart.Velocity = new Vector3(0f, 0f, turnSpeed);
                        cart.YawRad = MathF.PI;
                    }
                }
                break;

            case TrackDirection.BumperBuffer:
                // Elastic collision rebound
                cart.Velocity = -cart.Velocity * RestitutionBumper;
                cart.YawRad += MathF.PI;
                break;
        }

        // Integrate position
        cart.Position += cart.Velocity * dt;
    }

    private void StepCartBallistic(ref MinecartState cart, float dt)
    {
        // 3D Ballistic projectile motion under gravity
        cart.Velocity.Y -= GravityConstant * dt;

        // Air drag
        cart.Velocity *= MathF.Pow(0.992f, dt * 60f);

        cart.Position += cart.Velocity * dt;

        // Ground floor collision stop at Y = 0 or terrain baseline
        if (cart.Position.Y <= 0.0f)
        {
            cart.Position.Y = 0.0f;
            cart.Velocity.Y = 0f;
            // Ground friction
            cart.Velocity.X *= 0.85f;
            cart.Velocity.Z *= 0.85f;
            if (cart.Velocity.LengthSquared() < 0.01f)
            {
                cart.Velocity = Vector3.Zero;
            }
        }
    }
}
