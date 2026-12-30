using System;
using Godot;
using Chimera.Core.Physics;
using GColor = Godot.Color;
using GVector2 = Godot.Vector2;
using GVector3 = Godot.Vector3;

namespace Chimera.Presentation.Godot.World;

public partial class MainWorld
{
    private void EnsureObsidianMonolithVisualRoot()
    {
        if (_obsidianMonolithRoot == null)
        {
            _obsidianMonolithRoot = new Node3D { Name = "ObsidianTuningMonolithsRoot" };
            AddChild(_obsidianMonolithRoot);
        }

        _monolithBasePlinthMesh ??= BuildObsidianBasePlinthArrayMesh();
        _monolithFlutedTineMesh ??= BuildFlutedObsidianTineArrayMesh(height: 2.88f, baseRadius: 0.19f, flutes: 6);
        _monolithBronzeMalletMesh ??= BuildBronzeMalletArmArrayMesh(haftLength: 0.82f, headRadius: 0.12f);
        _monolithWaveHaloMesh ??= BuildStandingWaveHaloArrayMesh(radius: 0.85f, thickness: 0.045f, segments: 18);
        _monolithOreVeinBeaconMesh ??= BuildOreVeinShimmerMarkerArrayMesh(radius: 0.45f);
        _monolithChorusArcMesh ??= BuildRuneChorusArcArrayMesh(segments: 10);
    }

    private void EnsureObsidianMonolithVisual(int idx)
    {
        if (_monolithRoots[idx] != null) return;

        var root = new Node3D { Name = $"ObsidianTuningMonolith_{idx}" };
        _obsidianMonolithRoot!.AddChild(root);

        ShaderMaterial obsidianMat = CreateFlutedVolcanicGlassMaterial();
        _monolithObsidianMaterials[idx] = obsidianMat;

        ShaderMaterial bronzeMat = CreateCastBronzeMalletMaterial();
        _monolithBronzeMaterials[idx] = bronzeMat;

        ShaderMaterial haloMat = CreateStandingWaveChorusMaterial();
        _monolithWaveHaloMaterials[idx] = haloMat;

        var plinth = new MeshInstance3D
        {
            Name = "CarvedBasaltPlinth",
            Mesh = _monolithBasePlinthMesh,
            MaterialOverride = obsidianMat,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.On
        };
        root.AddChild(plinth);

        var leftTine = new MeshInstance3D
        {
            Name = "FlutedObsidianTineLeft",
            Mesh = _monolithFlutedTineMesh,
            MaterialOverride = obsidianMat,
            Position = new GVector3(-0.22f, 0.52f, 0.0f),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.On
        };
        root.AddChild(leftTine);

        var rightTine = new MeshInstance3D
        {
            Name = "FlutedObsidianTineRight",
            Mesh = _monolithFlutedTineMesh,
            MaterialOverride = obsidianMat,
            Position = new GVector3(0.22f, 0.52f, 0.0f),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.On
        };
        root.AddChild(rightTine);

        var malletPivot = new Node3D
        {
            Name = "BronzeMalletPivot",
            Position = new GVector3(0.54f, 0.95f, 0.28f)
        };
        root.AddChild(malletPivot);

        var malletArm = new MeshInstance3D
        {
            Name = "BronzeMalletStriker",
            Mesh = _monolithBronzeMalletMesh,
            MaterialOverride = bronzeMat,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.On
        };
        malletPivot.AddChild(malletArm);

        var waveHalo = new MeshInstance3D
        {
            Name = "StandingCavernWaveHalo",
            Mesh = _monolithWaveHaloMesh,
            MaterialOverride = haloMat,
            Position = new GVector3(0.0f, 2.20f, 0.0f),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.On
        };
        root.AddChild(waveHalo);

        var label = new Label3D
        {
            Position = new GVector3(0.0f, 4.75f, 0.0f),
            Billboard = BaseMaterial3D.BillboardModeEnum.Enabled,
            FontSize = 21,
            OutlineSize = 4,
            Modulate = new GColor(0.84f, 0.78f, 1.00f)
        };
        root.AddChild(label);

        _monolithRoots[idx] = root;
        _monolithPlinths[idx] = plinth;
        _monolithLeftTines[idx] = leftTine;
        _monolithRightTines[idx] = rightTine;
        _monolithMalletPivots[idx] = malletPivot;
        _monolithMalletArms[idx] = malletArm;
        _monolithWaveHalos[idx] = waveHalo;
        _monolithLabels[idx] = label;
    }

