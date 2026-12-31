using System;
using Godot;
using Chimera.Core.HollowEarthRadial;
using Chimera.Core.Physics;
using Chimera.Core.Voxels;
using Chimera.Presentation.Godot.Camera;
using GColor = Godot.Color;
using GVector3 = Godot.Vector3;
using SVector3 = System.Numerics.Vector3;

namespace Chimera.Presentation.Godot.World;

/// <summary>
/// Overworld (0, surfaceY, 0) massive bright portal beacon &amp; Abyssal Pure Blue Mana Lake &lt;-&gt;
/// isolated Hollow Earth dimension bridge. Preserves standalone <c>--radial-hollow-earth</c> mode untouched.
/// </summary>
public partial class MainWorld
{
    private bool _isInsidePortalHollowEarthDimension;
    private bool _hollowPortalBridgeInitialized;
    private HollowEarthPortalBeacon _hollowPortalBeacon;
    private HollowEarthPortalTravelerState _hollowPortalTraveler;

    // Saved Overworld environment state for clean restoration on return from Hollow Earth
    private bool _savedOverworldEnvCaptured;
    private global::Godot.Environment.BGMode _savedBgMode;
    private GColor _savedBgColor;
    private global::Godot.Environment.AmbientSource _savedAmbientSource;
    private GColor _savedAmbientColor;
    private float _savedAmbientEnergy;
    private float _savedAmbientSkyContrib;
    private bool _savedFogEnabled;
    private GColor _savedFogColor;
    private float _savedFogDensity;
    private float _savedFogSkyAffect;
    private float _savedCameraFar = 1200.0f;

    // Massive bright portal beacon visuals (Overworld + Hollow Earth twin)
    private Node3D? _overworldHollowPortalRoot;
    private MeshInstance3D? _overworldHollowPortalColumnMesh;
    private MeshInstance3D? _overworldHollowPortalRingMesh;
    private OmniLight3D? _overworldHollowPortalLight;

    private Node3D? _hollowTwinPortalRoot;
    private MeshInstance3D? _hollowTwinPortalColumnMesh;
    private MeshInstance3D? _hollowTwinPortalRingMesh;
    private OmniLight3D? _hollowTwinPortalLight;
    private ShaderMaterial? _hollowPortalBeaconShaderMat;

    private bool IsRadialHollowEarthActive => _isRadialHollowEarthMode || _isInsidePortalHollowEarthDimension;

    private void EnsureHollowPortalBridgeInitialized()
    {
        if (_hollowPortalBridgeInitialized || _isRadialHollowEarthMode) return;
        ulong seed = _config.Seed != 0 ? _config.Seed : HollowEarthSeedMirror.CanonicalTestSeed;
        _hollowPortalBeacon = HollowEarthPortalBeacon.CreateFullScale(seed: seed);
        _hollowPortalTraveler = HollowEarthPortalTravelerState.CreateInOverworld(0UL);
        _hollowPortalBridgeInitialized = true;
    }

    private void StepOverworldHollowPortalBridge()
    {
        if (_isRadialHollowEarthMode || _isPaused || _isAutomatedCaptureRun) return;
        if (_cameraController == null || _voxelWorld == null) return;

        EnsureHollowPortalBridgeInitialized();

        ulong microTick = _snapshotBuffer?.Current?.MicroTickIndex ?? (ulong)_currentSimMicroTick;
        RadialBodyState body;

        if (_hollowPortalTraveler.Domain == HollowEarthRealmDomain.Overworld)
        {
            SVector3 pos = _heroKinematicBody.Position;
            body = new RadialBodyState(
                pos,
                _hollowPortalBeacon.HollowConfig.SphereCenter,
                gravitySign: 1.0f);
        }
        else
        {
            lock (_radialHollowLock)
            {
                body = _radialHollowSnapshot.PlayerBody;
            }
        }

        if (!HollowEarthPortalBridge.TryEvaluateCrossing(
                in _hollowPortalBeacon,
                microTick,
                ref _hollowPortalTraveler,
                ref body,
                out HollowEarthPortalTransition transition) ||
            !transition.Teleported)
        {
            return;
        }

        if (transition.TargetDomain != HollowEarthRealmDomain.Overworld)
        {
            EnterPortalHollowEarthDimension(in transition, in body, microTick);
        }
        else
        {
            ExitPortalHollowEarthDimensionToOverworld(in transition);
        }
    }

