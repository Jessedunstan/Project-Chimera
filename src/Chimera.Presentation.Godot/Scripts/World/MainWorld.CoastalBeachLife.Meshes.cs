using System;
using Godot;
using GColor = Godot.Color;
using GVector2 = Godot.Vector2;
using GVector3 = Godot.Vector3;

namespace Chimera.Presentation.Godot.World;

/// <summary>
/// Procedural CW-wound coastal geometry builders and bump-mapped shader materials
/// for <see cref="MainWorld"/> coastal beach life (Hermit Crabs, Starfish, Palms, Pampas, Shells, Coconuts).
/// </summary>
public partial class MainWorld
{
    // =========================================================================
    // Procedural CW-Wound Geometry Builders (Law IV: zero BoxMesh/SphereMesh)
    // =========================================================================

    private static void EmitCoastalTriCw(
        SurfaceTool st,
        GVector3 a, GVector3 b, GVector3 c,
        GVector3 nA, GVector3 nB, GVector3 nC,
        GColor colA, GColor colB, GColor colC,
        GVector2 uvA, GVector2 uvB, GVector2 uvC)
    {
        GVector3 faceN = nA + nB + nC;
        if (faceN.LengthSquared() < 1e-8f) faceN = (b - a).Cross(c - a);
        GVector3 cross = (b - a).Cross(c - a);
        if (cross.LengthSquared() < 1e-12f) return;
        if (cross.Dot(faceN) > 0.0f)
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

    private static void EmitCoastalTriCwUv2(
        SurfaceTool st,
        GVector3 a, GVector3 b, GVector3 c,
        GVector3 nA, GVector3 nB, GVector3 nC,
        GColor colA, GColor colB, GColor colC,
        GVector2 uvA, GVector2 uvB, GVector2 uvC,
        GVector2 uv2A, GVector2 uv2B, GVector2 uv2C)
    {
        GVector3 faceN = nA + nB + nC;
        if (faceN.LengthSquared() < 1e-8f) faceN = (b - a).Cross(c - a);
        GVector3 cross = (b - a).Cross(c - a);
        if (cross.LengthSquared() < 1e-12f) return;
        if (cross.Dot(faceN) > 0.0f)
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

    private static void EmitDualSidedQuadCw(
        SurfaceTool st,
        GVector3 p00, GVector3 p10, GVector3 p11, GVector3 p01,
        GVector3 frontN,
        GColor c00, GColor c10, GColor c11, GColor c01,
        GVector2 uv00, GVector2 uv10, GVector2 uv11, GVector2 uv01)
    {
        GVector3 fn = frontN.LengthSquared() > 1e-8f ? frontN.Normalized() : GVector3.Up;
        GVector3 bn = -fn;
        EmitCoastalTriCwUv2(st, p00, p01, p11, fn, fn, fn, c00, c01, c11, uv00, uv01, uv11, GVector2.Zero, GVector2.Zero, GVector2.Zero);
        EmitCoastalTriCwUv2(st, p00, p11, p10, fn, fn, fn, c00, c11, c10, uv00, uv11, uv10, GVector2.Zero, GVector2.Zero, GVector2.Zero);
        EmitCoastalTriCwUv2(st, p00, p11, p01, bn, bn, bn, c00, c11, c01, uv00, uv11, uv01, GVector2.Zero, GVector2.Zero, GVector2.Zero);
        EmitCoastalTriCwUv2(st, p00, p10, p11, bn, bn, bn, c00, c10, c11, uv00, uv10, uv11, GVector2.Zero, GVector2.Zero, GVector2.Zero);
    }

    private static void EmitLoftedTubeCw(
        SurfaceTool st,
        ReadOnlySpan<GVector3> centers,
        ReadOnlySpan<float> radii,
        ReadOnlySpan<GColor> colors,
        int radialSegs,
        GVector2 uv2Val,
        bool capBottom,
        bool capTop,
        float axialRibAmp = 0.0f,
        int axialRibCount = 0)
    {
        int ringCount = centers.Length;
        var ringPts = new GVector3[ringCount * radialSegs];
        var ringNorms = new GVector3[ringCount * radialSegs];

        for (int r = 0; r < ringCount; r++)
        {
            GVector3 c = centers[r];
            GVector3 tang = r == 0
                ? (centers[1] - centers[0])
                : (r == ringCount - 1 ? (centers[r] - centers[r - 1]) : (centers[r + 1] - centers[r - 1]));
            if (tang.LengthSquared() < 1e-8f) tang = GVector3.Up;
            tang = tang.Normalized();

            GVector3 refAx = MathF.Abs(tang.Y) < 0.92f ? GVector3.Up : GVector3.Right;
            GVector3 uAx = tang.Cross(refAx).Normalized();
            GVector3 vAx = uAx.Cross(tang).Normalized();

            float baseRad = radii[r];
            for (int s = 0; s < radialSegs; s++)
            {
                float a = CoastalTwoPi * s / radialSegs;
                float rib = axialRibCount > 0 ? 1.0f + axialRibAmp * MathF.Cos(a * axialRibCount) : 1.0f;
                GVector3 outN = (uAx * MathF.Cos(a) + vAx * MathF.Sin(a)).Normalized();
                int idx = (r * radialSegs) + s;
                ringPts[idx] = c + outN * (baseRad * rib);
                ringNorms[idx] = outN;
            }
        }

        for (int r = 0; r < ringCount - 1; r++)
        {
            float v0 = (float)r / (ringCount - 1);
            float v1 = (float)(r + 1) / (ringCount - 1);
            GColor col0 = colors[r];
            GColor col1 = colors[r + 1];
            for (int s = 0; s < radialSegs; s++)
            {
                int sNext = (s + 1) % radialSegs;
                float u0 = (float)s / radialSegs;
                float u1 = (float)(s + 1) / radialSegs;

                int i00 = (r * radialSegs) + s;
                int i10 = (r * radialSegs) + sNext;
                int i01 = ((r + 1) * radialSegs) + s;
                int i11 = ((r + 1) * radialSegs) + sNext;

                EmitCoastalTriCwUv2(
                    st,
                    ringPts[i00], ringPts[i01], ringPts[i11],
                    ringNorms[i00], ringNorms[i01], ringNorms[i11],
                    col0, col1, col1,
                    new GVector2(u0, v0), new GVector2(u0, v1), new GVector2(u1, v1),
                    uv2Val, uv2Val, uv2Val);
                EmitCoastalTriCwUv2(
                    st,
                    ringPts[i00], ringPts[i11], ringPts[i10],
                    ringNorms[i00], ringNorms[i11], ringNorms[i10],
                    col0, col1, col0,
                    new GVector2(u0, v0), new GVector2(u1, v1), new GVector2(u1, v0),
                    uv2Val, uv2Val, uv2Val);
            }
        }

        if (capBottom && radii[0] > 1e-4f)
        {
            GVector3 botN = (centers[0] - centers[1]).Normalized();
            GVector2 uvC = new(0.5f, 0.0f);
            for (int s = 0; s < radialSegs; s++)
            {
                int sNext = (s + 1) % radialSegs;
                EmitCoastalTriCwUv2(
                    st,
                    centers[0], ringPts[s], ringPts[sNext],
                    botN, botN, botN,
                    colors[0], colors[0], colors[0],
                    uvC, new GVector2((float)s / radialSegs, 0f), new GVector2((float)(s + 1) / radialSegs, 0f),
                    uv2Val, uv2Val, uv2Val);
            }
        }

        if (capTop && radii[ringCount - 1] > 1e-4f)
        {
            int last = ringCount - 1;
            GVector3 topN = (centers[last] - centers[last - 1]).Normalized();
            GVector2 uvC = new(0.5f, 1.0f);
            for (int s = 0; s < radialSegs; s++)
            {
                int sNext = (s + 1) % radialSegs;
                EmitCoastalTriCwUv2(
                    st,
                    centers[last], ringPts[last * radialSegs + sNext], ringPts[last * radialSegs + s],
                    topN, topN, topN,
                    colors[last], colors[last], colors[last],
                    uvC, new GVector2((float)(s + 1) / radialSegs, 1f), new GVector2((float)s / radialSegs, 1f),
                    uv2Val, uv2Val, uv2Val);
            }
        }
    }

    private static void EmitEllipsoidCw(
        SurfaceTool st,
        GVector3 center,
        GVector3 radii,
        GColor botCol,
        GColor topCol,
        int latSegs,
        int lonSegs,
        GVector2 uv2Val,
        float yawRad = 0.0f,
        float pitchRad = 0.0f)
    {
        Basis rot = new Basis(GVector3.Up, yawRad) * new Basis(GVector3.Right, pitchRad);
        GVector3 invR = new(1.0f / (radii.X * radii.X), 1.0f / (radii.Y * radii.Y), 1.0f / (radii.Z * radii.Z));

        for (int lat = 0; lat < latSegs; lat++)
        {
            float v0 = (float)lat / latSegs;
            float v1 = (float)(lat + 1) / latSegs;
            float t0 = MathF.PI * v0;
            float t1 = MathF.PI * v1;
            GColor c0 = topCol.Lerp(botCol, v0);
            GColor c1 = topCol.Lerp(botCol, v1);

            for (int lon = 0; lon < lonSegs; lon++)
            {
                float u0 = (float)lon / lonSegs;
                float u1 = (float)(lon + 1) / lonSegs;
                float p0 = CoastalTwoPi * u0;
                float p1 = CoastalTwoPi * u1;

                GVector3 EvalLocal(float t, float p) =>
                    new(MathF.Sin(t) * MathF.Cos(p) * radii.X, MathF.Cos(t) * radii.Y, MathF.Sin(t) * MathF.Sin(p) * radii.Z);

                GVector3 la = EvalLocal(t0, p0);
                GVector3 lb = EvalLocal(t1, p0);
                GVector3 lc = EvalLocal(t1, p1);
                GVector3 ld = EvalLocal(t0, p1);

                GVector3 a = center + rot * la;
                GVector3 b = center + rot * lb;
                GVector3 c = center + rot * lc;
                GVector3 d = center + rot * ld;

                GVector3 na = (rot * (la * invR)).Normalized();
                GVector3 nb = (rot * (lb * invR)).Normalized();
                GVector3 nc = (rot * (lc * invR)).Normalized();
                GVector3 nd = (rot * (ld * invR)).Normalized();

                if (lat > 0)
                {
                    EmitCoastalTriCwUv2(st, a, d, c, na, nd, nc, c0, c0, c1, new GVector2(u0, v0), new GVector2(u1, v0), new GVector2(u1, v1), uv2Val, uv2Val, uv2Val);
                }
                if (lat < latSegs - 1)
                {
                    EmitCoastalTriCwUv2(st, a, c, b, na, nc, nb, c0, c1, c1, new GVector2(u0, v0), new GVector2(u1, v1), new GVector2(u0, v1), uv2Val, uv2Val, uv2Val);
                }
            }
        }
    }

    private static ArrayMesh BuildHermitSpiralShellMesh()
    {
        // Sculpted conical spiral gastropod shell tilted back on crab's abdomen (aperture faces +Z forward)
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);

        const int steps = 28;
        const int radialSegs = 12;
        var centers = new GVector3[steps];
        var radii = new float[steps];
        var cols = new GColor[steps];

        GColor lipCol = new(0.96f, 0.88f, 0.78f);
        GColor midCol = new(0.84f, 0.56f, 0.42f);
        GColor spireCol = new(0.54f, 0.34f, 0.28f);

        for (int i = 0; i < steps; i++)
        {
            float t = (float)i / (steps - 1); // 0 = aperture opening (+Z), 1 = spiral apex (-Z, +Y)
            float angle = t * MathF.PI * 5.2f; // 2.6 coiled whorls
            float spiralR = (1.0f - t) * 0.068f;
            float tubeR = MathF.Max(0.012f, 0.145f * MathF.Pow(1.0f - t * 0.90f, 1.15f));
            // Ribbed whorl texture
            tubeR *= 1.0f + 0.08f * MathF.Sin(t * MathF.PI * 18.0f);

            float x = MathF.Cos(angle) * spiralR;
            float y = 0.12f + (t * 0.17f) + MathF.Sin(angle) * spiralR * 0.78f;
            float z = 0.06f - (t * 0.36f);
            centers[i] = new GVector3(x, y, z);
            radii[i] = tubeR;
            cols[i] = t < 0.5f ? lipCol.Lerp(midCol, t * 2.0f) : midCol.Lerp(spireCol, (t - 0.5f) * 2.0f);
        }

        EmitLoftedTubeCw(st, centers, radii, cols, radialSegs, GVector2.Zero, capBottom: true, capTop: true, axialRibAmp: 0.06f, axialRibCount: 6);
        return st.Commit();
    }

    private static ArrayMesh BuildHermitCrabBodyAndClawsMesh()
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);

