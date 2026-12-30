using System;
using Godot;
using GColor = Godot.Color;
using GVector2 = Godot.Vector2;
using GVector3 = Godot.Vector3;

namespace Chimera.Presentation.Godot.World;

/// <summary>
/// AAA Grass Breakthrough system (Ghost of Tsushima + Horizon Forbidden West hybrid):
/// 3-tier procedural curved-blade clump meshes (zero grass cards, zero alpha-test overdraw),
/// arc-length-preserving Bézier wind/touch-bend shader with Burley/Schlick-GGX shading,
/// root-to-tip AO, BACKLIGHT SSS translucency, and distance normal flattening.
/// </summary>
public static class AaaGrassSystem
{
    public const int Lod0InstanceCapacity = 6144;
    public const int Lod1InstanceCapacity = 6144;
    public const int Lod2InstanceCapacity = 6144;
    public const int MultiMeshFloatsPerInstance = 20;

    public const float Lod0CellMeters = 0.85f;
    public const int Lod0HalfCells = 45;
    public const float Lod0MinDistMeters = 0.0f;
    public const float Lod0MaxDistMeters = 36.0f;
    public const float Lod0FadeInMeters = 0.0f;
    public const float Lod0FadeOutMeters = 5.0f;

    public const float Lod1CellMeters = 2.0f;
    public const int Lod1HalfCells = 48;
    public const float Lod1MinDistMeters = 31.0f;
    public const float Lod1MaxDistMeters = 92.0f;
    public const float Lod1FadeInMeters = 5.0f;
    public const float Lod1FadeOutMeters = 9.0f;

    public const float Lod2CellMeters = 4.0f;
    public const int Lod2HalfCells = 48;
    public const float Lod2MinDistMeters = 83.0f;
    public const float Lod2MaxDistMeters = 185.0f;
    public const float Lod2FadeInMeters = 9.0f;
    public const float Lod2FadeOutMeters = 23.0f;

    private const float TwoPi = MathF.PI * 2.0f;
    private const float GoldenAngleRad = 2.39996323f;

    public static readonly StringName UniformIsRadial = new("u_is_radial");
    public static readonly StringName UniformSphereCenter = new("u_sphere_center");
    public static readonly StringName UniformSimTime = new("u_sim_time");
    public static readonly StringName UniformWindDir = new("u_wind_dir");
    public static readonly StringName UniformWindStrength = new("u_wind_strength");
    public static readonly StringName UniformPlayerPos = new("u_player_pos");
    public static readonly StringName UniformPlayerVel = new("u_player_vel");
    public static readonly StringName UniformMountPos = new("u_mount_pos");
    public static readonly StringName UniformMountRadius = new("u_mount_radius");
    public static readonly StringName UniformActorPos2 = new("u_actor_pos_2");
    public static readonly StringName UniformRingMinDist = new("u_ring_min_dist");
    public static readonly StringName UniformRingMaxDist = new("u_ring_max_dist");
    public static readonly StringName UniformRingFadeIn = new("u_ring_fade_in");
    public static readonly StringName UniformRingFadeOut = new("u_ring_fade_out");
    public static readonly StringName UniformSunDir = new("u_sun_dir");

    private static ArrayMesh? _sharedLod0Mesh;
    private static ArrayMesh? _sharedLod1Mesh;
    private static ArrayMesh? _sharedLod2Mesh;

    /// <summary>
    /// Writes a single MultiMesh instance (Transform3D + Color + CustomData = 20 floats)
    /// into a pre-allocated bulk buffer for <see cref="RenderingServer.MultimeshSetBuffer"/>.
    /// Allocates 0 bytes.
    /// </summary>
    public static void WriteMultiMeshInstance(
        float[] buffer,
        int index,
        in Basis basis,
        in GVector3 origin,
        in GColor color,
        in GColor customData)
    {
        int o = index * MultiMeshFloatsPerInstance;
        GVector3 r0 = basis.Row0;
        GVector3 r1 = basis.Row1;
        GVector3 r2 = basis.Row2;
        buffer[o + 0] = r0.X;
        buffer[o + 1] = r0.Y;
        buffer[o + 2] = r0.Z;
        buffer[o + 3] = origin.X;
        buffer[o + 4] = r1.X;
        buffer[o + 5] = r1.Y;
        buffer[o + 6] = r1.Z;
        buffer[o + 7] = origin.Y;
        buffer[o + 8] = r2.X;
        buffer[o + 9] = r2.Y;
        buffer[o + 10] = r2.Z;
        buffer[o + 11] = origin.Z;
        buffer[o + 12] = color.R;
        buffer[o + 13] = color.G;
        buffer[o + 14] = color.B;
        buffer[o + 15] = color.A;
        buffer[o + 16] = customData.R;
        buffer[o + 17] = customData.G;
        buffer[o + 18] = customData.B;
        buffer[o + 19] = customData.A;
    }