    private void EnterPortalHollowEarthDimension(
        in HollowEarthPortalTransition transition,
        in RadialBodyState arrivalBody,
        ulong microTick)
    {
        CaptureOverworldEnvironmentIfNeeded();

        lock (_radialHollowLock)
        {
            if (!_radialHollowInitialized || _radialHollowLoop == null)
            {
                _radialChunkGenPool?.Dispose();
                _radialChunkGenPool = null;
                ulong seed = _hollowPortalBeacon.Seed;
                _radialHollowConfig = _hollowPortalBeacon.HollowConfig;
                _radialPlanetoidField = FloatingPlanetoidField.CreateDefaultHollowEarthCluster(seed);
                _radialHollowLoop = HollowEarthSimulationLoop.CreateWithPlanetoidsAndSpawn(
                    seed: seed,
                    spawnPlanetoidIndex: -1,
                    maxEntities: 32);
                _radialHollowLoop.UseSmoothSdf = _initialMesherSmooth;
                _radialHollowLoop.SpawnDefaultEcology(grazersPerHemisphere: 2, predatorsPerHemisphere: 1);

                _radialLoadedChunks.Clear();
                _radialUnloadedForRender.Clear();
                _radialLastStreamCenterChunk = new ChunkCoord(int.MaxValue, int.MaxValue, int.MaxValue);
                _radialStreamRingComplete = false;

                SeedRadialHollowEarthSprings(in _radialHollowConfig, _radialHollowLoop.FluidSimulator);
                _radialHollowInitialized = true;
            }

            _radialHollowLoop.SetPlayerBody(in arrivalBody);
            StreamRadialChunksAroundUnsafe(arrivalBody.Position, RadialInitialStreamChunkRadius, maxCarves: int.MaxValue);
            _radialHollowLoop.FluidSimulator.RecenterIfNeeded(arrivalBody.Position, _radialHollowLoop.World, recenterThresholdVoxels: 0);
            EnsureRadialInitialMeshesUnsafe();
            CopyRadialSnapshotUnsafe(microTick);
        }

        _isInsidePortalHollowEarthDimension = true;
        ApplyRadialHollowEarthOverworldIsolation(force: true);
        if (_radialHollowRoot != null && IsInstanceValid(_radialHollowRoot))
        {
            _radialHollowRoot.Visible = true;
        }
        if (_overworldHollowPortalRoot != null && IsInstanceValid(_overworldHollowPortalRoot))
        {
            _overworldHollowPortalRoot.Visible = false;
        }

        if (_cameraController != null)
        {
            _cameraController.Mode = CameraMode.HeroFirstPerson;
            _cameraController.SetRadialFrameActive(true);
            _cameraController.ApplyAuthoritativeRadialBody(in arrivalBody, microTick);
            _cameraController.SetHeroOrientation(yawRad: 0.0f, pitchRad: 0.28f);
            if (_cameraController.Camera != null)
            {
                _cameraController.Camera.Fov = 86.0f;
                _cameraController.Camera.Far = MathF.Max(_cameraController.Camera.Far, 1200.0f);
            }
        }

        _heroKinematicBody = new KinematicBodyState(
            feetPosition: arrivalBody.Position,
            halfExtents: new SVector3(CameraController.PlayerWidth * 0.5f, CameraController.PlayerHeight * 0.5f, CameraController.PlayerWidth * 0.5f))
        {
            Velocity = SVector3.Zero,
            Flags = KinematicCollisionFlags.None
        };

        string via = transition.Kind == HollowEarthCrossingKind.AbyssalManaLakeToOuterManaSea
            ? "Abyssal Pure Blue Mana Lake -> Outer Blue Sea of Mana"
            : "Overworld (0,0) Beacon Portal -> Hollow Earth Interior";
        _commandChat?.AddLogMessage($"[color=#4fc3f7]🌀 Entered Hollow Earth ({via})[/color]");
    }

