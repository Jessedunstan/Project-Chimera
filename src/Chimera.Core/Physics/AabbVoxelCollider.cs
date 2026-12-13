using System;
using System.Numerics;
using System.Runtime.CompilerServices;
using Chimera.Core.Common;
using Chimera.Core.Macro.Geology;
using Chimera.Core.Voxels;

namespace Chimera.Core.Physics;

/// <summary>
/// Deterministic fixed-timestep AABB-vs-voxel-grid kinematics (pure Core, zero heap allocation).
/// <para>
/// Voxel cell (x, y, z) occupies [x, x+1) × [y, y+1) × [z, z+1). Motion is resolved per axis in
/// the order Y → X → Z using swept integer-cell layer scans, so arbitrarily large per-tick
/// displacements cannot tunnel. Contacts snap EXACTLY onto the blocking voxel face; all occupancy
/// queries shrink the body by <see cref="Skin"/> so resting face contact never counts as overlap
/// (no sticking) and tiny float drift into a face is tolerated.
/// </para>
/// </summary>
public static class AabbVoxelCollider
{
    /// <summary>Fixed micro-tick duration (1/60 s). There is intentionally no variable deltaTime.</summary>
    public const float Dt = SimulationConstants.FixedMicroDeltaTime;

    /// <summary>Contact tolerance used by occupancy queries (voxel units).</summary>
    public const float Skin = 1e-4f;

    /// <summary>Maximum automatic step-up height (voxel units).</summary>
    public const float StepHeight = 1.0f;

    /// <summary>Matches DualContourMesher surface zero-crossing bias for intact natural terrain gliding.</summary>
    private const float DualContourSurfaceBias = 0.001f;

    /// <summary>Static Coulomb friction coefficient mu_0 (tan(53.5°) ≈ 1.35) governing continuous slope traction vs slip.</summary>
    public const float DefaultSlopeFrictionMu0 = 1.35f;

    private const int AxisX = 0;

    // Physical fluid constants (SI). Body density is the EFFECTIVE value for a treading human with inflated lungs
    // (~850 kg/m3 => ~85% resting submersion, so the head sample point stays above the surface at equilibrium).
    private const float BodyDensityKgPerM3 = 850f;
    private const float WaterDensityKgPerM3 = 1000f;
    private const float MagmaDensityKgPerM3 = 2700f;
    /// <summary>Dimensionless horizontal slow factor per unit submersion.</summary>
    private const float WaterViscosity = 0.45f;
    private const float MagmaViscosity = 3.0f;
    private const float SwimUpSpeed = 3.2f;
    private const float VerticalDragPerSecond = 6f;
    private const int AxisY = 1;
    private const int AxisZ = 2;

