using System;
using System.Collections.Concurrent;
using Godot;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Physics.Hydrology;
using Chimera.Core.Presentation;
using Chimera.Core.Voxels;
using SVector3 = System.Numerics.Vector3;

namespace Chimera.Presentation.Godot.World;

/// <summary>
/// Live unification &amp; presentation wiring for <see cref="DfPressurizedHydrologyEngine"/>:
/// pressurized 0-7 fluid heads, U-tube upward fountains, material shear-yield dam blowouts,
/// high-velocity silt scour/deposition, F3/HUD telemetry, Command Chat (/pressurized, /surge, /breach),
/// and GPU fluid splash VFX on hydrostatic wall breaches.
/// </summary>
public partial class MainWorld
{
    private const int PressurizedHydrologySizeX = 48;
    private const int PressurizedHydrologySizeY = 28;
    private const int PressurizedHydrologySizeZ = 48;
    private const int PressurizedRecenterThresholdXZ = 12;
    private const int PressurizedRecenterThresholdY = 7;

    private readonly record struct PressurizedHydrologyCommand(string Verb, int WorldX, int WorldY, int WorldZ);

    private DfPressurizedHydrologyEngine _pressurizedHydrologyEngine = null!;
    private int _pressurizedOffsetX;
    private int _pressurizedOffsetY;
    private int _pressurizedOffsetZ;
    private int _pressurizedLastAnchorX;
    private int _pressurizedLastAnchorY;
    private int _pressurizedLastAnchorZ;
    private ulong _lastPressurizedBreachTick;
    private int _lastSeenPresentationBlowouts;
    private int _pressurizedLastBreachWorldX;
    private int _pressurizedLastBreachWorldY;
    private int _pressurizedLastBreachWorldZ;
    private float _pressurizedLastBreachPressureKPa;
    private float _pressurizedLastBreachShearYieldKPa;
    private float _pressurizedLastBreachBurstSpeedMps;
    private MaterialId _pressurizedLastBreachMaterial;
    private readonly DfHydrologyBreachEvent[] _pressurizedBreachScratch = new DfHydrologyBreachEvent[32];
    private readonly ConcurrentQueue<PressurizedHydrologyCommand> _pendingPressurizedCommands = new();
    private DfPressurizedHydrologyTelemetry _workerPressurizedTelemetry;

    /// <summary>Initializes the pressurized hydrology window anchored near spawn and populates from VoxelWorld.</summary>
    private void InitializePressurizedHydrology(int anchorX, int groundY, int anchorZ)
    {
        _pressurizedHydrologyEngine = new DfPressurizedHydrologyEngine(
            PressurizedHydrologySizeX,
            PressurizedHydrologySizeY,
            PressurizedHydrologySizeZ);

        RecenterPressurizedHydrologyOnWorker(anchorX, groundY - 4, anchorZ);
        _pressurizedHydrologyEngine.Step(0);
        DrainAndApplyPressurizedBreaches(0);
        RefreshWorkerPressurizedTelemetry();
    }

    private void RecenterPressurizedHydrologyOnWorker(int centerWorldX, int centerWorldY, int centerWorldZ)
    {
        if (_pressurizedHydrologyEngine == null || _voxelWorld == null) return;

        _pressurizedOffsetX = centerWorldX - (PressurizedHydrologySizeX / 2);
        _pressurizedOffsetY = centerWorldY - (PressurizedHydrologySizeY / 2);
        _pressurizedOffsetZ = centerWorldZ - (PressurizedHydrologySizeZ / 2);
        _pressurizedLastAnchorX = centerWorldX;
        _pressurizedLastAnchorY = centerWorldY;
        _pressurizedLastAnchorZ = centerWorldZ;

        SubterraneanHydrologyCoupler.PopulateFromVoxelWorld(
            _pressurizedHydrologyEngine,
            _voxelWorld,
            _pressurizedOffsetX,
            _pressurizedOffsetY,
            _pressurizedOffsetZ);
    }

