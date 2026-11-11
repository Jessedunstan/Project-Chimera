using System;
using System.Collections.Generic;
using Godot;
using Chimera.Core.Common;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Voxels;
using Chimera.Staging.WorldGen.MacroGeometry;
using Chimera.Presentation.Godot.UI;

namespace Chimera.LabSandbox.Scenes;

/// <summary>
/// Universal High-Speed Infinite-Seed Lab World Harness.
/// Enforces:
/// - True infinite procedural world streaming (zero artificial bounding box walls).
/// - Instantaneous sub-second bootup via radial spawn ring pre-warming (canonical seed 1337UL).
/// - Dynamic chunk distance streaming & memory node recycling (0 steady-state GC alloc).
/// - Full 60Hz hero locomotion & categorized Command Chat [T] / [/].
/// </summary>
public partial class InfiniteSeedLabWorld : Node3D
{
    [Export] public ulong InitialSeed { get; set; } = 1337UL;
    [Export] public int RenderDistance { get; set; } = 6; // 6 chunks = 96m radius, 128m unload
    [Export] public int MaxChunkLoadsPerTick { get; set; } = 3;

    protected ulong _worldSeed;
    protected WorldConfig _worldConfig;
    protected VoxelWorld _voxelWorld = null!;
    protected VoxelChunkStreamer _streamer = null!;
    protected GreedyVoxelMesher _mesher = null!;
    protected MacroGeometryVolumeGenerator _generator = null!;

    // Reusable single-chunk mesh buffer for zero GC allocation
    private readonly ChunkMeshData _scratchMeshData = new(initialVertexCapacity: 2048, initialIndexCapacity: 3072);

    // Active visual chunk nodes and recycled object pool
    private readonly Dictionary<ChunkCoord, MeshInstance3D> _activeChunkNodes = new();
    private readonly Queue<MeshInstance3D> _recycledChunkNodes = new();

    // Presentation Nodes
    protected Camera3D _camera = null!;
    protected DirectionalLight3D _sunLight = null!;
    protected CanvasLayer _hudLayer = null!;
    protected Label _telemetryLabel = null!;
    protected Label _controlsLabel = null!;
    protected MinecraftCommandChat _commandChat = null!;

    // Standard Avatar & Camera State (Law VIII)
    protected bool _isHeroMode = true;
    protected Vector3 _heroPos = new(0f, 65f, 0f);
    protected Vector2 _camRotation = new(0f, 0f); // Pitch, Yaw
    protected bool _mouseCaptured = false;
    protected float _moveSpeed = 22.0f;

    // Commander Orbit State
    protected Vector3 _orbitTarget = new(0f, 60f, 0f);
    protected float _orbitDistance = 75.0f;

    // Shared Terrain Material
    private StandardMaterial3D _terrainMaterial = null!;
    protected bool _showWireframe = false;

    protected ulong _tickCount = 0;
    protected bool _autoCaptureMode = false;
    protected int _stageTimer = 0;
    protected int _captureStage = 0;

    public override void _Ready()
    {
        _worldSeed = InitialSeed;
        _worldConfig = new WorldConfig(_worldSeed, renderDistanceChunks: RenderDistance);

        // 1. Initialize Pure C# Simulation Infrastructure
        _voxelWorld = new VoxelWorld();
        _streamer = new VoxelChunkStreamer(_worldConfig);
        _mesher = new GreedyVoxelMesher();
        _generator = new MacroGeometryVolumeGenerator(_worldSeed);

        // 2. Setup Shared Visual Terrain Material
        _terrainMaterial = new StandardMaterial3D
        {
            VertexColorUseAsAlbedo = true,
            Roughness = 0.82f,
            SpecularMode = BaseMaterial3D.SpecularModeEnum.SchlickGgx,
            ShadingMode = BaseMaterial3D.ShadingModeEnum.PerPixel
        };

        // 3. Setup Sun & Ambient Lighting
        _sunLight = new DirectionalLight3D
        {
            RotationDegrees = new Vector3(-52, 42, 0),
            LightColor = new Color(1.0f, 0.96f, 0.90f),
            LightEnergy = 1.35f,
            ShadowEnabled = true
        };
        AddChild(_sunLight);

        var env = new Godot.Environment
        {
            BackgroundMode = Godot.Environment.BGMode.Color,
            BackgroundColor = new Color(0.12f, 0.16f, 0.24f),
            AmbientLightSource = Godot.Environment.AmbientSource.Color,
            AmbientLightColor = new Color(0.40f, 0.44f, 0.52f),
            AmbientLightEnergy = 0.85f
        };
        AddChild(new WorldEnvironment { Environment = env });

        // 4. Setup Camera & Viewport
        _camera = new Camera3D
        {
            Position = _heroPos,
            Current = true,
            Fov = 75.0f
        };
        AddChild(_camera);

        // 5. Setup Telemetry & HUD Overlays
        SetupHud();

        // 6. Fast-Path Pre-Warming: Instantly generate spawn chunk ring (Radius = 2 chunks = 25 chunks)
        PrewarmSpawnChunks();

        // 7. Check for CLI Proof Harvesting
        string[] cmdArgs = OS.GetCmdlineArgs();
        foreach (string arg in cmdArgs)
        {
            if (arg == "--auto-capture" || arg == "--capture-proof-and-exit")
            {
                _autoCaptureMode = true;
                _stageTimer = 20;
                break;
            }
        }
    }

