using System;
using System.Threading.Tasks;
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

    private static void BuildProceduralRadialInnerCavernShellQuadrants(
        in HollowSphereConfig config,
        int faceSegs,
        ArrayMesh[] outMeshes,
        GVector3[] outWorldCenters,
        float[] outRadii)
    {
        const float shellBiasMeters = 18.0f;
        float stepRad = 1.85f / faceSegs;
        int quadSegs = Math.Max(4, faceSegs / 2);
        int qStride = quadSegs + 1;
        int vertCount = qStride * qStride;

        ReadOnlySpan<SVector3> faceNormals = [SVector3.UnitX, -SVector3.UnitX, SVector3.UnitY, -SVector3.UnitY, SVector3.UnitZ, -SVector3.UnitZ];
        ReadOnlySpan<SVector3> faceAxisU = [SVector3.UnitZ, -SVector3.UnitZ, SVector3.UnitX, SVector3.UnitX, -SVector3.UnitX, SVector3.UnitX];
        ReadOnlySpan<SVector3> faceAxisV = [SVector3.UnitY, SVector3.UnitY, -SVector3.UnitZ, SVector3.UnitZ, SVector3.UnitY, SVector3.UnitY];

        float waterTableR = config.InnerRadius + 0.35f;
        float rockStartH = MathF.Max(26.0f, config.ReliefAmplitude * 0.55f);
        float snowStartH = MathF.Max(48.0f, config.ReliefAmplitude * 0.88f);
        GVector3 sphereCenter = new(config.SphereCenter.X, config.SphereCenter.Y, config.SphereCenter.Z);

        var quadPts = new GVector3[RadialShellQuadrantCount][];
        var quadNorms = new GVector3[RadialShellQuadrantCount][];
        var quadCols = new GColor[RadialShellQuadrantCount][];
        var quadUvs = new GVector2[RadialShellQuadrantCount][];
        var quadUv2s = new GVector2[RadialShellQuadrantCount][];
        var quadIndices = new int[RadialShellQuadrantCount][];
        HollowSphereConfig cfg = config;
        SVector3[] fnArr = faceNormals.ToArray();
        SVector3[] fuArr = faceAxisU.ToArray();
        SVector3[] fvArr = faceAxisV.ToArray();

        Parallel.For(0, RadialShellQuadrantCount, q =>
        {
            int f = q >> 2;
            int qy = (q >> 1) & 1;
            int qx = q & 1;
            SVector3 fn = fnArr[f], fu = fuArr[f], fv = fvArr[f];
            float u0 = qx == 0 ? -1.0f : 0.0f;
            float u1 = qx == 0 ? 0.0f : 1.0f;
            float v0 = qy == 0 ? -1.0f : 0.0f;
            float v1 = qy == 0 ? 0.0f : 1.0f;

            var pts = new GVector3[vertCount];
            var norms = new GVector3[vertCount];
            var cols = new GColor[vertCount];
            var uvs = new GVector2[vertCount];
            var uv2s = new GVector2[vertCount];
            GVector3 minB = new(float.MaxValue, float.MaxValue, float.MaxValue);
            GVector3 maxB = new(float.MinValue, float.MinValue, float.MinValue);

            for (int iy = 0; iy <= quadSegs; iy++)
            {
                float tv = v0 + ((v1 - v0) * iy / quadSegs);
                for (int ix = 0; ix <= quadSegs; ix++)
                {
                    float tu = u0 + ((u1 - u0) * ix / quadSegs);
                    SVector3 dir = SVector3.Normalize(fn + (fu * tu) + (fv * tv));
                    SVector3 refAxis = MathF.Abs(dir.Y) < 0.9f ? SVector3.UnitY : SVector3.UnitX;
                    SVector3 t1 = SVector3.Normalize(SVector3.Cross(refAxis, dir));
                    SVector3 t2 = SVector3.Normalize(SVector3.Cross(dir, t1));
                    float localR = HollowSphereGenerator.EvaluateLocalInnerRadius(in cfg, dir);
                    float rMax = MathF.Max(
                        localR,
                        MathF.Max(
                            MathF.Max(
                                HollowSphereGenerator.EvaluateLocalInnerRadius(in cfg, SVector3.Normalize(dir + (t1 * stepRad))),
                                HollowSphereGenerator.EvaluateLocalInnerRadius(in cfg, SVector3.Normalize(dir - (t1 * stepRad)))),
                            MathF.Max(
                                HollowSphereGenerator.EvaluateLocalInnerRadius(in cfg, SVector3.Normalize(dir + (t2 * stepRad))),
                                HollowSphereGenerator.EvaluateLocalInnerRadius(in cfg, SVector3.Normalize(dir - (t2 * stepRad))))));
                    float shellR = rMax + shellBiasMeters;
                    int idx = (iy * qStride) + ix;
                    GVector3 p = new(dir.X * shellR, dir.Y * shellR, dir.Z * shellR);
                    pts[idx] = p;
                    if (p.X < minB.X) minB.X = p.X;
                    if (p.Y < minB.Y) minB.Y = p.Y;
                    if (p.Z < minB.Z) minB.Z = p.Z;
                    if (p.X > maxB.X) maxB.X = p.X;
                    if (p.Y > maxB.Y) maxB.Y = p.Y;
                    if (p.Z > maxB.Z) maxB.Z = p.Z;

                    SVector3 epsU = SVector3.Normalize(dir + (fu * 0.004f)), epsV = SVector3.Normalize(dir + (fv * 0.004f));
                    SVector3 p0 = dir * localR;
                    SVector3 pU = epsU * HollowSphereGenerator.EvaluateLocalInnerRadius(in cfg, epsU);
                    SVector3 pV = epsV * HollowSphereGenerator.EvaluateLocalInnerRadius(in cfg, epsV);
                    SVector3 geomN = SVector3.Cross(pU - p0, pV - p0);
                    if (SVector3.Dot(geomN, -dir) < 0.0f) geomN = -geomN;
                    SVector3 nInward = geomN.LengthSquared() > 1e-8f ? SVector3.Normalize(geomN) : -dir;
                    norms[idx] = new GVector3(nInward.X, nInward.Y, nInward.Z);

                    float inwardH = cfg.InnerRadius - localR;
                    float slope = 1.0f - Math.Clamp(SVector3.Dot(nInward, -dir), 0.0f, 1.0f);
                    HollowBiomeKind biome = HollowSphereGenerator.EvaluateBiomeAt(in cfg, dir, out _, out float moist, out _);
                    SVector3 rgb = EvaluateFarLodSurfaceColor(biome, localR, waterTableR, inwardH, rockStartH, snowStartH, moist, slope);
                    float isWater01 = localR > waterTableR ? 1.0f : 0.0f;
                    float heightAboveSea = waterTableR - localR;
                    cols[idx] = new GColor(rgb.X, rgb.Y, rgb.Z, isWater01);
                    uvs[idx] = new GVector2(heightAboveSea, moist);
                    uv2s[idx] = new GVector2(isWater01, slope);
                }
            }

            var indices = new int[quadSegs * quadSegs * 6];
            int w = 0;
            for (int iy = 0; iy < quadSegs; iy++)
            {
                for (int ix = 0; ix < quadSegs; ix++)
                {
                    int i00 = (iy * qStride) + ix, i10 = i00 + 1, i01 = ((iy + 1) * qStride) + ix, i11 = i01 + 1;
                    EmitIndexedInwardCwTri(pts, i00, i01, i11, indices, ref w);
                    EmitIndexedInwardCwTri(pts, i00, i11, i10, indices, ref w);
                }
            }
            if (w != indices.Length) Array.Resize(ref indices, w);

            quadPts[q] = pts;
            quadNorms[q] = norms;
            quadCols[q] = cols;
            quadUvs[q] = uvs;
            quadUv2s[q] = uv2s;
            quadIndices[q] = indices;
            GVector3 c = (minB + maxB) * 0.5f;
            outWorldCenters[q] = sphereCenter + c;
            outRadii[q] = ((maxB - minB) * 0.5f).Length() + 16.0f;
        });

        var arrays = new global::Godot.Collections.Array();
        arrays.Resize((int)Mesh.ArrayType.Max);
        for (int q = 0; q < RadialShellQuadrantCount; q++)
        {
            var mesh = new ArrayMesh();
            if (quadIndices[q].Length > 0)
            {
                arrays[(int)Mesh.ArrayType.Vertex] = quadPts[q];
                arrays[(int)Mesh.ArrayType.Normal] = quadNorms[q];
                arrays[(int)Mesh.ArrayType.Color] = quadCols[q];
                arrays[(int)Mesh.ArrayType.TexUV] = quadUvs[q];
                arrays[(int)Mesh.ArrayType.TexUV2] = quadUv2s[q];
                arrays[(int)Mesh.ArrayType.Index] = quadIndices[q];
                mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays);
            }
            outMeshes[q] = mesh;
        }
    }

    private static void EmitIndexedInwardCwTri(GVector3[] vPts, int ia, int ib, int ic, int[] outIdx, ref int w)
    {
        GVector3 a = vPts[ia], b = vPts[ib], c = vPts[ic];
        GVector3 cross = (b - a).Cross(c - a);
        if (cross.LengthSquared() < 1e-10f) return;
        GVector3 outwardDir = (a + b + c) / 3.0f;
        if (cross.Dot(outwardDir) < 0.0f) (ib, ic) = (ic, ib);
        outIdx[w++] = ia; outIdx[w++] = ib; outIdx[w++] = ic;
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
        float waterTableR = config.InnerRadius + 0.35f;
        int stride = faceSegs + 1;
        int vertPerFace = stride * stride;
        int maxIdxPerFace = faceSegs * faceSegs * 6;

        var facePts = new GVector3[6][];
        var faceNorms = new GVector3[6][];
        var faceCols = new GColor[6][];
        var faceUvs = new GVector2[6][];
        var faceUv2s = new GVector2[6][];
        var faceIndices = new int[6][];
        var faceIndexCounts = new int[6];
        HollowSphereConfig cfg = config;

        Parallel.For(0, 6, face =>
        {
            var pts = new GVector3[vertPerFace];
            var norms = new GVector3[vertPerFace];
            var cols = new GColor[vertPerFace];
            var uvs = new GVector2[vertPerFace];
            var uv2s = new GVector2[vertPerFace];
            var subDepths = new float[vertPerFace];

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
                    float localR = HollowSphereGenerator.EvaluateLocalInnerRadius(in cfg, dir);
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

            var indices = new int[maxIdxPerFace];
            int idxWrite = 0;

            static void EmitIndexedCwTri(GVector3[] vPts, int ia, int ib, int ic, int[] outIdx, ref int w)
            {
                GVector3 a = vPts[ia];
                GVector3 b = vPts[ib];
                GVector3 c = vPts[ic];
                GVector3 cross = (b - a).Cross(c - a);
                if (cross.LengthSquared() < 1e-10f) return;
                GVector3 outwardDir = (a + b + c) / 3.0f;
                if (cross.Dot(outwardDir) < 0.0f)
                {
                    (ib, ic) = (ic, ib);
                }
                outIdx[w++] = ia;
                outIdx[w++] = ib;
                outIdx[w++] = ic;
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
                    EmitIndexedCwTri(pts, i00, i01, i11, indices, ref idxWrite);
                    EmitIndexedCwTri(pts, i00, i11, i10, indices, ref idxWrite);
                }
            }

            facePts[face] = pts;
            faceNorms[face] = norms;
            faceCols[face] = cols;
            faceUvs[face] = uvs;
            faceUv2s[face] = uv2s;
            faceIndices[face] = indices;
            faceIndexCounts[face] = idxWrite;
        });

        int totalIndices = 0;
        for (int f = 0; f < 6; f++) totalIndices += faceIndexCounts[f];

        var mesh = new ArrayMesh();
        if (totalIndices == 0) return mesh;

        int totalVerts = vertPerFace * 6;
        var allPts = new GVector3[totalVerts];
        var allNorms = new GVector3[totalVerts];
        var allCols = new GColor[totalVerts];
        var allUvs = new GVector2[totalVerts];
        var allUv2s = new GVector2[totalVerts];
        var allIndices = new int[totalIndices];

        int idxOffset = 0;
        for (int f = 0; f < 6; f++)
        {
            int vertBase = f * vertPerFace;
            Array.Copy(facePts[f], 0, allPts, vertBase, vertPerFace);
            Array.Copy(faceNorms[f], 0, allNorms, vertBase, vertPerFace);
            Array.Copy(faceCols[f], 0, allCols, vertBase, vertPerFace);
            Array.Copy(faceUvs[f], 0, allUvs, vertBase, vertPerFace);
            Array.Copy(faceUv2s[f], 0, allUv2s, vertBase, vertPerFace);

            int fCount = faceIndexCounts[f];
            int[] fIdx = faceIndices[f];
            for (int k = 0; k < fCount; k++)
            {
                allIndices[idxOffset++] = vertBase + fIdx[k];
            }
        }

        var arrays = new global::Godot.Collections.Array();
        arrays.Resize((int)Mesh.ArrayType.Max);
        arrays[(int)Mesh.ArrayType.Vertex] = allPts;
        arrays[(int)Mesh.ArrayType.Normal] = allNorms;
        arrays[(int)Mesh.ArrayType.Color] = allCols;
        arrays[(int)Mesh.ArrayType.TexUV] = allUvs;
        arrays[(int)Mesh.ArrayType.TexUV2] = allUv2s;
        arrays[(int)Mesh.ArrayType.Index] = allIndices;
        mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays);
        return mesh;
    }

    private static void BuildProceduralRadialWaterShellQuadrants(
        in HollowSphereConfig config,
        int faceSegs,
        ArrayMesh?[] outMeshes,
        GVector3[] outWorldCenters,
        float[] outRadii)
    {
        float waterTableR = config.InnerRadius + 0.35f;
        int quadSegs = Math.Max(8, faceSegs / 2);
        int qStride = quadSegs + 1;
        int vertPerQuad = qStride * qStride;
        int maxIdxPerQuad = quadSegs * quadSegs * 6;
        GVector3 sphereCenter = new(config.SphereCenter.X, config.SphereCenter.Y, config.SphereCenter.Z);

        var quadPts = new GVector3[RadialShellQuadrantCount][];
        var quadNorms = new GVector3[RadialShellQuadrantCount][];
        var quadCols = new GColor[RadialShellQuadrantCount][];
        var quadUvs = new GVector2[RadialShellQuadrantCount][];
        var quadUv2s = new GVector2[RadialShellQuadrantCount][];
        var quadIndices = new int[RadialShellQuadrantCount][];
        var quadIndexCounts = new int[RadialShellQuadrantCount];
        HollowSphereConfig cfg = config;

        Parallel.For(0, RadialShellQuadrantCount, q =>
        {
            int face = q >> 2;
            int qy = (q >> 1) & 1;
            int qx = q & 1;
            float u0 = qx == 0 ? -1.0f : 0.0f;
            float u1 = qx == 0 ? 0.0f : 1.0f;
            float v0 = qy == 0 ? -1.0f : 0.0f;
            float v1 = qy == 0 ? 0.0f : 1.0f;

            var pts = new GVector3[vertPerQuad];
            var norms = new GVector3[vertPerQuad];
            var cols = new GColor[vertPerQuad];
            var uvs = new GVector2[vertPerQuad];
            var uv2s = new GVector2[vertPerQuad];
            var subDepths = new float[vertPerQuad];

            for (int iy = 0; iy <= quadSegs; iy++)
            {
                float v = v0 + ((v1 - v0) * iy / quadSegs);
                for (int ix = 0; ix <= quadSegs; ix++)
                {
                    float u = u0 + ((u1 - u0) * ix / quadSegs);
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
                    float localR = HollowSphereGenerator.EvaluateLocalInnerRadius(in cfg, dir);
                    float subDepth = localR - waterTableR;
                    int idx = (iy * qStride) + ix;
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

            var indices = new int[maxIdxPerQuad];
            int idxWrite = 0;
            GVector3 minB = new(float.MaxValue, float.MaxValue, float.MaxValue);
            GVector3 maxB = new(float.MinValue, float.MinValue, float.MinValue);

            for (int iy = 0; iy < quadSegs; iy++)
            {
                for (int ix = 0; ix < quadSegs; ix++)
                {
                    int i00 = (iy * qStride) + ix, i10 = i00 + 1, i01 = ((iy + 1) * qStride) + ix, i11 = i01 + 1;
                    if (subDepths[i00] <= -1.5f && subDepths[i10] <= -1.5f && subDepths[i01] <= -1.5f && subDepths[i11] <= -1.5f)
                    {
                        continue;
                    }
                    EmitIndexedInwardCwTri(pts, i00, i01, i11, indices, ref idxWrite);
                    EmitIndexedInwardCwTri(pts, i00, i11, i10, indices, ref idxWrite);
                    for (int k = 0; k < 4; k++)
                    {
                        GVector3 vp = pts[k == 0 ? i00 : (k == 1 ? i10 : (k == 2 ? i01 : i11))];
                        if (vp.X < minB.X) minB.X = vp.X;
                        if (vp.Y < minB.Y) minB.Y = vp.Y;
                        if (vp.Z < minB.Z) minB.Z = vp.Z;
                        if (vp.X > maxB.X) maxB.X = vp.X;
                        if (vp.Y > maxB.Y) maxB.Y = vp.Y;
                        if (vp.Z > maxB.Z) maxB.Z = vp.Z;
                    }
                }
            }

            quadPts[q] = pts;
            quadNorms[q] = norms;
            quadCols[q] = cols;
            quadUvs[q] = uvs;
            quadUv2s[q] = uv2s;
            quadIndices[q] = indices;
            quadIndexCounts[q] = idxWrite;
            if (idxWrite > 0)
            {
                outWorldCenters[q] = sphereCenter + ((minB + maxB) * 0.5f);
                outRadii[q] = ((maxB - minB) * 0.5f).Length() + 8.0f;
            }
            else
            {
                outWorldCenters[q] = sphereCenter;
                outRadii[q] = 0.0f;
            }
        });

        var arrays = new global::Godot.Collections.Array();
        arrays.Resize((int)Mesh.ArrayType.Max);
        for (int q = 0; q < RadialShellQuadrantCount; q++)
        {
            int idxCount = quadIndexCounts[q];
            if (idxCount <= 0)
            {
                outMeshes[q] = null;
                continue;
            }
            var finalIdx = new int[idxCount];
            Array.Copy(quadIndices[q], 0, finalIdx, 0, idxCount);
            arrays[(int)Mesh.ArrayType.Vertex] = quadPts[q];
            arrays[(int)Mesh.ArrayType.Normal] = quadNorms[q];
            arrays[(int)Mesh.ArrayType.Color] = quadCols[q];
            arrays[(int)Mesh.ArrayType.TexUV] = quadUvs[q];
            arrays[(int)Mesh.ArrayType.TexUV2] = quadUv2s[q];
            arrays[(int)Mesh.ArrayType.Index] = finalIdx;
            var mesh = new ArrayMesh();
            mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays);
            outMeshes[q] = mesh;
        }
    }

    private static ArrayMesh BuildProceduralRadialDragonSunFlareMesh(float sunCoreRadius, ulong seed)
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);

        const int loopCount = 30;
        const int arcSegs = 14;
        const int wispSegs = 8;
        ulong rng = HollowEarthSeedMirror.DeriveSubSeed(seed, "dragon_sun_flares"u8);

        static float Next01(ref ulong state)
        {
            state = HollowEarthSeedMirror.SplitMix64(state);
            return (state & 0xFFFFFFUL) / (float)0x1000000UL;
        }

        static void EmitDoubleSidedRibbonQuad(
            SurfaceTool s,
            GVector3 p00, GVector3 p01, GVector3 p10, GVector3 p11,
            GVector3 n0, GVector3 n1,
            GColor c,
            float u0, float u1)
        {
            GVector2 uv00 = new(u0, 0.0f);
            GVector2 uv01 = new(u0, 1.0f);
            GVector2 uv10 = new(u1, 0.0f);
            GVector2 uv11 = new(u1, 1.0f);

            s.SetNormal(n0); s.SetColor(c); s.SetUV(uv00); s.AddVertex(p00);
            s.SetNormal(n0); s.SetColor(c); s.SetUV(uv01); s.AddVertex(p01);
            s.SetNormal(n1); s.SetColor(c); s.SetUV(uv11); s.AddVertex(p11);

            s.SetNormal(n0); s.SetColor(c); s.SetUV(uv00); s.AddVertex(p00);
            s.SetNormal(n1); s.SetColor(c); s.SetUV(uv11); s.AddVertex(p11);
            s.SetNormal(n1); s.SetColor(c); s.SetUV(uv10); s.AddVertex(p10);
        }

        for (int i = 0; i < loopCount; i++)
        {
            float lon = Next01(ref rng) * MathF.Tau;
            float lat = (Next01(ref rng) * 2.0f - 1.0f) * 0.78f;
            float clat = MathF.Sqrt(MathF.Max(0.08f, 1.0f - lat * lat));
            GVector3 dirA = new GVector3(MathF.Cos(lon) * clat, lat, MathF.Sin(lon) * clat).Normalized();

            GVector3 upRef = MathF.Abs(dirA.Y) < 0.9f ? GVector3.Up : GVector3.Right;
            GVector3 tA = upRef.Cross(dirA).Normalized();
            GVector3 tB = dirA.Cross(tA).Normalized();
            float az = Next01(ref rng) * MathF.Tau;
            GVector3 spanTan = (tA * MathF.Cos(az) + tB * MathF.Sin(az)).Normalized();
            GVector3 orthoTan = dirA.Cross(spanTan).Normalized();

            float spanRad = 0.28f + Next01(ref rng) * 0.40f;
            GVector3 dirB = (dirA * MathF.Cos(spanRad) + spanTan * MathF.Sin(spanRad)).Normalized();

            float loopSeed01 = Next01(ref rng);
            float speedNorm = Next01(ref rng);
            float elevNorm = 0.28f + Next01(ref rng) * 0.72f;
            GColor loopCol = new(loopSeed01, speedNorm, elevNorm, 0.0f);

            // Crossed dual-ribbon prominence loop arc
            for (int plane = 0; plane < 2; plane++)
            {
                GVector3 prev0 = default, prev1 = default, prevN = default;
                float prevU = 0.0f;
                for (int sIdx = 0; sIdx <= arcSegs; sIdx++)
                {
                    float u = sIdx / (float)arcSegs;
                    float arcSin = MathF.Sin(u * MathF.PI);
                    GVector3 slerpDir = dirA.Lerp(dirB, u).Normalized();
                    float archLift = arcSin * sunCoreRadius * (0.20f + 0.34f * elevNorm);
                    GVector3 centerPt = slerpDir * (sunCoreRadius * 0.96f + archLift);
                    float halfW = sunCoreRadius * (0.042f + 0.048f * arcSin);

                    GVector3 ribbonSide = plane == 0
                        ? orthoTan
                        : slerpDir.Cross(orthoTan).Normalized();
                    if (ribbonSide.LengthSquared() < 1e-6f) ribbonSide = orthoTan;

                    GVector3 p0 = centerPt - ribbonSide * halfW;
                    GVector3 p1 = centerPt + ribbonSide * halfW;
                    if (sIdx > 0)
                    {
                        EmitDoubleSidedRibbonQuad(st, prev0, prev1, p0, p1, prevN, slerpDir, loopCol, prevU, u);
                    }
                    prev0 = p0;
                    prev1 = p1;
                    prevN = slerpDir;
                    prevU = u;
                }
            }

            // Companion detaching luminous wisp drifting outward from the prominence apex
            GVector3 apexDir = (dirA + dirB).Normalized();
            GColor wispCol = new(loopSeed01, speedNorm, elevNorm, 1.0f);
            for (int plane = 0; plane < 2; plane++)
            {
                GVector3 prev0 = default, prev1 = default, prevN = default;
                float prevU = 0.0f;
                for (int sIdx = 0; sIdx <= wispSegs; sIdx++)
                {
                    float u = sIdx / (float)wispSegs;
                    GVector3 wDir = (apexDir + spanTan * (u * 0.28f) + orthoTan * (MathF.Sin(u * MathF.PI) * 0.14f)).Normalized();
                    float baseR = sunCoreRadius * (1.22f + 0.22f * elevNorm + u * 0.52f);
                    GVector3 centerPt = wDir * baseR;
                    float halfW = sunCoreRadius * (0.035f + 0.055f * MathF.Sin(u * MathF.PI));
                    GVector3 ribbonSide = plane == 0 ? orthoTan : wDir.Cross(orthoTan).Normalized();
                    if (ribbonSide.LengthSquared() < 1e-6f) ribbonSide = orthoTan;

                    GVector3 p0 = centerPt - ribbonSide * halfW;
                    GVector3 p1 = centerPt + ribbonSide * halfW;
                    if (sIdx > 0)
                    {
                        EmitDoubleSidedRibbonQuad(st, prev0, prev1, p0, p1, prevN, wDir, wispCol, prevU, u);
                    }
                    prev0 = p0;
                    prev1 = p1;
                    prevN = wDir;
                    prevU = u;
                }
            }
        }

        return st.Commit();
    }

    private static void BuildProceduralRadialLowlandMistBlanketQuadrants(
        in HollowSphereConfig config,
        int faceSegs,
        ArrayMesh?[] outMeshes,
        GVector3[] outWorldCenters,
        float[] outRadii)
    {
        float waterTableR = config.InnerRadius + 0.35f;
        int quadSegs = Math.Max(14, faceSegs / 2);
        int qStride = quadSegs + 1;
        int vertPerLayer = qStride * qStride;
        int vertPerQuad = vertPerLayer * 2;
        int maxIdxPerQuad = quadSegs * quadSegs * 12;
        GVector3 sphereCenter = new(config.SphereCenter.X, config.SphereCenter.Y, config.SphereCenter.Z);

        var quadPts = new GVector3[RadialShellQuadrantCount][];
        var quadNorms = new GVector3[RadialShellQuadrantCount][];
        var quadCols = new GColor[RadialShellQuadrantCount][];
        var quadUvs = new GVector2[RadialShellQuadrantCount][];
        var quadIndices = new int[RadialShellQuadrantCount][];
        var quadIndexCounts = new int[RadialShellQuadrantCount];
        HollowSphereConfig cfg = config;

        static float SmoothStepMist(float e0, float e1, float x)
        {
            if (e1 <= e0) return x >= e0 ? 1.0f : 0.0f;
            float t = Math.Clamp((x - e0) / (e1 - e0), 0.0f, 1.0f);
            return t * t * (3.0f - (2.0f * t));
        }

        Parallel.For(0, RadialShellQuadrantCount, q =>
        {
            int face = q >> 2;
            int qy = (q >> 1) & 1;
            int qx = q & 1;
            float u0 = qx == 0 ? -1.0f : 0.0f;
            float u1 = qx == 0 ? 0.0f : 1.0f;
            float v0 = qy == 0 ? -1.0f : 0.0f;
            float v1 = qy == 0 ? 0.0f : 1.0f;

            var pts = new GVector3[vertPerQuad];
            var norms = new GVector3[vertPerQuad];
            var cols = new GColor[vertPerQuad];
            var uvs = new GVector2[vertPerQuad];
            var mistWeights = new float[vertPerLayer];

            for (int iy = 0; iy <= quadSegs; iy++)
            {
                float v = v0 + ((v1 - v0) * iy / quadSegs);
                for (int ix = 0; ix <= quadSegs; ix++)
                {
                    float u = u0 + ((u1 - u0) * ix / quadSegs);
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
                    float localR = HollowSphereGenerator.EvaluateLocalInnerRadius(in cfg, dir);
                    float heightAboveSea = waterTableR - localR;
                    HollowBiomeKind biome = HollowSphereGenerator.EvaluateBiomeAt(in cfg, dir, out _, out float moist, out _);

                    float lowEnter = SmoothStepMist(-6.5f, 0.5f, heightAboveSea);
                    float lowExit = 1.0f - SmoothStepMist(11.0f + moist * 6.0f, 30.0f + moist * 10.0f, heightAboveSea);
                    float biomeMult = biome switch
                    {
                        HollowBiomeKind.EmeraldJungle => 0.88f + 0.12f * moist,
                        HollowBiomeKind.AmethystCrystalGrove => 0.84f + 0.16f * moist,
                        HollowBiomeKind.RedwoodHighlands => 0.72f + 0.20f * moist,
                        HollowBiomeKind.VolcanicBasalt => 0.56f,
                        HollowBiomeKind.SunlitMesa => 0.34f + 0.26f * moist,
                        _ => 0.62f + 0.18f * moist
                    };
                    float density = Math.Clamp(lowEnter * lowExit * biomeMult * (0.58f + 0.42f * moist), 0.0f, 1.0f);

                    SVector3 mistTint = biome switch
                    {
                        HollowBiomeKind.EmeraldJungle => new SVector3(0.46f, 0.76f, 0.68f),
                        HollowBiomeKind.AmethystCrystalGrove => new SVector3(0.56f, 0.44f, 0.84f),
                        HollowBiomeKind.RedwoodHighlands => new SVector3(0.62f, 0.78f, 0.76f),
                        HollowBiomeKind.VolcanicBasalt => new SVector3(0.42f, 0.44f, 0.48f),
                        HollowBiomeKind.SunlitMesa => new SVector3(0.84f, 0.74f, 0.56f),
                        _ => new SVector3(0.68f, 0.82f, 0.88f)
                    };

                    int idx0 = (iy * qStride) + ix;
                    int idx1 = vertPerLayer + idx0;
                    mistWeights[idx0] = density;

                    // Lower mist blanket hugs swamp basins & coastal flats; upper layer crests softly above
                    float baseSurfaceR = MathF.Min(localR, waterTableR + 0.4f);
                    float rLower = baseSurfaceR - (1.6f + 1.4f * moist);
                    float rUpper = rLower - (3.8f + 3.4f * moist);
                    SVector3 p0 = dir * rLower;
                    SVector3 p1 = dir * rUpper;
                    GVector3 nIn = new(-dir.X, -dir.Y, -dir.Z);

                    pts[idx0] = new GVector3(p0.X, p0.Y, p0.Z);
                    norms[idx0] = nIn;
                    cols[idx0] = new GColor(mistTint.X, mistTint.Y, mistTint.Z, density);
                    uvs[idx0] = new GVector2(heightAboveSea, 0.0f);

                    pts[idx1] = new GVector3(p1.X, p1.Y, p1.Z);
                    norms[idx1] = nIn;
                    cols[idx1] = new GColor(mistTint.X, mistTint.Y, mistTint.Z, density * 0.85f);
                    uvs[idx1] = new GVector2(heightAboveSea, 1.0f);
                }
            }

            var indices = new int[maxIdxPerQuad];
            int idxWrite = 0;
            GVector3 minB = new(float.MaxValue, float.MaxValue, float.MaxValue);
            GVector3 maxB = new(float.MinValue, float.MinValue, float.MinValue);

            for (int iy = 0; iy < quadSegs; iy++)
            {
                for (int ix = 0; ix < quadSegs; ix++)
                {
                    int i00 = (iy * qStride) + ix, i10 = i00 + 1, i01 = ((iy + 1) * qStride) + ix, i11 = i01 + 1;
                    if (mistWeights[i00] <= 0.02f && mistWeights[i10] <= 0.02f && mistWeights[i01] <= 0.02f && mistWeights[i11] <= 0.02f)
                    {
                        continue;
                    }

                    EmitIndexedInwardCwTri(pts, i00, i01, i11, indices, ref idxWrite);
                    EmitIndexedInwardCwTri(pts, i00, i11, i10, indices, ref idxWrite);

                    int u00 = vertPerLayer + i00, u10 = vertPerLayer + i10, u01 = vertPerLayer + i01, u11 = vertPerLayer + i11;
                    EmitIndexedInwardCwTri(pts, u00, u01, u11, indices, ref idxWrite);
                    EmitIndexedInwardCwTri(pts, u00, u11, u10, indices, ref idxWrite);

                    for (int k = 0; k < 4; k++)
                    {
                        GVector3 vp = pts[k == 0 ? u00 : (k == 1 ? u10 : (k == 2 ? u01 : u11))];
                        if (vp.X < minB.X) minB.X = vp.X;
                        if (vp.Y < minB.Y) minB.Y = vp.Y;
                        if (vp.Z < minB.Z) minB.Z = vp.Z;
                        if (vp.X > maxB.X) maxB.X = vp.X;
                        if (vp.Y > maxB.Y) maxB.Y = vp.Y;
                        if (vp.Z > maxB.Z) maxB.Z = vp.Z;
                    }
                }
            }

            quadPts[q] = pts;
            quadNorms[q] = norms;
            quadCols[q] = cols;
            quadUvs[q] = uvs;
            quadIndices[q] = indices;
            quadIndexCounts[q] = idxWrite;
            if (idxWrite > 0)
            {
                outWorldCenters[q] = sphereCenter + ((minB + maxB) * 0.5f);
                outRadii[q] = ((maxB - minB) * 0.5f).Length() + 12.0f;
            }
            else
            {
                outWorldCenters[q] = sphereCenter;
                outRadii[q] = 0.0f;
            }
        });

        var arrays = new global::Godot.Collections.Array();
        arrays.Resize((int)Mesh.ArrayType.Max);
        for (int q = 0; q < RadialShellQuadrantCount; q++)
        {
            int idxCount = quadIndexCounts[q];
            if (idxCount <= 0)
            {
                outMeshes[q] = null;
                continue;
            }
            var finalIdx = new int[idxCount];
            Array.Copy(quadIndices[q], 0, finalIdx, 0, idxCount);
            arrays[(int)Mesh.ArrayType.Vertex] = quadPts[q];
            arrays[(int)Mesh.ArrayType.Normal] = quadNorms[q];
            arrays[(int)Mesh.ArrayType.Color] = quadCols[q];
            arrays[(int)Mesh.ArrayType.TexUV] = quadUvs[q];
            arrays[(int)Mesh.ArrayType.Index] = finalIdx;
            var mesh = new ArrayMesh();
            mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays);
            outMeshes[q] = mesh;
        }
    }
}
