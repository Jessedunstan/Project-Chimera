using System;
using System.Collections.Generic;
using Godot;
using Chimera.Core.Ecology;
using Chimera.Core.Presentation;
using Chimera.Core.Presentation.Foveation;
using Chimera.Core.Voxels;
using Chimera.Core.Micro.Anatomy;
using Chimera.Core.Micro.Fantasy;
using Chimera.Core.Presentation.AssetStudio;
using GColor = Godot.Color;

namespace Chimera.Presentation.Godot.Voxel;

/// <summary>
/// Root presentation manager for the voxel world.
/// Subscribes to the thread-safe <see cref="DoubleBufferedSnapshot{WorldRenderSnapshot}"/>,
/// consuming completed chunk meshes and pawn render states without blocking the simulation worker thread.
/// </summary>
public partial class VoxelWorldPresentation : Node3D
{
    private readonly Dictionary<ChunkCoord, VoxelChunkNode> _chunkNodes = new();
    private readonly Queue<VoxelChunkNode> _recycledNodes = new();
    private readonly Dictionary<ChunkCoord, ChunkMeshData> _pendingMeshUploads = new();
    private readonly List<ChunkCoord> _uploadQueue = new();
    private DetailTarget[] _foveaTargets = new DetailTarget[256];
    private byte[] _foveaLevels = new byte[256];
    private int[] _foveaOrder = new int[256];
    private ulong[] _foveaSortScratch = new ulong[256];
    private bool _hasFoveaObserver;
    private ObserverView _foveaView;
    private bool _foveaSettled = true;
    private FoveationSettings _foveaSettings;
    private VoxelBlockLookSettings _baseBlockLook = VoxelBlockLookSettings.FromBank(new Chimera.Core.MathEngine.ContinuousParameterBank());
    private readonly Dictionary<ulong, Node3D> _pawnNodes = new();
    private readonly HashSet<ulong> _activePawnIds = new();
    private readonly List<ulong> _pawnIdsToRemove = new();
    private readonly Dictionary<uint, MeshInstance3D> _siegeProjectileNodes = new();
    private readonly HashSet<uint> _activeProjectileIds = new();
    private readonly List<uint> _projectileIdsToRemove = new();
    private static ArrayMesh? _siegeBoulderMesh;
    private static ShaderMaterial? _siegeBoulderMaterial;
    private static ArrayMesh? _siegeBoltMesh;
    private static StandardMaterial3D? _siegeBoltMaterial;
    private static readonly Dictionary<CreatureSpeciesId, Mesh> _speciesMeshCache = new();

    private static Mesh GetOrCreatePawnSpeciesMesh(CreatureSpeciesId speciesId)
    {
        if (_speciesMeshCache.TryGetValue(speciesId, out var existing))
            return existing;

        var voxels = CreatureMicroVoxelSculptor.BuildCreatureModel(speciesId);
        var mesh = VoxelToolMeshBuilder.BuildMesh(voxels);
        _speciesMeshCache[speciesId] = mesh;
        return mesh;
    }
    private ShaderMaterial _terrainMaterial = null!;
    private ShaderMaterial _fluidMaterial = null!;
    private Shader? _severedCapShader;
    private VoxelSliceCapRenderer? _sliceCapRenderer;
    private bool _hasRenderedAtLeastOnce;
    private ulong _lastRenderedMicroTick = ulong.MaxValue;

    /// <summary>Maximum chunk meshes uploaded to GPU scene graph per frame to prevent framerate hitching (Future-Proofing Invariant).</summary>
    public int MaxGpuUploadsPerFrame { get; set; } = 24;
    private ulong _uploadBudgetFrame = ulong.MaxValue; // the process frame that _uploadsThisFrame counts
    private int _uploadsThisFrame;

    /// <summary>Frame profiler (<c>--log-frame-sections</c>): Stopwatch ticks spent in <see cref="_Process"/> since the last read. Main thread only.</summary>
    public long ProfiledProcessTicks { get; set; }

    /// <summary>Frame profiler: chunk meshes applied to the scene since the last read (direct and queued uploads). Main thread only.</summary>
    public int ProfiledMeshesApplied { get; set; }

    /// <summary>Number of pending chunk meshes waiting to be uploaded to GPU.</summary>
    public int PendingMeshUploadCount => _pendingMeshUploads.Count;

    /// <summary>Underlying voxel volume used for dynamic slice cap generation.</summary>
    public IVoxelVolume? VoxelWorldVolume { get; set; }

    /// <summary>Optional 3D Subterranean Fog of War engine for anti-cheat Z-slice cap occlusion.</summary>
    public SubterraneanFogOfWarEngine? FogOfWarEngine { get; set; }

    /// <summary>Number of recyclable mesh nodes currently sitting idle in the presentation pool.</summary>
    public int RecycledNodeCount => _recycledNodes.Count;

    /// <summary>Number of active chunk nodes currently rendering in the scene graph.</summary>
    public int ActiveChunkNodeCount => _chunkNodes.Count;

    /// <summary>True when the chunk has a mesh node in the scene (the player can see its terrain).</summary>
    public bool HasChunkNode(ChunkCoord coord) => _chunkNodes.ContainsKey(coord);

    public ShaderMaterial TerrainMaterial
    {
        get
        {
            EnsureMaterialLoaded();
            return _terrainMaterial;
        }
    }

    public ShaderMaterial FluidMaterial
    {
        get
        {
            EnsureMaterialLoaded();
            return _fluidMaterial;
        }
    }

    public DoubleBufferedSnapshot<WorldRenderSnapshot>? SnapshotBuffer { get; set; }

    public override void _Ready()
    {
        EnsureMaterialLoaded();

        // Load severed tissue cap shader
        _severedCapShader = ResourceLoader.Load<Shader>("res://Shaders/severed_tissue_cap.gdshader");
    }

