using System;
using Chimera.Core.Combat;
using Chimera.Core.Voxels;
using Godot;
using GVector2 = Godot.Vector2;
using GVector3 = Godot.Vector3;
using SVector3 = System.Numerics.Vector3;

namespace Chimera.Presentation.Godot.World;

/// <summary>
/// Phase 10B Presentation: procedural stepped micro-voxel <see cref="ArrayMesh"/> visuals and Command Chat
/// bridge for <see cref="Phase10BElementalMagicEngine"/> (aether levitation, runic Mark/Recall anchor,
/// real <see cref="VoxelWorld"/> ice walls, hovering elemental familiar, and enemy ward sigil).
/// </summary>
public partial class MainWorld
{
    private static readonly StringName EmUniformPrimaryColor = new("u_primary_color");
    private static readonly StringName EmUniformSecondaryColor = new("u_secondary_color");
    private static readonly StringName EmUniformEmissionStrength = new("u_emission_strength");
    private static readonly StringName EmUniformSimTime = new("u_sim_time");

    private readonly object _elementalMagicLock = new();
    private Phase10BElementalMagicEngine _elementalMagicEngine = new();
    private ElementalMagicSnapshot _latestElementalMagicSnapshot;
    private int _lastElementalIceWallCount;

    private Node3D? _elementalMagicRoot;
    private MeshInstance3D? _runicAnchorNode;
    private MeshInstance3D? _summonedFamiliarNode;
    private MeshInstance3D? _enemyWardSigilNode;

    private ShaderMaterial? _runicAnchorMaterial;
    private ShaderMaterial? _summonedFamiliarMaterial;
    private ShaderMaterial? _enemyWardSigilMaterial;

    private void InitializeElementalMagic()
    {
        lock (_elementalMagicLock)
        {
            _elementalMagicEngine = new Phase10BElementalMagicEngine();
            _latestElementalMagicSnapshot = _elementalMagicEngine.Snapshot;
            _lastElementalIceWallCount = 0;
        }
        if (System.Environment.CurrentManagedThreadId == _mainThreadId) EnsureElementalMagicVisuals();
        else if (IsInsideTree()) Callable.From(EnsureElementalMagicVisuals).CallDeferred();
    }

    private void StepElementalMagicCore(VoxelWorld world, SVector3 heroPos, ulong microTickIndex)
    {
        ElementalMagicSnapshot snap;
        bool iceWallExpired;
        lock (_elementalMagicLock)
        {
            _elementalMagicEngine ??= new Phase10BElementalMagicEngine();
            _elementalMagicEngine.Step(world, heroPos, microTickIndex);
            snap = _elementalMagicEngine.Snapshot;
            _latestElementalMagicSnapshot = snap;
            iceWallExpired = snap.ActiveIceWallCount < _lastElementalIceWallCount;
            _lastElementalIceWallCount = snap.ActiveIceWallCount;
        }
        if (iceWallExpired) RequestRemesh(RemeshWriter.Spells);
        if (snap.IsLevitating != 0)
        {
            lock (_heroInputLock)
            {
                _heroKinematicBody.Velocity = new SVector3(_heroKinematicBody.Velocity.X, snap.LevitationVerticalVelocity, _heroKinematicBody.Velocity.Z);
            }
        }
    }