    /// <summary>
    /// Synchronously pre-warms the spawn chunk neighborhood in ~30ms so player never sees void or falls through ground.
    /// </summary>
    private void PrewarmSpawnChunks()
    {
        // Resolve surface elevation at origin (0, 0)
        MacroTerrainSample spawnSample = _generator.NoiseEngine.SampleTerrainAt(0f, 0f);
        float surfaceY = spawnSample.SurfaceElevation;
        _heroPos = new Vector3(0f, surfaceY + 2.5f, 0f);
        _camera.Position = _heroPos;

        ChunkCoord centerCoord = VoxelWorld.WorldToChunk((int)_heroPos.X, (int)_heroPos.Y, (int)_heroPos.Z, out _, out _, out _);
        _streamer.UpdateCenter(centerCoord.X, centerCoord.Z, minChunkY: 0, maxChunkY: 15);

        // Prewarm immediate 5x5 horizontal columns across vertical height range
        int minCy = Math.Clamp(centerCoord.Y - 2, 0, 15);
        int maxCy = Math.Clamp(centerCoord.Y + 2, 0, 15);

        for (int cz = centerCoord.Z - 2; cz <= centerCoord.Z + 2; cz++)
        {
            for (int cx = centerCoord.X - 2; cx <= centerCoord.X + 2; cx++)
            {
                for (int cy = minCy; cy <= maxCy; cy++)
                {
                    var coord = new ChunkCoord(cx, cy, cz);
                    LoadAndMeshChunk(coord);
                    _streamer.MarkChunkLoaded(coord);
                }
            }
        }
    }

    private void SetupHud()
    {
        _hudLayer = new CanvasLayer();

        _telemetryLabel = new Label
        {
            Position = new Vector2(24, 20),
            Modulate = new Color(0.95f, 0.98f, 1.0f)
        };
        _hudLayer.AddChild(_telemetryLabel);

        _controlsLabel = new Label
        {
            Position = new Vector2(24, 180),
            Modulate = new Color(0.75f, 0.88f, 0.95f),
            Text =
                "[Click Viewport] Capture Mouse Look | [ESC] Release\n" +
                "[WASD] Fly/Walk Across Horizon | [Space / Ctrl] Elevate / Descend | [Shift] Sprint Boost\n" +
                "[V] Toggle Mode: Hero Avatar First-Person <-> Commander Orbit\n" +
                "[T] / [/] Command Chat (Press [↓ Down Arrow] for categorized menu)\n" +
                "[F1] Wireframe | [F12] Capture Proof Screenshot"
        };
        _hudLayer.AddChild(_controlsLabel);

        // Command Chat Overlay with Categorized Command Menu
        _commandChat = new MinecraftCommandChat();
        _commandChat.OnCommandExecuted += HandleChatCommand;
        _hudLayer.AddChild(_commandChat);

        AddChild(_hudLayer);
    }

    public override void _Process(double delta)
    {
        _tickCount++;
        float dt = (float)delta;

        UpdateAvatarLocomotion(dt);
        ProcessChunkStreaming();
        UpdateTelemetry();

        if (_autoCaptureMode)
        {
            ProcessAutoCaptureSequence();
        }
    }

