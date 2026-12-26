using System;
using System.Collections.Concurrent;
using System.Globalization;
using Godot;
using Chimera.Core.Macro.Events;
using Chimera.Core.Presentation;

namespace Chimera.Presentation.Godot.World;

/// <summary>
/// Presentation &amp; 60 Hz simulation bridge for the Planetary Collision / Mirror Server-Merge
/// Endgame &amp; Heart-of-the-Planet Dragon Egg Second Sun in <c>TEST SEED 3249654f4f44954</c>.
/// Uses lock-free <see cref="DoubleBufferedSnapshot{T}"/>, pre-allocated scratch buffers (0B steady-state GC),
/// and procedural <c>ArrayMesh</c> sky-anchor geometry with <c>CullModeEnum.Back</c> + Godot CW winding.
/// </summary>
public partial class MainWorld
{
    private enum PlanetaryCollisionRequestKind : byte { Start = 0, Unite = 1, Strike = 2, Reset = 3 }
    private readonly record struct PlanetaryCollisionRequest(PlanetaryCollisionRequestKind Kind, float Value = 0.0f, bool Flag = true);

    public sealed class PlanetaryCollisionSnapshotFrame
    {
        public CollidingPlanetState Planet;
        public WorldTribeAllianceState Alliance;
        public Vector3 SkyAnchorOrigin;
        public bool Initialized;
    }

    private const float CollisionFixedDtSeconds = 1.0f / 60.0f;
    private const float SkyAnchorAltitudeMeters = 140.0f;
    private const float SkyAnchorNorthOffsetMeters = 160.0f;

    private readonly PlanetaryCollisionAndDragonHeartEngine _planetaryCollisionEngine = new();
    private readonly ConcurrentQueue<PlanetaryCollisionRequest> _pendingCollisionRequests = new();
    private readonly PlanetaryCollisionSnapshotFrame[] _collisionSnapshotBuffers =
    {
        new PlanetaryCollisionSnapshotFrame(),
        new PlanetaryCollisionSnapshotFrame()
    };
    private DoubleBufferedSnapshot<PlanetaryCollisionSnapshotFrame>? _collisionSnapshotBuffer;
    private int _collisionSnapshotBufIdx;
    private WorldTribeAllianceState _collisionTribeAlliance = WorldTribeAllianceState.CreateDefault();
    private Vector3 _collisionSkyAnchorPos;
    private bool _planetaryCollisionInitialized;

    // Main-thread procedural MeshInstance3D sky-anchor nodes (zero BoxMesh/SphereMesh; strict CW + cull_back)
    private Node3D? _collisionSkyAnchorRoot;
    private MeshInstance3D? _mirrorPlanetMesh;
    private StandardMaterial3D? _mirrorPlanetMaterial;
    private MeshInstance3D? _asteroidBeltMesh;
    private StandardMaterial3D? _asteroidBeltMaterial;
    private MeshInstance3D? _secondSunEggMesh;
    private StandardMaterial3D? _secondSunEggMaterial;
    private OmniLight3D? _secondSunLight;

    /// <summary>Latest lock-free snapshot of the Planetary Collision &amp; Dragon Egg Second Sun state.</summary>
    public PlanetaryCollisionSnapshotFrame? LatestPlanetaryCollisionSnapshot =>
        _collisionSnapshotBuffer?.Current;

    private void InitializePlanetaryCollision()
    {
        ulong seed = _config.Seed != 0 ? _config.Seed : 0x3249654F4F44954UL;
        _planetaryCollisionEngine.Reset(seed ^ 0xD4A90E66UL);
        _collisionTribeAlliance = WorldTribeAllianceState.CreateDefault();

        int ax = (int)MathF.Floor(_shelterCenterPos.X);
        int az = (int)MathF.Floor(_shelterCenterPos.Z);
        int surfY = _stratigraphy != null ? _stratigraphy.GetSurfaceElevation(ax, az) : (int)MathF.Floor(_shelterCenterPos.Y);
        _collisionSkyAnchorPos = new Vector3(_shelterCenterPos.X, surfY + SkyAnchorAltitudeMeters, _shelterCenterPos.Z - SkyAnchorNorthOffsetMeters);

        _collisionSnapshotBuffer ??= new DoubleBufferedSnapshot<PlanetaryCollisionSnapshotFrame>(_collisionSnapshotBuffers[0]);
        PublishPlanetaryCollisionSnapshot();
        _planetaryCollisionInitialized = true;

        if (System.Environment.CurrentManagedThreadId == _mainThreadId) EnsurePlanetaryCollisionVisuals();
        else if (IsInsideTree()) Callable.From(EnsurePlanetaryCollisionVisuals).CallDeferred();
    }