    /// <summary>
    /// Advances <paramref name="body"/> by exactly one 60 Hz micro-tick against <paramref name="world"/>.
    /// When <paramref name="stratigraphy"/> is supplied, intact walkable natural terrain glides smoothly
    /// along the continuous Dual Contouring elevation while architectural structures, mined craters,
    /// overhangs, sheer cliffs, and underground caverns retain exact 1m AABB voxel collision.
    /// <paramref name="stepHeight"/> is the highest automatic step-up of this body (a small creature steps less than
    /// <see cref="StepHeight"/>); values above <see cref="StepHeight"/> are clamped to it.
    /// </summary>
    public static void Step(
        IVoxelVolume world,
        ref KinematicBodyState body,
        in KinematicInput input,
        GeologicalStratigraphyGenerator? stratigraphy = null,
        float carriedMalachorMassKg = 0f,
        float bodyDryMassKg = 75.0f,
        float stepHeight = StepHeight,
        float liftMalachorMassKg = -1f)
    {
        ArgumentNullException.ThrowIfNull(world);

        bool wasGrounded = body.IsGrounded;
        stepHeight = Math.Clamp(stepHeight, 0f, StepHeight);

        // --- Velocity integration (semi-implicit Euler) ---
        Vector2 dir = input.MoveDirection;
        float lenSq = dir.X * dir.X + dir.Y * dir.Y;
        if (lenSq > 1f)
        {
            float inv = 1f / MathF.Sqrt(lenSq);
            dir = new Vector2(dir.X * inv, dir.Y * inv);
        }

        Vector3 v = body.Velocity;
        v.X = dir.X * input.MoveSpeed;
        v.Z = dir.Y * input.MoveSpeed;

        // Continuous Mud & Silt Movement Drag (Law of Continuous Sliders & Silt Deposition)
        if (wasGrounded)
        {
            int gx = (int)MathF.Floor(body.Position.X);
            int gy = (int)MathF.Floor(body.Position.Y - 0.1f);
            int gz = (int)MathF.Floor(body.Position.Z);
            Voxel groundVoxel = world.GetVoxel(gx, gy, gz);
            if (groundVoxel.IsSolid)
            {
                v = ContinuousKinematicsModifier.ApplyMudMovementDrag(v, in groundVoxel);
            }
        }

        // --- Fluid immersion (Archimedes buoyancy + viscous drag) & Malachor V magnetic buoyancy ---
        SampleFluid(world, body.Position, body.HalfExtents, out float submerged, out bool headUnder, out float fluidDensity, out float viscosity);
        bool inFluid = submerged > 0f;
        float gravity = input.Gravity;
        bool malachorFloating = false;

        if (carriedMalachorMassKg > 0.001f)
        {
            var mag = MalachorMagneticBuoyancyEngine.EvaluateCarriedBuoyancy(bodyDryMassKg, carriedMalachorMassKg, body.Position.Y, liftMalachorMassKg);
            gravity *= mag.EffectiveGravityScale;
            if (mag.EffectiveGravityScale <= 0.05f)
            {
                malachorFloating = true;
                // Gentle air damping + Jump/Dive vertical control while magnetically levitating
                v.Y *= 0.96f;
                if (input.Jump) v.Y = MathF.Min(v.Y + 12.0f * (1.0f / 60.0f), 6.5f);
                if (input.Dive) v.Y = MathF.Max(v.Y - 12.0f * (1.0f / 60.0f), -6.5f);
            }
        }

        if (inFluid)
        {
            // Net gravity = g * (1 - rho_fluid * fraction / rho_body); negative => floats upward.
            gravity *= 1f - (fluidDensity * submerged / BodyDensityKgPerM3);

            float slow = 1f - MathF.Min(0.95f, viscosity * submerged);
            v.X *= slow;
            v.Z *= slow;

            if (input.Jump)
            {
                // Swim stroke: ascend at a speed scaled by viscosity (thick magma is hard to swim in).
                float swimUp = SwimUpSpeed / (1f + viscosity);
                if (v.Y < swimUp) v.Y = swimUp;
            }
            else if (input.Dive)
            {
                // Dive stroke: descend/submerge at a speed scaled by viscosity.
                float swimDown = -SwimUpSpeed / (1f + viscosity);
                if (v.Y > swimDown) v.Y = swimDown;
            }

            // Linear viscous damping of vertical motion (explicit Euler, clamped for stability).
            v.Y -= v.Y * MathF.Min(1f, viscosity * submerged * VerticalDragPerSecond * Dt);
        }
        else if (input.Jump && wasGrounded)
        {
            v.Y = input.JumpVelocity;
        }

        v.Y -= gravity * Dt;

        float term = MathF.Abs(input.TerminalVelocity);
        if (v.Y < -term) v.Y = -term;
        else if (v.Y > term) v.Y = term;

        Vector3 p = body.Position;
        Vector3 h = body.HalfExtents;
        float height = 2f * h.Y;
        var flags = KinematicCollisionFlags.None;

        // --- Recipe 6: Continuous Slope-Tangent Projection & Coulomb Surface Walking (0B GC) ---
        if (stratigraphy != null && wasGrounded && !inFluid && !malachorFloating && !input.Jump &&
            TryEvaluateIntactNaturalSurface(world, stratigraphy, p.X, p.Z, h, out float curSurfY, out Vector3 surfNormal, out float effectiveTraction) &&
            MathF.Abs(p.Y - curSurfY) <= stepHeight)
        {
            Vector3 desiredHoriz = new(v.X, 0f, v.Z);
            Vector3 vTangent = ProjectOntoSlopeTangent(in desiredHoriz, in surfNormal, effectiveTraction, DefaultSlopeFrictionMu0);

            // Steep-cliff Coulomb gravity slip when effective traction approaches zero
            if (effectiveTraction <= 0f)
            {
                Vector3 gravVec = new(0f, -gravity * Dt, 0f);
                vTangent += gravVec - Vector3.Dot(gravVec, surfNormal) * surfNormal;
            }

            float nx = p.X + vTangent.X * Dt;
            float nz = p.Z + vTangent.Z * Dt;
            if (TryEvaluateIntactNaturalSurface(world, stratigraphy, nx, nz, h, out float nextSurfY, out _, out float nextTraction) &&
                nextTraction > 0f &&
                !OverlapsUpperBody(world, stratigraphy, nx, nextSurfY, nz, h, height))
            {
                p.X = nx;
                p.Z = nz;
                p.Y = nextSurfY;
                v.X = vTangent.X;
                v.Y = 0f;
                v.Z = vTangent.Z;
                flags |= KinematicCollisionFlags.Grounded;

                body.Position = p;
                body.Velocity = v;
                body.Flags = flags;
                return;
            }
        }

        float prevY = p.Y;

        // --- Y axis ---
        float dy = v.Y * Dt;
        if (wasGrounded && dy < 0f && TrySettleOnFeetLayer(world, ref p, h))
        {
            // The slope walk above holds the feet inside the top natural voxel layer (the smooth surface is below the voxel
            // top). When it does not apply, the sweep below skips the layer that the feet are already in: the body fell
            // through it and was held in the solid ground (the red lizard of the TEST SEED, 2 m down in silt).
            v.Y = 0f;
            flags |= KinematicCollisionFlags.Grounded;
        }
        else if (dy != 0f)
        {
            Aabb box = Aabb.FromFeetCenter(p, h);
            if (Sweep(world, box.Min, box.Max, AxisY, dy, out float face))
            {
                if (dy < 0f)
                {
                    p.Y = MathF.Min(p.Y, face);
                    flags |= KinematicCollisionFlags.Grounded;
                }
                else
                {
                    p.Y = MathF.Max(p.Y, face - height);
                    flags |= KinematicCollisionFlags.Ceiling;
                }
                v.Y = 0f;
            }
            else
            {
                p.Y += dy;
            }
        }

        bool grounded = (flags & KinematicCollisionFlags.Grounded) != 0;

        // Swimmers may also step up onto a 1-block bank (they are not "grounded" while floating).
        bool canStep = grounded || inFluid;

        // --- X then Z ---
        if (MoveHorizontal(world, ref p, h, AxisX, v.X * Dt, canStep, stepHeight, ref flags))
        {
            v.X = 0f;
            flags |= KinematicCollisionFlags.WallX;
        }

        // Only allow step-up on Z if X did not already step up this micro-tick
        bool allowStepZ = canStep && (flags & KinematicCollisionFlags.SteppedUp) == 0;

        if (MoveHorizontal(world, ref p, h, AxisZ, v.Z * Dt, allowStepZ, stepHeight, ref flags))
        {
            v.Z = 0f;
            flags |= KinematicCollisionFlags.WallZ;
        }

        // Recipe 6: Continuous manifold landing / settling onto intact natural terrain (no discrete snap cutoffs)
        if (stratigraphy != null && !inFluid && !input.Jump && v.Y <= 0f &&
            TryEvaluateIntactNaturalSurface(world, stratigraphy, p.X, p.Z, h, out float landSurfY, out _, out float landTraction) &&
            landTraction > 0f)
        {
            bool crossedManifold = prevY >= landSurfY - Skin && p.Y <= landSurfY + Skin;
            bool settledOnManifold = (flags & KinematicCollisionFlags.Grounded) != 0 && MathF.Abs(p.Y - landSurfY) <= stepHeight;
            if ((crossedManifold || settledOnManifold) && !OverlapsUpperBody(world, stratigraphy, p.X, landSurfY, p.Z, h, height))
            {
                p.Y = landSurfY;
                v.Y = 0f;
                flags |= KinematicCollisionFlags.Grounded;
            }
        }

        body.Position = p;
        body.Velocity = v;
        if (inFluid) flags |= KinematicCollisionFlags.InFluid;
        if (headUnder) flags |= KinematicCollisionFlags.HeadSubmerged;
        if (inFluid && fluidDensity >= MagmaDensityKgPerM3) flags |= KinematicCollisionFlags.InMagma;
        body.Flags = flags;
    }