    private void UpdateElementalMagicPresentation(in ElementalMagicSnapshot snapshot)
    {
        if (System.Environment.CurrentManagedThreadId != _mainThreadId) return;
        EnsureElementalMagicVisuals();
        if (_elementalMagicRoot == null) return;

        float simTime = (snapshot.LastMicroTick % 360000UL) / 60.0f;

        if (_runicAnchorNode != null && _runicAnchorMaterial != null)
        {
            bool anchorVisible = snapshot.Anchor.IsBound != 0;
            _runicAnchorNode.Visible = anchorVisible;
            if (anchorVisible)
            {
                _runicAnchorNode.Position = new GVector3(snapshot.Anchor.WorldPos.X, snapshot.Anchor.WorldPos.Y + (0.08f * MathF.Sin(simTime * 2.1f)), snapshot.Anchor.WorldPos.Z);
                _runicAnchorNode.Rotation = new GVector3(0.0f, simTime * 0.65f, 0.0f);
                _runicAnchorMaterial.SetShaderParameter(EmUniformEmissionStrength, 1.35f + (0.35f * MathF.Sin(simTime * 3.0f)));
                _runicAnchorMaterial.SetShaderParameter(EmUniformSimTime, simTime);
            }
        }

        if (_summonedFamiliarNode != null && _summonedFamiliarMaterial != null)
        {
            bool familiarVisible = snapshot.Familiar.Active != 0 && snapshot.Familiar.Aspect != ElementalAspect.None;
            _summonedFamiliarNode.Visible = familiarVisible;
            if (familiarVisible)
            {
                GetAspectColorRamp(snapshot.Familiar.Aspect, out GVector3 primary, out GVector3 secondary);
                _summonedFamiliarNode.Position = new GVector3(snapshot.Familiar.Position.X, snapshot.Familiar.Position.Y, snapshot.Familiar.Position.Z);
                _summonedFamiliarNode.Rotation = new GVector3(0.12f * MathF.Sin(simTime * 2.4f), simTime * 1.4f, 0.12f * MathF.Cos(simTime * 1.9f));
                _summonedFamiliarMaterial.SetShaderParameter(EmUniformPrimaryColor, primary);
                _summonedFamiliarMaterial.SetShaderParameter(EmUniformSecondaryColor, secondary);
                _summonedFamiliarMaterial.SetShaderParameter(EmUniformEmissionStrength, 1.45f);
                _summonedFamiliarMaterial.SetShaderParameter(EmUniformSimTime, simTime);
            }
        }

        if (_enemyWardSigilNode != null && _enemyWardSigilMaterial != null)
        {
            bool wardVisible = snapshot.NearestEnemyWard.Active != 0 && snapshot.NearestEnemyWard.WardStrength > 0.05f;
            _enemyWardSigilNode.Visible = wardVisible;
            if (wardVisible)
            {
                GetAspectColorRamp(snapshot.NearestEnemyWard.WardElement, out GVector3 primary, out GVector3 secondary);
                GVector3 heroPos = _cameraController != null ? _cameraController.HeroPosition : GVector3.Zero;
                GVector3 fwd = (_cameraController?.Camera != null && IsInstanceValid(_cameraController.Camera))
                    ? -_cameraController.Camera.GlobalTransform.Basis.Z
                    : new GVector3(0.0f, 0.0f, -1.0f);
                GVector3 fwdXz = new(fwd.X, 0.0f, fwd.Z);
                fwdXz = fwdXz.LengthSquared() > 1e-4f ? fwdXz.Normalized() : new GVector3(0.0f, 0.0f, -1.0f);
                float strengthScale = 0.85f + (Math.Clamp(snapshot.NearestEnemyWard.WardStrength, 0.0f, 1.0f) * 0.65f);
                float stateBoost = snapshot.NearestEnemyWard.State switch
                {
                    CounterPlayState.CounterStrike => 2.1f,
                    CounterPlayState.RaisingAlarm => 1.65f,
                    CounterPlayState.CastingWard => 1.25f,
                    _ => 0.8f
                };
                _enemyWardSigilNode.Position = heroPos + (fwdXz * 3.5f) + new GVector3(0.0f, 0.25f, 0.0f);
                _enemyWardSigilNode.Scale = new GVector3(strengthScale, 1.0f, strengthScale);
                _enemyWardSigilNode.Rotation = new GVector3(0.0f, -simTime * 1.15f, 0.0f);
                _enemyWardSigilMaterial.SetShaderParameter(EmUniformPrimaryColor, primary);
                _enemyWardSigilMaterial.SetShaderParameter(EmUniformSecondaryColor, secondary);
                _enemyWardSigilMaterial.SetShaderParameter(EmUniformEmissionStrength, stateBoost);
                _enemyWardSigilMaterial.SetShaderParameter(EmUniformSimTime, simTime);
            }
        }
    }