    private void EnsureObsidianOreVeinVisual(int veinIdx)
    {
        if (_monolithOreBeacons[veinIdx] != null) return;

        ShaderMaterial oreMat = CreateStandingWaveChorusMaterial();
        _monolithOreMaterials[veinIdx] = oreMat;

        var beacon = new MeshInstance3D
        {
            Name = $"OreVeinResonanceBeacon_{veinIdx}",
            Mesh = _monolithOreVeinBeaconMesh,
            MaterialOverride = oreMat,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.On
        };
        _obsidianMonolithRoot!.AddChild(beacon);
        _monolithOreBeacons[veinIdx] = beacon;
    }

    private void EnsureObsidianChorusLinkVisual(int linkIdx)
    {
        if (_monolithChorusArcs[linkIdx] != null) return;

        ShaderMaterial arcMat = CreateStandingWaveChorusMaterial();
        _monolithChorusMaterials[linkIdx] = arcMat;

        var arcMesh = new MeshInstance3D
        {
            Name = $"RuneSpireChorusLink_{linkIdx}",
            Mesh = _monolithChorusArcMesh,
            MaterialOverride = arcMat,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.On
        };
        _obsidianMonolithRoot!.AddChild(arcMesh);
        _monolithChorusArcs[linkIdx] = arcMesh;
    }

    // =========================================================================
    // Procedural Bump-Mapped Shaders (Law IV cull_back + Law X Hue-Shifted Ramps)
    // =========================================================================