    private void EnsureMaterialLoaded()
    {
        if (_terrainMaterial != null) return;

        var shader = GD.Load<Shader>("res://Shaders/voxel_terrain.gdshader");
        _terrainMaterial = new ShaderMaterial
        {
            Shader = shader
        };
        _terrainMaterial.SetShaderParameter("chromatic_adaptation", 0.0f);
        _terrainMaterial.SetShaderParameter("bioluminescence_boost", 2.0f);
        _terrainMaterial.SetShaderParameter("global_ambient_color", new GColor(0.2f, 0.25f, 0.35f, 1.0f));
        _terrainMaterial.SetShaderParameter("u_slice_y", VoxelSliceCapRenderer.SliceDisabledSentinel);
        _terrainMaterial.SetShaderParameter("u_slice_cap_darkness", 0.28f);
        _terrainMaterial.SetShaderParameter("u_focus_alpha", 0.0f);
        _terrainMaterial.SetShaderParameter("u_focus_radius", 12.0f);
        _terrainMaterial.SetShaderParameter("u_focus_height", 10.0f);
        _surfaceLookTexture = CreateSurfaceLookTexture();
        _terrainMaterial.SetShaderParameter("u_surface_looks", _surfaceLookTexture);
        SetBlockLook(VoxelBlockLookSettings.FromBank(new Chimera.Core.MathEngine.ContinuousParameterBank()));

        var fluidShader = GD.Load<Shader>("res://Shaders/voxel_fluid.gdshader");
        _fluidMaterial = new ShaderMaterial
        {
            Shader = fluidShader
        };
        _fluidMaterial.SetShaderParameter("u_slice_y", VoxelSliceCapRenderer.SliceDisabledSentinel);
    }

    /// <summary>
    /// Sets the active Z-level slicing height in world units.
    /// Terrain voxels with Y &gt; sliceY are clipped instantly by the GPU spatial shader.
    /// </summary>
    public void SetSliceY(float sliceY, global::Godot.Vector3? centerPos = null)
    {
        EnsureMaterialLoaded();
        _terrainMaterial.SetShaderParameter("u_slice_y", sliceY);
        _fluidMaterial.SetShaderParameter("u_slice_y", sliceY);

        if (centerPos.HasValue)
        {
            UpdateSliceCap(sliceY, centerPos.Value);
        }
    }

    /// <summary>
    /// Renders authentic solid cap faces for cut solid voxels at the slice boundary (Game Mash standard).
    /// </summary>
    public void UpdateSliceCap(float sliceY, global::Godot.Vector3 centerPos)
    {
        EnsureMaterialLoaded();
        if (_sliceCapRenderer == null && _terrainMaterial != null)
        {
            _sliceCapRenderer = new VoxelSliceCapRenderer(this, _terrainMaterial);
        }

        if (VoxelWorldVolume != null)
        {
            _sliceCapRenderer?.UpdateCap(VoxelWorldVolume, sliceY, centerPos, FogOfWarEngine);
        }
    }

    /// <summary>
    /// Flags the slice cap mesh for an immediate rebuild (e.g., when voxels are mined, placed, or remeshed).
    /// </summary>
    public void InvalidateSliceCap()
    {
        _sliceCapRenderer?.MarkDirty();
    }

    /// <summary>
    /// Sets camera-to-target cutaway uniforms for dissolving front walls and roofs via 4x4 Bayer dithering.
    /// </summary>
    public void SetCutawayFocus(global::Godot.Vector3 focusPos, float alpha, float radius, float height, global::Godot.Vector3 cameraPos)
    {
        EnsureMaterialLoaded();
        _terrainMaterial.SetShaderParameter("u_focus_pos", focusPos);
        _terrainMaterial.SetShaderParameter("u_focus_alpha", alpha);
        _terrainMaterial.SetShaderParameter("u_focus_radius", radius);
        _terrainMaterial.SetShaderParameter("u_focus_height", height);
        _terrainMaterial.SetShaderParameter("u_camera_pos", cameraPos);
    }

    /// <summary>
    /// The block face look table (<see cref="VoxelSurfaceLookTable"/>) as a data texture: one column for each look code,
    /// row 0 the shadow tone and the look kind (alpha), row 1 the mid tone, row 2 the light tone. Made from Core data at
    /// start-up (no image file).
    /// </summary>
    private static ImageTexture CreateSurfaceLookTexture()
    {
        int width = VoxelSurfaceLookTable.CodeCount;
        var bytes = new byte[width * 3 * 4];
        static byte B(float v) => (byte)Math.Clamp((int)MathF.Round(v * 255f), 0, 255);
        for (int code = 0; code < width; code++)
        {
            var look = VoxelSurfaceLookTable.Get(code);
            ReadOnlySpan<System.Numerics.Vector3> tones = [look.Dark, look.Mid, look.Light];
            for (int row = 0; row < 3; row++)
            {
                int o = ((row * width) + code) * 4;
                bytes[o] = B(tones[row].X);
                bytes[o + 1] = B(tones[row].Y);
                bytes[o + 2] = B(tones[row].Z);
                bytes[o + 3] = row == 0 ? (byte)look.Kind : (byte)255;
            }
        }
        return ImageTexture.CreateFromImage(Image.CreateFromData(width, 3, false, Image.Format.Rgba8, bytes));
    }

    private ImageTexture? _surfaceLookTexture;
    private ImageTexture? _plainLookTexture;

    /// <summary>
    /// Frame time measurement only: false gives every block face the plain kind (the older look), so that one run can
    /// compare the frame time with and without the block looks on the same view.
    /// </summary>
    public void SetBlockLooksEnabled(bool enabled)
    {
        EnsureMaterialLoaded();
        _plainLookTexture ??= ImageTexture.CreateFromImage(Image.CreateEmpty(VoxelSurfaceLookTable.CodeCount, 3, false, Image.Format.Rgba8));
        _terrainMaterial.SetShaderParameter("u_surface_looks", enabled ? _surfaceLookTexture : _plainLookTexture);
    }

