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
        const float shellBiasMeters = 6.0f;
        int stride = faceSegs + 1;
        var pts = new GVector3[stride * stride];
        var norms = new GVector3[stride * stride];
        var cols = new GColor[stride * stride];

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

                        // Wet-sand / damp-bank shoreline band just above waterTableR
                        float aboveWater = waterTableR - localR;
                        if (aboveWater < 1.85f && slope < 0.65f)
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
                            rgb = SVector3.Lerp(rgb, new SVector3(0.32f, 0.34f, 0.38f), rockT);
                        }
                        if (inwardH > snowStartH && biome == HollowBiomeKind.AlpinePeaks && slope < 0.55f)
                        {
                            float snowT = Math.Clamp((inwardH - snowStartH) / 24.0f, 0.0f, 1.0f);
                            rgb = SVector3.Lerp(rgb, new SVector3(0.84f, 0.89f, 0.95f), snowT);
                        }
                        if (slope > 0.38f && (inwardH <= snowStartH || biome != HollowBiomeKind.AlpinePeaks))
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

    private static ShaderMaterial CreateRadialFarShellShaderMaterial(in HollowSphereConfig config)
    {
        SVector3 c = config.SphereCenter;
        var farShader = new Shader
        {
            Code = """
                shader_type spatial;
                render_mode blend_mix, depth_draw_opaque, cull_back, diffuse_burley, specular_schlick_ggx;
                uniform vec3 u_sphere_center = vec3(0.0);
                uniform vec3 u_player_pos = vec3(0.0);
                uniform float u_inner_hole_radius = 44.0;
                uniform float u_inner_radius = 5000.0;
                varying vec3 v_world_pos;
                varying vec3 v_local_pos;
                varying vec3 v_world_normal;
                float fh3(vec3 p) { p = fract(p * vec3(0.1031, 0.1030, 0.0973)); p += dot(p, p.yxz + 33.33); return fract((p.x + p.y) * p.z); }
                float fn3(vec3 p) {
                    vec3 i = floor(p); vec3 f = fract(p); f = f * f * (3.0 - 2.0 * f);
                    return mix(mix(mix(fh3(i), fh3(i + vec3(1,0,0)), f.x), mix(fh3(i + vec3(0,1,0)), fh3(i + vec3(1,1,0)), f.x), f.y),
                               mix(mix(fh3(i + vec3(0,0,1)), fh3(i + vec3(1,0,1)), f.x), mix(fh3(i + vec3(0,1,1)), fh3(i + vec3(1,1,1)), f.x), f.y), f.z);
                }
                void vertex() {
                    v_local_pos = VERTEX; v_world_pos = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
                    v_world_normal = normalize((MODEL_MATRIX * vec4(NORMAL, 0.0)).xyz);
                }
                void fragment() {
                    float view_dist = distance(v_world_pos, u_player_pos);
                    if (view_dist < u_inner_hole_radius) discard;

                    vec3 radial_up = normalize(-v_local_pos);
                    vec3 w_n = normalize(v_world_normal);
                    float radial_dist = length(v_world_pos - u_sphere_center);
                    float is_water = step(u_inner_radius + 0.35, radial_dist);

                    // Orthogonal tangent frame on sphere for two-scale normal perturbation
                    vec3 up_ref = abs(radial_up.y) < 0.9 ? vec3(0.0, 1.0, 0.0) : vec3(1.0, 0.0, 0.0);
                    vec3 t1 = normalize(cross(up_ref, radial_up));
                    vec3 t2 = cross(radial_up, t1);

                    // Fast 2-octave noise + two-scale tangent finite-difference normals (no heavy 3-octave FBM loops)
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
                    vec3 pert_world = (t1 * ((m0 - mx) * 1.25 + (d0 - dx) * 0.60) + t2 * ((m0 - mz) * 1.25 + (d0 - dz) * 0.60)) * (1.0 - is_water * 0.88);
                    vec3 n_world_pert = normalize(w_n + pert_world);
                    NORMAL = normalize((VIEW_MATRIX * vec4(n_world_pert, 0.0)).xyz);

                    // Analytic drifting cloud-shadow mottling projected radially from Dragon Sun
                    vec3 c_dir = normalize(v_world_pos - u_sphere_center);
                    float cs1 = sin(c_dir.x * 11.0 + c_dir.z * 7.0 + TIME * 0.015) * cos(c_dir.y * 9.0 - c_dir.x * 5.0 - TIME * 0.010);
                    float cs2 = sin(c_dir.z * 19.0 - c_dir.y * 13.0 + TIME * 0.022) * cos(c_dir.x * 17.0 + c_dir.y * 11.0);
                    float cloud_shadow = mix(0.64, 1.0, smoothstep(-0.35, 0.45, cs1 * 0.65 + cs2 * 0.35));

                    float slope_dot = clamp(dot(n_world_pert, radial_up), 0.0, 1.0);
                    float sun_shade = clamp((0.64 + 0.32 * slope_dot + (fbm2 - 0.5) * 0.22) * cloud_shadow, 0.28, 0.96);
                    float water_ripple = clamp(0.90 + 0.10 * sin(v_world_pos.x * 0.03 + v_world_pos.z * 0.03 + m0 * 4.0), 0.76, 0.98);
                    vec3 lit_col = clamp(COLOR.rgb * mix(sun_shade, water_ripple * mix(0.82, 1.0, cloud_shadow), is_water), 0.0, 1.0);

                    // Dual-term Pandora teal-emerald height-fog + balanced Henyey-Greenstein Mie sun-scatter (<= 0.35)
                    float height_above_sea = (u_inner_radius + 0.35) - radial_dist;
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

                    vec3 humid_basin_col = vec3(0.08, 0.32, 0.34);
                    vec3 warm_aerial_col = mix(vec3(0.11, 0.34, 0.38), vec3(0.62, 0.54, 0.38), mie);
                    vec3 fog_col = clamp(mix(warm_aerial_col, humid_basin_col, clamp(basin_mist * 1.35, 0.0, 0.85)), 0.0, 1.0);

                    float ridge_glow = clamp(smoothstep(24.0, 72.0, height_above_sea) * smoothstep(0.40, 0.88, slope_dot) * (0.05 + 0.14 * mie) * cloud_shadow, 0.0, 0.16);
                    ALBEDO = clamp(mix(lit_col, fog_col, total_fog), 0.0, 1.0);
                    EMISSION = clamp((fog_col * total_fog * 0.14) + (vec3(0.88, 0.72, 0.44) * ridge_glow), 0.0, 0.35);
                    ROUGHNESS = mix(0.88, 0.16, is_water);
                    METALLIC = 0.0;
                    SPECULAR = mix(0.22, 0.78, is_water);
                }
                """
        };
        var mat = new ShaderMaterial { Shader = farShader };
        mat.SetShaderParameter("u_sphere_center", new GVector3(c.X, c.Y, c.Z));
        mat.SetShaderParameter("u_inner_hole_radius", RadialFarShellHoleRadiusMeters);
        mat.SetShaderParameter("u_inner_radius", config.InnerRadius);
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
                    float wet_band = smoothstep(u_water_radius - 1.85 + shore_jitter, u_water_radius + 0.35 + shore_jitter, radial_dist);
                    float wet_mask = wet_band * (1.0 - smoothstep(u_water_radius + 10.0, u_water_radius + 22.0, radial_dist));

                    float crevice = smoothstep(0.08, 0.68, n_macro * 0.42 + n0 * 0.32 + n1 * 0.18 + n2 * 0.08);
                    float ao_factor = mix(0.58, 1.0, crevice) * mix(0.74, 1.0, smoothstep(0.18, 0.75, up_dot));

                    // Decode material class from COLOR.rgb + slope + inward_h
                    vec3 raw_col = COLOR.rgb;
                    float max_c = max(raw_col.r, max(raw_col.g, raw_col.b));
                    float min_c = min(raw_col.r, min(raw_col.g, raw_col.b));
                    float sat = max_c > 0.001 ? (max_c - min_c) / max_c : 0.0;
                    bool is_snow_or_ice = (raw_col.r > 0.80 && raw_col.g > 0.82 && raw_col.b > 0.85) || (raw_col.b > raw_col.r * 1.10 && raw_col.b > 0.70);
                    bool is_water = (raw_col.b > raw_col.r * 1.15 && raw_col.b > raw_col.g * 1.05 && raw_col.b > 0.45);
                    bool is_crystal_or_ore = (sat >= 0.58);

                    float amethyst_w = (!is_snow_or_ice && !is_water && !is_crystal_or_ore) ? clamp(u_amethyst_mist, 0.0, 1.0) : 0.0;
                    float mesa_w = (!is_snow_or_ice && !is_water && !is_crystal_or_ore)
                        ? smoothstep(0.56, 0.72, raw_col.r) * smoothstep(1.03, 1.12, raw_col.r / max(raw_col.g, 0.01)) * smoothstep(1.10, 1.24, raw_col.g / max(raw_col.b, 0.01)) * (1.0 - amethyst_w)
                        : 0.0;
                    float volcanic_w = (!is_snow_or_ice && !is_water && !is_crystal_or_ore)
                        ? (1.0 - smoothstep(0.24, 0.36, max_c)) * smoothstep(0.92, 1.04, raw_col.b / max(raw_col.r, 0.01)) * (1.0 - amethyst_w)
                        : 0.0;
                    float obsidian_w = volcanic_w * (1.0 - smoothstep(0.12, 0.20, max_c));
                    float emerald_w = (!is_snow_or_ice && !is_water && !is_crystal_or_ore)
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

                    // 2. Volcanic / Basalt: glassy obsidian specular highlights, cooled ropey pahoehoe ripples, ash-dusted crevices, low fissure embers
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

                    float glass_w = clamp(max(obsidian_w, smoothstep(0.15, 0.58, n_macro_s) * (1.0 - fissure_mask) * smoothstep(0.36, 0.74, n0)), 0.0, 1.0);
                    float ash_mask = clamp((1.0 - smoothstep(0.04, 0.34, crack_dist)) * (0.45 + 0.55 * n1) * 0.78 + (1.0 - rope_crest) * 0.28 * flow_mask, 0.0, 1.0) * (1.0 - glass_w * 0.75);
                    float pock = smoothstep(0.68, 0.90, n1 * 0.6 + n2 * 0.4) * (1.0 - glass_w);

                    vec3 basalt_col = mix(vec3(0.11, 0.11, 0.13), vec3(0.035, 0.042, 0.068), glass_w);
                    basalt_col = mix(basalt_col, vec3(0.24, 0.23, 0.22), ash_mask * 0.62);
                    basalt_col = mix(basalt_col, vec3(0.18, 0.12, 0.11), pock * 0.42);
                    vec3 volc_col = mix(raw_col, basalt_col * mix(0.42, 1.08, 1.0 - fissure_mask * 0.72), 0.76);
                    vec3 volc_grad = fracture_grad + rope_grad * 0.045 + fbm_micro_grad * mix(1.05, 0.38, glass_w);
                    float volc_rough = clamp(mix(0.90, 0.12, glass_w) + ash_mask * 0.14 - (n2 - 0.5) * 0.08 * glass_w - (n3 - 0.5) * 0.05 * glass_w, 0.08, 0.96);
                    float volc_spec = mix(0.18, 0.82, glass_w);

                    float low_fissure = (1.0 - smoothstep(1.5, 16.0, max(0.0, inward_h))) * fissure_mask * smoothstep(0.35, 0.82, n1);
                    float ember_w = low_fissure * (0.76 + 0.24 * sin(TIME * 1.8 + n_macro_s * 6.28318)) * (1.0 - wet_mask);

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
                    am_ground = mix(am_ground, vein_col, vein_mask * 0.58);
                    vec3 am_grad = g0 * 0.05 + g1 * 0.024 + g2 * 0.0075 + g3 * 0.0018;

                    vec3 base_albedo = (is_snow_or_ice || is_water || is_crystal_or_ore)
                        ? raw_col * (1.0 + (n_micro - 0.5) * 0.24)
                        : (mesa_col * mesa_w + volc_col * volcanic_w + emerald_col * emerald_w + am_ground * amethyst_w);

                    if (!is_snow_or_ice && !is_crystal_or_ore && !is_water && u_biome_tint_strength > 0.01) {
                        base_albedo = mix(base_albedo, u_biome_tint, u_biome_tint_strength);
                    }

                    // Alpine-only snow: active strictly when Core COLOR.rgb matches true snow/ice
                    float alpine_w = (raw_col.r > 0.80 && raw_col.g > 0.82 && raw_col.b > 0.85)
                        ? smoothstep(u_snow_start_h, u_snow_start_h + 24.0, inward_h) * smoothstep(0.48, 0.74, up_dot + n0_s * 0.07)
                        : 0.0;
                    float tuft = smoothstep(0.24, 0.80, n1 * 0.45 + n2 * 0.35 + n3 * 0.20);
                    base_albedo = mix(base_albedo, mix(vec3(0.80, 0.86, 0.94), vec3(0.92, 0.96, 1.00), tuft), alpine_w * 0.55);

                    // Analytical tangent-plane normal perturbation (zero finite-difference pixelation)
                    vec3 combined_grad = (is_snow_or_ice || is_water || is_crystal_or_ore)
                        ? fbm_micro_grad * 0.75
                        : (mesa_grad * mesa_w + volc_grad * volcanic_w + emerald_grad * emerald_w + am_grad * amethyst_w);
                    vec3 tang_grad = combined_grad - world_n * dot(combined_grad, world_n);
                    float grad_len = length(tang_grad);
                    if (grad_len > 0.0001) {
                        tang_grad *= (min(grad_len, 0.88) / grad_len);
                    }
                    float bump_atten = (1.0 - alpine_w * 0.65) * (is_water ? 0.08 : 1.0);
                    vec3 n_world_pert = normalize(world_n - tang_grad * bump_atten);
                    NORMAL = normalize((VIEW_MATRIX * vec4(n_world_pert, 0.0)).xyz);

                    vec3 final_albedo = base_albedo * mix(1.0, 0.54, wet_mask);
                    vec3 final_emission = is_crystal_or_ore ? raw_col * 0.18 : vec3(0.0);
                    final_emission += vec3(1.0, 0.28, 0.04) * (ember_w * volcanic_w * 0.55);
                    final_emission += vein_col * (vein_mask * amethyst_w * 0.48 * vein_pulse);

                    if (u_amethyst_mist > 0.01 && !is_snow_or_ice && !is_water) {
                        float inward_h_local = inward_h - 2.0;
                        float height_att = exp(-max(0.0, inward_h_local) * 0.22);
                        float crevice_hug = mix(1.0, 0.35, crevice);
                        float drift = 0.65 + 0.35 * sin(n0 * 6.28318 + TIME * 0.45);
                        float mist_w = clamp(u_amethyst_mist * height_att * crevice_hug * smoothstep(0.62, 0.06, slope) * drift, 0.0, 1.0);
                        vec3 mist_col = vec3(0.45, 0.14, 0.78);
                        float mist_scatter = mix(0.28, 0.48, n1);
                        final_albedo = mix(final_albedo, mist_col, mist_w * 0.38);
                        final_emission += mist_col * mist_w * mist_scatter;
                    }

                    float mesa_rough = mix(0.92, 0.78, flat_w * r_ridge);
                    float emerald_rough = mix(0.92, 0.80, cliff_w) - pebble * 0.06;
                    float am_rough = mix(0.76, 0.18, facet_spec);
                    float mat_rough = mesa_rough * mesa_w + volc_rough * volcanic_w + emerald_rough * emerald_w + am_rough * amethyst_w;
                    float mat_spec = 0.24 * mesa_w + volc_spec * volcanic_w + mix(0.18, 0.30, cliff_w) * emerald_w + mix(0.30, 0.82, facet_spec) * amethyst_w;
                    if (is_snow_or_ice || is_crystal_or_ore) {
                        mat_rough = 0.52;
                        mat_spec = 0.48;
                    }

                    ALBEDO = clamp(final_albedo, 0.0, 1.0);
                    EMISSION = clamp(final_emission, 0.0, 1.0);
                    AO = ao_factor;
                    ROUGHNESS = is_water ? 0.12 : clamp(mix(mat_rough - (n_micro - 0.5) * 0.06, 0.24, wet_mask), 0.08, 0.96);
                    METALLIC = 0.0;
                    SPECULAR = is_water ? 0.78 : mix(mat_spec, 0.62, wet_mask);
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
}