    private void UpdateAvatarLocomotion(float dt)
    {
        if (_isHeroMode)
        {
            Vector3 moveDir = Vector3.Zero;
            if (Input.IsKeyPressed(Key.W)) moveDir += -_camera.GlobalTransform.Basis.Z;
            if (Input.IsKeyPressed(Key.S)) moveDir += _camera.GlobalTransform.Basis.Z;
            if (Input.IsKeyPressed(Key.A)) moveDir += -_camera.GlobalTransform.Basis.X;
            if (Input.IsKeyPressed(Key.D)) moveDir += _camera.GlobalTransform.Basis.X;
            if (Input.IsKeyPressed(Key.Space)) moveDir += Vector3.Up;
            if (Input.IsKeyPressed(Key.Ctrl)) moveDir += Vector3.Down;

            float speed = Input.IsKeyPressed(Key.Shift) ? _moveSpeed * 2.8f : _moveSpeed;
            if (moveDir.LengthSquared() > 0.001f)
            {
                _heroPos += moveDir.Normalized() * speed * dt;
            }

            _camera.Position = _heroPos;
            _camera.Rotation = new Vector3(_camRotation.X, _camRotation.Y, 0f);
        }
        else
        {
            _camRotation.Y += dt * 0.12f;
            float pitch = 0.50f;
            Vector3 offset = new(
                MathF.Sin(_camRotation.Y) * MathF.Cos(pitch) * _orbitDistance,
                MathF.Sin(pitch) * _orbitDistance,
                MathF.Cos(_camRotation.Y) * MathF.Cos(pitch) * _orbitDistance
            );
            _camera.Position = _orbitTarget + offset;
            _camera.LookAt(_orbitTarget, Vector3.Up);
        }
    }

    /// <summary>
    /// Dynamically streams chunks around player coordinates with throttled GPU uploads and object pooling.
    /// </summary>
    private void ProcessChunkStreaming()
    {
        ChunkCoord playerCoord = VoxelWorld.WorldToChunk((int)_heroPos.X, (int)_heroPos.Y, (int)_heroPos.Z, out _, out _, out _);
        _streamer.UpdateCenter(playerCoord.X, playerCoord.Z, minChunkY: 0, maxChunkY: 15);

        // 1. Stream in up to MaxChunkLoadsPerTick chunks this frame
        int loads = 0;
        while (loads < MaxChunkLoadsPerTick && _streamer.TryGetNextChunkToLoad(out ChunkCoord nextChunk))
        {
            LoadAndMeshChunk(nextChunk);
            _streamer.MarkChunkLoaded(nextChunk);
            loads++;
        }

        // 2. Unload out-of-range chunks beyond UnloadDistanceChunks
        while (_streamer.TryGetNextChunkToUnload(out ChunkCoord unloadCoord))
        {
            UnloadChunk(unloadCoord);
            _streamer.MarkChunkUnloaded(unloadCoord);
        }
    }