    /// <summary>
    /// LOD0 (0..36m): 11 curved blades per clump, 4 vertical segments per blade,
    /// tapered width, physical 3D V-creased cross-section &amp; normals, UV.y height factor, Godot CW winding.
    /// Shared static mesh across Overworld and Radial Hollow Earth.
    /// </summary>
    public static ArrayMesh BuildGrassLod0ClumpMesh()
    {
        if (_sharedLod0Mesh != null) return _sharedLod0Mesh;

        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);

        const int bladeCount = 11;
        const int segments = 4;

        for (int b = 0; b < bladeCount; b++)
        {
            float bf = (float)b / bladeCount;
            float az = b * GoldenAngleRad + ((b % 3) - 1) * 0.14f;
            GVector3 dir = new(MathF.Cos(az), 0.0f, MathF.Sin(az));
            GVector3 side = new(-dir.Z, 0.0f, dir.X);

            float ringRadius = (b < 3)
                ? 0.03f + b * 0.025f
                : 0.09f + ((b - 3) / 8.0f) * 0.14f;
            GVector3 origin = dir * ringRadius + side * (((b % 2) == 0 ? 1.0f : -1.0f) * 0.025f);

            float hScale = 0.72f + ((b * 37) % 11) * 0.042f;
            float lean = 0.18f + ((b * 53) % 7) * 0.036f;
            float baseHalfWidth = 0.028f + ((b * 19) % 5) * 0.004f;
            float bladePhase = ((b * 73) % 29) / 29.0f;

            float shadeVar = 0.90f + ((b * 41) % 7) * 0.026f;
            GColor tintBase = new(shadeVar, 0.96f + bf * 0.08f, shadeVar * 0.95f, 1.0f);
            GVector2 uv2 = new(bladePhase, hScale);

            for (int s = 0; s < segments; s++)
            {
                float t0 = (float)s / segments;
                float t1 = (float)(s + 1) / segments;

                float w0 = baseHalfWidth * (1.0f - MathF.Pow(t0, 1.35f));
                float w1 = (s == segments - 1) ? 0.0f : baseHalfWidth * (1.0f - MathF.Pow(t1, 1.35f));

                GVector3 c0 = EvaluateBladeCenter(origin, dir, hScale, lean, t0);
                GVector3 c1 = EvaluateBladeCenter(origin, dir, hScale, lean, t1);

                GVector3 tang0 = EvaluateBladeTangent(dir, hScale, lean, t0);
                GVector3 tang1 = EvaluateBladeTangent(dir, hScale, lean, t1);
                GVector3 nBase0 = side.Cross(tang0);
                if (nBase0.LengthSquared() < 1e-6f) nBase0 = GVector3.Up;
                nBase0 = nBase0.Normalized();
                if (nBase0.Y < 0.0f) nBase0 = -nBase0;

                GVector3 nBase1 = side.Cross(tang1);
                if (nBase1.LengthSquared() < 1e-6f) nBase1 = GVector3.Up;
                nBase1 = nBase1.Normalized();
                if (nBase1.Y < 0.0f) nBase1 = -nBase1;

                // Physical 3D V-crease along blade spine
                float creaseDepth0 = w0 * 0.34f;
                float creaseDepth1 = w1 * 0.34f;

                GVector3 l0 = c0 - side * w0 + nBase0 * (creaseDepth0 * 0.5f);
                GVector3 m0 = c0 - nBase0 * (creaseDepth0 * 0.5f);
                GVector3 r0 = c0 + side * w0 + nBase0 * (creaseDepth0 * 0.5f);

                GVector3 nL0 = (nBase0 - side * 0.52f).Normalized();
                GVector3 nM0 = nBase0;
                GVector3 nR0 = (nBase0 + side * 0.52f).Normalized();

                GColor colEdge0 = new(tintBase.R, tintBase.G, tintBase.B, w0);
                GColor colSpine = new(tintBase.R, tintBase.G, tintBase.B, 0.0f);

                if (s == segments - 1)
                {
                    GVector3 nTip = (nBase1 + GVector3.Up * 0.35f).Normalized();
                    EmitTriCwUv2(st, l0, m0, c1, nL0, nM0, nTip, side, colEdge0, colSpine, colSpine,
                        new GVector2(0.0f, t0), new GVector2(0.5f, t0), new GVector2(0.5f, 1.0f), uv2);
                    EmitTriCwUv2(st, m0, r0, c1, nM0, nR0, nTip, side, colSpine, colEdge0, colSpine,
                        new GVector2(0.5f, t0), new GVector2(1.0f, t0), new GVector2(0.5f, 1.0f), uv2);
                }
                else
                {
                    GVector3 l1 = c1 - side * w1 + nBase1 * (creaseDepth1 * 0.5f);
                    GVector3 m1 = c1 - nBase1 * (creaseDepth1 * 0.5f);
                    GVector3 r1 = c1 + side * w1 + nBase1 * (creaseDepth1 * 0.5f);

                    GVector3 nL1 = (nBase1 - side * 0.52f).Normalized();
                    GVector3 nM1 = nBase1;
                    GVector3 nR1 = (nBase1 + side * 0.52f).Normalized();

                    GColor colEdge1 = new(tintBase.R, tintBase.G, tintBase.B, w1);

                    EmitTriCwUv2(st, l0, m0, m1, nL0, nM0, nM1, side, colEdge0, colSpine, colSpine,
                        new GVector2(0.0f, t0), new GVector2(0.5f, t0), new GVector2(0.5f, t1), uv2);
                    EmitTriCwUv2(st, l0, m1, l1, nL0, nM1, nL1, side, colEdge0, colSpine, colEdge1,
                        new GVector2(0.0f, t0), new GVector2(0.5f, t1), new GVector2(0.0f, t1), uv2);

                    EmitTriCwUv2(st, m0, r0, r1, nM0, nR0, nR1, side, colSpine, colEdge0, colEdge1,
                        new GVector2(0.5f, t0), new GVector2(1.0f, t0), new GVector2(1.0f, t1), uv2);
                    EmitTriCwUv2(st, m0, r1, m1, nM0, nR1, nM1, side, colSpine, colEdge1, colSpine,
                        new GVector2(0.5f, t0), new GVector2(1.0f, t1), new GVector2(0.5f, t1), uv2);
                }
            }
        }