    private bool TryHandleElementalMagicCommand(string verb, string[] args, out string feedback)
    {
        if (string.IsNullOrWhiteSpace(verb)) { feedback = string.Empty; return false; }

        string cleanVerb = verb.Trim().TrimStart('/').ToLowerInvariant();
        ResolveElementalHeroOriginAndForward(out SVector3 heroPos, out SVector3 heroForward);
        ulong tick = _snapshotBuffer?.Current?.MicroTickIndex ?? (ulong)_currentSimMicroTick;

        switch (cleanVerb)
        {
            case "mark":
                bool markBound; float markMana;
                lock (_elementalMagicLock)
                {
                    _elementalMagicEngine ??= new Phase10BElementalMagicEngine();
                    markBound = _elementalMagicEngine.TryBindMarkAnchor(heroPos, _voxelWorld, tick);
                    _latestElementalMagicSnapshot = _elementalMagicEngine.Snapshot;
                    markMana = _latestElementalMagicSnapshot.Mana;
                }
                feedback = markBound
                    ? $"Bound Runic Anchor at ({heroPos.X:F1}, {heroPos.Y:F1}, {heroPos.Z:F1}) | Mana: {markMana:F0}"
                    : $"Failed to bind Runic Anchor (insufficient mana: {markMana:F0}).";
                return true;

            case "recall":
                bool recalled; SVector3 recalledPos; float recallMana;
                lock (_elementalMagicLock)
                {
                    _elementalMagicEngine ??= new Phase10BElementalMagicEngine();
                    recalled = _elementalMagicEngine.TryRecallToAnchor(out recalledPos, tick);
                    _latestElementalMagicSnapshot = _elementalMagicEngine.Snapshot;
                    recallMana = _latestElementalMagicSnapshot.Mana;
                }
                if (recalled) TeleportHero(new GVector3(recalledPos.X, recalledPos.Y, recalledPos.Z));
                feedback = recalled
                    ? $"Recalled to Runic Anchor ({recalledPos.X:F1}, {recalledPos.Y:F1}, {recalledPos.Z:F1}) | Mana: {recallMana:F0}"
                    : $"Recall failed (no bound anchor or insufficient mana: {recallMana:F0}).";
                return true;

            case "levitate":
                bool toggled, levActive; float levMana;
                lock (_elementalMagicLock)
                {
                    _elementalMagicEngine ??= new Phase10BElementalMagicEngine();
                    bool desired = _elementalMagicEngine.Snapshot.IsLevitating == 0;
                    if (args != null && args.Length >= 2)
                    {
                        string arg = args[1].ToLowerInvariant();
                        if (arg is "on" or "true" or "1") desired = true;
                        else if (arg is "off" or "false" or "0") desired = false;
                    }
                    toggled = _elementalMagicEngine.TryToggleLevitation(desired);
                    _latestElementalMagicSnapshot = _elementalMagicEngine.Snapshot;
                    levActive = _latestElementalMagicSnapshot.IsLevitating != 0;
                    levMana = _latestElementalMagicSnapshot.Mana;
                }
                feedback = toggled
                    ? $"Aether Levitation {(levActive ? "ENGAGED" : "DISENGAGED")} | Mana: {levMana:F0}"
                    : $"Aether Levitation denied (insufficient mana: {levMana:F0}).";
                return true;

            case "icewall":
                int width = (args != null && args.Length >= 2 && int.TryParse(args[1], out int pw)) ? Math.Clamp(pw, 1, 16) : 5;
                int height = (args != null && args.Length >= 3 && int.TryParse(args[2], out int ph)) ? Math.Clamp(ph, 1, 8) : 3;
                int placed, totalWalls;
                lock (_elementalMagicLock)
                {
                    _elementalMagicEngine ??= new Phase10BElementalMagicEngine();
                    placed = _elementalMagicEngine.TryConjureIceWall(_voxelWorld, heroPos, heroForward, width, height, 600UL, tick);
                    _latestElementalMagicSnapshot = _elementalMagicEngine.Snapshot;
                    totalWalls = _latestElementalMagicSnapshot.ActiveIceWallCount;
                    _lastElementalIceWallCount = totalWalls;
                }
                if (placed > 0) RequestRemesh(RemeshWriter.Spells);
                feedback = placed > 0
                    ? $"Conjured Solid-Ice Voxel Wall ({placed} blocks placed, {totalWalls} active)."
                    : "Ice Wall conjuration failed (blocked terrain or insufficient mana).";
                return true;

            case "summon":
                ElementalAspect summonAspect = ElementalAspect.Fire;
                if (args != null && args.Length >= 2 && !TryParseElementalAspect(args[1], out summonAspect))
                {
                    feedback = "Usage: summon <fire|frost|lightning|earth>";
                    return true;
                }
                if (summonAspect == ElementalAspect.None) summonAspect = ElementalAspect.Fire;
                SVector3 fwdXz = new(heroForward.X, 0.0f, heroForward.Z);
                fwdXz = fwdXz.LengthSquared() > 1e-4f ? SVector3.Normalize(fwdXz) : -SVector3.UnitZ;
                SVector3 spawnPos = heroPos + (fwdXz * 1.6f) + new SVector3(0.0f, 1.35f, 0.0f);
                bool summoned; float sumMana;
                lock (_elementalMagicLock)
                {
                    _elementalMagicEngine ??= new Phase10BElementalMagicEngine();
                    summoned = _elementalMagicEngine.TrySummonFamiliar(summonAspect, spawnPos, tick);
                    _latestElementalMagicSnapshot = _elementalMagicEngine.Snapshot;
                    sumMana = _latestElementalMagicSnapshot.Mana;
                }
                feedback = summoned
                    ? $"Summoned {summonAspect} Aether Familiar | Mana: {sumMana:F0}"
                    : $"Summon failed (insufficient mana: {sumMana:F0}).";
                return true;

            case "element":
                if (args == null || args.Length < 2 || !TryParseElementalAspect(args[1], out ElementalAspect elemAspect))
                {
                    feedback = "Usage: element <none|fire|frost|lightning|earth> [threat_dist]";
                    return true;
                }
                EnemyWardReactionState ward;
                lock (_elementalMagicLock)
                {
                    _elementalMagicEngine ??= new Phase10BElementalMagicEngine();
                    _elementalMagicEngine.SetPlayerActiveElement(elemAspect);
                    float dist = args.Length >= 3 && float.TryParse(args[2], out float d) ? Math.Max(0.5f, d) : 9.0f;
                    _elementalMagicEngine.RegisterOrUpdateEnemyReaction(elemAspect, dist, elemAspect != ElementalAspect.None);
                    _latestElementalMagicSnapshot = _elementalMagicEngine.Snapshot;
                    ward = _latestElementalMagicSnapshot.NearestEnemyWard;
                }
                feedback = $"Attuned player element: {elemAspect} | Enemy Ward: {ward.State} ({ward.WardElement}, {ward.WardStrength:P0})";
                return true;

            default:
                feedback = string.Empty;
                return false;
        }
    }

