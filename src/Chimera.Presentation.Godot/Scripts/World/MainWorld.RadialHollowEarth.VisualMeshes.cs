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

        SVector3 cliffCol = new(0.10f, 0.14f, 0.19f);
        SVector3 mossCol = new(0.10f, 0.36f, 0.24f);
        float invAmp = config.ReliefAmplitude > 1e-4f ? 1.0f / config.ReliefAmplitude : 0.0f;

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

                    SVector3 epsU = SVector3.Normalize(dir + (fu * 0.02f)), epsV = SVector3.Normalize(dir + (fv * 0.02f));
                    SVector3 p0 = dir * localR;
                    SVector3 pU = epsU * HollowSphereGenerator.EvaluateLocalInnerRadius(in config, epsU);
                    SVector3 pV = epsV * HollowSphereGenerator.EvaluateLocalInnerRadius(in config, epsV);
                    SVector3 geomN = SVector3.Cross(pU - p0, pV - p0);
                    if (SVector3.Dot(geomN, -dir) < 0.0f) geomN = -geomN;
                    SVector3 nInward = geomN.LengthSquared() > 1e-8f ? SVector3.Normalize(geomN) : -dir;
                    norms[idx] = new GVector3(nInward.X, nInward.Y, nInward.Z);

                    float reliefT = Math.Clamp(((localR - config.InnerRadius) * invAmp * 0.5f) + 0.5f, 0.0f, 1.0f);
                    SVector3 rgb = SVector3.Lerp(cliffCol, mossCol, reliefT);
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
}