    /// <summary>
    /// Samples the voxel column under the body's footprint center. Outputs the submerged fraction of body height
    /// [0..1], whether the eye point (90% height) is inside fluid, and the density (kg/m³) and dimensionless
    /// viscosity of the densest fluid touched (magma dominates water).
    /// </summary>
    public static void SampleFluid(
        IVoxelVolume world, Vector3 feet, Vector3 half,
        out float submergedFraction, out bool headSubmerged, out float fluidDensity, out float viscosity)
    {
        float height = 2f * half.Y;
        int cx = FloorToInt(feet.X), cz = FloorToInt(feet.Z);
        int yFirst = FloorToInt(feet.Y + Skin), yLast = FloorToInt(feet.Y + height - Skin);

        float wet = 0f;
        fluidDensity = 0f;
        viscosity = 0f;
        for (int y = yFirst; y <= yLast; y++)
        {
            Voxel vx = world.GetVoxel(cx, y, cz);
            if (!vx.IsFluid) continue;

            float lo = MathF.Max(feet.Y, y);
            float hi = MathF.Min(feet.Y + height, y + 1f);
            if (hi > lo) wet += hi - lo;

            bool magma = vx.Material == Chimera.Core.Macro.Materials.MaterialId.LiquidMagma;
            float rho = magma ? MagmaDensityKgPerM3 : WaterDensityKgPerM3;
            float visc = magma ? MagmaViscosity : WaterViscosity;
            if (rho > fluidDensity) { fluidDensity = rho; viscosity = visc; }
        }

        submergedFraction = height > 0f ? MathF.Min(1f, wet / height) : 0f;
        headSubmerged = world.GetVoxel(cx, FloorToInt(feet.Y + height * 0.9f), cz).IsFluid;
    }