    /// <summary>Block face look sliders (1110 - 1116): edge darkening, tone variation, leaf gaps, bark grain, detail scale and range.</summary>
    public void SetBlockLook(in VoxelBlockLookSettings look)
    {
        EnsureMaterialLoaded();
        _baseBlockLook = look;
        _terrainMaterial.SetShaderParameter("u_block_face_variation", look.FaceVariation);
        _terrainMaterial.SetShaderParameter("u_block_edge_darkening", look.EdgeDarkening);
        _terrainMaterial.SetShaderParameter("u_block_edge_width", look.EdgeWidth);
        _terrainMaterial.SetShaderParameter("u_foliage_gap_shade", look.FoliageGapShade);
        _terrainMaterial.SetShaderParameter("u_bark_grain_strength", look.BarkGrainStrength);
        _terrainMaterial.SetShaderParameter("u_micro_cells_per_metre", look.MicroCellsPerMetre);
        _terrainMaterial.SetShaderParameter("u_block_detail_range", look.DetailRangeM);
    }

    /// <summary>
    /// Updates the observer gaze-cone and angular-velocity state used by <see cref="ProcessQueuedMeshUploads"/>
    /// to upload foveal chunks to the GPU before peripheral chunks, and scales 12.5 cm micro-detail range during fast saccades.
    /// </summary>
    public void SetFoveaObserver(in ObserverView view, bool settled, in FoveationSettings settings)
    {
        _foveaView = view;
        _foveaSettled = settled;
        _foveaSettings = settings;
        _hasFoveaObserver = true;

        if (_terrainMaterial != null)
        {
            float range = settings.Enabled && !settled
                ? _baseBlockLook.DetailRangeM * 0.35f
                : _baseBlockLook.DetailRangeM;
            _terrainMaterial.SetShaderParameter("u_block_detail_range", range);
        }
    }

    /// <summary>Core surface climate thresholds for snow (set once, or after a climate slider change).</summary>
    public void SetSurfaceClimate(in Chimera.Core.Macro.Atmosphere.AlpineClimateSettings settings)
    {
        EnsureMaterialLoaded();
        SurfaceClimateShaderUniforms.ApplyClimate(_terrainMaterial, in settings);
    }

    /// <summary>Surface look sliders (rock, exposed ore, grass detail, water reflection) and the sky colours for the water.</summary>
    public void SetSurfaceLook(in Chimera.Core.Macro.Atmosphere.SurfaceLookSettings look, GColor skyTop, GColor skyHorizon)
    {
        EnsureMaterialLoaded();
        SurfaceClimateShaderUniforms.ApplyTerrainLook(_terrainMaterial, in look);
        _terrainMaterial.SetShaderParameter("u_haze_sky_color", skyHorizon);
        SurfaceClimateShaderUniforms.ApplyWaterLook(_fluidMaterial, in look, skyTop, skyHorizon);
    }

    /// <summary>Open-sky share [0..1] for the water sky reflection (each frame): 0 underground, so no sky shines in caves.</summary>
    public void SetWaterSkyVisibility(float skyVisibility01)
    {
        EnsureMaterialLoaded();
        _fluidMaterial.SetShaderParameter("u_sky_visibility", skyVisibility01);
    }

    private ChunkCoord _streamingCenter;
    private Comparison<ChunkCoord>? _nearestUploadComparer;

    /// <summary>Updates the active streaming center chunk so non-foveated GPU mesh uploads prioritize nearest rings first.</summary>
    public void SetStreamingCenter(ChunkCoord center) => _streamingCenter = center;

    /// <summary>Updates weather-coupled spectral ocean wave parameters on the fluid and terrain shaders (each frame).</summary>
    public void SetOceanWaveUniforms(float simTimeSeconds, float seaLevelY, global::Godot.Vector2 windDir, float swellAmp, float steepness, float rogueAmp, float stormWetness01 = 0f)
    {
        EnsureMaterialLoaded();
        _fluidMaterial.SetShaderParameter("u_sim_time", simTimeSeconds);
        _fluidMaterial.SetShaderParameter("u_sea_level_y", seaLevelY);
        _fluidMaterial.SetShaderParameter("u_wind_dir", windDir);
        _fluidMaterial.SetShaderParameter("u_ocean_swell_amp", swellAmp);
        _fluidMaterial.SetShaderParameter("u_ocean_steepness", steepness);
        _fluidMaterial.SetShaderParameter("u_ocean_rogue_amp", rogueAmp);
        _terrainMaterial.SetShaderParameter("u_sim_time", simTimeSeconds);
        _terrainMaterial.SetShaderParameter("u_wind_dir", windDir);
        _terrainMaterial.SetShaderParameter("u_storm_wetness", Math.Clamp(stormWetness01, 0f, 1f));
    }

    /// <summary>Passes the active directional sun color to the fluid shader for physically tinted sun glitter and specular paths.</summary>
    public void SetSunColor(GColor sunColor)
    {
        EnsureMaterialLoaded();
        _fluidMaterial.SetShaderParameter("u_sun_color", sunColor);
    }

    /// <summary>Applies non-repeating coprime visual cycle phases [0..1) to terrain and fluid shaders.</summary>
    public void SetCoprimeAmbientPhases(float torchPhase01, float campfirePhase01, float waterfallPhase01, float cavernPhase01)
    {
        EnsureMaterialLoaded();
        var phases = new global::Godot.Vector4(torchPhase01, campfirePhase01, waterfallPhase01, cavernPhase01);
        _terrainMaterial.SetShaderParameter("u_coprime_phases", phases);
        _fluidMaterial.SetShaderParameter("u_coprime_phases", phases);
    }