    private void StepPlanetaryCollision(ulong microTickIndex)
    {
        if (!_planetaryCollisionInitialized) InitializePlanetaryCollision();

        while (_pendingCollisionRequests.TryDequeue(out var req))
        {
            switch (req.Kind)
            {
                case PlanetaryCollisionRequestKind.Start:
                    _planetaryCollisionEngine.StartCollision(isMirrorServerMerge: req.Flag);
                    break;
                case PlanetaryCollisionRequestKind.Unite:
                {
                    float delta = req.Value > 0.0f ? req.Value : 1.0f;
                    _collisionTribeAlliance.AdvancePledges(delta, delta, delta, delta);
                    _planetaryCollisionEngine.SetAlliance(in _collisionTribeAlliance);
                    break;
                }
                case PlanetaryCollisionRequestKind.Strike:
                {
                    float power = req.Value > 0.0f ? req.Value : 0.55f;
                    _planetaryCollisionEngine.StrikeMirrorCoreAnchor(power, in _collisionTribeAlliance);
                    break;
                }
                case PlanetaryCollisionRequestKind.Reset:
                    ulong seed = _config.Seed != 0 ? _config.Seed : 0x3249654F4F44954UL;
                    _planetaryCollisionEngine.Reset(seed ^ 0xD4A90E66UL);
                    _collisionTribeAlliance = WorldTribeAllianceState.CreateDefault();
                    break;
            }
        }

        _planetaryCollisionEngine.StepCollisionTick(microTickIndex, in _collisionTribeAlliance, CollisionFixedDtSeconds);
        PublishPlanetaryCollisionSnapshot();
    }

