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
    /// Ground, slope, wall, and step resolution query <see cref="SmoothVoxelSdfEvaluator"/> for exact parity
    /// with <see cref="Voxels.DualContouring.DualContourMesher"/> while preserving discrete 1m AABB collision
    /// for architectural structures, <paramref name="stepHeight"/> ledges, fluid immersion, and 0-byte steady-state GC.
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
            var mag = ShatteredSpireBuoyancyEngine.EvaluateCarriedBuoyancy(bodyDryMassKg, carriedMalachorMassKg, body.Position.Y, liftMalachorMassKg);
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

        bool useSmoothSdf = ShouldUseSmoothSdf(world, stratigraphy, p, v.Y * Dt, stepHeight);
        if (!useSmoothSdf)
        {
            float dyDisc = v.Y * Dt;
            if (wasGrounded && dyDisc < 0f && TrySettleOnFeetLayer(world, ref p, h))
            {
                v.Y = 0f;
                flags |= KinematicCollisionFlags.Grounded;
            }
            else if (dyDisc != 0f)
            {
                Aabb box = Aabb.FromFeetCenter(p, h);
                if (Sweep(world, box.Min, box.Max, AxisY, dyDisc, out float face))
                {
                    if (dyDisc < 0f)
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
                    p.Y += dyDisc;
                }
            }

            bool groundedDisc = (flags & KinematicCollisionFlags.Grounded) != 0;
            bool canStepDisc = groundedDisc || inFluid;

            if (MoveHorizontal(world, ref p, h, AxisX, v.X * Dt, canStepDisc, stepHeight, ref flags))
            {
                v.X = 0f;
                flags |= KinematicCollisionFlags.WallX;
            }

            bool allowStepZDisc = canStepDisc && (flags & KinematicCollisionFlags.SteppedUp) == 0;
            if (MoveHorizontal(world, ref p, h, AxisZ, v.Z * Dt, allowStepZDisc, stepHeight, ref flags))
            {
                v.Z = 0f;
                flags |= KinematicCollisionFlags.WallZ;
            }

            body.Position = p;
            body.Velocity = v;
            if (inFluid) flags |= KinematicCollisionFlags.InFluid;
            if (headUnder) flags |= KinematicCollisionFlags.HeadSubmerged;
            if (inFluid && fluidDensity >= MagmaDensityKgPerM3) flags |= KinematicCollisionFlags.InMagma;
            body.Flags = flags;
            return;
        }

        // --- Authoritative Smooth SDF Slope-Tangent Projection & Coulomb Surface Walking (0B GC) ---
        if (wasGrounded && !inFluid && !malachorFloating && !input.Jump &&
            TryEvaluateSmoothSurfaceAt(world, stratigraphy, p.X, p.Z, p.Y - 0.55f, p.Y + 0.55f, p.Y, out float curSurfY, out Vector3 surfNormal, out float effectiveTraction))
        {
            Aabb curBox = Aabb.FromFeetCenter(p, h);
            bool onDiscreteFloor = p.Y >= curSurfY - 0.05f && SweepDiscrete(world, curBox.Min, curBox.Max, AxisY, -0.05f, out _);
            if (!onDiscreteFloor || curSurfY > p.Y + 0.02f)
            {
                Vector3 desiredHoriz = new(v.X, 0f, v.Z);
                if (desiredHoriz.LengthSquared() < 1e-8f && effectiveTraction > 0f)
                {
                    if (!OverlapsDiscrete(world, Aabb.FromFeetCenter(new Vector3(p.X, curSurfY, p.Z), h), stratigraphy == null) &&
                        !OverlapsSmoothSdfUpperBody(world, stratigraphy, p.X, curSurfY, p.Z, h, height))
                    {
                        p.Y = curSurfY;
                        v.X = 0f;
                        v.Y = 0f;
                        v.Z = 0f;
                        flags |= KinematicCollisionFlags.Grounded;

                        body.Position = p;
                        body.Velocity = v;
                        body.Flags = flags;
                        return;
                    }
                }
                else
                {
                    Vector3 vTangent = ProjectOntoSlopeTangent(in desiredHoriz, in surfNormal, effectiveTraction, DefaultSlopeFrictionMu0);

                    // Steep-cliff Coulomb gravity slip when effective traction approaches zero
                    if (effectiveTraction <= 0f)
                    {
                        Vector3 gravVec = new(0f, -gravity * Dt, 0f);
                        vTangent += gravVec - Vector3.Dot(gravVec, surfNormal) * surfNormal;
                    }

                    float nx = p.X + vTangent.X * Dt;
                    float nz = p.Z + vTangent.Z * Dt;
                    if (TryEvaluateSmoothSurfaceAt(world, stratigraphy, nx, nz, curSurfY - stepHeight, curSurfY + stepHeight, curSurfY, out float nextSurfY, out Vector3 nextNormal, out float nextTraction) &&
                        (nextTraction > 0f || nextSurfY <= curSurfY) &&
                        nextNormal.Y > 0.15f &&
                        !OverlapsDiscrete(world, Aabb.FromFeetCenter(new Vector3(nx, nextSurfY, nz), h), stratigraphy == null) &&
                        !OverlapsDiscrete(world, Aabb.FromFeetCenter(new Vector3(nx, MathF.Max(curSurfY, nextSurfY), nz), h), stratigraphy == null) &&
                        !OverlapsSmoothSdfUpperBody(world, stratigraphy, nx, nextSurfY, nz, h, height, vTangent.X, vTangent.Z))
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
            }
        }

        float prevY = p.Y;

        // --- Y axis (Discrete blockers + Smooth SDF surface/ceiling) ---
        float dy = v.Y * Dt;
        if (dy < 0f)
        {
            Aabb box = Aabb.FromFeetCenter(p, h);
            bool hitDiscreteY = SweepDiscrete(world, box.Min, box.Max, AxisY, dy, out float discreteFace, stratigraphy == null);
            bool hitAllSolidY = Sweep(world, box.Min, box.Max, AxisY, dy, out float allSolidFace);

            float sdfSearchMin = p.Y + dy - Skin;
            float sdfSearchMax = p.Y + (wasGrounded ? 0.35f : 0.05f);
            bool hitSdfY = SmoothVoxelSdfEvaluator.TryFindSurfaceInColumn(
                               world, stratigraphy, p.X, p.Z, sdfSearchMin, sdfSearchMax, p.Y,
                               out float sdfFace, out Vector3 sdfNorm) &&
                           sdfNorm.Y > 0.1f &&
                           HasSolidSupportNearSurface(world, p.X, sdfFace, p.Z);

            if (!hitSdfY && !hitDiscreteY &&
                SmoothVoxelSdfEvaluator.SampleDensity(world, stratigraphy, p.X, p.Y + Skin, p.Z) > SmoothVoxelSdfEvaluator.IsoLevel)
            {
                hitSdfY = SmoothVoxelSdfEvaluator.TryFindSurfaceInColumn(
                              world, stratigraphy, p.X, p.Z, p.Y - 0.5f, p.Y + stepHeight + 0.25f, p.Y,
                              out sdfFace, out sdfNorm) &&
                          sdfNorm.Y > 0.1f &&
                          HasSolidSupportNearSurface(world, p.X, sdfFace, p.Z);
            }

            bool solidAtAllSolidTop = stratigraphy == null || HasSmoothSdfSolidInFootprint(world, stratigraphy, p.X, allSolidFace - 0.15f, p.Z, h);
            float belowSearchSpan = solidAtAllSolidTop ? stepHeight : (stepHeight + 1.0f);
            if (!hitSdfY && hitAllSolidY &&
                (stratigraphy != null || !world.GetVoxel(FloorToInt(p.X), FloorToInt(allSolidFace), FloorToInt(p.Z)).IsSolid) &&
                SmoothVoxelSdfEvaluator.TryFindSurfaceInColumn(
                    world, stratigraphy, p.X, p.Z, allSolidFace - belowSearchSpan, allSolidFace, allSolidFace,
                    out float sdfBelow, out Vector3 normBelow) &&
                normBelow.Y > 0.1f &&
                !OverlapsDiscrete(world, Aabb.FromFeetCenter(new Vector3(p.X, sdfBelow, p.Z), h), stratigraphy == null) &&
                !OverlapsSmoothSdfUpperBody(world, stratigraphy, p.X, sdfBelow, p.Z, h, height))
            {
                hitAllSolidY = false;
            }

            if (hitSdfY && hitAllSolidY &&
                ((allSolidFace - sdfFace > stepHeight && solidAtAllSolidTop) ||
                 allSolidFace - sdfFace > stepHeight + 1.0f ||
                 (stratigraphy == null && world.GetVoxel(FloorToInt(p.X), FloorToInt(allSolidFace), FloorToInt(p.Z)).IsSolid) ||
                 OverlapsSmoothSdfUpperBody(world, stratigraphy, p.X, sdfFace, p.Z, h, height)))
            {
                hitSdfY = false;
            }

            if (!hitSdfY && hitAllSolidY && (!hitDiscreteY || allSolidFace > discreteFace))
            {
                hitDiscreteY = true;
                discreteFace = allSolidFace;
            }

            if (hitDiscreteY || hitSdfY)
            {
                float bestFloor = hitDiscreteY && hitSdfY
                    ? MathF.Max(discreteFace, sdfFace)
                    : (hitDiscreteY ? discreteFace : sdfFace);
                p.Y = bestFloor;
                v.Y = 0f;
                flags |= KinematicCollisionFlags.Grounded;
            }
            else
            {
                p.Y += dy;
            }
        }
        else if (dy > 0f)
        {
            Aabb box = Aabb.FromFeetCenter(p, h);
            bool hitDiscreteCeil = SweepDiscrete(world, box.Min, box.Max, AxisY, dy, out float discreteCeil, stratigraphy == null);
            float bestCeil = hitDiscreteCeil ? discreteCeil : float.MaxValue;

            float headTopNew = p.Y + height + dy;
            SmoothVoxelSdfEvaluator.SampleDensityAndNormal(world, stratigraphy, p.X, headTopNew, p.Z, out float ceilDens, out Vector3 ceilNorm);
            if (ceilDens > SmoothVoxelSdfEvaluator.IsoLevel && ceilNorm.Y < -0.1f)
            {
                float lo = p.Y + height;
                float hi = headTopNew;
                for (int it = 0; it < 5; it++)
                {
                    float mid = 0.5f * (lo + hi);
                    if (SmoothVoxelSdfEvaluator.SampleDensity(world, stratigraphy, p.X, mid, p.Z) > SmoothVoxelSdfEvaluator.IsoLevel)
                    {
                        hi = mid;
                    }
                    else
                    {
                        lo = mid;
                    }
                }
                bestCeil = MathF.Min(bestCeil, lo);
            }

            if (bestCeil < float.MaxValue)
            {
                p.Y = MathF.Max(p.Y, bestCeil - height);
                v.Y = 0f;
                flags |= KinematicCollisionFlags.Ceiling;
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
        if (MoveHorizontalUnified(world, stratigraphy, ref p, h, AxisX, v.X * Dt, canStep, wasGrounded, inFluid, stepHeight, v.Y, ref flags))
        {
            v.X = 0f;
            flags |= KinematicCollisionFlags.WallX;
        }

        // Only allow step-up on Z if X did not already step up this micro-tick
        bool allowStepZ = canStep && (flags & KinematicCollisionFlags.SteppedUp) == 0;

        if (MoveHorizontalUnified(world, stratigraphy, ref p, h, AxisZ, v.Z * Dt, allowStepZ, wasGrounded, inFluid, stepHeight, v.Y, ref flags))
        {
            v.Z = 0f;
            flags |= KinematicCollisionFlags.WallZ;
        }

        // Continuous Smooth SDF manifold settling after horizontal step/fall
        if (!inFluid && !input.Jump && v.Y <= 0f &&
            SmoothVoxelSdfEvaluator.TryFindSurfaceInColumn(
                world, stratigraphy, p.X, p.Z, p.Y - 0.15f, p.Y + 0.15f, p.Y,
                out float landSurfY, out Vector3 landNorm) &&
            landNorm.Y > 0.1f &&
            HasSolidSupportNearSurface(world, p.X, landSurfY, p.Z))
        {
            bool crossedManifold = prevY >= landSurfY - Skin && p.Y <= landSurfY + Skin;
            bool settledOnManifold = (flags & KinematicCollisionFlags.Grounded) != 0 && MathF.Abs(p.Y - landSurfY) <= 0.15f;
            if ((crossedManifold || settledOnManifold) &&
                MathF.Abs(p.Y - landSurfY) <= stepHeight &&
                !OverlapsDiscrete(world, Aabb.FromFeetCenter(new Vector3(p.X, landSurfY, p.Z), h), stratigraphy == null) &&
                !OverlapsSmoothSdfUpperBody(world, stratigraphy, p.X, landSurfY, p.Z, h, height))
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
    /// Horizontal axis move resolving both discrete architectural blockers (with auto step-up up to
    /// <paramref name="stepHeight"/>) and the authoritative Smooth SDF surface/walls/slopes.
    /// Returns true if horizontal motion was blocked.
    /// </summary>
    private static bool MoveHorizontalUnified(
        IVoxelVolume world,
        GeologicalStratigraphyGenerator? stratigraphy,
        ref Vector3 p,
        Vector3 h,
        int axis,
        float d,
        bool canStep,
        bool wasGrounded,
        bool inFluid,
        float stepHeight,
        float velocityY,
        ref KinematicCollisionFlags flags)
    {
        if (d == 0f) return false;

        float oldCoord = Get(p, axis);
        Vector3 startP = p;
        float tx = axis == AxisX ? oldCoord + d : p.X;
        float tz = axis == AxisZ ? oldCoord + d : p.Z;
        bool hasSmoothSupport =
            (SmoothVoxelSdfEvaluator.TryFindSurfaceInColumn(world, stratigraphy, p.X, p.Z, p.Y - stepHeight, p.Y + stepHeight, p.Y, out _, out Vector3 curNorm) && curNorm.Y > 0.25f) ||
            (SmoothVoxelSdfEvaluator.TryFindSurfaceInColumn(world, stratigraphy, tx, tz, p.Y - stepHeight, p.Y + stepHeight, p.Y, out _, out Vector3 targetNorm) && targetNorm.Y > 0.25f);

        bool discreteBlocked = MoveHorizontalDiscrete(world, stratigraphy, ref p, h, axis, d, canStep, stepHeight, discreteOnlySolids: hasSmoothSupport, ref flags);
        float newCoord = Get(p, axis);
        float movedDelta = newCoord - oldCoord;

        if (MathF.Abs(movedDelta) <= 1e-6f)
        {
            return discreteBlocked;
        }

        float height = 2f * h.Y;
        if (TryResolveSmoothHorizontal(world, stratigraphy, ref p, h, height, axis, movedDelta, canStep, wasGrounded, inFluid, stepHeight, velocityY, ref flags))
        {
            return discreteBlocked;
        }

        // Smooth SDF blocked or hit an unclimbable cliff: bisect [oldCoord, newCoord] to stop flush without tunneling.
        float lo = oldCoord;
        float hi = newCoord;
        Vector3 bestP = startP;
        bool climbed = false;
        float bestRise = 0f;

        for (int it = 0; it < 5; it++)
        {
            float mid = 0.5f * (lo + hi);
            Vector3 trial = startP;
            Set(ref trial, axis, mid);
            KinematicCollisionFlags trialFlags = flags;
            if (TryResolveSmoothHorizontal(world, stratigraphy, ref trial, h, height, axis, mid - oldCoord, canStep, wasGrounded, inFluid, stepHeight, velocityY, ref trialFlags))
            {
                lo = mid;
                bestP = trial;
                climbed = (trialFlags & KinematicCollisionFlags.SteppedUp) != 0;
                bestRise = trial.Y - startP.Y;
            }
            else
            {
                hi = mid;
            }
        }

        p = bestP;
        if (climbed && bestRise > 0.35f) flags |= KinematicCollisionFlags.SteppedUp;
        if (bestRise != 0f && velocityY <= 0f) flags |= KinematicCollisionFlags.Grounded;
        return true;
    }

    private static bool TryResolveSmoothHorizontal(
        IVoxelVolume world,
        GeologicalStratigraphyGenerator? stratigraphy,
        ref Vector3 p,
        Vector3 h,
        float height,
        int axis,
        float movedDelta,
        bool canStep,
        bool wasGrounded,
        bool inFluid,
        float stepHeight,
        float velocityY,
        ref KinematicCollisionFlags flags)
    {
        bool hasNextSdf = SmoothVoxelSdfEvaluator.TryFindSurfaceInColumn(
            world, stratigraphy, p.X, p.Z, p.Y - stepHeight, p.Y + stepHeight, p.Y,
            out float nextSurfY, out Vector3 nextNorm) &&
            HasSolidSupportNearSurface(world, p.X, nextSurfY, p.Z);

        float dirX = axis == AxisX ? movedDelta : 0f;
        float dirZ = axis == AxisZ ? movedDelta : 0f;

        if (hasNextSdf && nextSurfY > p.Y)
        {
            float rise = nextSurfY - p.Y;
            if (rise > stepHeight) return false;
            if (!canStep && rise > 0.35f) return false;
            if (nextNorm.Y <= 0.25f)
            {
                if (!canStep) return false;
                // Steep 1m voxel riser on carved/natural terrain: allow step-up if upper body and discrete blockers clear
                if (OverlapsDiscrete(world, Aabb.FromFeetCenter(new Vector3(p.X, nextSurfY, p.Z), h), stratigraphy == null)) return false;
                if (OverlapsSmoothSdfUpperBody(world, stratigraphy, p.X, nextSurfY, p.Z, h, height, dirX, dirZ)) return false;
                p.Y = nextSurfY;
                if (rise > 0.35f) flags |= KinematicCollisionFlags.SteppedUp;
                if (velocityY <= 0f) flags |= KinematicCollisionFlags.Grounded;
                return true;
            }
            if (OverlapsDiscrete(world, Aabb.FromFeetCenter(new Vector3(p.X, nextSurfY, p.Z), h), stratigraphy == null)) return false;
            if (OverlapsSmoothSdfUpperBody(world, stratigraphy, p.X, nextSurfY, p.Z, h, height, dirX, dirZ)) return false;

            p.Y = nextSurfY;
            if (rise > 0.35f) flags |= KinematicCollisionFlags.SteppedUp;
            if (velocityY <= 0f) flags |= KinematicCollisionFlags.Grounded;
            return true;
        }

        if (hasNextSdf && nextSurfY <= p.Y)
        {
            if (OverlapsSmoothSdfUpperBody(world, stratigraphy, p.X, p.Y, p.Z, h, height, dirX, dirZ))
            {
                return false;
            }

            if (wasGrounded && !inFluid && velocityY <= 0f &&
                (p.Y - nextSurfY) <= MathF.Max(0.35f, MathF.Abs(movedDelta) * 1.5f) &&
                !OverlapsDiscrete(world, Aabb.FromFeetCenter(new Vector3(p.X, nextSurfY, p.Z), h), stratigraphy == null))
            {
                p.Y = nextSurfY;
                flags |= KinematicCollisionFlags.Grounded;
            }
            return true;
        }

        // No surface crossing in [p.Y - stepHeight, p.Y + stepHeight]: check for tall Smooth SDF cliffs/walls.
        if (OverlapsSmoothSdfUpperBody(world, stratigraphy, p.X, p.Y, p.Z, h, height, dirX, dirZ) ||
            LeadingFootHitsSmoothSdfWall(world, stratigraphy, p, h, axis, movedDelta))
        {
            return false;
        }

        return true;
    }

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

    private static bool TrySettleOnFeetLayer(IVoxelVolume world, ref Vector3 p, Vector3 h)
    {
        int layer = FloorToInt(p.Y + Skin);
        if (p.Y - layer <= Skin) return false;
        int xMin = FloorToInt(p.X - h.X + Skin), xMax = FloorToInt(p.X + h.X - Skin);
        int zMin = FloorToInt(p.Z - h.Z + Skin), zMax = FloorToInt(p.Z + h.Z - Skin);
        if (!LayerSolid(world, AxisY, layer, AxisX, xMin, xMax, zMin, zMax)) return false;
        var lifted = new Vector3(p.X, layer + 1f, p.Z);
        if (!Overlaps(world, Aabb.FromFeetCenter(lifted, h))) p = lifted;
        return true;
    }

    private static bool MoveHorizontalDiscrete(
        IVoxelVolume world,
        GeologicalStratigraphyGenerator? stratigraphy,
        ref Vector3 p,
        Vector3 h,
        int axis,
        float d,
        bool grounded,
        float stepHeight,
        bool discreteOnlySolids,
        ref KinematicCollisionFlags flags)
    {
        if (d == 0f) return false;

        float ext = axis == AxisX ? h.X : h.Z;
        float pa = Get(p, axis);
        Aabb box = Aabb.FromFeetCenter(p, h);

        bool allowThinSheet = stratigraphy == null;
        if (!SweepCore(world, box.Min, box.Max, axis, d, discreteOnlySolids, allowThinSheet, out float face))
        {
            Set(ref p, axis, pa + d);
            return false;
        }

        float contact = d > 0f ? MathF.Max(pa, face - ext) : MathF.Min(pa, face + ext);

        if (grounded && stepHeight > 0f)
        {
            // Headroom: can the body rise stepHeight in place?
            if (!SweepCore(world, box.Min, box.Max, AxisY, stepHeight, discreteOnlySolids, allowThinSheet, out _) &&
                (!discreteOnlySolids || SmoothVoxelSdfEvaluator.SampleDensity(world, stratigraphy, p.X, p.Y + (2f * h.Y) + stepHeight - Skin, p.Z) <= SmoothVoxelSdfEvaluator.IsoLevel))
            {
                Vector3 raised = p;
                raised.Y += stepHeight;
                Aabb rb = Aabb.FromFeetCenter(raised, h);

                bool raisedBlocked = SweepCore(world, rb.Min, rb.Max, axis, d, discreteOnlySolids, allowThinSheet, out float rFace);
                float target = raisedBlocked
                    ? (d > 0f ? MathF.Max(pa, rFace - ext) : MathF.Min(pa, rFace + ext))
                    : pa + d;

                if (MathF.Abs(target - pa) > MathF.Abs(contact - pa) + Skin)
                {
                    Set(ref raised, axis, target);

                    // Settle back down onto the highest discrete or smooth step top.
                    Aabb sb = Aabb.FromFeetCenter(raised, h);
                    bool hitDisc = SweepCore(world, sb.Min, sb.Max, AxisY, -stepHeight, discreteOnlySolids, allowThinSheet, out float floorFace);
                    float sdfFloor = 0f;
                    bool hitSdf = discreteOnlySolids && SmoothVoxelSdfEvaluator.TryFindSurfaceInColumn(
                        world, stratigraphy, raised.X, raised.Z, raised.Y - stepHeight, raised.Y, raised.Y,
                        out sdfFloor, out Vector3 sdfNorm) && sdfNorm.Y > 0.1f;

                    if (hitDisc && hitSdf)
                    {
                        raised.Y = MathF.Min(raised.Y, MathF.Max(floorFace, sdfFloor));
                    }
                    else if (hitDisc)
                    {
                        raised.Y = MathF.Min(raised.Y, floorFace);
                    }
                    else if (hitSdf)
                    {
                        raised.Y = MathF.Min(raised.Y, sdfFloor);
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

    private static bool Sweep(IVoxelVolume world, Vector3 min, Vector3 max, int axis, float delta, out float face)
        => SweepCore(world, min, max, axis, delta, discreteOnly: false, allowThinSheet: true, out face);

    private static bool SweepDiscrete(IVoxelVolume world, Vector3 min, Vector3 max, int axis, float delta, out float face, bool allowThinSheet = true)
        => SweepCore(world, min, max, axis, delta, discreteOnly: true, allowThinSheet, out face);

    /// <summary>
    /// Swept layer scan along <paramref name="axis"/>. Scans integer voxel layers crossed by the leading
    /// face over displacement <paramref name="delta"/>. Returns true with the blocking face coordinate in
    /// <paramref name="face"/> on the first solid voxel within the perpendicular footprint.
    /// </summary>
    private static bool SweepCore(IVoxelVolume world, Vector3 min, Vector3 max, int axis, float delta, bool discreteOnly, out float face)
        => SweepCore(world, min, max, axis, delta, discreteOnly, allowThinSheet: true, out face);

    private static bool SweepCore(IVoxelVolume world, Vector3 min, Vector3 max, int axis, float delta, bool discreteOnly, bool allowThinSheet, out float face)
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
                if (LayerSolid(world, axis, layer, a1, aStart, aEnd, bStart, bEnd, discreteOnly, allowThinSheet))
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
                if (LayerSolid(world, axis, layer, a1, aStart, aEnd, bStart, bEnd, discreteOnly, allowThinSheet))
                {
                    face = layer + 1;
                    return true;
                }
            }
        }

        return false;
    }

    private static bool LayerSolid(
        IVoxelVolume world, int axis, int layer, int a1, int aStart, int aEnd, int bStart, int bEnd, bool discreteOnly = false, bool allowThinSheet = true)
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
                if (discreteOnly ? IsDiscreteBlockingVoxel(world, x, y, z, allowThinSheet) : world.GetVoxel(x, y, z).IsSolid) return true;
            }
        }
        return false;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static bool IsDiscreteBlockingVoxel(IVoxelVolume world, int x, int y, int z, bool allowThinSheet = true)
    {
        Voxel v = world.GetVoxel(x, y, z);
        if (!v.IsSolid) return false;
        if (GreedyVoxelMesher.IsArchitecturalVoxel(in v)) return true;
        if (!allowThinSheet) return false;
        // Preserve exact 1m AABB collision for isolated 1-voxel-thick non-architectural sheets/floors
        // (which vanish in 27-tap Smooth SDF density).
        return !world.GetVoxel(x, y - 1, z).IsSolid && !world.GetVoxel(x, y + 1, z).IsSolid;
    }

    private static bool OverlapsDiscrete(IVoxelVolume world, in Aabb bounds, bool allowThinSheet = true)
    {
        int x0 = FloorToInt(bounds.Min.X + Skin), x1 = FloorToInt(bounds.Max.X - Skin);
        int y0 = FloorToInt(bounds.Min.Y + Skin), y1 = FloorToInt(bounds.Max.Y - Skin);
        int z0 = FloorToInt(bounds.Min.Z + Skin), z1 = FloorToInt(bounds.Max.Z - Skin);
        for (int y = y0; y <= y1; y++)
            for (int z = z0; z <= z1; z++)
                for (int x = x0; x <= x1; x++)
                    if (IsDiscreteBlockingVoxel(world, x, y, z, allowThinSheet)) return true;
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
    /// The height of the smooth natural terrain surface at (x, z) that a body of these half extents glides on, or false
    /// when blocked or absent (buildings, overhangs, or caverns). Queries <see cref="SmoothVoxelSdfEvaluator"/>.
    /// </summary>
    public static bool TryGetNaturalSurfaceHeight(
        IVoxelVolume world,
        GeologicalStratigraphyGenerator? stratigraphy,
        float x,
        float z,
        Vector3 halfExtents,
        out float surfaceY)
    {
        ArgumentNullException.ThrowIfNull(world);
        if (stratigraphy != null)
        {
            float approxY = stratigraphy.GetContinuousSurfaceElevation(x, z);
            if (TryEvaluateSmoothSurfaceAt(
                    world, stratigraphy, x, z, approxY - 3.0f, approxY + 3.0f, approxY,
                    out surfaceY, out Vector3 normal, out _) &&
                normal.Y > 0.05f &&
                !OverlapsDiscrete(world, Aabb.FromFeetCenter(new Vector3(x, surfaceY, z), halfExtents), allowThinSheet: false) &&
                !OverlapsSmoothSdfUpperBody(world, stratigraphy, x, surfaceY, z, halfExtents, 2f * halfExtents.Y))
            {
                return true;
            }
        }

        surfaceY = 0f;
        return false;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static bool TryEvaluateSmoothSurfaceAt(
        IVoxelVolume world,
        GeologicalStratigraphyGenerator? stratigraphy,
        float x,
        float z,
        float minY,
        float maxY,
        float? preferredY,
        out float surfaceY,
        out Vector3 unitNormal,
        out float effectiveTraction)
    {
        if (SmoothVoxelSdfEvaluator.TryFindSurfaceInColumn(
                world, stratigraphy, x, z, minY, maxY, preferredY,
                out surfaceY, out unitNormal))
        {
            effectiveTraction = EvaluateCoulombSlopeTraction(in unitNormal, DefaultSlopeFrictionMu0);
            return true;
        }

        unitNormal = Vector3.UnitY;
        effectiveTraction = 0f;
        return false;
    }

    private static bool ShouldUseSmoothSdf(
        IVoxelVolume world,
        GeologicalStratigraphyGenerator? stratigraphy,
        Vector3 p,
        float dy,
        float stepHeight)
    {
        if (stratigraphy != null)
        {
            return true;
        }

        float searchMin = dy < 0f ? p.Y + dy - 0.5f : p.Y - 0.55f;
        float searchMax = p.Y + stepHeight + 0.35f;
        if (!SmoothVoxelSdfEvaluator.TryFindSurfaceInColumn(
                world, null, p.X, p.Z, searchMin, searchMax, p.Y,
                out float probeY, out Vector3 probeNorm) ||
            probeNorm.Y <= 0.1f)
        {
            return false;
        }

        return IsSmooth27TapRampAt(world, p.X, probeY, p.Z);
    }

    private static bool IsSmooth27TapRampAt(IVoxelVolume world, float x, float surfaceY, float z)
    {
        int ix = FloorToInt(x);
        int iy = FloorToInt(surfaceY);
        int iz = FloorToInt(z);

        // Reject if architectural voxels or low ceilings/overhangs sit in the immediate 3x3 footprint.
        for (int dz = -1; dz <= 1; dz++)
        {
            for (int dx = -1; dx <= 1; dx++)
            {
                for (int dy = -1; dy <= 2; dy++)
                {
                    Voxel v = world.GetVoxel(ix + dx, iy + dy, iz + dz);
                    if (GreedyVoxelMesher.IsArchitecturalVoxel(in v))
                    {
                        return false;
                    }
                    if (dy >= 2 && v.IsSolid)
                    {
                        return false;
                    }
                }
            }
        }

        // Check X and Z cardinal profiles over [-4..+4]: a genuine 27-tap slope ramp has >= 3 distinct
        // elevation tiers (span >= 2m) with no sheer >= 2m vertical cliff risers.
        return HasGentleMultiTierSlopeAlongAxis(world, ix, iy, iz, alongX: true) ||
               HasGentleMultiTierSlopeAlongAxis(world, ix, iy, iz, alongX: false);
    }

    private static bool HasGentleMultiTierSlopeAlongAxis(IVoxelVolume world, int ix, int iy, int iz, bool alongX)
    {
        int minH = int.MaxValue;
        int maxH = int.MinValue;
        int prevH = int.MinValue;

        for (int k = -4; k <= 4; k++)
        {
            int cx = alongX ? ix + k : ix;
            int cz = alongX ? iz : iz + k;

            int top = int.MinValue;
            for (int y = iy + 4; y >= iy - 4; y--)
            {
                Voxel v = world.GetVoxel(cx, y, cz);
                if (v.IsSolid)
                {
                    if (GreedyVoxelMesher.IsArchitecturalVoxel(in v)) return false;
                    top = y;
                    break;
                }
            }

            if (top == int.MinValue) return false;
            if (prevH != int.MinValue && Math.Abs(top - prevH) > 1) return false;

            prevH = top;
            if (top < minH) minH = top;
            if (top > maxH) maxH = top;
        }

        return (maxH - minH) >= 2;
    }

    /// <summary>
    /// Checks whether the body's torso/head intersects solid Smooth SDF geometry (walls, steep cliffs,
    /// cave ceilings, or overhangs) at candidate feet position (<paramref name="x"/>, <paramref name="surfaceY"/>, <paramref name="z"/>).
    /// When a movement direction is supplied, trailing corners behind the move are ignored so bodies sliding
    /// downhill away from a steep cliff are not pinned by their trailing shoulder.
    /// </summary>
    private static bool OverlapsSmoothSdfUpperBody(
        IVoxelVolume world,
        GeologicalStratigraphyGenerator? stratigraphy,
        float x,
        float surfaceY,
        float z,
        Vector3 halfExtents,
        float height,
        float moveDirX = 0f,
        float moveDirZ = 0f)
    {
        float yLow = surfaceY + MathF.Min(0.55f, height * 0.45f);
        float yMid = surfaceY + height * 0.65f;
        float yHigh = surfaceY + MathF.Max(yLow - surfaceY + 0.05f, height - Skin);

        if ((SmoothVoxelSdfEvaluator.SampleDensity(world, stratigraphy, x, yLow, z) > SmoothVoxelSdfEvaluator.IsoLevel && !IsArchitecturalAirClearance(world, x, yLow, z)) ||
            (SmoothVoxelSdfEvaluator.SampleDensity(world, stratigraphy, x, yMid, z) > SmoothVoxelSdfEvaluator.IsoLevel && !IsArchitecturalAirClearance(world, x, yMid, z)) ||
            (SmoothVoxelSdfEvaluator.SampleDensity(world, stratigraphy, x, yHigh, z) > SmoothVoxelSdfEvaluator.IsoLevel && !IsArchitecturalAirClearance(world, x, yHigh, z)))
        {
            return true;
        }

        if (stratigraphy == null && height > 0.5f)
        {
            int bx = FloorToInt(x);
            int by = FloorToInt(surfaceY + 0.15f);
            int bz = FloorToInt(z);
            if (world.GetVoxel(bx, by, bz).IsSolid && world.GetVoxel(bx, by + 1, bz).IsSolid)
            {
                return true;
            }
        }

        bool hasDir = (moveDirX * moveDirX + moveDirZ * moveDirZ) > 1e-10f;
        float rx = MathF.Max(0f, halfExtents.X - Skin);
        float rz = MathF.Max(0f, halfExtents.Z - Skin);
        for (int sx = -1; sx <= 1; sx += 2)
        {
            float ox = sx * rx;
            float cx = x + ox;
            for (int sz = -1; sz <= 1; sz += 2)
            {
                float oz = sz * rz;
                if (hasDir && (ox * moveDirX + oz * moveDirZ) < -1e-6f)
                {
                    continue;
                }
                float cz = z + oz;
                if (SmoothVoxelSdfEvaluator.SampleDensity(world, stratigraphy, cx, yHigh, cz) > SmoothVoxelSdfEvaluator.IsoLevel &&
                    !IsArchitecturalAirClearance(world, cx, yHigh, cz))
                {
                    return true;
                }
                if (height > 0.8f &&
                    SmoothVoxelSdfEvaluator.SampleDensity(world, stratigraphy, cx, yMid, cz) > SmoothVoxelSdfEvaluator.IsoLevel &&
                    !IsArchitecturalAirClearance(world, cx, yMid, cz))
                {
                    return true;
                }
            }
        }

        return false;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static bool LeadingFootHitsSmoothSdfWall(
        IVoxelVolume world,
        GeologicalStratigraphyGenerator? stratigraphy,
        Vector3 p,
        Vector3 h,
        int axis,
        float movedDelta)
    {
        float sign = movedDelta > 0f ? 1f : -1f;
        float checkX = axis == AxisX ? p.X + sign * h.X * 0.9f : p.X;
        float checkZ = axis == AxisZ ? p.Z + sign * h.Z * 0.9f : p.Z;
        float checkY = p.Y + MathF.Min(0.45f, h.Y);
        return SmoothVoxelSdfEvaluator.SampleDensity(world, stratigraphy, checkX, checkY, checkZ) > SmoothVoxelSdfEvaluator.IsoLevel
            && !IsArchitecturalAirClearance(world, checkX, checkY, checkZ);
    }

    private static bool HasSmoothSdfSolidInFootprint(
        IVoxelVolume world,
        GeologicalStratigraphyGenerator? stratigraphy,
        float x,
        float y,
        float z,
        Vector3 halfExtents)
    {
        if (SmoothVoxelSdfEvaluator.SampleDensity(world, stratigraphy, x, y, z) > SmoothVoxelSdfEvaluator.IsoLevel)
        {
            return true;
        }

        float rx = MathF.Max(0f, halfExtents.X - Skin);
        float rz = MathF.Max(0f, halfExtents.Z - Skin);
        for (int sx = -1; sx <= 1; sx += 2)
        {
            for (int sz = -1; sz <= 1; sz += 2)
            {
                if (SmoothVoxelSdfEvaluator.SampleDensity(world, stratigraphy, x + sx * rx, y, z + sz * rz) > SmoothVoxelSdfEvaluator.IsoLevel)
                {
                    return true;
                }
            }
        }

        return false;
    }

    private static bool HasSolidSupportNearSurface(IVoxelVolume world, float x, float surfY, float z)
    {
        int bx = FloorToInt(x);
        int bz = FloorToInt(z);
        int by = FloorToInt(surfY - 0.05f);
        return world.GetVoxel(bx, by, bz).IsSolid || world.GetVoxel(bx, by - 1, bz).IsSolid;
    }

    private static bool IsArchitecturalAirClearance(IVoxelVolume world, float x, float y, float z)
    {
        int bx = FloorToInt(x);
        int by = FloorToInt(y);
        int bz = FloorToInt(z);
        if (world.GetVoxel(bx, by, bz).IsSolid) return false;
        if (!world.GetVoxel(bx, by + 1, bz).IsSolid) return true;
        return world.GetVoxel(bx + 1, by, bz).IsArchitectural
            || world.GetVoxel(bx - 1, by, bz).IsArchitectural
            || world.GetVoxel(bx, by, bz + 1).IsArchitectural
            || world.GetVoxel(bx, by, bz - 1).IsArchitectural
            || world.GetVoxel(bx, by - 1, bz).IsArchitectural;
    }
}