    private static ShaderMaterial CreateFlutedVolcanicGlassMaterial()
    {
        return new ShaderMaterial
        {
            Shader = new Shader
            {
                Code = """
                    shader_type spatial;
                    render_mode depth_draw_opaque, cull_back, diffuse_burley;
                    uniform float u_wave_amp01 = 0.0;
                    uniform float u_overtone_ratio = 1.0;
                    uniform float u_q_factor01 = 0.65;
                    uniform vec4 u_rune_tint : source_color = vec4(0.72, 0.58, 1.0, 1.0);
                    uniform float u_sim_time = 0.0;

                    varying vec2 v_uv;
                    varying vec3 v_local_pos;
                    varying vec3 v_tang_view;
                    varying vec3 v_bitang_view;

                    float obsidian_flute_h(vec3 p, vec2 uv) {
                        float conchoidal_ripple = 0.36 * sin(p.y * 18.0 + cos(p.x * 16.0) * 1.4) * cos(p.z * 14.0);
                        float longitudinal_flute = 0.30 * sin(uv.x * 37.699);
                        float vitreous_grain = 0.16 * sin(p.x * 62.0) * cos(p.y * 58.0) * sin(p.z * 60.0);
                        float rune_belt = exp(-abs(fract(p.y * 1.35) - 0.5) * 18.0) * (0.5 + 0.5 * cos(uv.x * 18.849));
                        return conchoidal_ripple + longitudinal_flute + vitreous_grain + rune_belt * 0.28;
                    }

                    void vertex() {
                        v_uv = UV;
                        v_local_pos = VERTEX;
                        vec3 n = normalize(NORMAL);
                        vec3 up_r = abs(n.y) < 0.92 ? vec3(0.0, 1.0, 0.0) : vec3(1.0, 0.0, 0.0);
                        vec3 tang = normalize(cross(up_r, n));
                        v_tang_view = normalize((MODELVIEW_MATRIX * vec4(tang, 0.0)).xyz);
                        v_bitang_view = normalize((MODELVIEW_MATRIX * vec4(cross(n, tang), 0.0)).xyz);
                    }

                    void fragment() {
                        float h0 = obsidian_flute_h(v_local_pos, v_uv);
                        float hx = obsidian_flute_h(v_local_pos + vec3(0.005, 0.0, 0.0), v_uv + vec2(0.005, 0.0));
                        float hy = obsidian_flute_h(v_local_pos + vec3(0.0, 0.005, 0.0), v_uv + vec2(0.0, 0.005));
                        NORMAL = normalize(NORMAL - normalize(v_tang_view) * ((hx - h0) * 4.8)
                                                  - normalize(v_bitang_view) * ((hy - h0) * 4.8));

                        // Hue-shifted volcanic glass ramp: deep obsidian-indigo shadow -> cool amethyst-slate edge sheen
                        vec3 abyss_indigo = vec3(0.035, 0.032, 0.075);
                        vec3 glass_slate = vec3(0.18, 0.16, 0.29);
                        vec3 ridge_sheen = vec3(0.38, 0.34, 0.56);
                        float t = smoothstep(-0.35, 0.75, h0);
                        vec3 glass_col = mix(abyss_indigo, glass_slate, t);
                        glass_col = mix(glass_col, ridge_sheen, smoothstep(0.55, 0.95, h0) * 0.65);

                        float nodal_band = pow(0.5 + 0.5 * sin(v_local_pos.y * 5.2 * u_overtone_ratio - u_sim_time * 4.5), 4.0);
                        float rune_seam = exp(-abs(fract(v_local_pos.y * 1.35) - 0.5) * 18.0);
                        float pulse = 0.25 + 0.75 * u_wave_amp01;

                        ALBEDO = glass_col;
                        METALLIC = 0.22;
                        ROUGHNESS = mix(0.28, 0.10, t) - (0.04 * u_q_factor01);
                        SPECULAR = 0.82;
                        EMISSION = u_rune_tint.rgb * (u_wave_amp01 * (0.35 + 1.45 * nodal_band + 0.85 * rune_seam) * pulse);
                    }
                    """
            }
        };
    }

    private static ShaderMaterial CreateCastBronzeMalletMaterial()
    {
        return new ShaderMaterial
        {
            Shader = new Shader
            {
                Code = """
                    shader_type spatial;
                    render_mode depth_draw_opaque, cull_back, diffuse_burley;
                    uniform float u_strike_glow01 = 0.0;
                    uniform float u_wave_amp01 = 0.0;
                    uniform vec4 u_rune_tint : source_color = vec4(1.0, 0.76, 0.32, 1.0);

                    varying vec3 v_local_pos;
                    varying vec3 v_tang_view;
                    varying vec3 v_bitang_view;

                    float hammered_bronze_h(vec3 p) {
                        float dimple = 0.40 * sin(p.x * 38.0) * cos(p.y * 42.0) * sin(p.z * 36.0);
                        float lathe_ring = 0.25 * cos(p.y * 24.0);
                        return dimple + lathe_ring;
                    }

                    void vertex() {
                        v_local_pos = VERTEX;
                        vec3 n = normalize(NORMAL);
                        vec3 up_r = abs(n.y) < 0.92 ? vec3(0.0, 1.0, 0.0) : vec3(1.0, 0.0, 0.0);
                        vec3 tang = normalize(cross(up_r, n));
                        v_tang_view = normalize((MODELVIEW_MATRIX * vec4(tang, 0.0)).xyz);
                        v_bitang_view = normalize((MODELVIEW_MATRIX * vec4(cross(n, tang), 0.0)).xyz);
                    }

                    void fragment() {
                        float h0 = hammered_bronze_h(v_local_pos);
                        float hx = hammered_bronze_h(v_local_pos + vec3(0.005, 0.0, 0.0));
                        float hy = hammered_bronze_h(v_local_pos + vec3(0.0, 0.005, 0.0));
                        NORMAL = normalize(NORMAL - normalize(v_tang_view) * ((hx - h0) * 3.8)
                                                  - normalize(v_bitang_view) * ((hy - h0) * 3.8));

                        // Hue-shifted dwarven bronze: oxidized verdigris-umber shadow -> warm burnished gold-bronze highlight
                        vec3 shadow_bronze = vec3(0.18, 0.14, 0.09);
                        vec3 sunlit_bronze = vec3(0.84, 0.58, 0.26);
                        float m = smoothstep(-0.35, 0.65, h0);
                        ALBEDO = mix(shadow_bronze, sunlit_bronze, m);
                        METALLIC = 0.85;
                        ROUGHNESS = mix(0.42, 0.22, m);
                        EMISSION = u_rune_tint.rgb * ((u_strike_glow01 * 0.95) + (u_wave_amp01 * 0.15));
                    }
                    """
            }
        };
    }