    /// <summary>
    /// Returns true if any solid voxel strictly overlaps <paramref name="bounds"/> (shrunk by <see cref="Skin"/>).
    /// </summary>
    public static bool Overlaps(IVoxelVolume world, in Aabb bounds)
    {
        ArgumentNullException.ThrowIfNull(world);
        int x0 = FloorToInt(bounds.Min.X + Skin), x1 = FloorToInt(bounds.Max.X - Skin);
        int y0 = FloorToInt(bounds.Min.Y + Skin), y1 = FloorToInt(bounds.Max.Y - Skin);
        int z0 = FloorToInt(bounds.Min.Z + Skin), z1 = FloorToInt(bounds.Max.Z - Skin);
        for (int y = y0; y <= y1; y++)
            for (int z = z0; z <= z1; z++)
                for (int x = x0; x <= x1; x++)
                    if (world.GetVoxel(x, y, z).IsSolid) return true;
        return false;
    }

    /// <summary>
    /// Moves a body box along one world axis (0 = X, 1 = Y, 2 = Z) by <paramref name="delta"/> with the swept layer scan
    /// of <see cref="Step"/>, without gravity and without step-up: the box stops exactly on the first solid voxel face.
    /// Returns true when a face stopped it. A body that clings to a wall or a ceiling moves with it.
    /// </summary>
    public static bool MoveAlongAxis(IVoxelVolume world, ref Vector3 feet, Vector3 halfExtents, int axis, float delta)
    {
        ArgumentNullException.ThrowIfNull(world);
        if (delta == 0f) return false;
        Aabb box = Aabb.FromFeetCenter(feet, halfExtents);
        float pa = Get(feet, axis);
        if (!Sweep(world, box.Min, box.Max, axis, delta, out float face))
        {
            Set(ref feet, axis, pa + delta);
            return false;
        }
        float below = axis == AxisY ? 0f : Get(halfExtents, axis);              // feet to the low box face
        float above = axis == AxisY ? 2f * halfExtents.Y : Get(halfExtents, axis); // feet to the high box face
        Set(ref feet, axis, delta > 0f ? MathF.Max(pa, face - above) : MathF.Min(pa, face + below));
        return true;
    }

