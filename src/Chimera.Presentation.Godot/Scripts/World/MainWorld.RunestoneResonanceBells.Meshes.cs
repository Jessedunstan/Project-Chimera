using System;
using Godot;
using GColor = Godot.Color;
using GVector2 = Godot.Vector2;
using GVector3 = Godot.Vector3;

namespace Chimera.Presentation.Godot.World;

/// <summary>
/// Visual factory for the Runestone Resonance Bells: strict CW-wound lathe-revolved cast-bronze bell,
/// basalt plinth and gantry, pendulum striker, and expanding acoustic wave shells.
/// All materials are procedural bump-mapped <see cref="ShaderMaterial"/>s (cull_back, depth_draw_opaque).
/// </summary>
public partial class MainWorld
{
    private const int RuneBellLatheSegments = 20;
    private const float RuneBellUnitRadius = 0.42f;
    private const float RuneBellUnitHeight = 0.69f;

    private void EnsureRuneBellVisualRoot()
    {
        if (_runeBellRoot == null)
        {
            _runeBellRoot = new Node3D { Name = "RunestoneResonanceBellsRoot" };
            AddChild(_runeBellRoot);
        }

        _runeBellBodyMesh ??= BuildRuneBellBodyArrayMesh();
        _runeBellPlinthMesh ??= BuildRuneBellPlinthArrayMesh();
        _runeBellGantryMesh ??= BuildRuneBellGantryArrayMesh();
        _runeBellClapperMesh ??= BuildRuneBellClapperArrayMesh();
        _runeBellWaveMesh ??= BuildRuneBellWaveShellArrayMesh();
    }

    private void EnsureRuneBellVisual(int idx)
    {
        if (_runeBellNodeRoots[idx] != null) return;

        var root = new Node3D { Name = $"RunestoneBell_{idx}" };
        _runeBellRoot!.AddChild(root);

        ShaderMaterial bronze = CreateRuneBellBronzeMaterial();
        ShaderMaterial masonry = CreateRuneBellMasonryMaterial();
        _runeBellBronzeMaterials[idx] = bronze;
        _runeBellMasonryMaterials[idx] = masonry;

        root.AddChild(new MeshInstance3D
        {
            Name = "BasaltPlinth",
            Mesh = _runeBellPlinthMesh,
            MaterialOverride = masonry,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.On
        });

        var gantry = new MeshInstance3D
        {
            Name = "BasaltGantry",
            Mesh = _runeBellGantryMesh,
            MaterialOverride = masonry,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.On
        };
        root.AddChild(gantry);
        _runeBellGantryMeshes[idx] = gantry;

        var bodyPivot = new Node3D { Name = "BronzeBellPivot" };
        root.AddChild(bodyPivot);
        var body = new MeshInstance3D
        {
            Name = "CastBronzeBell",
            Mesh = _runeBellBodyMesh,
            MaterialOverride = bronze,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.On
        };
        bodyPivot.AddChild(body);
        _runeBellBodyPivots[idx] = bodyPivot;
        _runeBellBodyMeshes[idx] = body;

        var clapperPivot = new Node3D { Name = "ClapperPendulumPivot" };
        root.AddChild(clapperPivot);
        clapperPivot.AddChild(new MeshInstance3D
        {
            Name = "PendulumStriker",
            Mesh = _runeBellClapperMesh,
            MaterialOverride = masonry,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.On
        });
        _runeBellClapperPivots[idx] = clapperPivot;

        var light = new OmniLight3D
        {
            Position = new GVector3(0.0f, 1.3f, 0.0f),
            LightColor = new GColor(0.95f, 0.78f, 0.42f),
            LightEnergy = 0.0f,
            OmniRange = 9.0f,
            OmniAttenuation = 1.4f,
            ShadowEnabled = false,
            Visible = false
        };
        root.AddChild(light);
        _runeBellLights[idx] = light;

        var label = new Label3D
        {
            Position = new GVector3(0.0f, 3.1f, 0.0f),
            Billboard = BaseMaterial3D.BillboardModeEnum.Enabled,
            FontSize = 20,
            OutlineSize = 4,
            Modulate = new GColor(0.98f, 0.86f, 0.55f)
        };
        root.AddChild(label);
        _runeBellLabels[idx] = label;
        _runeBellNodeRoots[idx] = root;
    }

