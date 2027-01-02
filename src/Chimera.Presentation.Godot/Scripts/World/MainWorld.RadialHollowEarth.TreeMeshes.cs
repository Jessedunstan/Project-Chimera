using System;
using Godot;
using GColor = Godot.Color;
using GVector2 = Godot.Vector2;
using GVector3 = Godot.Vector3;

namespace Chimera.Presentation.Godot.World;

/// <summary>
/// Procedural CW-wound flora and biome-landmark <see cref="ArrayMesh"/> builders for Radial Hollow Earth.
/// </summary>
public partial class MainWorld
{
    private static void EmitTriCwUv(
        SurfaceTool st,
        GVector3 a, GVector3 b, GVector3 c,
        GVector3 nA, GVector3 nB, GVector3 nC,
        GColor colA, GColor colB, GColor colC,
        GVector2 uvA, GVector2 uvB, GVector2 uvC,
        GVector2 uv2A = default, GVector2 uv2B = default, GVector2 uv2C = default)
    {
        GVector3 faceN = nA + nB + nC;
        if (faceN.LengthSquared() < 1e-8f)
        {
            faceN = (b - a).Cross(c - a);
        }

        // Godot 4 uses clockwise (CW) front-face winding: (b - a) x (c - a) points OPPOSITE outward normal.
        if ((b - a).Cross(c - a).Dot(faceN) > 0.0f)
        {
            (b, c) = (c, b);
            (nB, nC) = (nC, nB);
            (colB, colC) = (colC, colB);
            (uvB, uvC) = (uvC, uvB);
            (uv2B, uv2C) = (uv2C, uv2B);
        }

        st.SetColor(colA); st.SetNormal(nA.Normalized()); st.SetUV(uvA); st.SetUV2(uv2A); st.AddVertex(a);
        st.SetColor(colB); st.SetNormal(nB.Normalized()); st.SetUV(uvB); st.SetUV2(uv2B); st.AddVertex(b);
        st.SetColor(colC); st.SetNormal(nC.Normalized()); st.SetUV(uvC); st.SetUV2(uv2C); st.AddVertex(c);
    }

    private static void EmitFacetedTriCwUv(
        SurfaceTool st,
        GVector3 a, GVector3 b, GVector3 c,
        GColor colA, GColor colB, GColor colC,
        GVector2 uvA, GVector2 uvB, GVector2 uvC,
        GVector3 expectedOutward)
    {
        GVector3 faceN = (c - a).Cross(b - a);
        if (faceN.LengthSquared() < 1e-10f) return;
        faceN = faceN.Normalized();
        if (faceN.Dot(expectedOutward) < 0.0f)
        {
            (b, c) = (c, b);
            (colB, colC) = (colC, colB);
            (uvB, uvC) = (uvC, uvB);
            faceN = -faceN;
        }
        st.SetColor(colA); st.SetNormal(faceN); st.SetUV(uvA); st.AddVertex(a);
        st.SetColor(colB); st.SetNormal(faceN); st.SetUV(uvB); st.AddVertex(b);
        st.SetColor(colC); st.SetNormal(faceN); st.SetUV(uvC); st.AddVertex(c);
    }

    private static void EmitFacetedBoxCw(SurfaceTool st, GVector3 center, GVector3 halfExtents, float yaw, float pitch, GColor botCol, GColor topCol, float topTaper = 1.0f)
    {
        Basis rot = new Basis(GVector3.Up, yaw) * new Basis(GVector3.Right, pitch);
        float hx = halfExtents.X, hy = halfExtents.Y, hz = halfExtents.Z, tx = hx * topTaper, tz = hz * topTaper;
        GVector3 b0 = center + rot * new GVector3(-hx, -hy, -hz), b1 = center + rot * new GVector3(hx, -hy, -hz);
        GVector3 b2 = center + rot * new GVector3(hx, -hy, hz), b3 = center + rot * new GVector3(-hx, -hy, hz);
        GVector3 t0 = center + rot * new GVector3(-tx, hy, -tz), t1 = center + rot * new GVector3(tx, hy, -tz);
        GVector3 t2 = center + rot * new GVector3(tx, hy, tz), t3 = center + rot * new GVector3(-tx, hy, tz);
        GVector2 u00 = new(0f, 0f), u10 = new(1f, 0f), u11 = new(1f, 1f), u01 = new(0f, 1f);
        void EmitQuad(GVector3 p0, GVector3 p1, GVector3 p2, GVector3 p3, GColor c0, GColor c1, GColor c2, GColor c3, GVector3 outDir)
        {
            GVector3 n = rot * outDir;
            EmitFacetedTriCwUv(st, p0, p1, p2, c0, c1, c2, u00, u10, u11, n);
            EmitFacetedTriCwUv(st, p0, p2, p3, c0, c2, c3, u00, u11, u01, n);
        }
        EmitQuad(t0, t3, t2, t1, topCol, topCol, topCol, topCol, GVector3.Up);
        EmitQuad(b0, b1, b2, b3, botCol, botCol, botCol, botCol, GVector3.Down);
        EmitQuad(b0, t0, t1, b1, botCol, topCol, topCol, botCol, GVector3.Forward);
        EmitQuad(b2, t2, t3, b3, botCol, topCol, topCol, botCol, GVector3.Back);
        EmitQuad(b3, t3, t0, b0, botCol, topCol, topCol, botCol, GVector3.Left);
        EmitQuad(b1, t1, t2, b2, botCol, topCol, topCol, botCol, GVector3.Right);
    }

    private static ArrayMesh BuildOrganicCanopyClusterMesh() => BuildAlphaCutoutCanopyClusterMesh();