    private void ExitPortalHollowEarthDimensionToOverworld(in HollowEarthPortalTransition transition)
    {
        _isInsidePortalHollowEarthDimension = false;
        _radialOverworldIsolationApplied = false;
        _radialOverworldIsolationDirty = true;

        if (_radialHollowRoot != null && IsInstanceValid(_radialHollowRoot))
        {
            _radialHollowRoot.Visible = false;
        }

        RestoreOverworldFromRadialHollowEarth();

        if (_cameraController != null)
        {
            _cameraController.SetRadialFrameActive(false);
            _cameraController.Mode = CameraMode.HeroFirstPerson;
            _cameraController.SetHeroOrientation(yawRad: 0.0f, pitchRad: 0.0f);
            if (_cameraController.Camera != null)
            {
                _cameraController.Camera.Far = _savedCameraFar;
            }
        }

        GVector3 dest = new(
            transition.DestinationPosition.X,
            transition.DestinationPosition.Y,
            transition.DestinationPosition.Z);
        TeleportHero(dest);

        string via = transition.Kind == HollowEarthCrossingKind.OuterManaSeaToOverworldExit
            ? "Outer Blue Sea of Mana Rim -> Overworld (0,0)"
            : "Hollow Earth Twin Portal -> Overworld (0,0)";
        _commandChat?.AddLogMessage($"[color=#81c784]🌿 Returned to Overworld ({via})[/color]");
    }

    private void CaptureOverworldEnvironmentIfNeeded()
    {
        if (_savedOverworldEnvCaptured) return;
        if (_worldEnvironment?.Environment != null)
        {
            var env = _worldEnvironment.Environment;
            _savedBgMode = env.BackgroundMode;
            _savedBgColor = env.BackgroundColor;
            _savedAmbientSource = env.AmbientLightSource;
            _savedAmbientColor = env.AmbientLightColor;
            _savedAmbientEnergy = env.AmbientLightEnergy;
            _savedAmbientSkyContrib = env.AmbientLightSkyContribution;
            _savedFogEnabled = env.FogEnabled;
            _savedFogColor = env.FogLightColor;
            _savedFogDensity = env.FogDensity;
            _savedFogSkyAffect = env.FogSkyAffect;
        }
        if (_cameraController?.Camera != null)
        {
            _savedCameraFar = _cameraController.Camera.Far;
        }
        _savedOverworldEnvCaptured = true;
    }

    private void RestoreOverworldFromRadialHollowEarth()
    {
        if (_voxelPresentation != null) _voxelPresentation.Visible = true;
        if (_horizonSkirtRenderer != null) _horizonSkirtRenderer.Visible = true;
        if (_microVoxelForestPresenter != null) _microVoxelForestPresenter.Visible = true;
        if (_cloudRenderer != null) _cloudRenderer.Visible = true;
        if (_sunLight != null) _sunLight.Visible = true;
        if (_cavernSporeParticles != null) _cavernSporeParticles.Visible = true;
        if (_apexEcologyPresenter != null) _apexEcologyPresenter.Visible = true;
        if (_beaconManager != null) _beaconManager.BeaconsVisible = true;
        if (_heroCavernLanternLight != null) _heroCavernLanternLight.Visible = true;
        if (_overworldHollowPortalRoot != null && IsInstanceValid(_overworldHollowPortalRoot))
        {
            _overworldHollowPortalRoot.Visible = true;
        }

        if (_savedOverworldEnvCaptured && _worldEnvironment?.Environment != null)
        {
            var env = _worldEnvironment.Environment;
            env.BackgroundMode = _savedBgMode;
            env.BackgroundColor = _savedBgColor;
            env.AmbientLightSource = _savedAmbientSource;
            env.AmbientLightColor = _savedAmbientColor;
            env.AmbientLightEnergy = _savedAmbientEnergy;
            env.AmbientLightSkyContribution = _savedAmbientSkyContrib;
            env.FogEnabled = _savedFogEnabled;
            env.FogLightColor = _savedFogColor;
            env.FogDensity = _savedFogDensity;
            env.FogSkyAffect = _savedFogSkyAffect;
        }
    }

