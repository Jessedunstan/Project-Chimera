using Godot;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Micro.AI;
using Chimera.Core.Voxels;
using Chimera.Presentation.Godot.Camera;
using Chimera.Presentation.Godot.Game;
using Chimera.Presentation.Godot.UI;
using Chimera.Presentation.Godot.Magic;
using SVector3 = System.Numerics.Vector3;

namespace Chimera.Presentation.Godot.World;

/// <summary>
/// Mouse input hooks of _UnhandledInput: Commander drag, Hero release and wheel, left click.
/// </summary>
public partial class MainWorld
{
    private bool _commanderClickPending;
    private Vector2 _commanderMouseDownPos;
    private MouseButton _commanderMouseDownButton;

    /// <summary>Mouse motion during a Commander box drag. True: the event is consumed.</summary>
    private bool TryHandleCommanderDragMotionInput(InputEvent @event)
    {
        // 0. Mouse motion during multi-block box drag in Commander Orbit (Game Mash main.ts line 2981)
        if (@event is InputEventMouseMotion mm && _dragStartVoxel.HasValue && _cameraController?.Mode == CameraMode.CommanderOrbit && _cameraController?.Camera != null)
        {
            var drag = _dragStartVoxel.Value;
            var cam = _cameraController!.Camera;
            var rayOrigin = cam.ProjectRayOrigin(mm.Position);
            var rayNormal = cam.ProjectRayNormal(mm.Position);

            if (MathF.Abs(rayNormal.Y) > 0.0001f)
            {
                float t = (drag.PlaneY - rayOrigin.Y) / rayNormal.Y;
                var pt = rayOrigin + rayNormal * t;
                int curX = (int)MathF.Floor(pt.X);
                int curZ = (int)MathF.Floor(pt.Z);

                int minX = Math.Min(drag.X, curX);
                int maxX = Math.Max(drag.X, curX);
                int minZ = Math.Min(drag.Z, curZ);
                int maxZ = Math.Max(drag.Z, curZ);

                float sx = maxX - minX + 1.02f;
                float sz = maxZ - minZ + 1.02f;
                float cx = (minX + maxX + 1) * 0.5f;
                float cz = (minZ + maxZ + 1) * 0.5f;

                if (_selectionMarquee != null && _selectionMarquee.IsDragging)
                {
                    _selectionMarquee.UpdateDrag(new Vector3I(curX, drag.Y, curZ));
                }

                if (_placementPreviewBox != null)
                {
                    _placementPreviewBox.GlobalPosition = new Vector3(cx, drag.Y + 0.5f, cz);
                    _placementPreviewBox.Scale = new Vector3(sx, 1.02f, sz);
                    _placementPreviewBox.Visible = true;
                }
            }
            return true;
        }
        return false;
    }