    private static ShaderMaterial CreateStandingWaveChorusMaterial()
    {
        return new ShaderMaterial
        {
            Shader = new Shader
            {
                Code = """
                    shader_type spatial;
                    render_mode depth_draw_opaque, cull_back, diffuse_burley;
                    uniform float u_wave_amp01 = 0.5;
                    uniform float u_clarity = 0.85;
                    uniform vec4 u_halo_tint : source_color = vec4(0.72, 0.58, 1.0, 1.0);
                    uniform float u_sim_time = 0.0;

                    varying vec2 v_uv;
                    varying vec3 v_local_pos;
                    varying vec3 v_tang_view;
                    varying vec3 v_bitang_view;

                    float harmonic_ripple_h(vec3 p, vec2 uv) {
                        float wave_a = 0.45 * sin(uv.x * 25.132 - u_sim_time * 5.0);
                        float wave_b = 0.35 * cos(uv.y * 18.849 + u_sim_time * 3.2);
                        float fine = 0.20 * sin(p.x * 40.0 + p.z * 36.0);
                        return wave_a + wave_b + fine;
                    }

                    void vertex() {
                        v_uv = UV;
                        v_local_pos = VERTEX;
                        vec3 n = normalize(NORMAL);
                        vec3 up_r = abs(n.y) < 0.92 ? vec3(0.0, 1.0, 0.0) : vec3(1.0, 0.0, 0.0);
                        vec3 tang = normalize(cross(up_r, n));
                        v_tang_view = normalize((MODELVIEW_MATRIX * vec4(tang, 0.0)).xyz);
                        v_bitang_view = normalize((MODELVIEW_MATRIX * vec4(cross(n, tang), 0.0)).xyz);
                    }

                    void fragment() {
                        float h0 = harmonic_ripple_h(v_local_pos, v_uv);
                        float hx = harmonic_ripple_h(v_local_pos + vec3(0.005, 0.0, 0.0), v_uv + vec2(0.005, 0.0));
                        float hy = harmonic_ripple_h(v_local_pos + vec3(0.0, 0.005, 0.0), v_uv + vec2(0.0, 0.005));
                        NORMAL = normalize(NORMAL - normalize(v_tang_view) * ((hx - h0) * 3.4)
                                                  - normalize(v_bitang_view) * ((hy - h0) * 3.4));

                        float crest = 0.55 + 0.45 * sin(v_uv.y * 25.132 - u_sim_time * 6.5);
                        ALBEDO = mix(u_halo_tint.rgb * 0.40, u_halo_tint.rgb, crest);
                        METALLIC = 0.30;
                        ROUGHNESS = 0.16;
                        EMISSION = u_halo_tint.rgb * ((0.55 + 1.35 * u_wave_amp01) * u_clarity * crest);
                    }
                    """
            }
        };
    }

    // =========================================================================
    // Strict CW-Wound Procedural ArrayMesh Builders (Law IV)
    // =========================================================================