    private void RenderOverworldAndTwinHollowPortalBeacons()
    {
        if (_isRadialHollowEarthMode) return;
        EnsureHollowPortalBridgeInitialized();
        EnsureHollowPortalBeaconShaderMaterial();

        if (!_isInsidePortalHollowEarthDimension)
        {
            EnsurePortalBeaconNodes(
                ref _overworldHollowPortalRoot,
                ref _overworldHollowPortalColumnMesh,
                ref _overworldHollowPortalRingMesh,
                ref _overworldHollowPortalLight,
                parent: this,
                namePrefix: "OverworldHollowPortalBeacon",
                in _hollowPortalBeacon.OverworldAnchor,
                primaryColor: new GColor(0.18f, 0.78f, 1.0f, 1.0f),
                coreColor: new GColor(0.75f, 0.96f, 1.0f, 1.0f));

            if (_overworldHollowPortalRoot != null && IsInstanceValid(_overworldHollowPortalRoot))
            {
                _overworldHollowPortalRoot.Visible = true;
            }
        }
        else if (_radialHollowRoot != null && IsInstanceValid(_radialHollowRoot))
        {
            EnsurePortalBeaconNodes(
                ref _hollowTwinPortalRoot,
                ref _hollowTwinPortalColumnMesh,
                ref _hollowTwinPortalRingMesh,
                ref _hollowTwinPortalLight,
                parent: _radialHollowRoot,
                namePrefix: "HollowEarthTwinPortalBeacon",
                in _hollowPortalBeacon.HollowEarthAnchor,
                primaryColor: new GColor(0.25f, 0.92f, 0.85f, 1.0f),
                coreColor: new GColor(0.85f, 1.0f, 0.96f, 1.0f));

            if (_hollowTwinPortalRoot != null && IsInstanceValid(_hollowTwinPortalRoot))
            {
                _hollowTwinPortalRoot.Visible = true;
            }
        }
    }

    private void EnsureHollowPortalBeaconShaderMaterial()
    {
        if (_hollowPortalBeaconShaderMat != null) return;
        var shader = new Shader
        {
            Code = """
                shader_type spatial;
                render_mode blend_add, depth_draw_never, cull_disabled, unshaded;
                uniform vec4 u_beacon_color : source_color = vec4(0.22, 0.85, 1.0, 1.0);
                uniform float u_emissive_intensity = 18.0;
                varying vec3 v_local_pos;
                void vertex() {
                    v_local_pos = VERTEX;
                }
                void fragment() {
                    float pulse = 0.86 + 0.14 * sin(TIME * 3.2 + v_local_pos.y * 0.45);
                    float edgeFade = clamp(1.0 - abs(v_local_pos.y) * 0.025, 0.35, 1.0);
                    ALBEDO = u_beacon_color.rgb;
                    EMISSION = u_beacon_color.rgb * u_emissive_intensity * pulse * edgeFade;
                    ALPHA = 0.58 * edgeFade;
                }
                """
        };
        _hollowPortalBeaconShaderMat = new ShaderMaterial { Shader = shader };
        _hollowPortalBeaconShaderMat.SetShaderParameter(
            "u_emissive_intensity",
            _hollowPortalBeacon.EmissiveIntensity);
    }