    private static ArrayMesh BuildOctagonalLeafCardMesh()
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);

        const int sides = 8;
        const float radius = 0.56f;
        GVector3 center = new(0f, 0f, 0.045f);
        GVector3 centerN = new(0f, 0f, 1f);
        GColor col = Colors.White;
        GVector2 uvCenter = new(0.5f, 0.5f);

        for (int s = 0; s < sides; s++)
        {
            float a0 = (TwoPiTrees * s) / sides + (MathF.PI / sides);
            float a1 = (TwoPiTrees * (s + 1)) / sides + (MathF.PI / sides);
            float c0 = MathF.Cos(a0), s0 = MathF.Sin(a0);
            float c1 = MathF.Cos(a1), s1 = MathF.Sin(a1);
            GVector3 p0 = new(c0 * radius, s0 * radius, -0.02f);
            GVector3 p1 = new(c1 * radius, s1 * radius, -0.02f);
            GVector3 n0 = new GVector3(c0 * 0.18f, s0 * 0.18f, 0.98f).Normalized();
            GVector3 n1 = new GVector3(c1 * 0.18f, s1 * 0.18f, 0.98f).Normalized();
            GVector2 uv0 = new(0.5f + c0 * 0.49f, 0.5f - s0 * 0.49f);
            GVector2 uv1 = new(0.5f + c1 * 0.49f, 0.5f - s1 * 0.49f);

            EmitTriCwUv(st, center, p0, p1, centerN, n0, n1, col, col, col, uvCenter, uv0, uv1);
        }

        return st.Commit();
    }

    private static ArrayMesh BuildFlutedMushroomCapMesh()
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);

        const int radialSegs = 32;
        const int upperRings = 5;
        const int gillRings = 4;

        // Upper multi-ring organic bell/dome profile with smoothly undulating margin
        for (int r = 0; r < upperRings; r++)
        {
            float f0 = (float)r / upperRings;
            float f1 = (float)(r + 1) / upperRings;
            for (int s = 0; s < radialSegs; s++)
            {
                float p0 = TwoPiTrees * s / radialSegs;
                float p1 = TwoPiTrees * (s + 1) / radialSegs;

                EvalMushroomUpper(f0, p0, out GVector3 a, out GVector3 na, out GColor ca, out GVector2 uva);
                EvalMushroomUpper(f1, p0, out GVector3 b, out GVector3 nb, out GColor cb, out GVector2 uvb);
                EvalMushroomUpper(f1, p1, out GVector3 c, out GVector3 nc, out GColor cc, out GVector2 uvc);
                EvalMushroomUpper(f0, p1, out GVector3 d, out GVector3 nd, out GColor cd, out GVector2 uvd);

                EmitTriCwUv(st, a, d, c, na, nd, nc, ca, cd, cc, uva, uvd, uvc);
                EmitTriCwUv(st, a, c, b, na, nc, nb, ca, cc, cb, uva, uvc, uvb);
            }
        }

        // Smooth concave underside gill vault radiating from inner stalk collar to undulating rim
        for (int r = 0; r < gillRings; r++)
        {
            float f0 = (float)r / gillRings;
            float f1 = (float)(r + 1) / gillRings;
            for (int s = 0; s < radialSegs; s++)
            {
                float p0 = TwoPiTrees * s / radialSegs;
                float p1 = TwoPiTrees * (s + 1) / radialSegs;

                EvalMushroomGill(f0, p0, out GVector3 a, out GVector3 na, out GColor ca, out GVector2 uva);
                EvalMushroomGill(f1, p0, out GVector3 b, out GVector3 nb, out GColor cb, out GVector2 uvb);
                EvalMushroomGill(f1, p1, out GVector3 c, out GVector3 nc, out GColor cc, out GVector2 uvc);
                EvalMushroomGill(f0, p1, out GVector3 d, out GVector3 nd, out GColor cd, out GVector2 uvd);

                EmitTriCwUv(st, a, b, c, na, nb, nc, ca, cb, cc, uva, uvb, uvc);
                EmitTriCwUv(st, a, c, d, na, nc, nd, ca, cc, cd, uva, uvc, uvd);
            }
        }

        return st.Commit();
    }

    private static void EvalMushroomRimShape(float phi, out float marginRadius, out float marginY)
    {
        marginRadius = 1.0f + 0.045f * MathF.Cos(4.0f * phi + 0.35f) + 0.025f * MathF.Sin(7.0f * phi - 0.6f);
        marginY = -0.04f + 0.040f * MathF.Sin(5.0f * phi + 0.45f) + 0.024f * MathF.Cos(3.0f * phi - 0.8f);
    }

    private static GVector3 EvalMushroomUpperPoint(float f, float phi)
    {
        EvalMushroomRimShape(phi, out float marginRadius, out float marginY);
        float flare = f * f;
        float r = MathF.Max(0.002f, MathF.Sin(f * MathF.PI * 0.5f) * (1.0f + (marginRadius - 1.0f) * flare));
        float dome = 0.92f * MathF.Pow(MathF.Max(0.0f, MathF.Cos(f * MathF.PI * 0.5f)), 0.78f);
        float umbo = 0.14f * MathF.Exp(-flare * 6.5f) * (1.0f - flare);
        float y = dome + umbo + marginY * flare;
        return new GVector3(MathF.Cos(phi) * r, y, MathF.Sin(phi) * r);
    }

    private static void EvalMushroomUpper(float f, float phi, out GVector3 pos, out GVector3 normal, out GColor col, out GVector2 uv)
    {
        pos = EvalMushroomUpperPoint(f, phi);
        if (f < 0.015f)
        {
            normal = GVector3.Up;
        }
        else
        {
            const float epsF = 0.012f;
            const float epsP = 0.02f;
            float fLo = MathF.Max(0.0f, f - epsF);
            float fHi = MathF.Min(1.0f, f + epsF);
            GVector3 df = EvalMushroomUpperPoint(fHi, phi) - EvalMushroomUpperPoint(fLo, phi);
            GVector3 dp = EvalMushroomUpperPoint(f, phi + epsP) - EvalMushroomUpperPoint(f, phi - epsP);
            normal = dp.Cross(df);
            normal = normal.LengthSquared() > 1e-8f ? normal.Normalized() : GVector3.Up;
        }

        float flare = f * f;
        float ao = Math.Clamp(0.88f - 0.24f * flare, 0.58f, 0.92f);
        col = new GColor(ao, ao, ao, 1.0f);
        uv = new GVector2(phi / TwoPiTrees, Math.Clamp(0.05f + 0.63f * flare, 0.0f, 0.68f));
    }

    private static GVector3 EvalMushroomGillPoint(float f, float phi)
    {
        EvalMushroomRimShape(phi, out float marginRadius, out float marginY);
        float r = 0.14f + (marginRadius - 0.14f) * f;
        float sinArch = MathF.Sin(f * MathF.PI);
        float archY = -0.18f * (1.0f - f) + marginY * f + 0.16f * sinArch + 0.006f * MathF.Sin(12.0f * phi) * sinArch;
        return new GVector3(MathF.Cos(phi) * r, archY, MathF.Sin(phi) * r);
    }

    private static void EvalMushroomGill(float f, float phi, out GVector3 pos, out GVector3 normal, out GColor col, out GVector2 uv)
    {
        pos = EvalMushroomGillPoint(f, phi);
        const float epsF = 0.015f;
        const float epsP = 0.02f;
        float fLo = MathF.Max(0.0f, f - epsF);
        float fHi = MathF.Min(1.0f, f + epsF);
        GVector3 df = EvalMushroomGillPoint(fHi, phi) - EvalMushroomGillPoint(fLo, phi);
        GVector3 dp = EvalMushroomGillPoint(f, phi + epsP) - EvalMushroomGillPoint(f, phi - epsP);
        normal = df.Cross(dp);
        normal = normal.LengthSquared() > 1e-8f ? normal.Normalized() : GVector3.Down;

        float ao = Math.Clamp(0.56f + 0.30f * MathF.Sin(f * MathF.PI) + 0.14f * f, 0.52f, 0.88f);
        col = new GColor(ao, ao, ao, 1.0f);
        uv = new GVector2(phi / TwoPiTrees, Math.Clamp(0.78f + 0.18f * MathF.Sin(f * MathF.PI * 0.65f), 0.76f, 0.96f));
    }

    private static ArrayMesh BuildBioluminescentMushroomStemMesh(float baseRadius = 0.34f, float topRadius = 0.15f, float height = 1.0f, int radialSegs = 16)
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);

        const int vSegs = 7;
        const float minF = -0.20f;
        const float fSpan = 1.20f;
        GColor baseStemCol = new(0.32f, 0.24f, 0.42f, 1.0f);
        GColor gillStemCol = new(0.48f, 0.34f, 0.58f, 1.0f);

        static void EvalStemVertex(
            float f, float angle, float rBase, float rTop, float h, GColor botCol, GColor topCol,
            out GVector3 pos, out GVector3 normal, out GColor col, out GVector2 uv)
        {
            float f01 = Math.Clamp(f, 0.0f, 1.0f);
            float bulb = 0.14f * rBase * MathF.Exp(-f01 * f01 * 12.0f);
            float collarFlare = f01 > 0.78f ? MathF.Pow((f01 - 0.78f) / 0.22f, 2.0f) * 0.28f * rTop : 0.0f;
            float r = rBase + (rTop - rBase) * MathF.Pow(f01, 0.75f) + bulb + collarFlare;
            if (f < 0.0f) r *= 1.0f + (-f / 0.20f) * 0.18f;

            float swayX = 0.05f * MathF.Sin(f01 * MathF.PI);
            float swayZ = 0.03f * (1.0f - MathF.Cos(f01 * MathF.PI));
            float cosA = MathF.Cos(angle);
            float sinA = MathF.Sin(angle);

            pos = new GVector3(cosA * r + swayX, f * h, sinA * r + swayZ);
            normal = new GVector3(cosA, 0.08f, sinA).Normalized();
            col = botCol.Lerp(topCol, f01);
            uv = new GVector2(angle / TwoPiTrees, f);
        }

        for (int v = 0; v < vSegs; v++)
        {
            float f0 = minF + fSpan * ((float)v / vSegs);
            float f1 = minF + fSpan * ((float)(v + 1) / vSegs);
            for (int i = 0; i < radialSegs; i++)
            {
                float a0 = TwoPiTrees * i / radialSegs;
                float a1 = TwoPiTrees * (i + 1) / radialSegs;

                EvalStemVertex(f0, a0, baseRadius, topRadius, height, baseStemCol, gillStemCol, out GVector3 b0, out GVector3 nb0, out GColor cb0, out GVector2 uvb0);
                EvalStemVertex(f0, a1, baseRadius, topRadius, height, baseStemCol, gillStemCol, out GVector3 b1, out GVector3 nb1, out GColor cb1, out GVector2 uvb1);
                EvalStemVertex(f1, a1, baseRadius, topRadius, height, baseStemCol, gillStemCol, out GVector3 t1, out GVector3 nt1, out GColor ct1, out GVector2 uvt1);
                EvalStemVertex(f1, a0, baseRadius, topRadius, height, baseStemCol, gillStemCol, out GVector3 t0, out GVector3 nt0, out GColor ct0, out GVector2 uvt0);

                EmitTriCwUv(st, b0, b1, t1, nb0, nb1, nt1, cb0, cb1, ct1, uvb0, uvb1, uvt1);
                EmitTriCwUv(st, b0, t1, t0, nb0, nt1, nt0, cb0, ct1, ct0, uvb0, uvt1, uvt0);
            }
        }

        return st.Commit();
    }

    private static ArrayMesh BuildFlaredButtressTrunkMesh(float baseRadius, float topRadius, float height, int radialSegs)
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);

        const int vSegs = 8;
        const float minF = -0.22f;
        const float fSpan = 1.22f;
        for (int v = 0; v < vSegs; v++)
        {
            float f0 = minF + fSpan * ((float)v / vSegs);
            float f1 = minF + fSpan * ((float)(v + 1) / vSegs);
            for (int i = 0; i < radialSegs; i++)
            {
                float a0 = TwoPiTrees * i / radialSegs;
                float a1 = TwoPiTrees * (i + 1) / radialSegs;

                EvalTrunkVertex(f0, a0, baseRadius, topRadius, height, out GVector3 b0, out GVector3 nb0, out GColor cb0, out GVector2 uvb0);
                EvalTrunkVertex(f0, a1, baseRadius, topRadius, height, out GVector3 b1, out GVector3 nb1, out GColor cb1, out GVector2 uvb1);
                EvalTrunkVertex(f1, a1, baseRadius, topRadius, height, out GVector3 t1, out GVector3 nt1, out GColor ct1, out GVector2 uvt1);
                EvalTrunkVertex(f1, a0, baseRadius, topRadius, height, out GVector3 t0, out GVector3 nt0, out GColor ct0, out GVector2 uvt0);

                float j0 = Math.Clamp(MathF.Exp(-MathF.Pow((f0 - 0.68f) / 0.14f, 2.0f)) * 0.90f + Math.Clamp(1.0f - MathF.Max(0.0f, f0) / 0.22f, 0.0f, 1.0f) * 0.85f, 0.0f, 1.0f);
                float j1 = Math.Clamp(MathF.Exp(-MathF.Pow((f1 - 0.68f) / 0.14f, 2.0f)) * 0.90f + Math.Clamp(1.0f - MathF.Max(0.0f, f1) / 0.22f, 0.0f, 1.0f) * 0.85f, 0.0f, 1.0f);
                GVector2 uv2b = new(0.0f, j0);
                GVector2 uv2t = new(0.0f, j1);
                EmitTriCwUv(st, b0, b1, t1, nb0, nb1, nt1, cb0, cb1, ct1, uvb0, uvb1, uvt1, uv2b, uv2b, uv2t);
                EmitTriCwUv(st, b0, t1, t0, nb0, nt1, nt0, cb0, ct1, ct0, uvb0, uvt1, uvt0, uv2b, uv2t, uv2t);
            }
        }

        // 4 forked primary boughs radiating from the upper trunk so trees have real branching skeletons
        const int primaryBoughs = 4;
        Span<GVector3> spine = stackalloc GVector3[4];
        Span<float> radii = stackalloc float[4];
        Span<GVector3> forkSpine = stackalloc GVector3[3];
        Span<float> forkRadii = stackalloc float[3];

        for (int b = 0; b < primaryBoughs; b++)
        {
            float startF = 0.62f + (b % 2) * 0.08f + (b / 2) * 0.04f;
            float az = b * (TwoPiTrees / primaryBoughs) + 0.35f + (b % 2) * 0.18f;
            EvalTrunkVertex(startF, az, baseRadius, topRadius, height, out GVector3 rootPt, out _, out _, out _);
            GVector3 dirOut = new(MathF.Cos(az), 0f, MathF.Sin(az));
            GVector3 dirTan = new(-dirOut.Z, 0f, dirOut.X);
            float boughReach = baseRadius * (2.35f + (b % 2) * 0.35f);
            float boughRise = height * (0.24f + (b % 3) * 0.03f);
            float rBase = topRadius * 0.78f;

            spine[0] = rootPt - dirOut * (rBase * 0.35f);
            spine[1] = rootPt + dirOut * (boughReach * 0.36f) + GVector3.Up * (boughRise * 0.32f);
            spine[2] = rootPt + dirOut * (boughReach * 0.74f) + dirTan * (boughReach * 0.08f) + GVector3.Up * (boughRise * 0.70f);
            spine[3] = rootPt + dirOut * boughReach + dirTan * (boughReach * 0.14f) + GVector3.Up * boughRise;
            radii[0] = rBase;
            radii[1] = rBase * 0.72f;
            radii[2] = rBase * 0.44f;
            radii[3] = rBase * 0.22f;
            EmitTaperedBranchTubeCw(st, spine, radii, segs: 6, vBase: 0.62f, vSpan: 0.34f, branchDepth: 1.0f);

            // Secondary fork splitting laterally from each primary bough
            float forkSign = (b & 1) == 0 ? 1.0f : -1.0f;
            forkSpine[0] = spine[1];
            forkSpine[1] = spine[1] + (dirOut * 0.42f + dirTan * (0.48f * forkSign)) * (boughReach * 0.68f) + GVector3.Up * (boughRise * 0.38f);
            forkSpine[2] = spine[1] + (dirOut * 0.68f + dirTan * (0.78f * forkSign)) * (boughReach * 0.74f) + GVector3.Up * (boughRise * 0.64f);
            forkRadii[0] = radii[1] * 0.76f;
            forkRadii[1] = radii[1] * 0.46f;
            forkRadii[2] = radii[1] * 0.18f;
            EmitTaperedBranchTubeCw(st, forkSpine, forkRadii, segs: 5, vBase: 0.74f, vSpan: 0.24f, branchDepth: 2.0f);
        }

        return st.Commit();
    }

    private static void EmitTaperedBranchTubeCw(
        SurfaceTool st,
        ReadOnlySpan<GVector3> spine,
        ReadOnlySpan<float> radii,
        int segs,
        float vBase,
        float vSpan,
        float branchDepth = 1.0f)
    {
        for (int sIdx = 0; sIdx < spine.Length - 1; sIdx++)
        {
            GVector3 p0 = spine[sIdx];
            GVector3 p1 = spine[sIdx + 1];
            GVector3 tang0 = (sIdx == 0 ? (p1 - p0) : (spine[sIdx + 1] - spine[sIdx - 1])).Normalized();
            GVector3 tang1 = (sIdx + 2 < spine.Length ? (spine[sIdx + 2] - p0) : (p1 - p0)).Normalized();

            GVector3 refAxis = MathF.Abs(tang0.Y) < 0.92f ? GVector3.Up : GVector3.Right;
            GVector3 u0 = refAxis.Cross(tang0).Normalized();
            GVector3 w0 = tang0.Cross(u0).Normalized();
            GVector3 u1 = refAxis.Cross(tang1).Normalized();
            GVector3 w1 = tang1.Cross(u1).Normalized();

            float f0 = (float)sIdx / (spine.Length - 1);
            float f1 = (float)(sIdx + 1) / (spine.Length - 1);
            float v0 = vBase + f0 * vSpan;
            float v1 = vBase + f1 * vSpan;
            GColor c0 = new(0.58f + 0.24f * f0, 0.58f + 0.24f * f0, 0.58f + 0.24f * f0, 1.0f);
            GColor c1 = new(0.58f + 0.24f * f1, 0.58f + 0.24f * f1, 0.58f + 0.24f * f1, 1.0f);
            GVector2 uv2_0 = new(branchDepth, f0);
            GVector2 uv2_1 = new(branchDepth, f1);

            for (int i = 0; i < segs; i++)
            {
                float a0 = TwoPiTrees * i / segs;
                float a1 = TwoPiTrees * (i + 1) / segs;
                float ca0 = MathF.Cos(a0), sa0 = MathF.Sin(a0);
                float ca1 = MathF.Cos(a1), sa1 = MathF.Sin(a1);

                GVector3 n00 = (u0 * ca0 + w0 * sa0).Normalized();
                GVector3 n01 = (u0 * ca1 + w0 * sa1).Normalized();
                GVector3 n10 = (u1 * ca0 + w1 * sa0).Normalized();
                GVector3 n11 = (u1 * ca1 + w1 * sa1).Normalized();

                GVector3 v00 = p0 + n00 * radii[sIdx];
                GVector3 v01 = p0 + n01 * radii[sIdx];
                GVector3 v10 = p1 + n10 * radii[sIdx + 1];
                GVector3 v11 = p1 + n11 * radii[sIdx + 1];

                float uTex0 = (float)i / segs;
                float uTex1 = (float)(i + 1) / segs;
                EmitTriCwUv(st, v00, v01, v11, n00, n01, n11, c0, c0, c1, new GVector2(uTex0, v0), new GVector2(uTex1, v0), new GVector2(uTex1, v1), uv2_0, uv2_0, uv2_1);
                EmitTriCwUv(st, v00, v11, v10, n00, n11, n10, c0, c1, c1, new GVector2(uTex0, v0), new GVector2(uTex1, v1), new GVector2(uTex0, v1), uv2_0, uv2_1, uv2_1);
            }
        }
    }

    private static void EvalTrunkVertex(
        float f, float angle, float baseRadius, float topRadius, float height,
        out GVector3 pos, out GVector3 normal, out GColor aoCol, out GVector2 uv)
    {
        float fClamped = MathF.Max(0.0f, f);
        float linearR = baseRadius + (topRadius - baseRadius) * MathF.Pow(fClamped, 0.85f);
        float rootWeight = MathF.Pow(Math.Max(0.0f, 1.0f - (f / 0.45f)), 1.8f);
        float rootFlute = MathF.Max(0.0f, MathF.Cos(5.0f * angle + f * 1.4f));
        float collarFlare = f > 0.80f ? MathF.Pow((f - 0.80f) / 0.20f, 2.0f) * 0.24f * topRadius : 0.0f;
        float undergroundFlare = f < 0.0f ? (1.0f + (-f / 0.22f) * 0.25f) : 1.0f;
        float r = (linearR * (1.0f + 0.92f * rootWeight * rootFlute) + collarFlare) * undergroundFlare;

        float leanX = 0.08f * MathF.Sin(fClamped * MathF.PI);
        float leanZ = 0.05f * (1.0f - MathF.Cos(fClamped * MathF.PI));
        float cosA = MathF.Cos(angle);
        float sinA = MathF.Sin(angle);

        pos = new GVector3(cosA * r + leanX, f * height, sinA * r + leanZ);
        normal = new GVector3(cosA, 0.14f - 0.10f * rootWeight, sinA).Normalized();
        float ao = Math.Clamp(0.56f + 0.36f * MathF.Sin(fClamped * MathF.PI) + 0.14f * rootFlute, 0.44f, 0.98f);
        aoCol = new GColor(ao, ao, ao, 1.0f);
        uv = new GVector2(angle / TwoPiTrees, f);
    }

    private static readonly GVector3 PalmTrunkLocalApex = EvalPalmTrunkSpine(1.0f);

    private static GVector3 EvalPalmTrunkSpine(float f)
    {
        float fClamped = Math.Clamp(f, 0.0f, 1.0f);
        float leanX = 0.22f * MathF.Sin(fClamped * MathF.PI * 0.72f) + 0.06f * fClamped * fClamped;
        float leanZ = 0.09f * (1.0f - MathF.Cos(fClamped * MathF.PI * 0.85f));
        return new GVector3(leanX, f, leanZ);
    }

    private static void EvalPalmTrunkVertex(float f, float angle, float baseRadius, float topRadius, float height, out GVector3 pos, out GVector3 normal, out GColor aoCol, out GVector2 uv, out GVector2 uv2)
    {
        float fClamped = MathF.Max(0.0f, f);
        float taperR = baseRadius + (topRadius - baseRadius) * MathF.Pow(fClamped, 0.65f);
        float rootBole = 0.34f * baseRadius * MathF.Exp(-fClamped * fClamped * 32.0f);
        float undergroundFlare = f < 0.0f ? (1.0f + (-f / 0.22f) * 0.24f) : 1.0f;
        float ringMod = 0.0f, ringShade = 1.0f, ringCrevice = 0.0f, normalTiltY = 0.10f;
        if (fClamped > 0.04f && fClamped < 0.92f)
        {
            float ringT = (fClamped - 0.04f) * 12.0f, ringPhase = ringT - MathF.Floor(ringT);
            float sheathStep = ringPhase < 0.78f ? MathF.Pow(ringPhase / 0.78f, 0.72f) : (ringPhase < 0.86f ? 1.04f - (ringPhase - 0.78f) * 1.4f : MathF.Max(0.0f, 0.92f * (1.0f - (ringPhase - 0.86f) / 0.14f)));
            ringCrevice = ringPhase >= 0.82f ? MathF.Sin(Math.Clamp((ringPhase - 0.82f) / 0.18f, 0.0f, 1.0f) * MathF.PI) : 0.0f;
            ringMod = ((sheathStep * 0.17f - 0.045f) + 0.024f * MathF.Cos(angle * 10.0f + fClamped * 2.5f)) * taperR;
            ringShade = 0.80f + 0.22f * sheathStep - 0.14f * ringCrevice;
            normalTiltY = ringPhase < 0.78f ? -0.06f : 0.36f;
        }
        float crownShaft = fClamped > 0.90f ? MathF.Sin(((fClamped - 0.90f) / 0.10f) * MathF.PI) * 0.16f * topRadius : 0.0f;
        float r = (taperR + rootBole + ringMod + crownShaft) * undergroundFlare;
        GVector3 spine = EvalPalmTrunkSpine(fClamped);
        float cosA = MathF.Cos(angle), sinA = MathF.Sin(angle);
        pos = new GVector3(spine.X + cosA * r, f * height, spine.Z + sinA * r);
        normal = new GVector3(cosA, normalTiltY, sinA).Normalized();
        float ao = Math.Clamp((0.62f + 0.32f * MathF.Sin(fClamped * MathF.PI * 0.85f)) * ringShade, 0.44f, 0.98f);
        aoCol = new GColor(ao, ao, ao, 1.0f);
        uv = new GVector2(angle / TwoPiTrees, f);
        uv2 = new GVector2(0.25f, ringCrevice);
    }

    private static ArrayMesh BuildRingedPalmTrunkMesh(float baseRadius = 0.26f, float topRadius = 0.11f, float height = 1.0f, int radialSegs = 12)
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);
        const int vSegs = 56;
        const float minF = -0.22f, fSpan = 1.22f;
        for (int v = 0; v < vSegs; v++)
        {
            float f0 = minF + fSpan * ((float)v / vSegs), f1 = minF + fSpan * ((float)(v + 1) / vSegs);
            for (int i = 0; i < radialSegs; i++)
            {
                float a0 = TwoPiTrees * i / radialSegs, a1 = TwoPiTrees * (i + 1) / radialSegs;
                EvalPalmTrunkVertex(f0, a0, baseRadius, topRadius, height, out GVector3 b0, out GVector3 nb0, out GColor cb0, out GVector2 uvb0, out GVector2 uv2b0);
                EvalPalmTrunkVertex(f0, a1, baseRadius, topRadius, height, out GVector3 b1, out GVector3 nb1, out GColor cb1, out GVector2 uvb1, out GVector2 uv2b1);
                EvalPalmTrunkVertex(f1, a1, baseRadius, topRadius, height, out GVector3 t1, out GVector3 nt1, out GColor ct1, out GVector2 uvt1, out GVector2 uv2t1);
                EvalPalmTrunkVertex(f1, a0, baseRadius, topRadius, height, out GVector3 t0, out GVector3 nt0, out GColor ct0, out GVector2 uvt0, out GVector2 uv2t0);
                EmitTriCwUv(st, b0, b1, t1, nb0, nb1, nt1, cb0, cb1, ct1, uvb0, uvb1, uvt1, uv2b0, uv2b1, uv2t1);
                EmitTriCwUv(st, b0, t1, t0, nb0, nt1, nt0, cb0, ct1, ct0, uvb0, uvt1, uvt0, uv2b0, uv2t1, uv2t0);
            }
        }
        GVector3 apexCenter = EvalPalmTrunkSpine(1.0f) * new GVector3(1f, height, 1f);
        GColor apexCol = new(0.84f, 0.84f, 0.84f, 1.0f);
        GVector2 palmUv2 = new(0.25f, 0.0f);
        for (int i = 0; i < radialSegs; i++)
        {
            EvalPalmTrunkVertex(1.0f, TwoPiTrees * i / radialSegs, baseRadius, topRadius, height, out GVector3 p0, out _, out GColor c0, out GVector2 u0, out _);
            EvalPalmTrunkVertex(1.0f, TwoPiTrees * (i + 1) / radialSegs, baseRadius, topRadius, height, out GVector3 p1, out _, out GColor c1, out GVector2 u1, out _);
            EmitTriCwUv(st, p0, p1, apexCenter, GVector3.Up, GVector3.Up, GVector3.Up, c0, c1, apexCol, u0, u1, new GVector2(0.5f, 1.0f), palmUv2, palmUv2, palmUv2);
        }
        return st.Commit();
    }

    private static ArrayMesh BuildFallenPalmFrondMesh()
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);
        GVector2 frondUv2 = new(0.25f, 0.0f);
        static GVector3 EvalRachisPt(float t) => new(0.13f * MathF.Sin(t * MathF.PI * 1.15f) + 0.04f * t * t, 0.015f + 0.075f * MathF.Sin(t * MathF.PI * 0.92f) + (t < 0.18f ? (0.18f - t) * 0.08f : 0.0f), -0.32f + t * 1.62f);
        void EmitQuadCw(GVector3 a, GVector3 b, GVector3 c, GVector3 d, GVector3 na, GVector3 nb, GColor ca, GColor cb, GVector2 ua, GVector2 ub, GVector2 uc, GVector2 ud)
        {
            EmitTriCwUv(st, a, b, c, na, nb, nb, ca, cb, cb, ua, ub, uc, frondUv2, frondUv2, frondUv2);
            EmitTriCwUv(st, a, c, d, na, nb, na, ca, cb, ca, ua, uc, ud, frondUv2, frondUv2, frondUv2);
        }

        const int spineSegs = 9, pairs = 13;
        GColor stemBase = new(0.42f, 0.30f, 0.16f, 1.0f), stemMid = new(0.50f, 0.37f, 0.19f, 1.0f), stemTip = new(0.36f, 0.25f, 0.13f, 1.0f);
        for (int s = 0; s < spineSegs; s++)
        {
            float t0 = (float)s / spineSegs, t1 = (float)(s + 1) / spineSegs;
            GVector3 p0 = EvalRachisPt(t0), p1 = EvalRachisPt(t1), fwd = (p1 - p0).Normalized();
            GVector3 side = fwd.Cross(GVector3.Up).Normalized(), up = side.Cross(fwd).Normalized();
            float w0 = t0 < 0.16f ? 0.052f - t0 * 0.18f : 0.023f * (1.0f - (t0 - 0.16f) * 0.85f);
            float w1 = t1 < 0.16f ? 0.052f - t1 * 0.18f : 0.023f * (1.0f - (t1 - 0.16f) * 0.85f);
            GColor c0 = t0 < 0.5f ? stemBase.Lerp(stemMid, t0 * 2.0f) : stemMid.Lerp(stemTip, (t0 - 0.5f) * 2.0f);
            GColor c1 = t1 < 0.5f ? stemBase.Lerp(stemMid, t1 * 2.0f) : stemMid.Lerp(stemTip, (t1 - 0.5f) * 2.0f);
            GVector3 t0T = p0 + up * (w0 * 0.55f), t0L = p0 - side * w0, t0R = p0 + side * w0;
            GVector3 t1T = p1 + up * (w1 * 0.55f), t1L = p1 - side * w1, t1R = p1 + side * w1;
            EmitQuadCw(t0L, t1L, t1T, t0T, up - side, up - side, c0, c1, new(0f, t0), new(0f, t1), new(0.5f, t1), new(0.5f, t0));
            EmitQuadCw(t0T, t1T, t1R, t0R, up + side, up + side, c0, c1, new(0.5f, t0), new(0.5f, t1), new(1f, t1), new(1f, t0));
            EmitQuadCw(t0R, t1R, t1L, t0L, -up, -up, c0 * 0.72f, c1 * 0.72f, new(1f, t0), new(1f, t1), new(0f, t1), new(0f, t0));
        }
        for (int p = 0; p < pairs; p++)
        {
            float t = 0.22f + (p / (float)(pairs - 1)) * 0.74f;
            GVector3 anchor = EvalRachisPt(t), fwd = (EvalRachisPt(MathF.Min(1f, t + 0.03f)) - anchor).Normalized();
            GVector3 side = fwd.Cross(GVector3.Up).Normalized(), up = side.Cross(fwd).Normalized();
            float env = MathF.Sin(Math.Clamp((t - 0.16f) / 0.84f, 0.0f, 1.0f) * MathF.PI);
            for (int lr = -1; lr <= 1; lr += 2)
            {
                int h = ((p * 73856093) ^ ((lr + 2) * 19349663)) & 255;
                if (h < 22) continue;
                bool tattered = (h & 3) == 0;
                float len = (0.28f + 0.22f * env) * (tattered ? 0.52f + (h % 29) * 0.01f : 0.86f + (h % 23) * 0.012f);
                float maxW = (0.022f + 0.014f * env) * (tattered ? 0.82f : 1.0f);
                GVector3 dir = (side * lr + fwd * (0.52f + (h % 17) * 0.02f) + up * (0.14f - 0.08f * t)).Normalized();
                GVector3 bladeSide = dir.Cross(up).Normalized();
                GColor cRoot = new(0.46f, 0.34f, 0.17f, 1f), cMid = new(0.58f - (h % 13) * 0.008f, 0.43f - (h % 11) * 0.007f, 0.21f, 1f), cTip = new(0.32f, 0.22f, 0.11f, 1f);
                GVector3 prevM = anchor + side * (lr * 0.012f), prevL = prevM, prevR = prevM;
                for (int seg = 1; seg <= 3; seg++)
                {
                    float u0 = (seg - 1) / 3.0f, u1 = seg / 3.0f;
                    float droop = -u1 * u1 * (0.085f + (h % 9) * 0.006f) + MathF.Sin(u1 * MathF.PI) * 0.032f;
                    float w = maxW * (seg == 3 ? (tattered ? 0.34f : 0.10f) : (seg == 1 ? 0.92f : 0.72f));
                    GVector3 curM = anchor + side * (lr * 0.012f) + dir * (len * u1) + up * (droop + 0.005f * (1f - u1));
                    GVector3 curL = curM - bladeSide * w - up * (w * 0.28f), curR = curM + bladeSide * w - up * (w * 0.28f);
                    GColor ca = cRoot.Lerp(cMid, MathF.Min(1f, u0 * 1.4f)), cb = u1 < 0.7f ? cMid : cMid.Lerp(cTip, (u1 - 0.7f) / 0.3f);
                    GVector3 thick = -up * 0.004f;
                    EmitQuadCw(prevM, prevL, curL, curM, up, up, ca, cb, new(0.5f, u0), new(0f, u0), new(0f, u1), new(0.5f, u1));
                    EmitQuadCw(prevM, curM, curR, prevR, up, up, ca, cb, new(0.5f, u0), new(0.5f, u1), new(1f, u1), new(1f, u0));
                    EmitQuadCw(prevL + thick, prevR + thick, curR + thick, curL + thick, -up, -up, ca * 0.76f, cb * 0.76f, new(0f, u0), new(1f, u0), new(1f, u1), new(0f, u1));
                    prevM = curM; prevL = curL; prevR = curR;
                }
            }
        }
        return st.Commit();
    }

    private static ArrayMesh BuildCurvedVineMesh()
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);

        // 1) Slender 5-sided curved woody liana stem hanging from Y=0 (canopy) down to Y=-1 (tip).
        // UV.y < -0.05 signals solid mossy stem in the vine shader; UV.y >= 0.0 renders serrated hanging leaf fronds.
        const int stemSegs = 14;
        const int radialSegs = 5;
        GColor stemDark = new(0.46f, 0.48f, 0.34f, 1.0f);
        GColor stemTip = new(0.58f, 0.62f, 0.40f, 1.0f);
        for (int i = 0; i < stemSegs; i++)
        {
            float t0 = (float)i / stemSegs;
            float t1 = (float)(i + 1) / stemSegs;
            EvalVinePoint(t0, out GVector3 c0, out _);
            EvalVinePoint(t1, out GVector3 c1, out _);
            float r0 = 0.036f * (1.0f - t0 * 0.62f);
            float r1 = 0.036f * (1.0f - t1 * 0.62f);
            float uvY0 = -0.10f - t0 * 0.85f;
            float uvY1 = -0.10f - t1 * 0.85f;
            GColor col0 = stemDark.Lerp(stemTip, t0);
            GColor col1 = stemDark.Lerp(stemTip, t1);

            for (int s = 0; s < radialSegs; s++)
            {
                float a0 = TwoPiTrees * s / radialSegs;
                float a1 = TwoPiTrees * (s + 1) / radialSegs;
                GVector3 n0 = new GVector3(MathF.Cos(a0), 0.05f, MathF.Sin(a0)).Normalized();
                GVector3 n1 = new GVector3(MathF.Cos(a1), 0.05f, MathF.Sin(a1)).Normalized();
                GVector3 b0 = c0 + new GVector3(n0.X * r0, 0f, n0.Z * r0);
                GVector3 b1 = c0 + new GVector3(n1.X * r0, 0f, n1.Z * r0);
                GVector3 p1 = c1 + new GVector3(n1.X * r1, 0f, n1.Z * r1);
                GVector3 p0 = c1 + new GVector3(n0.X * r1, 0f, n0.Z * r1);
                float u0 = (float)s / radialSegs;
                float u1 = (float)(s + 1) / radialSegs;
                EmitTriCwUv(st, b0, b1, p1, n0, n1, n1, col0, col0, col1, new GVector2(u0, uvY0), new GVector2(u1, uvY0), new GVector2(u1, uvY1));
                EmitTriCwUv(st, b0, p1, p0, n0, n1, n0, col0, col1, col1, new GVector2(u0, uvY0), new GVector2(u1, uvY1), new GVector2(u0, uvY1));
            }
        }

        // 2) 15 spiraling V-folded serrated hanging leaf fronds radiating down the liana stem
        const int frondCount = 15;
        const float goldenAngle = 2.39996323f;
        for (int f = 0; f < frondCount; f++)
        {
            float tAnchor = 0.05f + (f / (float)(frondCount - 1)) * 0.90f;
            EvalVinePoint(tAnchor, out GVector3 anchor, out _);
            bool isTerminal = f == frondCount - 1;
            float az = f * goldenAngle;
            GVector3 outDir = isTerminal
                ? new GVector3(0.08f, 0f, 0.04f)
                : new GVector3(MathF.Cos(az), 0f, MathF.Sin(az));
            GVector3 frondDir = isTerminal
                ? new GVector3(0.10f, -0.98f, 0.05f).Normalized()
                : (outDir * 0.62f + GVector3.Down * 0.78f).Normalized();
            GVector3 side = new GVector3(-outDir.Z, 0f, outDir.X);
            if (side.LengthSquared() < 1e-4f) side = GVector3.Right;
            side = side.Normalized();
            GVector3 foldUp = frondDir.Cross(side).Normalized();

            float sizeScale = isTerminal ? 0.85f : (1.0f - tAnchor * 0.28f);
            float frondLen = 0.34f * sizeScale;
            float frondHalfW = 0.19f * sizeScale;

            GVector3 root = anchor;
            GVector3 mid = anchor + frondDir * (frondLen * 0.52f) + foldUp * (0.04f * sizeScale);
            GVector3 tip = anchor + frondDir * frondLen - outDir * (0.04f * sizeScale);

            GVector3 midL = mid - side * frondHalfW - foldUp * (0.045f * sizeScale);
            GVector3 midR = mid + side * frondHalfW - foldUp * (0.045f * sizeScale);
            GVector3 tipL = tip - side * (frondHalfW * 0.38f) - foldUp * (0.025f * sizeScale);
            GVector3 tipR = tip + side * (frondHalfW * 0.38f) - foldUp * (0.025f * sizeScale);

            GVector3 nL = (foldUp - side * 0.32f).Normalized();
            GVector3 nR = (foldUp + side * 0.32f).Normalized();
            float shade = 0.78f + 0.20f * MathF.Sin(f * 1.73f);
            GColor cBase = new(0.62f * shade, 0.72f * shade, 0.58f * shade, 1.0f);
            GColor cMid = new(0.86f * shade, 0.96f * shade, 0.82f * shade, 1.0f);
            GColor cTip = new(1.04f * shade, 1.08f * shade, 0.90f * shade, 1.0f);

            EmitTriCwUv(st, root, midL, mid, foldUp, nL, foldUp, cBase, cMid, cMid, new GVector2(0.5f, 0f), new GVector2(0f, 0.52f), new GVector2(0.5f, 0.52f));
            EmitTriCwUv(st, root, mid, midR, foldUp, foldUp, nR, cBase, cMid, cMid, new GVector2(0.5f, 0f), new GVector2(0.5f, 0.52f), new GVector2(1f, 0.52f));
            EmitTriCwUv(st, mid, midL, tipL, foldUp, nL, nL, cMid, cMid, cTip, new GVector2(0.5f, 0.52f), new GVector2(0f, 0.52f), new GVector2(0.18f, 1.0f));
            EmitTriCwUv(st, mid, tipL, tip, foldUp, nL, foldUp, cMid, cTip, cTip, new GVector2(0.5f, 0.52f), new GVector2(0.18f, 1.0f), new GVector2(0.5f, 1.0f));
            EmitTriCwUv(st, mid, tip, tipR, foldUp, foldUp, nR, cMid, cTip, cTip, new GVector2(0.5f, 0.52f), new GVector2(0.5f, 1.0f), new GVector2(0.82f, 1.0f));
            EmitTriCwUv(st, mid, tipR, midR, foldUp, nR, nR, cMid, cTip, cMid, new GVector2(0.5f, 0.52f), new GVector2(0.82f, 1.0f), new GVector2(1f, 0.52f));
        }

        return st.Commit();
    }

    private static void EvalVinePoint(float t, out GVector3 center, out float halfWidth)
    {
        float x = 0.18f * MathF.Sin(t * MathF.PI * 1.15f) + 0.11f * t * t;
        float z = 0.14f * MathF.Sin(t * MathF.PI * 0.85f);
        float y = -t;
        center = new GVector3(x, y, z);

        // Thick jungle liana with 5 segmented leaf-cluster bulges (halfWidth 0.38f..0.52f)
        float leafCluster = MathF.Pow(MathF.Abs(MathF.Sin(t * MathF.PI * 5.0f)), 0.65f);
        float baseWidth = 0.38f + 0.14f * leafCluster;
        float tipTaper = t > 0.88f ? 1.0f - ((t - 0.88f) / 0.12f) * 0.45f : 1.0f;
        halfWidth = baseWidth * tipTaper;
    }

    private static ArrayMesh BuildFernFrondClusterMesh()
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);

        const int frondCount = 7;
        const int segs = 5;

        for (int f = 0; f < frondCount; f++)
        {
            float az = TwoPiTrees * f / frondCount + (f % 2) * 0.18f;
            GVector3 dir = new(MathF.Cos(az), 0.0f, MathF.Sin(az));
            GVector3 side = new(-dir.Z, 0.0f, dir.X);
            float heightScale = 0.78f + (f % 3) * 0.14f;

            for (int s = 0; s < segs; s++)
            {
                float t0 = (float)s / segs;
                float t1 = (float)(s + 1) / segs;

                EvalFernSpine(t0, heightScale, dir, out GVector3 m0, out float w0);
                EvalFernSpine(t1, heightScale, dir, out GVector3 m1, out float w1);

                GVector3 l0 = m0 - side * w0 - GVector3.Up * (w0 * 0.25f);
                GVector3 r0 = m0 + side * w0 - GVector3.Up * (w0 * 0.25f);
                GVector3 l1 = m1 - side * w1 - GVector3.Up * (w1 * 0.25f);
                GVector3 r1 = m1 + side * w1 - GVector3.Up * (w1 * 0.25f);

                GVector3 nL = (GVector3.Up - side * 0.35f).Normalized();
                GVector3 nR = (GVector3.Up + side * 0.35f).Normalized();
                GVector3 nBot = GVector3.Down;
                GColor c0 = new GColor(0.55f + 0.45f * t0, 0.55f + 0.45f * t0, 0.55f + 0.45f * t0, 1.0f);
                GColor c1 = new GColor(0.55f + 0.45f * t1, 0.55f + 0.45f * t1, 0.55f + 0.45f * t1, 1.0f);

                // Top V-folded blade (CW outward upward)
                EmitTriCwUv(st, m0, l0, l1, GVector3.Up, nL, nL, c0, c0, c1, new GVector2(0.5f, t0), new GVector2(0f, t0), new GVector2(0f, t1));
                EmitTriCwUv(st, m0, l1, m1, GVector3.Up, nL, GVector3.Up, c0, c1, c1, new GVector2(0.5f, t0), new GVector2(0f, t1), new GVector2(0.5f, t1));
                EmitTriCwUv(st, m0, r1, r0, GVector3.Up, nR, nR, c0, c1, c0, new GVector2(0.5f, t0), new GVector2(1f, t1), new GVector2(1f, t0));
                EmitTriCwUv(st, m0, m1, r1, GVector3.Up, GVector3.Up, nR, c0, c1, c1, new GVector2(0.5f, t0), new GVector2(0.5f, t1), new GVector2(1f, t1));

                // Underside closing plate so CullModeEnum.Back renders cleanly from below too
                EmitTriCwUv(st, l0, r0, r1, nBot, nBot, nBot, c0 * 0.72f, c0 * 0.72f, c1 * 0.72f, new GVector2(0f, t0), new GVector2(1f, t0), new GVector2(1f, t1));
                EmitTriCwUv(st, l0, r1, l1, nBot, nBot, nBot, c0 * 0.72f, c1 * 0.72f, c1 * 0.72f, new GVector2(0f, t0), new GVector2(1f, t1), new GVector2(0f, t1));
            }
        }

        return st.Commit();
    }

    private static void EvalFernSpine(float t, float heightScale, GVector3 dir, out GVector3 spine, out float halfWidth)
    {
        float r = 0.08f + t * 1.05f;
        float y = MathF.Sin(t * MathF.PI * 0.82f) * 0.78f * heightScale + 0.06f;
        spine = dir * r + GVector3.Up * y;
        halfWidth = 0.24f * MathF.Sin(Math.Clamp(t * 0.88f + 0.12f, 0.0f, 1.0f) * MathF.PI);
    }

    private static ArrayMesh BuildConiferPineCrownMesh()
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);

        // 7 overlapping multi-tier evergreen bough whorls with feathered 3D needle-spray fans & snow-dusted apex
        const int tiers = 7;
        for (int tier = 0; tier < tiers; tier++)
        {
            float tierT = tier / (float)(tiers - 1);
            float baseY = tier * 0.125f;
            float boughLen = (1.0f - tierT * 0.76f) * 1.08f;
            int boughCount = tier >= 5 ? 6 : (tier >= 3 ? 8 : 9);
            float twist = tier * 0.43f;
            float droop = 0.15f * (1.0f - tierT * 0.65f);
            float width = 0.32f - tierT * 0.15f;

            GColor innerCol = new(0.38f + tierT * 0.14f, 0.42f + tierT * 0.14f, 0.42f + tierT * 0.16f, 1.0f);
            GColor tipCol = tier >= 5
                ? new GColor(0.90f, 0.95f, 1.0f, 1.0f)
                : new GColor(0.72f + tierT * 0.12f, 0.80f + tierT * 0.10f, 0.78f + tierT * 0.12f, 1.0f);

            for (int b = 0; b < boughCount; b++)
            {
                float az = twist + (TwoPiTrees * b) / boughCount + ((b & 1) * 0.08f);
                GVector3 dir = new(MathF.Cos(az), 0f, MathF.Sin(az));
                GVector3 side = new(-dir.Z, 0f, dir.X);
                float len = boughLen * ((b & 1) == 0 ? 1.0f : 0.86f);
                EmitDroopingNeedleBoughFanCw(st, baseY + 0.09f, dir, side, len, width, droop, archLift: 0.045f, tipLift: 0.025f, innerCol, tipCol);
            }

            // Narrow inner woody-shoot collar inside the dense needle rachis band (UV.x = 0.46..0.54 stays solid)
            GVector3 apex = new(0f, baseY + 0.24f - tierT * 0.05f, 0f);
            float coreR = boughLen * 0.16f;
            const int coreSegs = 6;
            for (int s = 0; s < coreSegs; s++)
            {
                float a0 = twist + (TwoPiTrees * s) / coreSegs;
                float a1 = twist + (TwoPiTrees * (s + 1)) / coreSegs;
                GVector3 p0 = new(MathF.Cos(a0) * coreR, baseY + 0.02f, MathF.Sin(a0) * coreR);
                GVector3 p1 = new(MathF.Cos(a1) * coreR, baseY + 0.02f, MathF.Sin(a1) * coreR);
                GVector3 outN = ((p0 + p1) * 0.5f + new GVector3(0f, coreR * 0.6f, 0f)).Normalized();
                EmitTriCwUv(st, p0, apex, p1, outN, GVector3.Up, outN, innerCol, tipCol, innerCol, new GVector2(0.46f, 0.12f), new GVector2(0.50f, 0.52f), new GVector2(0.54f, 0.12f));
            }
        }
        return st.Commit();
    }

    private static ArrayMesh BuildRedwoodBoughCrownMesh()
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);

        // 7 staggered tiers of layered drooping ancient-redwood needle-bough fans with upturned feathered tips
        const int tiers = 7;
        for (int tier = 0; tier < tiers; tier++)
        {
            float tierT = tier / (float)(tiers - 1);
            float y = 0.04f + tier * 0.145f;
            float tierScale = 1.14f - tierT * 0.64f;
            int boughs = tier >= 5 ? 5 : 7;
            GColor innerCol = new(0.40f + tierT * 0.08f, 0.42f + tierT * 0.08f, 0.40f + tierT * 0.08f, 1.0f);
            GColor tipCol = new(0.88f + tierT * 0.06f, 0.92f + tierT * 0.04f, 0.86f + tierT * 0.06f, 1.0f);

            for (int l = 0; l < boughs; l++)
            {
                float a = (l / (float)boughs) * TwoPiTrees + tier * 0.56f;
                GVector3 dir = new(MathF.Cos(a), 0f, MathF.Sin(a));
                GVector3 side = new(-dir.Z, 0f, dir.X);
                float len = (0.96f + ((l & 1) == 0 ? 0.16f : -0.06f)) * tierScale;
                float w = 0.38f * tierScale;
                float droop = 0.17f * tierScale;
                EmitDroopingNeedleBoughFanCw(st, y, dir, side, len, w, droop, archLift: 0.07f * tierScale, tipLift: 0.065f * tierScale, innerCol, tipCol);
            }
        }
        return st.Commit();
    }

    private static void EmitDroopingNeedleBoughFanCw(
        SurfaceTool st,
        float rootY,
        GVector3 dir,
        GVector3 side,
        float length,
        float halfWidth,
        float droop,
        float archLift,
        float tipLift,
        GColor innerCol,
        GColor tipCol)
    {
        const int segs = 4;
        GVector3 upAxis = GVector3.Up;
        // Canted cross-plane vectors so every needle bough has 3D feathered needle volume from any angle
        GVector3 crossSide = (side * 0.58f + upAxis * 0.81f).Normalized();
        GVector3 crossNormal = (side * 0.81f - upAxis * 0.58f).Normalized();

        for (int s = 0; s < segs; s++)
        {
            float t0 = (float)s / segs;
            float t1 = (float)(s + 1) / segs;
            float r0 = 0.05f + t0 * length;
            float r1 = 0.05f + t1 * length;
            float y0 = rootY + archLift * MathF.Sin(t0 * MathF.PI) - droop * t0 * t0 + tipLift * MathF.Pow(t0, 3.0f);
            float y1 = rootY + archLift * MathF.Sin(t1 * MathF.PI) - droop * t1 * t1 + tipLift * MathF.Pow(t1, 3.0f);
            float w0 = halfWidth * MathF.Sin(Math.Clamp(t0 * 0.85f + 0.15f, 0f, 1f) * MathF.PI);
            float w1 = halfWidth * MathF.Sin(Math.Clamp(t1 * 0.85f + 0.15f, 0f, 1f) * MathF.PI);

            GVector3 m0 = dir * r0 + upAxis * (y0 + 0.03f * (1f - t0));
            GVector3 m1 = dir * r1 + upAxis * (y1 + 0.03f * (1f - t1));
            GVector3 l0 = dir * r0 - side * w0 + upAxis * (y0 - w0 * 0.22f);
            GVector3 l1 = dir * r1 - side * w1 + upAxis * (y1 - w1 * 0.22f);
            GVector3 rPt0 = dir * r0 + side * w0 + upAxis * (y0 - w0 * 0.22f);
            GVector3 rPt1 = dir * r1 + side * w1 + upAxis * (y1 - w1 * 0.22f);

            GVector3 nL = (upAxis - side * 0.36f + dir * 0.15f).Normalized();
            GVector3 nR = (upAxis + side * 0.36f + dir * 0.15f).Normalized();
            GColor c0 = innerCol.Lerp(tipCol, t0);
            GColor c1 = innerCol.Lerp(tipCol, t1);

            // Primary V-folded horizontal feathered needle spray (cull_disabled renders upper & underside cleanly)
            EmitTriCwUv(st, m0, l0, l1, upAxis, nL, nL, c0, c0, c1, new GVector2(0.5f, t0), new GVector2(0f, t0), new GVector2(0f, t1));
            EmitTriCwUv(st, m0, l1, m1, upAxis, nL, upAxis, c0, c1, c1, new GVector2(0.5f, t0), new GVector2(0f, t1), new GVector2(0.5f, t1));
            EmitTriCwUv(st, m0, rPt1, rPt0, upAxis, nR, nR, c0, c1, c0, new GVector2(0.5f, t0), new GVector2(1f, t1), new GVector2(1f, t0));
            EmitTriCwUv(st, m0, m1, rPt1, upAxis, upAxis, nR, c0, c1, c1, new GVector2(0.5f, t0), new GVector2(0.5f, t1), new GVector2(1f, t1));

            // Intersecting canted upper needle-tuft fin for lush 3D needle silhouette depth
            float cw0 = w0 * 0.66f;
            float cw1 = w1 * 0.66f;
            GVector3 cL0 = m0 - crossSide * cw0;
            GVector3 cR0 = m0 + crossSide * cw0;
            GVector3 cL1 = m1 - crossSide * cw1;
            GVector3 cR1 = m1 + crossSide * cw1;
            EmitTriCwUv(st, cL0, cL1, cR1, crossNormal, crossNormal, crossNormal, c0 * 0.94f, c1 * 0.94f, c1 * 0.94f, new GVector2(0f, t0), new GVector2(0f, t1), new GVector2(1f, t1));
            EmitTriCwUv(st, cL0, cR1, cR0, crossNormal, crossNormal, crossNormal, c0 * 0.94f, c1 * 0.94f, c0 * 0.94f, new GVector2(0f, t0), new GVector2(1f, t1), new GVector2(1f, t0));
        }
    }

    private static ArrayMesh BuildSaguaroCactusMesh()
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);

        GColor botCol = new(0.52f, 0.58f, 0.48f, 1.0f);
        GColor topCol = new(0.92f, 0.96f, 0.86f, 1.0f);

        // 12-ribbed cylindrical fluted main stem
        Span<GVector3> mainSpine = stackalloc GVector3[6];
        Span<float> mainRadii = stackalloc float[6];
        for (int i = 0; i < 6; i++)
        {
            float f = i / 5.0f;
            mainSpine[i] = new GVector3(0f, f * 0.94f, 0f);
            mainRadii[i] = (0.31f - 0.05f * f) * (i == 5 ? 0.86f : 1.0f);
        }
        EmitFlutedCactusTubeCw(st, mainSpine, mainRadii, ribs: 12, capTop: true, botCol, topCol);

        // Right smooth curved elbow + upward fluted arm
        Span<GVector3> rightSpine = stackalloc GVector3[7];
        Span<float> rightRadii = stackalloc float[7];
        for (int i = 0; i < 7; i++)
        {
            float f = i / 6.0f;
            float arc = f * (MathF.PI * 0.5f);
            rightSpine[i] = i <= 4
                ? new GVector3(0.18f + 0.46f * MathF.Sin(arc * 1.1f), 0.36f + 0.24f * (1f - MathF.Cos(arc * 1.1f)), 0.03f)
                : new GVector3(0.64f, 0.60f + (i - 4) * 0.14f, 0.03f);
            rightRadii[i] = (0.14f + 0.03f * MathF.Sin(f * MathF.PI)) * (i == 6 ? 0.84f : 1.0f);
        }
        EmitFlutedCactusTubeCw(st, rightSpine, rightRadii, ribs: 12, capTop: true, botCol, topCol);

        // Left higher smooth curved elbow + shorter upward fluted arm
        Span<GVector3> leftSpine = stackalloc GVector3[7];
        Span<float> leftRadii = stackalloc float[7];
        for (int i = 0; i < 7; i++)
        {
            float f = i / 6.0f;
            float arc = f * (MathF.PI * 0.5f);
            leftSpine[i] = i <= 4
                ? new GVector3(-0.16f - 0.38f * MathF.Sin(arc * 1.1f), 0.52f + 0.20f * (1f - MathF.Cos(arc * 1.1f)), -0.04f)
                : new GVector3(-0.54f, 0.72f + (i - 4) * 0.11f, -0.04f);
            leftRadii[i] = (0.125f + 0.025f * MathF.Sin(f * MathF.PI)) * (i == 6 ? 0.84f : 1.0f);
        }
        EmitFlutedCactusTubeCw(st, leftSpine, leftRadii, ribs: 12, capTop: true, botCol, topCol);

        return st.Commit();
    }

    private static void EmitFlutedCactusTubeCw(
        SurfaceTool st,
        ReadOnlySpan<GVector3> spine,
        ReadOnlySpan<float> radii,
        int ribs,
        bool capTop,
        GColor botCol,
        GColor topCol)
    {
        int segs = ribs * 2;
        for (int sIdx = 0; sIdx < spine.Length - 1; sIdx++)
        {
            GVector3 p0 = spine[sIdx];
            GVector3 p1 = spine[sIdx + 1];
            GVector3 tang0 = (sIdx == 0 ? (p1 - p0) : (spine[sIdx + 1] - spine[sIdx - 1])).Normalized();
            GVector3 tang1 = (sIdx + 2 < spine.Length ? (spine[sIdx + 2] - p0) : (p1 - p0)).Normalized();
            GVector3 ref0 = MathF.Abs(tang0.Z) < 0.9f ? GVector3.Back : GVector3.Right;
            GVector3 u0 = ref0.Cross(tang0).Normalized();
            GVector3 w0 = tang0.Cross(u0).Normalized();
            GVector3 ref1 = MathF.Abs(tang1.Z) < 0.9f ? GVector3.Back : GVector3.Right;
            GVector3 u1 = ref1.Cross(tang1).Normalized();
            GVector3 w1 = tang1.Cross(u1).Normalized();

            float f0 = (float)sIdx / (spine.Length - 1);
            float f1 = (float)(sIdx + 1) / (spine.Length - 1);
            GColor c0 = botCol.Lerp(topCol, f0);
            GColor c1 = botCol.Lerp(topCol, f1);

            for (int i = 0; i < segs; i++)
            {
                float a0 = TwoPiTrees * i / segs;
                float a1 = TwoPiTrees * (i + 1) / segs;
                float flute0 = (i & 1) == 0 ? 1.11f : 0.87f;
                float flute1 = ((i + 1) & 1) == 0 ? 1.11f : 0.87f;
                float ca0 = MathF.Cos(a0), sa0 = MathF.Sin(a0);
                float ca1 = MathF.Cos(a1), sa1 = MathF.Sin(a1);

                GVector3 d00 = u0 * ca0 + w0 * sa0;
                GVector3 d01 = u0 * ca1 + w0 * sa1;
                GVector3 d10 = u1 * ca0 + w1 * sa0;
                GVector3 d11 = u1 * ca1 + w1 * sa1;

                GVector3 v00 = p0 + d00 * (radii[sIdx] * flute0);
                GVector3 v01 = p0 + d01 * (radii[sIdx] * flute1);
                GVector3 v10 = p1 + d10 * (radii[sIdx + 1] * flute0);
                GVector3 v11 = p1 + d11 * (radii[sIdx + 1] * flute1);

                GColor vc00 = c0 * ((i & 1) == 0 ? 1.04f : 0.78f);
                GColor vc01 = c0 * (((i + 1) & 1) == 0 ? 1.04f : 0.78f);
                GColor vc10 = c1 * ((i & 1) == 0 ? 1.04f : 0.78f);
                GColor vc11 = c1 * (((i + 1) & 1) == 0 ? 1.04f : 0.78f);

                EmitTriCwUv(st, v00, v01, v11, d00, d01, d11, vc00, vc01, vc11, new GVector2((float)i / segs, f0), new GVector2((float)(i + 1) / segs, f0), new GVector2((float)(i + 1) / segs, f1));
                EmitTriCwUv(st, v00, v11, v10, d00, d11, d10, vc00, vc11, vc10, new GVector2((float)i / segs, f0), new GVector2((float)(i + 1) / segs, f1), new GVector2((float)i / segs, f1));
            }
        }

        if (capTop)
        {
            GVector3 tipCenter = spine[^1];
            GVector3 tipDir = (spine[^1] - spine[^2]).Normalized();
            GVector3 refT = MathF.Abs(tipDir.Z) < 0.9f ? GVector3.Back : GVector3.Right;
            GVector3 uT = refT.Cross(tipDir).Normalized();
            GVector3 wT = tipDir.Cross(uT).Normalized();
            float rTip = radii[^1];
            GVector3 apex = tipCenter + tipDir * (rTip * 0.72f);

            for (int i = 0; i < segs; i++)
            {
                float a0 = TwoPiTrees * i / segs;
                float a1 = TwoPiTrees * (i + 1) / segs;
                float flute0 = (i & 1) == 0 ? 1.11f : 0.87f;
                float flute1 = ((i + 1) & 1) == 0 ? 1.11f : 0.87f;
                GVector3 d0 = uT * MathF.Cos(a0) + wT * MathF.Sin(a0);
                GVector3 d1 = uT * MathF.Cos(a1) + wT * MathF.Sin(a1);
                GVector3 v0 = tipCenter + d0 * (rTip * flute0);
                GVector3 v1 = tipCenter + d1 * (rTip * flute1);
                EmitTriCwUv(st, v0, v1, apex, d0, d1, tipDir, topCol, topCol, topCol, new GVector2((float)i / segs, 1f), new GVector2((float)(i + 1) / segs, 1f), new GVector2(0.5f, 1f));
            }
        }
    }

    private static ArrayMesh BuildVolcanicBasaltVentMesh()
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);

        // 8 staggered 6-sided basalt columns with breached front spillways, glowing inter-column seams,
        // horizontal/diagonal Voronoi fracture bands, and an illuminated caldera throat + molten pool.
        // UV.y >= 0.95 triggers the animated 3D Voronoi blackbody magma emission in CreateRadialBasaltVentShaderMaterial.
        const int colCount = 8;
        const int hexSides = 6;
        GColor darkCol = new(0.46f, 0.45f, 0.50f, 1.0f);
        GColor midCol = new(0.64f, 0.62f, 0.68f, 1.0f);
        GColor topCol = new(0.84f, 0.80f, 0.86f, 1.0f);
        GColor emberRimCol = new(1.0f, 0.72f, 0.48f, 1.0f);
        GColor poolCol = new(1.0f, 0.96f, 0.88f, 1.0f);

        Span<float> colAz = stackalloc float[colCount];
        Span<float> colHeights = stackalloc float[colCount];

        for (int c = 0; c < colCount; c++)
        {
            float h0 = MathF.Sin(c * 23.17f + 1.13f) * 43758.5453f;
            float r0 = h0 - MathF.Floor(h0);
            float h1 = MathF.Sin(c * 61.91f + 3.47f) * 28411.317f;
            float r1 = h1 - MathF.Floor(h1);

            float az = (TwoPiTrees * c) / colCount + (r0 - 0.5f) * 0.10f;
            float ringR = 0.58f + r1 * 0.09f;
            bool isBreach = c == 1 || c == 5;
            float colH = isBreach ? (0.44f + r0 * 0.10f) : (((c & 1) == 0 ? 0.90f : 0.68f) + r0 * 0.16f);
            float colR = 0.21f + r1 * 0.04f;
            float yaw = az + 0.28f;
            GVector3 colCenter = new(MathF.Cos(az) * ringR, 0f, MathF.Sin(az) * ringR);

            colAz[c] = az;
            colHeights[c] = colH;

            for (int s = 0; s < hexSides; s++)
            {
                float a0 = yaw + (TwoPiTrees * s) / hexSides;
                float a1 = yaw + (TwoPiTrees * (s + 1)) / hexSides;
                float cos0 = MathF.Cos(a0), sin0 = MathF.Sin(a0);
                float cos1 = MathF.Cos(a1), sin1 = MathF.Sin(a1);
                GVector3 outDir = new(MathF.Cos((a0 + a1) * 0.5f), 0.06f, MathF.Sin((a0 + a1) * 0.5f));
                float u0 = (float)s / hexSides;
                float u1 = (float)(s + 1) / hexSides;

                float facetShade = 0.84f + 0.16f * MathF.Sin(s * 2.17f + c * 1.63f);
                GColor fDark = new(darkCol.R * facetShade, darkCol.G * facetShade, darkCol.B * facetShade, 1.0f);
                GColor fMid = new(midCol.R * facetShade, midCol.G * facetShade, midCol.B * facetShade, 1.0f);
                GColor fTop = new(topCol.R * facetShade, topCol.G * facetShade, topCol.B * facetShade, 1.0f);

                void EmitColumnBand(float y00, float y10, float rBot, float uvBot, GColor cBot, float y01, float y11, float rTop, float uvTop, GColor cTop)
                {
                    GVector3 p00 = colCenter + new GVector3(cos0 * colR * rBot, y00, sin0 * colR * rBot);
                    GVector3 p10 = colCenter + new GVector3(cos1 * colR * rBot, y10, sin1 * colR * rBot);
                    GVector3 p01 = colCenter + new GVector3(cos0 * colR * rTop, y01, sin0 * colR * rTop);
                    GVector3 p11 = colCenter + new GVector3(cos1 * colR * rTop, y11, sin1 * colR * rTop);
                    EmitFacetedTriCwUv(st, p00, p01, p11, cBot, cTop, cTop, new GVector2(u0, uvBot), new GVector2(u0, uvTop), new GVector2(u1, uvTop), outDir);
                    EmitFacetedTriCwUv(st, p00, p11, p10, cBot, cTop, cBot, new GVector2(u0, uvBot), new GVector2(u1, uvTop), new GVector2(u1, uvBot), outDir);
                }

                // Lower diagonal fracture band across outer & inner column faces
                float crackY0 = isBreach ? 0.22f : (0.28f + r0 * 0.08f);
                float w0 = MathF.Sin(a0 * 2.0f + c * 1.4f) * 0.030f;
                float w1 = MathF.Sin(a1 * 2.0f + c * 1.4f) * 0.030f;
                float yBot0 = crackY0 + w0 - 0.022f, yBot1 = crackY0 + w1 - 0.022f;
                float yTop0 = crackY0 + w0 + 0.022f, yTop1 = crackY0 + w1 + 0.022f;

                EmitColumnBand(-0.08f, -0.08f, 1.08f, 0.00f, fDark, yBot0, yBot1, 1.01f, 0.36f, fMid);
                EmitColumnBand(yBot0, yBot1, 1.01f, 0.88f, fMid, yBot0 + 0.010f, yBot1 + 0.010f, 0.90f, 0.965f, emberRimCol);
                EmitColumnBand(yBot0 + 0.010f, yBot1 + 0.010f, 0.90f, 0.985f, poolCol, yTop0 - 0.010f, yTop1 - 0.010f, 0.90f, 0.985f, poolCol);
                EmitColumnBand(yTop0 - 0.010f, yTop1 - 0.010f, 0.90f, 0.965f, emberRimCol, yTop0, yTop1, 0.99f, 0.88f, fMid);

                if (!isBreach && colH > 0.72f)
                {
                    // Second upper fracture seam on taller basalt spires
                    float crackY1 = colH * 0.68f;
                    float uW0 = MathF.Cos(a0 * 2.0f + c * 2.1f) * 0.026f;
                    float uW1 = MathF.Cos(a1 * 2.0f + c * 2.1f) * 0.026f;
                    float y2Bot0 = crackY1 + uW0 - 0.020f, y2Bot1 = crackY1 + uW1 - 0.020f;
                    float y2Top0 = crackY1 + uW0 + 0.020f, y2Top1 = crackY1 + uW1 + 0.020f;

                    EmitColumnBand(yTop0, yTop1, 0.99f, 0.42f, fMid, y2Bot0, y2Bot1, 0.96f, 0.62f, fMid);
                    EmitColumnBand(y2Bot0, y2Bot1, 0.96f, 0.88f, fMid, y2Bot0 + 0.009f, y2Bot1 + 0.009f, 0.88f, 0.965f, emberRimCol);
                    EmitColumnBand(y2Bot0 + 0.009f, y2Bot1 + 0.009f, 0.88f, 0.985f, poolCol, y2Top0 - 0.009f, y2Top1 - 0.009f, 0.88f, 0.985f, poolCol);
                    EmitColumnBand(y2Top0 - 0.009f, y2Top1 - 0.009f, 0.88f, 0.965f, emberRimCol, y2Top0, y2Top1, 0.95f, 0.88f, fMid);
                    EmitColumnBand(y2Top0, y2Top1, 0.95f, 0.66f, fMid, colH, colH, 0.92f, 0.82f, fTop);
                }
                else
                {
                    EmitColumnBand(yTop0, yTop1, 0.99f, 0.44f, fMid, colH, colH, 0.92f, 0.82f, fTop);
                }

                // Crisp flat-topped hexagonal basalt cap
                GVector3 t0 = colCenter + new GVector3(cos0 * colR * 0.92f, colH, sin0 * colR * 0.92f);
                GVector3 t1 = colCenter + new GVector3(cos1 * colR * 0.92f, colH, sin1 * colR * 0.92f);
                GVector3 capCenter = colCenter + new GVector3(0f, colH + 0.02f, 0f);
                EmitFacetedTriCwUv(st, t0, capCenter, t1, fTop, fTop, fTop, new GVector2(u0, 0.82f), new GVector2(0.5f, 0.84f), new GVector2(u1, 0.82f), GVector3.Up);
            }
        }

        // Glowing inter-column vertical magma seams nested in the 8 joints between basalt columns
        for (int c = 0; c < colCount; c++)
        {
            int next = (c + 1) % colCount;
            GVector3 d0 = new(MathF.Cos(colAz[c]), 0f, MathF.Sin(colAz[c]));
            GVector3 d1 = new(MathF.Cos(colAz[next]), 0f, MathF.Sin(colAz[next]));
            GVector3 seamDir = (d0 + d1).Normalized();
            GVector3 seamTan = new(-seamDir.Z, 0f, seamDir.X);

            float seamBotY = 0.02f;
            float seamTopY = MathF.Min(colHeights[c], colHeights[next]) * 0.94f;
            float rInner = 0.44f;
            float rRidge = 0.67f;
            float wInner = 0.14f;
            float wCore = 0.024f;

            GVector3 bL = seamDir * rInner - seamTan * wInner + new GVector3(0f, seamBotY, 0f);
            GVector3 bCL = seamDir * rRidge - seamTan * wCore + new GVector3(0f, seamBotY, 0f);
            GVector3 bCR = seamDir * rRidge + seamTan * wCore + new GVector3(0f, seamBotY, 0f);
            GVector3 bR = seamDir * rInner + seamTan * wInner + new GVector3(0f, seamBotY, 0f);

            GVector3 tL = seamDir * (rInner - 0.02f) - seamTan * (wInner * 0.82f) + new GVector3(0f, seamTopY, 0f);
            GVector3 tCL = seamDir * (rRidge - 0.03f) - seamTan * (wCore * 0.85f) + new GVector3(0f, seamTopY, 0f);
            GVector3 tCR = seamDir * (rRidge - 0.03f) + seamTan * (wCore * 0.85f) + new GVector3(0f, seamTopY, 0f);
            GVector3 tR = seamDir * (rInner - 0.02f) + seamTan * (wInner * 0.82f) + new GVector3(0f, seamTopY, 0f);

            GVector3 nLeft = (seamDir - seamTan * 0.55f).Normalized();
            GVector3 nRight = (seamDir + seamTan * 0.55f).Normalized();
            GVector2 uvFlank0 = new(0.1f, 0.955f), uvFlank1 = new(0.1f, 0.960f);
            GVector2 uvCore0 = new(0.5f, 0.985f), uvCore1 = new(0.5f, 0.995f);

            EmitFacetedTriCwUv(st, bL, tL, tCL, emberRimCol, emberRimCol, poolCol, uvFlank0, uvFlank1, uvCore1, nLeft);
            EmitFacetedTriCwUv(st, bL, tCL, bCL, emberRimCol, poolCol, poolCol, uvFlank0, uvCore1, uvCore0, nLeft);

            EmitFacetedTriCwUv(st, bCL, tCL, tCR, poolCol, poolCol, poolCol, uvCore0, uvCore1, uvCore1, seamDir);
            EmitFacetedTriCwUv(st, bCL, tCR, bCR, poolCol, poolCol, poolCol, uvCore0, uvCore1, uvCore0, seamDir);

            EmitFacetedTriCwUv(st, bCR, tCR, tR, poolCol, poolCol, emberRimCol, uvCore0, uvCore1, uvFlank1, nRight);
            EmitFacetedTriCwUv(st, bCR, tR, bR, poolCol, emberRimCol, emberRimCol, uvCore0, uvFlank1, uvFlank0, nRight);

            // Sloped magma bridge tying the vertical joint seam into the upper caldera throat
            GVector3 bridgeInL = seamDir * 0.42f - seamTan * 0.08f + new GVector3(0f, MathF.Min(seamTopY, 0.72f), 0f);
            GVector3 bridgeInR = seamDir * 0.42f + seamTan * 0.08f + new GVector3(0f, MathF.Min(seamTopY, 0.72f), 0f);
            GVector3 bridgeN = (seamDir * 0.45f + GVector3.Up).Normalized();
            EmitFacetedTriCwUv(st, tCL, bridgeInL, bridgeInR, poolCol, poolCol, poolCol, uvCore1, uvCore1, uvCore1, bridgeN);
            EmitFacetedTriCwUv(st, tCL, bridgeInR, tCR, poolCol, poolCol, poolCol, uvCore1, uvCore1, uvCore1, bridgeN);
        }

        // Illuminated inner caldera throat, glowing caldera rim bevel, and convective molten lava pool
        const int throatSegs = 16;
        const float poolR = 0.36f;
        const float midThroatR = 0.45f;
        const float rimR = 0.52f;
        const float outerLipR = 0.59f;
        const float poolY = 0.58f;
        const float midThroatY = 0.68f;
        GVector3 poolCenter = new(0f, poolY + 0.025f, 0f);

        float breachAz1 = colAz[1];
        float breachAz5 = colAz[5];
        float CalcRimY(float a)
        {
            float b1 = MathF.Max(0f, MathF.Cos(a - breachAz1));
            float b5 = MathF.Max(0f, MathF.Cos(a - breachAz5));
            float dip = 0.14f * MathF.Pow(MathF.Max(b1, b5), 3.0f);
            return 0.76f - dip;
        }

        for (int s = 0; s < throatSegs; s++)
        {
            float a0 = (TwoPiTrees * s) / throatSegs;
            float a1 = (TwoPiTrees * (s + 1)) / throatSegs;
            float cos0 = MathF.Cos(a0), sin0 = MathF.Sin(a0);
            float cos1 = MathF.Cos(a1), sin1 = MathF.Sin(a1);
            float rimY0 = CalcRimY(a0);
            float rimY1 = CalcRimY(a1);

            GVector3 p0 = new(cos0 * poolR, poolY, sin0 * poolR);
            GVector3 p1 = new(cos1 * poolR, poolY, sin1 * poolR);
            GVector3 m0 = new(cos0 * midThroatR, midThroatY, sin0 * midThroatR);
            GVector3 m1 = new(cos1 * midThroatR, midThroatY, sin1 * midThroatR);
            GVector3 r0 = new(cos0 * rimR, rimY0, sin0 * rimR);
            GVector3 r1 = new(cos1 * rimR, rimY1, sin1 * rimR);
            GVector3 o0 = new(cos0 * outerLipR, rimY0 - 0.05f, sin0 * outerLipR);
            GVector3 o1 = new(cos1 * outerLipR, rimY1 - 0.05f, sin1 * outerLipR);

            float aMid = (a0 + a1) * 0.5f;
            GVector3 inwardUp = new GVector3(-MathF.Cos(aMid), 0.65f, -MathF.Sin(aMid)).Normalized();
            GVector3 rimOutUp = new GVector3(MathF.Cos(aMid) * 0.55f, 0.85f, MathF.Sin(aMid) * 0.55f).Normalized();
            float u0 = (float)s / throatSegs;
            float u1 = (float)(s + 1) / throatSegs;

            // Lower molten throat wall (strong upward volcanic glow)
            EmitFacetedTriCwUv(st, p0, m0, m1, poolCol, emberRimCol, emberRimCol, new GVector2(u0, 0.975f), new GVector2(u0, 0.958f), new GVector2(u1, 0.958f), inwardUp);
            EmitFacetedTriCwUv(st, p0, m1, p1, poolCol, emberRimCol, poolCol, new GVector2(u0, 0.975f), new GVector2(u1, 0.958f), new GVector2(u1, 0.975f), inwardUp);

            // Upper glowing caldera rim wall
            EmitFacetedTriCwUv(st, m0, r0, r1, emberRimCol, poolCol, poolCol, new GVector2(u0, 0.958f), new GVector2(u0, 0.962f), new GVector2(u1, 0.962f), inwardUp);
            EmitFacetedTriCwUv(st, m0, r1, m1, emberRimCol, poolCol, emberRimCol, new GVector2(u0, 0.958f), new GVector2(u1, 0.962f), new GVector2(u1, 0.958f), inwardUp);

            // Outer caldera rim bevel transitioning from molten lip into dark charred basalt
            EmitFacetedTriCwUv(st, r0, o0, o1, poolCol, darkCol, darkCol, new GVector2(u0, 0.962f), new GVector2(u0, 0.89f), new GVector2(u1, 0.89f), rimOutUp);
            EmitFacetedTriCwUv(st, r0, o1, r1, poolCol, darkCol, poolCol, new GVector2(u0, 0.962f), new GVector2(u1, 0.89f), new GVector2(u1, 0.962f), rimOutUp);

            // Sunken convective molten caldera pool (UV.y = 1.0 triggers blackbody Voronoi veins)
            EmitFacetedTriCwUv(st, p0, poolCenter, p1, poolCol, poolCol, poolCol, new GVector2(u0, 1.0f), new GVector2(0.5f, 1.0f), new GVector2(u1, 1.0f), GVector3.Up);
        }

        return st.Commit();
    }

    private static ArrayMesh BuildAmethystCrystalSpireMesh()
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);

        // 8 pointed hexagonal/octagonal basalt-crystal collar prisms ringing the base (UV.y <= 0.16 signals basalt matrix in crystalMat)
        const int collarChunks = 8;
        GColor geodeDark = new(0.13f, 0.12f, 0.15f, 1.0f);
        GColor geodeRim = new(0.24f, 0.21f, 0.28f, 1.0f);
        GColor geodeTip = new(0.42f, 0.34f, 0.56f, 1.0f);
        Span<GVector3> collarBotRing = stackalloc GVector3[8];
        Span<GVector3> collarMidRing = stackalloc GVector3[8];
        for (int g = 0; g < collarChunks; g++)
        {
            int cSegs = (g % 2 == 0) ? 6 : 8;
            float ga = (TwoPiTrees * g) / collarChunks + 0.18f;
            float dist = 0.34f + (g % 2) * 0.08f;
            GVector3 cPos = new(MathF.Cos(ga) * dist, -0.02f + (g % 3) * 0.015f, MathF.Sin(ga) * dist);
            float prismR = 0.17f + (g % 3) * 0.032f;
            float prismH = 0.24f + (g % 3) * 0.055f;
            float shoulderH = prismH * 0.62f;
            float tilt = 0.44f + (g % 3) * 0.14f;
            Basis rot = new Basis(GVector3.Up, -ga + MathF.PI * 0.5f) * new Basis(GVector3.Right, tilt);
            GVector3 localTip = new(0.05f * prismR * ((g & 1) == 0 ? 1f : -1f), prismH, -0.04f * prismR);
            GVector3 worldTip = cPos + rot * localTip;
            GVector3 worldBotCenter = cPos;
            GVector3 downN = (rot * GVector3.Down).Normalized();

            for (int s = 0; s < cSegs; s++)
            {
                float a = (TwoPiTrees * s) / cSegs;
                float rx = MathF.Cos(a) * prismR;
                float rz = MathF.Sin(a) * prismR;
                float bevel = 1.0f + 0.08f * MathF.Sin(a * 3.0f + g);
                collarBotRing[s] = cPos + rot * new GVector3(rx * bevel, 0.0f, rz * bevel);
                collarMidRing[s] = cPos + rot * new GVector3(rx * 0.84f, shoulderH * (0.90f + 0.14f * MathF.Cos(a * 2.0f + g)), rz * 0.84f);
            }

            for (int s = 0; s < cSegs; s++)
            {
                int sNext = (s + 1) % cSegs;
                float aMid = (TwoPiTrees * (s + 0.5f)) / cSegs;
                GVector3 wallOut = (rot * new GVector3(MathF.Cos(aMid), 0.14f, MathF.Sin(aMid))).Normalized();
                GVector3 tipOut = (rot * new GVector3(MathF.Cos(aMid) * 0.72f, 0.70f, MathF.Sin(aMid) * 0.72f)).Normalized();
                float u0 = (float)s / cSegs;
                float u1 = (float)(s + 1) / cSegs;

                EmitFacetedTriCwUv(st, collarBotRing[s], collarMidRing[s], collarMidRing[sNext], geodeDark, geodeRim, geodeRim, new GVector2(u0, 0.02f), new GVector2(u0, 0.14f), new GVector2(u1, 0.14f), wallOut);
                EmitFacetedTriCwUv(st, collarBotRing[s], collarMidRing[sNext], collarBotRing[sNext], geodeDark, geodeRim, geodeDark, new GVector2(u0, 0.02f), new GVector2(u1, 0.14f), new GVector2(u1, 0.02f), wallOut);
                EmitFacetedTriCwUv(st, collarMidRing[s], worldTip, collarMidRing[sNext], geodeRim, geodeTip, geodeRim, new GVector2(u0, 0.14f), new GVector2(0.5f, 0.27f), new GVector2(u1, 0.14f), tipOut);
                EmitFacetedTriCwUv(st, collarBotRing[s], collarBotRing[sNext], worldBotCenter, geodeDark, geodeDark, geodeDark, new GVector2(u0, 0.02f), new GVector2(u1, 0.02f), new GVector2(0.5f, 0.02f), downN);
            }
        }

        // 7 faceted 6-sided amethyst prisms + exact asymmetric 3-facet quartz terminations (strict flat normals)
        const int shards = 7;
        const int segs = 6;
        GColor botCol = new(0.56f, 0.48f, 0.72f, 1.0f);
        GColor tipCol = new(1.0f, 0.94f, 1.0f, 1.0f);
        Span<GVector3> bRing = stackalloc GVector3[segs];
        Span<GVector3> mRing = stackalloc GVector3[segs];
        Span<GVector3> termN = stackalloc GVector3[3];

        for (int k = 0; k < shards; k++)
        {
            float yaw = k == 0 ? 0.15f : (TwoPiTrees * (k - 1)) / (shards - 1) + 0.28f;
            float tilt = k == 0 ? 0.05f : 0.22f + (k % 3) * 0.11f;
            float shardH = k == 0 ? 1.12f : 0.56f + (k % 3) * 0.16f;
            float shardR = k == 0 ? 0.30f : 0.17f + (k % 2) * 0.04f;
            Basis rot = new Basis(GVector3.Up, yaw) * new Basis(GVector3.Right, tilt);
            GVector3 offset = k == 0 ? new GVector3(0f, 0.06f, 0f) : new GVector3(MathF.Cos(yaw) * 0.26f, 0.06f, MathF.Sin(yaw) * 0.26f);

            // Offset asymmetric apex inside local prism space + 3 asymmetric termination plane normals
            GVector3 localApex = new(0.05f * shardR * ((k & 1) == 0 ? 1f : -1f), shardH, -0.04f * shardR);
            for (int f = 0; f < 3; f++)
            {
                float fa = (TwoPiTrees * f) / 3.0f + 0.52f;
                float slope = 0.72f + (f == 0 ? 0.18f : (f == 1 ? -0.10f : 0.04f));
                termN[f] = new GVector3(MathF.Cos(fa) * slope, 1.0f, MathF.Sin(fa) * slope).Normalized();
            }

            for (int s = 0; s < segs; s++)
            {
                float a = (TwoPiTrees * s) / segs;
                float rx = MathF.Cos(a) * shardR;
                float rz = MathF.Sin(a) * shardR;
                bRing[s] = offset + rot * new GVector3(rx, 0.0f, rz);

                // Intersect vertical prism edge with the 3 asymmetric termination planes so pairs share flat facets
                float shoulderY = shardH * 0.82f;
                for (int f = 0; f < 3; f++)
                {
                    GVector3 pn = termN[f];
                    float yHit = localApex.Y - ((rx - localApex.X) * pn.X + (rz - localApex.Z) * pn.Z) / pn.Y;
                    if (yHit < shoulderY) shoulderY = yHit;
                }
                shoulderY = MathF.Max(shardH * 0.45f, shoulderY);
                mRing[s] = offset + rot * new GVector3(rx * 0.94f, shoulderY, rz * 0.94f);
            }

            GVector3 worldApex = offset + rot * localApex;
            for (int s = 0; s < segs; s++)
            {
                int sNext = (s + 1) % segs;
                float aMid = (TwoPiTrees * (s + 0.5f)) / segs;
                GVector3 outN = (rot * new GVector3(MathF.Cos(aMid), 0.05f, MathF.Sin(aMid))).Normalized();
                float u0 = (float)s / segs;
                float u1 = (float)(s + 1) / segs;
                EmitFacetedTriCwUv(st, bRing[s], mRing[s], mRing[sNext], botCol, tipCol, tipCol, new GVector2(u0, 0.24f), new GVector2(u0, 0.78f), new GVector2(u1, 0.78f), outN);
                EmitFacetedTriCwUv(st, bRing[s], mRing[sNext], bRing[sNext], botCol, tipCol, botCol, new GVector2(u0, 0.24f), new GVector2(u1, 0.78f), new GVector2(u1, 0.24f), outN);
            }

            // Emit 3 planar asymmetric quartz termination facets (2 prism sides per facet)
            for (int f = 0; f < 3; f++)
            {
                int i0 = f * 2;
                int i1 = (i0 + 1) % segs;
                int i2 = (i0 + 2) % segs;
                GVector3 facetOut = (rot * termN[f]).Normalized();
                EmitFacetedTriCwUv(st, mRing[i0], worldApex, mRing[i1], tipCol, tipCol, tipCol, new GVector2(0f, 0.78f), new GVector2(0.5f, 1.0f), new GVector2(0.5f, 0.78f), facetOut);
                EmitFacetedTriCwUv(st, mRing[i1], worldApex, mRing[i2], tipCol, tipCol, tipCol, new GVector2(0.5f, 0.78f), new GVector2(0.5f, 1.0f), new GVector2(1f, 0.78f), facetOut);
            }
        }
        return st.Commit();
    }

    private static ArrayMesh BuildAmethystGeodeVeinMesh()
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);
        const int sides = 12;
        GColor crustBot = new(0.14f, 0.13f, 0.18f, 1f), crustRim = new(0.28f, 0.22f, 0.36f, 1f);
        Span<GVector3> bRing = stackalloc GVector3[sides];
        Span<GVector3> tRing = stackalloc GVector3[sides];
        for (int i = 0; i < sides; i++)
        {
            float a = (TwoPiTrees * i) / sides;
            float rMod = 1.05f + 0.24f * MathF.Sin(i * 2.3f) + 0.12f * MathF.Cos(i * 5.0f);
            bRing[i] = new GVector3(MathF.Cos(a) * rMod * 1.18f, -0.34f, MathF.Sin(a) * rMod * 1.18f);
            tRing[i] = new GVector3(MathF.Cos(a) * rMod * 0.84f, 0.14f + 0.06f * MathF.Cos(i * 3.1f), MathF.Sin(a) * rMod * 0.84f);
        }
        GVector3 basinFloor = new(0f, 0.04f, 0f);
        for (int i = 0; i < sides; i++)
        {
            int next = (i + 1) % sides;
            GVector3 wallOut = ((bRing[i] + bRing[next] + tRing[i] + tRing[next]) * 0.25f).Normalized();
            float u0 = (float)i / sides, u1 = (float)(i + 1) / sides;
            EmitFacetedTriCwUv(st, bRing[i], tRing[i], tRing[next], crustBot, crustRim, crustRim, new GVector2(u0, 0.04f), new GVector2(u0, 0.36f), new GVector2(u1, 0.36f), wallOut);
            EmitFacetedTriCwUv(st, bRing[i], tRing[next], bRing[next], crustBot, crustRim, crustBot, new GVector2(u0, 0.04f), new GVector2(u1, 0.36f), new GVector2(u1, 0.04f), wallOut);
            EmitFacetedTriCwUv(st, tRing[i], basinFloor, tRing[next], crustRim, crustBot, crustRim, new GVector2(u0, 0.36f), new GVector2(0.5f, 0.38f), new GVector2(u1, 0.36f), GVector3.Up);
        }

        // 10 radiating amethyst druzy teeth + 4 ground-hugging crystal veins around the geode basin (UV.y >= 0.60)
        GColor druzyBase = new(0.46f, 0.16f, 0.78f, 1f), druzyTip = new(0.92f, 0.58f, 1.0f, 1f);
        for (int d = 0; d < 10; d++)
        {
            float ang = (TwoPiTrees * d) / 10f + 0.19f;
            float rad = 0.52f + (d % 3) * 0.14f;
            GVector3 root = new(MathF.Cos(ang) * rad, 0.06f, MathF.Sin(ang) * rad);
            GVector3 tip = root + new GVector3(MathF.Cos(ang) * 0.20f, 0.26f + (d % 3) * 0.11f, MathF.Sin(ang) * 0.20f);
            float w = 0.11f + (d % 2) * 0.03f;
            for (int k = 0; k < 4; k++)
            {
                float ka0 = (TwoPiTrees * k) / 4f, ka1 = (TwoPiTrees * (k + 1)) / 4f;
                GVector3 p0 = root + new GVector3(MathF.Cos(ka0) * w, 0f, MathF.Sin(ka0) * w);
                GVector3 p1 = root + new GVector3(MathF.Cos(ka1) * w, 0f, MathF.Sin(ka1) * w);
                GVector3 outN = new GVector3(MathF.Cos((ka0 + ka1) * 0.5f), 0.32f, MathF.Sin((ka0 + ka1) * 0.5f)).Normalized();
                EmitFacetedTriCwUv(st, p0, tip, p1, druzyBase, druzyTip, druzyBase, new GVector2(0f, 0.62f), new GVector2(0.5f, 0.98f), new GVector2(1f, 0.62f), outN);
            }
        }
        return st.Commit();
    }

    private static ArrayMesh BuildCwHeatWavePlumeMesh(float bottomRadius = 0.85f, float topRadius = 1.35f, float height = 2.6f, int sides = 10)
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);
        for (int i = 0; i < sides; i++)
        {
            float a0 = (TwoPiTrees * i) / sides, a1 = (TwoPiTrees * (i + 1)) / sides;
            GVector3 p00 = new(MathF.Cos(a0) * bottomRadius, 0f, MathF.Sin(a0) * bottomRadius);
            GVector3 p10 = new(MathF.Cos(a1) * bottomRadius, 0f, MathF.Sin(a1) * bottomRadius);
            GVector3 p01 = new(MathF.Cos(a0) * topRadius, height, MathF.Sin(a0) * topRadius);
            GVector3 p11 = new(MathF.Cos(a1) * topRadius, height, MathF.Sin(a1) * topRadius);
            GVector3 nOut = new GVector3(MathF.Cos((a0 + a1) * 0.5f), 0.12f, MathF.Sin((a0 + a1) * 0.5f)).Normalized();
            float u0 = (float)i / sides, u1 = (float)(i + 1) / sides;
            EmitFacetedTriCwUv(st, p00, p01, p11, Colors.White, Colors.White, Colors.White, new GVector2(u0, 0f), new GVector2(u0, 1f), new GVector2(u1, 1f), nOut);
            EmitFacetedTriCwUv(st, p00, p11, p10, Colors.White, Colors.White, Colors.White, new GVector2(u0, 0f), new GVector2(u1, 1f), new GVector2(u1, 0f), nOut);
        }
        return st.Commit();
    }

    private static ShaderMaterial CreateUpgradedRadialFernShaderMaterial(GVector3 sphereCenter)
        => CreateUpgradedRadialFernShaderMaterialV2(sphereCenter);

    private static ShaderMaterial CreateUpgradedRadialCactusShaderMaterial(GVector3 sphereCenter)
        => CreateUpgradedRadialCactusShaderMaterialV2(sphereCenter);

    private static ArrayMesh BuildCraggySurfaceBoulderMesh()
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);
        const int rings = 4;
        const int sectors = 8;

        static GVector3 EvalBoulderPt(int r, int s)
        {
            if (r == 0) return new GVector3(0.0f, -0.46f, 0.0f);
            if (r == rings) return new GVector3(0.04f, 0.49f, -0.03f);
            float lat = (r - 2) * (MathF.PI * 0.27f);
            float lon = (s % sectors) * (TwoPiTrees / sectors) + (r % 2) * 0.24f;
            float crag = 1.0f
                + 0.16f * MathF.Sin(lon * 3.0f + r * 1.45f)
                + 0.11f * MathF.Cos(lon * 5.0f - r * 2.15f)
                + 0.07f * MathF.Sin(lon * 2.0f + 0.85f);
            float cosLat = MathF.Cos(lat);
            float y = MathF.Sin(lat) * 0.50f * crag;
            if (y < 0.0f) y *= 0.84f;
            return new GVector3(cosLat * MathF.Cos(lon) * 0.53f * crag, y, cosLat * MathF.Sin(lon) * 0.53f * crag);
        }

        static GColor BoulderCol(GVector3 p)
        {
            float shade = Math.Clamp(0.72f + (p.Y + 0.46f) * 0.30f, 0.68f, 1.02f);
            return new GColor(shade, shade, shade, 1.0f);
        }

        for (int r = 0; r < rings; r++)
        {
            for (int s = 0; s < sectors; s++)
            {
                int sNext = (s + 1) % sectors;
                GVector3 a = EvalBoulderPt(r, s);
                GVector3 b = EvalBoulderPt(r, sNext);
                GVector3 c = EvalBoulderPt(r + 1, sNext);
                GVector3 d = EvalBoulderPt(r + 1, s);
                GVector2 u0 = new((float)s / sectors, (float)r / rings);
                GVector2 u1 = new((float)(s + 1) / sectors, (float)r / rings);
                GVector2 u2 = new((float)(s + 1) / sectors, (float)(r + 1) / rings);
                GVector2 u3 = new((float)s / sectors, (float)(r + 1) / rings);
                if (r > 0)
                    EmitFacetedTriCwUv(st, a, c, b, BoulderCol(a), BoulderCol(c), BoulderCol(b), u0, u2, u1, a + c + b);
                if (r < rings - 1)
                    EmitFacetedTriCwUv(st, a, d, c, BoulderCol(a), BoulderCol(d), BoulderCol(c), u0, u3, u2, a + d + c);
            }
        }

        return st.Commit();
    }

    private static ArrayMesh BuildSwampWillowTrunkMesh() => BuildSwampWillowTrunkMeshCore();
    private static ArrayMesh BuildSwampLushCanopyMesh() => BuildSwampLushCanopyMeshCore();
    private static ArrayMesh BuildCascadingVineCurtainMesh() => BuildCascadingVineCurtainMeshCore();
    private static ArrayMesh BuildErdtreeMegaTrunkMesh() => BuildErdtreeMegaTrunkMeshCore();
    private static ArrayMesh BuildErdtreeLuminousCanopyMesh() => BuildErdtreeLuminousCanopyMeshCore();

    private static void EmitMicroVoxelBarkPlateCw(SurfaceTool st, GVector3 center, GVector3 halfExtents, float yaw, float pitch, GColor botCol, GColor topCol, float topTaper = 0.88f)
        => EmitFacetedBoxCw(st, center, halfExtents, yaw, pitch, botCol, topCol, topTaper);

}