    /// <summary>
    /// Horizontal axis move with Minecraft-style auto step-up of at most <paramref name="stepHeight"/>. Returns true if motion was blocked.
    /// </summary>
    private static bool MoveHorizontal(
        IVoxelVolume world, ref Vector3 p, Vector3 h, int axis, float d, bool grounded, float stepHeight, ref KinematicCollisionFlags flags)
    {
        if (d == 0f) return false;

        float ext = axis == AxisX ? h.X : h.Z;
        float pa = Get(p, axis);
        Aabb box = Aabb.FromFeetCenter(p, h);

        if (!Sweep(world, box.Min, box.Max, axis, d, out float face))
        {
            Set(ref p, axis, pa + d);
            return false;
        }

        float contact = d > 0f ? MathF.Max(pa, face - ext) : MathF.Min(pa, face + ext);

        if (grounded && stepHeight > 0f)
        {
            // Headroom: can the body rise stepHeight in place?
            if (!Sweep(world, box.Min, box.Max, AxisY, stepHeight, out _))
            {
                Vector3 raised = p;
                raised.Y += stepHeight;
                Aabb rb = Aabb.FromFeetCenter(raised, h);

                bool raisedBlocked = Sweep(world, rb.Min, rb.Max, axis, d, out float rFace);
                float target = raisedBlocked
                    ? (d > 0f ? MathF.Max(pa, rFace - ext) : MathF.Min(pa, rFace + ext))
                    : pa + d;

                if (MathF.Abs(target - pa) > MathF.Abs(contact - pa) + Skin)
                {
                    Set(ref raised, axis, target);

                    // Settle back down onto the step top.
                    Aabb sb = Aabb.FromFeetCenter(raised, h);
                    if (Sweep(world, sb.Min, sb.Max, AxisY, -stepHeight, out float floorFace))
                    {
                        raised.Y = MathF.Min(raised.Y, floorFace);
                    }
                    else
                    {
                        raised.Y -= stepHeight;
                    }

                    p = raised;
                    flags |= KinematicCollisionFlags.SteppedUp;
                    return raisedBlocked;
                }
            }
        }

        Set(ref p, axis, contact);
        return true;
    }

    /// <summary>
    /// Swept layer scan along <paramref name="axis"/>. Scans integer voxel layers crossed by the leading
    /// face over displacement <paramref name="delta"/>. Returns true with the blocking face coordinate in
    /// <paramref name="face"/> on the first solid voxel within the perpendicular footprint.
    /// </summary>
    private static bool Sweep(IVoxelVolume world, Vector3 min, Vector3 max, int axis, float delta, out float face)
    {
        face = 0f;
        if (delta == 0f) return false;

        int a1 = axis == AxisX ? AxisY : AxisX;
        int a2 = axis == AxisZ ? AxisY : AxisZ;

        int aStart = FloorToInt(Get(min, a1) + Skin);
        int aEnd = FloorToInt(Get(max, a1) - Skin);
        int bStart = FloorToInt(Get(min, a2) + Skin);
        int bEnd = FloorToInt(Get(max, a2) - Skin);

        if (delta > 0f)
        {
            float hi = Get(max, axis);
            int first = CeilToInt(hi - Skin);
            int last = CeilToInt(hi + delta) - 1;
            for (int layer = first; layer <= last; layer++)
            {
                if (LayerSolid(world, axis, layer, a1, aStart, aEnd, bStart, bEnd))
                {
                    face = layer;
                    return true;
                }
            }
        }
        else
        {
            float lo = Get(min, axis);
            int first = FloorToInt(lo + Skin) - 1;
            int last = FloorToInt(lo + delta);
            for (int layer = first; layer >= last; layer--)
            {
                if (LayerSolid(world, axis, layer, a1, aStart, aEnd, bStart, bEnd))
                {
                    face = layer + 1;
                    return true;
                }
            }
        }

        return false;
    }

    /// <summary>
    /// If the feet are inside a solid voxel layer under the footprint, lifts them onto the top of that layer when the body
    /// fits there. Returns true when the feet are inside a solid layer (lifted or not): the body must not fall in this tick.
    /// </summary>
    private static bool TrySettleOnFeetLayer(IVoxelVolume world, ref Vector3 p, Vector3 h)
    {
        int layer = FloorToInt(p.Y + Skin);
        if (p.Y - layer <= Skin) return false; // the feet are on the top face of the layer below: a normal fall or contact
        int xMin = FloorToInt(p.X - h.X + Skin), xMax = FloorToInt(p.X + h.X - Skin);
        int zMin = FloorToInt(p.Z - h.Z + Skin), zMax = FloorToInt(p.Z + h.Z - Skin);
        if (!LayerSolid(world, AxisY, layer, AxisX, xMin, xMax, zMin, zMax)) return false;
        var lifted = new Vector3(p.X, layer + 1f, p.Z);
        if (!Overlaps(world, Aabb.FromFeetCenter(lifted, h))) p = lifted;
        return true;
    }