    private void EnsurePortalBeaconNodes(
        ref Node3D? root,
        ref MeshInstance3D? columnMesh,
        ref MeshInstance3D? ringMesh,
        ref OmniLight3D? light,
        Node3D parent,
        string namePrefix,
        in HollowEarthPortalAnchor anchor,
        GColor primaryColor,
        GColor coreColor)
    {
        if (root != null && IsInstanceValid(root)) return;

        GVector3 up = new(anchor.LocalUp.X, anchor.LocalUp.Y, anchor.LocalUp.Z);
        GVector3 fwd = new(anchor.Forward.X, anchor.Forward.Y, anchor.Forward.Z);
        GVector3 right = new(anchor.Right.X, anchor.Right.Y, anchor.Right.Z);
        Basis basis = new(right, up, -fwd);
        GVector3 pos = new(anchor.Position.X, anchor.Position.Y, anchor.Position.Z);

        root = new Node3D
        {
            Name = namePrefix,
            Transform = new Transform3D(basis, pos)
        };
        parent.AddChild(root);

        var columnArrayMesh = BuildProceduralPortalColumnArrayMesh(
            bottomRadius: anchor.PortalRadiusMeters,
            topRadius: anchor.PortalRadiusMeters * 0.55f,
            height: anchor.BeaconHeightMeters,
            segments: 28);
        columnMesh = new MeshInstance3D
        {
            Name = $"{namePrefix}Column",
            Mesh = columnArrayMesh,
            Position = new GVector3(0.0f, 0.0f, 0.0f),
            MaterialOverride = _hollowPortalBeaconShaderMat,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
        };
        root.AddChild(columnMesh);

        var ringArrayMesh = BuildProceduralPortalRingArrayMesh(
            innerRadius: anchor.PortalRadiusMeters * 0.85f,
            outerRadius: anchor.PortalRadiusMeters,
            height: 1.2f,
            segments: 28);
        ringMesh = new MeshInstance3D
        {
            Name = $"{namePrefix}BaseRing",
            Mesh = ringArrayMesh,
            Position = new GVector3(0.0f, 0.0f, 0.0f),
            MaterialOverride = _hollowPortalBeaconShaderMat,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
        };
        root.AddChild(ringMesh);

        light = new OmniLight3D
        {
            Name = $"{namePrefix}Light",
            Position = new GVector3(0.0f, anchor.BeaconHeightMeters * 0.35f, 0.0f),
            OmniRange = anchor.PortalRadiusMeters * 6.5f,
            OmniAttenuation = 0.65f,
            LightColor = coreColor,
            LightEnergy = 4.5f,
            ShadowEnabled = false
        };
        root.AddChild(light);
    }

    private bool TryHandleHollowPortalBridgeCommand(string verb, string[] parts)
    {
        if (verb != "/hollowportal" && verb != "/manalake") return false;
        if (_isRadialHollowEarthMode)
        {
            _commandChat?.AddLogMessage("[color=#ffca28]Already in standalone --radial-hollow-earth mode.[/color]");
            return true;
        }

        EnsureHollowPortalBridgeInitialized();
        if (verb == "/hollowportal")
        {
            if (_hollowPortalTraveler.Domain == HollowEarthRealmDomain.Overworld)
            {
                GVector3 target = new(
                    _hollowPortalBeacon.OverworldAnchor.Position.X + _hollowPortalBeacon.OverworldAnchor.PortalRadiusMeters + 3.0f,
                    _hollowPortalBeacon.OverworldAnchor.Position.Y + 2.0f,
                    _hollowPortalBeacon.OverworldAnchor.Position.Z);
                TeleportHero(target);
                _commandChat?.AddLogMessage($"[color=#4fc3f7]🌀 Teleported near Overworld (0,0) Hollow Earth Portal Beacon ({target.X:F1}, {target.Y:F1}, {target.Z:F1}).[/color]");
            }
            else
            {
                _commandChat?.AddLogMessage($"[color=#4fc3f7]🌀 Currently in {_hollowPortalTraveler.Domain}. Walk into the Hollow Earth twin beacon at {_hollowPortalBeacon.HollowEarthAnchor.Position} to return.[/color]");
            }
            return true;
        }

        int surfaceY = (int)MathF.Round(_hollowPortalBeacon.OverworldSurfaceY);
        float lakeMidY = (Chimera.Core.Abyssal.AbyssalManaLayerEngine.GetPureManaLakeTopWorldY(surfaceY, in _hollowPortalBeacon.AbyssalSettings) +
                          Chimera.Core.Abyssal.AbyssalManaLayerEngine.GetTripleBarrierTopWorldY(surfaceY, in _hollowPortalBeacon.AbyssalSettings)) * 0.5f;
        TeleportHero(new GVector3(4.5f, lakeMidY, -4.5f));
        _commandChat?.AddLogMessage($"[color=#4fc3f7]🌊 Teleported to Abyssal Pure Blue Mana Lake (Y={lakeMidY:F1}m) -> crossing into Outer Blue Sea of Mana.[/color]");
        return true;
    }