    /// <summary>Regional grass dryness and the cloud deck state for cloud shadows (each frame).</summary>
    public void SetSurfaceAtmosphere(float steppeAridity01, global::Godot.Vector3 cloudWindOffset, float cloudCoverage, float cloudAltitude, float cloudThickness, global::Godot.Vector3 sunDirection)
    {
        EnsureMaterialLoaded();
        SurfaceClimateShaderUniforms.ApplyAtmosphere(_terrainMaterial, steppeAridity01, cloudWindOffset, cloudCoverage, cloudAltitude, cloudThickness, sunDirection);
        SurfaceClimateShaderUniforms.ApplyAtmosphere(_fluidMaterial, steppeAridity01, cloudWindOffset, cloudCoverage, cloudAltitude, cloudThickness, sunDirection);
    }

    public override void _Process(double delta)
    {
        long start = System.Diagnostics.Stopwatch.GetTimestamp();
        ProcessFrame();
        ProfiledProcessTicks += System.Diagnostics.Stopwatch.GetTimestamp() - start;
    }

    private void ProcessFrame()
    {
        // 1. Process queued throttled GPU mesh uploads (MaxGpuUploadsPerFrame)
        ProcessQueuedMeshUploads();

        if (SnapshotBuffer == null)
        {
            return;
        }

        WorldRenderSnapshot snapshot = SnapshotBuffer.Current;
        if (snapshot == null || (_hasRenderedAtLeastOnce && snapshot.MicroTickIndex == _lastRenderedMicroTick))
        {
            return;
        }

        _hasRenderedAtLeastOnce = true;
        _lastRenderedMicroTick = snapshot.MicroTickIndex;

        // Apply dirty chunk mesh updates via frame-budgeted upload queue
        IReadOnlyList<ChunkMeshData> dirtyMeshes = snapshot.DirtyMeshes;
        if (dirtyMeshes != null && dirtyMeshes.Count > 0)
        {
            // If it's a small batch (player block edits, local cave-ins, breach seals), apply immediately!
            if (dirtyMeshes.Count <= 8)
            {
                for (int i = 0; i < dirtyMeshes.Count; i++)
                {
                    ApplyChunkMesh(dirtyMeshes[i]);
                }
            }
            else
            {
                for (int i = 0; i < dirtyMeshes.Count; i++)
                {
                    EnqueueMeshUpload(dirtyMeshes[i]);
                }
                // Trigger uploads for this frame within budget
                ProcessQueuedMeshUploads();
            }
        }

        // Render active creatures and pawns
        SyncPawns(snapshot);

        // Clear prior frame IK targets on humanoid rigs
        foreach (var node in _pawnNodes.Values)
        {
            if (node is HumanoidVoxelRigNode rig)
            {
                rig.ClearIkTargets();
            }
        }

        // Apply procedural contact combat IK targets
        if (snapshot.CombatIkTargets != null && snapshot.CombatIkTargets.Count > 0)
        {
            for (int i = 0; i < snapshot.CombatIkTargets.Count; i++)
                {
                    var ik = snapshot.CombatIkTargets[i];
                    if (_pawnNodes.TryGetValue(ik.AttackerEntityId, out var attackerNode) &&
                        attackerNode is HumanoidVoxelRigNode attackerRig &&
                        _pawnNodes.TryGetValue(ik.TargetEntityId, out var targetNode) &&
                        targetNode is HumanoidVoxelRigNode targetRig)
                    {
                        var socketPos = targetRig.GetSocketPosition(ik.TargetSocket);
                        if (ik.Effector == ProceduralIkEffectorType.Jaw)
                        {
                            attackerRig.SetJawBiteContactIk(socketPos, bitePhase: 0.5f, ik.Weight);
                        }
                        else
                        {
                            attackerRig.SetHandContactIk(ik.Effector, socketPos, ik.Weight);
                        }
                    }
                }
            }

            // Process dynamic dismemberment events (DfWoundOutcome.SeveredLimb)
            if (snapshot.SeveredLimbs != null && snapshot.SeveredLimbs.Count > 0)
            {
                for (int i = 0; i < snapshot.SeveredLimbs.Count; i++)
                {
                    var limbEvt = snapshot.SeveredLimbs[i];
                    if (_pawnNodes.TryGetValue(limbEvt.VictimEntityId, out var victimNode) &&
                        victimNode is HumanoidVoxelRigNode victimRig)
                    {
                        SeverLimbOnRig(
                            victimRig,
                            limbEvt.VictimEntityId,
                            limbEvt.PartId,
                            new Vector3(limbEvt.LinearVelocity.X, limbEvt.LinearVelocity.Y, limbEvt.LinearVelocity.Z),
                            new Vector3(limbEvt.AngularVelocity.X, limbEvt.AngularVelocity.Y, limbEvt.AngularVelocity.Z));
                    }
                }
            }

        // Environmental hazard & lighting feedback
        var env = snapshot.Environment;
        if (_terrainMaterial != null)
        {
            // If lethal crushing rain is active, darken ambient and increase rain tint
            if (env.LethalCrushingRainActive)
            {
                _terrainMaterial.SetShaderParameter("global_ambient_color", new GColor(0.08f, 0.10f, 0.15f, 1.0f));
            }
            else
            {
                float rainFactor = Math.Clamp(env.RainIntensity, 0.0f, 1.0f);
                var ambient = new GColor(0.2f - (rainFactor * 0.08f), 0.25f - (rainFactor * 0.08f), 0.35f - (rainFactor * 0.1f), 1.0f);
                _terrainMaterial.SetShaderParameter("global_ambient_color", ambient);
            }
        }

        // Subterranean Depth Layer Culling (User Mandate & Law IV / Law II):
        // When hero is underground (heroPos.Y <= 10.0f), cull chunk meshes far above the hero (surface mountains, sky islands)
        // so that only the cave walls around the player are rendered, eliminating sky bleed & draw call waste.
        var playerPos = snapshot.HeroKinematicState.Position;
        bool isHeroUnderground = playerPos.Y <= 10.0f;
        int heroChunkY = (int)MathF.Floor(playerPos.Y / 16.0f);

        foreach (var kvp in _chunkNodes)
        {
            var coord = kvp.Key;
            var chunkNode = kvp.Value;
            if (isHeroUnderground)
            {
                // In subterranean mode, only chunks within [heroChunkY - 3, heroChunkY + 2] are drawn.
                // Surface chunks (coord.Y >= 2 or far above) are hidden.
                bool inVerticalRange = coord.Y >= (heroChunkY - 3) && coord.Y <= (heroChunkY + 2);
                if (chunkNode.Visible != inVerticalRange)
                {
                    chunkNode.Visible = inVerticalRange;
                }
            }
            else
            {
                if (!chunkNode.Visible)
                {
                    chunkNode.Visible = true;
                }
            }
        }

        _lastRenderedMicroTick = snapshot.MicroTickIndex;
    }