    /// <summary>Mouse buttons in Commander Orbit: box-drag designations. True: the event is consumed (always in Commander Orbit).</summary>
    private bool TryHandleCommanderMouseButtonInput(InputEventMouseButton mb, Camera3D cam)
    {
        if (_cameraController.Mode == CameraMode.CommanderOrbit)
        {
            if (mb.Pressed)
            {
                if (mb.ButtonIndex == MouseButton.Left || (mb.ButtonIndex == MouseButton.Right && !Input.IsKeyPressed(Key.Alt) && !Input.IsPhysicalKeyPressed(Key.Alt)))
                {
                    _commanderClickPending = true;
                    _commanderMouseDownPos = mb.Position;
                    _commanderMouseDownButton = mb.ButtonIndex;

                    var rayOrigin = cam.ProjectRayOrigin(mb.Position);
                    var rayNormal = cam.ProjectRayNormal(mb.Position);
                    var o = new SVector3(rayOrigin.X, rayOrigin.Y, rayOrigin.Z);
                    var d = new SVector3(rayNormal.X, rayNormal.Y, rayNormal.Z);
                    int sx, sy, sz;
                    float planeY;
                    if (VoxelRaycast.Cast(_voxelWorld, o, d, maxDistance: 160.0f, out var hit))
                    {
                        sx = hit.VoxelX;
                        sy = hit.VoxelY;
                        sz = hit.VoxelZ;
                        planeY = hit.VoxelY + 0.5f;
                    }
                    else if (MathF.Abs(rayNormal.Y) > 0.0001f)
                    {
                        float t = (_currentSliceY - rayOrigin.Y) / rayNormal.Y;
                        if (t <= 0.5f || t >= 320.0f)
                        {
                            return true;
                        }
                        var pt = rayOrigin + rayNormal * t;
                        sx = (int)MathF.Floor(pt.X);
                        sy = (int)MathF.Round(_currentSliceY);
                        sz = (int)MathF.Floor(pt.Z);
                        planeY = _currentSliceY;
                    }
                    else
                    {
                        return true;
                    }

                    _dragStartVoxel = new DragStartVoxel
                    {
                        X = sx,
                        Y = sy,
                        Z = sz,
                        PlaneY = planeY,
                        Button = mb.ButtonIndex
                    };

                    if (_selectionMarquee != null && _architectMenu != null && _architectMenu.CurrentSelection.Category != ArchitectCategory.None)
                    {
                        _selectionMarquee.ActiveDesignationMode = _architectMenu.CurrentSelection.JobKind;
                        _selectionMarquee.IsCancelMode = (mb.ButtonIndex == MouseButton.Right);
                        _selectionMarquee.StartDrag(new Vector3I(sx, sy, sz));
                    }
                    return true;
                }
            }
            else // !mb.Pressed (Mouse Release)
            {
                bool isSmallClick = _commanderClickPending &&
                                    mb.ButtonIndex == _commanderMouseDownButton &&
                                    mb.Position.DistanceSquaredTo(_commanderMouseDownPos) <= 36.0f;
                if (mb.ButtonIndex == _commanderMouseDownButton)
                {
                    _commanderClickPending = false;
                }

                if (_dragStartVoxel.HasValue && mb.ButtonIndex == _dragStartVoxel.Value.Button)
                {
                    var drag = _dragStartVoxel.Value;
                    _dragStartVoxel = null;
                    if (_selectionMarquee != null && _selectionMarquee.IsDragging)
                    {
                        _selectionMarquee.EndDrag(out _, out _);
                    }
                    if (_placementPreviewBox != null)
                    {
                        _placementPreviewBox.Scale = Vector3.One;
                    }

                    var rayOrigin = cam.ProjectRayOrigin(mb.Position);
                    var rayNormal = cam.ProjectRayNormal(mb.Position);
                    int curX = drag.X;
                    int curZ = drag.Z;
                    if (MathF.Abs(rayNormal.Y) > 0.0001f)
                    {
                        float t = (drag.PlaneY - rayOrigin.Y) / rayNormal.Y;
                        var pt = rayOrigin + rayNormal * t;
                        curX = (int)MathF.Floor(pt.X);
                        curZ = (int)MathF.Floor(pt.Z);
                    }

                    int minX = Math.Min(drag.X, curX);
                    int maxX = Math.Max(drag.X, curX);
                    int minZ = Math.Min(drag.Z, curZ);
                    int maxZ = Math.Max(drag.Z, curZ);

                    if (drag.Button == MouseButton.Right)
                    {
                        if (isSmallClick && minX == maxX && minZ == maxZ &&
                            (_cameraController.IsCommanderFollowActive || _commanderFollowTarget.Kind != CommanderEntityKind.None))
                        {
                            ClearCommanderFollow("Right-Click");
                            return true;
                        }

                        // The job driver belongs to the simulation worker: it cancels the box there and shows the count.
                        _pendingArchitectOrders.EnqueueCancel(minX, drag.Y - 2, minZ, maxX, drag.Y + 2, maxZ);
                        _colonyRegistry.CancelVolume(minX, drag.Y - 2, minZ, maxX, drag.Y + 2, maxZ);
                        _designationOverlay?.Redraw();
                        _lastMiningFeedback = $"Cancelling designations in box [{minX}..{maxX}, {minZ}..{maxZ}]...";
                        return true;
                    }

                    if (drag.Button == MouseButton.Left)
                    {
                        bool hasBlueprint = _blueprintProjector != null && _blueprintProjector.HasActiveBlueprint;
                        bool isArchitectJob = _architectMenu != null &&
                                              _architectMenu.CurrentSelection.Category != ArchitectCategory.None &&
                                              PawnJobDriver3D.IsArchitectJobKind(_architectMenu.CurrentSelection.JobKind);
                        bool isBoxDrag = !isSmallClick || minX != maxX || minZ != maxZ;

                        if (!hasBlueprint && !isBoxDrag && !isArchitectJob)
                        {
                            var o = new SVector3(rayOrigin.X, rayOrigin.Y, rayOrigin.Z);
                            var d = new SVector3(rayNormal.X, rayNormal.Y, rayNormal.Z);
                            if (TryPickCommanderEntityAtRay(o, d, 160.0f, out var picked))
                            {
                                SetCommanderFollowTarget(in picked);
                                return true;
                            }
                            if (_cameraController.IsCommanderFollowActive || _commanderFollowTarget.Kind != CommanderEntityKind.None)
                            {
                                ClearCommanderFollow("Clicked empty ground/sky");
                                return true;
                            }
                        }

                        if (isArchitectJob)
                        {
                            var sel = _architectMenu!.CurrentSelection;
                            int count = 0;
                            for (int x = minX; x <= maxX; x++)
                            {
                                for (int z = minZ; z <= maxZ; z++)
                                {
                                    if (sel.JobKind == PawnJobKind.ConstructStructure)
                                    {
                                        var order = ArchitectDesignationOrder.CreateConstructStructure(x, drag.Y, z, sel.Material);
                                        _pendingArchitectOrders.Enqueue(order);
                                        _colonyRegistry.AddDesignation(in order);
                                    }
                                    else
                                    {
                                        var order = new ArchitectDesignationOrder(sel.JobKind, x, drag.Y, z);
                                        _pendingArchitectOrders.Enqueue(order);
                                        _colonyRegistry.AddDesignation(in order);
                                    }
                                    count++;
                                }
                            }
                            _designationOverlay?.Redraw();
                            _lastMiningFeedback = $"Box Designated: [{sel.Name}] ({count} blocks across [{minX},{drag.Y},{minZ} to {maxX},{drag.Y},{maxZ}])";
                            return true;
                        }
                        else if (minX == maxX && minZ == maxZ)
                        {
                            if (GameManager.IsCreativeMode)
                            {
                                _pendingEdits.Enqueue(new VoxelEditAction(drag.X, drag.Y, drag.Z, MaterialId.None, IsMine: true, default, 0, IsInstant: true));
                                _lastMiningFeedback = $"Instant Mined ({drag.X}, {drag.Y}, {drag.Z}) [Creative Mode]";
                            }
                            return true;
                        }
                    }
                }
                else if (isSmallClick)
                {
                    if (mb.ButtonIndex == MouseButton.Right &&
                        (_cameraController.IsCommanderFollowActive || _commanderFollowTarget.Kind != CommanderEntityKind.None))
                    {
                        ClearCommanderFollow("Right-Click");
                        return true;
                    }

                    if (mb.ButtonIndex == MouseButton.Left && (_blueprintProjector == null || !_blueprintProjector.HasActiveBlueprint))
                    {
                        var rayOrigin = cam.ProjectRayOrigin(mb.Position);
                        var rayNormal = cam.ProjectRayNormal(mb.Position);
                        var o = new SVector3(rayOrigin.X, rayOrigin.Y, rayOrigin.Z);
                        var d = new SVector3(rayNormal.X, rayNormal.Y, rayNormal.Z);
                        if (TryPickCommanderEntityAtRay(o, d, 160.0f, out var picked))
                        {
                            SetCommanderFollowTarget(in picked);
                            return true;
                        }
                        if (_cameraController.IsCommanderFollowActive || _commanderFollowTarget.Kind != CommanderEntityKind.None)
                        {
                            ClearCommanderFollow("Clicked empty sky");
                            return true;
                        }
                    }
                }
            }
            return true;
        }
        return false;
    }