    private void ResolveElementalHeroOriginAndForward(out SVector3 heroPos, out SVector3 heroForward)
    {
        if (_cameraController?.Camera != null && IsInstanceValid(_cameraController.Camera))
        {
            GVector3 pos = _cameraController.HeroPosition;
            GVector3 fwd = -_cameraController.Camera.GlobalTransform.Basis.Z;
            heroPos = new SVector3(pos.X, pos.Y, pos.Z);
            heroForward = new SVector3(fwd.X, fwd.Y, fwd.Z);
            return;
        }
        lock (_heroInputLock) { heroPos = _heroKinematicBody.Position; }
        heroForward = -SVector3.UnitZ;
    }

    private static bool TryParseElementalAspect(string token, out ElementalAspect aspect)
    {
        aspect = token.Trim().ToLowerInvariant() switch
        {
            "none" or "clear" => ElementalAspect.None,
            "fire" or "pyre" => ElementalAspect.Fire,
            "frost" or "ice" or "rime" => ElementalAspect.Frost,
            "lightning" or "storm" or "arc" => ElementalAspect.Lightning,
            "earth" or "stone" or "granite" => ElementalAspect.Earth,
            _ => (ElementalAspect)255
        };
        if ((byte)aspect == 255) { aspect = ElementalAspect.None; return false; }
        return true;
    }