    private void EnsureRuneBellWaveVisual(int idx)
    {
        if (_runeBellWaveMeshes[idx] != null) return;
        ShaderMaterial mat = CreateRuneBellWaveMaterial();
        _runeBellWaveMaterials[idx] = mat;
        var mi = new MeshInstance3D
        {
            Name = $"AcousticWaveShell_{idx}",
            Mesh = _runeBellWaveMesh,
            MaterialOverride = mat,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.On,
            Visible = false
        };
        _runeBellRoot!.AddChild(mi);
        _runeBellWaveMeshes[idx] = mi;
    }

    // =========================================================================
    // Procedural multi-octave bump-mapped shaders (cull_back, depth_draw_opaque)
    // =========================================================================

    private const string RuneBellShaderVaryings = """
        varying vec2 v_uv;
        varying vec3 v_local_pos;
        varying vec3 v_tang_view;
        varying vec3 v_bitang_view;

        void vertex() {
            v_uv = UV;
            v_local_pos = VERTEX;
            vec3 n = normalize(NORMAL);
            vec3 up_r = abs(n.y) < 0.92 ? vec3(0.0, 1.0, 0.0) : vec3(1.0, 0.0, 0.0);
            vec3 tang = normalize(cross(up_r, n));
            v_tang_view = normalize((MODELVIEW_MATRIX * vec4(tang, 0.0)).xyz);
            v_bitang_view = normalize((MODELVIEW_MATRIX * vec4(cross(n, tang), 0.0)).xyz);
        }
        """;

    private static ShaderMaterial CreateRuneBellBronzeMaterial()
    {
        return new ShaderMaterial
        {
            Shader = new Shader
            {
                Code = """
                    shader_type spatial;
                    render_mode depth_draw_opaque, cull_back, diffuse_burley;
                    uniform float u_ring01 = 0.0;
                    uniform float u_crack01 = 0.0;
                    uniform float u_sim_time = 0.0;
                    uniform float u_hz = 180.0;

                    """ + RuneBellShaderVaryings + """

                    float bronze_h(vec3 p, vec2 uv) {
                        float hammer = 0.30 * sin(p.x * 61.0) * sin(p.y * 57.0) * cos(p.z * 59.0);
                        float casting_seam = 0.22 * exp(-abs(sin(atan(p.z, p.x) * 2.0)) * 18.0);
                        float rib = 0.26 * exp(-abs(fract(p.y * 3.2) - 0.5) * 16.0);
                        float grain = 0.10 * sin(uv.x * 140.0 + sin(uv.y * 90.0));
                        return hammer - casting_seam + rib + grain;
                    }

                    float rune_band(vec3 p) {
                        float ang = atan(p.z, p.x);
                        float cell = floor(ang * 9.0 / 3.14159);
                        float lf = fract(ang * 9.0 / 3.14159);
                        float glyph = step(0.18, lf) * step(lf, 0.82) * step(0.22, fract(p.y * 4.6)) * step(fract(p.y * 4.6), 0.78);
                        float stroke = step(0.35, abs(sin(cell * 7.3 + p.y * 31.0 + lf * 6.0)));
                        return glyph * (1.0 - stroke) * step(0.28, p.y) * step(p.y, 0.5);
                    }

                    void fragment() {
                        float h0 = bronze_h(v_local_pos, v_uv);
                        float hx = bronze_h(v_local_pos + vec3(0.004, 0.0, 0.0), v_uv + vec2(0.004, 0.0));
                        float hy = bronze_h(v_local_pos + vec3(0.0, 0.004, 0.0), v_uv + vec2(0.0, 0.004));
                        NORMAL = normalize(NORMAL - normalize(v_tang_view) * ((hx - h0) * 3.4)
                                                  - normalize(v_bitang_view) * ((hy - h0) * 3.4));

                        vec3 verdigris = vec3(0.16, 0.42, 0.34);
                        vec3 bronze = vec3(0.62, 0.40, 0.17);
                        vec3 polished = vec3(0.86, 0.62, 0.30);
                        float pat = smoothstep(-0.35, 0.55, h0);
                        vec3 base = mix(verdigris, bronze, pat);
                        base = mix(base, polished, smoothstep(0.35, 0.8, h0) * 0.6);
                        float crack = u_crack01 * smoothstep(0.52, 0.50, abs(sin(v_local_pos.x * 23.0 + v_local_pos.y * 17.0) + 0.6 * sin(v_local_pos.z * 29.0)));
                        ALBEDO = mix(base, vec3(0.04), crack);
                        METALLIC = 0.88;
                        ROUGHNESS = mix(0.52, 0.30, pat);
                        float rune = rune_band(v_local_pos);
                        float throb = 0.6 + 0.4 * sin(u_sim_time * u_hz * 0.05);
                        EMISSION = vec3(1.0, 0.72, 0.26) * rune * (0.08 + u_ring01 * 2.2 * throb);
                    }
                    """
            }
        };
    }