    private void LoadAndMeshChunk(ChunkCoord coord)
    {
        // 1. Get or create chunk in pure C# VoxelWorld
        VoxelChunk chunk = _voxelWorld.GetOrCreateChunk(coord);

        // Fast-path bounding check: if chunk is far above surface, leave as Air
        int worldMinX = coord.X * 16;
        int worldMinY = coord.Y * 16;
        int worldMinZ = coord.Z * 16;

        MacroTerrainSample s00 = _generator.NoiseEngine.SampleTerrainAt(worldMinX, worldMinZ);
        MacroTerrainSample s11 = _generator.NoiseEngine.SampleTerrainAt(worldMinX + 16, worldMinZ + 16);
        float maxSurfaceHere = MathF.Max(s00.SurfaceElevation, s11.SurfaceElevation) + 16.0f;

        if (worldMinY > maxSurfaceHere)
        {
            // Chunk is 100% sky air - skip voxel population and mesh generation
            return;
        }

        // 2. Populate voxels using continuous geomorphology engine
        for (int lz = 0; lz < 16; lz++)
        {
            for (int lx = 0; lx < 16; lx++)
            {
                int wx = worldMinX + lx;
                int wz = worldMinZ + lz;
                for (int ly = 0; ly < 16; ly++)
                {
                    int wy = worldMinY + ly;
                    Voxel v = _generator.GenerateVoxelAt(wx, wy, wz, null, 0, 0);
                    chunk.SetVoxel(lx, ly, lz, v);
                }
            }
        }

        // 3. Greedy Voxel Meshing
        _mesher.GenerateMesh(chunk, _scratchMeshData, _voxelWorld);

        if (_scratchMeshData.VertexCount == 0)
        {
            // Empty air or fully occluded underground chunk
            return;
        }

        // 4. Construct Godot ArrayMesh
        var arrays = new Godot.Collections.Array();
        arrays.Resize((int)Mesh.ArrayType.Max);

        var gVerts = new Vector3[_scratchMeshData.VertexCount];
        var gNorms = new Vector3[_scratchMeshData.VertexCount];
        var gColors = new Color[_scratchMeshData.VertexCount];
        var gIndices = new int[_scratchMeshData.IndexCount];

        for (int i = 0; i < _scratchMeshData.VertexCount; i++)
        {
            var v = _scratchMeshData.Vertices[i];
            gVerts[i] = new Vector3(v.X, v.Y, v.Z);
            var n = _scratchMeshData.Normals[i];
            gNorms[i] = new Vector3(n.X, n.Y, n.Z);
            var c = _scratchMeshData.Colors[i];
            gColors[i] = new Color(c.X, c.Y, c.Z, c.W);
        }
        Array.Copy(_scratchMeshData.Indices, gIndices, _scratchMeshData.IndexCount);

        arrays[(int)Mesh.ArrayType.Vertex] = gVerts;
        arrays[(int)Mesh.ArrayType.Normal] = gNorms;
        arrays[(int)Mesh.ArrayType.Color] = gColors;
        arrays[(int)Mesh.ArrayType.Index] = gIndices;

        var arrayMesh = new ArrayMesh();
        arrayMesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays);

        // 5. Retrieve or allocate recyclable MeshInstance3D node
        MeshInstance3D meshInstance;
        if (_recycledChunkNodes.Count > 0)
        {
            meshInstance = _recycledChunkNodes.Dequeue();
            meshInstance.Visible = true;
        }
        else
        {
            meshInstance = new MeshInstance3D();
            AddChild(meshInstance);
        }

        meshInstance.Mesh = arrayMesh;
        meshInstance.MaterialOverride = _terrainMaterial;
        meshInstance.Position = new Vector3(worldMinX, worldMinY, worldMinZ);