    /// <summary>
    /// Godot main-thread render hook: updates sky-anchor <see cref="MeshInstance3D"/> visuals for the
    /// approaching mirror planet, post-shatter orbital asteroid belt, and glowing Second-Sun Dragon Egg.
    /// </summary>
    public void RenderPlanetaryCollision()
    {
        if (_collisionSnapshotBuffer == null) return;
        EnsurePlanetaryCollisionVisuals();
        if (_collisionSkyAnchorRoot == null) return;

        PlanetaryCollisionSnapshotFrame snap = _collisionSnapshotBuffer.Current;
        if (!snap.Initialized) return;

        ref readonly CollidingPlanetState p = ref snap.Planet;
        bool anyVisible = p.IsActive || p.AsteroidBeltFormed || p.SecondSunDragonEggRevealed;
        _collisionSkyAnchorRoot.Visible = anyVisible;
        if (!anyVisible) return;

        _collisionSkyAnchorRoot.Position = snap.SkyAnchorOrigin;

        if (_mirrorPlanetMesh != null)
        {
            bool showMirror = p.IsActive && !p.AsteroidBeltFormed && p.Outcome == PlanetaryCollisionOutcome.Pending;
            _mirrorPlanetMesh.Visible = showMirror;
            if (showMirror)
            {
                float distNorm = Math.Clamp(p.ApproachDistanceKm / PlanetaryCollisionAndDragonHeartEngine.DefaultInitialDistanceKm, 0.0f, 1.0f);
                float apparentScale = 1.0f + (1.85f * (1.0f - distNorm));
                _mirrorPlanetMesh.Position = new Vector3(0.0f, 95.0f * distNorm, -180.0f * distNorm);
                _mirrorPlanetMesh.Scale = new Vector3(apparentScale, apparentScale, apparentScale);
                _mirrorPlanetMesh.Rotation = new Vector3(0.18f, p.LastTickIndex * 0.0045f, 0.0f);

                if (_mirrorPlanetMaterial != null)
                {
                    float crackGlow = 1.0f - p.MirrorAnchorIntegrity01;
                    _mirrorPlanetMaterial.Emission = new Color(0.55f + (0.45f * crackGlow), 0.15f + (0.35f * crackGlow), 0.68f - (0.38f * crackGlow));
                    _mirrorPlanetMaterial.EmissionEnergyMultiplier = 0.8f + (2.4f * crackGlow);
                }
            }
        }

        if (_asteroidBeltMesh != null)
        {
            _asteroidBeltMesh.Visible = p.AsteroidBeltFormed;
            if (p.AsteroidBeltFormed)
            {
                float beltScale = 0.35f + (0.65f * Math.Clamp(p.BeltFormationProgress01, 0.0f, 1.0f));
                _asteroidBeltMesh.Scale = new Vector3(beltScale, beltScale, beltScale);
                _asteroidBeltMesh.Rotation = new Vector3(0.22f, p.LastTickIndex * 0.006f, 0.08f);
            }
        }

        if (_secondSunEggMesh != null)
        {
            _secondSunEggMesh.Visible = p.SecondSunDragonEggRevealed;
            if (p.SecondSunDragonEggRevealed)
            {
                float lum = Math.Clamp(p.SecondSunLuminosity01, 0.0f, 1.5f);
                float eggScale = 0.85f + (0.25f * lum);
                _secondSunEggMesh.Scale = new Vector3(eggScale, eggScale, eggScale);
                _secondSunEggMesh.Rotation = new Vector3(0.0f, p.LastTickIndex * 0.008f, 0.0f);
                if (_secondSunEggMaterial != null) _secondSunEggMaterial.EmissionEnergyMultiplier = 2.5f + (4.5f * lum);
            }
        }

        if (_secondSunLight != null)
        {
            _secondSunLight.Visible = p.SecondSunDragonEggRevealed;
            if (p.SecondSunDragonEggRevealed) _secondSunLight.LightEnergy = 3.0f + (5.0f * p.SecondSunLuminosity01);
        }
    }

    private bool TryHandlePlanetaryCollisionCommand(string cmd)
    {
        if (string.IsNullOrWhiteSpace(cmd)) return false;

        string[] parts = cmd.Trim().Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length == 0) return false;

        string verb = parts[0].ToLowerInvariant();
        if (verb != "/collision" && verb != "collision") return false;
        if (!_planetaryCollisionInitialized) InitializePlanetaryCollision();