    private VoxelChunkNode GetOrCreateChunkNode(ChunkCoord coord)
    {
        if (_chunkNodes.TryGetValue(coord, out VoxelChunkNode? chunkNode))
        {
            return chunkNode;
        }

        if (_recycledNodes.Count > 0)
        {
            chunkNode = _recycledNodes.Dequeue();
            chunkNode.Visible = true;
        }
        else
        {
            chunkNode = new VoxelChunkNode();
            AddChild(chunkNode);
        }

        chunkNode.Name = $"Chunk_{coord.X}_{coord.Y}_{coord.Z}";
        _chunkNodes[coord] = chunkNode;
        return chunkNode;
    }

    /// <summary>
    /// Displays an in-world 3D billboard speech bubble above the specified pawn entity.
    /// Follows Law I (Pure presentation consumption) and Law VIII (Tactile social feedback).
    /// </summary>
    public void DisplaySpeechBubble(ulong entityId, string text, string tone = "Normal", float duration = 4.0f)
    {
        if (!_pawnNodes.TryGetValue(entityId, out var pawnNode) || pawnNode == null)
        {
            return;
        }

        // Clean up any existing bubble on this pawn to avoid overlapping text
        for (int i = pawnNode.GetChildCount() - 1; i >= 0; i--)
        {
            if (pawnNode.GetChild(i) is UI.SocialSpeechBubbleNode3D oldBubble)
            {
                oldBubble.QueueFree();
            }
        }

        var bubble = new UI.SocialSpeechBubbleNode3D();
        bubble.Setup(text, tone, duration);
        pawnNode.AddChild(bubble);
    }

    /// <summary>
    /// Explicitly updates humanoid and creature rigs from the latest published render snapshot.
    /// Guarantees that active colony pawns and speech/thought billboard rigs are materialized.
    /// </summary>
    public void UpdateFromSnapshot(WorldRenderSnapshot snapshot)
    {
        if (snapshot == null) return;
        _hasRenderedAtLeastOnce = true;
        _lastRenderedMicroTick = snapshot.MicroTickIndex;

        SyncPawns(snapshot);
        SyncSiegeProjectiles(snapshot.SiegeProjectiles);
    }

    /// <summary>
    /// Entity id of the one humanoid pawn that shows the runic graft and alchemy showcase (the colonist).
    /// 0 = each humanoid pawn shows it (the behaviour before the builder crew existed).
    /// </summary>
    public ulong AugmentedPawnEntityId { get; set; }

    /// <summary>
    /// The centre of the pawn draw range when the player views the world from another body (a possessed creature that
    /// flew away from the Hero); null: the Hero. Main thread only.
    /// </summary>
    public System.Numerics.Vector3? PawnViewCentre { get; set; }

