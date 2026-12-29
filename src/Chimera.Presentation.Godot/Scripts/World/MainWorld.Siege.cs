using Godot;
using Chimera.Core.Macro.Engineering;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Macro.Siege;
using Chimera.Core.Presentation;
using SVector3 = System.Numerics.Vector3;

namespace Chimera.Presentation.Godot.World;

/// <summary>
/// Drawbridge and siege engines.
/// </summary>
public partial class MainWorld
{
    private void InitializeBridgeAndSiegeEmplacements()
    {
        int bx = (int)MathF.Floor(_shelterCenterPos.X) + 10;
        int bz = (int)MathF.Floor(_shelterCenterPos.Z) - 10;
        int by = _stratigraphy != null ? _stratigraphy.GetSurfaceElevation(bx, bz) : (int)MathF.Floor(_shelterCenterPos.Y);

        _shelterDrawbridge = new DfBridgeComponent(
            bridgeId: 1,
            type: DfBridgeType.Raising,
            origin: new SVector3(bx, by, bz),
            widthX: 3,
            lengthZ: 4,
            transitionTicks: 30,
            material: MaterialId.MetalIron,
            hingeEdge: 0);

        _bridgePressurePlate = new DfPressurePlate(1, new SVector3(bx - 1, by, bz), DfPressurePlateTriggerType.CreatureWeight, thresholdValue: 40.0f, linkedTargetId: 1);

        int sx = (int)MathF.Floor(_shelterCenterPos.X) + 16;
        int sz = (int)MathF.Floor(_shelterCenterPos.Z) - 14;
        int sy = _stratigraphy != null ? _stratigraphy.GetSurfaceElevation(sx, sz) : (int)MathF.Floor(_shelterCenterPos.Y);

        _catapultEngine = new DfSiegeEngineState(1, DfSiegeEngineType.Catapult, new SVector3(sx, sy + 1, sz), new SVector3(1f, 0f, 0.3f), (ushort)MaterialId.RockGranite, 45.0f, requiredWindupTicks: 60);
        _ballistaEngine = new DfSiegeEngineState(2, DfSiegeEngineType.Ballista, new SVector3(sx, sy + 1, sz + 4), new SVector3(1f, 0f, 0f), (ushort)MaterialId.MetalSteel, 12.0f, requiredWindupTicks: 40);

        if (_voxelWorld != null)
        {
            // Carve real 3m-deep defensive chasm beneath drawbridge and materialize bridge span
            for (int dx = 0; dx < _shelterDrawbridge.WidthX; dx++)
            {
                for (int dz = 0; dz < _shelterDrawbridge.LengthZ; dz++)
                {
                    for (int dy = -3; dy <= -1; dy++)
                        _voxelWorld.SetVoxel(bx + dx, by + dy, bz + dz, Chimera.Core.Voxels.Voxel.Air);
                    _voxelWorld.SetVoxel(bx + dx, by, bz + dz, Chimera.Core.Voxels.Voxel.CreateArchitectural(MaterialId.MetalIron));
                }
            }
            // Build real physical architectural emplacements for Catapult & Ballista
            for (int dx = -1; dx <= 1; dx++)
                for (int dz = -1; dz <= 1; dz++)
                {
                    _voxelWorld.SetVoxel(sx + dx, sy, sz + dz, Chimera.Core.Voxels.Voxel.CreateArchitectural(MaterialId.WoodOak));
                    _voxelWorld.SetVoxel(sx + dx, sy, sz + 4 + dz, Chimera.Core.Voxels.Voxel.CreateArchitectural(MaterialId.WoodPine));
                }
            _voxelWorld.SetVoxel(sx, sy + 1, sz, Chimera.Core.Voxels.Voxel.CreateArchitectural(MaterialId.MetalIron));
            _voxelWorld.SetVoxel(sx, sy + 1, sz + 4, Chimera.Core.Voxels.Voxel.CreateArchitectural(MaterialId.MetalSteel));
            _needsRemesh = true;
        }
    }

    private float EvaluateEntityMassOnPoint(SVector3 point, float radiusM)
    {
        float rSq = radiusM * radiusM;
        float totalKg = 0f;
        if ((_heroKinematicBody.Position - point).LengthSquared() <= rSq)
            totalKg += 75.0f;
        for (int i = 0; i < _creatureAgents.Length; i++)
        {
            if (_creatureAgents[i].IsAlive && (_creatureAgents[i].Position - point).LengthSquared() <= rSq)
                totalKg += _creatureAgents[i].BaseMassKg;
        }
        for (int i = 0; i < _activeBeastCount; i++)
        {
            if (_forgottenBeasts[i].IsAlive == 1 && (_forgottenBeasts[i].Position - point).LengthSquared() <= rSq)
                totalKg += _forgottenBeasts[i].Descriptor.MassKg;
        }
        return totalKg;
    }