    private static ArrayMesh BuildProceduralPortalColumnArrayMesh(float bottomRadius, float topRadius, float height, int segments)
    {
        int quadCount = segments;
        var verts = new GVector3[quadCount * 6];
        var norms = new GVector3[quadCount * 6];
        int idx = 0;
        for (int s = 0; s < segments; s++)
        {
            float a0 = (s / (float)segments) * MathF.Tau;
            float a1 = ((s + 1) / (float)segments) * MathF.Tau;
            float c0 = MathF.Cos(a0), s0 = MathF.Sin(a0);
            float c1 = MathF.Cos(a1), s1 = MathF.Sin(a1);

            GVector3 b0 = new(c0 * bottomRadius, 0.0f, s0 * bottomRadius);
            GVector3 b1 = new(c1 * bottomRadius, 0.0f, s1 * bottomRadius);
            GVector3 t0 = new(c0 * topRadius, height, s0 * topRadius);
            GVector3 t1 = new(c1 * topRadius, height, s1 * topRadius);

            GVector3 n0 = new GVector3(c0, 0.1f, s0).Normalized();
            GVector3 n1 = new GVector3(c1, 0.1f, s1).Normalized();

            verts[idx] = b0; norms[idx++] = n0;
            verts[idx] = t0; norms[idx++] = n0;
            verts[idx] = t1; norms[idx++] = n1;

            verts[idx] = b0; norms[idx++] = n0;
            verts[idx] = t1; norms[idx++] = n1;
            verts[idx] = b1; norms[idx++] = n1;
        }

        var arrays = new global::Godot.Collections.Array();
        arrays.Resize((int)Mesh.ArrayType.Max);
        arrays[(int)Mesh.ArrayType.Vertex] = verts;
        arrays[(int)Mesh.ArrayType.Normal] = norms;
        var mesh = new ArrayMesh();
        mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays);
        return mesh;
    }

    private static ArrayMesh BuildProceduralPortalRingArrayMesh(float innerRadius, float outerRadius, float height, int segments)
    {
        var verts = new GVector3[segments * 6];
        var norms = new GVector3[segments * 6];
        int idx = 0;
        for (int s = 0; s < segments; s++)
        {
            float a0 = (s / (float)segments) * MathF.Tau;
            float a1 = ((s + 1) / (float)segments) * MathF.Tau;
            float c0 = MathF.Cos(a0), s0 = MathF.Sin(a0);
            float c1 = MathF.Cos(a1), s1 = MathF.Sin(a1);

            GVector3 i0 = new(c0 * innerRadius, height, s0 * innerRadius);
            GVector3 i1 = new(c1 * innerRadius, height, s1 * innerRadius);
            GVector3 o0 = new(c0 * outerRadius, 0.25f, s0 * outerRadius);
            GVector3 o1 = new(c1 * outerRadius, 0.25f, s1 * outerRadius);

            verts[idx] = i0; norms[idx++] = GVector3.Up;
            verts[idx] = o1; norms[idx++] = GVector3.Up;
            verts[idx] = o0; norms[idx++] = GVector3.Up;

            verts[idx] = i0; norms[idx++] = GVector3.Up;
            verts[idx] = i1; norms[idx++] = GVector3.Up;
            verts[idx] = o1; norms[idx++] = GVector3.Up;
        }

        var arrays = new global::Godot.Collections.Array();
        arrays.Resize((int)Mesh.ArrayType.Max);
        arrays[(int)Mesh.ArrayType.Vertex] = verts;
        arrays[(int)Mesh.ArrayType.Normal] = norms;
        var mesh = new ArrayMesh();
        mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays);
        return mesh;
    }
}