    /// <summary>
    /// Simulation worker: notifies <see cref="DfPressurizedHydrologyEngine"/> when a solid voxel is mined,
    /// recentering onto active aquifers if out of bounds, and evaluates immediate hydrostatic shear breach.
    /// </summary>
    private bool OnVoxelMinedPressurizedHydrology(int worldX, int worldY, int worldZ, ulong microTick, out float localHeadKPa)
    {
        localHeadKPa = 0f;
        if (_pressurizedHydrologyEngine == null || _voxelWorld == null) return false;

        int lx = worldX - _pressurizedOffsetX;
        int ly = worldY - _pressurizedOffsetY;
        int lz = worldZ - _pressurizedOffsetZ;
        bool inBounds = _pressurizedHydrologyEngine.InBounds(lx, ly, lz);
        bool hasWaterNeighbor = SubterraneanHydrologyCoupler.HasAdjacentWaterVoxel(_voxelWorld, worldX, worldY, worldZ);

        if (!inBounds && hasWaterNeighbor)
        {
            RecenterPressurizedHydrologyOnWorker(worldX, worldY, worldZ);
            inBounds = true;
        }

        if (!inBounds) return false;

        bool breachedAdjacentWater = SubterraneanHydrologyCoupler.NotifyVoxelMined(
            _pressurizedHydrologyEngine,
            worldX,
            worldY,
            worldZ,
            _pressurizedOffsetX,
            _pressurizedOffsetY,
            _pressurizedOffsetZ,
            out localHeadKPa);

        if (breachedAdjacentWater || hasWaterNeighbor)
        {
            _pressurizedHydrologyEngine.Step(microTick);
            DrainAndApplyPressurizedBreaches(microTick);
            if (SubterraneanHydrologyCoupler.SynchronizeToVoxelWorld(
                _pressurizedHydrologyEngine,
                _voxelWorld,
                _pressurizedOffsetX,
                _pressurizedOffsetY,
                _pressurizedOffsetZ) > 0)
            {
                RequestRemesh(RemeshWriter.PressurizedHydrology);
            }
            RefreshWorkerPressurizedTelemetry();
            return true;
        }

        return false;
    }

    /// <summary>Simulation worker: notifies <see cref="DfPressurizedHydrologyEngine"/> when a solid block is placed to seal a breach.</summary>
    private bool OnSolidVoxelPlacedPressurizedHydrology(int worldX, int worldY, int worldZ, MaterialId material)
    {
        if (_pressurizedHydrologyEngine == null) return false;
        return SubterraneanHydrologyCoupler.NotifySolidVoxelPlaced(
            _pressurizedHydrologyEngine,
            worldX,
            worldY,
            worldZ,
            _pressurizedOffsetX,
            _pressurizedOffsetY,
            _pressurizedOffsetZ,
            material);
    }