    private static ShaderMaterial CreateRuneBellMasonryMaterial()
    {
        return new ShaderMaterial
        {
            Shader = new Shader
            {
                Code = """
                    shader_type spatial;
                    render_mode depth_draw_opaque, cull_back, diffuse_burley;
                    uniform float u_sim_time = 0.0;

                    """ + RuneBellShaderVaryings + """

                    float basalt_h(vec3 p, vec2 uv) {
                        float flute = 0.34 * sin(atan(p.z, p.x) * 8.0 + p.y * 0.7);
                        float chisel = 0.26 * sin(p.x * 21.0 + cos(p.z * 17.0)) * cos(p.y * 15.0);
                        float mortar = exp(-abs(fract(p.y * 2.2) - 0.5) * 13.0) * 0.28;
                        float micro = 0.12 * sin(uv.x * 52.0) * cos(uv.y * 47.0);
                        return flute + chisel - mortar + micro;
                    }

                    void fragment() {
                        float h0 = basalt_h(v_local_pos, v_uv);
                        float hx = basalt_h(v_local_pos + vec3(0.006, 0.0, 0.0), v_uv + vec2(0.006, 0.0));
                        float hy = basalt_h(v_local_pos + vec3(0.0, 0.006, 0.0), v_uv + vec2(0.0, 0.006));
                        NORMAL = normalize(NORMAL - normalize(v_tang_view) * ((hx - h0) * 4.0)
                                                  - normalize(v_bitang_view) * ((hy - h0) * 4.0));
                        float m = smoothstep(-0.38, 0.62, h0);
                        ALBEDO = mix(vec3(0.07, 0.08, 0.10), vec3(0.30, 0.32, 0.37), m);
                        METALLIC = 0.12;
                        ROUGHNESS = mix(0.86, 0.48, m);
                    }
                    """
            }
        };
    }

    private static ShaderMaterial CreateRuneBellWaveMaterial()
    {
        return new ShaderMaterial
        {
            Shader = new Shader
            {
                Code = """
                    shader_type spatial;
                    render_mode blend_add, depth_draw_never, cull_back, unshaded;
                    uniform float u_alpha = 0.3;
                    uniform float u_gen = 0.0;
                    uniform float u_sim_time = 0.0;

                    """ + RuneBellShaderVaryings + """

                    void fragment() {
                        float ripple = 0.5 + 0.5 * sin(v_local_pos.y * 26.0 - u_sim_time * 18.0 + atan(v_local_pos.z, v_local_pos.x) * 5.0);
                        float rim = pow(1.0 - abs(dot(normalize(NORMAL), normalize(VIEW))), 2.2);
                        vec3 gold = vec3(1.0, 0.78, 0.34);
                        vec3 teal = vec3(0.30, 0.82, 0.78);
                        ALBEDO = mix(gold, teal, clamp(u_gen, 0.0, 1.0)) * (0.35 + 0.65 * ripple);
                        ALPHA = clamp(u_alpha * (0.25 + rim), 0.0, 0.9);
                    }
                    """
            }
        };
    }

    // =========================================================================
    // Strict CW-wound procedural ArrayMesh builders
    // =========================================================================