        GColor carapaceBot = new(0.58f, 0.18f, 0.14f);
        GColor carapaceTop = new(0.95f, 0.44f, 0.24f);
        GColor clawTip = new(0.98f, 0.68f, 0.42f);
        GColor eyeCol = new(0.10f, 0.08f, 0.12f);

        // Cephalothorax body
        EmitEllipsoidCw(st, new GVector3(0.0f, 0.04f, 0.02f), new GVector3(0.105f, 0.078f, 0.115f), carapaceBot, carapaceTop, 6, 10, GVector2.Zero);

        // Two eyestalks + dark eyes
        for (int side = -1; side <= 1; side += 2)
        {
            GVector3[] stalkC =
            {
                new GVector3(side * 0.032f, 0.085f, 0.105f),
                new GVector3(side * 0.044f, 0.140f, 0.145f)
            };
            float[] stalkR = { 0.013f, 0.010f };
            GColor[] stalkCol = { carapaceTop, clawTip };
            EmitLoftedTubeCw(st, stalkC, stalkR, stalkCol, 6, GVector2.Zero, capBottom: true, capTop: true);
            EmitEllipsoidCw(st, new GVector3(side * 0.046f, 0.150f, 0.150f), new GVector3(0.016f, 0.016f, 0.016f), eyeCol, eyeCol, 4, 6, GVector2.Zero);
        }

        // Asymmetric Chelipeds (Left big crusher claw, Right smaller cutter claw)
        for (int side = -1; side <= 1; side += 2)
        {
            bool isBig = side < 0;
            float s = isBig ? 1.0f : 0.76f;
            GVector3[] armC =
            {
                new GVector3(side * 0.08f, 0.03f, 0.08f),
                new GVector3(side * 0.15f * s, 0.025f, 0.16f * s),
                new GVector3(side * 0.11f * s, 0.03f, 0.25f * s)
            };
            float[] armR = { 0.024f * s, 0.032f * s, 0.048f * s };
            GColor[] armCol = { carapaceBot, carapaceTop, clawTip };
            EmitLoftedTubeCw(st, armC, armR, armCol, 6, GVector2.Zero, capBottom: true, capTop: true);

            // Pincer palm & dactyl
            EmitEllipsoidCw(
                st,
                new GVector3(side * 0.095f * s, 0.035f, 0.295f * s),
                new GVector3(0.042f * s, 0.034f * s, 0.068f * s),
                carapaceTop,
                clawTip,
                5,
                8,
                GVector2.Zero,
                yawRad: -side * 0.35f);
        }