    private static ArrayMesh BuildObsidianBasePlinthArrayMesh()
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);

        // Stepped octagonal dwarven plinth + acoustic saddle yoke joining the two fluted tines
        AddObsidianCwOctagonalPrism(st, GVector3.Zero, 0.72f, 0.66f, 0.28f);
        AddObsidianCwOctagonalPrism(st, new GVector3(0.0f, 0.28f, 0.0f), 0.58f, 0.46f, 0.26f);
        AddObsidianMonolithCwBox(st, new GVector3(-0.34f, 0.42f, -0.18f), new GVector3(0.34f, 0.62f, 0.18f));

        return st.Commit();
    }

    private static ArrayMesh BuildFlutedObsidianTineArrayMesh(float height, float baseRadius, int flutes)
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);

        int radialSteps = Math.Max(12, flutes * 4);
        const int heightBands = 6;
        float spireStartY = height * 0.84f;

        for (int b = 0; b < heightBands; b++)
        {
            float t0 = b / (float)heightBands;
            float t1 = (b + 1) / (float)heightBands;
            float y0 = t0 * spireStartY;
            float y1 = t1 * spireStartY;
            float taper0 = 1.0f - (0.18f * t0);
            float taper1 = 1.0f - (0.18f * t1);

            for (int i = 0; i < radialSteps; i++)
            {
                float u0 = i / (float)radialSteps;
                float u1 = (i + 1) / (float)radialSteps;
                float a0 = u0 * MathF.Tau;
                float a1 = u1 * MathF.Tau;
                float mid = (a0 + a1) * 0.5f;

                // Concave longitudinal flutes carved into volcanic glass
                float flute0 = 1.0f - (0.18f * MathF.Max(0.0f, MathF.Cos(a0 * flutes)));
                float flute1 = 1.0f - (0.18f * MathF.Max(0.0f, MathF.Cos(a1 * flutes)));

                float r0a = baseRadius * taper0 * flute0;
                float r0b = baseRadius * taper0 * flute1;
                float r1a = baseRadius * taper1 * flute0;
                float r1b = baseRadius * taper1 * flute1;

                var v0 = new GVector3(MathF.Cos(a0) * r0a, y0, MathF.Sin(a0) * r0a);
                var v1 = new GVector3(MathF.Cos(a1) * r0b, y0, MathF.Sin(a1) * r0b);
                var v2 = new GVector3(MathF.Cos(a1) * r1b, y1, MathF.Sin(a1) * r1b);
                var v3 = new GVector3(MathF.Cos(a0) * r1a, y1, MathF.Sin(a0) * r1a);
                var outward = new GVector3(MathF.Cos(mid), 0.06f, MathF.Sin(mid)).Normalized();

                AddObsidianMonolithCwQuad(
                    st,
                    v0, new GVector2(u0, t0),
                    v1, new GVector2(u1, t0),
                    v2, new GVector2(u1, t1),
                    v3, new GVector2(u0, t1),
                    outward);
            }
        }

        // Chiseled crystalline spear crown at top of fluted tine
        var apex = new GVector3(0.0f, height, 0.0f);
        float topTaper = 0.82f;
        for (int i = 0; i < radialSteps; i++)
        {
            float u0 = i / (float)radialSteps;
            float u1 = (i + 1) / (float)radialSteps;
            float a0 = u0 * MathF.Tau;
            float a1 = u1 * MathF.Tau;
            float mid = (a0 + a1) * 0.5f;

            float flute0 = 1.0f - (0.18f * MathF.Max(0.0f, MathF.Cos(a0 * flutes)));
            float flute1 = 1.0f - (0.18f * MathF.Max(0.0f, MathF.Cos(a1 * flutes)));
            float r0 = baseRadius * topTaper * flute0;
            float r1 = baseRadius * topTaper * flute1;

            var p0 = new GVector3(MathF.Cos(a0) * r0, spireStartY, MathF.Sin(a0) * r0);
            var p1 = new GVector3(MathF.Cos(a1) * r1, spireStartY, MathF.Sin(a1) * r1);
            var outward = new GVector3(MathF.Cos(mid), 0.42f, MathF.Sin(mid)).Normalized();

            AddObsidianMonolithCwTriangle(
                st,
                p0, new GVector2(u0, 0.84f),
                p1, new GVector2(u1, 0.84f),
                apex, new GVector2((u0 + u1) * 0.5f, 1.0f),
                outward);
        }

        return st.Commit();
    }

    private static ArrayMesh BuildBronzeMalletArmArrayMesh(float haftLength, float headRadius)
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);

        // Pivots at (0,0,0) with mallet head extending upward & inward toward the tine
        AddObsidianMonolithCwBox(st, new GVector3(-0.025f, 0.0f, -0.025f), new GVector3(0.025f, haftLength, 0.025f));
        AddObsidianMonolithCwBox(st, new GVector3(-headRadius * 1.45f, haftLength - headRadius, -headRadius), new GVector3(headRadius * 0.75f, haftLength + headRadius, headRadius));

        return st.Commit();
    }

    private static ArrayMesh BuildStandingWaveHaloArrayMesh(float radius, float thickness, int segments)
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);

        const int ringSides = 6;
        for (int s = 0; s < segments; s++)
        {
            float u0 = s / (float)segments;
            float u1 = (s + 1) / (float)segments;
            float theta0 = u0 * MathF.Tau;
            float theta1 = u1 * MathF.Tau;

            var c0 = new GVector3(MathF.Cos(theta0) * radius, 0.0f, MathF.Sin(theta0) * radius);
            var c1 = new GVector3(MathF.Cos(theta1) * radius, 0.0f, MathF.Sin(theta1) * radius);

            var r0 = new GVector3(MathF.Cos(theta0), 0.0f, MathF.Sin(theta0));
            var r1 = new GVector3(MathF.Cos(theta1), 0.0f, MathF.Sin(theta1));

            for (int k = 0; k < ringSides; k++)
            {
                float v0Frac = k / (float)ringSides;
                float v1Frac = (k + 1) / (float)ringSides;
                float phi0 = v0Frac * MathF.Tau;
                float phi1 = v1Frac * MathF.Tau;

                GVector3 n0a = (r0 * MathF.Cos(phi0)) + (GVector3.Up * MathF.Sin(phi0));
                GVector3 n0b = (r0 * MathF.Cos(phi1)) + (GVector3.Up * MathF.Sin(phi1));
                GVector3 n1a = (r1 * MathF.Cos(phi0)) + (GVector3.Up * MathF.Sin(phi0));
                GVector3 n1b = (r1 * MathF.Cos(phi1)) + (GVector3.Up * MathF.Sin(phi1));

                GVector3 p0 = c0 + (n0a * thickness);
                GVector3 p1 = c1 + (n1a * thickness);
                GVector3 p2 = c1 + (n1b * thickness);
                GVector3 p3 = c0 + (n0b * thickness);
                GVector3 outward = (n0a + n0b + n1a + n1b).Normalized();

                AddObsidianMonolithCwQuad(
                    st,
                    p0, new GVector2(u0, v0Frac),
                    p1, new GVector2(u1, v0Frac),
                    p2, new GVector2(u1, v1Frac),
                    p3, new GVector2(u0, v1Frac),
                    outward);
            }
        }

        return st.Commit();
    }

    private static ArrayMesh BuildOreVeinShimmerMarkerArrayMesh(float radius)
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);

        var top = new GVector3(0.0f, radius * 1.4f, 0.0f);
        var bot = new GVector3(0.0f, -radius * 1.4f, 0.0f);
        const int facets = 6;
        for (int i = 0; i < facets; i++)
        {
            float u0 = i / (float)facets;
            float u1 = (i + 1) / (float)facets;
            float a0 = u0 * MathF.Tau;
            float a1 = u1 * MathF.Tau;
            float mid = (a0 + a1) * 0.5f;

            var p0 = new GVector3(MathF.Cos(a0) * radius, 0.0f, MathF.Sin(a0) * radius);
            var p1 = new GVector3(MathF.Cos(a1) * radius, 0.0f, MathF.Sin(a1) * radius);
            var upOut = new GVector3(MathF.Cos(mid), 0.55f, MathF.Sin(mid)).Normalized();
            var dnOut = new GVector3(MathF.Cos(mid), -0.55f, MathF.Sin(mid)).Normalized();

            AddObsidianMonolithCwTriangle(st, p0, new GVector2(u0, 0.5f), p1, new GVector2(u1, 0.5f), top, new GVector2(0.5f, 1.0f), upOut);
            AddObsidianMonolithCwTriangle(st, p1, new GVector2(u1, 0.5f), p0, new GVector2(u0, 0.5f), bot, new GVector2(0.5f, 0.0f), dnOut);
        }

        return st.Commit();
    }

    private static ArrayMesh BuildRuneChorusArcArrayMesh(int segments)
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);

        const int sides = 4;
        for (int s = 0; s < segments; s++)
        {
            float t0 = s / (float)segments;
            float t1 = (s + 1) / (float)segments;

            float r0 = 0.58f + (0.42f * MathF.Sin(t0 * MathF.PI));
            float r1 = 0.58f + (0.42f * MathF.Sin(t1 * MathF.PI));

            for (int i = 0; i < sides; i++)
            {
                float u0 = i / (float)sides;
                float u1 = (i + 1) / (float)sides;
                float a0 = u0 * MathF.Tau + (MathF.PI * 0.25f);
                float a1 = u1 * MathF.Tau + (MathF.PI * 0.25f);
                float mid = (a0 + a1) * 0.5f;

                var v0 = new GVector3(MathF.Cos(a0) * r0, MathF.Sin(a0) * r0, t0);
                var v1 = new GVector3(MathF.Cos(a1) * r0, MathF.Sin(a1) * r0, t0);
                var v2 = new GVector3(MathF.Cos(a1) * r1, MathF.Sin(a1) * r1, t1);
                var v3 = new GVector3(MathF.Cos(a0) * r1, MathF.Sin(a0) * r1, t1);
                var outward = new GVector3(MathF.Cos(mid), MathF.Sin(mid), 0.0f).Normalized();

                AddObsidianMonolithCwQuad(
                    st,
                    v0, new GVector2(u0, t0),
                    v1, new GVector2(u1, t0),
                    v2, new GVector2(u1, t1),
                    v3, new GVector2(u0, t1),
                    outward);
            }
        }

        return st.Commit();
    }

    private static void AddObsidianCwOctagonalPrism(
        SurfaceTool st,
        GVector3 baseCenter,
        float bottomRadius,
        float topRadius,
        float height)
    {
        const int sides = 8;
        float y0 = baseCenter.Y;
        float y1 = baseCenter.Y + height;
        var topCenter = new GVector3(baseCenter.X, y1, baseCenter.Z);
        var botCenter = new GVector3(baseCenter.X, y0, baseCenter.Z);

        for (int i = 0; i < sides; i++)
        {
            float u0 = i / (float)sides;
            float u1 = (i + 1) / (float)sides;
            float a0 = u0 * MathF.Tau;
            float a1 = u1 * MathF.Tau;
            float mid = (a0 + a1) * 0.5f;

            var b0 = new GVector3(baseCenter.X + (MathF.Cos(a0) * bottomRadius), y0, baseCenter.Z + (MathF.Sin(a0) * bottomRadius));
            var b1 = new GVector3(baseCenter.X + (MathF.Cos(a1) * bottomRadius), y0, baseCenter.Z + (MathF.Sin(a1) * bottomRadius));
            var t1 = new GVector3(baseCenter.X + (MathF.Cos(a1) * topRadius), y1, baseCenter.Z + (MathF.Sin(a1) * topRadius));
            var t0 = new GVector3(baseCenter.X + (MathF.Cos(a0) * topRadius), y1, baseCenter.Z + (MathF.Sin(a0) * topRadius));
            var outward = new GVector3(MathF.Cos(mid), 0.12f, MathF.Sin(mid)).Normalized();

            AddObsidianMonolithCwQuad(st, b0, new GVector2(u0, 0.0f), b1, new GVector2(u1, 0.0f), t1, new GVector2(u1, 1.0f), t0, new GVector2(u0, 1.0f), outward);
            AddObsidianMonolithCwTriangle(st, topCenter, new GVector2(0.5f, 0.5f), t0, new GVector2(u0, 1.0f), t1, new GVector2(u1, 1.0f), GVector3.Up);
            AddObsidianMonolithCwTriangle(st, botCenter, new GVector2(0.5f, 0.5f), b1, new GVector2(u1, 0.0f), b0, new GVector2(u0, 0.0f), GVector3.Down);
        }
    }

    private static void AddObsidianMonolithCwBox(SurfaceTool st, GVector3 min, GVector3 max)
    {
        var p000 = new GVector3(min.X, min.Y, min.Z);
        var p100 = new GVector3(max.X, min.Y, min.Z);
        var p110 = new GVector3(max.X, max.Y, min.Z);
        var p010 = new GVector3(min.X, max.Y, min.Z);
        var p001 = new GVector3(min.X, min.Y, max.Z);
        var p101 = new GVector3(max.X, min.Y, max.Z);
        var p111 = new GVector3(max.X, max.Y, max.Z);
        var p011 = new GVector3(min.X, max.Y, max.Z);

        var uv00 = new GVector2(0.0f, 0.0f);
        var uv10 = new GVector2(1.0f, 0.0f);
        var uv11 = new GVector2(1.0f, 1.0f);
        var uv01 = new GVector2(0.0f, 1.0f);

        AddObsidianMonolithCwQuad(st, p000, uv00, p010, uv01, p110, uv11, p100, uv10, GVector3.Forward);
        AddObsidianMonolithCwQuad(st, p101, uv00, p111, uv01, p011, uv11, p001, uv10, GVector3.Back);
        AddObsidianMonolithCwQuad(st, p001, uv00, p011, uv01, p010, uv11, p000, uv10, GVector3.Left);
        AddObsidianMonolithCwQuad(st, p100, uv00, p110, uv01, p111, uv11, p101, uv10, GVector3.Right);
        AddObsidianMonolithCwQuad(st, p010, uv00, p011, uv01, p111, uv11, p110, uv10, GVector3.Up);
        AddObsidianMonolithCwQuad(st, p001, uv00, p000, uv01, p100, uv11, p101, uv10, GVector3.Down);
    }

    private static void AddObsidianMonolithCwQuad(
        SurfaceTool st,
        GVector3 v0, GVector2 uv0,
        GVector3 v1, GVector2 uv1,
        GVector3 v2, GVector2 uv2,
        GVector3 v3, GVector2 uv3,
        GVector3 outwardNormal)
    {
        AddObsidianMonolithCwTriangle(st, v0, uv0, v1, uv1, v2, uv2, outwardNormal);
        AddObsidianMonolithCwTriangle(st, v0, uv0, v2, uv2, v3, uv3, outwardNormal);
    }

    private static void AddObsidianMonolithCwTriangle(
        SurfaceTool st,
        GVector3 a, GVector2 uva,
        GVector3 b, GVector2 uvb,
        GVector3 c, GVector2 uvc,
        GVector3 outwardNormal)
    {
        // Strict Godot CW front-face winding: (b - a).Cross(c - a).Dot(outwardNormal) < 0
        bool isCw = (b - a).Cross(c - a).Dot(outwardNormal) < 0.0f;
        st.SetNormal(outwardNormal);
        st.SetUV(uva);
        st.AddVertex(a);

        st.SetNormal(outwardNormal);
        st.SetUV(isCw ? uvb : uvc);
        st.AddVertex(isCw ? b : c);

        st.SetNormal(outwardNormal);
        st.SetUV(isCw ? uvc : uvb);
        st.AddVertex(isCw ? c : b);
    }
}