    private void SyncPawns(WorldRenderSnapshot snapshot)
    {
        IReadOnlyList<PawnRenderState> pawns = snapshot.Pawns;
        if (pawns == null) return;

        var heroPos = PawnViewCentre ?? snapshot.HeroKinematicState.Position;
        _activePawnIds.Clear();
        for (int i = 0; i < pawns.Count; i++)
        {
            var p = pawns[i];
            if (p.EntityId == 0) continue;

            float dy = MathF.Abs(p.Position.Y - heroPos.Y);
            float dx = p.Position.X - heroPos.X;
            float dz = p.Position.Z - heroPos.Z;
            float distSq = dx * dx + dz * dz;

            bool shouldRender = (dy <= 35.0f) && (distSq <= 65.0f * 65.0f);
            if (!shouldRender)
            {
                if (_pawnNodes.TryGetValue(p.EntityId, out Node3D? hiddenNode))
                {
                    hiddenNode.Visible = false;
                }
                continue;
            }

            _activePawnIds.Add(p.EntityId);

            if (p.IsHumanoid)
            {
                if (!_pawnNodes.TryGetValue(p.EntityId, out Node3D? node) || node is not HumanoidVoxelRigNode humanoidRig)
                {
                    if (node != null)
                    {
                        node.QueueFree();
                        _pawnNodes.Remove(p.EntityId);
                    }
                    humanoidRig = new HumanoidVoxelRigNode
                    {
                        Name = $"Humanoid_{p.EntityId}"
                    };
                    AddChild(humanoidRig);
                    if (AugmentedPawnEntityId == 0 || p.EntityId == AugmentedPawnEntityId)
                    {
                        humanoidRig.ApplyRunicGraftAndAlchemy(
                            RunicAugmentationKind.DwarvenClockworkArm,
                            FantasySubstanceKind.CinderTincture,
                            0.82f);
                    }
                    _pawnNodes[p.EntityId] = humanoidRig;
                }

                humanoidRig.Visible = true;
                humanoidRig.UpdateFromRenderState(in p);
            }
            else
            {
                if (!_pawnNodes.TryGetValue(p.EntityId, out Node3D? node) || node is not MeshInstance3D pawnMesh)
                {
                    if (node != null)
                    {
                        node.QueueFree();
                        _pawnNodes.Remove(p.EntityId);
                    }
                    pawnMesh = new MeshInstance3D
                    {
                        Name = $"Pawn_{p.EntityId}",
                        Mesh = GetOrCreatePawnSpeciesMesh((CreatureSpeciesId)p.SpeciesId)
                    };
                    AddChild(pawnMesh);
                    _pawnNodes[p.EntityId] = pawnMesh;
                }

                pawnMesh.Visible = true;
                pawnMesh.Position = new global::Godot.Vector3(p.Position.X, p.Position.Y, p.Position.Z);
                pawnMesh.Rotation = new global::Godot.Vector3(p.RotationEuler.X, p.RotationEuler.Y, p.RotationEuler.Z);
                pawnMesh.Scale = new global::Godot.Vector3(p.Scale.X, p.Scale.Y, p.Scale.Z);

                if (pawnMesh.MaterialOverride is not StandardMaterial3D pMat)
                {
                    pMat = VoxelToolMeshBuilder.CreateMaterial();
                    pMat.CullMode = BaseMaterial3D.CullModeEnum.Back;
                    pawnMesh.MaterialOverride = pMat;
                }

                bool usesUniformTint = p.SpeciesId >= (byte)CreatureSpeciesId.ForgottenBeastQuadruped
                    || p.SpeciesId == (byte)CreatureSpeciesId.WhiteLizard;
                if (usesUniformTint)
                {
                    pMat.VertexColorUseAsAlbedo = false;
                    pMat.AlbedoColor = new global::Godot.Color(p.BaseColor.X, p.BaseColor.Y, p.BaseColor.Z, p.BaseColor.W);
                }
                else
                {
                    pMat.VertexColorUseAsAlbedo = true;
                    pMat.AlbedoColor = new global::Godot.Color(1.0f, 1.0f, 1.0f, p.BaseColor.W);
                }

                pMat.Transparency = p.BaseColor.W < 0.99f
                    ? BaseMaterial3D.TransparencyEnum.Alpha
                    : BaseMaterial3D.TransparencyEnum.Disabled;

                if (p.BioluminescenceIntensity > 0f)
                {
                    pMat.EmissionEnabled = true;
                    pMat.Emission = new global::Godot.Color(p.BaseColor.X, p.BaseColor.Y, p.BaseColor.Z);
                    pMat.EmissionEnergyMultiplier = p.BioluminescenceIntensity * 2.5f;
                }
                else
                {
                    pMat.EmissionEnabled = false;
                }
            }
        }

        _pawnIdsToRemove.Clear();
        foreach (var kvp in _pawnNodes)
        {
            if (!_activePawnIds.Contains(kvp.Key))
                _pawnIdsToRemove.Add(kvp.Key);
        }
        for (int i = 0; i < _pawnIdsToRemove.Count; i++)
        {
            ulong remId = _pawnIdsToRemove[i];
            if (_pawnNodes.Remove(remId, out var remNode))
            {
                remNode.QueueFree();
            }
        }
    }

    private void SyncSiegeProjectiles(IReadOnlyList<SiegeProjectileRenderState> projectiles)
    {
        if (projectiles == null) return;
        _activeProjectileIds.Clear();

        for (int i = 0; i < projectiles.Count; i++)
        {
            var p = projectiles[i];
            if (!p.IsActive || p.ProjectileId == 0) continue;

            _activeProjectileIds.Add(p.ProjectileId);
            if (!_siegeProjectileNodes.TryGetValue(p.ProjectileId, out var mi))
            {
                mi = new MeshInstance3D
                {
                    Name = $"SiegeProj_{p.ProjectileId}",
                    Mesh = p.EngineType == 0 ? GetOrCreateSiegeBoulderMesh() : GetOrCreateSiegeBoltMesh()
                };
                mi.MaterialOverride = p.EngineType == 0
                    ? GetOrCreateSiegeBoulderMaterial()
                    : GetOrCreateSiegeBoltMaterial();
                AddChild(mi);
                _siegeProjectileNodes[p.ProjectileId] = mi;
            }

            mi.Visible = true;
            mi.Position = new global::Godot.Vector3(p.Position.X, p.Position.Y, p.Position.Z);
            if (p.Velocity.LengthSquared() > 0.01f)
            {
                var vel = new global::Godot.Vector3(p.Velocity.X, p.Velocity.Y, p.Velocity.Z);
                if (vel.Normalized().Abs().Dot(global::Godot.Vector3.Up) < 0.98f)
                    mi.LookAt(mi.Position + vel, global::Godot.Vector3.Up);
            }
        }

        _projectileIdsToRemove.Clear();
        foreach (var kv in _siegeProjectileNodes)
        {
            if (!_activeProjectileIds.Contains(kv.Key))
                _projectileIdsToRemove.Add(kv.Key);
        }
        for (int i = 0; i < _projectileIdsToRemove.Count; i++)
        {
            uint id = _projectileIdsToRemove[i];
            _siegeProjectileNodes[id].QueueFree();
            _siegeProjectileNodes.Remove(id);
        }
    }