    private void StepBridgeAndSiegeEngines(ulong microTick, SVector3 heroPos)
    {
        while (_pendingBridgeSiegeCommands.TryDequeue(out string? cmd))
        {
            if (cmd == "bridge:raise") _drawbridgeSignalActive = true;
            else if (cmd == "bridge:lower") _drawbridgeSignalActive = false;
            else if (cmd == "bridge:toggle") _drawbridgeSignalActive = !_drawbridgeSignalActive;
            else if (cmd == "siege:catapult")
            {
                _catapultEngine.IsLoaded = true;
                _catapultEngine.IsPrimed = true;
                if (DfSiegeBallisticsEngine.Fire(ref _catapultEngine, out var proj, _nextSiegeProjectileId++, 0.65f))
                    InsertSiegeProjectile(proj);
            }
            else if (cmd == "siege:ballista")
            {
                _ballistaEngine.IsLoaded = true;
                _ballistaEngine.IsPrimed = true;
                if (DfSiegeBallisticsEngine.Fire(ref _ballistaEngine, out var proj, _nextSiegeProjectileId++, 0.70f))
                    InsertSiegeProjectile(proj);
            }
        }

        if (_voxelWorld != null)
        {
            float plateMass = EvaluateEntityMassOnPoint(_bridgePressurePlate.Position, 1.5f);
            bool plateTripped = DfBridgeEngine.EvaluatePlate(ref _bridgePressurePlate, plateMass);
            bool effectiveSignal = _drawbridgeSignalActive || plateTripped;

            if (DfBridgeEngine.StepBridgeWorld(ref _shelterDrawbridge, _voxelWorld, effectiveSignal, 0.5f, _forgottenBeasts.AsSpan(0, _activeBeastCount), _creatureAgents))
            {
                RequestRemesh(RemeshWriter.Drawbridge);
            }

            DfSiegeBallisticsEngine.Windup(ref _catapultEngine);
            DfSiegeBallisticsEngine.Windup(ref _ballistaEngine);
            DfSiegeBallisticsEngine.StepWorld(_siegeProjectiles, _voxelWorld, _forgottenBeasts.AsSpan(0, _activeBeastCount), out int impacts, out int beastHits);
            if (impacts > 0)
            {
                RequestRemesh(RemeshWriter.SiegeImpact);
                _lastMiningFeedback = $"SIEGE IMPACT! {impacts} terrain crater(s), {beastHits} beast hit(s)!";
            }
        }
    }

    private void InsertSiegeProjectile(in DfSiegeProjectile proj)
    {
        for (int i = 0; i < _siegeProjectiles.Length; i++)
        {
            if (!_siegeProjectiles[i].IsActive)
            {
                _siegeProjectiles[i] = proj;
                return;
            }
        }
        _siegeProjectiles[0] = proj;
    }

    private void CopySiegeProjectilesToSnapshot(SiegeProjectileRenderState[] dst)
    {
        for (int i = 0; i < dst.Length; i++)
        {
            ref readonly var p = ref _siegeProjectiles[i];
            dst[i] = new SiegeProjectileRenderState(p.ProjectileId, (byte)p.Type, p.MaterialId, p.Position, p.Velocity, p.IsActive);
        }
    }

    private void HandleBridgeCommand(string[] parts)
    {
        string sub = parts.Length >= 2 ? parts[1].ToLowerInvariant() : "toggle";
        if (sub == "tp")
        {
            TeleportHero(new Vector3(_shelterDrawbridge.Origin.X - 2.0f, _shelterDrawbridge.Origin.Y + 1.5f, _shelterDrawbridge.Origin.Z + 1.5f));
            _commandChat?.AddLogMessage($"[color=#90caf9]🌉 /bridge tp:[/color] Teleported to Drawbridge ({_shelterDrawbridge.State}).");
            return;
        }
        if (sub is "raise" or "lower" or "toggle")
        {
            _pendingBridgeSiegeCommands.Enqueue($"bridge:{sub}");
            _commandChat?.AddLogMessage($"[color=#ffd54f]🌉 /bridge {sub}:[/color] Queued drawbridge actuation on 60Hz worker.");
            return;
        }
        _commandChat?.AddLogMessage($"[color=#90caf9]Bridge State:[/color] {_shelterDrawbridge.State} | BridgeCrush: {_shelterDrawbridge.AtomSmashCrushExecuted} | Usage: /bridge <raise|lower|toggle|tp>");
    }

    private void HandleSiegeCommand(string[] parts)
    {
        string sub = parts.Length >= 2 ? parts[1].ToLowerInvariant() : "catapult";
        if (sub == "tp")
        {
            TeleportHero(new Vector3(_catapultEngine.Position.X - 3.0f, _catapultEngine.Position.Y + 1.5f, _catapultEngine.Position.Z + 2.0f));
            _commandChat?.AddLogMessage("[color=#ffab40]🎯 /siege tp:[/color] Teleported to Catapult & Ballista battery.");
            return;
        }
        if (sub is "catapult" or "ballista")
        {
            _pendingBridgeSiegeCommands.Enqueue($"siege:{sub}");
            _commandChat?.AddLogMessage($"[color=#ffab40]🎯 /siege {sub}:[/color] Fired {sub} projectile on 60Hz ballistics worker!");
            return;
        }
        _commandChat?.AddLogMessage("[color=#b0bec5]Usage: /siege <catapult|ballista|tp>[/color]");
    }
}