    /// <summary>Simulation worker: steps <see cref="DfPressurizedHydrologyEngine"/> at 10 Hz, processes chat requests, and syncs to VoxelWorld.</summary>
    private void StepPressurizedHydrologyOnWorker(ulong microTick, SVector3 heroPos)
    {
        if (_pressurizedHydrologyEngine == null || _voxelWorld == null) return;

        bool forceStep = false;
        while (_pendingPressurizedCommands.TryDequeue(out var cmd))
        {
            if (cmd.Verb == "recenter")
            {
                RecenterPressurizedHydrologyOnWorker(cmd.WorldX, cmd.WorldY, cmd.WorldZ);
                forceStep = true;
            }
            else if (cmd.Verb == "breach")
            {
                var target = _voxelWorld.GetVoxel(cmd.WorldX, cmd.WorldY, cmd.WorldZ);
                if (target.IsSolid)
                {
                    _voxelWorld.SetVoxel(cmd.WorldX, cmd.WorldY, cmd.WorldZ, Chimera.Core.Voxels.Voxel.Air);
                    RequestRemesh(RemeshWriter.PressurizedHydrology);
                }
                OnVoxelMinedPressurizedHydrology(cmd.WorldX, cmd.WorldY, cmd.WorldZ, microTick, out float headKPa);
                if (SubterraneanHydrologyCoupler.PropagateLocalVoxelBreach(_voxelWorld, cmd.WorldX, cmd.WorldY, cmd.WorldZ, out float localHeadKPa))
                {
                    headKPa = MathF.Max(headKPa, localHeadKPa);
                    RequestRemesh(RemeshWriter.PressurizedHydrology);
                }
                _lastMiningFeedback = headKPa > 0f
                    ? $"[HYDROLOGY BREACH] Channel breached at ({cmd.WorldX}, {cmd.WorldY}, {cmd.WorldZ}) ({headKPa:F1} kPa head)!"
                    : $"[BREACH] Excavated ({cmd.WorldX}, {cmd.WorldY}, {cmd.WorldZ}) — no pressurized reservoir adjacent.";
                forceStep = true;
            }
            else if (cmd.Verb == "surge")
            {
                // Anchor pressurized window at target and construct a localized 5m water column behind a weak peat dam wall
                RecenterPressurizedHydrologyOnWorker(cmd.WorldX, cmd.WorldY, cmd.WorldZ);
                for (int dy = 0; dy <= 5; dy++)
                {
                    _voxelWorld.SetVoxel(cmd.WorldX, cmd.WorldY + dy, cmd.WorldZ,
                        Chimera.Core.Voxels.Voxel.CreateFluid(MaterialId.LiquidWater, Chimera.Core.Voxels.Voxel.StandardRoomTemperatureK, 0, 7));
                }
                // Weak SoilPeat retaining block (40 kPa shear yield < 5m water column ~49 kPa) with open air spillway beyond
                _voxelWorld.SetVoxel(cmd.WorldX + 1, cmd.WorldY, cmd.WorldZ, Chimera.Core.Voxels.Voxel.CreateSolid(MaterialId.SoilPeat));
                _voxelWorld.SetVoxel(cmd.WorldX + 2, cmd.WorldY, cmd.WorldZ, Chimera.Core.Voxels.Voxel.Air);
                _voxelWorld.SetVoxel(cmd.WorldX - 1, cmd.WorldY, cmd.WorldZ, Chimera.Core.Voxels.Voxel.CreateSolid(MaterialId.RockGranite));
                _voxelWorld.SetVoxel(cmd.WorldX, cmd.WorldY, cmd.WorldZ + 1, Chimera.Core.Voxels.Voxel.CreateSolid(MaterialId.RockGranite));
                _voxelWorld.SetVoxel(cmd.WorldX, cmd.WorldY, cmd.WorldZ - 1, Chimera.Core.Voxels.Voxel.CreateSolid(MaterialId.RockGranite));

                SubterraneanHydrologyCoupler.PopulateFromVoxelWorld(
                    _pressurizedHydrologyEngine,
                    _voxelWorld,
                    _pressurizedOffsetX,
                    _pressurizedOffsetY,
                    _pressurizedOffsetZ);

                _pressurizedHydrologyEngine.Step(microTick);
                _pressurizedHydrologyEngine.Step(microTick + 1);
                DrainAndApplyPressurizedBreaches(microTick);
                SubterraneanHydrologyCoupler.SynchronizeToVoxelWorld(
                    _pressurizedHydrologyEngine,
                    _voxelWorld,
                    _pressurizedOffsetX,
                    _pressurizedOffsetY,
                    _pressurizedOffsetZ);
                RequestRemesh(RemeshWriter.PressurizedHydrology);
                forceStep = true;
            }
        }

        // Track hero smoothly with hysteresis so the active window always surrounds the player
        int heroX = (int)MathF.Floor(heroPos.X);
        int heroY = (int)MathF.Floor(heroPos.Y);
        int heroZ = (int)MathF.Floor(heroPos.Z);
        int targetCenterY = heroY - 2;
        int dx = Math.Abs(heroX - _pressurizedLastAnchorX);
        int dyAnchor = Math.Abs(targetCenterY - _pressurizedLastAnchorY);
        int dz = Math.Abs(heroZ - _pressurizedLastAnchorZ);

        bool outsideMargin = dx >= PressurizedRecenterThresholdXZ ||
                             dyAnchor >= PressurizedRecenterThresholdY ||
                             dz >= PressurizedRecenterThresholdXZ;
        bool urgentOutside = dx >= (PressurizedHydrologySizeX / 2) - 2 ||
                             dyAnchor >= (PressurizedHydrologySizeY / 2) - 2 ||
                             dz >= (PressurizedHydrologySizeZ / 2) - 2;

        if (urgentOutside || (outsideMargin && (microTick - _lastPressurizedBreachTick) > 120))
        {
            // Flush any pending fluid/IsWetSoil state before shifting the active window
            if (_pressurizedHydrologyEngine.TotalWaterVolume > 0 &&
                SubterraneanHydrologyCoupler.SynchronizeToVoxelWorld(
                    _pressurizedHydrologyEngine,
                    _voxelWorld,
                    _pressurizedOffsetX,
                    _pressurizedOffsetY,
                    _pressurizedOffsetZ) > 0)
            {
                RequestRemesh(RemeshWriter.PressurizedHydrology);
            }

            RecenterPressurizedHydrologyOnWorker(heroX, targetCenterY, heroZ);
            RefreshWorkerPressurizedTelemetry();
        }
        else if (!forceStep && microTick % 60 == 0 && _pressurizedHydrologyEngine.TotalWaterVolume == 0)
        {
            // 1 Hz zero-GC refresh when dry so newly placed/channeled water inside the window is picked up
            SubterraneanHydrologyCoupler.PopulateFromVoxelWorld(
                _pressurizedHydrologyEngine,
                _voxelWorld,
                _pressurizedOffsetX,
                _pressurizedOffsetY,
                _pressurizedOffsetZ);
        }

        if (forceStep || (microTick % 6 == 0 && _pressurizedHydrologyEngine.TotalWaterVolume > 0))
        {
            _pressurizedHydrologyEngine.Step(microTick);
            DrainAndApplyPressurizedBreaches(microTick);
            if (SubterraneanHydrologyCoupler.SynchronizeToVoxelWorld(
                _pressurizedHydrologyEngine,
                _voxelWorld,
                _pressurizedOffsetX,
                _pressurizedOffsetY,
                _pressurizedOffsetZ) > 0)
            {
                RequestRemesh(RemeshWriter.PressurizedHydrology);
            }
            RefreshWorkerPressurizedTelemetry();
        }
    }