    private static void GetAspectColorRamp(ElementalAspect aspect, out GVector3 primary, out GVector3 secondary)
    {
        (primary, secondary) = aspect switch
        {
            ElementalAspect.Fire => (new GVector3(1.00f, 0.44f, 0.12f), new GVector3(0.84f, 0.16f, 0.08f)),
            ElementalAspect.Frost => (new GVector3(0.38f, 0.90f, 1.00f), new GVector3(0.14f, 0.56f, 0.88f)),
            ElementalAspect.Lightning => (new GVector3(0.84f, 0.80f, 1.00f), new GVector3(0.56f, 0.26f, 0.96f)),
            ElementalAspect.Earth => (new GVector3(0.42f, 0.64f, 0.32f), new GVector3(0.48f, 0.45f, 0.40f)),
            _ => (new GVector3(0.62f, 0.72f, 0.86f), new GVector3(0.32f, 0.42f, 0.56f))
        };
    }

    private void EnsureElementalMagicVisuals()
    {
        if (_elementalMagicRoot != null && IsInstanceValid(_elementalMagicRoot)) return;
        if (!IsInsideTree()) return;
        _elementalMagicRoot = new Node3D { Name = "ElementalMagicPresentationRoot" };
        AddChild(_elementalMagicRoot);

        _runicAnchorMaterial = CreateElementalBumpMaterial(new GVector3(0.36f, 0.86f, 1.00f), new GVector3(0.24f, 0.30f, 0.42f), 1.35f, 0.55f, 0.28f);
        _runicAnchorNode = CreateElementalNode("RunicAnchorObelisk", BuildRunicAnchorObeliskMesh(), _runicAnchorMaterial, true);
        _summonedFamiliarMaterial = CreateElementalBumpMaterial(new GVector3(1.00f, 0.44f, 0.12f), new GVector3(0.84f, 0.16f, 0.08f), 1.45f, 0.35f, 0.22f);
        _summonedFamiliarNode = CreateElementalNode("SummonedAetherFamiliar", BuildSummonedFamiliarMesh(), _summonedFamiliarMaterial, true);
        _enemyWardSigilMaterial = CreateElementalBumpMaterial(new GVector3(0.84f, 0.80f, 1.00f), new GVector3(0.56f, 0.26f, 0.96f), 1.25f, 0.45f, 0.26f);
        _enemyWardSigilNode = CreateElementalNode("EnemyElementalWardSigil", BuildEnemyWardSigilRingMesh(), _enemyWardSigilMaterial, false);
    }

    private MeshInstance3D CreateElementalNode(string name, ArrayMesh mesh, ShaderMaterial mat, bool castShadow)
    {
        var mi = new MeshInstance3D { Name = name, Mesh = mesh, MaterialOverride = mat, CastShadow = castShadow ? GeometryInstance3D.ShadowCastingSetting.On : GeometryInstance3D.ShadowCastingSetting.Off, Visible = false };
        _elementalMagicRoot!.AddChild(mi);
        return mi;
    }

