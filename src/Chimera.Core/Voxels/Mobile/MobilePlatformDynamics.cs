using System;
using System.Numerics;
using Chimera.Core.Common;
using Chimera.Core.Macro.Materials;

namespace Chimera.Core.Voxels.Mobile;

/// <summary>Results of one <see cref="MobilePlatformDynamics.Step"/> tick.</summary>
[Flags]
public enum MobilePlatformStepFlags : byte
{
    None = 0,
    /// <summary>Terrain stopped the vertical motion of the hull this tick.</summary>
    TerrainContactY = 1 << 0,
    /// <summary>Terrain stopped the X motion of the hull this tick.</summary>
    TerrainContactX = 1 << 1,
    /// <summary>Terrain stopped the Z motion of the hull this tick.</summary>
    TerrainContactZ = 1 << 2,
    /// <summary>Terrain stopped the rotation of the hull this tick.</summary>
    RotationBlocked = 1 << 3,
    /// <summary>At least one buoyancy sample is in a fluid this tick.</summary>
    InFluid = 1 << 4,
}

/// <summary>
/// Free rigid-body step of a <see cref="MobileVoxelPlatform"/> against the world voxels, in fixed 60 Hz ticks.
/// Gravity, Archimedes lift and linear water drag act at the fixed buoyancy sample points of the hull. Terrain
/// collision tests the fixed hull contact points with swept sub-steps, so the hull cannot pass through a cliff.
/// Zero heap allocation.
/// </summary>
public static class MobilePlatformDynamics
{
    private const float Dt = SimulationConstants.FixedMicroDeltaTime;
    // Largest hull travel in one sub-step: half a voxel, so a 1 m wall cannot be skipped (math constant).
    private const float MaxSubstepTravel = 0.5f;
    // Same fluid densities as AabbVoxelCollider (SI, kg/m³).
    private const float WaterDensityKgPerM3 = 1000f;
    private const float MagmaDensityKgPerM3 = 2700f;

    public static MobilePlatformStepFlags Step(MobileVoxelPlatform platform, IVoxelVolume world, in MobilePlatformSettings settings)
    {
        ArgumentNullException.ThrowIfNull(platform);
        ArgumentNullException.ThrowIfNull(world);

        platform.BeginTick();
        var flags = MobilePlatformStepFlags.None;
        float mass = platform.MassKg;
        if (mass <= 0f) return flags;

        float g = settings.GravityMs2;
        Vector3 com = platform.CenterOfMassWorld;
        Vector3 v = platform.LinearVelocity;
        Vector3 w = platform.AngularVelocity;

        Vector3 force = new(0f, -mass * g, 0f);
        Vector3 torque = Vector3.Zero;
        int hullTop = platform.HullTopLocal;
        for (int i = 0; i < platform.BuoyancySampleCount; i++)
        {
            platform.GetBuoyancySample(i, hullTop, out Vector3 local, out float area, out float height);
            if (area <= 0f || height <= 0f) continue;
            Vector3 p = platform.LocalToWorld(local);
            float wet = SubmergedHeight(world, p, height, out float rho);
            if (wet <= 0f) continue;
            flags |= MobilePlatformStepFlags.InFluid;

            float volume = area * wet;
            // Lift acts at the centroid of the wet part of the column (centre of buoyancy), not at its bottom.
            Vector3 r = p + platform.LocalDirectionToWorld(new Vector3(0f, 0.5f * wet, 0f)) - com;
            Vector3 pointVelocity = v + Vector3.Cross(w, r);
            Vector3 f = new Vector3(0f, rho * g * volume, 0f) - pointVelocity * (rho * volume * settings.HullWaterDragPerSecond);
            force += f;
            torque += Vector3.Cross(r, f);
        }

        v += force * (Dt / mass);
        Vector3 torqueLocal = platform.WorldDirectionToLocal(torque);
        Vector3 alphaLocal = Vector3.TransformNormal(torqueLocal, platform.InverseInertiaLocal);
        w += platform.LocalDirectionToWorld(alphaLocal) * Dt;

        // A move is refused only when it raises the number of hull points inside terrain. Points that already overlap
        // (a block placed against the hull, a cave-in, a spawn) do not block a move that keeps or lowers that number.
        int overlap = CountHullOverlaps(platform, world, platform.Position, platform.Orientation);

        // --- Rotation about the centre of mass ---
        float wLen = w.Length();
        if (wLen > 1e-9f)
        {
            Quaternion dq = Quaternion.CreateFromAxisAngle(w / wLen, wLen * Dt);
            Quaternion qNew = Quaternion.Normalize(dq * platform.Orientation);
            Vector3 posNew = com - Vector3.Transform(platform.CenterOfMassLocal, qNew);
            int rotated = CountHullOverlaps(platform, world, posNew, qNew);
            if (rotated > overlap)
            {
                w = Vector3.Zero;
                flags |= MobilePlatformStepFlags.RotationBlocked;
            }
            else
            {
                platform.Orientation = qNew;
                platform.Position = posNew;
                overlap = rotated;
            }
        }

        // --- Translation: swept sub-steps, axis order Y, X, Z (same order as AabbVoxelCollider) ---
        Vector3 d = v * Dt;
        float largest = MathF.Max(MathF.Abs(d.X), MathF.Max(MathF.Abs(d.Y), MathF.Abs(d.Z)));
        int steps = Math.Max(1, (int)MathF.Ceiling(largest / MaxSubstepTravel));
        Vector3 part = d / steps;
        Quaternion q = platform.Orientation;
        Vector3 pos = platform.Position;
        for (int s = 0; s < steps; s++)
        {
            if (part.Y != 0f)
            {
                Vector3 test = pos + new Vector3(0f, part.Y, 0f);
                int c = CountHullOverlaps(platform, world, test, q);
                if (c > overlap) { part.Y = 0f; v.Y = 0f; flags |= MobilePlatformStepFlags.TerrainContactY; }
                else { pos = test; overlap = c; }
            }
            if (part.X != 0f)
            {
                Vector3 test = pos + new Vector3(part.X, 0f, 0f);
                int c = CountHullOverlaps(platform, world, test, q);
                if (c > overlap) { part.X = 0f; v.X = 0f; flags |= MobilePlatformStepFlags.TerrainContactX; }
                else { pos = test; overlap = c; }
            }
            if (part.Z != 0f)
            {
                Vector3 test = pos + new Vector3(0f, 0f, part.Z);
                int c = CountHullOverlaps(platform, world, test, q);
                if (c > overlap) { part.Z = 0f; v.Z = 0f; flags |= MobilePlatformStepFlags.TerrainContactZ; }
                else { pos = test; overlap = c; }
            }
        }

        platform.Position = pos;
        platform.LinearVelocity = v;
        platform.AngularVelocity = w;
        return flags;
    }