    private void DrainAndApplyPressurizedBreaches(ulong microTick)
    {
        int count = _pressurizedHydrologyEngine.DrainBreachEvents(_pressurizedBreachScratch);
        if (count <= 0) return;

        for (int i = 0; i < count; i++)
        {
            ref readonly var ev = ref _pressurizedBreachScratch[i];
            _pressurizedLastBreachWorldX = _pressurizedOffsetX + ev.X;
            _pressurizedLastBreachWorldY = _pressurizedOffsetY + ev.Y;
            _pressurizedLastBreachWorldZ = _pressurizedOffsetZ + ev.Z;
            _pressurizedLastBreachPressureKPa = ev.PressureHeadKPa;
            _pressurizedLastBreachShearYieldKPa = ev.MaterialShearYieldKPa;
            _pressurizedLastBreachBurstSpeedMps = ev.BurstSpeedMps;
            _pressurizedLastBreachMaterial = ev.VoxelMaterialId != 0
                ? (MaterialId)ev.VoxelMaterialId
                : DfPressurizedHydrologyEngine.MapDfCodeToMaterialId(ev.DfMaterialCode);
            _lastPressurizedBreachTick = microTick;
        }
    }

    private void RefreshWorkerPressurizedTelemetry()
    {
        if (_pressurizedHydrologyEngine == null) return;
        _workerPressurizedTelemetry = new DfPressurizedHydrologyTelemetry(
            MaxPressureHeadKPa: _pressurizedHydrologyEngine.MaxPressureHeadObserved,
            TotalWallBlowouts: _pressurizedHydrologyEngine.TotalWallBlowouts,
            TotalSiltScoured: _pressurizedHydrologyEngine.TotalSiltScoured,
            TotalSiltDeposited: _pressurizedHydrologyEngine.TotalSiltDeposited,
            TotalWaterVolume: _pressurizedHydrologyEngine.TotalWaterVolume,
            WindowOriginX: _pressurizedOffsetX,
            WindowOriginY: _pressurizedOffsetY,
            WindowOriginZ: _pressurizedOffsetZ,
            LastBreachWorldX: _pressurizedLastBreachWorldX,
            LastBreachWorldY: _pressurizedLastBreachWorldY,
            LastBreachWorldZ: _pressurizedLastBreachWorldZ,
            LastBreachPressureKPa: _pressurizedLastBreachPressureKPa,
            LastBreachShearYieldKPa: _pressurizedLastBreachShearYieldKPa,
            LastBreachBurstSpeedMps: _pressurizedLastBreachBurstSpeedMps,
            LastBreachMaterial: _pressurizedLastBreachMaterial,
            LastBreachTick: _lastPressurizedBreachTick);
    }