    private static ShaderMaterial CreateElementalBumpMaterial(GVector3 primary, GVector3 secondary, float emissionStrength, float metallic, float roughness)
    {
        var mat = new ShaderMaterial { Shader = new Shader { Code = """
shader_type spatial;
render_mode depth_draw_opaque, cull_back, diffuse_burley;
uniform vec3 u_primary_color = vec3(0.38, 0.88, 1.0);
uniform vec3 u_secondary_color = vec3(0.18, 0.42, 0.68);
uniform float u_emission_strength = 1.2;
uniform float u_metallic = 0.45;
uniform float u_roughness = 0.28;
uniform float u_sim_time = 0.0;
varying vec3 v_local_pos; varying vec3 v_tang_view; varying vec3 v_bitang_view;
float runic_relief_h(vec3 p) { return sin(p.x * 22.0 + p.z * 18.0) * cos(p.y * 24.0) * 0.55 + cos(p.x * 53.0 - p.y * 47.0 + u_sim_time * 0.8) * 0.30 + sin(p.z * 89.0 + p.y * 73.0) * 0.15; }
void vertex() {
    v_local_pos = VERTEX; vec3 n = normalize(NORMAL);
    vec3 tang = normalize(cross(abs(n.y) < 0.92 ? vec3(0.0, 1.0, 0.0) : vec3(1.0, 0.0, 0.0), n));
    v_tang_view = normalize((MODELVIEW_MATRIX * vec4(tang, 0.0)).xyz);
    v_bitang_view = normalize((MODELVIEW_MATRIX * vec4(cross(n, tang), 0.0)).xyz);
}
void fragment() {
    float h0 = runic_relief_h(v_local_pos);
    float hx = runic_relief_h(v_local_pos + vec3(0.006, 0.0, 0.0));
    float hy = runic_relief_h(v_local_pos + vec3(0.0, 0.006, 0.0));
    NORMAL = normalize(NORMAL - normalize(v_tang_view) * ((hx - h0) * 3.4) - normalize(v_bitang_view) * ((hy - h0) * 3.4));
    float band = clamp(0.5 + 0.5 * h0, 0.0, 1.0);
    ALBEDO = mix(u_secondary_color, u_primary_color, band);
    METALLIC = u_metallic; ROUGHNESS = clamp(u_roughness - h0 * 0.05, 0.08, 0.92); SPECULAR = 0.72;
    EMISSION = u_primary_color * (u_emission_strength * (0.45 + 0.55 * band));
}
""" } };
        mat.SetShaderParameter(EmUniformPrimaryColor, primary);
        mat.SetShaderParameter(EmUniformSecondaryColor, secondary);
        mat.SetShaderParameter(EmUniformEmissionStrength, emissionStrength);
        mat.SetShaderParameter("u_metallic", metallic);
        mat.SetShaderParameter("u_roughness", roughness);
        return mat;
    }

    private static ArrayMesh BuildRunicAnchorObeliskMesh()
    {
        var st = new SurfaceTool(); st.Begin(Mesh.PrimitiveType.Triangles);
        AddElementalCwBox(st, new GVector3(-0.34f, 0.00f, -0.34f), new GVector3(0.34f, 0.16f, 0.34f));
        AddElementalCwBox(st, new GVector3(-0.24f, 0.16f, -0.24f), new GVector3(0.24f, 0.34f, 0.24f));
        AddElementalCwBox(st, new GVector3(-0.15f, 0.34f, -0.15f), new GVector3(0.15f, 1.18f, 0.15f));
        AddElementalCwBox(st, new GVector3(-0.09f, 1.18f, -0.09f), new GVector3(0.09f, 1.56f, 0.09f));
        AddElementalCwBox(st, new GVector3(-0.18f, 1.66f, -0.06f), new GVector3(0.18f, 1.84f, 0.06f));
        AddElementalCwBox(st, new GVector3(-0.06f, 1.66f, -0.18f), new GVector3(0.06f, 1.84f, 0.18f));
        return st.Commit();
    }