    /// <summary>
    /// Returns true when a hull contact point of the platform, at the given pose, is inside a solid world voxel.
    /// </summary>
    public static bool HullOverlapsWorld(MobileVoxelPlatform platform, IVoxelVolume world, Vector3 position, Quaternion orientation)
        => CountHullOverlaps(platform, world, position, orientation) > 0;

    /// <summary>Number of hull contact points of the platform, at the given pose, that are inside solid world voxels.</summary>
    public static int CountHullOverlaps(MobileVoxelPlatform platform, IVoxelVolume world, Vector3 position, Quaternion orientation)
    {
        ArgumentNullException.ThrowIfNull(platform);
        ArgumentNullException.ThrowIfNull(world);
        ReadOnlySpan<Vector3> points = platform.ContactPointsLocal;
        int count = 0;
        for (int i = 0; i < points.Length; i++)
        {
            Vector3 p = position + Vector3.Transform(points[i], orientation);
            if (world.GetVoxel((int)MathF.Floor(p.X), (int)MathF.Floor(p.Y), (int)MathF.Floor(p.Z)).IsSolid) count++;
        }
        return count;
    }

    /// <summary>
    /// Height of fluid in the world column above <paramref name="bottom"/>, inside [bottom, bottom + height], m.
    /// Outputs the density of the densest fluid touched.
    /// </summary>
    public static float SubmergedHeight(IVoxelVolume world, Vector3 bottom, float height, out float fluidDensity)
    {
        int cx = (int)MathF.Floor(bottom.X), cz = (int)MathF.Floor(bottom.Z);
        float y0 = bottom.Y, y1 = bottom.Y + height;
        int first = (int)MathF.Floor(y0), last = (int)MathF.Ceiling(y1) - 1;
        float wet = 0f;
        fluidDensity = 0f;
        for (int y = first; y <= last; y++)
        {
            Voxel vx = world.GetVoxel(cx, y, cz);
            if (!vx.IsFluid) continue;
            float lo = MathF.Max(y0, y), hi = MathF.Min(y1, y + 1f);
            if (hi > lo) wet += hi - lo;
            float rho = vx.Material == MaterialId.LiquidMagma ? MagmaDensityKgPerM3 : WaterDensityKgPerM3;
            if (rho > fluidDensity) fluidDensity = rho;
        }
        return wet;
    }
}