        _sharedLod0Mesh = st.Commit();
        return _sharedLod0Mesh;
    }

    /// <summary>
    /// LOD1 (31..92m): 7 curved blades per clump, 2 vertical segments per blade, tapered pointed tips.
    /// Shared static mesh across Overworld and Radial Hollow Earth.
    /// </summary>
    public static ArrayMesh BuildGrassLod1ClumpMesh()
    {
        return _sharedLod1Mesh ??= BuildReducedLodClumpMesh(
            bladeCount: 7,
            baseHalfWidth: 0.048f,
            heightBase: 0.80f,
            heightStep: 0.08f,
            leanBase: 0.22f,
            ringRadius: 0.14f);
    }

    /// <summary>
    /// LOD2 (83..185m): 5 wider/taller curved blades per clump, 2 vertical segments per blade,
    /// extending lush grass fields seamlessly into the far distance.
    /// Shared static mesh across Overworld and Radial Hollow Earth.
    /// </summary>
    public static ArrayMesh BuildGrassLod2ClumpMesh()
    {
        return _sharedLod2Mesh ??= BuildReducedLodClumpMesh(
            bladeCount: 5,
            baseHalfWidth: 0.105f,
            heightBase: 1.08f,
            heightStep: 0.14f,
            leanBase: 0.28f,
            ringRadius: 0.18f);
    }

    private static ArrayMesh BuildReducedLodClumpMesh(
        int bladeCount,
        float baseHalfWidth,
        float heightBase,
        float heightStep,
        float leanBase,
        float ringRadius)
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);

        for (int b = 0; b < bladeCount; b++)
        {
            float az = TwoPi * b / bladeCount + (b % 2) * 0.31f;
            GVector3 dir = new(MathF.Cos(az), 0.0f, MathF.Sin(az));
            GVector3 side = new(-dir.Z, 0.0f, dir.X);
            GVector3 origin = dir * (ringRadius * (0.55f + 0.45f * ((b % 3) / 2.0f)));
            float hScale = heightBase + (b % 3) * heightStep;
            float lean = leanBase + (b % 2) * 0.09f;
            float bladePhase = ((b * 43) % 17) / 17.0f;
            GColor tintBase = new(0.94f + (b % 3) * 0.04f, 0.98f + (b % 2) * 0.05f, 0.94f, 1.0f);
            GVector2 uv2 = new(bladePhase, hScale);

            const float tMid = 0.54f;
            float w0 = baseHalfWidth;
            float w1 = baseHalfWidth * 0.52f;

            GVector3 c0 = EvaluateBladeCenter(origin, dir, hScale, lean, 0.0f);
            GVector3 c1 = EvaluateBladeCenter(origin, dir, hScale, lean, tMid);
            GVector3 tip = EvaluateBladeCenter(origin, dir, hScale, lean, 1.0f);

            GVector3 tang0 = EvaluateBladeTangent(dir, hScale, lean, 0.0f);
            GVector3 tang1 = EvaluateBladeTangent(dir, hScale, lean, tMid);
            GVector3 tangTip = EvaluateBladeTangent(dir, hScale, lean, 1.0f);

            GVector3 n0 = side.Cross(tang0);
            if (n0.LengthSquared() < 1e-6f) n0 = GVector3.Up;
            n0 = n0.Normalized();
            if (n0.Y < 0.0f) n0 = -n0;

            GVector3 n1 = side.Cross(tang1);
            if (n1.LengthSquared() < 1e-6f) n1 = GVector3.Up;
            n1 = n1.Normalized();
            if (n1.Y < 0.0f) n1 = -n1;

            GVector3 nTip = side.Cross(tangTip);
            if (nTip.LengthSquared() < 1e-6f) nTip = GVector3.Up;
            nTip = nTip.Normalized();
            if (nTip.Y < 0.0f) nTip = -nTip;

            GVector3 l0 = c0 - side * w0;
            GVector3 r0 = c0 + side * w0;
            GVector3 l1 = c1 - side * w1;
            GVector3 r1 = c1 + side * w1;

            GVector3 nL0 = (n0 - side * 0.45f).Normalized();
            GVector3 nR0 = (n0 + side * 0.45f).Normalized();
            GVector3 nL1 = (n1 - side * 0.45f).Normalized();
            GVector3 nR1 = (n1 + side * 0.45f).Normalized();

            GColor colEdge0 = new(tintBase.R, tintBase.G, tintBase.B, w0);
            GColor colEdge1 = new(tintBase.R, tintBase.G, tintBase.B, w1);
            GColor colTip = new(tintBase.R, tintBase.G, tintBase.B, 0.0f);

            EmitTriCwUv2(st, l0, l1, r1, nL0, nL1, nR1, side, colEdge0, colEdge1, colEdge1,
                new GVector2(0.0f, 0.0f), new GVector2(0.0f, tMid), new GVector2(1.0f, tMid), uv2);
            EmitTriCwUv2(st, l0, r1, r0, nL0, nR1, nR0, side, colEdge0, colEdge1, colEdge0,
                new GVector2(0.0f, 0.0f), new GVector2(1.0f, tMid), new GVector2(1.0f, 0.0f), uv2);
            EmitTriCwUv2(st, l1, tip, r1, nL1, nTip, nR1, side, colEdge1, colTip, colEdge1,
                new GVector2(0.0f, tMid), new GVector2(0.5f, 1.0f), new GVector2(1.0f, tMid), uv2);
        }

        return st.Commit();
    }

    private static GVector3 EvaluateBladeCenter(GVector3 origin, GVector3 dir, float hScale, float lean, float t)
    {
        float bendCurve = t * MathF.Sqrt(t); // t^1.5 natural graceful arch
        float upArc = MathF.Sin(t * (MathF.PI * 0.485f)) * hScale;
        return origin + dir * (bendCurve * lean) + GVector3.Up * upArc;
    }

    private static GVector3 EvaluateBladeTangent(GVector3 dir, float hScale, float lean, float t)
    {
        float dBend = 1.5f * MathF.Sqrt(MathF.Max(t, 0.001f)) * lean;
        float dUp = (MathF.PI * 0.485f) * MathF.Cos(t * (MathF.PI * 0.485f)) * hScale;
        return (dir * dBend + GVector3.Up * dUp).Normalized();
    }

    private static void EmitTriCwUv2(
        SurfaceTool st,
        GVector3 a, GVector3 b, GVector3 c,
        GVector3 nA, GVector3 nB, GVector3 nC,
        GVector3 side,
        GColor colA, GColor colB, GColor colC,
        GVector2 uvA, GVector2 uvB, GVector2 uvC,
        GVector2 uv2)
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

        Plane tangent = new(side.X, side.Y, side.Z, 1.0f);
        st.SetColor(colA); st.SetNormal(nA.Normalized()); st.SetTangent(tangent); st.SetUV(uvA); st.SetUV2(uv2); st.AddVertex(a);
        st.SetColor(colB); st.SetNormal(nB.Normalized()); st.SetTangent(tangent); st.SetUV(uvB); st.SetUV2(uv2); st.AddVertex(b);
        st.SetColor(colC); st.SetNormal(nC.Normalized()); st.SetTangent(tangent); st.SetUV(uvC); st.SetUV2(uv2); st.AddVertex(c);
    }

    private static Shader? _sharedAaaGrassShader;

    /// <summary>
    /// Creates a Ghost of Tsushima + Horizon Forbidden West hybrid grass ShaderMaterial
    /// with 2D/3D gradient FBM wind, tangent-integrated arc-length-preserving curvature (h^1.55),
    /// player/velocity-wake/mount/actor touch-bending, screen-space pixel-width inflation,
    /// distance normal flattening, root AO (0.38 -> 1.0), and shadow-aware BACKLIGHT SSS.
    /// </summary>
    public static ShaderMaterial CreateAaaGrassShaderMaterial(
        bool isRadial,
        GVector3 sphereCenter,
        float ringMinDist,
        float ringMaxDist,
        float ringFadeIn,
        float ringFadeOut)
    {
        _sharedAaaGrassShader ??= new Shader
        {
            Code = """
                shader_type spatial;
                render_mode cull_disabled, diffuse_burley, specular_schlick_ggx;

                uniform float u_is_radial = 0.0;
                uniform vec3 u_sphere_center = vec3(0.0);
                uniform float u_sim_time = 0.0;
                uniform vec2 u_wind_dir = vec2(0.85, 0.52);
                uniform float u_wind_strength = 1.0;
                uniform vec3 u_player_pos = vec3(0.0, -100000.0, 0.0);
                uniform vec3 u_player_vel = vec3(0.0);
                uniform vec3 u_mount_pos = vec3(0.0, -100000.0, 0.0);
                uniform float u_mount_radius = 1.65;
                uniform vec3 u_actor_pos_2 = vec3(0.0, -100000.0, 0.0);
                uniform float u_ring_min_dist = 0.0;
                uniform float u_ring_max_dist = 36.0;
                uniform float u_ring_fade_in = 0.0;
                uniform float u_ring_fade_out = 5.0;
                uniform vec3 u_sun_dir = vec3(0.40, 0.84, 0.36);

                varying vec2 v_uv;
                varying vec4 v_inst;
                varying vec3 v_world_pos;
                varying vec3 v_world_n;
                varying vec3 v_up_dir;
                varying vec3 v_tang_view;
                varying vec3 v_bitang_view;
                varying float v_gust_sheen;

                vec2 hash22(vec2 p) {
                    vec3 p3 = fract(vec3(p.xyx) * vec3(0.1031, 0.1030, 0.0973));
                    p3 += dot(p3, p3.yzx + 33.33);
                    return fract((p3.xx + p3.yz) * p3.zy) * 2.0 - 1.0;
                }

                float gnoise2(vec2 p) {
                    vec2 i = floor(p);
                    vec2 f = fract(p);
                    vec2 u = f * f * (3.0 - 2.0 * f);
                    float a = dot(hash22(i + vec2(0.0, 0.0)), f - vec2(0.0, 0.0));
                    float b = dot(hash22(i + vec2(1.0, 0.0)), f - vec2(1.0, 0.0));
                    float c = dot(hash22(i + vec2(0.0, 1.0)), f - vec2(0.0, 1.0));
                    float d = dot(hash22(i + vec2(1.0, 1.0)), f - vec2(1.0, 1.0));
                    return mix(mix(a, b, u.x), mix(c, d, u.x), u.y) * 0.7071 + 0.5;
                }

                float fbm2_wind(vec2 p) {
                    float v = 0.0;
                    float a = 0.55;
                    mat2 rot = mat2(vec2(0.80, 0.60), vec2(-0.60, 0.80));
                    for (int i = 0; i < 3; i++) {
                        v += a * gnoise2(p);
                        p = rot * p * 2.07 + vec2(17.3, 9.7);
                        a *= 0.50;
                    }
                    return clamp(v, 0.0, 1.0);
                }

                vec3 hash33(vec3 p) {
                    p = fract(p * vec3(0.1031, 0.1030, 0.0973));
                    p += dot(p, p.yxz + 33.33);
                    return fract((p.xxy + p.yxx) * p.zyx) * 2.0 - 1.0;
                }

                float gnoise3(vec3 p) {
                    vec3 i = floor(p);
                    vec3 f = fract(p);
                    vec3 u = f * f * (3.0 - 2.0 * f);
                    float n000 = dot(hash33(i + vec3(0.0, 0.0, 0.0)), f - vec3(0.0, 0.0, 0.0));
                    float n100 = dot(hash33(i + vec3(1.0, 0.0, 0.0)), f - vec3(1.0, 0.0, 0.0));
                    float n010 = dot(hash33(i + vec3(0.0, 1.0, 0.0)), f - vec3(0.0, 1.0, 0.0));
                    float n110 = dot(hash33(i + vec3(1.0, 1.0, 0.0)), f - vec3(1.0, 1.0, 0.0));
                    float n001 = dot(hash33(i + vec3(0.0, 0.0, 1.0)), f - vec3(0.0, 0.0, 1.0));
                    float n101 = dot(hash33(i + vec3(1.0, 0.0, 1.0)), f - vec3(1.0, 0.0, 1.0));
                    float n011 = dot(hash33(i + vec3(0.0, 1.0, 1.0)), f - vec3(0.0, 1.0, 1.0));
                    float n111 = dot(hash33(i + vec3(1.0, 1.0, 1.0)), f - vec3(1.0, 1.0, 1.0));
                    float nx00 = mix(n000, n100, u.x);
                    float nx10 = mix(n010, n110, u.x);
                    float nx01 = mix(n001, n101, u.x);
                    float nx11 = mix(n011, n111, u.x);
                    return mix(mix(nx00, nx10, u.y), mix(nx01, nx11, u.y), u.z) * 0.65 + 0.5;
                }

                float fbm3_wind(vec3 p) {
                    float v = 0.0;
                    float a = 0.62;
                    for (int i = 0; i < 2; i++) {
                        v += a * gnoise3(p);
                        p = p * 2.09 + vec3(13.7, 7.1, 19.3);
                        a *= 0.45;
                    }
                    return clamp(v, 0.0, 1.0);
                }

                vec3 compute_actor_push(vec3 wroot, vec3 actor_pos, vec3 up_dir, float radius, float vert_tol, float strength, vec3 fallback_dir) {
                    vec3 d = wroot - actor_pos;
                    float dv = abs(dot(d, up_dir));
                    vec3 dt = d - up_dir * dot(d, up_dir);
                    float dh = length(dt);
                    float touch = (1.0 - smoothstep(radius * 0.14, radius, dh)) * (1.0 - smoothstep(vert_tol * 0.55, vert_tol, dv));
                    return (dh > 1e-4 ? dt / dh : fallback_dir) * (touch * strength);
                }

                void vertex() {
                    v_uv = UV;
                    v_inst = INSTANCE_CUSTOM;

                    vec3 wroot = MODEL_MATRIX[3].xyz;
                    vec3 up_dir = (u_is_radial > 0.5)
                        ? normalize(u_sphere_center - wroot)
                        : vec3(0.0, 1.0, 0.0);

                    vec3 cam_world = INV_VIEW_MATRIX[3].xyz;
                    float cam_dist = length(wroot - cam_world);
                    float fade_in = (u_ring_fade_in > 0.001)
                        ? smoothstep(u_ring_min_dist, u_ring_min_dist + u_ring_fade_in, cam_dist)
                        : 1.0;
                    float fade_out = 1.0 - smoothstep(max(0.0, u_ring_max_dist - u_ring_fade_out), u_ring_max_dist, cam_dist);
                    float ring_scale = clamp(fade_in * fade_out, 0.0, 1.0);

                    if (ring_scale <= 0.001) {
                        VERTEX = vec3(0.0);
                        v_world_pos = wroot;
                        v_world_n = up_dir;
                        v_up_dir = up_dir;
                        v_tang_view = vec3(1.0, 0.0, 0.0);
                        v_bitang_view = vec3(0.0, 0.0, 1.0);
                        v_gust_sheen = 0.0;
                    } else {
                        vec3 world_t = normalize((MODEL_MATRIX * vec4(TANGENT, 0.0)).xyz);
                        vec3 world_n = normalize((MODEL_MATRIX * vec4(NORMAL, 0.0)).xyz);

                        // Minimum screen-space pixel-width inflation with distance fade to eliminate sub-pixel shimmering
                        float edge_sign = (UV.x - 0.5) * 2.0;
                        float inst_w_scale = length(MODEL_MATRIX[0].xyz);
                        float world_half_w = COLOR.a * inst_w_scale;
                        float min_half_w = cam_dist * 0.0014;
                        float infl_fade = 1.0 - smoothstep(140.0, 185.0, cam_dist);
                        float extra_w = (COLOR.a > 1e-5) ? max(0.0, min_half_w - world_half_w) * ring_scale * infl_fade : 0.0;

                        vec3 wpos_rest = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
                        vec3 rel = (wpos_rest - wroot) * ring_scale + world_t * (edge_sign * extra_w);

                        vec3 raw_wind = vec3(u_wind_dir.x, 0.0, u_wind_dir.y);
                        vec3 wind_tan = raw_wind - up_dir * dot(raw_wind, up_dir);
                        if (dot(wind_tan, wind_tan) < 1e-5) {
                            wind_tan = cross(up_dir, vec3(0.37, 0.81, -0.45));
                        }
                        vec3 wind_dir = normalize(wind_tan);
                        vec3 cross_wind = normalize(cross(up_dir, wind_dir));

                        float h = clamp(UV.y, 0.0, 1.0);

                        // 2D/3D Gradient FBM wind field (zero periodic trig stripes)
                        float macro_wave;
                        float swirl_cross;
                        if (u_is_radial > 0.5) {
                            vec3 rel_s = wroot - u_sphere_center;
                            vec3 adv_s = rel_s * 0.052 - wind_dir * (u_sim_time * 0.58);
                            macro_wave = fbm3_wind(adv_s);
                            swirl_cross = gnoise3(rel_s * 0.14 - cross_wind * (u_sim_time * 0.42) + vec3(7.1)) * 2.0 - 1.0;
                        } else {
                            vec2 adv_uv = wroot.xz * 0.052 - u_wind_dir * (u_sim_time * 0.58);
                            macro_wave = fbm2_wind(adv_uv);
                            swirl_cross = gnoise2(wroot.xz * 0.15 - vec2(-u_wind_dir.y, u_wind_dir.x) * (u_sim_time * 0.42) + vec2(11.3, 5.7)) * 2.0 - 1.0;
                        }
                        float flutter = sin(u_sim_time * 5.6 + UV2.x * 6.28318 + v_inst.g * 6.28318 + h * 3.1) * (0.06 + 0.10 * h);

                        float w_amp = mix(0.28, 0.44, v_inst.r) * u_wind_strength;
                        vec3 wind_push = wind_dir * ((0.14 + 0.72 * macro_wave) * w_amp + flutter * u_wind_strength * 0.40)
                                       + cross_wind * (swirl_cross * 0.24 * w_amp);

                        // Touch-bending: Hero + Velocity Wake + Giant Crab/Mount + Secondary Actor
                        vec3 push_p = compute_actor_push(wroot, u_player_pos, up_dir, 1.65, 2.50, 1.35, wind_dir);
                        vec3 vel_t = u_player_vel - up_dir * dot(u_player_vel, up_dir);
                        float p_speed = length(vel_t);
                        if (p_speed > 0.25) {
                            vec3 vel_dir = vel_t / p_speed;
                            vec3 wake_center = u_player_pos - vel_dir * clamp(p_speed * 0.22, 0.15, 1.75);
                            vec3 wake_push = compute_actor_push(wroot, wake_center, up_dir, 1.45, 2.30, clamp(p_speed * 0.16, 0.12, 0.90), vel_dir);
                            push_p += wake_push + vel_dir * (length(push_p) * clamp(p_speed * 0.08, 0.0, 0.35));
                        }

                        float m_rad = max(0.85, u_mount_radius);
                        vec3 push_m = compute_actor_push(wroot, u_mount_pos, up_dir, m_rad, m_rad * 1.45, 1.48, wind_dir);
                        vec3 push_a2 = compute_actor_push(wroot, u_actor_pos_2, up_dir, 1.35, 2.30, 1.25, wind_dir);

                        vec3 bend_vec = wind_push + push_p + push_m + push_a2;
                        float bend_mag = length(bend_vec);

                        // Tangent-integrated arc-length-preserving curve evaluation (h^1.55)
                        // Vertical height compresses cleanly as horizontal bend increases; roots stay planted.
                        float blade_h = max(dot(rel, up_dir), 0.0);
                        if (bend_mag > 1e-5 && blade_h > 1e-5) {
                            vec3 bend_dir = bend_vec / bend_mag;
                            float theta_max = clamp(bend_mag, 0.0, 1.38);

                            float ds = blade_h / 3.0;
                            vec3 disp = vec3(0.0);
                            for (int q = 0; q < 3; q++) {
                                float uq = h * ((float(q) + 0.5) / 3.0);
                                float aq = theta_max * pow(max(uq, 0.0001), 1.55);
                                disp += (bend_dir * sin(aq) - up_dir * (1.0 - cos(aq))) * ds;
                            }
                            rel += disp;

                            vec3 k_raw = cross(up_dir, bend_dir);
                            float k_len = length(k_raw);
                            if (k_len > 1e-5) {
                                vec3 k = k_raw / k_len;
                                float a_tip = theta_max * pow(max(h, 0.0001), 1.55);
                                float ca = cos(a_tip);
                                float sa = sin(a_tip);
                                world_n = normalize(world_n * ca + cross(k, world_n) * sa + k * dot(k, world_n) * (1.0 - ca));
                                world_t = normalize(world_t * ca + cross(k, world_t) * sa + k * dot(k, world_t) * (1.0 - ca));
                            }
                        }

                        vec3 wpos = wroot + rel;
                        VERTEX = (inverse(MODEL_MATRIX) * vec4(wpos, 1.0)).xyz;
                        v_world_pos = wpos;
                        v_world_n = world_n;
                        v_up_dir = up_dir;
                        v_gust_sheen = macro_wave;
                        v_tang_view = normalize((VIEW_MATRIX * vec4(world_t, 0.0)).xyz);
                        v_bitang_view = normalize((VIEW_MATRIX * vec4(cross(world_n, world_t), 0.0)).xyz);
                    }
                }

                void fragment() {
                    float t = clamp(v_uv.y, 0.0, 1.0);
                    float cam_dist = length(v_world_pos - CAMERA_POSITION_WORLD);
                    float dist_flat = smoothstep(22.0, 95.0, cam_dist);

                    // V-creased blade normal + subtle procedural longitudinal rib bump, smoothed at distance
                    float crease = (v_uv.x - 0.5) * 2.0;
                    float rib_bump = cos(v_uv.x * 25.1327) * 0.035 + cos(v_uv.y * 34.0) * 0.04;
                    vec3 base_n = normalize((VIEW_MATRIX * vec4(normalize(v_world_n), 0.0)).xyz);
                    vec3 n_pert = normalize(base_n
                        + normalize(v_tang_view) * (crease * 0.34 * (1.0 - dist_flat * 0.85))
                        + normalize(v_bitang_view) * (rib_bump * (1.0 - dist_flat)));
                    n_pert = FRONT_FACING ? n_pert : -n_pert;
                    vec3 up_view = normalize((VIEW_MATRIX * vec4(normalize(v_up_dir), 0.0)).xyz);
                    NORMAL = normalize(mix(n_pert, up_view, dist_flat * 0.84));

                    float fwidth_n = length(fwidth(NORMAL));
                    float fwidth_p = length(fwidth(v_world_pos));
                    float aa_dist = clamp(max(dist_flat, smoothstep(0.18, 1.65, fwidth_p)), 0.0, 1.0);

                    // Root AO (0.38 base -> 1.0 tip) + Hue-shifted painterly grass ramp
                    float root_ao = mix(0.38, 1.0, smoothstep(0.0, 0.78, t));
                    vec3 em_base = COLOR.rgb * vec3(0.42, 0.56, 0.30);
                    vec3 em_tip  = COLOR.rgb * vec3(1.16, 1.36, 0.58) + vec3(0.03, 0.06, 0.01);
                    vec3 wheat_base = COLOR.rgb * vec3(0.55, 0.44, 0.22);
                    vec3 wheat_tip  = vec3(0.92, 0.80, 0.44);

                    vec3 lush_col = mix(em_base, em_tip, smoothstep(0.08, 0.92, t));
                    vec3 dry_col  = mix(wheat_base, wheat_tip, smoothstep(0.14, 0.88, t));
                    vec3 blade_col = mix(lush_col, dry_col, clamp(v_inst.r, 0.0, 1.0));
                    blade_col *= mix(vec3(0.92, 1.02, 0.94), vec3(1.08, 1.02, 0.86), v_inst.b);

                    float gust_bright = 1.0 + (v_gust_sheen - 0.5) * 0.16 * t * (1.0 - aa_dist * 0.5);

                    // Strictly shadow-aware PBR shading (zero fake EMISSION, zero unshadowed ALBEDO sheen)
                    ALBEDO = blade_col * root_ao * gust_bright;
                    AO = root_ao;
                    BACKLIGHT = blade_col * mix(0.82, 0.36, aa_dist) * (0.42 + 0.58 * t);
                    float base_rough = mix(mix(0.56, 0.24, smoothstep(0.25, 0.95, t)), 0.78, aa_dist);
                    ROUGHNESS = clamp(max(base_rough, fwidth_n * 0.65 + aa_dist * 0.32), 0.24, 0.94);
                    SPECULAR = mix(0.52, 0.18, aa_dist) * (1.0 - clamp(fwidth_n * 0.95, 0.0, 0.75));
                }
                """
        };

        var mat = new ShaderMaterial { Shader = _sharedAaaGrassShader };
        mat.SetShaderParameter(UniformIsRadial, isRadial ? 1.0f : 0.0f);
        mat.SetShaderParameter(UniformSphereCenter, sphereCenter);
        mat.SetShaderParameter(UniformRingMinDist, ringMinDist);
        mat.SetShaderParameter(UniformRingMaxDist, ringMaxDist);
        mat.SetShaderParameter(UniformRingFadeIn, ringFadeIn);
        mat.SetShaderParameter(UniformRingFadeOut, ringFadeOut);
        mat.SetShaderParameter(UniformWindDir, new GVector2(0.85f, 0.52f));
        mat.SetShaderParameter(UniformWindStrength, 1.0f);
        mat.SetShaderParameter(UniformPlayerPos, new GVector3(0.0f, -100000.0f, 0.0f));
        mat.SetShaderParameter(UniformPlayerVel, GVector3.Zero);
        mat.SetShaderParameter(UniformMountPos, new GVector3(0.0f, -100000.0f, 0.0f));
        mat.SetShaderParameter(UniformMountRadius, 1.65f);
        mat.SetShaderParameter(UniformActorPos2, new GVector3(0.0f, -100000.0f, 0.0f));
        mat.SetShaderParameter(UniformSunDir, new GVector3(0.40f, 0.84f, 0.36f));
        return mat;
    }
}
