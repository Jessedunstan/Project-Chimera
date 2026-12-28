using System;
using Chimera.Core.HollowEarthRadial;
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
        const float shellBiasMeters = 0.75f;
        int stride = faceSegs + 1;
        var pts = new GVector3[stride * stride];
        var norms = new GVector3[stride * stride];
        var cols = new GColor[stride * stride];

        ReadOnlySpan<SVector3> faceNormals = [SVector3.UnitX, -SVector3.UnitX, SVector3.UnitY, -SVector3.UnitY, SVector3.UnitZ, -SVector3.UnitZ];
        ReadOnlySpan<SVector3> faceAxisU = [SVector3.UnitZ, -SVector3.UnitZ, SVector3.UnitX, SVector3.UnitX, -SVector3.UnitX, SVector3.UnitX];
        ReadOnlySpan<SVector3> faceAxisV = [SVector3.UnitY, SVector3.UnitY, -SVector3.UnitZ, SVector3.UnitZ, SVector3.UnitY, SVector3.UnitY];

        float waterTableR = config.InnerRadius + 0.35f;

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
                    float localR = HollowSphereGenerator.EvaluateLocalInnerRadius(in config, dir);
                    float shellR = localR + shellBiasMeters;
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
                        float depthT = Math.Clamp((localR - waterTableR) / 10.0f, 0.0f, 1.0f);
                        rgb = SVector3.Lerp(new SVector3(0.08f, 0.34f, 0.44f), new SVector3(0.03f, 0.14f, 0.28f), depthT);
                    }
                    else
                    {
                        rgb = biome switch
                        {
                            HollowBiomeKind.EmeraldJungle => SVector3.Lerp(new SVector3(0.11f, 0.34f, 0.14f), new SVector3(0.22f, 0.48f, 0.18f), moist),
                            HollowBiomeKind.RedwoodHighlands => SVector3.Lerp(new SVector3(0.16f, 0.28f, 0.13f), new SVector3(0.28f, 0.24f, 0.15f), slope),
                            HollowBiomeKind.SunlitMesa => SVector3.Lerp(new SVector3(0.66f, 0.42f, 0.20f), new SVector3(0.48f, 0.26f, 0.14f), slope),
                            HollowBiomeKind.VolcanicBasalt => SVector3.Lerp(new SVector3(0.10f, 0.09f, 0.11f), new SVector3(0.24f, 0.14f, 0.12f), Math.Clamp(inwardH / 90.0f, 0.0f, 1.0f)),
                            HollowBiomeKind.AmethystCrystalGrove => SVector3.Lerp(new SVector3(0.20f, 0.22f, 0.28f), new SVector3(0.42f, 0.24f, 0.56f), moist),
                            _ => new SVector3(0.28f, 0.30f, 0.34f)
                        };

                        if (inwardH > 26.0f && biome != HollowBiomeKind.VolcanicBasalt)
                        {
                            float rockT = Math.Clamp((inwardH - 26.0f) / 24.0f, 0.0f, 1.0f);
                            rgb = SVector3.Lerp(rgb, new SVector3(0.32f, 0.34f, 0.38f), rockT);
                        }
                        if (inwardH > 48.0f && biome != HollowBiomeKind.VolcanicBasalt && slope < 0.55f)
                        {
                            float snowT = Math.Clamp((inwardH - 48.0f) / 24.0f, 0.0f, 1.0f);
                            rgb = SVector3.Lerp(rgb, new SVector3(0.88f, 0.92f, 0.98f), snowT);
                        }
                        if (slope > 0.38f && inwardH <= 48.0f)
                        {
                            rgb = SVector3.Lerp(rgb, new SVector3(0.22f, 0.21f, 0.20f), Math.Clamp((slope - 0.38f) * 1.6f, 0.0f, 0.85f));
                        }
                    }

                    cols[idx] = new GColor(rgb.X, rgb.Y, rgb.Z, 1.0f);
                }
            }

            for (int iy = 0; iy < faceSegs; iy++)
            {
                for (int ix = 0; ix < faceSegs; ix++)
                {
                    int i00 = (iy * stride) + ix, i10 = i00 + 1, i01 = ((iy + 1) * stride) + ix, i11 = i01 + 1;
                    EmitHollowInwardCwTri(st, pts[i00], pts[i01], pts[i11], norms[i00], norms[i01], norms[i11], cols[i00], cols[i01], cols[i11]);
                    EmitHollowInwardCwTri(st, pts[i00], pts[i11], pts[i10], norms[i00], norms[i11], norms[i10], cols[i00], cols[i11], cols[i10]);
                }
            }
        }
        return st.Commit();
    }

    private static void EmitHollowInwardCwTri(
        SurfaceTool st,
        GVector3 a, GVector3 b, GVector3 c,
        GVector3 nA, GVector3 nB, GVector3 nC,
        GColor colA, GColor colB, GColor colC)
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
        }

        st.SetNormal(nA); st.SetColor(colA); st.AddVertex(a);
        st.SetNormal(nB); st.SetColor(colB); st.AddVertex(b);
        st.SetNormal(nC); st.SetColor(colC); st.AddVertex(c);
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
}
