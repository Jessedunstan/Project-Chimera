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
        GVector2 uvA, GVector2 uvB, GVector2 uvC)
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
        }

        st.SetColor(colA); st.SetNormal(nA.Normalized()); st.SetUV(uvA); st.AddVertex(a);
        st.SetColor(colB); st.SetNormal(nB.Normalized()); st.SetUV(uvB); st.AddVertex(b);
        st.SetColor(colC); st.SetNormal(nC.Normalized()); st.SetUV(uvC); st.AddVertex(c);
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

    private static ArrayMesh BuildOrganicCanopyClusterMesh()
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);

        // 3 visible angled dark-bark sub-branches radiating from the crown base
        GColor barkBot = new(0.14f, 0.09f, 0.07f, 1.0f), barkTop = new(0.24f, 0.16f, 0.11f, 1.0f);
        for (int b = 0; b < 3; b++)
        {
            float yaw = 0.35f + b * (TwoPiTrees / 3.0f);
            GVector3 bCenter = new(MathF.Sin(yaw) * 0.32f, -0.15f, MathF.Cos(yaw) * 0.32f);
            EmitFacetedBoxCw(st, bCenter, new GVector3(0.09f, 0.40f, 0.09f), yaw, pitch: 0.74f, barkBot, barkTop, topTaper: 0.54f);
        }

        // 26 overlapping asymmetric multi-tiered leaf clusters with strong cavity AO
        for (int i = 0; i < 26; i++)
        {
            float h0 = MathF.Sin(i * 12.9898f + 4.14f) * 43758.5453f, r0 = h0 - MathF.Floor(h0);
            float h1 = MathF.Sin(i * 78.233f + 1.97f) * 28411.317f, r1 = h1 - MathF.Floor(h1);
            float a, radial, yPos, tierScale;
            if (i < 11)
            {
                a = (i / 11.0f) * TwoPiTrees + (r0 - 0.5f) * 0.36f;
                radial = 0.72f + r1 * 0.36f; yPos = -0.04f + (r0 - 0.35f) * 0.18f; tierScale = 1.06f;
            }
            else if (i < 20)
            {
                a = ((i - 11) / 9.0f) * TwoPiTrees + 0.38f + (r0 - 0.5f) * 0.42f;
                radial = 0.38f + r1 * 0.28f; yPos = 0.17f + r0 * 0.15f; tierScale = 0.96f;
            }
            else
            {
                a = ((i - 20) / 6.0f) * TwoPiTrees + 0.22f + (r0 - 0.5f) * 0.48f;
                radial = 0.06f + r1 * 0.24f; yPos = 0.36f + r0 * 0.18f; tierScale = 0.86f;
            }
            EmitVoxelLeafCluster(st, i, a, radial, yPos, tierScale, r0, r1);
        }
        return st.Commit();
    }

    private static void EmitVoxelLeafCluster(
        SurfaceTool st, int idx, float angle, float radial, float yPos, float tierScale, float r0, float r1)
    {
        GVector3 center = new(MathF.Cos(angle) * radial, yPos, MathF.Sin(angle) * radial);
        float hx = (0.22f + r0 * 0.11f) * tierScale;
        float hy = (0.13f + r1 * 0.07f) * tierScale;
        float hz = (0.21f + ((r0 + r1) * 0.5f) * 0.10f) * tierScale;
        float yaw = angle + (r0 - 0.5f) * 0.65f;
        float pitch = (r1 - 0.5f) * 0.26f;

        int pal = idx % 3;
        // Rich cavity-to-crown neutral AO gradient so InstanceColor + Voronoi bump + underside glow read cleanly.
        float aoDeep = 0.36f + pal * 0.03f;
        float aoMid = 0.68f + pal * 0.03f;
        float aoTop = 0.94f + pal * 0.03f;
        GColor deepCol = new(aoDeep, aoDeep, aoDeep, 1.0f);
        GColor midCol = new(aoMid, aoMid, aoMid, 1.0f);
        GColor topCol = new(aoTop, aoTop, aoTop, 1.0f);

        // 3-tier organic stepped foliage cluster (lower skirt + core lobe + beveled crown tuft)
        EmitFacetedBoxCw(st, center - new GVector3(0f, hy * 0.38f, 0f), new GVector3(hx * 1.12f, hy * 0.48f, hz * 1.10f), yaw - 0.22f, pitch * 0.4f, deepCol, midCol, topTaper: 0.94f);
        EmitFacetedBoxCw(st, center, new GVector3(hx, hy, hz), yaw, pitch, midCol, topCol, topTaper: 0.88f);
        GVector3 stepCenter = center + new GVector3((r0 - 0.5f) * 0.12f, hy * 0.94f, (r1 - 0.5f) * 0.12f);
        EmitFacetedBoxCw(st, stepCenter, new GVector3(hx * 0.64f, hy * 0.58f, hz * 0.62f), yaw + 0.36f, pitch * 0.5f, midCol, topCol, topTaper: 0.80f);
    }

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

        const int radialSegs = 24;
        const int upperRings = 6;
        const int gillRings = 5;

        // Upper parabolic umbonate bell with 12-flute scalloped margin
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

        // Underside flared gills radiating from inner stalk collar to scalloped rim
        for (int r = 0; r < gillRings; r++)
        {
            float f0 = (float)r / gillRings;
            float f1 = (float)(r + 1) / gillRings;
            for (int s = 0; s < radialSegs; s++)
            {
                float p0 = TwoPiTrees * s / radialSegs;
                float p1 = TwoPiTrees * (s + 1) / radialSegs;

                EvalMushroomGill(f0, p0, s, out GVector3 a, out GVector3 na, out GColor ca, out GVector2 uva);
                EvalMushroomGill(f1, p0, s, out GVector3 b, out GVector3 nb, out GColor cb, out GVector2 uvb);
                EvalMushroomGill(f1, p1, s + 1, out GVector3 c, out GVector3 nc, out GColor cc, out GVector2 uvc);
                EvalMushroomGill(f0, p1, s + 1, out GVector3 d, out GVector3 nd, out GColor cd, out GVector2 uvd);

                EmitTriCwUv(st, a, b, c, na, nb, nc, ca, cb, cc, uva, uvb, uvc);
                EmitTriCwUv(st, a, c, d, na, nc, nd, ca, cc, cd, uva, uvc, uvd);
            }
        }

        return st.Commit();
    }

    private static void EvalMushroomUpper(float f, float phi, out GVector3 pos, out GVector3 normal, out GColor col, out GVector2 uv)
    {
        float flute = MathF.Cos(12.0f * phi);
        float flare = f * f;
        float r = MathF.Max(0.002f, f * (1.0f + 0.08f * flare * flute));
        float umbo = 0.24f * MathF.Exp(-f * f * 9.0f);
        float y = 0.62f * (1.0f - f * f) + umbo + 0.085f * flare * MathF.Sin(12.0f * phi);

        float cosP = MathF.Cos(phi);
        float sinP = MathF.Sin(phi);
        pos = new GVector3(cosP * r, y, sinP * r);
        normal = new GVector3(cosP * (0.45f + 0.55f * f), 0.85f - 0.35f * f, sinP * (0.45f + 0.55f * f)).Normalized();
        float ao = Math.Clamp(0.68f + 0.30f * (1.0f - f) + 0.08f * flute * flare, 0.50f, 1.02f);
        col = new GColor(ao, ao, ao, 1.0f);
        uv = new GVector2(phi / TwoPiTrees, Math.Clamp(0.05f + 0.63f * flare, 0.0f, 0.68f));
    }

    private static void EvalMushroomGill(float f, float phi, int segIndex, out GVector3 pos, out GVector3 normal, out GColor col, out GVector2 uv)
    {
        float flute = MathF.Cos(12.0f * phi);
        float flare = f * f;
        float r = 0.14f + (1.0f - 0.14f) * f * (1.0f + 0.08f * flare * flute);
        bool isGillCrest = (segIndex & 1) == 0;
        float gillDepth = (isGillCrest ? -0.14f : 0.03f) * MathF.Sin(f * MathF.PI);
        float rimY = 0.085f * flare * MathF.Sin(12.0f * phi);
        float archY = -0.16f + 0.16f * f + rimY + gillDepth;

        float cosP = MathF.Cos(phi);
        float sinP = MathF.Sin(phi);
        pos = new GVector3(cosP * r, archY, sinP * r);
        normal = new GVector3(cosP * 0.28f, -0.92f, sinP * 0.28f).Normalized();
        float ao = isGillCrest ? 1.02f : 0.48f;
        col = new GColor(ao, ao, ao, 1.0f);
        uv = new GVector2(phi / TwoPiTrees, isGillCrest ? 0.98f : 0.76f);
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

                EmitTriCwUv(st, b0, b1, t1, nb0, nb1, nt1, cb0, cb1, ct1, uvb0, uvb1, uvt1);
                EmitTriCwUv(st, b0, t1, t0, nb0, nt1, nt0, cb0, ct1, ct0, uvb0, uvt1, uvt0);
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
            EmitTaperedBranchTubeCw(st, spine, radii, segs: 6, vBase: 0.62f, vSpan: 0.34f);

            // Secondary fork splitting laterally from each primary bough
            float forkSign = (b & 1) == 0 ? 1.0f : -1.0f;
            forkSpine[0] = spine[1];
            forkSpine[1] = spine[1] + (dirOut * 0.42f + dirTan * (0.48f * forkSign)) * (boughReach * 0.68f) + GVector3.Up * (boughRise * 0.38f);
            forkSpine[2] = spine[1] + (dirOut * 0.68f + dirTan * (0.78f * forkSign)) * (boughReach * 0.74f) + GVector3.Up * (boughRise * 0.64f);
            forkRadii[0] = radii[1] * 0.76f;
            forkRadii[1] = radii[1] * 0.46f;
            forkRadii[2] = radii[1] * 0.18f;
            EmitTaperedBranchTubeCw(st, forkSpine, forkRadii, segs: 5, vBase: 0.74f, vSpan: 0.24f);
        }

        return st.Commit();
    }

    private static void EmitTaperedBranchTubeCw(
        SurfaceTool st,
        ReadOnlySpan<GVector3> spine,
        ReadOnlySpan<float> radii,
        int segs,
        float vBase,
        float vSpan)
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
                EmitTriCwUv(st, v00, v01, v11, n00, n01, n11, c0, c0, c1, new GVector2(uTex0, v0), new GVector2(uTex1, v0), new GVector2(uTex1, v1));
                EmitTriCwUv(st, v00, v11, v10, n00, n11, n10, c0, c1, c1, new GVector2(uTex0, v0), new GVector2(uTex1, v1), new GVector2(uTex0, v1));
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

    private static ArrayMesh BuildCurvedVineMesh()
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);

        // Dual orthogonal catenary/drooping liana ribbons hanging from Y=0 (canopy) down to Y=-1 (tip)
        const int segs = 16;
        for (int ribbon = 0; ribbon < 2; ribbon++)
        {
            GVector3 widthAxis = ribbon == 0 ? GVector3.Right : GVector3.Back;
            GVector3 faceNormal = ribbon == 0 ? GVector3.Forward : GVector3.Right;

            for (int i = 0; i < segs; i++)
            {
                float t0 = (float)i / segs;
                float t1 = (float)(i + 1) / segs;

                EvalVinePoint(t0, out GVector3 c0, out float w0);
                EvalVinePoint(t1, out GVector3 c1, out float w1);

                GVector3 a = c0 - widthAxis * w0;
                GVector3 b = c0 + widthAxis * w0;
                GVector3 c = c1 + widthAxis * w1;
                GVector3 d = c1 - widthAxis * w1;

                float lobeShade0 = 0.70f + 0.30f * MathF.Abs(MathF.Sin(t0 * MathF.PI * 5.0f));
                float lobeShade1 = 0.70f + 0.30f * MathF.Abs(MathF.Sin(t1 * MathF.PI * 5.0f));
                GColor col0 = new GColor(lobeShade0 * 0.90f, lobeShade0, lobeShade0 * 0.92f, 1.0f);
                GColor col1 = new GColor(lobeShade1 * 0.90f, lobeShade1, lobeShade1 * 0.92f, 1.0f);

                EmitTriCwUv(st, a, b, c, faceNormal, faceNormal, faceNormal, col0, col0, col1, new GVector2(0f, t0), new GVector2(1f, t0), new GVector2(1f, t1));
                EmitTriCwUv(st, a, c, d, faceNormal, faceNormal, faceNormal, col0, col1, col1, new GVector2(0f, t0), new GVector2(1f, t1), new GVector2(0f, t1));
            }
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

        // 6 overlapping multi-tier evergreen bough whorls with drooping needle-spray fans & snow-dusted apex
        const int tiers = 6;
        for (int tier = 0; tier < tiers; tier++)
        {
            float tierT = tier / (float)(tiers - 1);
            float baseY = tier * 0.145f;
            float boughLen = (1.0f - tierT * 0.72f) * 1.05f;
            int boughCount = tier >= 4 ? 7 : 9;
            float twist = tier * 0.41f;
            float droop = 0.14f * (1.0f - tierT * 0.65f);
            float width = (0.30f - tierT * 0.14f);

            GColor innerCol = new(0.38f + tierT * 0.14f, 0.42f + tierT * 0.14f, 0.42f + tierT * 0.16f, 1.0f);
            GColor tipCol = tier >= 4
                ? new GColor(0.90f, 0.95f, 1.0f, 1.0f)
                : new GColor(0.72f + tierT * 0.12f, 0.80f + tierT * 0.10f, 0.78f + tierT * 0.12f, 1.0f);

            for (int b = 0; b < boughCount; b++)
            {
                float az = twist + (TwoPiTrees * b) / boughCount + ((b & 1) * 0.08f);
                GVector3 dir = new(MathF.Cos(az), 0f, MathF.Sin(az));
                GVector3 side = new(-dir.Z, 0f, dir.X);
                float len = boughLen * ((b & 1) == 0 ? 1.0f : 0.86f);
                EmitDroopingNeedleBoughFanCw(st, baseY + 0.10f, dir, side, len, width, droop, archLift: 0.04f, innerCol, tipCol);
            }

            // Inner whorl cone core to seal gaps between radiating bough fans
            GVector3 apex = new(0f, baseY + 0.28f - tierT * 0.06f, 0f);
            GVector3 centerBot = new(0f, baseY + 0.03f, 0f);
            float coreR = boughLen * 0.48f;
            const int coreSegs = 8;
            for (int s = 0; s < coreSegs; s++)
            {
                float a0 = twist + (TwoPiTrees * s) / coreSegs;
                float a1 = twist + (TwoPiTrees * (s + 1)) / coreSegs;
                GVector3 p0 = new(MathF.Cos(a0) * coreR, baseY + 0.02f, MathF.Sin(a0) * coreR);
                GVector3 p1 = new(MathF.Cos(a1) * coreR, baseY + 0.02f, MathF.Sin(a1) * coreR);
                GVector3 outN = ((p0 + p1) * 0.5f + new GVector3(0f, coreR * 0.6f, 0f)).Normalized();
                EmitTriCwUv(st, p0, apex, p1, outN, GVector3.Up, outN, innerCol, tipCol, innerCol, new GVector2(0f, 0f), new GVector2(0.5f, 1f), new GVector2(1f, 0f));
                EmitTriCwUv(st, p0, p1, centerBot, GVector3.Down, GVector3.Down, GVector3.Down, innerCol * 0.7f, innerCol * 0.7f, innerCol * 0.5f, new GVector2(0f, 0f), new GVector2(1f, 0f), new GVector2(0.5f, 0.5f));
            }
        }
        return st.Commit();
    }

    private static ArrayMesh BuildRedwoodBoughCrownMesh()
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);

        // 6 staggered tiers of layered drooping ancient-redwood needle-bough fans
        const int tiers = 6;
        for (int tier = 0; tier < tiers; tier++)
        {
            float tierT = tier / (float)(tiers - 1);
            float y = 0.06f + tier * 0.17f;
            float tierScale = 1.12f - tierT * 0.62f;
            int boughs = tier >= 4 ? 5 : 7;
            GColor innerCol = new(0.40f + tierT * 0.08f, 0.42f + tierT * 0.08f, 0.40f + tierT * 0.08f, 1.0f);
            GColor tipCol = new(0.88f + tierT * 0.06f, 0.92f + tierT * 0.04f, 0.86f + tierT * 0.06f, 1.0f);

            for (int l = 0; l < boughs; l++)
            {
                float a = (l / (float)boughs) * TwoPiTrees + tier * 0.56f;
                GVector3 dir = new(MathF.Cos(a), 0f, MathF.Sin(a));
                GVector3 side = new(-dir.Z, 0f, dir.X);
                float len = (0.94f + ((l & 1) == 0 ? 0.16f : -0.06f)) * tierScale;
                float w = 0.36f * tierScale;
                float droop = 0.16f * tierScale;
                EmitDroopingNeedleBoughFanCw(st, y, dir, side, len, w, droop, archLift: 0.07f * tierScale, innerCol, tipCol);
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
        GColor innerCol,
        GColor tipCol)
    {
        const int segs = 3;
        GVector3 root = new(0f, rootY, 0f);
        for (int s = 0; s < segs; s++)
        {
            float t0 = (float)s / segs;
            float t1 = (float)(s + 1) / segs;
            float r0 = 0.06f + t0 * length;
            float r1 = 0.06f + t1 * length;
            float y0 = rootY + archLift * MathF.Sin(t0 * MathF.PI) - droop * t0 * t0;
            float y1 = rootY + archLift * MathF.Sin(t1 * MathF.PI) - droop * t1 * t1;
            float w0 = halfWidth * MathF.Sin(Math.Clamp(t0 * 0.85f + 0.15f, 0f, 1f) * MathF.PI);
            float w1 = halfWidth * MathF.Sin(Math.Clamp(t1 * 0.85f + 0.15f, 0f, 1f) * MathF.PI);

            GVector3 m0 = root * 0f + dir * r0 + GVector3.Up * (y0 + 0.03f * (1f - t0));
            GVector3 m1 = dir * r1 + GVector3.Up * (y1 + 0.03f * (1f - t1));
            GVector3 l0 = dir * r0 - side * w0 + GVector3.Up * (y0 - w0 * 0.24f);
            GVector3 l1 = dir * r1 - side * w1 + GVector3.Up * (y1 - w1 * 0.24f);
            GVector3 rPt0 = dir * r0 + side * w0 + GVector3.Up * (y0 - w0 * 0.24f);
            GVector3 rPt1 = dir * r1 + side * w1 + GVector3.Up * (y1 - w1 * 0.24f);

            GVector3 nL = (GVector3.Up - side * 0.38f + dir * 0.15f).Normalized();
            GVector3 nR = (GVector3.Up + side * 0.38f + dir * 0.15f).Normalized();
            GVector3 nBot = (GVector3.Down - dir * 0.12f).Normalized();
            GColor c0 = innerCol.Lerp(tipCol, t0);
            GColor c1 = innerCol.Lerp(tipCol, t1);

            EmitTriCwUv(st, m0, l0, l1, GVector3.Up, nL, nL, c0, c0, c1, new GVector2(0.5f, t0), new GVector2(0f, t0), new GVector2(0f, t1));
            EmitTriCwUv(st, m0, l1, m1, GVector3.Up, nL, GVector3.Up, c0, c1, c1, new GVector2(0.5f, t0), new GVector2(0f, t1), new GVector2(0.5f, t1));
            EmitTriCwUv(st, m0, rPt1, rPt0, GVector3.Up, nR, nR, c0, c1, c0, new GVector2(0.5f, t0), new GVector2(1f, t1), new GVector2(1f, t0));
            EmitTriCwUv(st, m0, m1, rPt1, GVector3.Up, GVector3.Up, nR, c0, c1, c1, new GVector2(0.5f, t0), new GVector2(0.5f, t1), new GVector2(1f, t1));

            // Underside closing plate for solid cull_back rendering
            EmitTriCwUv(st, l0, rPt0, rPt1, nBot, nBot, nBot, c0 * 0.62f, c0 * 0.62f, c1 * 0.62f, new GVector2(0f, t0), new GVector2(1f, t0), new GVector2(1f, t1));
            EmitTriCwUv(st, l0, rPt1, l1, nBot, nBot, nBot, c0 * 0.62f, c1 * 0.62f, c1 * 0.62f, new GVector2(0f, t0), new GVector2(1f, t1), new GVector2(0f, t1));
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

        // Dark basalt/geode collar chunks ringing the base (UV.y <= 0.16 signals basalt matrix in crystalMat)
        const int collarChunks = 8;
        GColor geodeDark = new(0.13f, 0.12f, 0.15f, 1.0f);
        GColor geodeRim = new(0.22f, 0.20f, 0.26f, 1.0f);
        for (int g = 0; g < collarChunks; g++)
        {
            float ga = (TwoPiTrees * g) / collarChunks + 0.18f;
            float dist = 0.34f + (g % 2) * 0.08f;
            GVector3 cPos = new(MathF.Cos(ga) * dist, 0.07f + (g % 3) * 0.02f, MathF.Sin(ga) * dist);
            float hx = 0.22f + (g % 2) * 0.05f;
            float hy = 0.13f + (g % 3) * 0.03f;
            float hz = 0.20f + ((g + 1) % 2) * 0.05f;
            // Emit collar box with UV.y mapped into 0.0..0.15
            Basis rot = new Basis(GVector3.Up, ga + 0.4f) * new Basis(GVector3.Right, 0.18f);
            GVector3 b0 = cPos + rot * new GVector3(-hx, -hy, -hz), b1 = cPos + rot * new GVector3(hx, -hy, -hz);
            GVector3 b2 = cPos + rot * new GVector3(hx, -hy, hz), b3 = cPos + rot * new GVector3(-hx, -hy, hz);
            GVector3 t0 = cPos + rot * new GVector3(-hx * 0.78f, hy, -hz * 0.78f), t1 = cPos + rot * new GVector3(hx * 0.78f, hy, -hz * 0.78f);
            GVector3 t2 = cPos + rot * new GVector3(hx * 0.78f, hy, hz * 0.78f), t3 = cPos + rot * new GVector3(-hx * 0.78f, hy, hz * 0.78f);
            GVector2 gu0 = new(0f, 0.02f), gu1 = new(1f, 0.14f);
            void EmitCollarQuad(GVector3 p0, GVector3 p1, GVector3 p2, GVector3 p3, GVector3 outLocal)
            {
                GVector3 n = rot * outLocal;
                EmitFacetedTriCwUv(st, p0, p1, p2, geodeDark, geodeRim, geodeRim, gu0, gu1, gu1, n);
                EmitFacetedTriCwUv(st, p0, p2, p3, geodeDark, geodeRim, geodeDark, gu0, gu1, gu0, n);
            }
            EmitCollarQuad(t0, t3, t2, t1, GVector3.Up);
            EmitCollarQuad(b0, t0, t1, b1, GVector3.Forward);
            EmitCollarQuad(b2, t2, t3, b3, GVector3.Back);
            EmitCollarQuad(b3, t3, t0, b0, GVector3.Left);
            EmitCollarQuad(b1, t1, t2, b2, GVector3.Right);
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

}