    private static ArrayMesh BuildRuneBellBodyArrayMesh()
    {
        // Lathe profile (radius fraction, height fraction) from lip to crown.
        float[,] profile =
        {
            { 1.00f, 0.00f }, { 0.96f, 0.07f }, { 0.84f, 0.30f }, { 0.68f, 0.58f },
            { 0.52f, 0.82f }, { 0.36f, 0.95f }, { 0.20f, 1.00f }
        };
        float rScale = RuneBellUnitRadius;
        float hScale = RuneBellUnitHeight;
        float wall = 0.035f;

        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);
        int rows = profile.GetLength(0);
        for (int s = 0; s < RuneBellLatheSegments; s++)
        {
            float u0 = s / (float)RuneBellLatheSegments;
            float u1 = (s + 1) / (float)RuneBellLatheSegments;
            float a0 = u0 * MathF.Tau;
            float a1 = u1 * MathF.Tau;
            float mid = (a0 + a1) * 0.5f;
            for (int k = 0; k < rows - 1; k++)
            {
                float r0 = profile[k, 0] * rScale, y0 = profile[k, 1] * hScale;
                float r1 = profile[k + 1, 0] * rScale, y1 = profile[k + 1, 1] * hScale;
                float slope = -(r1 - r0) / MathF.Max(y1 - y0, 1e-4f);
                var outward = new GVector3(MathF.Cos(mid), slope, MathF.Sin(mid)).Normalized();
                float v0 = k / (float)(rows - 1), v1 = (k + 1) / (float)(rows - 1);

                // Outer skin
                AddRuneBellCwQuad(st,
                    new GVector3(MathF.Cos(a0) * r0, y0, MathF.Sin(a0) * r0), new GVector2(u0, v0),
                    new GVector3(MathF.Cos(a1) * r0, y0, MathF.Sin(a1) * r0), new GVector2(u1, v0),
                    new GVector3(MathF.Cos(a1) * r1, y1, MathF.Sin(a1) * r1), new GVector2(u1, v1),
                    new GVector3(MathF.Cos(a0) * r1, y1, MathF.Sin(a0) * r1), new GVector2(u0, v1),
                    outward);

                // Inner skin (inward-facing so the hollow is visible with cull_back)
                float ri0 = MathF.Max(r0 - wall, 0.01f), ri1 = MathF.Max(r1 - wall, 0.01f);
                float yi0 = MathF.Max(y0 - (k == 0 ? 0.0f : wall), 0.0f), yi1 = y1 - wall;
                AddRuneBellCwQuad(st,
                    new GVector3(MathF.Cos(a0) * ri0, yi0, MathF.Sin(a0) * ri0), new GVector2(u0, v0),
                    new GVector3(MathF.Cos(a1) * ri0, yi0, MathF.Sin(a1) * ri0), new GVector2(u1, v0),
                    new GVector3(MathF.Cos(a1) * ri1, yi1, MathF.Sin(a1) * ri1), new GVector2(u1, v1),
                    new GVector3(MathF.Cos(a0) * ri1, yi1, MathF.Sin(a0) * ri1), new GVector2(u0, v1),
                    -outward);
            }

            // Lip ring (downward-facing annulus)
            float lipO = profile[0, 0] * rScale, lipI = lipO - wall;
            AddRuneBellCwQuad(st,
                new GVector3(MathF.Cos(a0) * lipI, 0.0f, MathF.Sin(a0) * lipI), new GVector2(u0, 0.0f),
                new GVector3(MathF.Cos(a1) * lipI, 0.0f, MathF.Sin(a1) * lipI), new GVector2(u1, 0.0f),
                new GVector3(MathF.Cos(a1) * lipO, 0.0f, MathF.Sin(a1) * lipO), new GVector2(u1, 0.05f),
                new GVector3(MathF.Cos(a0) * lipO, 0.0f, MathF.Sin(a0) * lipO), new GVector2(u0, 0.05f),
                GVector3.Down);
        }

        // Crown cap
        float capR = profile[rows - 1, 0] * rScale;
        float capY = profile[rows - 1, 1] * hScale;
        for (int s = 0; s < RuneBellLatheSegments; s++)
        {
            float a0 = s / (float)RuneBellLatheSegments * MathF.Tau;
            float a1 = (s + 1) / (float)RuneBellLatheSegments * MathF.Tau;
            AddRuneBellCwTriangle(st,
                new GVector3(0.0f, capY, 0.0f), new GVector2(0.5f, 0.5f),
                new GVector3(MathF.Cos(a0) * capR, capY, MathF.Sin(a0) * capR), new GVector2(0.0f, 1.0f),
                new GVector3(MathF.Cos(a1) * capR, capY, MathF.Sin(a1) * capR), new GVector2(1.0f, 1.0f),
                GVector3.Up);
        }

