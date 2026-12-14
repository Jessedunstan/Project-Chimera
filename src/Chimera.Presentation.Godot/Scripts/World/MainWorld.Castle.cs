using System;
using System.Threading.Tasks;
using Godot;
using Chimera.Core.Macro.Settlements;
using Chimera.Core.MathEngine;
using Chimera.Presentation.Godot.Camera;
using Chimera.Presentation.Godot.Voxel;

namespace Chimera.Presentation.Godot.World;

/// <summary>
/// The Human castle. Core: <see cref="HumanCastleSiteLocator"/> (the site), <see cref="HumanCastlePlan"/> (the jobs of
/// real voxels) and <see cref="HumanCastleSettlementEngine"/> (the builders). Sliders 930 - 949.
/// Start-up: a background task locates the site and makes the plan, so the main thread does not wait for the scan.
/// Simulation worker: engine step, voxel writes, remesh request, double-buffered worker render states.
/// Main thread: <see cref="CastleWorkerPresenter"/> (<see cref="HumanoidVoxelRigNode"/> builders + carried blocks) and <c>/castle</c>.
/// </summary>
public partial class MainWorld
{
    private readonly HumanCastleRenderState[][] _castleRenderBuffers =
    {
        new HumanCastleRenderState[HumanCastleSettlementEngine.MaxHumans],
        new HumanCastleRenderState[HumanCastleSettlementEngine.MaxHumans]
    };

    private volatile HumanCastlePlan? _castlePlan;
    private volatile HumanCastleSettlementEngine? _castleEngine; // stepped by the simulation worker only
    private CastleWorkerPresenter? _castlePresenter;
    private volatile int _castleRenderFrontIndex;
    private volatile int _castleRenderCount;
    private volatile string _castleStatus = "Human castle: the site survey is in progress.";
    private volatile string _castleDetail = string.Empty;
    private bool _castleRemeshPending;                          // simulation worker only
    private bool _castleSurveyStarted;                          // main thread only

    /// <summary>Main thread, at world start: starts the site survey and the plan on a background task.</summary>
    private void SetupHumanCastle()
    {
        var settings = HumanCastleSettings.FromBank(_commandLineSliderBank);
        if (!settings.Enabled)
        {
            _castleStatus = "Human castle: off (slider HumanCastleEnabled = 0). Type /castle on to survey a site.";
            return;
        }
        if (_castleSurveyStarted) return;
        _castleSurveyStarted = true;
        _castleStatus = "Human castle: the site survey is in progress.";

        if (_castlePresenter == null)
        {
            _castlePresenter = new CastleWorkerPresenter
            {
                Name = "CastleWorkerPresenter",
                VisibleRangeM = _config.RenderDistanceChunks * Chimera.Core.Voxels.VoxelChunk.SizeX,
                FramePollCallback = UpdateCastlePresentation
            };
            AddChild(_castlePresenter);
        }

        var stratigraphy = _stratigraphy;
        int fromX = (int)MathF.Round(_shelterCenterPos.X);
        int fromZ = (int)MathF.Round(_shelterCenterPos.Z);
        int[] avoidX = Array.Empty<int>(), avoidZ = Array.Empty<int>();
        if (_elvenSettlement != null)
        {
            var heart = _elvenSettlement.GetTree(_elvenSettlement.HeartTreeIndex);
            avoidX = new[] { heart.OriginX };
            avoidZ = new[] { heart.OriginZ };
        }

        Task.Run(() =>
        {
            try
            {
                PlanHumanCastle(stratigraphy, settings, fromX, fromZ, avoidX, avoidZ);
            }
            catch (Exception ex)
            {
                // No code awaits this task, so the task reports its own failure.
                _castleStatus = $"Human castle: the plan failed ({ex.GetType().Name}: {ex.Message}). No castle in this world.";
                GD.PrintErr($"[Chimera.Castle] The castle plan failed: {ex}");
            }
        });
    }

    /// <summary>Background task: locates the site, makes the plan and the engine, and publishes them.</summary>
    private void PlanHumanCastle(Chimera.Core.Macro.Geology.GeologicalStratigraphyGenerator stratigraphy, HumanCastleSettings settings, int fromX, int fromZ, int[] avoidX, int[] avoidZ)
    {
        {
            var watch = System.Diagnostics.Stopwatch.StartNew();
            HumanCastlePlan? plan = HumanCastlePlan.CreateNear(stratigraphy, settings, fromX, fromZ, avoidX, avoidZ);
            if (plan == null)
            {
                _castleStatus = "Human castle: no defensible dry hill with building stone in range. No castle in this world.";
                GD.Print($"[Chimera.Castle] No castle site near the shelter ({watch.ElapsedMilliseconds} ms).");
                return;
            }

            _castlePlan = plan;
            _castleEngine = new HumanCastleSettlementEngine(plan, settings);
            float distance = new Vector2(plan.Site.CenterX - fromX, plan.Site.CenterZ - fromZ).Length();
            _castleStatus = $"Human castle: planned on a hill {plan.Site.HeightAboveRing:F1} m above its ring, {distance:F0} m from the shelter (builders work while it is loaded: /castle go).";
            GD.Print($"[Chimera.Castle] Site and plan in {watch.ElapsedMilliseconds} ms (background task): centre ({plan.Site.CenterX}, {plan.Site.SurfaceY}, {plan.Site.CenterZ}), " +
                     $"{plan.JobCount} jobs, {plan.OpCount} voxels ({plan.StoneVoxelCount} {plan.Stone}), {plan.TerrainVoxelsReplaced} terrain voxels in foundations, " +
                     $"gate side {plan.GateSide}, wall top Y {plan.WallTopY}, keep {plan.KeepFloorCount} floors, {settings.Population} builders.");
            if (plan.IsTruncated)
            {
                GD.PrintErr($"[Chimera.Castle] The plan is larger than {HumanCastlePlan.MaxVoxelOps} voxels and is cut short. Lower HumanCastlePopulation.");
            }
        }
    }

