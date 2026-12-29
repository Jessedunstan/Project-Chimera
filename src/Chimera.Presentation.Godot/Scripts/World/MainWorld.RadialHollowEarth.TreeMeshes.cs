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
        GColor barkBot = new(0.15f, 0.10f, 0.08f, 1.0f), barkTop = new(0.23f, 0.15f, 0.10f, 1.0f);
        for (int b = 0; b < 3; b++)
        {
            float yaw = 0.35f + b * (TwoPiTrees / 3.0f);
            GVector3 bCenter = new(MathF.Sin(yaw) * 0.30f, -0.14f, MathF.Cos(yaw) * 0.30f);
            EmitFacetedBoxCw(st, bCenter, new GVector3(0.095f, 0.38f, 0.095f), yaw, pitch: 0.72f, barkBot, barkTop, topTaper: 0.56f);
        }

        // 20 overlapping asymmetric faceted voxel-stepped leaf clusters (forest-emerald / jade / teal, 0.10..0.48)
        for (int i = 0; i < 20; i++)
        {
            float h0 = MathF.Sin(i * 12.9898f + 4.14f) * 43758.5453f, r0 = h0 - MathF.Floor(h0);
            float h1 = MathF.Sin(i * 78.233f + 1.97f) * 28411.317f, r1 = h1 - MathF.Floor(h1);
            float a, radial, yPos, tierScale;
            if (i < 9)
            {
                a = (i / 9.0f) * TwoPiTrees + (r0 - 0.5f) * 0.38f;
                radial = 0.72f + r1 * 0.34f; yPos = -0.02f + (r0 - 0.35f) * 0.18f; tierScale = 1.05f;
            }
            else if (i < 16)
            {
                a = ((i - 9) / 7.0f) * TwoPiTrees + 0.42f + (r0 - 0.5f) * 0.44f;
                radial = 0.38f + r1 * 0.28f; yPos = 0.18f + r0 * 0.14f; tierScale = 0.96f;
            }
            else
            {
                a = ((i - 16) / 4.0f) * TwoPiTrees + 0.25f + (r0 - 0.5f) * 0.50f;
                radial = 0.08f + r1 * 0.22f; yPos = 0.36f + r0 * 0.16f; tierScale = 0.88f;
            }
            EmitVoxelLeafCluster(st, i, a, radial, yPos, tierScale, r0, r1);
        }
        return st.Commit();
    }

    private static void EmitVoxelLeafCluster(
        SurfaceTool st, int idx, float angle, float radial, float yPos, float tierScale, float r0, float r1)
    {
        GVector3 center = new(MathF.Cos(angle) * radial, yPos, MathF.Sin(angle) * radial);
        float hx = (0.24f + r0 * 0.12f) * tierScale;
        float hy = (0.14f + r1 * 0.07f) * tierScale;
        float hz = (0.22f + ((r0 + r1) * 0.5f) * 0.11f) * tierScale;
        float yaw = angle + (r0 - 0.5f) * 0.65f;
        float pitch = (r1 - 0.5f) * 0.24f;

        int pal = idx % 3;
        // Neutral grayscale AO so MultiMesh InstanceColor (emerald-gold / teal-cobalt / amethyst-violet) renders faithfully.
        float aoBot = 0.48f + pal * 0.03f;
        float aoTop = 0.90f + pal * 0.04f;
        GColor botCol = new(aoBot, aoBot, aoBot, 1.0f);
        GColor topCol = new(aoTop, aoTop, aoTop, 1.0f);

        // Main faceted voxel cluster + offset stepped upper voxel tier
        EmitFacetedBoxCw(st, center, new GVector3(hx, hy, hz), yaw, pitch, botCol, topCol, topTaper: 0.92f);
        GVector3 stepCenter = center + new GVector3((r0 - 0.5f) * 0.12f, hy * 0.92f, (r1 - 0.5f) * 0.12f);
        EmitFacetedBoxCw(st, stepCenter, new GVector3(hx * 0.66f, hy * 0.62f, hz * 0.64f), yaw + 0.32f, pitch * 0.5f, botCol, topCol, topTaper: 0.88f);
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
        uv = new GVector2(phi / TwoPiTrees, Math.Clamp(0.15f + 0.70f * flare, 0.0f, 1.0f));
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
        float ao = isGillCrest ? 1.02f : 0.42f;
        col = new GColor(ao, ao, ao, 1.0f);
        uv = new GVector2(phi / TwoPiTrees, isGillCrest ? 0.98f : 0.52f);
    }

    private static ArrayMesh BuildFlaredButtressTrunkMesh(float baseRadius, float topRadius, float height, int radialSegs)
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);

        const int vSegs = 7;
        for (int v = 0; v < vSegs; v++)
        {
            float f0 = (float)v / vSegs;
            float f1 = (float)(v + 1) / vSegs;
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
        return st.Commit();
    }

    private static void EvalTrunkVertex(
        float f, float angle, float baseRadius, float topRadius, float height,
        out GVector3 pos, out GVector3 normal, out GColor aoCol, out GVector2 uv)
    {
        float linearR = baseRadius + (topRadius - baseRadius) * MathF.Pow(f, 0.85f);
        float rootWeight = MathF.Pow(Math.Max(0.0f, 1.0f - (f / 0.45f)), 1.8f);
        float rootFlute = MathF.Max(0.0f, MathF.Cos(5.0f * angle + f * 1.4f));
        float collarFlare = f > 0.80f ? MathF.Pow((f - 0.80f) / 0.20f, 2.0f) * 0.24f * topRadius : 0.0f;
        float r = linearR * (1.0f + 0.92f * rootWeight * rootFlute) + collarFlare;

        float leanX = 0.08f * MathF.Sin(f * MathF.PI);
        float leanZ = 0.05f * (1.0f - MathF.Cos(f * MathF.PI));
        float cosA = MathF.Cos(angle);
        float sinA = MathF.Sin(angle);

        pos = new GVector3(cosA * r + leanX, f * height, sinA * r + leanZ);
        normal = new GVector3(cosA, 0.14f - 0.10f * rootWeight, sinA).Normalized();
        float ao = Math.Clamp(0.56f + 0.36f * MathF.Sin(f * MathF.PI) + 0.14f * rootFlute, 0.44f, 0.98f);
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

        // 4 tiered conical evergreen bough whorls with snow-dusted upper facets
        const int tiers = 4;
        const int segs = 10;
        for (int tier = 0; tier < tiers; tier++)
        {
            float baseY = tier * 0.22f;
            float tipY = baseY + 0.34f - (tier * 0.02f);
            float r = 1.0f - (tier * 0.22f);
            float twist = tier * 0.31f;
            GColor botCol = new(0.44f, 0.48f, 0.46f, 1.0f);
            GColor topCol = tier == tiers - 1 ? new GColor(0.92f, 0.96f, 1.0f, 1.0f) : new GColor(0.76f, 0.84f, 0.82f, 1.0f);
            GVector3 apex = new(0f, tipY, 0f);
            GVector3 centerBot = new(0f, baseY + 0.04f, 0f);

            for (int s = 0; s < segs; s++)
            {
                float a0 = twist + (TwoPiTrees * s) / segs;
                float a1 = twist + (TwoPiTrees * (s + 1)) / segs;
                float jag0 = (s & 1) == 0 ? 1.0f : 0.84f;
                float jag1 = ((s + 1) & 1) == 0 ? 1.0f : 0.84f;
                GVector3 p0 = new(MathF.Cos(a0) * r * jag0, baseY, MathF.Sin(a0) * r * jag0);
                GVector3 p1 = new(MathF.Cos(a1) * r * jag1, baseY, MathF.Sin(a1) * r * jag1);
                GVector3 outN = ((p0 + p1) * 0.5f + new GVector3(0f, r * 0.55f, 0f)).Normalized();
                EmitTriCwUv(st, p0, apex, p1, outN, GVector3.Up, outN, botCol, topCol, botCol, new GVector2(0f, 0f), new GVector2(0.5f, 1f), new GVector2(1f, 0f));
                EmitTriCwUv(st, p0, p1, centerBot, GVector3.Down, GVector3.Down, GVector3.Down, botCol * 0.7f, botCol * 0.7f, botCol * 0.5f, new GVector2(0f, 0f), new GVector2(1f, 0f), new GVector2(0.5f, 0.5f));
            }
        }
        return st.Commit();
    }

    private static ArrayMesh BuildRedwoodBoughCrownMesh()
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);

        // 5 staggered horizontal ancient-redwood bough shelves
        for (int tier = 0; tier < 5; tier++)
        {
            float y = 0.08f + tier * 0.21f;
            float tierScale = 1.05f - tier * 0.16f;
            int lobes = tier == 4 ? 4 : 6;
            for (int l = 0; l < lobes; l++)
            {
                float a = (l / (float)lobes) * TwoPiTrees + tier * 0.52f;
                float r = (0.36f + ((l & 1) == 0 ? 0.22f : 0.10f)) * tierScale;
                GVector3 center = new(MathF.Cos(a) * r, y, MathF.Sin(a) * r);
                GColor botCol = new(0.45f, 0.45f, 0.45f, 1.0f);
                GColor topCol = new(0.92f, 0.92f, 0.92f, 1.0f);
                EmitFacetedBoxCw(st, center, new GVector3(0.32f * tierScale, 0.09f, 0.26f * tierScale), a, pitch: 0.12f, botCol, topCol, topTaper: 0.86f);
            }
        }
        return st.Commit();
    }

    private static ArrayMesh BuildSaguaroCactusMesh()
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);

        GColor botCol = new(0.55f, 0.58f, 0.50f, 1.0f);
        GColor topCol = new(0.92f, 0.96f, 0.86f, 1.0f);
        // Main ribbed saguaro column
        EmitFacetedBoxCw(st, new GVector3(0f, 0.50f, 0f), new GVector3(0.34f, 0.50f, 0.34f), 0.2f, 0.0f, botCol, topCol, topTaper: 0.88f);
        // Right elbow + upward arm
        EmitFacetedBoxCw(st, new GVector3(0.42f, 0.42f, 0.04f), new GVector3(0.28f, 0.15f, 0.15f), 0.0f, 0.0f, botCol, topCol, topTaper: 0.94f);
        EmitFacetedBoxCw(st, new GVector3(0.64f, 0.64f, 0.04f), new GVector3(0.16f, 0.26f, 0.16f), 0.1f, 0.0f, botCol, topCol, topTaper: 0.85f);
        // Left higher elbow + shorter upward arm
        EmitFacetedBoxCw(st, new GVector3(-0.38f, 0.58f, -0.05f), new GVector3(0.24f, 0.13f, 0.13f), 0.0f, 0.0f, botCol, topCol, topTaper: 0.94f);
        EmitFacetedBoxCw(st, new GVector3(-0.56f, 0.74f, -0.05f), new GVector3(0.14f, 0.18f, 0.14f), -0.1f, 0.0f, botCol, topCol, topTaper: 0.85f);
        return st.Commit();
    }

    private static ArrayMesh BuildVolcanicBasaltVentMesh()
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);

        const int segs = 8;
        GColor baseCol = new(0.92f, 0.90f, 0.94f, 1.0f);
        GColor hotCol = new(1.0f, 0.84f, 0.68f, 1.0f);
        // Central jagged basalt chimney (UV.y = 0..1 from base to caldera rim for magma seams & glow)
        for (int s = 0; s < segs; s++)
        {
            float a0 = (TwoPiTrees * s) / segs;
            float a1 = (TwoPiTrees * (s + 1)) / segs;
            float rBot = 0.85f + ((s & 1) == 0 ? 0.15f : -0.05f);
            float rTop = 0.36f + ((s & 1) == 0 ? 0.06f : -0.04f);
            GVector3 b0 = new(MathF.Cos(a0) * rBot, 0.0f, MathF.Sin(a0) * rBot);
            GVector3 b1 = new(MathF.Cos(a1) * rBot, 0.0f, MathF.Sin(a1) * rBot);
            GVector3 t0 = new(MathF.Cos(a0) * rTop, 1.0f, MathF.Sin(a0) * rTop);
            GVector3 t1 = new(MathF.Cos(a1) * rTop, 1.0f, MathF.Sin(a1) * rTop);
            GVector3 outN = ((b0 + b1) * 0.5f).Normalized();
            float u0 = (float)s / segs;
            float u1 = (float)(s + 1) / segs;
            EmitTriCwUv(st, b0, t0, t1, outN, outN, outN, baseCol, hotCol, hotCol, new GVector2(u0, 0f), new GVector2(u0, 1f), new GVector2(u1, 1f));
            EmitTriCwUv(st, b0, t1, b1, outN, outN, outN, baseCol, hotCol, baseCol, new GVector2(u0, 0f), new GVector2(u1, 1f), new GVector2(u1, 0f));
            // Glowing magma cap plate
            EmitTriCwUv(st, t0, new GVector3(0f, 0.92f, 0f), t1, GVector3.Up, GVector3.Up, GVector3.Up, hotCol, hotCol, hotCol, new GVector2(u0, 1f), new GVector2(0.5f, 1f), new GVector2(u1, 1f));
        }
        return st.Commit();
    }

    private static ArrayMesh BuildAmethystCrystalSpireMesh()
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);

        const int shards = 5;
        const int segs = 6;
        GColor botCol = new(0.58f, 0.52f, 0.72f, 1.0f);
        GColor tipCol = new(1.0f, 0.95f, 1.0f, 1.0f);

        for (int k = 0; k < shards; k++)
        {
            float yaw = (TwoPiTrees * k) / shards + 0.25f;
            float tilt = k == 0 ? 0.04f : 0.26f + (k % 2) * 0.14f;
            float shardH = k == 0 ? 1.05f : 0.58f + (k % 3) * 0.14f;
            float shardR = k == 0 ? 0.34f : 0.22f;
            Basis rot = new Basis(GVector3.Up, yaw) * new Basis(GVector3.Right, tilt);
            GVector3 offset = k == 0 ? GVector3.Zero : new GVector3(MathF.Cos(yaw) * 0.28f, 0.0f, MathF.Sin(yaw) * 0.28f);
            GVector3 apex = offset + rot * new GVector3(0f, shardH, 0f);

            for (int s = 0; s < segs; s++)
            {
                float a0 = (TwoPiTrees * s) / segs;
                float a1 = (TwoPiTrees * (s + 1)) / segs;
                GVector3 b0 = offset + rot * new GVector3(MathF.Cos(a0) * shardR, 0.0f, MathF.Sin(a0) * shardR);
                GVector3 b1 = offset + rot * new GVector3(MathF.Cos(a1) * shardR, 0.0f, MathF.Sin(a1) * shardR);
                GVector3 m0 = offset + rot * new GVector3(MathF.Cos(a0) * shardR * 0.88f, shardH * 0.74f, MathF.Sin(a0) * shardR * 0.88f);
                GVector3 m1 = offset + rot * new GVector3(MathF.Cos(a1) * shardR * 0.88f, shardH * 0.74f, MathF.Sin(a1) * shardR * 0.88f);
                GVector3 outN = (rot * new GVector3(MathF.Cos((a0 + a1) * 0.5f), 0.1f, MathF.Sin((a0 + a1) * 0.5f))).Normalized();
                float u0 = (float)s / segs;
                float u1 = (float)(s + 1) / segs;
                EmitTriCwUv(st, b0, m0, m1, outN, outN, outN, botCol, tipCol, tipCol, new GVector2(u0, 0f), new GVector2(u0, 0.75f), new GVector2(u1, 0.75f));
                EmitTriCwUv(st, b0, m1, b1, outN, outN, outN, botCol, tipCol, botCol, new GVector2(u0, 0f), new GVector2(u1, 0.75f), new GVector2(u1, 0f));
                EmitTriCwUv(st, m0, apex, m1, outN, rot * GVector3.Up, outN, tipCol, tipCol, tipCol, new GVector2(u0, 0.75f), new GVector2(0.5f, 1f), new GVector2(u1, 0.75f));
            }
        }
        return st.Commit();
    }

}