    /// <summary>Hero mouse-button release and mouse-wheel hotbar cycling. True: the event is consumed.</summary>
    private bool TryHandleHeroReleaseAndWheelInput(InputEventMouseButton mb)
    {
        if (!mb.Pressed)
        {
            if (mb.ButtonIndex == MouseButton.Left)
            {
                _isHeroMining = false;
                _heroStrikeCooldownTimer = 0.0f;
                _currentHeroTargetVoxel = (int.MinValue, int.MinValue, int.MinValue);
            }
            return true;
        }

        if (mb.Pressed && _cameraController.Mode == CameraMode.HeroFirstPerson)
        {
            if (mb.ButtonIndex == MouseButton.WheelUp)
            {
                if (_arcaneHotbarController != null && _arcaneHotbarController.IsArcaneModeActive)
                {
                    int prev = (_arcaneHotbarController.ActiveSpellIndex - 1 + ArcaneHotbarController.SpellSlotCount) % ArcaneHotbarController.SpellSlotCount;
                    _arcaneHotbarController.SelectSpellSlot(prev);
                    GetViewport().SetInputAsHandled();
                    return true;
                }
                _tactileHotbarHud?.CycleSlot(-1);
                SyncHeroArmEquippedTool();
                GetViewport().SetInputAsHandled();
                return true;
            }
            else if (mb.ButtonIndex == MouseButton.WheelDown)
            {
                if (_arcaneHotbarController != null && _arcaneHotbarController.IsArcaneModeActive)
                {
                    int next = (_arcaneHotbarController.ActiveSpellIndex + 1) % ArcaneHotbarController.SpellSlotCount;
                    _arcaneHotbarController.SelectSpellSlot(next);
                    GetViewport().SetInputAsHandled();
                    return true;
                }
                _tactileHotbarHud?.CycleSlot(1);
                SyncHeroArmEquippedTool();
                GetViewport().SetInputAsHandled();
                return true;
            }
        }
        return false;
    }