        string sub = parts.Length >= 2 ? parts[1].ToLowerInvariant() : "status";
        switch (sub)
        {
            case "start":
            {
                bool mirrorMerge = parts.Length < 3 || !parts[2].Equals("normal", StringComparison.OrdinalIgnoreCase);
                _pendingCollisionRequests.Enqueue(new PlanetaryCollisionRequest(PlanetaryCollisionRequestKind.Start, Flag: mirrorMerge));
                _commandChat?.AddLogMessage($"[color=#ff7043]☄️ Planetary Collision:[/color] {(mirrorMerge ? "Mirror Server-Merge" : "Standard")} convergence initiated! Run /collision unite then /collision strike.");
                return true;
            }
            case "unite":
            {
                float delta = parts.Length >= 3 && float.TryParse(parts[2], NumberStyles.Float, CultureInfo.InvariantCulture, out float parsed) ? Math.Clamp(parsed, 0.05f, 1.0f) : 1.0f;
                _pendingCollisionRequests.Enqueue(new PlanetaryCollisionRequest(PlanetaryCollisionRequestKind.Unite, Value: delta));
                _commandChat?.AddLogMessage($"[color=#ffd54f]🤝 Tribe Alliance:[/color] Dwarf, Elf, Human & Nomad pledges advanced (+{delta:P0}).");
                return true;
            }
            case "strike":
            {
                float power = parts.Length >= 3 && float.TryParse(parts[2], NumberStyles.Float, CultureInfo.InvariantCulture, out float parsed) ? Math.Clamp(parsed, 0.05f, 5.0f) : 0.55f;
                _pendingCollisionRequests.Enqueue(new PlanetaryCollisionRequest(PlanetaryCollisionRequestKind.Strike, Value: power));
                var snap = _collisionSnapshotBuffer?.Current;
                if (snap != null && snap.Alliance.CombinedUnity01 < PlanetaryCollisionAndDragonHeartEngine.MinUnityRequiredToBreach)
                    _commandChat?.AddLogMessage($"[color=#ef5350]🛡️ Mirror Barrier Held:[/color] CombinedUnity {snap.Alliance.CombinedUnity01:P0} < {PlanetaryCollisionAndDragonHeartEngine.MinUnityRequiredToBreach:P0}. Run /collision unite first!");
                else
                    _commandChat?.AddLogMessage($"[color=#ffca28]⚡ Mirror Core Strike:[/color] Discharged {power:F2} unified alliance power into the Mirror Core Anchor!");
                return true;
            }
            case "reset":
                _pendingCollisionRequests.Enqueue(new PlanetaryCollisionRequest(PlanetaryCollisionRequestKind.Reset));
                _commandChat?.AddLogMessage("[color=#b0bec5]↺ Planetary Collision:[/color] Resetting endgame collision & Dragon Egg state.");
                return true;
            case "status":
            default:
            {
                var snap = _collisionSnapshotBuffer?.Current;
                if (snap == null) { _commandChat?.AddLogMessage("[color=#b0bec5]☄️ Planetary Collision:[/color] Snapshot unavailable."); return true; }
                ref readonly CollidingPlanetState p = ref snap.Planet;
                ref readonly WorldTribeAllianceState a = ref snap.Alliance;
                _commandChat?.AddLogMessage(
                    $"[color=#4fc3f7]☄️ Collision Status:[/color] Active={p.IsActive} | Merge={p.IsMirrorServerMerge} | Outcome={p.Outcome} | Dist={p.ApproachDistanceKm:F0}km | Quake={p.TidalQuakeIntensity01:P0} | Home={p.HomeAnchorIntegrity01:P0} | Mirror={p.MirrorAnchorIntegrity01:P0} | Belt={p.AsteroidBeltFormed} | DragonSun={p.SecondSunDragonEggRevealed} ({p.SecondSunLuminosity01:P0})\n" +
                    $"[color=#ffd54f]🤝 Tribe Unity:[/color] D={a.DwarfPledge01:P0} E={a.ElfPledge01:P0} H={a.HumanPledge01:P0} N={a.NomadPledge01:P0} | Combined={a.CombinedUnity01:P0}");
                return true;
            }
        }
    }

    private void PublishPlanetaryCollisionSnapshot()
    {
        if (_collisionSnapshotBuffer == null) return;
        _collisionSnapshotBufIdx ^= 1;
        PlanetaryCollisionSnapshotFrame frame = _collisionSnapshotBuffers[_collisionSnapshotBufIdx];
        frame.Planet = _planetaryCollisionEngine.State;
        frame.Alliance = _planetaryCollisionEngine.Alliance;
        frame.SkyAnchorOrigin = _collisionSkyAnchorPos;
        frame.Initialized = true;
        _collisionSnapshotBuffer.Publish(frame);
    }

    private void EnsurePlanetaryCollisionVisuals()
    {
        if (_collisionSkyAnchorRoot != null || !IsInsideTree()) return;

        _collisionSkyAnchorRoot = new Node3D
        {
            Name = "PlanetaryCollisionSkyAnchor",
            Position = _collisionSkyAnchorPos,
            Visible = false
        };
        AddChild(_collisionSkyAnchorRoot);

        _mirrorPlanetMaterial = new StandardMaterial3D
        {
            AlbedoColor = new Color(0.28f, 0.16f, 0.42f),
            EmissionEnabled = true,
            Emission = new Color(0.62f, 0.22f, 0.72f),
            EmissionEnergyMultiplier = 1.1f,
            VertexColorUseAsAlbedo = true,
            CullMode = BaseMaterial3D.CullModeEnum.Back,
            DepthDrawMode = BaseMaterial3D.DepthDrawModeEnum.OpaqueOnly
        };
        _mirrorPlanetMesh = new MeshInstance3D
        {
            Name = "ApproachingMirrorPlanet",
            Mesh = BuildProceduralGeodesicOrbMesh(radius: 26.0f, rings: 8, segments: 14, new Color(0.35f, 0.20f, 0.48f), new Color(0.85f, 0.30f, 0.55f)),
            MaterialOverride = _mirrorPlanetMaterial,
            Visible = false
        };
        _collisionSkyAnchorRoot.AddChild(_mirrorPlanetMesh);

        _asteroidBeltMaterial = new StandardMaterial3D
        {
            AlbedoColor = new Color(0.45f, 0.42f, 0.48f),
            EmissionEnabled = true,
            Emission = new Color(0.35f, 0.22f, 0.18f),
            EmissionEnergyMultiplier = 0.45f,
            VertexColorUseAsAlbedo = true,
            CullMode = BaseMaterial3D.CullModeEnum.Back,
            DepthDrawMode = BaseMaterial3D.DepthDrawModeEnum.OpaqueOnly
        };
        _asteroidBeltMesh = new MeshInstance3D
        {
            Name = "OrbitalAsteroidBelt",
            Mesh = BuildProceduralAsteroidBeltMesh(majorRadius: 48.0f, chunkCount: 28),
            MaterialOverride = _asteroidBeltMaterial,
            Visible = false
        };
        _collisionSkyAnchorRoot.AddChild(_asteroidBeltMesh);

        _secondSunEggMaterial = new StandardMaterial3D
        {
            AlbedoColor = new Color(1.0f, 0.72f, 0.24f),
            EmissionEnabled = true,
            Emission = new Color(1.0f, 0.62f, 0.16f),
            EmissionEnergyMultiplier = 4.0f,
            VertexColorUseAsAlbedo = true,
            CullMode = BaseMaterial3D.CullModeEnum.Back,
            DepthDrawMode = BaseMaterial3D.DepthDrawModeEnum.OpaqueOnly
        };
        _secondSunEggMesh = new MeshInstance3D
        {
            Name = "SecondSunDragonEgg",
            Mesh = BuildProceduralGeodesicOrbMesh(radius: 11.5f, rings: 7, segments: 12, new Color(1.0f, 0.85f, 0.35f), new Color(1.0f, 0.42f, 0.12f), verticalStretch: 1.35f),
            MaterialOverride = _secondSunEggMaterial,
            Visible = false
        };
        _collisionSkyAnchorRoot.AddChild(_secondSunEggMesh);

        _secondSunLight = new OmniLight3D
        {
            Name = "SecondSunDragonEggLight",
            LightColor = new Color(1.0f, 0.76f, 0.38f),
            LightEnergy = 4.5f,
            OmniRange = 360.0f,
            Visible = false
        };
        _collisionSkyAnchorRoot.AddChild(_secondSunLight);
    }

    // --- Procedural CW-Wound ArrayMesh Geometry Builders (zero BoxMesh/SphereMesh) ---

    private static ArrayMesh BuildProceduralGeodesicOrbMesh(
        float radius,
        int rings,
        int segments,
        Color poleColor,
        Color equatorColor,
        float verticalStretch = 1.0f)
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);

        for (int r = 0; r < rings; r++)
        {
            float v0 = (float)r / rings;
            float v1 = (float)(r + 1) / rings;
            float phi0 = v0 * MathF.PI;
            float phi1 = v1 * MathF.PI;
            float eq0 = MathF.Sin(phi0);
            float eq1 = MathF.Sin(phi1);
            Color c0 = poleColor.Lerp(equatorColor, eq0);
            Color c1 = poleColor.Lerp(equatorColor, eq1);

            for (int s = 0; s < segments; s++)
            {
                float th0 = ((float)s / segments) * MathF.Tau;
                float th1 = ((float)(s + 1) / segments) * MathF.Tau;

                Vector3 p00 = SpherePoint(radius, phi0, th0, verticalStretch);
                Vector3 p10 = SpherePoint(radius, phi0, th1, verticalStretch);
                Vector3 p01 = SpherePoint(radius, phi1, th0, verticalStretch);
                Vector3 p11 = SpherePoint(radius, phi1, th1, verticalStretch);

                Vector3 n0 = ((p00 + p10 + p01 + p11) * 0.25f).Normalized();
                if (r > 0) EmitTriCollisionCw(st, p00, p10, p11, n0, c0);
                if (r < rings - 1) EmitTriCollisionCw(st, p00, p11, p01, n0, c1);
            }
        }

        return st.Commit();
    }

    private static ArrayMesh BuildProceduralAsteroidBeltMesh(float majorRadius, int chunkCount)
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);

        Color rockDark = new(0.36f, 0.33f, 0.38f);
        Color rockOre = new(0.68f, 0.45f, 0.28f);

        for (int i = 0; i < chunkCount; i++)
        {
            float t = (float)i / chunkCount;
            float ang = t * MathF.Tau;
            float radialJitter = (((i * 37) % 11) - 5) * 1.4f;
            float heightJitter = (((i * 53) % 9) - 4) * 0.9f;
            float r = majorRadius + radialJitter;
            Vector3 center = new(MathF.Cos(ang) * r, heightJitter, MathF.Sin(ang) * r);
            float sz = 1.8f + ((i % 4) * 0.75f);
            Color col = (i % 3 == 0) ? rockOre : rockDark;

            EmitAsteroidOctaCw(st, center, sz, sz * 0.72f, col);
        }

        return st.Commit();
    }

    private static Vector3 SpherePoint(float radius, float phi, float theta, float verticalStretch)
    {
        float sinPhi = MathF.Sin(phi);
        return new Vector3(
            radius * sinPhi * MathF.Cos(theta),
            radius * MathF.Cos(phi) * verticalStretch,
            radius * sinPhi * MathF.Sin(theta));
    }

    private static void EmitAsteroidOctaCw(SurfaceTool st, Vector3 center, float rx, float ry, Color col)
    {
        Vector3 top = center + new Vector3(0.0f, ry, 0.0f);
        Vector3 bot = center + new Vector3(0.0f, -ry, 0.0f);
        Vector3 p0 = center + new Vector3(rx, 0.0f, 0.0f);
        Vector3 p1 = center + new Vector3(0.0f, 0.0f, rx);
        Vector3 p2 = center + new Vector3(-rx, 0.0f, 0.0f);
        Vector3 p3 = center + new Vector3(0.0f, 0.0f, -rx);

        EmitTriCollisionCw(st, top, p0, p1, new Vector3(1.0f, 0.7f, 1.0f).Normalized(), col);
        EmitTriCollisionCw(st, top, p1, p2, new Vector3(-1.0f, 0.7f, 1.0f).Normalized(), col);
        EmitTriCollisionCw(st, top, p2, p3, new Vector3(-1.0f, 0.7f, -1.0f).Normalized(), col);
        EmitTriCollisionCw(st, top, p3, p0, new Vector3(1.0f, 0.7f, -1.0f).Normalized(), col);

        EmitTriCollisionCw(st, bot, p1, p0, new Vector3(1.0f, -0.7f, 1.0f).Normalized(), col);
        EmitTriCollisionCw(st, bot, p2, p1, new Vector3(-1.0f, -0.7f, 1.0f).Normalized(), col);
        EmitTriCollisionCw(st, bot, p3, p2, new Vector3(-1.0f, -0.7f, -1.0f).Normalized(), col);
        EmitTriCollisionCw(st, bot, p0, p3, new Vector3(1.0f, -0.7f, -1.0f).Normalized(), col);
    }

    private static void EmitTriCollisionCw(SurfaceTool st, Vector3 a, Vector3 b, Vector3 c, Vector3 outwardNormal, Color col)
    {
        Vector3 cross = (b - a).Cross(c - a);
        if (cross.Dot(outwardNormal) > 0.0f)
        {
            (b, c) = (c, b);
        }

        st.SetColor(col); st.SetNormal(outwardNormal); st.AddVertex(a);
        st.SetColor(col); st.SetNormal(outwardNormal); st.AddVertex(b);
        st.SetColor(col); st.SetNormal(outwardNormal); st.AddVertex(c);
    }
}