    /// <summary>Simulation worker, each tick.</summary>
    private void StepHumanCastle(ulong microTick)
    {
        var engine = _castleEngine;
        if (engine == null) return;

        engine.StepMicroTick(microTick, _voxelWorld);
        int back = _castleRenderFrontIndex ^ 1;
        _castleRenderCount = engine.ProjectRenderStates(_castleRenderBuffers[back]);
        _castleRenderFrontIndex = back;

        if (engine.WorldModifiedThisTick) _castleRemeshPending = true;
        if (_castleRemeshPending && microTick % ConstructionRemeshIntervalTicks == 0)
        {
            _castleRemeshPending = false;
            RequestRemesh(RemeshWriter.Castle);
        }

        if (microTick % HudStatusIntervalTicks == 0)
        {
            var t = engine.GetTelemetry();
            string wait = t.WaitReason switch
            {
                HumanCastleWaitReason.ChunksNotLoaded => " | waiting: the castle site is not loaded (/castle go)",
                HumanCastleWaitReason.NoReachableStone => " | waiting: no stone in reach of a quarry",
                HumanCastleWaitReason.NoWorkers => " | waiting: no workers",
                HumanCastleWaitReason.Done => " | the castle is complete",
                _ => string.Empty
            };
            _castleDetail = $"Jobs {t.JobsDone}/{t.JobsTotal} ({t.OpsDone}/{t.OpsTotal} voxels) | {t.Population} people: {t.Quarrying} quarry, {t.Hauling} haul, {t.Laying} lay, {t.Resting} rest, {t.Eating} eat, {t.Waiting} wait | " +
                            $"stone cut {t.StoneQuarried}, laid {t.StonePlaced}, in hands {t.StoneInHands}, spoil {t.SpoilRemoved}{wait}";
        }
    }

    /// <summary>Command Chat: <c>/castle</c> and <c>/castle go</c>.</summary>
    private bool TryHandleCastleCommand(string verb, string[] parts)
    {
        if (verb != "/castle") return false;

        if (parts.Length > 1 && parts[1].Equals("on", StringComparison.OrdinalIgnoreCase))
        {
            _commandLineSliderBank.SetSliderValue(SliderId.HumanCastleEnabled, 1.0f);
            SetupHumanCastle();
            _commandChat?.AddLogMessage($"[color=#ffb74d]🏰 {_castleStatus}[/color]");
            return true;
        }

        var plan = _castlePlan;
        if (plan == null)
        {
            _commandChat?.AddLogMessage($"[color=#ffb74d]🏰 {_castleStatus}[/color]");
            return true;
        }

        if (parts.Length > 1 && parts[1].Equals("go", StringComparison.OrdinalIgnoreCase))
        {
            (int gx, int gz) = plan.GateOutside;
            TeleportHero(DrySurfaceFeet(gx, gz) + new Vector3(0.0f, CameraController.PlayerEyeHeight, 0.0f)); // plan.G is the stratigraphy surface
            _commandChat?.AddLogMessage("[color=#ffb74d]🏰 You stand before the gate of the Human castle. The builders work while the site is loaded.[/color]");
            return true;
        }

        Vector3 hero = _cameraController?.HeroPosition ?? Vector3.Zero;
        Vector3 to = new Vector3(plan.Site.CenterX + 0.5f, hero.Y, plan.Site.CenterZ + 0.5f) - hero;
        string arrow = string.Empty;
        Vector3 forward = _cameraController?.Camera != null ? -_cameraController.Camera.GlobalTransform.Basis.Z : Vector3.Zero;
        forward.Y = 0.0f;
        if (to.LengthSquared() >= 1.0f && forward.LengthSquared() > 1e-6f)
        {
            // Clockwise angle from the view direction to the castle, in eighths of a turn (as the elven grove compass).
            float angle = MathF.Atan2((forward.X * to.Z) - (forward.Z * to.X), forward.Dot(to));
            arrow = ElvenCompassArrows[((int)MathF.Round(angle / (MathF.PI / 4.0f)) + ElvenCompassArrows.Length) % ElvenCompassArrows.Length];
        }

        _commandChat?.AddLogMessage($"[color=#ffb74d]🏰 {_castleStatus}[/color]");
        int visibleBuilders = _castlePresenter?.VisibleWorkerCount ?? 0;
        _commandChat?.AddLogMessage($"Castle centre ({plan.Site.CenterX}, {plan.Site.SurfaceY}, {plan.Site.CenterZ}): {to.Length():F0} m {arrow} from the Hero ({visibleBuilders} builders rendered in range).");
        if (_castleDetail.Length > 0) _commandChat?.AddLogMessage(_castleDetail);
        _commandChat?.AddLogMessage("Commands: /castle | /castle go | /castle on");
        return true;
    }

    /// <summary>Main thread, each frame: projects castle worker snapshots onto articulated voxel rigs.</summary>
    private void UpdateCastlePresentation(CastleWorkerPresenter presenter)
    {
        Vector3 camPos = _cameraController?.Camera?.GlobalPosition ?? _cameraController?.HeroPosition ?? Vector3.Zero;
        presenter.UpdateFromStates(_castleRenderBuffers[_castleRenderFrontIndex], _castleRenderCount, camPos);
    }
}