    private static StandardMaterial3D GetOrCreateSiegeBoltMaterial()
    {
        if (_siegeBoltMaterial != null) return _siegeBoltMaterial;
        var mat = VoxelToolMeshBuilder.CreateMaterial();
        mat.CullMode = BaseMaterial3D.CullModeEnum.Back;
        mat.VertexColorUseAsAlbedo = false;
        mat.AlbedoColor = new Color(0.72f, 0.75f, 0.80f);
        _siegeBoltMaterial = mat;
        return _siegeBoltMaterial;
    }

    private static ShaderMaterial GetOrCreateSiegeBoulderMaterial()
    {
        return _siegeBoulderMaterial ??= VoxelToolMeshBuilder.CreateBoulderBumpShaderMaterial(
            new Color(0.45f, 0.44f, 0.46f),
            useVertexColor: false);
    }

    private static ArrayMesh GetOrCreateSiegeBoulderMesh()
    {
        if (_siegeBoulderMesh != null) return _siegeBoulderMesh;
        var vox = new[] { new ToolMicroVoxel(System.Numerics.Vector3.Zero, new System.Numerics.Vector3(0.55f, 0.55f, 0.55f), 0xFF706E72u, Chimera.Core.Macro.Materials.MaterialId.RockGranite) };
        _siegeBoulderMesh = (ArrayMesh)VoxelToolMeshBuilder.BuildMesh(vox);
        if (_siegeBoulderMesh.GetSurfaceCount() > 0)
            _siegeBoulderMesh.SurfaceSetMaterial(0, GetOrCreateSiegeBoulderMaterial());
        return _siegeBoulderMesh;
    }

    private static ArrayMesh GetOrCreateSiegeBoltMesh()
    {
        if (_siegeBoltMesh != null) return _siegeBoltMesh;
        var vox = new[]
        {
            new ToolMicroVoxel(new System.Numerics.Vector3(0f, 0f, -0.35f), new System.Numerics.Vector3(0.12f, 0.12f, 0.65f), 0xFF8D6E63u, Chimera.Core.Macro.Materials.MaterialId.WoodOak),
            new ToolMicroVoxel(new System.Numerics.Vector3(0f, 0f, -0.75f), new System.Numerics.Vector3(0.16f, 0.16f, 0.25f), 0xFFB0BEC5u, Chimera.Core.Macro.Materials.MaterialId.MetalSteel)
        };
        _siegeBoltMesh = (ArrayMesh)VoxelToolMeshBuilder.BuildMesh(vox);
        return _siegeBoltMesh;
    }

    /// <summary>The scene node of a pawn (a creature model) from the last snapshot, or false.</summary>
    public bool TryGetPawnNode(ulong entityId, out Node3D? node) => _pawnNodes.TryGetValue(entityId, out node);

    public bool TryGetPawnRig(ulong entityId, out HumanoidVoxelRigNode? rig)
    {
        if (_pawnNodes.TryGetValue(entityId, out var node) && node is HumanoidVoxelRigNode hRig)
        {
            rig = hRig;
            return true;
        }
        rig = null;
        return false;
    }

    /// <summary>
    /// Enqueues a chunk mesh into the throttled upload queue, avoiding duplicate uploads for the same chunk.
    /// Always stores the latest remeshed data for the coordinate.
    /// </summary>
    public void EnqueueMeshUpload(ChunkMeshData meshData)
    {
        if (!_pendingMeshUploads.TryGetValue(meshData.Coord, out var oldPending))
        {
            _uploadQueue.Add(meshData.Coord);
        }
        else if (!ReferenceEquals(oldPending, meshData))
        {
            oldPending.ReturnToPool();
        }
        _pendingMeshUploads[meshData.Coord] = meshData;
    }

    private void EnsureFoveaUploadScratch(int count)
    {
        if (_foveaTargets.Length >= count) return;
        int newCap = Math.Max(count, _foveaTargets.Length * 2);
        _foveaTargets = new DetailTarget[newCap];
        _foveaLevels = new byte[newCap];
        _foveaOrder = new int[newCap];
        _foveaSortScratch = new ulong[newCap];
    }

