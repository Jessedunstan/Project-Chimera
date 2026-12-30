using System;
using Chimera.Core.Ecology;
using Chimera.Core.HollowEarthRadial;
using Chimera.Core.Presentation;
using Chimera.Core.Presentation.AssetStudio;
using Chimera.Presentation.Godot.Voxel;
using Godot;
using GColor = Godot.Color;
using GVector2 = Godot.Vector2;
using GVector3 = Godot.Vector3;
using SVector3 = System.Numerics.Vector3;

namespace Chimera.Presentation.Godot.World;

/// <summary>
/// Procedural CW-wound meshes for Radial Hollow Earth (fluid meniscus &amp; far-field cube-sphere cavern shell).
/// </summary>
public partial class MainWorld
{
    private static ArrayMesh BuildProceduralRadialFluidMeniscusCwMesh()
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);

        const int latSegs = 8;
        const int lonSegs = 14;
        const float rx = 0.66f, ry = 0.28f, rz = 0.66f;
        GVector3 invRadii = new(1.0f / (rx * rx), 1.0f / (ry * ry), 1.0f / (rz * rz));

        static void EmitSmoothWaterTri(SurfaceTool s, GVector3 a, GVector3 b, GVector3 c, GVector2 uvA, GVector2 uvB, GVector2 uvC, GVector3 invR)
        {
            GVector3 cross = (b - a).Cross(c - a);
            if (cross.LengthSquared() < 1e-10f) return;
            if (cross.Dot((a + b + c) / 3.0f) > 0.0f)
            {
                (b, c) = (c, b);
                (uvB, uvC) = (uvC, uvB);
            }
            s.SetNormal((a * invR).Normalized()); s.SetUV(uvA); s.AddVertex(a);
            s.SetNormal((b * invR).Normalized()); s.SetUV(uvB); s.AddVertex(b);
            s.SetNormal((c * invR).Normalized()); s.SetUV(uvC); s.AddVertex(c);
        }

        for (int lat = 0; lat < latSegs; lat++)
        {
            float v0 = (float)lat / latSegs;
            float v1 = (float)(lat + 1) / latSegs;
            float t0 = MathF.PI * v0;
            float t1 = MathF.PI * v1;
            for (int lon = 0; lon < lonSegs; lon++)
            {
                float u0 = (float)lon / lonSegs;
                float u1 = (float)(lon + 1) / lonSegs;
                float p0 = 2f * MathF.PI * u0;
                float p1 = 2f * MathF.PI * u1;

                GVector3 a = new(MathF.Sin(t0) * MathF.Cos(p0) * rx, MathF.Cos(t0) * ry, MathF.Sin(t0) * MathF.Sin(p0) * rz);
                GVector3 b = new(MathF.Sin(t1) * MathF.Cos(p0) * rx, MathF.Cos(t1) * ry, MathF.Sin(t1) * MathF.Sin(p0) * rz);
                GVector3 c = new(MathF.Sin(t1) * MathF.Cos(p1) * rx, MathF.Cos(t1) * ry, MathF.Sin(t1) * MathF.Sin(p1) * rz);
                GVector3 d = new(MathF.Sin(t0) * MathF.Cos(p1) * rx, MathF.Cos(t0) * ry, MathF.Sin(t0) * MathF.Sin(p1) * rz);

                EmitSmoothWaterTri(st, a, d, c, new GVector2(u0, v0), new GVector2(u1, v0), new GVector2(u1, v1), invRadii);
                EmitSmoothWaterTri(st, a, c, b, new GVector2(u0, v0), new GVector2(u1, v1), new GVector2(u0, v1), invRadii);
            }
        }

        return st.Commit();
    }

    private static ArrayMesh BuildProceduralRadialInnerCavernShellCwMesh(in HollowSphereConfig config, int faceSegs)
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);

        // Cube-sphere topology (6 uniform faces, zero polar pinching/pinwheels)
        const float shellBiasMeters = 18.0f;
        float stepRad = 1.85f / faceSegs;
        int stride = faceSegs + 1;
        var pts = new GVector3[stride * stride];
        var norms = new GVector3[stride * stride];
        var cols = new GColor[stride * stride];
        var uvs = new GVector2[stride * stride];
        var uv2s = new GVector2[stride * stride];

        ReadOnlySpan<SVector3> faceNormals = [SVector3.UnitX, -SVector3.UnitX, SVector3.UnitY, -SVector3.UnitY, SVector3.UnitZ, -SVector3.UnitZ];
        ReadOnlySpan<SVector3> faceAxisU = [SVector3.UnitZ, -SVector3.UnitZ, SVector3.UnitX, SVector3.UnitX, -SVector3.UnitX, SVector3.UnitX];
        ReadOnlySpan<SVector3> faceAxisV = [SVector3.UnitY, SVector3.UnitY, -SVector3.UnitZ, SVector3.UnitZ, SVector3.UnitY, SVector3.UnitY];

        float waterTableR = config.InnerRadius + 0.35f;
        float rockStartH = MathF.Max(26.0f, config.ReliefAmplitude * 0.55f);
        float snowStartH = MathF.Max(48.0f, config.ReliefAmplitude * 0.88f);

        for (int f = 0; f < 6; f++)
        {
            SVector3 fn = faceNormals[f], fu = faceAxisU[f], fv = faceAxisV[f];
            for (int iy = 0; iy <= faceSegs; iy++)
            {
                float tv = ((2.0f * iy) / faceSegs) - 1.0f;
                for (int ix = 0; ix <= faceSegs; ix++)
                {
                    float tu = ((2.0f * ix) / faceSegs) - 1.0f;
                    SVector3 dir = SVector3.Normalize(fn + (fu * tu) + (fv * tv));
                    SVector3 refAxis = MathF.Abs(dir.Y) < 0.9f ? SVector3.UnitY : SVector3.UnitX;
                    SVector3 t1 = SVector3.Normalize(SVector3.Cross(refAxis, dir));
                    SVector3 t2 = SVector3.Normalize(SVector3.Cross(dir, t1));
                    float localR = HollowSphereGenerator.EvaluateLocalInnerRadius(in config, dir);
                    float rMax = MathF.Max(
                        localR,
                        MathF.Max(
                            MathF.Max(
                                HollowSphereGenerator.EvaluateLocalInnerRadius(in config, SVector3.Normalize(dir + (t1 * stepRad))),
                                HollowSphereGenerator.EvaluateLocalInnerRadius(in config, SVector3.Normalize(dir - (t1 * stepRad)))),
                            MathF.Max(
                                HollowSphereGenerator.EvaluateLocalInnerRadius(in config, SVector3.Normalize(dir + (t2 * stepRad))),
                                HollowSphereGenerator.EvaluateLocalInnerRadius(in config, SVector3.Normalize(dir - (t2 * stepRad))))));
                    float shellR = rMax + shellBiasMeters;
                    int idx = (iy * stride) + ix;
                    pts[idx] = new GVector3(dir.X * shellR, dir.Y * shellR, dir.Z * shellR);

                    SVector3 epsU = SVector3.Normalize(dir + (fu * 0.004f)), epsV = SVector3.Normalize(dir + (fv * 0.004f));
                    SVector3 p0 = dir * localR;
                    SVector3 pU = epsU * HollowSphereGenerator.EvaluateLocalInnerRadius(in config, epsU);
                    SVector3 pV = epsV * HollowSphereGenerator.EvaluateLocalInnerRadius(in config, epsV);
                    SVector3 geomN = SVector3.Cross(pU - p0, pV - p0);
                    if (SVector3.Dot(geomN, -dir) < 0.0f) geomN = -geomN;
                    SVector3 nInward = geomN.LengthSquared() > 1e-8f ? SVector3.Normalize(geomN) : -dir;
                    norms[idx] = new GVector3(nInward.X, nInward.Y, nInward.Z);

                    float inwardH = config.InnerRadius - localR;
                    float slope = 1.0f - Math.Clamp(SVector3.Dot(nInward, -dir), 0.0f, 1.0f);
                    HollowBiomeKind biome = HollowSphereGenerator.EvaluateBiomeAt(in config, dir, out _, out float moist, out _);

                    SVector3 rgb;
                    if (localR > waterTableR)
                    {
                        float subDepth = localR - waterTableR;
                        if (subDepth < 0.85f)
                        {
                            // Organic shoreline foam -> turquoise shallows
                            float foamT = Math.Clamp(subDepth / 0.85f, 0.0f, 1.0f);
                            rgb = SVector3.Lerp(new SVector3(0.62f, 0.86f, 0.88f), new SVector3(0.10f, 0.44f, 0.52f), foamT);
                        }
                        else
                        {
                            float depthT = Math.Clamp((subDepth - 0.85f) / 10.0f, 0.0f, 1.0f);
                            rgb = SVector3.Lerp(new SVector3(0.10f, 0.44f, 0.52f), new SVector3(0.03f, 0.14f, 0.28f), depthT);
                        }
                    }
                    else
                    {
                        rgb = biome switch
                        {
                            HollowBiomeKind.EmeraldJungle => SVector3.Lerp(new SVector3(0.11f, 0.34f, 0.14f), new SVector3(0.22f, 0.48f, 0.18f), moist),
                            HollowBiomeKind.RedwoodHighlands => SVector3.Lerp(new SVector3(0.16f, 0.28f, 0.13f), new SVector3(0.28f, 0.24f, 0.15f), slope),
                            HollowBiomeKind.SunlitMesa => SVector3.Lerp(new SVector3(0.84f, 0.42f, 0.18f), new SVector3(0.68f, 0.24f, 0.10f), slope),
                            HollowBiomeKind.VolcanicBasalt => SVector3.Lerp(new SVector3(0.06f, 0.06f, 0.08f), new SVector3(0.16f, 0.10f, 0.10f), Math.Clamp(inwardH / 90.0f, 0.0f, 1.0f)),
                            HollowBiomeKind.AmethystCrystalGrove => SVector3.Lerp(new SVector3(0.24f, 0.12f, 0.42f), new SVector3(0.48f, 0.20f, 0.68f), moist),
                            _ => new SVector3(0.28f, 0.30f, 0.34f)
                        };

                        // Crisp warm-white coral/quartz coastal beach sand on gentle shelves [-4m..+6m] vs wet-bank on steeper slopes
                        float aboveWater = waterTableR - localR;
                        if (aboveWater >= -1.2f && aboveWater <= 4.2f && slope < 0.42f)
                        {
                            float slopeFade = 1.0f - Math.Clamp((slope - 0.24f) / 0.18f, 0.0f, 1.0f);
                            float elevFade = 1.0f - Math.Clamp((aboveWater - 2.6f) / 1.6f, 0.0f, 1.0f);
                            float lowFade = Math.Clamp((aboveWater + 1.2f) / 1.2f, 0.0f, 1.0f);
                            float wetT = 1.0f - Math.Clamp(Math.Max(0.0f, aboveWater) / 0.90f, 0.0f, 1.0f);
                            SVector3 whiteSand = SVector3.Lerp(
                                new SVector3(0.95f, 0.92f, 0.86f),
                                new SVector3(0.68f, 0.64f, 0.57f),
                                wetT * 0.55f);
                            rgb = SVector3.Lerp(rgb, whiteSand, slopeFade * elevFade * lowFade);
                        }
                        else if (aboveWater < 1.85f && slope < 0.65f)
                        {
                            float bankT = 1.0f - Math.Clamp(aboveWater / 1.85f, 0.0f, 1.0f);
                            SVector3 wetBank = biome == HollowBiomeKind.VolcanicBasalt
                                ? new SVector3(0.08f, 0.08f, 0.10f)
                                : (biome == HollowBiomeKind.SunlitMesa
                                    ? new SVector3(0.46f, 0.18f, 0.08f)
                                    : new SVector3(0.26f, 0.24f, 0.18f));
                            rgb = SVector3.Lerp(rgb, wetBank, bankT * 0.72f);
                        }

                        if (inwardH > rockStartH && biome != HollowBiomeKind.VolcanicBasalt)
                        {
                            float rockT = Math.Clamp((inwardH - rockStartH) / 24.0f, 0.0f, 1.0f);
                            SVector3 rockTarget = biome == HollowBiomeKind.SunlitMesa
                                ? new SVector3(0.46f, 0.24f, 0.13f)
                                : new SVector3(0.26f, 0.28f, 0.31f);
                            rgb = SVector3.Lerp(rgb, rockTarget, rockT);
                        }
                        if (inwardH > snowStartH && biome == HollowBiomeKind.AlpinePeaks && slope < 0.55f)
                        {
                            float snowT = Math.Clamp((inwardH - snowStartH) / 24.0f, 0.0f, 1.0f);
                            rgb = SVector3.Lerp(rgb, new SVector3(0.84f, 0.89f, 0.95f), snowT);
                        }
                        if (slope > 0.38f && (inwardH <= snowStartH || biome != HollowBiomeKind.AlpinePeaks))
                        {
                            SVector3 steepTarget = biome == HollowBiomeKind.SunlitMesa
                                ? new SVector3(0.46f, 0.24f, 0.13f)
                                : new SVector3(0.22f, 0.21f, 0.20f);
                            rgb = SVector3.Lerp(rgb, steepTarget, Math.Clamp((slope - 0.38f) * 1.6f, 0.0f, 0.85f));
                        }
                    }

                    float isWater01 = localR > waterTableR ? 1.0f : 0.0f;
                    float heightAboveSea = waterTableR - localR;
                    cols[idx] = new GColor(rgb.X, rgb.Y, rgb.Z, isWater01);
                    uvs[idx] = new GVector2(heightAboveSea, moist);
                    uv2s[idx] = new GVector2(isWater01, slope);
                }
            }

            for (int iy = 0; iy < faceSegs; iy++)
            {
                for (int ix = 0; ix < faceSegs; ix++)
                {
                    int i00 = (iy * stride) + ix, i10 = i00 + 1, i01 = ((iy + 1) * stride) + ix, i11 = i01 + 1;
                    EmitHollowInwardCwTri(st, pts[i00], pts[i01], pts[i11], norms[i00], norms[i01], norms[i11], cols[i00], cols[i01], cols[i11], uvs[i00], uvs[i01], uvs[i11], uv2s[i00], uv2s[i01], uv2s[i11]);
                    EmitHollowInwardCwTri(st, pts[i00], pts[i11], pts[i10], norms[i00], norms[i11], norms[i10], cols[i00], cols[i11], cols[i10], uvs[i00], uvs[i11], uvs[i10], uv2s[i00], uv2s[i11], uv2s[i10]);
                }
            }
        }
        return st.Commit();
    }

    private static void EmitHollowInwardCwTri(
        SurfaceTool st,
        GVector3 a, GVector3 b, GVector3 c,
        GVector3 nA, GVector3 nB, GVector3 nC,
        GColor colA, GColor colB, GColor colC,
        GVector2 uvA, GVector2 uvB, GVector2 uvC,
        GVector2 uv2A, GVector2 uv2B, GVector2 uv2C)
    {
        GVector3 cross = (b - a).Cross(c - a);
        if (cross.LengthSquared() < 1e-10f) return;

        // Visible front normal points inward (-outwardDir); Godot CW winding requires cross . outwardDir > 0.
        GVector3 outwardDir = (a + b + c) / 3.0f;
        if (cross.Dot(outwardDir) < 0.0f)
        {
            (b, c) = (c, b);
            (nB, nC) = (nC, nB);
            (colB, colC) = (colC, colB);
            (uvB, uvC) = (uvC, uvB);
            (uv2B, uv2C) = (uv2C, uv2B);
        }

        st.SetNormal(nA); st.SetColor(colA); st.SetUV(uvA); st.SetUV2(uv2A); st.AddVertex(a);
        st.SetNormal(nB); st.SetColor(colB); st.SetUV(uvB); st.SetUV2(uv2B); st.AddVertex(b);
        st.SetNormal(nC); st.SetColor(colC); st.SetUV(uvC); st.SetUV2(uv2C); st.AddVertex(c);
    }

    private static ArrayMesh BuildCraggyOverhangShelfMesh()
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);

        // 22 overlapping stepped micro-voxel basalt pillars & ledges with a carved front spillway notch
        ReadOnlySpan<(float x, float z, float hx, float hz, float topY, float botY, float yaw, float taper, float shade)> pillars = stackalloc[]
        {
            // Rear & core tall basalt spine (rising behind the waterfall crest)
            ( 0.00f, -0.78f, 0.36f, 0.34f,  0.15f, -1.04f, 0.04f, 0.94f, 0.72f),
            (-0.34f, -0.68f, 0.28f, 0.28f,  0.12f, -1.04f, 0.52f, 0.92f, 0.54f),
            ( 0.34f, -0.70f, 0.28f, 0.28f,  0.13f, -1.04f,-0.48f, 0.92f, 0.62f),
            (-0.18f, -1.06f, 0.32f, 0.30f,  0.07f, -1.05f, 0.78f, 0.90f, 0.38f),
            ( 0.22f, -1.08f, 0.32f, 0.30f,  0.09f, -1.05f, 0.22f, 0.90f, 0.45f),
            ( 0.00f, -0.44f, 0.34f, 0.26f,  0.05f, -1.04f, 0.78f, 0.95f, 0.68f),
            (-0.62f, -0.84f, 0.26f, 0.26f,  0.02f, -1.05f,-0.32f, 0.89f, 0.30f),
            ( 0.64f, -0.82f, 0.26f, 0.26f,  0.04f, -1.05f, 0.36f, 0.89f, 0.42f),

            // Left & right flanking cliff buttresses framing the spillway notch
            (-0.48f, -0.22f, 0.22f, 0.24f,  0.10f, -1.04f, 0.28f, 0.93f, 0.84f),
            ( 0.48f, -0.20f, 0.22f, 0.24f,  0.11f, -1.04f,-0.26f, 0.93f, 0.88f),
            (-0.56f,  0.10f, 0.20f, 0.20f,  0.04f, -1.04f, 0.78f, 0.91f, 0.96f),
            ( 0.56f,  0.12f, 0.20f, 0.20f,  0.05f, -1.04f,-0.74f, 0.91f, 0.92f),
            (-0.78f, -0.42f, 0.24f, 0.24f, -0.08f, -1.05f, 0.48f, 0.90f, 0.58f),
            ( 0.78f, -0.40f, 0.24f, 0.24f, -0.06f, -1.05f,-0.44f, 0.90f, 0.64f),
            (-0.86f, -0.02f, 0.22f, 0.22f, -0.28f, -1.05f, 0.14f, 0.88f, 0.48f),
            ( 0.86f,  0.00f, 0.22f, 0.22f, -0.24f, -1.05f,-0.16f, 0.88f, 0.52f),

            // Carved front spillway notch & cascading stepped basalt ledges under the drop
            ( 0.00f, -0.06f, 0.31f, 0.23f, -0.02f, -1.04f, 0.00f, 0.96f, 0.76f),
            ( 0.00f,  0.16f, 0.29f, 0.20f, -0.34f, -1.04f, 0.08f, 0.94f, 0.82f),
            ( 0.00f,  0.34f, 0.44f, 0.32f, -0.58f, -1.12f,-0.06f, 0.92f, 0.66f),

            // Broad grounded talus/skirt footings anchoring the cliff base and cradling the plunge basin
            (-0.46f,  0.28f, 0.38f, 0.32f, -0.57f, -1.12f, 0.32f, 0.90f, 0.42f),
            ( 0.46f,  0.30f, 0.38f, 0.32f, -0.56f, -1.12f,-0.30f, 0.90f, 0.46f),
            ( 0.00f,  0.48f, 0.48f, 0.28f, -0.60f, -1.12f, 0.00f, 0.92f, 0.38f),
            ( 0.00f, -1.32f, 0.56f, 0.28f, -0.42f, -1.10f, 0.02f, 0.86f, 0.24f)
        };

        for (int i = 0; i < pillars.Length; i++)
        {
            var p = pillars[i];
            float hy = (p.topY - p.botY) * 0.5f;
            float cy = (p.topY + p.botY) * 0.5f;
            GColor botCol = new(0.06f + 0.03f * p.shade, 0.07f + 0.03f * p.shade, 0.09f + 0.03f * p.shade, 1.0f);
            GColor topCol = new(0.10f + 0.06f * p.shade, 0.11f + 0.07f * p.shade, 0.13f + 0.08f * p.shade, 1.0f);
            EmitFacetedBoxCw(st, new GVector3(p.x, cy, p.z), new GVector3(p.hx, hy, p.hz), p.yaw, pitch: 0.0f, botCol, topCol, topTaper: p.taper);
        }

        return st.Commit();
    }

    private static ArrayMesh BuildPlungePoolDiscMesh(Material plungeMat, Material rockRimMat)
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);
        const int rings = 5;
        const int segs = 20;
        const float waterMaxR = 0.92f;
        for (int ir = 0; ir < rings; ir++)
        {
            float r0 = waterMaxR * ir / rings;
            float r1 = waterMaxR * (ir + 1) / rings;
            float y0 = -0.02f + 0.03f * (1.0f - r0 * r0);
            float y1 = -0.02f + 0.03f * (1.0f - r1 * r1);
            for (int iseg = 0; iseg < segs; iseg++)
            {
                float a0 = TwoPiTrees * iseg / segs;
                float a1 = TwoPiTrees * (iseg + 1) / segs;
                float c0 = MathF.Cos(a0), s0 = MathF.Sin(a0);
                float c1 = MathF.Cos(a1), s1 = MathF.Sin(a1);
                GVector3 v00 = new(r0 * c0, y0, r0 * s0);
                GVector3 v01 = new(r0 * c1, y0, r0 * s1);
                GVector3 v11 = new(r1 * c1, y1, r1 * s1);
                GVector3 v10 = new(r1 * c0, y1, r1 * s0);
                GVector2 uv00 = new(0.5f + 0.5f * v00.X, 0.5f + 0.5f * v00.Z);
                GVector2 uv01 = new(0.5f + 0.5f * v01.X, 0.5f + 0.5f * v01.Z);
                GVector2 uv11 = new(0.5f + 0.5f * v11.X, 0.5f + 0.5f * v11.Z);
                GVector2 uv10 = new(0.5f + 0.5f * v10.X, 0.5f + 0.5f * v10.Z);
                if (ir > 0)
                {
                    EmitTriCwUv(st, v00, v01, v11, GVector3.Up, GVector3.Up, GVector3.Up, Colors.White, Colors.White, Colors.White, uv00, uv01, uv11);
                }
                EmitTriCwUv(st, v00, v11, v10, GVector3.Up, GVector3.Up, GVector3.Up, Colors.White, Colors.White, Colors.White, uv00, uv11, uv10);
            }
        }
        st.SetMaterial(plungeMat);
        ArrayMesh mesh = st.Commit();

        // Surface 1: 16 flat, grounded, contiguously overlapping basalt boulders (r = 0.89..0.97) enclosing the recessed water disc
        st.Clear();
        st.Begin(Mesh.PrimitiveType.Triangles);
        const int rimCount = 16;
        for (int i = 0; i < rimCount; i++)
        {
            float h0 = MathF.Sin(i * 19.31f + 2.71f) * 43758.5453f;
            float r0 = h0 - MathF.Floor(h0);
            float h1 = MathF.Sin(i * 73.17f + 5.13f) * 28411.317f;
            float r1 = h1 - MathF.Floor(h1);
            float a = TwoPiTrees * i / rimCount + (r0 - 0.5f) * 0.06f;
            float rad = 0.89f + r1 * 0.08f;
            float outFlow = MathF.Max(0.0f, MathF.Sin(a));
            float topY = (0.20f + r0 * 0.24f) * (1.0f - 0.28f * outFlow) + ((i & 1) == 0 ? 0.08f : 0.0f);
            float botY = -2.20f - r1 * 0.30f;
            float hy = (topY - botY) * 0.5f;
            float cy = (topY + botY) * 0.5f;
            GVector3 bCenter = new(MathF.Cos(a) * rad, cy, MathF.Sin(a) * rad);
            GColor botCol = new(0.06f + r0 * 0.03f, 0.07f + r0 * 0.03f, 0.09f + r0 * 0.04f, 1.0f);
            GColor topCol = new(0.11f + r1 * 0.05f, 0.13f + r1 * 0.05f, 0.15f + r1 * 0.06f, 1.0f);
            EmitFacetedBoxCw(st, bCenter, new GVector3(0.195f + r0 * 0.040f, hy, 0.235f + r1 * 0.035f), yaw: -a + (r1 - 0.5f) * 0.22f, pitch: (r0 - 0.5f) * 0.04f, botCol, topCol, topTaper: 0.86f + r0 * 0.08f);
        }
        st.SetMaterial(rockRimMat);
        return st.Commit(mesh);
    }

    private static ShaderMaterial CreateRadialFarShellShaderMaterial(in HollowSphereConfig config)
    {
        SVector3 c = config.SphereCenter;
        var farShader = new Shader
        {
            Code = """
                shader_type spatial;
                render_mode depth_draw_opaque, cull_back, diffuse_burley, specular_schlick_ggx;
                uniform vec3 u_sphere_center = vec3(0.0);
                uniform vec3 u_player_pos = vec3(0.0);
                uniform float u_inner_hole_radius = 104.0;
                uniform float u_inner_radius = 5000.0;
                uniform vec3 u_biome_tint = vec3(0.14, 0.38, 0.16);
                uniform float u_biome_tint_strength = 0.0;
                varying vec3 v_world_pos;
                varying vec3 v_local_pos;
                varying vec3 v_world_normal;
                varying vec2 v_uv;
                varying vec2 v_uv2;
                float fh3(vec3 p) { p = fract(p * vec3(0.1031, 0.1030, 0.0973)); p += dot(p, p.yxz + 33.33); return fract((p.x + p.y) * p.z); }
                float fn3(vec3 p) {
                    vec3 i = floor(p); vec3 f = fract(p); f = f * f * (3.0 - 2.0 * f);
                    return mix(mix(mix(fh3(i), fh3(i + vec3(1,0,0)), f.x), mix(fh3(i + vec3(0,1,0)), fh3(i + vec3(1,1,0)), f.x), f.y),
                               mix(mix(fh3(i + vec3(0,0,1)), fh3(i + vec3(1,0,1)), f.x), mix(fh3(i + vec3(0,1,1)), fh3(i + vec3(1,1,1)), f.x), f.y), f.z);
                }
                vec4 fn3_grad(vec3 p) {
                    vec3 i = floor(p);
                    vec3 f = fract(p);
                    vec3 u = f * f * (3.0 - 2.0 * f);
                    vec3 du = 6.0 * f * (1.0 - f);
                    float a = fh3(i);
                    float b = fh3(i + vec3(1.0, 0.0, 0.0));
                    float c = fh3(i + vec3(0.0, 1.0, 0.0));
                    float d = fh3(i + vec3(1.0, 1.0, 0.0));
                    float e = fh3(i + vec3(0.0, 0.0, 1.0));
                    float g = fh3(i + vec3(1.0, 0.0, 1.0));
                    float h = fh3(i + vec3(0.0, 1.0, 1.0));
                    float k = fh3(i + vec3(1.0, 1.0, 1.0));
                    float k1 = b - a;
                    float k2 = c - a;
                    float k3 = e - a;
                    float k4 = a - b - c + d;
                    float k5 = a - c - e + h;
                    float k6 = a - b - e + g;
                    float k7 = -a + b + c - d + e - g - h + k;
                    float val = a + k1 * u.x + k2 * u.y + k3 * u.z + k4 * u.x * u.y + k5 * u.y * u.z + k6 * u.z * u.x + k7 * u.x * u.y * u.z;
                    vec3 grad = du * vec3(
                        k1 + k4 * u.y + k6 * u.z + k7 * u.y * u.z,
                        k2 + k5 * u.z + k4 * u.x + k7 * u.z * u.x,
                        k3 + k6 * u.x + k5 * u.y + k7 * u.x * u.y
                    );
                    return vec4(val, grad);
                }
                void vertex() {
                    v_local_pos = VERTEX; v_world_pos = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
                    v_world_normal = normalize((MODEL_MATRIX * vec4(NORMAL, 0.0)).xyz);
                    v_uv = UV;
                    v_uv2 = UV2;
                }
                void fragment() {
                    float view_dist = distance(v_world_pos, u_player_pos);
                    if (view_dist < u_inner_hole_radius) discard;

                    vec3 radial_up = normalize(u_sphere_center - v_world_pos);
                    vec3 w_n = normalize(v_world_normal);
                    // Water flag encoded in vertex COLOR.a and UV2.x (never from biased v_world_pos!)
                    float is_water = max(step(0.5, COLOR.a), step(0.5, v_uv2.x));

                    // Orthogonal tangent frame on sphere for two-scale normal perturbation
                    vec3 up_ref = abs(radial_up.y) < 0.9 ? vec3(0.0, 1.0, 0.0) : vec3(1.0, 0.0, 0.0);
                    vec3 t1 = normalize(cross(up_ref, radial_up));
                    vec3 t2 = cross(radial_up, t1);

                    // 4-octave multi-scale procedural rock/cliff/canopy relief normals (zero plastic sheen)
                    float macro_scale = u_inner_radius >= 1500.0 ? 0.0024 : 0.0085;
                    float detail_scale = u_inner_radius >= 1500.0 ? 0.015 : 0.042;
                    vec3 p_macro = v_world_pos * macro_scale;
                    float m0 = fn3(p_macro);
                    float mx = fn3(p_macro + t1 * 0.35);
                    float mz = fn3(p_macro + t2 * 0.35);

                    vec3 p_detail = v_world_pos * detail_scale + radial_up * (m0 * 1.8);
                    float d0 = fn3(p_detail);
                    float dx = fn3(p_detail + t1 * 0.35);
                    float dz = fn3(p_detail + t2 * 0.35);

                    float fbm2 = m0 * 0.64 + d0 * 0.36;
                    vec4 r1 = fn3_grad(v_world_pos * 0.018);
                    vec4 r2 = fn3_grad(v_world_pos * 0.075);
                    float micro_lod = 1.0 - smoothstep(140.0, 950.0, view_dist);
                    float fine_lod = 1.0 - smoothstep(65.0, 340.0, view_dist);
                    vec4 r3 = micro_lod > 0.005 ? fn3_grad(v_world_pos * 0.32) : vec4(0.5, 0.0, 0.0, 0.0);
                    vec4 r4 = fine_lod > 0.005 ? fn3_grad(v_world_pos * 1.15) : vec4(0.5, 0.0, 0.0, 0.0);
                    float rock_f1 = r1.x;
                    float rock_f2 = r2.x;
                    float rock_f3 = r3.x;
                    float rock_f4 = r4.x;
                    vec3 grad_f1 = r1.yzw * 0.018;
                    vec3 grad_f2 = r2.yzw * 0.075;
                    vec3 grad_f3 = r3.yzw * (0.32 * micro_lod);
                    vec3 grad_f4 = r4.yzw * (1.15 * fine_lod);
                    float height_above_sea = v_uv.x;
                    float strata_phase = height_above_sea * 0.28 + rock_f1 * 4.2 + rock_f2 * 1.4 + rock_f3 * 0.45;
                    float strata_band = 0.5 + 0.5 * sin(strata_phase);
                    float strata_deriv = 0.5 * cos(strata_phase);
                    vec3 grad_strata = strata_deriv * (0.28 * radial_up + 4.2 * grad_f1 + 1.4 * grad_f2 + 0.45 * grad_f3);
                    float ridge_crag = 1.0 - abs(rock_f2 * 2.0 - 1.0);
                    float canopy_tuft = mix(0.78, 1.14, rock_f3 * 0.60 + rock_f4 * 0.40);
                    float rock_mod = mix(0.72, 1.10, rock_f1 * 0.36 + rock_f2 * 0.28 + strata_band * 0.20 + ridge_crag * 0.16) * canopy_tuft;

                    float frac_sign = (rock_f2 - 0.5) / sqrt((rock_f2 - 0.5) * (rock_f2 - 0.5) + 0.015);
                    vec3 rock_grad = grad_f1 * 12.0 + grad_f2 * 5.2 + grad_f3 * 1.65 + grad_f4 * 0.45 + grad_strata * 2.6 + (frac_sign * grad_f2 * 3.2);
                    vec3 rock_pert_world = (rock_grad - w_n * dot(w_n, rock_grad)) * (1.0 - is_water);
                    vec3 macro_pert_world = (t1 * ((m0 - mx) * 1.25 + (d0 - dx) * 0.60) + t2 * ((m0 - mz) * 1.25 + (d0 - dz) * 0.60)) * (1.0 - is_water * 0.88);
                    vec3 pert_world = macro_pert_world - rock_pert_world;
                    float pert_len = length(pert_world);
                    if (pert_len > 0.92) pert_world *= (0.92 / pert_len);
                    vec3 n_world_pert = normalize(w_n + pert_world);
                    NORMAL = normalize((VIEW_MATRIX * vec4(n_world_pert, 0.0)).xyz);

                    vec3 c_raw = COLOR.rgb;
                    float shore_slope = v_uv2.y;
                    float is_far_white_color = smoothstep(0.76, 0.88, c_raw.r) * smoothstep(0.73, 0.85, c_raw.g) * smoothstep(0.02, 0.055, c_raw.r - c_raw.b);
                    float far_shore_band = (1.0 - is_water) * smoothstep(-0.15, 0.25, height_above_sea) * (1.0 - smoothstep(2.6, 4.2, height_above_sea)) * (1.0 - smoothstep(0.24, 0.42, shore_slope));
                    float far_white_sand_w = clamp(max(is_far_white_color * (1.0 - is_water), far_shore_band), 0.0, 1.0);

                    vec3 far_wind_dir = normalize(t1 * 0.82 + t2 * 0.57);
                    vec3 far_cross_dir = cross(radial_up, far_wind_dir);
                    float far_rip_phase = dot(v_world_pos, far_wind_dir) * 1.45 + rock_f1 * 3.8 + rock_f2 * 1.2 + dot(v_world_pos, far_cross_dir) * 0.25;
                    float far_rip_wave = sin(far_rip_phase) + 0.30 * sin(2.0 * far_rip_phase - 0.55);
                    if (far_white_sand_w > 0.01) {
                        vec3 far_rip_grad = (cos(far_rip_phase) + 0.60 * cos(2.0 * far_rip_phase - 0.55))
                                          * (1.45 * far_wind_dir + 0.25 * far_cross_dir + grad_f1 * 3.8 + grad_f2 * 1.2)
                                          * (0.28 + 0.72 * micro_lod);
                        vec3 far_sand_micro = grad_f3 * 0.45 + grad_f4 * 0.35;
                        vec3 sand_pert_world = ((far_rip_grad - w_n * dot(w_n, far_rip_grad)) * 0.32)
                                             + ((far_sand_micro - w_n * dot(w_n, far_sand_micro)) * 0.35);
                        pert_world = mix(pert_world, sand_pert_world, far_white_sand_w);
                        n_world_pert = normalize(w_n + pert_world);
                        NORMAL = normalize((VIEW_MATRIX * vec4(n_world_pert, 0.0)).xyz);
                    }

                    // Analytic drifting cloud-shadow mottling projected radially from Dragon Sun
                    vec3 c_dir = normalize(v_world_pos - u_sphere_center);
                    float cs1 = sin(c_dir.x * 11.0 + c_dir.z * 7.0 + TIME * 0.015) * cos(c_dir.y * 9.0 - c_dir.x * 5.0 - TIME * 0.010);
                    float cs2 = sin(c_dir.z * 19.0 - c_dir.y * 13.0 + TIME * 0.022) * cos(c_dir.x * 17.0 + c_dir.y * 11.0);
                    float cloud_shadow = mix(0.64, 1.0, smoothstep(-0.35, 0.45, cs1 * 0.65 + cs2 * 0.35));

                    float c_max = max(c_raw.r, max(c_raw.g, c_raw.b));
                    float far_amethyst_w = (1.0 - is_water) * smoothstep(1.08, 1.35, c_raw.b / max(c_raw.r, 0.02)) * smoothstep(1.35, 1.95, c_raw.b / max(c_raw.g, 0.02));
                    float far_mesa_w = (1.0 - is_water) * smoothstep(0.32, 0.54, c_raw.r) * smoothstep(1.20, 1.65, c_raw.r / max(c_raw.g, 0.02)) * smoothstep(1.30, 1.95, c_raw.g / max(c_raw.b, 0.02));
                    float is_mesa_tint = smoothstep(0.30, 0.50, u_biome_tint.r) * smoothstep(1.35, 2.10, u_biome_tint.r / max(u_biome_tint.g, 0.02));
                    float near_biome_w = (1.0 - is_water) * (1.0 - smoothstep(140.0, 520.0, view_dist));
                    far_mesa_w = clamp(max(far_mesa_w, is_mesa_tint * near_biome_w * clamp(u_biome_tint_strength * 2.5, 0.0, 1.0)), 0.0, 1.0);
                    float far_volcanic_w = (1.0 - is_water) * (1.0 - smoothstep(0.18, 0.28, c_max)) * (1.0 - far_amethyst_w) * (1.0 - far_mesa_w);
                    float far_jungle_w = clamp(1.0 - far_mesa_w - far_volcanic_w - far_amethyst_w, 0.0, 1.0);

                    vec3 mesa_canyon_col = mix(vec3(0.44, 0.19, 0.08), vec3(0.72, 0.34, 0.14), strata_band);
                    vec3 far_base_col = mix(c_raw, mesa_canyon_col, far_mesa_w * 0.72);
                    if (is_water < 0.5 && u_biome_tint_strength > 0.01) {
                        far_base_col = mix(far_base_col, u_biome_tint, near_biome_w * u_biome_tint_strength * (1.0 - far_white_sand_w));
                    }
                    float slope_dot = clamp(dot(n_world_pert, radial_up), 0.0, 1.0);
                    float sun_shade = clamp((0.62 + 0.34 * slope_dot + (fbm2 - 0.5) * 0.24 + (rock_f2 - 0.5) * 0.14) * cloud_shadow, 0.24, 0.98);
                    float cliff_strata = mix(1.0, 0.78 + 0.28 * strata_band, (1.0 - slope_dot) * (1.0 - is_water));
                    float water_ripple = clamp(0.90 + 0.10 * sin(v_world_pos.x * 0.03 + v_world_pos.z * 0.03 + m0 * 4.0), 0.76, 0.98);
                    vec3 lit_col = clamp(far_base_col * mix(rock_mod * cliff_strata * sun_shade, water_ripple * mix(0.82, 1.0, cloud_shadow), is_water), 0.0, 1.0);
                    float rock_strata_albedo = clamp(mix(0.78, 1.10, strata_band * 0.6 + rock_f2 * 0.4) * mix(0.88, 1.04, rock_f1), 0.72, 1.10);
                    lit_col = clamp(lit_col * mix(rock_strata_albedo, 1.0, is_water), 0.0, 1.0);
                    float far_sand_wet = 1.0 - smoothstep(0.0, 0.95, max(0.0, height_above_sea));
                    if (far_white_sand_w > 0.01) {
                        vec3 far_sand_col = vec3(0.95, 0.92, 0.86) * (0.91 + clamp(far_rip_wave * 0.06, -0.06, 0.07) + (rock_f4 - 0.5) * 0.05 * fine_lod);
                        far_sand_col *= mix(1.0, 0.66, far_sand_wet);
                        float far_sand_shade = clamp((0.72 + 0.28 * slope_dot) * cloud_shadow, 0.34, 1.0);
                        lit_col = mix(lit_col, clamp(far_sand_col * far_sand_shade, 0.0, 1.0), far_white_sand_w);
                    }

                    // Biome-aware distant atmospheric perspective + Henyey-Greenstein Mie sun-scatter
                    float dist_scale = max(420.0, u_inner_radius);
                    float basin_mist = exp(-max(0.0, height_above_sea) * 0.055) * smoothstep(80.0, dist_scale * 0.32, view_dist) * 0.42;
                    float aerial_fog = (1.0 - exp(-max(0.0, view_dist - 100.0) / (dist_scale * 1.45))) * 0.62;
                    float total_fog = clamp(max(aerial_fog, basin_mist + aerial_fog * 0.30), 0.0, 0.68);

                    vec3 view_dir = normalize(v_world_pos - u_player_pos);
                    vec3 sun_dir_player = normalize(u_sphere_center - u_player_pos);
                    float cos_theta = dot(view_dir, sun_dir_player);
                    float g = 0.62;
                    float hg = (1.0 - g * g) / (4.0 * 3.14159265 * pow(max(0.05, 1.0 + g * g - 2.0 * g * cos_theta), 1.5));
                    float mie = clamp(hg * 0.28, 0.0, 0.35);

                    vec3 jungle_haze = mix(vec3(0.06, 0.28, 0.28), vec3(0.14, 0.40, 0.36), mie * 0.65);
                    vec3 mesa_haze = mix(vec3(0.54, 0.34, 0.19), vec3(0.76, 0.52, 0.28), mie * 0.75);
                    vec3 volcanic_haze = mix(vec3(0.07, 0.07, 0.09), vec3(0.16, 0.12, 0.13), mie * 0.50);
                    vec3 amethyst_haze = mix(vec3(0.12, 0.08, 0.24), vec3(0.24, 0.15, 0.42), mie * 0.60);

                    vec3 biome_aerial_col = (jungle_haze * far_jungle_w)
                                          + (mesa_haze * far_mesa_w)
                                          + (volcanic_haze * far_volcanic_w)
                                          + (amethyst_haze * far_amethyst_w);
                    vec3 humid_basin_col = vec3(0.05, 0.26, 0.27);
                    vec3 valley_haze_col = mix(humid_basin_col, biome_aerial_col, clamp(far_volcanic_w * 0.75 + far_amethyst_w * 0.65 + far_mesa_w * 0.35, 0.0, 1.0));
                    vec3 fog_col = clamp(mix(biome_aerial_col, valley_haze_col, clamp(basin_mist * 1.35, 0.0, 0.85)), 0.0, 1.0);

                    vec3 ridge_tint = mix(biome_aerial_col * 1.35 + vec3(0.08), vec3(0.86, 0.64, 0.36), far_mesa_w);
                    float ridge_glow = clamp(smoothstep(24.0, 72.0, height_above_sea) * smoothstep(0.40, 0.88, slope_dot) * (0.04 + 0.12 * mie) * cloud_shadow, 0.0, 0.14);
                    float matte_rough = mix(0.95, 0.85, rock_f2 * 0.55 + rock_f3 * 0.45);
                    matte_rough = mix(matte_rough, mix(0.76, 0.24, far_sand_wet), far_white_sand_w);
                    ALBEDO = clamp(mix(lit_col, fog_col, total_fog), 0.0, 1.0);
                    EMISSION = clamp((fog_col * total_fog * 0.10) + (ridge_tint * ridge_glow), 0.0, 0.28);
                    float far_water_damp = smoothstep(180.0, 1400.0, view_dist);
                    ROUGHNESS = mix(matte_rough, mix(0.18, 0.58, far_water_damp), is_water);
                    METALLIC = 0.0;
                    SPECULAR = mix(mix(0.12, mix(0.28, 0.52, far_sand_wet), far_white_sand_w), mix(0.55, 0.18, far_water_damp), is_water);
                }
                """
        };
        var mat = new ShaderMaterial { Shader = farShader };
        mat.SetShaderParameter("u_sphere_center", new GVector3(c.X, c.Y, c.Z));
        mat.SetShaderParameter("u_inner_hole_radius", RadialFarShellHoleRadiusMeters);
        mat.SetShaderParameter("u_inner_radius", config.InnerRadius);
        mat.SetShaderParameter("u_biome_tint", new GVector3(0.14f, 0.38f, 0.16f));
        mat.SetShaderParameter("u_biome_tint_strength", 0.0f);
        return mat;
    }

    private static ArrayMesh BuildCwHorizonSilhouetteCardMesh()
    {
        // Lightweight 18-triangle 3-plane 60-degree star spire/canopy silhouette (never vanishes edge-on)
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);

        GColor trunkCol = new(0.36f, 0.30f, 0.26f, 1.0f);
        GColor skirtCol = new(0.72f, 0.78f, 0.74f, 1.0f);
        GColor crownCol = new(0.96f, 1.00f, 0.94f, 1.0f);

        const float SixtyDegRad = MathF.PI / 3.0f;
        for (int p = 0; p < 3; p++)
        {
            float angle = p * SixtyDegRad;
            float cosA = MathF.Cos(angle);
            float sinA = MathF.Sin(angle);
            GVector3 axis = new(cosA, 0.0f, sinA);
            GVector3 n = new(-sinA, 0.0f, cosA);
            float hwTrunk = 0.12f;
            float hwSkirt = 0.56f;
            float hwUpper = 0.38f;

            GVector3 bL = -axis * hwTrunk;
            GVector3 bR = axis * hwTrunk;
            GVector3 mL = -axis * (hwTrunk * 0.85f) + GVector3.Up * 0.32f;
            GVector3 mR = axis * (hwTrunk * 0.85f) + GVector3.Up * 0.32f;
            GVector3 sL = -axis * hwSkirt + GVector3.Up * 0.44f;
            GVector3 sR = axis * hwSkirt + GVector3.Up * 0.44f;
            GVector3 uL = -axis * hwUpper + GVector3.Up * 0.72f;
            GVector3 uR = axis * hwUpper + GVector3.Up * 0.72f;
            GVector3 apex = GVector3.Up * 1.0f;

            GVector2 uvB = new(0.5f, 0.0f), uvM = new(0.5f, 0.35f), uvS = new(0.5f, 0.5f), uvU = new(0.5f, 0.75f), uvT = new(0.5f, 1.0f);
            EmitTriCwUv(st, bL, bR, mR, n, n, n, trunkCol, trunkCol, trunkCol, uvB, uvB, uvM);
            EmitTriCwUv(st, bL, mR, mL, n, n, n, trunkCol, trunkCol, trunkCol, uvB, uvM, uvM);
            EmitTriCwUv(st, sL, sR, uR, n, n, n, skirtCol, skirtCol, crownCol, uvS, uvS, uvU);
            EmitTriCwUv(st, sL, uR, uL, n, n, n, skirtCol, crownCol, crownCol, uvS, uvU, uvU);
            EmitTriCwUv(st, uL, uR, apex, n, n, n, crownCol, crownCol, crownCol, uvU, uvU, uvT);
            EmitTriCwUv(st, mL, mR, sR, n, n, n, trunkCol, trunkCol, skirtCol, uvM, uvM, uvS);
        }

        return st.Commit();
    }

    private static ArrayMesh BuildWaterfallCurtainMesh()
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);

        // Curved, tapered cascade curtain: 1.0x width at lip (v=0) widening to 1.55x at plunge (v=1)
        const int xSegs = 10;
        const int ySegs = 16;
        for (int iy = 0; iy < ySegs; iy++)
        {
            float v0 = (float)iy / ySegs;
            float v1 = (float)(iy + 1) / ySegs;
            float y0 = -v0;
            float y1 = -v1;
            float wScale0 = 1.0f + 0.55f * MathF.Pow(v0, 0.85f);
            float wScale1 = 1.0f + 0.55f * MathF.Pow(v1, 0.85f);
            float zBase0 = MathF.Sin(v0 * MathF.PI * 0.5f) * 1.65f;
            float zBase1 = MathF.Sin(v1 * MathF.PI * 0.5f) * 1.65f;

            for (int ix = 0; ix < xSegs; ix++)
            {
                float u0 = (float)ix / xSegs;
                float u1 = (float)(ix + 1) / xSegs;
                float x0Top = (u0 - 0.5f) * wScale0;
                float x1Top = (u1 - 0.5f) * wScale0;
                float x0Bot = (u0 - 0.5f) * wScale1;
                float x1Bot = (u1 - 0.5f) * wScale1;

                float arch0 = 0.22f * MathF.Sin(u0 * MathF.PI);
                float arch1 = 0.22f * MathF.Sin(u1 * MathF.PI);
                float r00 = (arch0 * (0.35f + 0.65f * v0)) + (0.11f * MathF.Sin(u0 * MathF.PI * 3.0f + v0 * 2.4f) + 0.05f * MathF.Cos(u0 * MathF.PI * 5.0f - v0 * 3.0f)) * v0;
                float r10 = (arch1 * (0.35f + 0.65f * v0)) + (0.11f * MathF.Sin(u1 * MathF.PI * 3.0f + v0 * 2.4f) + 0.05f * MathF.Cos(u1 * MathF.PI * 5.0f - v0 * 3.0f)) * v0;
                float r11 = (arch1 * (0.35f + 0.65f * v1)) + (0.11f * MathF.Sin(u1 * MathF.PI * 3.0f + v1 * 2.4f) + 0.05f * MathF.Cos(u1 * MathF.PI * 5.0f - v1 * 3.0f)) * v1;
                float r01 = (arch0 * (0.35f + 0.65f * v1)) + (0.11f * MathF.Sin(u0 * MathF.PI * 3.0f + v1 * 2.4f) + 0.05f * MathF.Cos(u0 * MathF.PI * 5.0f - v1 * 3.0f)) * v1;

                GVector3 a = new(x0Top, y0, zBase0 + r00);
                GVector3 b = new(x1Top, y0, zBase0 + r10);
                GVector3 c = new(x1Bot, y1, zBase1 + r11);
                GVector3 d = new(x0Bot, y1, zBase1 + r01);

                GVector3 n0 = new GVector3((u0 - 0.5f) * 0.45f, 0.14f, 1.0f).Normalized();
                GVector3 n1 = new GVector3((u1 - 0.5f) * 0.45f, 0.14f, 1.0f).Normalized();

                st.SetNormal(n0); st.SetUV(new GVector2(u0, v0)); st.AddVertex(a);
                st.SetNormal(n1); st.SetUV(new GVector2(u1, v0)); st.AddVertex(b);
                st.SetNormal(n1); st.SetUV(new GVector2(u1, v1)); st.AddVertex(c);

                st.SetNormal(n0); st.SetUV(new GVector2(u0, v0)); st.AddVertex(a);
                st.SetNormal(n1); st.SetUV(new GVector2(u1, v1)); st.AddVertex(c);
                st.SetNormal(n0); st.SetUV(new GVector2(u0, v1)); st.AddVertex(d);
            }
        }
        return st.Commit();
    }

    private static ArrayMesh BuildWaterfallMistCloudMesh()
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);
        ReadOnlySpan<(GVector3 Center, GVector3 Radii)> puffs = stackalloc[]
        {
            (new GVector3(0.00f, 0.10f, 0.00f), new GVector3(1.00f, 0.72f, 1.00f)),
            (new GVector3(0.55f, 0.00f, 0.22f), new GVector3(0.72f, 0.56f, 0.74f)),
            (new GVector3(-0.55f, 0.02f, -0.18f), new GVector3(0.74f, 0.58f, 0.70f)),
            (new GVector3(0.05f, 0.28f, -0.35f), new GVector3(0.68f, 0.54f, 0.68f)),
        };
        const int latSegs = 6, lonSegs = 10;
        for (int k = 0; k < puffs.Length; k++)
        {
            var (center, radii) = puffs[k];
            for (int lat = 0; lat < latSegs; lat++)
            {
                float t0 = MathF.PI * lat / latSegs, t1 = MathF.PI * (lat + 1) / latSegs;
                for (int lon = 0; lon < lonSegs; lon++)
                {
                    float p0 = TwoPiTrees * lon / lonSegs, p1 = TwoPiTrees * (lon + 1) / lonSegs;
                    EvalMistVertex(t0, p0, center, radii, out GVector3 a, out GVector3 na, out GVector2 uva);
                    EvalMistVertex(t1, p0, center, radii, out GVector3 b, out GVector3 nb, out GVector2 uvb);
                    EvalMistVertex(t1, p1, center, radii, out GVector3 c, out GVector3 nc, out GVector2 uvc);
                    EvalMistVertex(t0, p1, center, radii, out GVector3 d, out GVector3 nd, out GVector2 uvd);
                    EmitTriCwUv(st, a, d, c, na, nd, nc, Colors.White, Colors.White, Colors.White, uva, uvd, uvc);
                    EmitTriCwUv(st, a, c, b, na, nc, nb, Colors.White, Colors.White, Colors.White, uva, uvc, uvb);
                }
            }
        }
        return st.Commit();
    }

    private static void EvalMistVertex(float theta, float phi, GVector3 center, GVector3 radii, out GVector3 pos, out GVector3 normal, out GVector2 uv)
    {
        float sinT = MathF.Sin(theta), cosT = MathF.Cos(theta), cosP = MathF.Cos(phi), sinP = MathF.Sin(phi);
        GVector3 unit = new(sinT * cosP, cosT, sinT * sinP);
        pos = center + new GVector3(unit.X * radii.X, unit.Y * radii.Y, unit.Z * radii.Z);
        normal = new GVector3(unit.X / radii.X, unit.Y / radii.Y, unit.Z / radii.Z).Normalized();
        uv = new GVector2(phi / TwoPiTrees, Math.Clamp(0.5f + 0.5f * cosT, 0.0f, 1.0f));
    }

    private static ShaderMaterial CreateRadialTerrainShaderMaterial(in HollowSphereConfig config)
    {
        SVector3 sc = config.SphereCenter;
        float waterRadius = config.InnerRadius + 0.35f;
        float snowStartH = MathF.Max(48.0f, config.ReliefAmplitude * 0.88f);
        var terrainShader = new Shader
        {
            Code = """
                shader_type spatial;
                render_mode blend_mix, depth_draw_opaque, cull_back, diffuse_burley, specular_schlick_ggx;
                uniform vec3 u_sphere_center = vec3(0.0);
                uniform float u_water_radius = 422.25;
                uniform float u_inner_radius = 5000.0;
                uniform float u_snow_start_h = 280.0;
                uniform vec3 u_biome_tint = vec3(0.14, 0.38, 0.16);
                uniform float u_biome_tint_strength = 0.0;
                uniform float u_amethyst_mist = 0.0;
                varying vec3 v_world_pos;
                varying vec3 v_world_normal;
                varying vec2 v_uv2;
                varying float v_bio;
                vec4 permute289(vec4 x) {
                    return mod(((x * 34.0) + 10.0) * x, 289.0);
                }
                vec4 snoise_grad_core(vec3 v_local, vec3 off_289) {
                    vec3 i_local = floor(v_local + dot(v_local, vec3(1.0 / 3.0)));
                    vec3 x0 = v_local - i_local + dot(i_local, vec3(1.0 / 6.0));
                    vec3 g = step(x0.yzx, x0.xyz);
                    vec3 l = 1.0 - g;
                    vec3 i1 = min(g.xyz, l.zxy);
                    vec3 i2 = max(g.xyz, l.zxy);
                    vec3 x1 = x0 - i1 + vec3(1.0 / 6.0);
                    vec3 x2 = x0 - i2 + vec3(1.0 / 3.0);
                    vec3 x3 = x0 - vec3(0.5);
                    vec3 i = mod(off_289 + i_local, 289.0);
                    vec4 ix = mod(i.x + vec4(0.0, i1.x, i2.x, 1.0), 289.0);
                    vec4 iy = mod(i.y + vec4(0.0, i1.y, i2.y, 1.0), 289.0);
                    vec4 iz = mod(i.z + vec4(0.0, i1.z, i2.z, 1.0), 289.0);
                    vec4 p = permute289(permute289(permute289(iz) + iy) + ix);
                    vec4 j = p - 49.0 * floor(p * (1.0 / 49.0));
                    vec4 x_ = floor(j * (1.0 / 7.0));
                    vec4 y_ = floor(j - 7.0 * x_);
                    vec4 x = x_ * (2.0 / 7.0) - (6.0 / 7.0);
                    vec4 y = y_ * (2.0 / 7.0) - (6.0 / 7.0);
                    vec4 h = 1.0 - abs(x) - abs(y);
                    vec4 b0 = vec4(x.xy, y.xy);
                    vec4 b1 = vec4(x.zw, y.zw);
                    vec4 s0 = floor(b0) * 2.0 + 1.0;
                    vec4 s1 = floor(b1) * 2.0 + 1.0;
                    vec4 sh = -step(h, vec4(0.0));
                    vec4 a0 = b0.xzyw + s0.xzyw * sh.xxyy;
                    vec4 a1 = b1.xzyw + s1.xzyw * sh.zzww;
                    vec3 p0 = normalize(vec3(a0.xy, h.x));
                    vec3 p1 = normalize(vec3(a0.zw, h.y));
                    vec3 p2 = normalize(vec3(a1.xy, h.z));
                    vec3 p3 = normalize(vec3(a1.zw, h.w));
                    vec4 m = max(0.6 - vec4(dot(x0, x0), dot(x1, x1), dot(x2, x2), dot(x3, x3)), 0.0);
                    vec4 m2 = m * m;
                    vec4 m3 = m2 * m;
                    vec4 m4 = m2 * m2;
                    vec4 px = vec4(dot(p0, x0), dot(p1, x1), dot(p2, x2), dot(p3, x3));
                    vec4 temp = 8.0 * m3 * px;
                    vec3 grad = 42.0 * (m4.x * p0 + m4.y * p1 + m4.z * p2 + m4.w * p3
                                      - (temp.x * x0 + temp.y * x1 + temp.z * x2 + temp.w * x3));
                    return vec4(42.0 * dot(m4, px), grad);
                }
                vec4 snoise_grad_rot(vec3 p_local, vec3 c_mod, float freq, mat3 rot_int) {
                    vec3 v_local = (rot_int * p_local) * (freq / 3.0);
                    vec3 offset_mod = rot_int * (c_mod * freq);
                    float k_skew = (c_mod.x + c_mod.y + c_mod.z) * freq;
                    vec3 off_289 = mod(offset_mod + vec3(k_skew), 289.0);
                    vec4 res = snoise_grad_core(v_local, off_289);
                    res.yzw = (res.yzw * rot_int) * (freq / 3.0);
                    return res;
                }
                void vertex() {
                    v_world_pos = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
                    v_world_normal = normalize((MODEL_MATRIX * vec4(NORMAL, 0.0)).xyz);
                    v_uv2 = UV2;
                    v_bio = COLOR.a;
                }
                void fragment() {
                    vec3 to_center = u_sphere_center - v_world_pos;
                    float radial_dist = length(to_center);
                    vec3 radial_up = to_center / max(radial_dist, 0.001);
                    vec3 world_n = normalize(v_world_normal);
                    float up_dot = clamp(dot(world_n, radial_up), 0.0, 1.0);
                    float slope = 1.0 - up_dot;
                    float inward_h = u_inner_radius - radial_dist;

                    float cam_dist = length(VERTEX);
                    float lod1 = smoothstep(55.0, 12.0, cam_dist);
                    float lod2 = smoothstep(18.0, 3.0, cam_dist);
                    float lod3 = smoothstep(6.0, 0.8, cam_dist);

                    vec3 wind_seed = abs(radial_up.y) < 0.9 ? vec3(0.35, 0.90, -0.25) : vec3(0.90, -0.25, 0.35);
                    vec3 wind_dir = normalize(cross(radial_up, wind_seed));

                    // Precision-safe local coordinate decomposition (sub-micrometer float32 precision even at r=10km)
                    vec3 cam_world = INV_VIEW_MATRIX[3].xyz;
                    vec3 rel_world = (INV_VIEW_MATRIX * vec4(VERTEX, 0.0)).xyz;
                    vec3 c6 = 6.0 * floor(cam_world / 18.0);
                    vec3 p_local18 = (cam_world - 3.0 * c6) + rel_world;
                    vec3 c6_mod = mod(c6, 289.0);
                    vec3 c12 = 12.0 * floor(cam_world / 36.0);
                    vec3 p_local36 = (cam_world - 3.0 * c12) + rel_world;

                    mat3 rot0 = mat3(vec3(2.0, 2.0, -1.0), vec3(-1.0, 2.0, 2.0), vec3(2.0, -1.0, 2.0));
                    mat3 rot1 = mat3(vec3(2.0, -1.0, 2.0), vec3(2.0, 2.0, -1.0), vec3(-1.0, 2.0, 2.0));
                    mat3 rot2 = mat3(vec3(-1.0, 2.0, 2.0), vec3(2.0, -1.0, 2.0), vec3(2.0, 2.0, -1.0));
                    mat3 rot3 = mat3(vec3(2.0, -1.0, 2.0), vec3(-1.0, 2.0, 2.0), vec3(2.0, 2.0, -1.0));

                    // C3-continuous multi-scale 3D simplex analytical gradient noise (0.65m macro + 2.5, 11.0, 42.0, 140.0)
                    vec4 s_macro = snoise_grad_core(v_world_pos * 0.65, vec3(0.0));
                    s_macro.yzw *= 0.65;
                    vec4 s0 = snoise_grad_rot(p_local36, c12, 2.5, rot0);
                    vec4 s1 = lod1 > 0.005 ? snoise_grad_rot(p_local18, c6_mod, 11.0, rot1) : vec4(0.0);
                    vec4 s2 = lod2 > 0.005 ? snoise_grad_rot(p_local18, c6_mod, 42.0, rot2) : vec4(0.0);
                    vec4 s3 = lod3 > 0.005 ? snoise_grad_rot(p_local18, c6_mod, 140.0, rot3) : vec4(0.0);

                    float n_macro_s = s_macro.x;
                    float n_macro = clamp(0.5 + 0.5 * n_macro_s, 0.0, 1.0);
                    vec3 g_macro = 0.5 * s_macro.yzw;

                    float n0_s = s0.x;
                    float n0 = clamp(0.5 + 0.5 * n0_s, 0.0, 1.0);
                    vec3 g0 = 0.5 * s0.yzw;

                    float n1_s = s1.x;
                    float n1 = clamp(0.5 + 0.5 * n1_s * lod1, 0.0, 1.0);
                    vec3 g1 = 0.5 * s1.yzw * lod1;

                    float n2_s = s2.x;
                    float n2 = clamp(0.5 + 0.5 * n2_s * lod2, 0.0, 1.0);
                    vec3 g2 = 0.5 * s2.yzw * lod2;

                    float n3_s = s3.x;
                    float n3 = clamp(0.5 + 0.5 * n3_s * lod3, 0.0, 1.0);
                    vec3 g3 = 0.5 * s3.yzw * lod3;

                    float n_micro = clamp(n0 * 0.30 + n1 * 0.34 + n2 * 0.22 + n3 * 0.14, 0.0, 1.0);
                    vec3 fbm_micro_grad = g0 * 0.055 + g1 * 0.015 + g2 * 0.0046 + g3 * 0.0014;

                    float shore_jitter = n_macro_s * 0.35 + n0_s * 0.18;
                    float wet_band = smoothstep(u_water_radius - 0.95 + shore_jitter, u_water_radius + 0.35 + shore_jitter, radial_dist);
                    float wet_mask = wet_band * (1.0 - smoothstep(u_water_radius + 6.0, u_water_radius + 16.0, radial_dist));

                    float crevice = smoothstep(0.08, 0.68, n_macro * 0.42 + n0 * 0.32 + n1 * 0.18 + n2 * 0.08);
                    float ao_factor = mix(0.58, 1.0, crevice) * mix(0.74, 1.0, smoothstep(0.18, 0.75, up_dot));

                    // Decode material class from UV2.y (0=soil/water/snow/flora, 1=rock, 2+=ore/gem) + COLOR.rgb + COLOR.a
                    vec3 raw_col = COLOR.rgb;
                    float max_c = max(raw_col.r, max(raw_col.g, raw_col.b));
                    float min_c = min(raw_col.r, min(raw_col.g, raw_col.b));
                    float sat = max_c > 0.001 ? (max_c - min_c) / max_c : 0.0;
                    bool is_ore_or_gem = (v_uv2.y >= 1.5);
                    bool is_rock = (v_uv2.y >= 0.5 && v_uv2.y < 1.5);
                    bool is_warm_white_sand_col = (!is_ore_or_gem && !is_rock) && (raw_col.r > 0.82 && raw_col.g > 0.79 && raw_col.b > 0.74 && raw_col.r > raw_col.b + 0.025);
                    bool is_snow_or_ice = (!is_ore_or_gem && !is_rock && !is_warm_white_sand_col) && ((raw_col.r > 0.80 && raw_col.g > 0.82 && raw_col.b > 0.85 && raw_col.b >= raw_col.r - 0.015) || (raw_col.b > raw_col.r * 1.10 && raw_col.b > 0.70));
                    bool is_water = (!is_ore_or_gem && !is_rock) && (raw_col.b > raw_col.r * 1.15 && raw_col.b > raw_col.g * 1.05 && raw_col.b > 0.45);
                    bool is_gem_crystal = is_ore_or_gem && (v_bio > 0.15 || min_c > 0.86 || (sat >= 0.44 && max_c > 0.65 && !(raw_col.r > 0.72 && raw_col.g > 0.64 && raw_col.b < 0.35)));
                    bool is_ore = is_ore_or_gem && !is_gem_crystal;
                    float warm_white_sand_w = (!is_ore_or_gem && !is_rock && !is_snow_or_ice && !is_water)
                        ? (smoothstep(0.80, 0.90, raw_col.r) * smoothstep(0.77, 0.87, raw_col.g) * smoothstep(0.02, 0.055, raw_col.r - raw_col.b))
                        : 0.0;
                    float coastal_white_band = (!is_ore_or_gem && !is_rock && !is_snow_or_ice && !is_water)
                        ? (smoothstep(u_water_radius - 4.0, u_water_radius - 2.6, radial_dist)
                           * (1.0 - smoothstep(u_water_radius + 4.5, u_water_radius + 6.0, radial_dist))
                           * (1.0 - smoothstep(0.24, 0.42, slope))
                           * smoothstep(0.68, 0.82, raw_col.r)
                           * smoothstep(0.03, 0.09, raw_col.r - raw_col.b))
                        : 0.0;
                    float white_sand_w = clamp(max(warm_white_sand_w, coastal_white_band), 0.0, 1.0);

                    float amethyst_w = (!is_snow_or_ice && !is_water && !is_ore_or_gem && !is_rock) ? clamp(u_amethyst_mist, 0.0, 1.0) : 0.0;
                    float mesa_w = (!is_snow_or_ice && !is_water && !is_ore_or_gem)
                        ? smoothstep(0.48, 0.64, raw_col.r) * smoothstep(1.04, 1.14, raw_col.r / max(raw_col.g, 0.01)) * smoothstep(1.08, 1.22, raw_col.g / max(raw_col.b, 0.01)) * (1.0 - amethyst_w)
                        : 0.0;
                    float volcanic_w = (!is_snow_or_ice && !is_water && !is_ore_or_gem)
                        ? (1.0 - smoothstep(0.26, 0.36, max_c)) * smoothstep(0.90, 1.02, raw_col.b / max(raw_col.r, 0.01)) * (1.0 - amethyst_w)
                        : 0.0;
                    float obsidian_w = volcanic_w * (1.0 - smoothstep(0.12, 0.20, max_c));
                    float emerald_w = (!is_snow_or_ice && !is_water && !is_ore_or_gem)
                        ? clamp(1.0 - mesa_w - volcanic_w - amethyst_w, 0.0, 1.0)
                        : 0.0;

                    // 1. Sandstone / Mesa: horizontal sedimentary strata + wind-carved micro-ridges + warm ochre/terracotta/rust
                    float strata_coord = inward_h * 1.85 + n_macro_s * 1.45 + n0_s * 0.45;
                    vec3 strata_coord_grad = 1.85 * radial_up + 1.45 * g_macro + 0.45 * g0;
                    float st_p1 = strata_coord * 2.2;
                    float st_p2 = strata_coord * 5.7 + 1.1;
                    float st_p3 = strata_coord * 13.5 + n1_s * 1.4;
                    float strata_wave = 0.50 * sin(st_p1) + 0.30 * sin(st_p2) + 0.20 * sin(st_p3);
                    float strata_band = smoothstep(-0.65, 0.75, strata_wave);
                    vec3 strata_grad = (0.50 * 2.2 * cos(st_p1) + 0.30 * 5.7 * cos(st_p2)) * strata_coord_grad
                                     + (0.20 * cos(st_p3)) * (13.5 * strata_coord_grad + 1.4 * g1) * lod1;

                    float flat_w = 1.0 - smoothstep(0.08, 0.46, slope);
                    float rip_phase = dot(v_world_pos, wind_dir) * 5.2 + n0_s * 3.1 + n1_s * 0.85;
                    float r_sin = sin(rip_phase);
                    float r_denom = sqrt(r_sin * r_sin + 0.025);
                    float r_ridge = clamp(1.0 - r_denom, 0.0, 1.0);
                    float r_deriv = -(r_sin * cos(rip_phase)) / r_denom;
                    vec3 rip_grad = r_deriv * (5.2 * wind_dir + 3.1 * g0 + 0.85 * g1) * flat_w;

                    float elev_t = clamp(inward_h / 56.0, 0.0, 1.0);
                    vec3 rust_col = vec3(0.58, 0.21, 0.09);
                    vec3 terra_col = vec3(0.78, 0.36, 0.16);
                    vec3 ochre_col = vec3(0.89, 0.64, 0.32);
                    vec3 dune_col = vec3(0.93, 0.79, 0.54);
                    vec3 mesa_strata_col = mix(rust_col, terra_col, smoothstep(0.15, 0.65, strata_band));
                    mesa_strata_col = mix(mesa_strata_col, ochre_col, clamp(elev_t * 0.65 + smoothstep(0.62, 0.96, strata_band) * 0.45, 0.0, 1.0));
                    vec3 mesa_col = mix(mesa_strata_col, dune_col, clamp(flat_w * (0.40 + 0.42 * r_ridge), 0.0, 0.88));
                    mesa_col = mix(raw_col, mesa_col, 0.74) * mix(0.68, 1.08, crevice * 0.75 + n2 * 0.25);
                    vec3 mesa_grad = strata_grad * 0.055 * (0.35 + 0.65 * slope) + rip_grad * 0.042 + fbm_micro_grad;

                    // 2. Volcanic / Basalt: rugged matte ash, cooled scoria, fractured dark basalt, and sparse crystal-vein obsidian pockets
                    float flow_phase = dot(v_world_pos, wind_dir) * 2.8 + n_macro_s * 4.5 + n0_s * 1.8;
                    float p_sin = sin(flow_phase);
                    float p_cos = cos(flow_phase);
                    float p_denom = sqrt(p_sin * p_sin + 0.03);
                    float rope_crest = clamp(1.0 - p_denom, 0.0, 1.0);
                    float flow_mask = 1.0 - smoothstep(0.35, 0.85, slope);
                    vec3 rope_grad = -(p_sin * p_cos / p_denom) * (2.8 * wind_dir + 4.5 * g_macro + 1.8 * g0) * flow_mask;

                    float crack_dist = abs(n0_s);
                    float fissure_mask = 1.0 - smoothstep(0.0, 0.18, crack_dist);
                    float s_crack = n0_s / sqrt(n0_s * n0_s + 0.008);
                    vec3 fracture_grad = s_crack * s0.yzw * 0.048;

                    float obs_vein_dist = abs(n1_s + n2_s * 0.35);
                    float vein_band = 1.0 - smoothstep(0.025, 0.085, obs_vein_dist);
                    float pocket_gate = smoothstep(mix(0.56, 0.44, obsidian_w), mix(0.78, 0.68, obsidian_w), n_macro * 0.55 + n0 * 0.45);
                    float glass_w = clamp(vein_band * pocket_gate * (1.0 - fissure_mask * 0.70), 0.0, 1.0);

                    float flat_ash_w = 1.0 - smoothstep(0.14, 0.52, slope);
                    float ridge_elev_w = smoothstep(4.0, 34.0, inward_h);
                    float slope_basalt_w = smoothstep(0.22, 0.62, slope);
                    float ash_mask = clamp(
                        (1.0 - smoothstep(0.04, 0.34, crack_dist)) * (0.45 + 0.55 * n1) * 0.72
                        + (1.0 - rope_crest) * 0.32 * flow_mask
                        + flat_ash_w * (0.28 + 0.30 * n_macro) * (0.55 + 0.45 * ridge_elev_w),
                        0.0, 1.0) * (1.0 - glass_w * 0.85);
                    float pock = smoothstep(0.62, 0.88, n1 * 0.55 + n2 * 0.45) * (1.0 - glass_w);

                    vec3 dark_basalt = vec3(0.10, 0.10, 0.115);
                    vec3 warm_charcoal = vec3(0.22, 0.20, 0.185);
                    vec3 ash_grey = vec3(0.32, 0.30, 0.275);
                    vec3 scoria_col = vec3(0.19, 0.135, 0.12);
                    vec3 obsidian_vein_col = vec3(0.035, 0.042, 0.068);

                    vec3 basalt_col = mix(warm_charcoal, dark_basalt, clamp(slope_basalt_w * 0.82 + (1.0 - ridge_elev_w) * 0.32, 0.0, 1.0));
                    basalt_col = mix(basalt_col, ash_grey, ash_mask * (0.52 + 0.24 * flat_ash_w));
                    basalt_col = mix(basalt_col, scoria_col, pock * 0.48);
                    basalt_col = mix(basalt_col, obsidian_vein_col, glass_w * 0.85);
                    vec3 volc_col = mix(raw_col, basalt_col * mix(0.48, 1.08, 1.0 - fissure_mask * 0.68), 0.78);
                    float ember_crust = 0.5 + 0.5 * sin(n1_s * 18.0 + n2_s * 9.0 + TIME * 1.4);
                    vec3 magma_fissure_grad = (s1.yzw * 0.036 + s2.yzw * 0.022) * (0.45 + 0.55 * ember_crust);
                    float low_fissure = (1.0 - smoothstep(1.5, 16.0, max(0.0, inward_h))) * fissure_mask * smoothstep(0.35, 0.82, n1);
                    float ember_w = low_fissure * (0.76 + 0.24 * sin(TIME * 1.8 + n_macro_s * 6.28318)) * (1.0 - wet_mask);
                    vec3 volc_grad = fracture_grad + rope_grad * 0.048 + magma_fissure_grad * clamp(fissure_mask * 1.4, 0.0, 1.0) + fbm_micro_grad * mix(1.12, 0.45, glass_w);
                    float matte_rough = clamp(0.76 + ash_mask * 0.11 + pock * 0.04 - slope_basalt_w * 0.03 + (n2 - 0.5) * 0.05, 0.75, 0.87);
                    float volc_rough = mix(matte_rough, 0.16 + (n_micro - 0.5) * 0.06, glass_w);
                    float volc_spec = mix(0.16, 0.78, glass_w);

                    // 3. Jungle / Moss / Soil: humus-to-moss gradient on flatter slopes + exposed root/slate striations on cliffs + micro-pebble grain
                    float slate_phase = inward_h * 2.1 + n_macro_s * 3.8 + n0_s * 1.4;
                    float slate_rib = 0.5 + 0.5 * sin(slate_phase);
                    float rock_height = 0.50 * n0 + 0.32 * slate_rib + 0.18 * n1;
                    float soil_height = 0.58 * n1 + 0.42 * (1.0 - n0);
                    float slope_bias = smoothstep(0.24, 0.52, slope);
                    float cliff_w = clamp((slope_bias * 1.35 + rock_height * 0.45 - soil_height * 0.45 - 0.30) * 6.0, 0.0, 1.0);

                    float moist_patch = smoothstep(0.22, 0.78, n_macro * 0.55 + n0 * 0.25 + (1.0 - slope) * 0.20);
                    vec3 humus_col = vec3(0.15, 0.10, 0.06);
                    vec3 moss_col = mix(vec3(0.10, 0.28, 0.10), vec3(0.22, 0.45, 0.15), moist_patch);
                    vec3 humus_moss = mix(humus_col, moss_col, smoothstep(0.24, 0.68, moist_patch + n1 * 0.18));
                    vec3 soil_clod = mix(raw_col, humus_moss, smoothstep(0.44, 0.06, slope) * (1.0 - cliff_w) * 0.78);

                    float root_coord = dot(v_world_pos, wind_dir) * 2.4 + n_macro_s * 4.0 + inward_h * 0.35;
                    float root_sin = sin(root_coord);
                    float root_band = (1.0 - smoothstep(0.0, 0.12, abs(root_sin))) * smoothstep(0.18, 0.55, slope) * (1.0 - smoothstep(0.65, 0.90, slope)) * smoothstep(0.32, 0.74, n0);
                    vec3 root_grad = -(root_sin * cos(root_coord) / sqrt(root_sin * root_sin + 0.01)) * (2.4 * wind_dir + 4.0 * g_macro + 0.35 * radial_up) * root_band;

                    vec3 cliff_slate = mix(vec3(0.23, 0.25, 0.29), vec3(0.45, 0.46, 0.43), slate_rib);
                    cliff_slate = mix(cliff_slate, vec3(0.24, 0.15, 0.09), root_band * 0.85);
                    float pebble = smoothstep(0.56, 0.88, n2 * 0.62 + n3 * 0.38);
                    vec3 emerald_col = mix(soil_clod, cliff_slate, cliff_w) * mix(0.72, 1.12, n_micro * 0.65 + pebble * 0.35);
                    vec3 cliff_grad = cos(slate_phase) * (2.1 * radial_up + 3.8 * g_macro + 1.4 * g0) * 0.032 + root_grad * 0.038;
                    vec3 emerald_grad = mix(fbm_micro_grad * 0.92, cliff_grad + fbm_micro_grad * 1.10, cliff_w) + (g2 * 0.0022 + g3 * 0.0008);

                    // 4. Amethyst / Indigo: dark crystalline slate with subtle specular facets + bioluminescent mineral veins
                    float facet_spec = smoothstep(0.42, 0.82, n1 * 0.58 + n2 * 0.42);
                    vec3 am_slate = mix(vec3(0.06, 0.05, 0.12), vec3(0.13, 0.11, 0.22), facet_spec);
                    am_slate = mix(am_slate, vec3(0.09, 0.15, 0.14), smoothstep(0.42, 0.78, n_macro) * (1.0 - slope) * 0.45);

                    float vein_dist = abs(n0_s + n1_s * 0.26);
                    float vein_core = 1.0 - smoothstep(0.0, 0.055, vein_dist);
                    float vein_halo = (1.0 - smoothstep(0.02, 0.16, vein_dist)) * 0.42;
                    float vein_mask = (vein_core + vein_halo) * smoothstep(0.28, 0.74, n_macro);
                    float vein_pulse = 0.80 + 0.20 * sin(TIME * 1.35 + n_macro_s * 5.0 + inward_h * 0.4);
                    vec3 vein_col = mix(vec3(0.56, 0.22, 0.96), vec3(0.34, 0.72, 1.00), vein_core);

                    vec3 am_ground = mix(raw_col * 0.40, am_slate * mix(0.68, 1.10, n_micro), 0.78);
                    am_ground = mix(am_ground, vein_col, vein_mask * 0.20);
                    vec3 am_grad = g0 * 0.05 + g1 * 0.024 + g2 * 0.0075 + g3 * 0.0018;

                    // 5. Full 54-material geological rock, ore, gem, and clay/peat/sand soil refinement
                    float coal_w = is_rock ? (1.0 - smoothstep(0.22, 0.28, max_c)) * step(raw_col.b, raw_col.r + 0.015) : 0.0;
                    float pale_rock_w = is_rock ? smoothstep(0.62, 0.74, min_c) * (1.0 - smoothstep(0.12, 0.20, raw_col.r - raw_col.b)) : 0.0;
                    float foliation = 0.5 + 0.5 * sin(strata_coord * 3.8 + n0_s * 2.0);
                    float marble_vein = 1.0 - smoothstep(0.0, 0.09, abs(n0_s + n1_s * 0.35));
                    float mineral_fleck = mix(0.76, 1.18, smoothstep(0.28, 0.78, n2 * 0.55 + n3 * 0.45));
                    vec3 rock_shaded = raw_col * mineral_fleck * mix(0.84, 1.08, strata_band * 0.55 + foliation * 0.45);
                    rock_shaded = mix(rock_shaded, vec3(0.54, 0.52, 0.48), pale_rock_w * marble_vein * 0.32);
                    rock_shaded = mix(rock_shaded, raw_col * mix(0.68, 1.18, n2), coal_w);

                    float ore_vein_mask = smoothstep(0.34, 0.76, n1 * 0.55 + n2 * 0.45);
                    vec3 ore_host = mix(vec3(0.28, 0.27, 0.26), raw_col * 0.62, 0.45) * mix(0.72, 1.08, n0);
                    vec3 ore_col = mix(ore_host, raw_col * (0.94 + 0.26 * n3), ore_vein_mask);
                    vec3 gem_col = raw_col * (0.92 + 0.32 * smoothstep(0.35, 0.85, n2 * 0.6 + n3 * 0.4));

                    float is_clay = (!is_rock && !is_ore_or_gem && !is_snow_or_ice && !is_water)
                        ? smoothstep(0.52, 0.66, raw_col.r) * smoothstep(1.35, 1.65, raw_col.r / max(raw_col.g, 0.01)) * smoothstep(0.45, 0.62, sat)
                        : 0.0;

                    vec3 biome_albedo = mesa_col * mesa_w + volc_col * volcanic_w + emerald_col * emerald_w + am_ground * amethyst_w;
                    if (is_rock) {
                        biome_albedo = mix(biome_albedo, rock_shaded, mix(0.72, 0.92, max(pale_rock_w, coal_w)));
                    }
                    if (is_clay > 0.01) {
                        biome_albedo = mix(biome_albedo, raw_col * mix(0.76, 1.12, n_micro), is_clay * 0.78);
                    }

                    vec3 base_albedo = (is_snow_or_ice || is_water)
                        ? raw_col * (1.0 + (n_micro - 0.5) * 0.24)
                        : (is_gem_crystal ? gem_col : (is_ore ? ore_col : biome_albedo));

                    // Warm-white coral/quartz sand (SoilWhiteSand): multi-octave wind-swept dune ripples + fine quartz grain
                    vec3 cross_wind = normalize(cross(radial_up, wind_dir));
                    float ws_warp = n_macro_s * 2.4 + n0_s * 0.85;
                    float ws_p1 = dot(p_local36, wind_dir) * 5.6 + ws_warp * 1.9 + dot(p_local36, cross_wind) * 0.9;
                    vec3 ws_p1_grad = 5.6 * wind_dir + 0.9 * cross_wind + 1.9 * (2.4 * g_macro + 0.85 * g0);
                    float ws_r1 = sin(ws_p1) + 0.30 * sin(2.0 * ws_p1 - 0.55);
                    vec3 ws_r1_grad = (cos(ws_p1) + 0.60 * cos(2.0 * ws_p1 - 0.55)) * ws_p1_grad;

                    vec3 ws_dir2 = normalize(wind_dir * 0.88 + cross_wind * 0.47);
                    float ws_p2 = dot(p_local18, ws_dir2) * 18.5 - n1_s * 1.6;
                    vec3 ws_p2_grad = (18.5 * ws_dir2 - 1.6 * g1) * lod1;
                    float ws_r2 = sin(ws_p2) * 0.45 * lod1;
                    vec3 ws_r2_grad = cos(ws_p2) * 0.45 * ws_p2_grad;

                    float ws_grain = (n2 - 0.5) * 0.32 * lod2 + (n3 - 0.5) * 0.48 * lod3;
                    float ws_wave = clamp(ws_r1 * 0.055 + ws_r2 * 0.035 + ws_grain * 0.045, -0.09, 0.11);
                    vec3 white_sand_col = vec3(0.95, 0.92, 0.86) * (0.94 + ws_wave);
                    vec3 white_sand_grad = (ws_r1_grad * 0.048 + ws_r2_grad * 0.022 + g2 * 0.008 + g3 * 0.003) * (1.0 - smoothstep(0.32, 0.65, slope));
                    base_albedo = mix(base_albedo, white_sand_col, white_sand_w);

                    if (!is_snow_or_ice && !is_ore_or_gem && !is_water && u_biome_tint_strength > 0.01) {
                        float tint_w = (is_rock ? u_biome_tint_strength * 0.42 : u_biome_tint_strength) * (1.0 - white_sand_w);
                        base_albedo = mix(base_albedo, u_biome_tint, tint_w);
                    }

                    // Alpine-only snow: active strictly when Core COLOR.rgb matches true snow/ice
                    float alpine_w = is_snow_or_ice && (raw_col.r > 0.80 && raw_col.g > 0.82 && raw_col.b > 0.85)
                        ? smoothstep(u_snow_start_h, u_snow_start_h + 24.0, inward_h) * smoothstep(0.48, 0.74, up_dot + n0_s * 0.07)
                        : 0.0;
                    float tuft = smoothstep(0.24, 0.80, n1 * 0.45 + n2 * 0.35 + n3 * 0.20);
                    base_albedo = mix(base_albedo, mix(vec3(0.80, 0.86, 0.94), vec3(0.92, 0.96, 1.00), tuft), alpine_w * 0.55);

                    // Analytical tangent-plane normal perturbation + high-frequency rock-fracture cleavage detail
                    float rock_frac_s1 = n1_s / sqrt(n1_s * n1_s + 0.012);
                    float rock_frac_s2 = n2_s / sqrt(n2_s * n2_s + 0.018);
                    vec3 rock_frac_grad = (rock_frac_s1 * g1 * 0.036 + rock_frac_s2 * g2 * 0.018) * (is_rock ? 1.0 : clamp(cliff_w + mesa_w * 0.8 + volcanic_w * 0.8, 0.0, 1.0));
                    vec3 combined_grad = (is_snow_or_ice || is_water)
                        ? fbm_micro_grad * 0.75
                        : (is_gem_crystal
                            ? (g1 * 0.065 + g2 * 0.032)
                            : (is_ore
                                ? (fbm_micro_grad * 1.15 + g1 * 0.035 + rock_frac_grad * 0.65)
                                : mix(mesa_grad * mesa_w + volc_grad * volcanic_w + emerald_grad * emerald_w + am_grad * amethyst_w + rock_frac_grad, white_sand_grad, white_sand_w)));
                    vec3 tang_grad = combined_grad - world_n * dot(combined_grad, world_n);
                    float grad_len = length(tang_grad);
                    if (grad_len > 0.0001) {
                        tang_grad *= (min(grad_len, 0.88) / grad_len);
                    }
                    float bump_atten = (1.0 - alpine_w * 0.65) * (is_water ? 0.08 : 1.0) * mix(1.0, 1.0 - wet_mask * 0.55, white_sand_w);
                    vec3 n_world_pert = normalize(world_n - tang_grad * bump_atten);
                    NORMAL = normalize((VIEW_MATRIX * vec4(n_world_pert, 0.0)).xyz);

                    // Fine sparkling quartz grain glint on sunlit dry SoilWhiteSand
                    vec3 q_cell = floor(p_local18 * 24.0);
                    vec3 q_hash_vec = fract(sin(vec3(
                        dot(q_cell, vec3(127.1, 311.7, 74.7)),
                        dot(q_cell, vec3(269.5, 183.3, 246.1)),
                        dot(q_cell, vec3(113.5, 271.9, 124.6)))) * 43758.5453);
                    vec3 q_view_dir = normalize(cam_world - v_world_pos);
                    vec3 q_half = normalize(q_view_dir + radial_up);
                    vec3 q_facet = normalize(n_world_pert + (q_hash_vec - 0.5) * 0.42);
                    float q_glint = pow(max(dot(q_facet, q_half), 0.0), 72.0) * step(0.84, q_hash_vec.x);
                    float quartz_sparkle = q_glint * white_sand_w * lod2 * (1.0 - wet_mask * 0.78) * smoothstep(0.0, 0.25, up_dot);

                    vec3 final_albedo = base_albedo * mix(1.0, 0.54, wet_mask);
                    vec3 final_emission = is_gem_crystal
                        ? raw_col * (0.04 + 0.28 * v_bio)
                        : ((!is_rock && !is_ore && !is_snow_or_ice && !is_water && v_bio > 0.25) ? raw_col * (0.16 * v_bio) : vec3(0.0));
                    final_emission += vec3(1.0, 0.28, 0.04) * (ember_w * volcanic_w * 0.55);
                    final_emission += vein_col * (vein_mask * amethyst_w * 0.18 * vein_pulse);
                    final_emission += vec3(1.0, 0.97, 0.90) * (quartz_sparkle * 0.16);

                    if (u_amethyst_mist > 0.01 && !is_snow_or_ice && !is_water) {
                        float inward_h_local = inward_h - 2.0;
                        float height_att = exp(-max(0.0, inward_h_local) * 0.22);
                        float crevice_hug = mix(1.0, 0.35, crevice);
                        float drift = 0.65 + 0.35 * sin(n0 * 6.28318 + TIME * 0.45);
                        float mist_w = clamp(u_amethyst_mist * height_att * crevice_hug * smoothstep(0.62, 0.06, slope) * drift, 0.0, 1.0);
                        vec3 mist_col = vec3(0.45, 0.14, 0.78);
                        float mist_scatter = mix(0.10, 0.18, n1);
                        final_albedo = mix(final_albedo, mist_col, mist_w * 0.14);
                        final_emission += mist_col * mist_w * mist_scatter;
                    }

                    float mesa_rough = mix(0.95, 0.84, flat_w * r_ridge);
                    float emerald_rough = mix(0.95, 0.84, cliff_w) - pebble * 0.03;
                    float am_rough = mix(0.88, 0.34, facet_spec * 0.65);
                    float mat_rough = mesa_rough * mesa_w + mix(0.86, volc_rough, glass_w) * volcanic_w + emerald_rough * emerald_w + am_rough * amethyst_w;
                    float mat_spec = 0.14 * mesa_w + mix(0.14, volc_spec, glass_w) * volcanic_w + mix(0.12, 0.20, cliff_w) * emerald_w + mix(0.18, 0.56, facet_spec) * amethyst_w;
                    mat_rough = mix(mat_rough, 0.82, white_sand_w);
                    mat_spec = mix(mat_spec, 0.28, white_sand_w) + quartz_sparkle * 0.62;
                    if (is_rock) {
                        mat_rough = mix(mat_rough, mix(0.88, 0.44, smoothstep(0.82, 0.92, min_c)), max(pale_rock_w * 0.55, coal_w * 0.80));
                        mat_spec = mix(mat_spec, 0.36, max(pale_rock_w * 0.45, coal_w * 0.65));
                    }
                    if (is_gem_crystal) {
                        mat_rough = 0.12;
                        mat_spec = 0.84;
                    } else if (is_ore) {
                        mat_rough = mix(0.82, 0.32, ore_vein_mask);
                        mat_spec = mix(0.18, 0.68, ore_vein_mask);
                    } else if (is_snow_or_ice) {
                        mat_rough = 0.48;
                        mat_spec = 0.46;
                    }

                    ALBEDO = clamp(final_albedo, 0.0, 1.0);
                    EMISSION = clamp(final_emission, 0.0, 1.0);
                    AO = ao_factor;
                    ROUGHNESS = is_water ? 0.06 : clamp(mix(mat_rough - (n_micro - 0.5) * 0.04, 0.32, wet_mask * 0.85), 0.06, 0.96);
                    METALLIC = is_ore ? (0.32 * ore_vein_mask) : 0.0;
                    SPECULAR = is_water ? 0.78 : mix(mat_spec, 0.44, wet_mask * 0.75);
                }
                """
        };
        var mat = new ShaderMaterial { Shader = terrainShader };
        mat.SetShaderParameter("u_sphere_center", new GVector3(sc.X, sc.Y, sc.Z));
        mat.SetShaderParameter("u_water_radius", waterRadius);
        mat.SetShaderParameter("u_inner_radius", config.InnerRadius);
        mat.SetShaderParameter("u_snow_start_h", snowStartH);
        return mat;
    }

    private static ShaderMaterial CreateRadialFluidShaderMaterial(in HollowSphereConfig config)
    {
        SVector3 sc = config.SphereCenter;
        var fluidMat = new ShaderMaterial
        {
            Shader = new Shader
            {
                Code = $$"""
                    shader_type spatial;
                    render_mode blend_mix, depth_draw_opaque, cull_back, diffuse_burley, specular_schlick_ggx;
                    uniform vec3 u_sphere_center = vec3(0.0);
                    varying vec3 v_world_pos;
                    varying vec3 v_world_normal;
                    {{RadialGlslNoise}}
                    void vertex() {
                        vec3 wp = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
                        float ripple = sin(wp.x * 3.1 + TIME * 2.4) * cos(wp.z * 2.7 - TIME * 1.9) * 0.025;
                        VERTEX.y += ripple * clamp(NORMAL.y, 0.0, 1.0);
                        v_world_pos = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
                        v_world_normal = normalize((MODEL_MATRIX * vec4(NORMAL, 0.0)).xyz);
                    }
                    void fragment() {
                        vec3 up_dir = normalize(u_sphere_center - v_world_pos);
                        vec2 flow_uv = v_world_pos.xz * 0.85 + vec2(v_world_pos.y * 0.37);
                        float r1 = n3(v_world_pos * 2.2 + vec3(TIME * 0.65, -TIME * 0.40, TIME * 0.52));
                        float r2 = n3(v_world_pos * 4.6 - vec3(TIME * 0.90, TIME * 0.35, -TIME * 0.70));
                        vec3 ripple_n = normalize(vec3((r1 - 0.5) * 0.38, 1.0, (r2 - 0.5) * 0.38));
                        vec3 n_view = normalize(NORMAL + (VIEW_MATRIX * vec4(ripple_n - vec3(0.0, 1.0, 0.0), 0.0)).xyz * 0.32);
                        NORMAL = n_view;
                        float ndv = clamp(dot(n_view, normalize(VIEW)), 0.0, 1.0);
                        float fresnel = pow(1.0 - ndv, 4.0);
                        float c1 = abs(sin((flow_uv.x * 3.4 + r1 * 2.4) + TIME * 1.4));
                        float c2 = abs(cos((flow_uv.y * 3.7 - r2 * 2.2) - TIME * 1.1));
                        float caustic = pow(1.0 - min(c1, c2), 5.0);
                        vec3 sun_dir_view = normalize((VIEW_MATRIX * vec4(up_dir, 0.0)).xyz);
                        vec3 half_v = normalize(sun_dir_view + normalize(VIEW));
                        float sun_glint = pow(max(dot(n_view, half_v), 0.0), 96.0);
                        vec3 deep_col = vec3(0.03, 0.24, 0.44);
                        vec3 shallow_col = vec3(0.10, 0.54, 0.76);
                        vec3 refl_col = vec3(0.36, 0.88, 0.98);
                        vec3 base_col = mix(deep_col, shallow_col, clamp(r1 * 0.5 + 0.35, 0.0, 1.0));
                        ALBEDO = mix(base_col, refl_col, fresnel * 0.65) + vec3(0.18, 0.58, 0.66) * caustic * 0.45;
                        EMISSION = vec3(0.04, 0.22, 0.34) + vec3(0.22, 0.72, 0.82) * caustic * 0.38 + vec3(1.0, 0.90, 0.68) * sun_glint * 0.95;
                        ROUGHNESS = 0.05;
                        METALLIC = 0.08;
                        SPECULAR = 0.92;
                        ALPHA = mix(0.76, 0.94, fresnel);
                    }
                    """
            }
        };
        fluidMat.SetShaderParameter("u_sphere_center", new GVector3(sc.X, sc.Y, sc.Z));
        return fluidMat;
    }

    private (MultiMesh Mesh, MultiMeshInstance3D Instance) CreateRadialCreatureMultiMesh(string nodeName, CreatureSpeciesId species)
    {
        ArrayMesh mesh = VoxelToolMeshBuilder.BuildMesh(CreatureMicroVoxelSculptor.BuildCreatureModel(species));
        var mat = new ShaderMaterial
        {
            Shader = new Shader
            {
                Code = """
                    shader_type spatial;
                    render_mode blend_mix, depth_draw_opaque, cull_back, diffuse_burley, specular_schlick_ggx;
                    void vertex() {
                        float phase = INSTANCE_CUSTOM.r, move_amp = INSTANCE_CUSTOM.g, grazing = INSTANCE_CUSTOM.b, is_serpent = INSTANCE_CUSTOM.a;
                        if (is_serpent > 0.5) {
                            VERTEX.x += sin(phase * 1.4 - VERTEX.z * 3.4) * 0.22 * (0.35 + move_amp);
                            VERTEX.y += cos(phase * 1.4 - VERTEX.z * 2.6) * 0.06 * (0.35 + move_amp);
                        } else {
                            float limb_w = (1.0 - smoothstep(0.08, 0.22, VERTEX.y)) * smoothstep(0.06, 0.14, abs(VERTEX.x));
                            float diag = (VERTEX.x >= 0.0 ? 1.0 : -1.0) * (VERTEX.z >= 0.0 ? 1.0 : -1.0);
                            VERTEX.z += sin(phase + diag * 1.5707963) * 0.085 * (0.15 + move_amp) * limb_w;
                            VERTEX.y += max(0.0, cos(phase + diag * 1.5707963)) * 0.055 * (0.15 + move_amp) * limb_w;
                            VERTEX.x += sin(phase * 1.2 + VERTEX.z * 3.2) * 0.075 * (0.25 + move_amp) * smoothstep(-0.15, -0.55, VERTEX.z);
                            VERTEX.y -= grazing * 0.08 * smoothstep(0.15, 0.40, VERTEX.z);
                            VERTEX.y += sin(TIME * 2.6 + phase * 0.25) * 0.012 * (1.0 - limb_w);
                        }
                    }
                    void fragment() { ALBEDO = COLOR.rgb; ROUGHNESS = 0.52; METALLIC = 0.12; SPECULAR = 0.45; }
                    """
            }
        };
        var mm = new MultiMesh { TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, UseColors = true, UseCustomData = true, InstanceCount = 32, VisibleInstanceCount = 0, Mesh = mesh };
        var inst = new MultiMeshInstance3D { Name = nodeName, Multimesh = mm, MaterialOverride = mat, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
        _radialHollowRoot!.AddChild(inst);
        return (mm, inst);
    }

    private static ArrayMesh BuildProceduralRadialWaterShellCwMesh(in HollowSphereConfig config, int faceSegs = 224)
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);
        float waterTableR = config.InnerRadius + 0.35f;
        int stride = faceSegs + 1;
        var pts = new GVector3[stride * stride];
        var norms = new GVector3[stride * stride];
        var cols = new GColor[stride * stride];
        var uvs = new GVector2[stride * stride];
        var uv2s = new GVector2[stride * stride];
        var subDepths = new float[stride * stride];

        for (int face = 0; face < 6; face++)
        {
            for (int iy = 0; iy <= faceSegs; iy++)
            {
                float v = (iy / (float)faceSegs) * 2.0f - 1.0f;
                for (int ix = 0; ix <= faceSegs; ix++)
                {
                    float u = (ix / (float)faceSegs) * 2.0f - 1.0f;
                    SVector3 cube = face switch
                    {
                        0 => new SVector3(1.0f, v, -u),
                        1 => new SVector3(-1.0f, v, u),
                        2 => new SVector3(u, 1.0f, -v),
                        3 => new SVector3(u, -1.0f, v),
                        4 => new SVector3(u, v, 1.0f),
                        _ => new SVector3(-u, v, -1.0f)
                    };
                    SVector3 dir = SVector3.Normalize(cube);
                    float localR = HollowSphereGenerator.EvaluateLocalInnerRadius(in config, dir);
                    float subDepth = localR - waterTableR;
                    int idx = (iy * stride) + ix;
                    subDepths[idx] = subDepth;
                    SVector3 pW = dir * waterTableR;
                    pts[idx] = new GVector3(pW.X, pW.Y, pW.Z);
                    norms[idx] = new GVector3(-dir.X, -dir.Y, -dir.Z);
                    float depth01 = Math.Clamp(subDepth / 36.0f, 0.0f, 1.0f);
                    SVector3 col = SVector3.Lerp(new SVector3(0.14f, 0.56f, 0.62f), new SVector3(0.03f, 0.16f, 0.34f), depth01);
                    cols[idx] = new GColor(col.X, col.Y, col.Z, Math.Clamp(0.68f + depth01 * 0.24f, 0.0f, 0.94f));
                    uvs[idx] = new GVector2(subDepth, depth01);
                    uv2s[idx] = new GVector2(1.0f, 0.0f);
                }
            }

            for (int iy = 0; iy < faceSegs; iy++)
            {
                for (int ix = 0; ix < faceSegs; ix++)
                {
                    int i00 = (iy * stride) + ix, i10 = i00 + 1, i01 = ((iy + 1) * stride) + ix, i11 = i01 + 1;
                    // Only emit water shell quads where at least one vertex is in/near an ocean or lake depression
                    if (subDepths[i00] <= -1.5f && subDepths[i10] <= -1.5f && subDepths[i01] <= -1.5f && subDepths[i11] <= -1.5f)
                    {
                        continue;
                    }
                    EmitHollowInwardCwTri(st, pts[i00], pts[i01], pts[i11], norms[i00], norms[i01], norms[i11], cols[i00], cols[i01], cols[i11], uvs[i00], uvs[i01], uvs[i11], uv2s[i00], uv2s[i01], uv2s[i11]);
                    EmitHollowInwardCwTri(st, pts[i00], pts[i11], pts[i10], norms[i00], norms[i11], norms[i10], cols[i00], cols[i11], cols[i10], uvs[i00], uvs[i11], uvs[i10], uv2s[i00], uv2s[i11], uv2s[i10]);
                }
            }
        }
        return st.Commit();
    }

    private ShaderMaterial CreateRadialWaterShellShaderMaterial(in HollowSphereConfig config)
    {
        SVector3 sc = config.SphereCenter;
        var mat = new ShaderMaterial
        {
            Shader = new Shader
            {
                Code = $$"""
                    shader_type spatial;
                    render_mode blend_mix, depth_draw_opaque, cull_disabled, diffuse_burley, specular_schlick_ggx;
                    uniform vec3 u_sphere_center = vec3(0.0, 0.0, 0.0);
                    uniform vec3 u_player_pos = vec3(0.0, 0.0, 0.0);
                    uniform float u_inner_hole_radius = {{RadialFarShellHoleRadiusMeters.ToString(System.Globalization.CultureInfo.InvariantCulture)}};
                    varying vec3 v_world_pos;
                    varying vec2 v_uv;
                    {{RadialGlslNoise}}
                    void vertex() {
                        v_world_pos = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
                        v_uv = UV;
                    }
                    void fragment() {
                        float view_dist = distance(v_world_pos, u_player_pos);
                        if (view_dist < u_inner_hole_radius) discard;
                        float sub_depth = v_uv.x;
                        if (sub_depth < -0.25) discard;
                        vec3 radial_up = normalize(u_sphere_center - v_world_pos);
                        vec3 up_ref = abs(radial_up.y) < 0.9 ? vec3(0.0, 1.0, 0.0) : vec3(1.0, 0.0, 0.0);
                        vec3 t1 = normalize(cross(up_ref, radial_up));
                        vec3 t2 = cross(radial_up, t1);
                        vec3 p_wave = v_world_pos * 0.065 + vec3(TIME * 0.18, 0.0, TIME * 0.12);
                        float w0 = fbm3(p_wave);
                        float wx = fbm3(p_wave + t1 * 0.25);
                        float wz = fbm3(p_wave + t2 * 0.25);
                        float far_damp = smoothstep(180.0, 1400.0, view_dist);
                        vec3 wave_n = normalize(radial_up + (t1 * (w0 - wx) + t2 * (w0 - wz)) * mix(1.45, 0.25, far_damp));
                        NORMAL = normalize((VIEW_MATRIX * vec4(wave_n, 0.0)).xyz);
                        vec3 view_dir = normalize(CAMERA_POSITION_WORLD - v_world_pos);
                        float fres = pow(1.0 - max(dot(wave_n, view_dir), 0.0), 4.0);
                        float foam = smoothstep(0.55, 0.0, sub_depth) * (0.45 + 0.55 * w0);
                        vec3 water_col = mix(COLOR.rgb, vec3(0.52, 0.84, 0.92), fres * 0.65);
                        water_col = mix(water_col, vec3(0.88, 0.96, 0.98), foam * 0.75);
                        ALBEDO = water_col;
                        ROUGHNESS = mix(mix(0.14, 0.04, fres), 0.42, far_damp);
                        METALLIC = 0.08;
                        SPECULAR = mix(0.75, 0.24, far_damp);
                        ALPHA = clamp(max(COLOR.a, foam * 0.85), 0.45, 0.94);
                    }
                    """
            }
        };
        mat.SetShaderParameter("u_sphere_center", new GVector3(sc.X, sc.Y, sc.Z));
        return mat;
    }

    private ShaderMaterial CreateRadialChunkWaterShaderMaterial(in HollowSphereConfig config)
    {
        SVector3 sc = config.SphereCenter;
        var mat = new ShaderMaterial
        {
            Shader = new Shader
            {
                Code = $$"""
                    shader_type spatial;
                    render_mode blend_mix, depth_draw_opaque, cull_disabled, diffuse_burley, specular_schlick_ggx;
                    uniform vec3 u_sphere_center = vec3(0.0, 0.0, 0.0);
                    varying vec3 v_world_pos;
                    {{RadialGlslNoise}}
                    void vertex() {
                        v_world_pos = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
                    }
                    void fragment() {
                        vec3 radial_up = normalize(u_sphere_center - v_world_pos);
                        vec3 up_ref = abs(radial_up.y) < 0.9 ? vec3(0.0, 1.0, 0.0) : vec3(1.0, 0.0, 0.0);
                        vec3 t1 = normalize(cross(up_ref, radial_up));
                        vec3 t2 = cross(radial_up, t1);
                        vec3 p_wave = v_world_pos * 0.22 + vec3(TIME * 0.35, 0.0, TIME * 0.24);
                        float w0 = fbm3(p_wave);
                        float wx = fbm3(p_wave + t1 * 0.25);
                        float wz = fbm3(p_wave + t2 * 0.25);
                        vec3 wave_n = normalize(radial_up + (t1 * (w0 - wx) + t2 * (w0 - wz)) * 1.65);
                        NORMAL = normalize((VIEW_MATRIX * vec4(wave_n, 0.0)).xyz);
                        vec3 view_dir = normalize(CAMERA_POSITION_WORLD - v_world_pos);
                        float fres = pow(1.0 - max(dot(wave_n, view_dir), 0.0), 4.0);
                        vec3 base_water = mix(vec3(0.08, 0.42, 0.56), vec3(0.46, 0.80, 0.90), fres * 0.62);
                        ALBEDO = base_water;
                        ROUGHNESS = mix(0.12, 0.04, fres);
                        METALLIC = 0.06;
                        SPECULAR = 0.90;
                        ALPHA = clamp(mix(0.72, 0.92, fres), 0.70, 0.94);
                    }
                    """
            }
        };
        mat.SetShaderParameter("u_sphere_center", new GVector3(sc.X, sc.Y, sc.Z));
        return mat;
    }
}