    /// <summary>Main thread: triggers fluid splash VFX, alert banner, and Command Chat telemetry on hydrostatic wall blowouts.</summary>
    private void ProcessPressurizedHydrologyPresentation(WorldRenderSnapshot snapshot)
    {
        var pTel = snapshot.PressurizedHydrology;
        if (pTel.TotalWallBlowouts <= _lastSeenPresentationBlowouts) return;

        int newBlowouts = pTel.TotalWallBlowouts - _lastSeenPresentationBlowouts;
        _lastSeenPresentationBlowouts = pTel.TotalWallBlowouts;

        var breachPos = new SVector3(
            pTel.LastBreachWorldX + 0.5f,
            pTel.LastBreachWorldY + 0.5f,
            pTel.LastBreachWorldZ + 0.5f);

        float splashScale = Math.Clamp(pTel.LastBreachBurstSpeedMps / 15.0f, 0.25f, 1.0f);
        TriggerFluidSplash(breachPos, inMagma: false, size01: splashScale);

        string matName = pTel.LastBreachMaterial != MaterialId.None
            ? MaterialRegistry.GetMaterialName(pTel.LastBreachMaterial)
            : "Weak Soil";

        string msg = $"HYDROSTATIC BLOWOUT: {matName} ({pTel.LastBreachShearYieldKPa:F0} kPa yield) burst under {pTel.LastBreachPressureKPa:F1} kPa head at ({pTel.LastBreachWorldX}, {pTel.LastBreachWorldY}, {pTel.LastBreachWorldZ}) [{pTel.LastBreachBurstSpeedMps:F1} m/s, +{newBlowouts}]!";
        _lastMiningFeedback = msg;
        TriggerAlertBanner($"💦 {msg}", 4.0f, new Color(0.2f, 0.8f, 1.0f));
        _commandChat?.AddLogMessage($"[color=#29b6f6]💦 Pressurized Hydrology Blowout:[/color] {matName} sheared ({pTel.LastBreachPressureKPa:F1} kPa > {pTel.LastBreachShearYieldKPa:F0} kPa) at ({pTel.LastBreachWorldX}, {pTel.LastBreachWorldY}, {pTel.LastBreachWorldZ}) | Jet: {pTel.LastBreachBurstSpeedMps:F1} m/s | Total Blowouts: {pTel.TotalWallBlowouts}");
    }

    /// <summary>Main thread: samples local hydrostatic pressure or wall shear stress for targeted block inspection.</summary>
    private bool TrySamplePressurizedTelemetryAtWorld(int wx, int wy, int wz, out float pressureKPa, out float wallStressKPa, out float flowSpeedMps)
    {
        pressureKPa = 0f;
        wallStressKPa = 0f;
        flowSpeedMps = 0f;
        if (_pressurizedHydrologyEngine == null) return false;

        int lx = wx - _pressurizedOffsetX;
        int ly = wy - _pressurizedOffsetY;
        int lz = wz - _pressurizedOffsetZ;
        if (!_pressurizedHydrologyEngine.TryGetCellSample(lx, ly, lz, out var cell)) return false;

        pressureKPa = cell.PressureHeadKPa;
        wallStressKPa = cell.StructuralStressKPa;
        flowSpeedMps = cell.VelocityMagnitude;
        return pressureKPa > 0.05f || wallStressKPa > 0.05f;
    }