    private static ArrayMesh BuildSummonedFamiliarMesh()
    {
        var st = new SurfaceTool(); st.Begin(Mesh.PrimitiveType.Triangles);
        AddElementalCwBox(st, new GVector3(-0.16f, -0.16f, -0.16f), new GVector3(0.16f, 0.16f, 0.16f));
        AddElementalCwBox(st, new GVector3(-0.10f, 0.16f, -0.10f), new GVector3(0.10f, 0.30f, 0.10f));
        AddElementalCwBox(st, new GVector3(-0.10f, -0.30f, -0.10f), new GVector3(0.10f, -0.16f, 0.10f));
        AddElementalCwBox(st, new GVector3(-0.32f, -0.05f, -0.08f), new GVector3(-0.18f, 0.14f, 0.08f));
        AddElementalCwBox(st, new GVector3(0.18f, -0.05f, -0.08f), new GVector3(0.32f, 0.14f, 0.08f));
        return st.Commit();
    }

    private static ArrayMesh BuildEnemyWardSigilRingMesh()
    {
        var st = new SurfaceTool(); st.Begin(Mesh.PrimitiveType.Triangles);
        const int segments = 12;
        const float radius = 1.15f;
        for (int i = 0; i < segments; i++)
        {
            float angle = (i / (float)segments) * MathF.Tau;
            float cx = MathF.Cos(angle) * radius, cz = MathF.Sin(angle) * radius;
            float halfH = (i % 3 == 0) ? 0.14f : 0.08f;
            AddElementalCwBox(st, new GVector3(cx - 0.10f, -halfH, cz - 0.10f), new GVector3(cx + 0.10f, halfH, cz + 0.10f));
        }
        return st.Commit();
    }

    private static void AddElementalCwBox(SurfaceTool st, GVector3 min, GVector3 max)
    {
        GVector3 p000 = new(min.X, min.Y, min.Z), p100 = new(max.X, min.Y, min.Z), p110 = new(max.X, max.Y, min.Z), p010 = new(min.X, max.Y, min.Z);
        GVector3 p001 = new(min.X, min.Y, max.Z), p101 = new(max.X, min.Y, max.Z), p111 = new(max.X, max.Y, max.Z), p011 = new(min.X, max.Y, max.Z);
        GVector2 u00 = new(0f, 0f), u10 = new(1f, 0f), u11 = new(1f, 1f), u01 = new(0f, 1f);
        AddElementalCwQuad(st, p000, u00, p010, u01, p110, u11, p100, u10, GVector3.Forward);
        AddElementalCwQuad(st, p101, u00, p111, u01, p011, u11, p001, u10, GVector3.Back);
        AddElementalCwQuad(st, p001, u00, p011, u01, p010, u11, p000, u10, GVector3.Left);
        AddElementalCwQuad(st, p100, u00, p110, u01, p111, u11, p101, u10, GVector3.Right);
        AddElementalCwQuad(st, p010, u00, p011, u01, p111, u11, p110, u10, GVector3.Up);
        AddElementalCwQuad(st, p001, u00, p000, u01, p100, u11, p101, u10, GVector3.Down);
    }

    private static void AddElementalCwQuad(SurfaceTool st, GVector3 v0, GVector2 uv0, GVector3 v1, GVector2 uv1, GVector3 v2, GVector2 uv2, GVector3 v3, GVector2 uv3, GVector3 n)
    {
        EmitCwTri(st, v0, uv0, v1, uv1, v2, uv2, n);
        EmitCwTri(st, v0, uv0, v2, uv2, v3, uv3, n);
        static void EmitCwTri(SurfaceTool s, GVector3 a, GVector2 ua, GVector3 b, GVector2 ub, GVector3 c, GVector2 uc, GVector3 outN)
        {
            bool isCw = (b - a).Cross(c - a).Dot(outN) < 0.0f;
            s.SetNormal(outN); s.SetUV(ua); s.AddVertex(a);
            s.SetNormal(outN); s.SetUV(isCw ? ub : uc); s.AddVertex(isCw ? b : c);
            s.SetNormal(outN); s.SetUV(isCw ? uc : ub); s.AddVertex(isCw ? c : b);
        }
    }
}