        return st.Commit();
    }

    private static ArrayMesh BuildHermitCrabLegMesh()
    {
        // Jointed 2-segment walking leg extending along +Z and arching down to sand contact
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);

        GVector3[] centers =
        {
            new GVector3(0.0f, 0.0f, 0.0f),
            new GVector3(0.0f, 0.075f, 0.095f),
            new GVector3(0.0f, 0.035f, 0.175f),
            new GVector3(0.0f, -0.055f, 0.215f)
        };
        float[] radii = { 0.022f, 0.019f, 0.014f, 0.004f };
        GColor[] cols =
        {
            new GColor(0.64f, 0.20f, 0.14f),
            new GColor(0.92f, 0.42f, 0.22f),
            new GColor(0.96f, 0.56f, 0.30f),
            new GColor(0.98f, 0.72f, 0.48f)
        };
        EmitLoftedTubeCw(st, centers, radii, cols, 6, GVector2.Zero, capBottom: true, capTop: true);
        return st.Commit();
    }

    private static ArrayMesh BuildStarfishMesh()
    {
        // Sculpted 5-armed radial starfish with central disc + beveled ridged arms (UV.x = radial dist 0..1)
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);

        const int armCount = 5;
        const int angularSteps = 40; // 8 sectors per arm for smooth pinched web valleys
        const int radialRings = 5;
        const float maxArmRadius = 0.42f;

        GColor centerCol = new(0.98f, 0.56f, 0.34f);
        GColor armMidCol = new(0.92f, 0.36f, 0.24f);
        GColor armTipCol = new(0.76f, 0.24f, 0.20f);
        GColor bellyCol = new(0.94f, 0.80f, 0.62f);

        static float EvalStarRadius(float angle, int arms, float maxR)
        {
            float lobe = 0.5f + 0.5f * MathF.Cos(angle * arms);
            float sharpArm = MathF.Pow(lobe, 2.2f);
            return maxR * (0.28f + 0.72f * sharpArm);
        }

        static float EvalStarHeight(float angle, float r01, int arms)
        {
            float lobe = 0.5f + 0.5f * MathF.Cos(angle * arms);
            float ridge = 0.048f * (1.0f - r01 * 0.78f) * (0.55f + 0.45f * MathF.Pow(lobe, 1.4f));
            return ridge + (1.0f - r01) * 0.022f;
        }

        var topPts = new GVector3[(radialRings + 1) * angularSteps];
        var botPts = new GVector3[(radialRings + 1) * angularSteps];
        var topCols = new GColor[(radialRings + 1) * angularSteps];

        for (int r = 0; r <= radialRings; r++)
        {
            float rf = (float)r / radialRings;
            for (int a = 0; a < angularSteps; a++)
            {
                float ang = CoastalTwoPi * a / angularSteps;
                float edgeR = EvalStarRadius(ang, armCount, maxArmRadius);
                float rad = rf * edgeR;
                float topY = EvalStarHeight(ang, rf, armCount);
                float botY = (r == radialRings) ? topY * 0.25f : -0.008f;

                int idx = (r * angularSteps) + a;
                topPts[idx] = new GVector3(MathF.Cos(ang) * rad, topY, MathF.Sin(ang) * rad);
                botPts[idx] = new GVector3(MathF.Cos(ang) * rad, botY, MathF.Sin(ang) * rad);
                topCols[idx] = rf < 0.45f ? centerCol.Lerp(armMidCol, rf / 0.45f) : armMidCol.Lerp(armTipCol, (rf - 0.45f) / 0.55f);
            }
        }

        for (int r = 0; r < radialRings; r++)
        {
            float rf0 = (float)r / radialRings;
            float rf1 = (float)(r + 1) / radialRings;
            for (int a = 0; a < angularSteps; a++)
            {
                int aNext = (a + 1) % angularSteps;
                int i00 = (r * angularSteps) + a;
                int i10 = (r * angularSteps) + aNext;
                int i01 = ((r + 1) * angularSteps) + a;
                int i11 = ((r + 1) * angularSteps) + aNext;

                float u0 = (float)a / angularSteps;
                float u1 = (float)(a + 1) / angularSteps;

                GVector3 nTop = GVector3.Up;
                EmitCoastalTriCw(st, topPts[i00], topPts[i11], topPts[i01], nTop, nTop, nTop, topCols[i00], topCols[i11], topCols[i01], new GVector2(u0, rf0), new GVector2(u1, rf1), new GVector2(u0, rf1));
                EmitCoastalTriCw(st, topPts[i00], topPts[i10], topPts[i11], nTop, nTop, nTop, topCols[i00], topCols[i10], topCols[i11], new GVector2(u0, rf0), new GVector2(u1, rf0), new GVector2(u1, rf1));

                GVector3 nBot = GVector3.Down;
                EmitCoastalTriCw(st, botPts[i00], botPts[i01], botPts[i11], nBot, nBot, nBot, bellyCol, bellyCol, bellyCol, new GVector2(u0, rf0), new GVector2(u0, rf1), new GVector2(u1, rf1));
                EmitCoastalTriCw(st, botPts[i00], botPts[i11], botPts[i10], nBot, nBot, nBot, bellyCol, bellyCol, bellyCol, new GVector2(u0, rf0), new GVector2(u1, rf1), new GVector2(u1, rf0));
            }
        }

        // Rounded outer rim skirt
        int rim = radialRings * angularSteps;
        for (int a = 0; a < angularSteps; a++)
        {
            int aNext = (a + 1) % angularSteps;
            GVector3 t0 = topPts[rim + a], t1 = topPts[rim + aNext];
            GVector3 b0 = botPts[rim + a], b1 = botPts[rim + aNext];
            GVector3 rimN = ((t0 + t1) * 0.5f);
            rimN.Y = 0.25f;
            rimN = rimN.Normalized();
            EmitCoastalTriCw(st, b0, t0, t1, rimN, rimN, rimN, bellyCol, topCols[rim + a], topCols[rim + aNext], new GVector2(0f, 1f), new GVector2(0f, 1f), new GVector2(1f, 1f));
            EmitCoastalTriCw(st, b0, t1, b1, rimN, rimN, rimN, bellyCol, topCols[rim + aNext], bellyCol, new GVector2(0f, 1f), new GVector2(1f, 1f), new GVector2(1f, 1f));
        }

        return st.Commit();
    }

    private static ArrayMesh BuildLeaningPalmTrunkMesh(bool includeCoconuts)
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);

        const int segs = 10;
        var centers = new GVector3[segs];
        var radii = new float[segs];
        var cols = new GColor[segs];

        GColor baseCol = new(0.46f, 0.36f, 0.28f);
        GColor topCol = new(0.66f, 0.54f, 0.40f);

        for (int i = 0; i < segs; i++)
        {
            float t = (float)i / (segs - 1);
            float y = t * 5.75f;
            float z = (t * t) * 0.95f;
            float rad = 0.32f * (1.0f - t * 0.55f) + (i == 0 ? 0.10f : 0.0f);
            // Ringed leaf-scar step flare
            if (i > 0 && i < segs - 1) rad *= (i % 2 == 0) ? 1.05f : 0.97f;
            centers[i] = new GVector3(0.0f, y, z);
            radii[i] = rad;
            cols[i] = baseCol.Lerp(topCol, t);
        }

        EmitLoftedTubeCw(st, centers, radii, cols, 8, GVector2.Zero, capBottom: true, capTop: true);

        if (includeCoconuts)
        {
            EmitPalmCoconutCluster(st, new GVector3(0.0f, 5.45f, 0.88f), count: 4);
        }

        return st.Commit();
    }

    private static ArrayMesh BuildTallFanPalmTrunkMesh()
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);

        const int segs = 12;
        var centers = new GVector3[segs];
        var radii = new float[segs];
        var cols = new GColor[segs];

        GColor baseCol = new(0.44f, 0.36f, 0.30f);
        GColor topCol = new(0.68f, 0.58f, 0.46f);

        for (int i = 0; i < segs; i++)
        {
            float t = (float)i / (segs - 1);
            float y = t * 7.55f;
            float z = MathF.Sin(t * MathF.PI * 0.72f) * 0.25f;
            float rad = 0.27f * (1.0f - t * 0.56f) + (i == 0 ? 0.09f : 0.0f);
            centers[i] = new GVector3(0.0f, y, z);
            radii[i] = rad;
            cols[i] = baseCol.Lerp(topCol, t);
        }

        EmitLoftedTubeCw(st, centers, radii, cols, 8, GVector2.Zero, capBottom: true, capTop: true);
        return st.Commit();
    }

    private static ArrayMesh BuildTwinIslandPalmTrunkMesh()
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);

        GColor baseCol = new(0.46f, 0.35f, 0.26f);
        GColor topCol = new(0.64f, 0.52f, 0.38f);

        const int segs = 10;
        var centersA = new GVector3[segs];
        var radiiA = new float[segs];
        var colsA = new GColor[segs];
        for (int i = 0; i < segs; i++)
        {
            float t = (float)i / (segs - 1);
            centersA[i] = new GVector3(-0.08f - t * 0.65f, t * 5.20f, t * t * 0.45f);
            radiiA[i] = 0.26f * (1.0f - t * 0.55f) + (i == 0 ? 0.09f : 0.0f);
            colsA[i] = baseCol.Lerp(topCol, t);
        }
        EmitLoftedTubeCw(st, centersA, radiiA, colsA, 8, GVector2.Zero, capBottom: true, capTop: true);
        EmitPalmCoconutCluster(st, new GVector3(-0.73f, 4.92f, 0.45f), count: 3);

        var centersB = new GVector3[segs];
        var radiiB = new float[segs];
        var colsB = new GColor[segs];
        for (int i = 0; i < segs; i++)
        {
            float t = (float)i / (segs - 1);
            centersB[i] = new GVector3(0.08f + t * 0.85f, t * 3.85f, -t * t * 0.35f);
            radiiB[i] = 0.22f * (1.0f - t * 0.55f) + (i == 0 ? 0.07f : 0.0f);
            colsB[i] = baseCol.Lerp(topCol, t);
        }
        EmitLoftedTubeCw(st, centersB, radiiB, colsB, 8, GVector2.Zero, capBottom: true, capTop: true);
        EmitPalmCoconutCluster(st, new GVector3(0.93f, 3.60f, -0.35f), count: 3);

        return st.Commit();
    }

    private static void EmitPalmCoconutCluster(SurfaceTool st, GVector3 apex, int count)
    {
        GColor huskBot = new(0.28f, 0.36f, 0.14f);
        GColor huskTop = new(0.46f, 0.52f, 0.18f);
        GVector2 coconutFlag = new(1.0f, 0.0f); // UV2.x == 1.0 marks coconuts inside bark shader
        for (int i = 0; i < count; i++)
        {
            float a = CoastalTwoPi * i / count + 0.3f;
            GVector3 cPos = apex + new GVector3(MathF.Cos(a) * 0.24f, -0.10f - (i % 2) * 0.06f, MathF.Sin(a) * 0.24f);
            EmitEllipsoidCw(st, cPos, new GVector3(0.14f, 0.17f, 0.14f), huskBot, huskTop, 4, 6, coconutFlag, yawRad: a, pitchRad: 0.18f);
        }
    }

    private static ArrayMesh BuildPinnatePalmCrownMesh(GVector3 crownOrigin, float crownScale)
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);
        EmitPinnatePalmCrownAt(st, crownOrigin, crownScale);
        return st.Commit();
    }

    private static ArrayMesh BuildTwinIslandPalmCrownMesh()
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);
        EmitPinnatePalmCrownAt(st, new GVector3(-0.73f, 5.20f, 0.45f), 0.92f);
        EmitPinnatePalmCrownAt(st, new GVector3(0.93f, 3.85f, -0.35f), 0.78f);
        return st.Commit();
    }

    private static void EmitPinnatePalmCrownAt(SurfaceTool st, GVector3 origin, float scale)
    {
        const int frondCount = 11;
        const int rachisSegs = 6;
        GColor baseGreen = new(0.18f, 0.42f, 0.16f);
        GColor midGreen = new(0.32f, 0.64f, 0.22f);
        GColor tipGold = new(0.58f, 0.78f, 0.26f);

        for (int f = 0; f < frondCount; f++)
        {
            float tier = (f < 5) ? 0.0f : 1.0f;
            float az = CoastalTwoPi * f / frondCount + tier * 0.28f;
            GVector3 dir = new(MathF.Cos(az), 0.0f, MathF.Sin(az));
            GVector3 side = new(-dir.Z, 0.0f, dir.X);

            float frondLen = (2.45f - tier * 0.35f) * scale;
            float rise = (0.75f + tier * 0.45f) * scale;
            float droop = (0.95f - tier * 0.35f) * scale;

            GVector3 EvalAxis(float t)
            {
                float r = t * frondLen;
                float y = MathF.Sin(t * MathF.PI * 0.68f) * rise - (t * t * droop);
                return origin + dir * r + new GVector3(0.0f, y, 0.0f);
            }

            for (int s = 0; s < rachisSegs; s++)
            {
                float t0 = (float)s / rachisSegs;
                float t1 = (float)(s + 1) / rachisSegs;
                GVector3 p0 = EvalAxis(t0);
                GVector3 p1 = EvalAxis(t1);
                GVector3 tang = (p1 - p0).Normalized();
                GVector3 upN = side.Cross(tang).Normalized();
                if (upN.Y < 0.0f) upN = -upN;

                float w0 = 0.56f * scale * MathF.Sin(MathF.Pow(t0, 0.75f) * MathF.PI * 0.92f + 0.14f);
                float w1 = 0.56f * scale * MathF.Sin(MathF.Pow(t1, 0.75f) * MathF.PI * 0.92f + 0.14f);
                float vFold0 = -w0 * 0.28f;
                float vFold1 = -w1 * 0.28f;

                GColor cSpine0 = baseGreen.Lerp(midGreen, t0);
                GColor cSpine1 = baseGreen.Lerp(midGreen, t1);
                GColor cEdge0 = midGreen.Lerp(tipGold, t0);
                GColor cEdge1 = midGreen.Lerp(tipGold, t1);

                GVector3 l0 = p0 - side * w0 + upN * vFold0;
                GVector3 l1 = p1 - side * w1 + upN * vFold1;
                GVector3 r0 = p0 + side * w0 + upN * vFold0;
                GVector3 r1 = p1 + side * w1 + upN * vFold1;

                GVector3 nLeft = (upN - side * 0.35f).Normalized();
                GVector3 nRight = (upN + side * 0.35f).Normalized();

                EmitDualSidedQuadCw(st, l0, p0, p1, l1, nLeft, cEdge0, cSpine0, cSpine1, cEdge1,
                    new GVector2(0.0f, t0), new GVector2(0.5f, t0), new GVector2(0.5f, t1), new GVector2(0.0f, t1));
                EmitDualSidedQuadCw(st, p0, r0, r1, p1, nRight, cSpine0, cEdge0, cEdge1, cSpine1,
                    new GVector2(0.5f, t0), new GVector2(1.0f, t0), new GVector2(1.0f, t1), new GVector2(0.5f, t1));
            }
        }
    }

    private static ArrayMesh BuildFanPalmCrownMesh(GVector3 origin)
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);

        const int leafCount = 12;
        const int fanRibs = 5;
        GColor petioleCol = new(0.24f, 0.46f, 0.16f);
        GColor fanMidCol = new(0.36f, 0.68f, 0.24f);
        GColor fanTipCol = new(0.68f, 0.82f, 0.30f);

        for (int l = 0; l < leafCount; l++)
        {
            bool upper = l >= 6;
            float az = CoastalTwoPi * l / leafCount + (upper ? 0.26f : 0.0f);
            GVector3 dir = new(MathF.Cos(az), 0.0f, MathF.Sin(az));
            GVector3 side = new(-dir.Z, 0.0f, dir.X);

            float pitch = upper ? 0.62f : 0.18f;
            GVector3 petioleEnd = origin + dir * (0.95f * MathF.Cos(pitch)) + GVector3.Up * (0.95f * MathF.Sin(pitch));
            GVector3 leafFwd = (petioleEnd - origin).Normalized();
            GVector3 leafUp = side.Cross(leafFwd).Normalized();
            if (leafUp.Y < 0.0f) leafUp = -leafUp;

            for (int r = 0; r < fanRibs; r++)
            {
                float a0 = ((float)r / fanRibs - 0.5f) * 1.45f;
                float a1 = ((float)(r + 1) / fanRibs - 0.5f) * 1.45f;
                float pleat0 = (r % 2 == 0) ? 0.10f : -0.06f;
                float pleat1 = ((r + 1) % 2 == 0) ? 0.10f : -0.06f;

                GVector3 d0 = (leafFwd * MathF.Cos(a0) + side * MathF.Sin(a0)).Normalized();
                GVector3 d1 = (leafFwd * MathF.Cos(a1) + side * MathF.Sin(a1)).Normalized();

                GVector3 tip0 = petioleEnd + d0 * 1.38f + leafUp * (pleat0 - 0.14f);
                GVector3 tip1 = petioleEnd + d1 * 1.38f + leafUp * (pleat1 - 0.14f);

                EmitCoastalTriCw(st, petioleEnd, tip0, tip1, leafUp, leafUp, leafUp, petioleCol, fanTipCol, fanTipCol,
                    new GVector2(0.5f, 0.0f), new GVector2((float)r / fanRibs, 1.0f), new GVector2((float)(r + 1) / fanRibs, 1.0f));
                EmitCoastalTriCw(st, petioleEnd, tip1, tip0, -leafUp, -leafUp, -leafUp, petioleCol, fanTipCol, fanMidCol,
                    new GVector2(0.5f, 0.0f), new GVector2((float)(r + 1) / fanRibs, 1.0f), new GVector2((float)r / fanRibs, 1.0f));
            }
        }

        return st.Commit();
    }

    private static ArrayMesh BuildPampasGrassMesh()
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);

        // 1. Basal arching fountain blades
        const int basalCount = 10;
        GColor bladeBase = new(0.28f, 0.42f, 0.18f);
        GColor bladeTip = new(0.54f, 0.64f, 0.30f);

        for (int b = 0; b < basalCount; b++)
        {
            float az = CoastalTwoPi * b / basalCount + 0.19f;
            GVector3 dir = new(MathF.Cos(az), 0.0f, MathF.Sin(az));
            GVector3 side = new(-dir.Z, 0.0f, dir.X);
            GVector3 root = dir * 0.08f;
            GVector3 mid = dir * 0.42f + GVector3.Up * 0.56f;
            GVector3 tip = dir * 0.85f + GVector3.Up * 0.32f;
            GVector3 n = (GVector3.Up + dir * 0.25f).Normalized();

            EmitDualSidedQuadCw(st, root - side * 0.032f, root + side * 0.032f, mid + side * 0.022f, mid - side * 0.022f, n,
                bladeBase, bladeBase, bladeTip, bladeTip, new GVector2(0f, 0f), new GVector2(1f, 0f), new GVector2(1f, 0.25f), new GVector2(0f, 0.25f));
            EmitCoastalTriCw(st, mid - side * 0.022f, mid + side * 0.022f, tip, n, n, n,
                bladeTip, bladeTip, bladeTip, new GVector2(0f, 0.25f), new GVector2(1f, 0.25f), new GVector2(0.5f, 0.45f));
            EmitCoastalTriCw(st, mid - side * 0.022f, tip, mid + side * 0.022f, -n, -n, -n,
                bladeTip, bladeTip, bladeTip, new GVector2(0f, 0.25f), new GVector2(0.5f, 0.45f), new GVector2(1f, 0.25f));
        }

        // 2. Five tall slender stalks crowned with soft feathery pampas plumes
        const int plumeCount = 5;
        GColor stalkCol = new(0.68f, 0.66f, 0.46f);
        GColor plumeBase = new(0.84f, 0.78f, 0.64f);
        GColor plumeTip = new(0.98f, 0.94f, 0.86f);

        for (int p = 0; p < plumeCount; p++)
        {
            float az = CoastalTwoPi * p / plumeCount + 0.41f;
            float spread = (p == 0) ? 0.05f : 0.24f;
            float height = 1.65f + (p % 3) * 0.26f;
            GVector3 dir = new(MathF.Cos(az), 0.0f, MathF.Sin(az));
            GVector3 side = new(-dir.Z, 0.0f, dir.X);

            GVector3 s0 = dir * (spread * 0.2f);
            GVector3 s1 = dir * (spread * 0.7f) + GVector3.Up * (height * 0.52f);
            GVector3 s2 = dir * (spread * 1.15f) + GVector3.Up * (height * 0.68f);
            GVector3 s3 = dir * (spread * 1.45f) + GVector3.Up * height;

            // Thin culm stalk
            GVector3[] stalkC = { s0, s1, s2 };
            float[] stalkR = { 0.015f, 0.012f, 0.009f };
            GColor[] stalkCols = { bladeBase, stalkCol, plumeBase };
            EmitLoftedTubeCw(st, stalkC, stalkR, stalkCols, 4, GVector2.Zero, capBottom: false, capTop: false);

            // Crossed feathery plume cards (dual-sided CW for cull_back)
            GVector3 axis = (s3 - s2).Normalized();
            GVector3 plumeTangA = side * 0.14f;
            GVector3 plumeTangB = dir * 0.14f;
            for (int seg = 0; seg < 4; seg++)
            {
                float t0 = (float)seg / 4;
                float t1 = (float)(seg + 1) / 4;
                float env0 = MathF.Sin(MathF.Pow(t0, 0.65f) * MathF.PI * 0.92f + 0.12f);
                float env1 = seg == 3 ? 0.04f : MathF.Sin(MathF.Pow(t1, 0.65f) * MathF.PI * 0.92f + 0.12f);
                GVector3 a = s2.Lerp(s3, t0);
                GVector3 b = s2.Lerp(s3, t1);
                GColor c0 = plumeBase.Lerp(plumeTip, t0);
                GColor c1 = plumeBase.Lerp(plumeTip, t1);
                float uvY0 = 0.50f + t0 * 0.50f;
                float uvY1 = 0.50f + t1 * 0.50f;

                EmitDualSidedQuadCw(st, a - plumeTangA * env0, a + plumeTangA * env0, b + plumeTangA * env1, b - plumeTangA * env1, dir,
                    c0, c0, c1, c1, new GVector2(0f, uvY0), new GVector2(1f, uvY0), new GVector2(1f, uvY1), new GVector2(0f, uvY1));
                EmitDualSidedQuadCw(st, a - plumeTangB * env0, a + plumeTangB * env0, b + plumeTangB * env1, b - plumeTangB * env1, side,
                    c0, c0, c1, c1, new GVector2(0f, uvY0), new GVector2(1f, uvY0), new GVector2(1f, uvY1), new GVector2(0f, uvY1));
            }
        }

        return st.Commit();
    }

    private static ArrayMesh BuildConchShellMesh()
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);

        const int steps = 20;
        var centers = new GVector3[steps];
        var radii = new float[steps];
        var cols = new GColor[steps];

        GColor lipCol = new(0.98f, 0.78f, 0.72f);
        GColor bodyCol = new(0.92f, 0.72f, 0.56f);
        GColor tipCol = new(0.76f, 0.54f, 0.42f);

        for (int i = 0; i < steps; i++)
        {
            float t = (float)i / (steps - 1);
            float profile = MathF.Sin(MathF.Pow(t, 0.72f) * MathF.PI);
            float rad = 0.015f + 0.088f * profile * (1.0f - t * 0.35f);
            rad *= 1.0f + 0.14f * MathF.Max(0.0f, MathF.Sin(t * MathF.PI * 10.0f));
            centers[i] = new GVector3(MathF.Sin(t * 2.4f) * 0.018f, 0.035f + profile * 0.025f, -0.14f + t * 0.30f);
            radii[i] = rad;
            cols[i] = t < 0.45f ? lipCol.Lerp(bodyCol, t / 0.45f) : bodyCol.Lerp(tipCol, (t - 0.45f) / 0.55f);
        }

        EmitLoftedTubeCw(st, centers, radii, cols, 8, GVector2.Zero, capBottom: true, capTop: true, axialRibAmp: 0.10f, axialRibCount: 5);
        return st.Commit();
    }

    private static ArrayMesh BuildScallopShellMesh()
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);

        const int ribs = 14;
        const int rings = 4;
        GColor hingeCol = new(0.94f, 0.84f, 0.74f);
        GColor rimCol = new(0.98f, 0.94f, 0.88f);
        GColor underCol = new(0.86f, 0.74f, 0.66f);

        var topPts = new GVector3[(rings + 1) * (ribs + 1)];
        var botPts = new GVector3[(rings + 1) * (ribs + 1)];

        for (int r = 0; r <= rings; r++)
        {
            float rf = (float)r / rings;
            for (int i = 0; i <= ribs; i++)
            {
                float u = (float)i / ribs;
                float ang = (u - 0.5f) * 2.15f; // Fan spread ~123 degrees
                float rad = 0.02f + rf * 0.15f;
                float flute = MathF.Cos(u * MathF.PI * 10.0f) * 0.012f * rf;
                float dome = MathF.Sin(rf * MathF.PI * 0.82f) * 0.036f;

                int idx = r * (ribs + 1) + i;
                topPts[idx] = new GVector3(MathF.Sin(ang) * rad, dome + flute + 0.012f, MathF.Cos(ang) * rad - 0.06f);
                botPts[idx] = new GVector3(MathF.Sin(ang) * rad, 0.002f + flute * 0.4f, MathF.Cos(ang) * rad - 0.06f);
            }
        }

        for (int r = 0; r < rings; r++)
        {
            float v0 = (float)r / rings;
            float v1 = (float)(r + 1) / rings;
            GColor c0 = hingeCol.Lerp(rimCol, v0);
            GColor c1 = hingeCol.Lerp(rimCol, v1);

            for (int i = 0; i < ribs; i++)
            {
                int i00 = r * (ribs + 1) + i;
                int i10 = i00 + 1;
                int i01 = (r + 1) * (ribs + 1) + i;
                int i11 = i01 + 1;
                float u0 = (float)i / ribs;
                float u1 = (float)(i + 1) / ribs;

                EmitCoastalTriCw(st, topPts[i00], topPts[i01], topPts[i11], GVector3.Up, GVector3.Up, GVector3.Up, c0, c1, c1, new GVector2(u0, v0), new GVector2(u0, v1), new GVector2(u1, v1));
                EmitCoastalTriCw(st, topPts[i00], topPts[i11], topPts[i10], GVector3.Up, GVector3.Up, GVector3.Up, c0, c1, c0, new GVector2(u0, v0), new GVector2(u1, v1), new GVector2(u1, v0));

                EmitCoastalTriCw(st, botPts[i00], botPts[i11], botPts[i01], GVector3.Down, GVector3.Down, GVector3.Down, underCol, underCol, underCol, new GVector2(u0, v0), new GVector2(u1, v1), new GVector2(u0, v1));
                EmitCoastalTriCw(st, botPts[i00], botPts[i10], botPts[i11], GVector3.Down, GVector3.Down, GVector3.Down, underCol, underCol, underCol, new GVector2(u0, v0), new GVector2(u1, v0), new GVector2(u1, v1));
            }
        }

        return st.Commit();
    }

    private static ArrayMesh BuildCoconutMesh()
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);
        EmitEllipsoidCw(
            st,
            GVector3.Zero,
            new GVector3(0.115f, 0.105f, 0.135f),
            new GColor(0.28f, 0.18f, 0.10f),
            new GColor(0.46f, 0.30f, 0.16f),
            latSegs: 6,
            lonSegs: 10,
            GVector2.Zero);
        return st.Commit();
    }

    // =========================================================================
    // Procedural Bump-Mapped Shaders (Law IV cull_back + Law X Hue-Shifted Ramps)
    // =========================================================================

    private static ShaderMaterial CreateCoastalShellShaderMaterial()
    {
        return new ShaderMaterial
        {
            Shader = new Shader
            {
                Code = """
                    shader_type spatial;
                    render_mode depth_draw_opaque, cull_back, diffuse_burley;
                    uniform float u_is_radial = 0.0;
                    uniform vec3 u_sphere_center = vec3(0.0);
                    uniform float u_sim_time = 0.0;
                    uniform vec2 u_wind_dir = vec2(0.84, 0.54);
                    uniform float u_wind_strength = 1.0;
                    uniform vec3 u_sun_dir = vec3(0.40, 0.84, 0.36);

                    varying vec2 v_uv;
                    varying vec3 v_tang_view;
                    varying vec3 v_bitang_view;

                    float shell_ridge_h(vec2 uv) {
                        float whorl = 0.5 + 0.5 * cos(uv.y * 44.0 + sin(uv.x * 12.566) * 0.4);
                        float flute = 0.5 + 0.5 * cos(uv.x * 37.699);
                        float grain = 0.18 * sin(uv.x * 130.0) * cos(uv.y * 145.0);
                        return whorl * 0.55 + flute * 0.35 + grain;
                    }

                    void vertex() {
                        v_uv = UV;
                        vec3 n = normalize(NORMAL);
                        vec3 up_r = abs(n.y) < 0.92 ? vec3(0.0, 1.0, 0.0) : vec3(1.0, 0.0, 0.0);
                        vec3 tang = normalize(cross(up_r, n));
                        v_tang_view = normalize((MODELVIEW_MATRIX * vec4(tang, 0.0)).xyz);
                        v_bitang_view = normalize((MODELVIEW_MATRIX * vec4(cross(n, tang), 0.0)).xyz);
                    }

                    void fragment() {
                        float h0 = shell_ridge_h(v_uv);
                        float hx = shell_ridge_h(v_uv + vec2(0.006, 0.0));
                        float hy = shell_ridge_h(v_uv + vec2(0.0, 0.006));
                        NORMAL = normalize(NORMAL - normalize(v_tang_view) * ((hx - h0) * 3.8)
                                                  - normalize(v_bitang_view) * ((hy - h0) * 3.8));
                        vec3 shadow_col = COLOR.rgb * vec3(0.58, 0.52, 0.68);
                        vec3 light_col = COLOR.rgb * vec3(1.12, 1.06, 0.94);
                        ALBEDO = mix(shadow_col, light_col, smoothstep(0.18, 0.88, h0));
                        ROUGHNESS = mix(0.46, 0.24, smoothstep(0.3, 0.9, h0));
                        SPECULAR = 0.42;
                    }
                    """
            }
        };
    }

    private static ShaderMaterial CreateCoastalCrabChitinShaderMaterial()
    {
        return new ShaderMaterial
        {
            Shader = new Shader
            {
                Code = """
                    shader_type spatial;
                    render_mode depth_draw_opaque, cull_back, diffuse_burley;
                    uniform float u_is_radial = 0.0;
                    uniform vec3 u_sphere_center = vec3(0.0);
                    uniform float u_sim_time = 0.0;
                    uniform vec2 u_wind_dir = vec2(0.84, 0.54);
                    uniform float u_wind_strength = 1.0;
                    uniform vec3 u_sun_dir = vec3(0.40, 0.84, 0.36);

                    varying vec2 v_uv;
                    varying vec3 v_tang_view;
                    varying vec3 v_bitang_view;

                    float chitin_h(vec2 uv) {
                        float plate = 0.5 + 0.5 * cos(uv.y * 32.0);
                        float pore = 0.30 * sin(uv.x * 110.0) * cos(uv.y * 95.0) + 0.16 * sin((uv.x + uv.y) * 165.0);
                        return plate * 0.52 + pore;
                    }

                    void vertex() {
                        v_uv = UV;
                        vec3 n = normalize(NORMAL);
                        vec3 up_r = abs(n.y) < 0.92 ? vec3(0.0, 1.0, 0.0) : vec3(1.0, 0.0, 0.0);
                        vec3 tang = normalize(cross(up_r, n));
                        v_tang_view = normalize((MODELVIEW_MATRIX * vec4(tang, 0.0)).xyz);
                        v_bitang_view = normalize((MODELVIEW_MATRIX * vec4(cross(n, tang), 0.0)).xyz);
                    }

                    void fragment() {
                        float h0 = chitin_h(v_uv);
                        float hx = chitin_h(v_uv + vec2(0.006, 0.0));
                        float hy = chitin_h(v_uv + vec2(0.0, 0.006));
                        NORMAL = normalize(NORMAL - normalize(v_tang_view) * ((hx - h0) * 3.2)
                                                  - normalize(v_bitang_view) * ((hy - h0) * 3.2));
                        vec3 cool_shadow = COLOR.rgb * vec3(0.48, 0.38, 0.54);
                        vec3 warm_gloss = COLOR.rgb * vec3(1.16, 1.04, 0.88);
                        ALBEDO = mix(cool_shadow, warm_gloss, smoothstep(0.12, 0.86, h0));
                        ROUGHNESS = mix(0.44, 0.22, smoothstep(0.25, 0.85, h0));
                        SPECULAR = 0.48;
                    }
                    """
            }
        };
    }

    private static ShaderMaterial CreateCoastalStarfishShaderMaterial()
    {
        return new ShaderMaterial
        {
            Shader = new Shader
            {
                Code = """
                    shader_type spatial;
                    render_mode depth_draw_opaque, cull_back, diffuse_burley;
                    uniform float u_is_radial = 0.0;
                    uniform vec3 u_sphere_center = vec3(0.0);
                    uniform float u_sim_time = 0.0;
                    uniform vec2 u_wind_dir = vec2(0.84, 0.54);
                    uniform float u_wind_strength = 1.0;
                    uniform vec3 u_sun_dir = vec3(0.40, 0.84, 0.36);

                    varying vec2 v_uv;
                    varying vec3 v_local_pos;
                    varying vec3 v_tang_view;
                    varying vec3 v_bitang_view;

                    float starfish_tubercle_h(vec3 p) {
                        float t1 = 0.5 + 0.5 * sin(p.x * 95.0) * cos(p.z * 95.0);
                        float t2 = 0.5 + 0.5 * sin((p.x + p.z) * 165.0);
                        float ridge = exp(-abs(sin(atan(p.z, p.x) * 2.5)) * 8.0);
                        return t1 * 0.46 + t2 * 0.24 + ridge * 0.42;
                    }

                    void vertex() {
                        v_uv = UV;
                        float phase = INSTANCE_CUSTOM.x;
                        float amp = INSTANCE_CUSTOM.y;
                        float r = length(VERTEX.xz);
                        float theta = atan(VERTEX.z, VERTEX.x);
                        float arm_idx = floor((theta + 3.14159265) * 0.7957747 + 0.5);
                        float flex_mask = smoothstep(0.08, 0.38, r);
                        float wave = sin(phase + arm_idx * 1.256637 + r * 4.5) * amp * 0.085 * flex_mask;
                        float curl = cos(phase * 0.8 + arm_idx * 1.256637) * amp * 0.025 * flex_mask;
                        VERTEX.y += max(-0.012, wave);
                        VERTEX.x += -sin(theta) * curl;
                        VERTEX.z += cos(theta) * curl;
                        v_local_pos = VERTEX;

                        vec3 n = normalize(NORMAL);
                        vec3 up_r = abs(n.y) < 0.92 ? vec3(0.0, 1.0, 0.0) : vec3(1.0, 0.0, 0.0);
                        vec3 tang = normalize(cross(up_r, n));
                        v_tang_view = normalize((MODELVIEW_MATRIX * vec4(tang, 0.0)).xyz);
                        v_bitang_view = normalize((MODELVIEW_MATRIX * vec4(cross(n, tang), 0.0)).xyz);
                    }

                    void fragment() {
                        float h0 = starfish_tubercle_h(v_local_pos);
                        float hx = starfish_tubercle_h(v_local_pos + vec3(0.005, 0.0, 0.0));
                        float hz = starfish_tubercle_h(v_local_pos + vec3(0.0, 0.0, 0.005));
                        NORMAL = normalize(NORMAL - normalize(v_tang_view) * ((hx - h0) * 3.6)
                                                  - normalize(v_bitang_view) * ((hz - h0) * 3.6));
                        vec3 cool_shadow = COLOR.rgb * vec3(0.56, 0.42, 0.54);
                        vec3 warm_nodule = COLOR.rgb * vec3(1.18, 1.08, 0.84) + vec3(0.06, 0.04, 0.01);
                        ALBEDO = mix(cool_shadow, warm_nodule, smoothstep(0.25, 0.92, h0));
                        ROUGHNESS = mix(0.66, 0.42, smoothstep(0.3, 0.9, h0));
                        SPECULAR = 0.28;
                    }
                    """
            }
        };
    }

    private static ShaderMaterial CreateCoastalPalmBarkShaderMaterial()
    {
        return new ShaderMaterial
        {
            Shader = new Shader
            {
                Code = """
                    shader_type spatial;
                    render_mode depth_draw_opaque, cull_back, diffuse_burley;
                    uniform float u_is_radial = 0.0;
                    uniform vec3 u_sphere_center = vec3(0.0);
                    uniform float u_sim_time = 0.0;
                    uniform vec2 u_wind_dir = vec2(0.84, 0.54);
                    uniform float u_wind_strength = 1.0;
                    uniform vec3 u_sun_dir = vec3(0.40, 0.84, 0.36);

                    varying vec2 v_uv;
                    varying vec2 v_uv2;
                    varying vec3 v_tang_view;
                    varying vec3 v_bitang_view;

                    float palm_ring_h(vec2 uv) {
                        float ring = pow(0.5 + 0.5 * cos(uv.y * 125.66), 0.72);
                        float fiber = 0.28 * sin(uv.x * 78.0 + sin(uv.y * 34.0)) * cos(uv.y * 55.0);
                        return ring * 0.68 + fiber;
                    }

                    float coconut_fiber_h(vec2 uv) {
                        return 0.45 * sin(uv.x * 52.0 + sin(uv.y * 28.0)) * cos(uv.y * 64.0) + 0.25 * sin(uv.y * 120.0);
                    }

                    void vertex() {
                        v_uv = UV;
                        v_uv2 = UV2;
                        vec3 n = normalize(NORMAL);
                        vec3 up_r = abs(n.y) < 0.92 ? vec3(0.0, 1.0, 0.0) : vec3(1.0, 0.0, 0.0);
                        vec3 tang = normalize(cross(up_r, n));
                        v_tang_view = normalize((MODELVIEW_MATRIX * vec4(tang, 0.0)).xyz);
                        v_bitang_view = normalize((MODELVIEW_MATRIX * vec4(cross(n, tang), 0.0)).xyz);
                    }

                    void fragment() {
                        float is_coconut = step(0.5, v_uv2.x);
                        float h0 = mix(palm_ring_h(v_uv), coconut_fiber_h(v_uv), is_coconut);
                        float hx = mix(palm_ring_h(v_uv + vec2(0.008, 0.0)), coconut_fiber_h(v_uv + vec2(0.008, 0.0)), is_coconut);
                        float hy = mix(palm_ring_h(v_uv + vec2(0.0, 0.008)), coconut_fiber_h(v_uv + vec2(0.0, 0.008)), is_coconut);
                        NORMAL = normalize(NORMAL - normalize(v_tang_view) * ((hx - h0) * 3.4)
                                                  - normalize(v_bitang_view) * ((hy - h0) * 3.4));

                        vec3 bark_col = mix(COLOR.rgb * vec3(0.54, 0.48, 0.56), COLOR.rgb * vec3(1.16, 1.08, 0.92), smoothstep(0.15, 0.88, h0));
                        vec3 coconut_col = mix(vec3(0.24, 0.30, 0.12), vec3(0.46, 0.52, 0.18), smoothstep(0.15, 0.85, h0));
                        ALBEDO = mix(bark_col, coconut_col, is_coconut);
                        ROUGHNESS = mix(0.84, 0.62, is_coconut);
                        SPECULAR = mix(0.18, 0.28, is_coconut);
                    }
                    """
            }
        };
    }

    private static ShaderMaterial CreateCoastalPalmFrondShaderMaterial()
    {
        return new ShaderMaterial
        {
            Shader = new Shader
            {
                Code = """
                    shader_type spatial;
                    render_mode depth_draw_opaque, cull_back, diffuse_burley, specular_schlick_ggx;
                    uniform float u_is_radial = 0.0;
                    uniform vec3 u_sphere_center = vec3(0.0);
                    uniform float u_sim_time = 0.0;
                    uniform vec2 u_wind_dir = vec2(0.84, 0.54);
                    uniform float u_wind_strength = 1.0;
                    uniform vec3 u_sun_dir = vec3(0.40, 0.84, 0.36);

                    varying vec2 v_uv;
                    varying vec3 v_world_pos;
                    varying vec3 v_world_n;
                    varying vec3 v_up_dir;
                    varying vec3 v_tang_view;
                    varying vec3 v_bitang_view;
                    varying float v_gust_sheen;

                    float frond_leaflet_h(vec2 uv) {
                        float edge = abs(uv.x - 0.5) * 2.0;
                        float pinna = 0.5 + 0.5 * cos((uv.y * 42.0 - edge * 8.0) * 3.14159265);
                        float midrib = exp(-edge * 16.0);
                        return pinna * 0.62 + midrib * 0.38;
                    }

                    void vertex() {
                        v_uv = UV;
                        vec3 wroot = MODEL_MATRIX[3].xyz;
                        vec3 up_dir = (u_is_radial > 0.5) ? normalize(u_sphere_center - wroot) : vec3(0.0, 1.0, 0.0);
                        vec3 raw_wind = vec3(u_wind_dir.x, 0.0, u_wind_dir.y);
                        vec3 wind_tan = raw_wind - up_dir * dot(raw_wind, up_dir);
                        if (dot(wind_tan, wind_tan) < 1e-5) wind_tan = cross(up_dir, vec3(0.37, 0.81, -0.45));
                        vec3 wind_dir = normalize(wind_tan);
                        vec3 cross_wind = normalize(cross(up_dir, wind_dir));

                        float phase = dot(wroot, vec3(0.19, 0.27, 0.31)) + INSTANCE_CUSTOM.x * 6.283185;
                        float adv = dot(wroot, wind_dir) * 0.075 - u_sim_time * 0.92 + INSTANCE_CUSTOM.x * 6.283185;
                        float macro_gust = 0.5 + 0.5 * (0.58 * sin(adv) + 0.28 * sin(adv * 2.13 + 1.37) + 0.14 * cos(adv * 3.71 - 0.84));
                        float cross_eddy = sin(dot(wroot, cross_wind) * 0.16 - u_sim_time * 1.45 + phase * 0.6);
                        float sway_t = smoothstep(0.08, 1.0, UV.y);
                        float gust = (0.20 + 0.80 * macro_gust) * 0.19 * u_wind_strength * sway_t;
                        float flutter = sin(u_sim_time * 4.4 + phase * 1.7 + UV.x * 6.0 + UV.y * 2.8) * 0.048 * u_wind_strength * sway_t;

                        vec3 wpos = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
                        wpos += wind_dir * (gust + flutter)
                              + cross_wind * (cross_eddy * 0.055 * u_wind_strength * sway_t)
                              - up_dir * (abs(gust) * 0.22);
                        VERTEX = (inverse(MODEL_MATRIX) * vec4(wpos, 1.0)).xyz;

                        v_world_pos = wpos;
                        v_world_n = normalize((MODEL_MATRIX * vec4(NORMAL, 0.0)).xyz);
                        v_up_dir = up_dir;
                        v_gust_sheen = macro_gust;
                        vec3 n = normalize(NORMAL);
                        vec3 up_r = abs(n.y) < 0.92 ? vec3(0.0, 1.0, 0.0) : vec3(1.0, 0.0, 0.0);
                        vec3 tang = normalize(cross(up_r, n));
                        v_tang_view = normalize((MODELVIEW_MATRIX * vec4(tang, 0.0)).xyz);
                        v_bitang_view = normalize((MODELVIEW_MATRIX * vec4(cross(n, tang), 0.0)).xyz);
                    }

                    void fragment() {
                        float cam_dist = length(v_world_pos - CAMERA_POSITION_WORLD);
                        float dist_flat = smoothstep(22.0, 95.0, cam_dist);
                        float h0 = frond_leaflet_h(v_uv);
                        float hx = frond_leaflet_h(v_uv + vec2(0.008, 0.0));
                        float hy = frond_leaflet_h(v_uv + vec2(0.0, 0.008));
                        float bump_atten = 1.0 - dist_flat * 0.85;
                        vec3 n_pert = normalize(NORMAL - normalize(v_tang_view) * ((hx - h0) * 3.2 * bump_atten)
                                                       - normalize(v_bitang_view) * ((hy - h0) * 3.2 * bump_atten));
                        vec3 up_view = normalize((VIEW_MATRIX * vec4(normalize(v_up_dir), 0.0)).xyz);
                        NORMAL = normalize(mix(n_pert, up_view, dist_flat * 0.78));

                        float fwidth_n = length(fwidth(NORMAL));
                        float fwidth_p = length(fwidth(v_world_pos));
                        float aa_dist = clamp(max(dist_flat, smoothstep(0.18, 1.65, fwidth_p)), 0.0, 1.0);

                        vec3 sun_w = (u_is_radial > 0.5) ? normalize(u_sphere_center - v_world_pos) : normalize(u_sun_dir);
                        float sun_dot = smoothstep(-0.30, 0.75, dot(normalize(v_world_n), sun_w));
                        vec3 cool_deep = COLOR.rgb * vec3(0.46, 0.58, 0.48);
                        vec3 warm_tip = COLOR.rgb * vec3(1.24, 1.28, 0.64) + vec3(0.04, 0.06, 0.01);
                        vec3 col = mix(cool_deep, warm_tip, clamp(v_uv.y * 0.65 + h0 * 0.35, 0.0, 1.0));
                        float gust_bright = 1.0 + (v_gust_sheen - 0.5) * 0.14 * v_uv.y * (1.0 - aa_dist * 0.5);
                        ALBEDO = col * (0.58 + 0.42 * sun_dot) * gust_bright;
                        BACKLIGHT = mix(col, warm_tip, 0.55) * mix(0.76, 0.32, aa_dist) * (0.38 + 0.62 * v_uv.y);
                        float base_rough = mix(mix(0.68, 0.38, v_uv.y), 0.78, aa_dist);
                        ROUGHNESS = clamp(max(base_rough, fwidth_n * 0.65 + aa_dist * 0.32), 0.36, 0.94);
                        SPECULAR = mix(0.36, 0.16, aa_dist) * (1.0 - clamp(fwidth_n * 0.95, 0.0, 0.75));
                    }
                    """
            }
        };
    }

    private static ShaderMaterial CreateCoastalPampasShaderMaterial()
    {
        return new ShaderMaterial
        {
            Shader = new Shader
            {
                Code = """
                    shader_type spatial;
                    render_mode depth_draw_opaque, cull_back, diffuse_burley, specular_schlick_ggx;
                    uniform float u_is_radial = 0.0;
                    uniform vec3 u_sphere_center = vec3(0.0);
                    uniform float u_sim_time = 0.0;
                    uniform vec2 u_wind_dir = vec2(0.84, 0.54);
                    uniform float u_wind_strength = 1.0;
                    uniform vec3 u_sun_dir = vec3(0.40, 0.84, 0.36);

                    varying vec2 v_uv;
                    varying vec3 v_world_pos;
                    varying vec3 v_up_dir;
                    varying vec3 v_tang_view;
                    varying vec3 v_bitang_view;
                    varying float v_gust_sheen;

                    float pampas_plume_h(vec2 uv) {
                        float silk = 0.5 + 0.5 * sin(uv.x * 68.0 + uv.y * 24.0) * cos(uv.y * 86.0);
                        float tuft = 0.5 + 0.5 * sin(uv.y * 42.0);
                        return silk * 0.65 + tuft * 0.35;
                    }

                    void vertex() {
                        v_uv = UV;
                        vec3 wroot = MODEL_MATRIX[3].xyz;
                        vec3 up_dir = (u_is_radial > 0.5) ? normalize(u_sphere_center - wroot) : vec3(0.0, 1.0, 0.0);
                        vec3 raw_wind = vec3(u_wind_dir.x, 0.0, u_wind_dir.y);
                        vec3 wind_tan = raw_wind - up_dir * dot(raw_wind, up_dir);
                        if (dot(wind_tan, wind_tan) < 1e-5) wind_tan = cross(up_dir, vec3(0.37, 0.81, -0.45));
                        vec3 wind_dir = normalize(wind_tan);
                        vec3 cross_wind = normalize(cross(up_dir, wind_dir));

                        float phase = dot(wroot, vec3(0.29, 0.17, 0.23)) + INSTANCE_CUSTOM.x * 6.283185;
                        float adv = dot(wroot, wind_dir) * 0.085 - u_sim_time * 1.05 + INSTANCE_CUSTOM.x * 6.283185;
                        float macro_gust = 0.5 + 0.5 * (0.56 * sin(adv) + 0.30 * sin(adv * 2.17 + 0.91) + 0.14 * cos(adv * 3.83 - 1.21));
                        float cross_eddy = sin(dot(wroot, cross_wind) * 0.18 - u_sim_time * 1.60 + phase * 0.7);
                        float h = clamp(UV.y, 0.0, 1.0);
                        float h_factor = pow(h, 1.45);
                        float breeze = (0.18 + 0.82 * macro_gust) * 0.24 * u_wind_strength * h_factor;
                        float ripple = cos(u_sim_time * 4.55 + phase * 1.4 + UV.y * 4.2 + UV.x * 3.1) * 0.055 * u_wind_strength * h_factor;

                        vec3 wpos = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
                        wpos += wind_dir * (breeze + ripple)
                              + cross_wind * (cross_eddy * 0.065 * u_wind_strength * h_factor)
                              - up_dir * (abs(breeze) * 0.18);
                        VERTEX = (inverse(MODEL_MATRIX) * vec4(wpos, 1.0)).xyz;

                        v_world_pos = wpos;
                        v_up_dir = up_dir;
                        v_gust_sheen = macro_gust;
                        vec3 n = normalize(NORMAL);
                        vec3 up_r = abs(n.y) < 0.92 ? vec3(0.0, 1.0, 0.0) : vec3(1.0, 0.0, 0.0);
                        vec3 tang = normalize(cross(up_r, n));
                        v_tang_view = normalize((MODELVIEW_MATRIX * vec4(tang, 0.0)).xyz);
                        v_bitang_view = normalize((MODELVIEW_MATRIX * vec4(cross(n, tang), 0.0)).xyz);
                    }

                    void fragment() {
                        float t = clamp(v_uv.y, 0.0, 1.0);
                        float cam_dist = length(v_world_pos - CAMERA_POSITION_WORLD);
                        float dist_flat = smoothstep(22.0, 95.0, cam_dist);
                        float h0 = pampas_plume_h(v_uv);
                        float hx = pampas_plume_h(v_uv + vec2(0.008, 0.0));
                        float hy = pampas_plume_h(v_uv + vec2(0.0, 0.008));
                        float bump_atten = 1.0 - dist_flat * 0.85;
                        vec3 n_pert = normalize(NORMAL - normalize(v_tang_view) * ((hx - h0) * 3.0 * bump_atten)
                                                       - normalize(v_bitang_view) * ((hy - h0) * 3.0 * bump_atten));
                        vec3 up_view = normalize((VIEW_MATRIX * vec4(normalize(v_up_dir), 0.0)).xyz);
                        NORMAL = normalize(mix(n_pert, up_view, dist_flat * 0.82));

                        float fwidth_n = length(fwidth(NORMAL));
                        float fwidth_p = length(fwidth(v_world_pos));
                        float aa_dist = clamp(max(dist_flat, smoothstep(0.18, 1.65, fwidth_p)), 0.0, 1.0);

                        float is_plume = smoothstep(0.45, 0.56, t);
                        float root_ao = mix(0.44, 1.0, smoothstep(0.0, 0.44, t));
                        vec3 blade_col = mix(vec3(0.24, 0.36, 0.16), vec3(0.54, 0.62, 0.30), h0);
                        vec3 plume_col = mix(COLOR.rgb * vec3(0.76, 0.72, 0.68), COLOR.rgb * vec3(1.12, 1.08, 0.98), h0);
                        vec3 col = mix(blade_col, plume_col, is_plume);
                        float gust_bright = 1.0 + (v_gust_sheen - 0.5) * 0.16 * t * (1.0 - aa_dist * 0.5);
                        ALBEDO = col * root_ao * gust_bright;
                        AO = root_ao;
                        BACKLIGHT = mix(blade_col * 0.92, plume_col * 1.05, is_plume) * mix(0.78, 0.34, aa_dist) * (0.40 + 0.60 * t);
                        float base_rough = mix(mix(0.68, 0.48, is_plume), 0.80, aa_dist);
                        ROUGHNESS = clamp(max(base_rough, fwidth_n * 0.65 + aa_dist * 0.32), 0.44, 0.94);
                        SPECULAR = mix(0.32, 0.14, aa_dist) * (1.0 - clamp(fwidth_n * 0.95, 0.0, 0.75));
                    }
                    """
            }
        };
    }

    private static ShaderMaterial CreateCoastalCoconutShaderMaterial()
    {
        return new ShaderMaterial
        {
            Shader = new Shader
            {
                Code = """
                    shader_type spatial;
                    render_mode depth_draw_opaque, cull_back, diffuse_burley;
                    uniform float u_is_radial = 0.0;
                    uniform vec3 u_sphere_center = vec3(0.0);
                    uniform float u_sim_time = 0.0;
                    uniform vec2 u_wind_dir = vec2(0.84, 0.54);
                    uniform float u_wind_strength = 1.0;
                    uniform vec3 u_sun_dir = vec3(0.40, 0.84, 0.36);

                    varying vec2 v_uv;
                    varying vec3 v_tang_view;
                    varying vec3 v_bitang_view;

                    float coir_h(vec2 uv) {
                        float ridge = 0.5 + 0.5 * cos(uv.x * 18.84955);
                        float strand = 0.34 * sin(uv.x * 74.0 + sin(uv.y * 28.0)) * cos(uv.y * 62.0);
                        float pore = 0.16 * sin((uv.x + uv.y) * 135.0);
                        return ridge * 0.44 + strand + pore;
                    }

                    void vertex() {
                        v_uv = UV;
                        vec3 n = normalize(NORMAL);
                        vec3 up_r = abs(n.y) < 0.92 ? vec3(0.0, 1.0, 0.0) : vec3(1.0, 0.0, 0.0);
                        vec3 tang = normalize(cross(up_r, n));
                        v_tang_view = normalize((MODELVIEW_MATRIX * vec4(tang, 0.0)).xyz);
                        v_bitang_view = normalize((MODELVIEW_MATRIX * vec4(cross(n, tang), 0.0)).xyz);
                    }

                    void fragment() {
                        float h0 = coir_h(v_uv);
                        float hx = coir_h(v_uv + vec2(0.008, 0.0));
                        float hy = coir_h(v_uv + vec2(0.0, 0.008));
                        NORMAL = normalize(NORMAL - normalize(v_tang_view) * ((hx - h0) * 3.6)
                                                  - normalize(v_bitang_view) * ((hy - h0) * 3.6));
                        vec3 shadow = COLOR.rgb * vec3(0.56, 0.46, 0.44);
                        vec3 ridge = COLOR.rgb * vec3(1.22, 1.10, 0.88);
                        ALBEDO = mix(shadow, ridge, smoothstep(0.12, 0.88, h0));
                        ROUGHNESS = 0.82;
                        SPECULAR = 0.18;
                    }
                    """
            }
        };
    }
}