    /// <summary>
    /// Processes up to <see cref="MaxGpuUploadsPerFrame"/> chunk mesh uploads to the GPU scene graph.
    /// When foveated presentation is active, <see cref="ObserverDetailScorer.PrioritizeChunkCoords"/> scores queued
    /// chunks by gaze-cone eccentricity, screen-space voxel size, and angular velocity so foveal chunks upload first.
    /// </summary>
    public void ProcessQueuedMeshUploads()
    {
        if (_uploadQueue.Count == 0) return;

        ulong frame = Engine.GetProcessFrames();
        if (frame != _uploadBudgetFrame)
        {
            _uploadBudgetFrame = frame;
            _uploadsThisFrame = 0;
        }
        EnsureMaterialLoaded();
        int effectiveBudget = _uploadQueue.Count > 48 ? Math.Max(MaxGpuUploadsPerFrame, 64) : MaxGpuUploadsPerFrame;
        int uploadsThisFrame = 0;
        int remainingBudget = effectiveBudget - _uploadsThisFrame;
        if (remainingBudget <= 0) return;

        if (_hasFoveaObserver && _foveaSettings.Enabled && _uploadQueue.Count > 1)
        {
            int pendingCount = _uploadQueue.Count;
            EnsureFoveaUploadScratch(pendingCount);
            Span<ChunkCoord> queueSpan = System.Runtime.InteropServices.CollectionsMarshal.AsSpan(_uploadQueue);
            ObserverDetailScorer.PrioritizeChunkCoords(
                in _foveaView,
                _foveaSettled,
                in _foveaSettings,
                queueSpan,
                _foveaTargets.AsSpan(0, pendingCount),
                _foveaLevels.AsSpan(0, pendingCount),
                _foveaOrder.AsSpan(0, pendingCount),
                _foveaSortScratch.AsSpan(0, pendingCount));

            int uploadCount = Math.Min(remainingBudget, pendingCount);
            for (int k = 0; k < uploadCount; k++)
            {
                ChunkCoord coord = queueSpan[_foveaOrder[k]];
                if (_pendingMeshUploads.Remove(coord, out ChunkMeshData? meshData))
                {
                    var chunkNode = GetOrCreateChunkNode(coord);
                    chunkNode.UpdateMesh(meshData, _terrainMaterial, _fluidMaterial);
                    meshData.ReturnToPool();
                    uploadsThisFrame++;
                    _uploadsThisFrame++;
                    ProfiledMeshesApplied++;
                }
            }

            // Compact remaining non-uploaded chunks in-place without heap allocation.
            int writeIdx = 0;
            for (int i = 0; i < pendingCount; i++)
            {
                ChunkCoord coord = _uploadQueue[i];
                if (_pendingMeshUploads.ContainsKey(coord))
                {
                    _uploadQueue[writeIdx++] = coord;
                }
            }
            _uploadQueue.RemoveRange(writeIdx, pendingCount - writeIdx);
        }
        else
        {
            if (_uploadQueue.Count > 1)
            {
                _nearestUploadComparer ??= (a, b) =>
                {
                    int dax = a.X - _streamingCenter.X;
                    int daz = a.Z - _streamingCenter.Z;
                    int dbx = b.X - _streamingCenter.X;
                    int dbz = b.Z - _streamingCenter.Z;
                    int da = (dax * dax) + (daz * daz);
                    int db = (dbx * dbx) + (dbz * dbz);
                    return da.CompareTo(db);
                };
                _uploadQueue.Sort(_nearestUploadComparer);
            }

            int processed = 0;
            while (processed < _uploadQueue.Count && _uploadsThisFrame < effectiveBudget)
            {
                ChunkCoord coord = _uploadQueue[processed++];

                if (_pendingMeshUploads.Remove(coord, out ChunkMeshData? meshData))
                {
                    var chunkNode = GetOrCreateChunkNode(coord);
                    chunkNode.UpdateMesh(meshData, _terrainMaterial, _fluidMaterial);
                    meshData.ReturnToPool();
                    uploadsThisFrame++;
                    _uploadsThisFrame++;
                    ProfiledMeshesApplied++;
                }
            }

            if (processed > 0)
            {
                _uploadQueue.RemoveRange(0, processed);
            }
        }

        if (uploadsThisFrame > 0)
        {
            InvalidateSliceCap();
        }
    }

    /// <summary>
    /// Explicitly updates or adds a mesh directly from the main thread (e.g. at startup or immediate player edits),
    /// optionally overriding the terrain shader material (e.g. for custom Fog of War 3D texture shaders).
    /// </summary>
    public void ApplyChunkMesh(ChunkMeshData meshData, Material? customTerrainMaterial = null)
    {
        ProfiledMeshesApplied++;
        EnsureMaterialLoaded();
        if (_pendingMeshUploads.Remove(meshData.Coord, out var superseded) && !ReferenceEquals(superseded, meshData))
        {
            superseded.ReturnToPool();
        }
        var chunkNode = GetOrCreateChunkNode(meshData.Coord);
        chunkNode.UpdateMesh(meshData, customTerrainMaterial ?? _terrainMaterial, _fluidMaterial);
        meshData.ReturnToPool();
        InvalidateSliceCap();
    }

    /// <summary>
    /// Removes and recycles the visual GPU mesh node for an unloaded chunk into the node pool.
    /// </summary>
    public void UnloadChunkMesh(ChunkCoord coord)
    {
        if (_pendingMeshUploads.Remove(coord, out var pending))
        {
            pending.ReturnToPool();
        }
        if (_chunkNodes.TryGetValue(coord, out VoxelChunkNode? node))
        {
            _chunkNodes.Remove(coord);
            if (node != null && IsInstanceValid(node))
            {
                node.Visible = false;
                node.ClearMeshes();
                node.CollisionShape.Shape = null;
                _recycledNodes.Enqueue(node);
                InvalidateSliceCap();
            }
        }
    }

    public override void _ExitTree()
    {
        foreach (var pending in _pendingMeshUploads.Values)
        {
            pending.ReturnToPool();
        }
        _pendingMeshUploads.Clear();
        _uploadQueue.Clear();
        while (_recycledNodes.Count > 0)
        {
            var node = _recycledNodes.Dequeue();
            if (node != null && IsInstanceValid(node))
            {
                node.QueueFree();
            }
        }
        foreach (var node in _chunkNodes.Values)
        {
            if (node != null && IsInstanceValid(node))
            {
                node.QueueFree();
            }
        }
        _chunkNodes.Clear();
    }

    /// <summary>
    /// Removes a limb from a humanoid rig and makes the limb a free body. Main thread only.
    /// Returns false if the rig has no such limb or the limb is already gone.
    /// </summary>
    /// <summary>Top of the ground (world Y) below a point, from the real voxels. Severed body parts fall to it.</summary>
    public System.Func<Vector3, float>? GroundHeightAt { get; set; }

    public bool SeverLimbOnRig(HumanoidVoxelRigNode rig, ulong victimEntityId, byte rigPartId, Vector3 linearVelocity, Vector3 angularVelocity)
    {
        if (!rig.TrySeverLimb(rigPartId, out var detachedPos, out var detachedExtents, out var limbColor))
        {
            return false;
        }
        if (_severedCapShader != null)
        {
            var flyingLimb = new SeveredVoxelLimbNode();
            flyingLimb.Initialize(victimEntityId, rigPartId, detachedPos, linearVelocity, angularVelocity, detachedExtents, limbColor, _severedCapShader);
            flyingLimb.VoxelWorld = VoxelWorldVolume;
            flyingLimb.GroundHeightAt = GroundHeightAt;
            AddChild(flyingLimb);
        }
        return true;
    }
}