    private static bool LayerSolid(
        IVoxelVolume world, int axis, int layer, int a1, int aStart, int aEnd, int bStart, int bEnd)
    {
        for (int a = aStart; a <= aEnd; a++)
        {
            for (int b = bStart; b <= bEnd; b++)
            {
                int x, y, z;
                switch (axis)
                {
                    case AxisX: x = layer; y = a; z = b; break;           // a1 = Y, a2 = Z
                    case AxisY: x = a; y = layer; z = b; break;           // a1 = X, a2 = Z
                    default: x = a; y = b; z = layer; break;              // a1 = X, a2 = Y
                }
                if (world.GetVoxel(x, y, z).IsSolid) return true;
            }
        }
        return false;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static float Get(Vector3 v, int axis) => axis == AxisX ? v.X : axis == AxisY ? v.Y : v.Z;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void Set(ref Vector3 v, int axis, float value)
    {
        if (axis == AxisX) v.X = value;
        else if (axis == AxisY) v.Y = value;
        else v.Z = value;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static int FloorToInt(float f) => (int)MathF.Floor(f);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static int CeilToInt(float f) => (int)MathF.Ceiling(f);

    /// <summary>
    /// Recipe 6: Computes continuous Coulomb slope friction mu_eff(theta) = max(0, mu0*cos(theta) - sin(theta))
    /// from the unit surface normal. Returns 0 when tan(theta) &gt;= mu0 (sheer cliff).
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float EvaluateCoulombSlopeTraction(in Vector3 unitNormal, float mu0 = DefaultSlopeFrictionMu0)
    {
        float cosTheta = Math.Clamp(unitNormal.Y, 0f, 1f);
        float sinTheta = MathF.Sqrt(MathF.Max(0f, 1f - cosTheta * cosTheta));
        return MathF.Max(0f, mu0 * cosTheta - sinTheta);
    }

    /// <summary>
    /// Recipe 6: Projects desired horizontal velocity onto the analytical DualContouring surface tangent
    /// plane while preserving the player's horizontal steering heading (zero unwanted lateral contour drift),
    /// scaling uphill climb smoothly by normalized Coulomb traction mu_eff(theta) / mu0.
    /// Guarantees v_parallel . unitNormal == 0.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Vector3 ProjectOntoSlopeTangent(
        in Vector3 velocity,
        in Vector3 unitNormal,
        float effectiveTraction,
        float mu0 = DefaultSlopeFrictionMu0)
    {
        float horizSpeedSq = velocity.X * velocity.X + velocity.Z * velocity.Z;
        if (horizSpeedSq < 1e-8f)
            return Vector3.Zero;

        float ny = MathF.Max(1e-4f, unitNormal.Y);
        float vyOnPlane = -(velocity.X * unitNormal.X + velocity.Z * unitNormal.Z) / ny;
        Vector3 tangentDir = new(velocity.X, vyOnPlane, velocity.Z);
        float tangentLen = tangentDir.Length();
        if (tangentLen < 1e-6f)
            return Vector3.Zero;

        float horizSpeed = MathF.Sqrt(horizSpeedSq);
        Vector3 vParallel = tangentDir * (horizSpeed / tangentLen);

        if (vParallel.Y > 0f && mu0 > 1e-5f)
        {
            // Smooth Coulomb uphill resistance (1.0 on flat ground -> 0.0 at critical cliff angle)
            float tractionScale = Math.Clamp(effectiveTraction / mu0, 0f, 1f);
            float climbFactor = effectiveTraction <= 0f ? 0f : (0.35f + 0.65f * tractionScale);
            vParallel *= climbFactor;
        }
        return vParallel;
    }

    /// <summary>
    /// Evaluates whether (x, z) sits on intact, non-architectural natural terrain and outputs its
    /// continuous elevation, unit analytical surface normal, and Coulomb slope traction.
    /// Returns false for architectural buildings, mined craters, overhangs, or caverns.
    /// </summary>
    /// <summary>
    /// The height of the smooth natural terrain surface at (x, z) that a body of these half extents glides on, or false
    /// for buildings, mined ground, overhangs and caverns (there the voxel faces are the floor).
    /// </summary>
    public static bool TryGetNaturalSurfaceHeight(IVoxelVolume world, GeologicalStratigraphyGenerator stratigraphy, float x, float z, Vector3 halfExtents, out float surfaceY)
        => TryEvaluateIntactNaturalSurface(world, stratigraphy, x, z, halfExtents, out surfaceY, out _, out _);

    private static bool TryEvaluateIntactNaturalSurface(
        IVoxelVolume world,
        GeologicalStratigraphyGenerator stratigraphy,
        float x,
        float z,
        Vector3 halfExtents,
        out float continuousSurfaceY,
        out Vector3 unitNormal,
        out float effectiveTraction)
    {
        continuousSurfaceY = stratigraphy.GetContinuousSurfaceElevation(x, z) + DualContourSurfaceBias;
        unitNormal = Vector3.UnitY;
        effectiveTraction = DefaultSlopeFrictionMu0;

        int ix = FloorToInt(x);
        int iz = FloorToInt(z);
        int surfFloor = FloorToInt(continuousSurfaceY);

        Voxel support = world.GetVoxel(ix, surfFloor, iz);
        Voxel below = world.GetVoxel(ix, surfFloor - 1, iz);
        if (!support.IsSolid && !below.IsSolid)
            return false;

        if (support.IsArchitectural || below.IsArchitectural)
            return false;

        int headroomVoxels = CeilToInt(2f * halfExtents.Y) + 1;
        for (int dy = 1; dy <= headroomVoxels; dy++)
        {
            Voxel above = world.GetVoxel(ix, surfFloor + dy, iz);
            if (above.IsSolid || above.IsArchitectural)
                return false;
        }

        int xMin = FloorToInt(x - halfExtents.X + Skin);
        int xMax = FloorToInt(x + halfExtents.X - Skin);
        int zMin = FloorToInt(z - halfExtents.Z + Skin);
        int zMax = FloorToInt(z + halfExtents.Z - Skin);
        for (int cz = zMin; cz <= zMax; cz++)
        {
            for (int cx = xMin; cx <= xMax; cx++)
            {
                if (world.GetVoxel(cx, surfFloor, cz).IsArchitectural ||
                    world.GetVoxel(cx, surfFloor + 1, cz).IsArchitectural ||
                    world.GetVoxel(cx, surfFloor + 2, cz).IsArchitectural)
                    return false;
            }
        }

        float gx = stratigraphy.GetContinuousSurfaceElevation(x + 0.5f, z) -
                   stratigraphy.GetContinuousSurfaceElevation(x - 0.5f, z);
        float gz = stratigraphy.GetContinuousSurfaceElevation(x, z + 0.5f) -
                   stratigraphy.GetContinuousSurfaceElevation(x, z - 0.5f);
        float invLen = 1.0f / MathF.Sqrt(1.0f + gx * gx + gz * gz);
        unitNormal = new Vector3(-gx * invLen, invLen, -gz * invLen);
        effectiveTraction = EvaluateCoulombSlopeTraction(in unitNormal, DefaultSlopeFrictionMu0);

        return true;
    }

    /// <summary>
    /// Checks whether the upper body (above knee clearance +0.55m) overlaps any architectural voxel or
    /// non-surface solid obstruction (walls, ceilings, overhangs) at the candidate continuous position,
    /// while ignoring the walkable natural hill surface voxel of each column itself.
    /// </summary>
    private static bool OverlapsUpperBody(
        IVoxelVolume world,
        GeologicalStratigraphyGenerator stratigraphy,
        float x,
        float surfaceY,
        float z,
        Vector3 halfExtents,
        float height)
    {
        int xMin = FloorToInt(x - halfExtents.X + Skin);
        int xMax = FloorToInt(x + halfExtents.X - Skin);
        int zMin = FloorToInt(z - halfExtents.Z + Skin);
        int zMax = FloorToInt(z + halfExtents.Z - Skin);
        int yMin = FloorToInt(surfaceY + 0.55f);
        int yMax = FloorToInt(surfaceY + height - Skin);
        for (int cz = zMin; cz <= zMax; cz++)
        {
            for (int cx = xMin; cx <= xMax; cx++)
            {
                int colSurfFloor = FloorToInt(stratigraphy.GetContinuousSurfaceElevation(cx + 0.5f, cz + 0.5f) + DualContourSurfaceBias);
                for (int y = yMin; y <= yMax; y++)
                {
                    Voxel vx = world.GetVoxel(cx, y, cz);
                    if (!vx.IsSolid) continue;
                    if (vx.IsArchitectural || y > colSurfFloor)
                        return true;
                }
            }
        }
        return false;
    }
}