    /// <summary>Left click: mine a voxel or dispatch an Architect order. Always returns false: the original block has no early return.</summary>
    private bool TryHandleLeftClickInput(SVector3 origin, SVector3 dir, float maxDist)
    {
        _isHeroMining = true;
        if (_cameraController.Mode == CameraMode.HeroFirstPerson)
        {
            TryDeliverHeroMiningStrike();
        }
        else if (_cameraController.Mode == CameraMode.CommanderOrbit)
        {
            if (VoxelRaycast.Cast(_voxelWorld, origin, dir, maxDistance: maxDist, out var hit))
            {
                var hitNormal = new Vector3(hit.Normal.X, hit.Normal.Y, hit.Normal.Z);
                var targetVoxel = _voxelWorld.GetVoxel(hit.VoxelX, hit.VoxelY, hit.VoxelZ);
                int exposedMask = CalculateExposedFacesMask(hit.VoxelX, hit.VoxelY, hit.VoxelZ);
                if (_architectMenu != null &&
                    _architectMenu.CurrentSelection.Category != ArchitectCategory.None &&
                    PawnJobDriver3D.IsArchitectJobKind(_architectMenu.CurrentSelection.JobKind))
                {
                    var sel = _architectMenu.CurrentSelection;
                    if (sel.JobKind == PawnJobKind.ConstructStructure)
                    {
                        var verdict = VoxelPlacementRules.ValidateTarget(_voxelWorld, in hit);
                        if (verdict != VoxelPlacementRules.PlacementVerdict.Valid)
                        {
                            _lastMiningFeedback = $"Cannot designate {sel.Name}: target ({hit.PlaceX}, {hit.PlaceY}, {hit.PlaceZ}) is {verdict}.";
                        }
                        else
                        {
                            var (px, py, pz) = hit.PlacementVoxel;
                            var order = ArchitectDesignationOrder.CreateConstructStructure(px, py, pz, sel.Material);
                            _pendingArchitectOrders.Enqueue(order);
                            _lastMiningFeedback = $"Architect Order Queued: [{sel.Name}] -> Colonist building at ({px}, {py}, {pz})";
                        }
                    }
                    else
                    {
                        var order = new ArchitectDesignationOrder(sel.JobKind, hit.VoxelX, hit.VoxelY, hit.VoxelZ);
                        _pendingArchitectOrders.Enqueue(order);
                        _lastMiningFeedback = $"Architect Order Queued: [{sel.Name}] -> Colonist dispatched to ({hit.VoxelX}, {hit.VoxelY}, {hit.VoxelZ})";
                    }
                }
                else if (GameManager.IsCreativeMode)
                {
                    _pendingEdits.Enqueue(new VoxelEditAction(hit.VoxelX, hit.VoxelY, hit.VoxelZ, MaterialId.None, IsMine: true, default, 0, IsInstant: true));
                    _lastMiningFeedback = $"Instant Mined ({hit.VoxelX}, {hit.VoxelY}, {hit.VoxelZ}) [Creative Mode]";
                    _miningOverlay?.TriggerStrike(hit.VoxelX, hit.VoxelY, hit.VoxelZ, hitNormal, targetVoxel.Material, 1.0f, exposedMask, DfStrikeResultType.Shattered);
                }
                else
                {
                    HeroHealthView().CalculateCapacities(out float cons, out _, out float manip, out _, out _, out _, out _, out _);
        float workSpeed = GetHeroWorkSpeedMultiplier();
                    var (_, toolStriker, _, _, _, _) = GetActiveStriker(workSpeed);
                    int slotIdx = Math.Clamp(_activeHotbarSlot - 1, 0, 3);

                    var localHit = Chimera.Core.Macro.Flora.TreeChopEngine.LocalHitPoint(origin, dir, hit.Distance, hit.VoxelX, hit.VoxelY, hit.VoxelZ);
                    _pendingEdits.Enqueue(new VoxelEditAction(hit.VoxelX, hit.VoxelY, hit.VoxelZ, MaterialId.None, IsMine: true, Striker: toolStriker, SlotIndex: slotIdx, IsInstant: false, LocalHit: localHit, StrikeDir: dir));

                    var hitCoord = (hit.VoxelX, hit.VoxelY, hit.VoxelZ);
                    float currentProgress = PredictMiningProgress(hitCoord, targetVoxel.Material, in toolStriker, includeNextStrike: true);

                    var targetProps = MaterialRegistry.GetProperties(targetVoxel.Material);
                    float dt = UniversalKineticStrikerEngine.CalculateContactDurationSeconds(in toolStriker, in targetProps);
                    float appliedShear = UniversalKineticStrikerEngine.CalculateShearStressKpa(in toolStriker, dt);

                    DfStrikeResultType strikeResult = appliedShear < targetProps.ShearYield
                        ? DfStrikeResultType.Deflected
                        : (currentProgress >= 1.0f ? DfStrikeResultType.Shattered : DfStrikeResultType.PlasticDeformation);

                    _miningOverlay?.TriggerStrike(hit.VoxelX, hit.VoxelY, hit.VoxelZ, hitNormal, targetVoxel.Material, currentProgress, exposedMask, strikeResult);
                }
            }
        }
        return false;
    }
}