    /// <summary>Command Chat handlers for /pressurized, /surge, and /breach.</summary>
    private bool TryHandlePressurizedHydrologyCommand(string verb, string[] parts)
    {
        switch (verb)
        {
            case "/pressurized":
            case "pressurized":
                if (parts.Length > 1 && parts[1].Equals("recenter", StringComparison.OrdinalIgnoreCase))
                {
                    var hp = _cameraController?.HeroPosition ?? _shelterCenterPos;
                    _pendingPressurizedCommands.Enqueue(new PressurizedHydrologyCommand(
                        "recenter",
                        (int)MathF.Floor(hp.X),
                        (int)MathF.Floor(hp.Y),
                        (int)MathF.Floor(hp.Z)));
                    _commandChat?.AddLogMessage($"[color=#29b6f6]🌊 Pressurized Hydrology:[/color] Recentering {PressurizedHydrologySizeX}×{PressurizedHydrologySizeY}×{PressurizedHydrologySizeZ} pressurized solver window to ({hp.X:F0}, {hp.Y:F0}, {hp.Z:F0}).");
                }
                else
                {
                    var pTel = _snapshotBuffer?.Current?.PressurizedHydrology ?? _workerPressurizedTelemetry;
                    string lastBreach = pTel.TotalWallBlowouts > 0
                        ? $"Last Blowout: {pTel.LastBreachMaterial} @ ({pTel.LastBreachWorldX},{pTel.LastBreachWorldY},{pTel.LastBreachWorldZ}) ({pTel.LastBreachPressureKPa:F1} kPa > {pTel.LastBreachShearYieldKPa:F0} kPa)"
                        : "No blowouts yet";
                    _commandChat?.AddLogMessage($"[color=#29b6f6]🌊 DfPressurizedHydrologyEngine:[/color] MaxHead={pTel.MaxPressureHeadKPa:F1} kPa | Blowouts={pTel.TotalWallBlowouts} | Silt Scoured={pTel.TotalSiltScoured} / Deposited={pTel.TotalSiltDeposited} | WaterVol={pTel.TotalWaterVolume} | Window=({pTel.WindowOriginX},{pTel.WindowOriginY},{pTel.WindowOriginZ}) | {lastBreach} (0B GC)");
                }
                return true;

            case "/surge":
            case "surge":
                {
                    var hp = _cameraController?.HeroPosition ?? _shelterCenterPos;
                    Vector3 fwd = _cameraController?.Camera != null ? -_cameraController.Camera.GlobalTransform.Basis.Z : Vector3.Forward;
                    int tx = (int)MathF.Floor(hp.X + fwd.X * 5.0f);
                    int ty = (int)MathF.Floor(hp.Y);
                    int tz = (int)MathF.Floor(hp.Z + fwd.Z * 5.0f);
                    _pendingPressurizedCommands.Enqueue(new PressurizedHydrologyCommand("surge", tx, ty, tz));
                    _commandChat?.AddLogMessage($"[color=#29b6f6]🌊 /surge:[/color] Dispatched pressurized 5m aquifer reservoir surge against weak Peat dam at ({tx}, {ty}, {tz})!");
                }
                return true;

            case "/breach":
            case "breach":
                {
                    int bx, by, bz;
                    if (_cameraController?.Camera != null && _voxelWorld != null)
                    {
                        var camPos = _cameraController.Camera.GlobalPosition;
                        var camFwd = -_cameraController.Camera.GlobalTransform.Basis.Z;
                        if (VoxelRaycast.Cast(_voxelWorld, new SVector3(camPos.X, camPos.Y, camPos.Z), new SVector3(camFwd.X, camFwd.Y, camFwd.Z), 24.0f, out var hit))
                        {
                            bx = hit.VoxelX;
                            by = hit.VoxelY;
                            bz = hit.VoxelZ;
                        }
                        else
                        {
                            bx = (int)MathF.Floor(camPos.X + camFwd.X * 3.0f);
                            by = (int)MathF.Floor(camPos.Y);
                            bz = (int)MathF.Floor(camPos.Z + camFwd.Z * 3.0f);
                        }
                    }
                    else
                    {
                        bx = (int)MathF.Floor(_shelterCenterPos.X);
                        by = (int)MathF.Floor(_shelterCenterPos.Y);
                        bz = (int)MathF.Floor(_shelterCenterPos.Z);
                    }
                    _pendingPressurizedCommands.Enqueue(new PressurizedHydrologyCommand("breach", bx, by, bz));
                    _commandChat?.AddLogMessage($"[color=#29b6f6]⛏️ /breach:[/color] Queued hydrostatic dam breach evaluation at ({bx}, {by}, {bz})!");
                }
                return true;

            default:
                return false;
        }
    }
}