        return st.Commit();
    }

    private static ArrayMesh BuildRuneBellPlinthArrayMesh()
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);
        const int sides = 10;
        float r = 0.95f, rTop = 0.82f, h = 0.50f;
        var topC = new GVector3(0.0f, h, 0.0f);
        var botC = GVector3.Zero;
        for (int i = 0; i < sides; i++)
        {
            float u0 = i / (float)sides, u1 = (i + 1) / (float)sides;
            float a0 = u0 * MathF.Tau, a1 = u1 * MathF.Tau, mid = (a0 + a1) * 0.5f;
            var b0 = new GVector3(MathF.Cos(a0) * r, 0.0f, MathF.Sin(a0) * r);
            var b1 = new GVector3(MathF.Cos(a1) * r, 0.0f, MathF.Sin(a1) * r);
            var t0 = new GVector3(MathF.Cos(a0) * rTop, h, MathF.Sin(a0) * rTop);
            var t1 = new GVector3(MathF.Cos(a1) * rTop, h, MathF.Sin(a1) * rTop);
            var outward = new GVector3(MathF.Cos(mid), 0.22f, MathF.Sin(mid)).Normalized();
            AddRuneBellCwQuad(st, b0, new GVector2(u0, 0), b1, new GVector2(u1, 0), t1, new GVector2(u1, 1), t0, new GVector2(u0, 1), outward);
            AddRuneBellCwTriangle(st, topC, new GVector2(0.5f, 0.5f), t0, new GVector2(u0, 1), t1, new GVector2(u1, 1), GVector3.Up);
            AddRuneBellCwTriangle(st, botC, new GVector2(0.5f, 0.5f), b1, new GVector2(u1, 0), b0, new GVector2(u0, 0), GVector3.Down);
        }
        return st.Commit();
    }

    private static ArrayMesh BuildRuneBellGantryArrayMesh()
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);
        float postX = 0.90f, post = 0.12f;
        float beamY = 0.95f + RuneBellUnitHeight + 0.22f;
        AddRuneBellCwBox(st, new GVector3(-postX - post, 0.45f, -post), new GVector3(-postX + post, beamY + 0.10f, post));
        AddRuneBellCwBox(st, new GVector3(postX - post, 0.45f, -post), new GVector3(postX + post, beamY + 0.10f, post));
        AddRuneBellCwBox(st, new GVector3(-postX - 0.2f, beamY, -0.10f), new GVector3(postX + 0.2f, beamY + 0.2f, 0.10f));
        return st.Commit();
    }

    private static ArrayMesh BuildRuneBellClapperArrayMesh()
    {
        // Hangs from the pivot (origin) straight down: iron rod plus striker ball (octagonal bead stack).
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);
        float len = RuneBellUnitHeight * 0.85f;
        AddRuneBellCwBox(st, new GVector3(-0.018f, -len, -0.018f), new GVector3(0.018f, 0.0f, 0.018f));
        const int sides = 10;
        for (int ring = 0; ring < 4; ring++)
        {
            float yA = -len - 0.06f + (ring * 0.03f);
            float rr = ring switch { 0 => 0.04f, 1 => 0.075f, 2 => 0.075f, _ => 0.04f };
            float yB = yA + 0.03f;
            float rr2 = ring switch { 0 => 0.075f, 1 => 0.075f, 2 => 0.04f, _ => 0.02f };
            for (int i = 0; i < sides; i++)
            {
                float u0 = i / (float)sides, u1 = (i + 1) / (float)sides;
                float a0 = u0 * MathF.Tau, a1 = u1 * MathF.Tau, mid = (a0 + a1) * 0.5f;
                var outward = new GVector3(MathF.Cos(mid), 0.0f, MathF.Sin(mid));
                AddRuneBellCwQuad(st,
                    new GVector3(MathF.Cos(a0) * rr, yA, MathF.Sin(a0) * rr), new GVector2(u0, 0),
                    new GVector3(MathF.Cos(a1) * rr, yA, MathF.Sin(a1) * rr), new GVector2(u1, 0),
                    new GVector3(MathF.Cos(a1) * rr2, yB, MathF.Sin(a1) * rr2), new GVector2(u1, 1),
                    new GVector3(MathF.Cos(a0) * rr2, yB, MathF.Sin(a0) * rr2), new GVector2(u0, 1),
                    outward);
            }
        }
        return st.Commit();
    }

    private static ArrayMesh BuildRuneBellWaveShellArrayMesh()
    {
        // Unit UV sphere, scaled to the live wave-front radius.
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);
        const int lon = 24, lat = 12;
        for (int j = 0; j < lat; j++)
        {
            float p0 = (j / (float)lat) * MathF.PI, p1 = ((j + 1) / (float)lat) * MathF.PI;
            for (int i = 0; i < lon; i++)
            {
                float t0 = (i / (float)lon) * MathF.Tau, t1 = ((i + 1) / (float)lon) * MathF.Tau;
                GVector3 P(float p, float t) => new(MathF.Sin(p) * MathF.Cos(t), MathF.Cos(p), MathF.Sin(p) * MathF.Sin(t));
                GVector3 a = P(p0, t0), b = P(p0, t1), c = P(p1, t1), d = P(p1, t0);
                var uvA = new GVector2(i / (float)lon, j / (float)lat);
                var uvB = new GVector2((i + 1) / (float)lon, j / (float)lat);
                var uvC = new GVector2((i + 1) / (float)lon, (j + 1) / (float)lat);
                var uvD = new GVector2(i / (float)lon, (j + 1) / (float)lat);
                if (j > 0) AddRuneBellCwTriangle(st, a, uvA, b, uvB, c, uvC, (a + b + c).Normalized());
                if (j < lat - 1) AddRuneBellCwTriangle(st, a, uvA, c, uvC, d, uvD, (a + c + d).Normalized());
            }
        }
        return st.Commit();
    }

    private static void AddRuneBellCwBox(SurfaceTool st, GVector3 min, GVector3 max)
    {
        var p000 = new GVector3(min.X, min.Y, min.Z);
        var p100 = new GVector3(max.X, min.Y, min.Z);
        var p110 = new GVector3(max.X, max.Y, min.Z);
        var p010 = new GVector3(min.X, max.Y, min.Z);
        var p001 = new GVector3(min.X, min.Y, max.Z);
        var p101 = new GVector3(max.X, min.Y, max.Z);
        var p111 = new GVector3(max.X, max.Y, max.Z);
        var p011 = new GVector3(min.X, max.Y, max.Z);
        var uv00 = new GVector2(0, 0); var uv10 = new GVector2(1, 0);
        var uv11 = new GVector2(1, 1); var uv01 = new GVector2(0, 1);
        AddRuneBellCwQuad(st, p000, uv00, p010, uv01, p110, uv11, p100, uv10, GVector3.Forward);
        AddRuneBellCwQuad(st, p101, uv00, p111, uv01, p011, uv11, p001, uv10, GVector3.Back);
        AddRuneBellCwQuad(st, p001, uv00, p011, uv01, p010, uv11, p000, uv10, GVector3.Left);
        AddRuneBellCwQuad(st, p100, uv00, p110, uv01, p111, uv11, p101, uv10, GVector3.Right);
        AddRuneBellCwQuad(st, p010, uv00, p011, uv01, p111, uv11, p110, uv10, GVector3.Up);
        AddRuneBellCwQuad(st, p001, uv00, p000, uv01, p100, uv11, p101, uv10, GVector3.Down);
    }

    private static void AddRuneBellCwQuad(
        SurfaceTool st,
        GVector3 v0, GVector2 uv0, GVector3 v1, GVector2 uv1,
        GVector3 v2, GVector2 uv2, GVector3 v3, GVector2 uv3,
        GVector3 outwardNormal)
    {
        AddRuneBellCwTriangle(st, v0, uv0, v1, uv1, v2, uv2, outwardNormal);
        AddRuneBellCwTriangle(st, v0, uv0, v2, uv2, v3, uv3, outwardNormal);
    }

    private static void AddRuneBellCwTriangle(
        SurfaceTool st,
        GVector3 a, GVector2 uva, GVector3 b, GVector2 uvb, GVector3 c, GVector2 uvc,
        GVector3 outwardNormal)
    {
        // Strict Godot CW front-face winding: (b - a).Cross(c - a).Dot(outwardNormal) < 0
        bool isCw = (b - a).Cross(c - a).Dot(outwardNormal) < 0.0f;
        st.SetNormal(outwardNormal); st.SetUV(uva); st.AddVertex(a);
        st.SetNormal(outwardNormal); st.SetUV(isCw ? uvb : uvc); st.AddVertex(isCw ? b : c);
        st.SetNormal(outwardNormal); st.SetUV(isCw ? uvc : uvb); st.AddVertex(isCw ? c : b);
    }
}