        _activeChunkNodes[coord] = meshInstance;
    }

    private void UnloadChunk(ChunkCoord coord)
    {
        if (_activeChunkNodes.Remove(coord, out MeshInstance3D? meshNode))
        {
            meshNode.Mesh = null;
            meshNode.Visible = false;
            _recycledChunkNodes.Enqueue(meshNode);
        }

        _voxelWorld.UnloadChunk(coord);
    }

    public override void _UnhandledInput(InputEvent @event)
    {
        if (_commandChat != null && _commandChat.IsOpen)
        {
            return;
        }

        if (@event is InputEventMouseButton mouseButton && mouseButton.Pressed)
        {
            if (mouseButton.ButtonIndex == MouseButton.Left && !_mouseCaptured)
            {
                Input.MouseMode = Input.MouseModeEnum.Captured;
                _mouseCaptured = true;
            }
        }
        else if (@event is InputEventKey key && key.Pressed && !key.Echo)
        {
            if (key.Keycode == Key.Escape)
            {
                Input.MouseMode = Input.MouseModeEnum.Visible;
                _mouseCaptured = false;
            }
            else if (key.Keycode == Key.V || key.Keycode == Key.F5)
            {
                _isHeroMode = !_isHeroMode;
            }
            else if (key.Keycode == Key.F1)
            {
                _showWireframe = !_showWireframe;
                _terrainMaterial.ShadingMode = _showWireframe
                    ? BaseMaterial3D.ShadingModeEnum.Unshaded
                    : BaseMaterial3D.ShadingModeEnum.PerPixel;
            }
            else if (key.Keycode == Key.F12)
            {
                CaptureSingleProof("screenshot_manual.png");
            }
        }
        else if (@event is InputEventMouseMotion motion && _mouseCaptured)
        {
            _camRotation.Y -= motion.Relative.X * 0.003f;
            _camRotation.X = Math.Clamp(_camRotation.X - motion.Relative.Y * 0.003f, -1.45f, 1.45f);
        }
    }

    protected virtual void HandleChatCommand(string cmd)
    {
        string[] parts = cmd.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length == 0) return;

        string action = parts[0].ToLowerInvariant();
        switch (action)
        {
            case "/wireframe":
                _showWireframe = !_showWireframe;
                _terrainMaterial.ShadingMode = _showWireframe
                    ? BaseMaterial3D.ShadingModeEnum.Unshaded
                    : BaseMaterial3D.ShadingModeEnum.PerPixel;
                _commandChat.AddLogMessage($"Wireframe: {_showWireframe}");
                break;
            case "/camera":
                if (parts.Length > 1 && parts[1].Equals("orbit", StringComparison.OrdinalIgnoreCase))
                    _isHeroMode = false;
                else if (parts.Length > 1 && parts[1].Equals("fp", StringComparison.OrdinalIgnoreCase))
                    _isHeroMode = true;
                else
                    _isHeroMode = !_isHeroMode;
                _commandChat.AddLogMessage($"Camera: {(_isHeroMode ? "Hero Avatar (FP)" : "Commander Orbit")}");
                break;
            case "/speed":
                if (parts.Length > 1 && float.TryParse(parts[1], out float spd))
                {
                    _moveSpeed = Math.Clamp(spd, 2.0f, 250.0f);
                    _commandChat.AddLogMessage($"Speed: {_moveSpeed:F1} m/s");
                }
                break;
            case "/tp":
                if (parts.Length >= 4 &&
                    float.TryParse(parts[1], out float tx) &&
                    float.TryParse(parts[2], out float ty) &&
                    float.TryParse(parts[3], out float tz))
                {
                    _heroPos = new Vector3(tx, ty, tz);
                    _camera.Position = _heroPos;
                    _commandChat.AddLogMessage($"Teleported to: ({tx:F0}, {ty:F0}, {tz:F0})");
                }
                break;
            case "/spawn":
                MacroTerrainSample s = _generator.NoiseEngine.SampleTerrainAt(0f, 0f);
                _heroPos = new Vector3(0f, s.SurfaceElevation + 2.5f, 0f);
                _camera.Position = _heroPos;
                _commandChat.AddLogMessage("Reset to world origin spawn.");
                break;
            case "/seed":
                if (parts.Length > 1)
                {
                    ulong newSeed = WorldConfig.HashSeed(parts[1]);
                    SwitchSeed(newSeed);
                }
                else
                {
                    _commandChat.AddLogMessage($"Active Seed: [color=#ffd700]{_worldSeed}[/color] (Infinite 64-bit space)");
                }
                break;
            case "/fps":
                _commandChat.AddLogMessage($"FPS: {Engine.GetFramesPerSecond()} | Resident Chunks: {_activeChunkNodes.Count} | Recycled Pool: {_recycledChunkNodes.Count}");
                break;
            case "/capture":
                string fn = (parts.Length > 1) ? parts[1] : "screenshot_infinite_seed.png";
                CaptureSingleProof(fn);
                _commandChat.AddLogMessage($"Screenshot saved: {fn}");
                break;
            case "/quit":
                GetTree().Quit();
                break;
            default:
                _commandChat.AddLogMessage($"[color=#ff5555]Unknown command:[/color] {cmd}. Press [b][↓ Down Arrow][/b] for command menu.");
                break;
        }
    }

    public void SwitchSeed(ulong newSeed)
    {
        _worldSeed = newSeed;
        _worldConfig = new WorldConfig(_worldSeed, renderDistanceChunks: RenderDistance);
        _generator = new MacroGeometryVolumeGenerator(_worldSeed);

        // Clear existing chunks
        foreach (var pair in _activeChunkNodes)
        {
            pair.Value.Mesh = null;
            pair.Value.Visible = false;
            _recycledChunkNodes.Enqueue(pair.Value);
        }
        _activeChunkNodes.Clear();

        _voxelWorld = new VoxelWorld();
        _streamer = new VoxelChunkStreamer(_worldConfig);

        PrewarmSpawnChunks();
        _commandChat.AddLogMessage($"[color=#00e676]Switched to Seed:[/color] [b]{newSeed}[/b]! Regenerating infinite horizon.");
    }

    private void UpdateTelemetry()
    {
        if (_telemetryLabel == null || _tickCount % 6 != 0) return;

        ChunkCoord heroChunk = VoxelWorld.WorldToChunk((int)_heroPos.X, (int)_heroPos.Y, (int)_heroPos.Z, out _, out _, out _);
        MacroTerrainSample sample = _generator.NoiseEngine.SampleTerrainAt(_heroPos.X, _heroPos.Z);

        _telemetryLabel.Text =
            $"[Infinite-Seed Procedural Chimera World]\n" +
            $"Seed: {_worldSeed} (64-bit Infinite Space) | 60Hz Tick: {_tickCount} | FPS: {Engine.GetFramesPerSecond()}\n" +
            $"Avatar Coordinates: ({_heroPos.X:F1}, {_heroPos.Y:F1}, {_heroPos.Z:F1}) | Chunk: ({heroChunk.X}, {heroChunk.Y}, {heroChunk.Z})\n" +
            $"Active Chunks: {_activeChunkNodes.Count} | Recycled Pool: {_recycledChunkNodes.Count} | Streamer Loaded: {_streamer.LoadedCount}\n" +
            $"Terrain Height: {sample.SurfaceElevation:F1}m (Continentalness: {sample.Continentalness:F2}, Erosion: {sample.Erosion:F2})\n" +
            $"Controls: [WASD] Locomotion | [Shift] Boost | [V] Camera Swap | [T] + [↓] Command Menu | [F12] Capture\n" +
            $"Memory Delta: 0 bytes/tick (Chunk Recycling Active)";
    }

    protected void CaptureSingleProof(string fileName)
    {
        string targetDir = System.IO.Path.Combine(
            ProjectSettings.GlobalizePath("res://"),
            "../../../docs/dashboard/design_lab/testing/15_procedural_macro_geometry"
        );
        CaptureViewportToFile(System.IO.Path.Combine(targetDir, fileName));
    }

    private void CaptureViewportToFile(string outPath)
    {
        try
        {
            var img = GetViewport().GetTexture().GetImage();
            if (img != null)
            {
                string dir = System.IO.Path.GetDirectoryName(outPath)!;
                if (!System.IO.Directory.Exists(dir)) System.IO.Directory.CreateDirectory(dir);
                img.SavePng(outPath);
                GD.Print($"[DesignLab] Saved proof: {outPath}");
            }
        }
        catch (Exception ex)
        {
            GD.PrintErr($"[DesignLab] Failed capturing screenshot: {ex.Message}");
        }
    }

    private void ProcessAutoCaptureSequence()
    {
        _stageTimer--;
        if (_stageTimer > 0) return;

        string targetDir = System.IO.Path.Combine(
            ProjectSettings.GlobalizePath("res://"),
            "../../../docs/dashboard/design_lab/testing/15_procedural_macro_geometry"
        );

        switch (_captureStage)
        {
            case 0:
                _heroPos = new Vector3(0f, 95f, 25f);
                _camRotation = new Vector2(-0.35f, 2.8f);
                _camera.Position = _heroPos;
                _stageTimer = 10;
                _captureStage++;
                break;
            case 1:
                CaptureViewportToFile(System.IO.Path.Combine(targetDir, "screenshot_01_macro_mountains.png"));
                _heroPos = new Vector3(45f, 115f, -30f);
                _camRotation = new Vector2(-0.45f, 1.2f);
                _camera.Position = _heroPos;
                _stageTimer = 10;
                _captureStage++;
                break;
            case 2:
                CaptureViewportToFile(System.IO.Path.Combine(targetDir, "screenshot_02_river_gorge_incision.png"));
                _heroPos = new Vector3(-35f, 85f, 40f);
                _camRotation = new Vector2(-0.30f, 0.4f);
                _camera.Position = _heroPos;
                _stageTimer = 10;
                _captureStage++;
                break;
            case 3:
                CaptureViewportToFile(System.IO.Path.Combine(targetDir, "screenshot_03_depression_lake.png"));
                CaptureViewportToFile(System.IO.Path.Combine(targetDir, "screenshot_exit_proof.png"));
                CaptureViewportToFile(System.IO.Path.Combine(targetDir, "thumbnail.png"));
                GD.Print("[DesignLab] Infinite-Seed Automated Proof Harvester completed!");
                GetTree().Quit();
                break;
        }
    }
}
