using Godot;
using Chimera.Core.Ecology;
using Chimera.Core.Macro.Items;
using Chimera.Core.Macro.Materials;
using SVector3 = System.Numerics.Vector3;

namespace Chimera.Presentation.Godot.World;

/// <summary>
/// Sky creatures, lizards and the evolution test creatures.
/// </summary>
public partial class MainWorld
{
    private void StepAndCopySkyCreatures(ulong microTick, SkyCreatureState[] dest)
    {
        lock (_skyCreatureSyncLock)
        {
            _skyCreatureEngine.StepMicroTick(microTick, _skyThrottleInput, _skyTurnInput, _voxelWorld, _skyClimbInput);
            var skySpan = _skyCreatureEngine.Creatures;
            int skyCount = Math.Min(skySpan.Length, dest.Length);
            for (int sc = 0; sc < skyCount; sc++) dest[sc] = skySpan[sc];
        }
    }

    // Main thread (_PhysicsProcess, /malachor): reads the published backpack copy, not the worker-owned backpack.
    private float ComputeCarriedMalachorMassKg()
    {
        if (_heroBackpackView == null) return 0f;
        float massKg = 0f;
        for (int i = 0; i < _heroBackpackView.Capacity; i++)
        {
            if (!_heroBackpackView.IsSlotOccupied(i)) continue;
            ref readonly var slotItem = ref _heroBackpackView.GetSlot(i);
            if (slotItem.Archetype == SimItemArchetypeId.MalachorVShard)
            {
                massKg += slotItem.MassKg;
            }
        }
        return massKg;
    }

    private Vector3 FindNearestSkyIslandPoint()
    {
        var heroPos = _cameraController?.HeroPosition ?? Vector3.Zero;
        int hx = (int)MathF.Floor(heroPos.X);
        int hz = (int)MathF.Floor(heroPos.Z);
        if (_voxelWorld == null) return new Vector3(hx + 18f, 158f, hz + 18f);

        Vector3 best = new Vector3(hx + 18f, 158f, hz + 18f);
        float bestDistSq = float.MaxValue;
        for (int y = 210; y >= 115; y -= 2)
        {
            for (int x = hx - 80; x <= hx + 80; x += 4)
            {
                for (int z = hz - 80; z <= hz + 80; z += 4)
                {
                    if (_voxelWorld.GetVoxel(x, y, z).Material == MaterialId.MalachorV)
                    {
                        float d2 = (x - hx) * (x - hx) + (z - hz) * (z - hz);
                        if (d2 < bestDistSq)
                        {
                            bestDistSq = d2;
                            best = new Vector3(x, y, z);
                        }
                    }
                }
            }
        }
        return best;
    }

    private void HandleLizardCommand(string[] parts)
    {
        string sub = parts.Length >= 2 ? parts[1].ToLowerInvariant() : "status";
        if (sub == "tp")
        {
            string kind = parts.Length >= 3 ? parts[2].ToLowerInvariant() : "white";
            SVector3 targetPos = kind == "cyan" ? _cyanLizardBody.Position : _whiteLizardBody.Position;
            TeleportHero(new Vector3(targetPos.X + 2.5f, targetPos.Y + 1.0f, targetPos.Z + 2.5f));
            _commandChat?.AddLogMessage($"[color=#00e5ff]🦎 /lizard tp {kind}:[/color] Teleported near {kind.ToUpperInvariant()} Lizard at ({targetPos.X:F1}, {targetPos.Y:F1}, {targetPos.Z:F1}).");
            return;
        }
        if (sub == "leap")
        {
            _cyanJetLeapRequested = true;
            _commandChat?.AddLogMessage($"[color=#00e5ff]🚀 /lizard leap:[/color] Triggered Cyan Lizard pressurized jet leap (Chamber: {_cyanLizardJet.ChamberPressure:F2} MPa)!");
            return;
        }

        _commandChat?.AddLogMessage(
            $"[color=#00e5ff]🦎 Lizard Ecology:[/color] White Camo Stealth={_whiteLizardCamo.CamouflageStealthFactor * 100f:F0}% Tint=({_whiteLizardCamo.CurrentSkinTintRgb.X:F2},{_whiteLizardCamo.CurrentSkinTintRgb.Y:F2},{_whiteLizardCamo.CurrentSkinTintRgb.Z:F2}) | " +
            $"Cyan Jet={_cyanLizardJet.State} ({_cyanLizardJet.ChamberPressure:F2} MPa) | Usage: /lizard <status|camo|den|tp white|tp cyan|leap> | /hazard <status|next|end>");
    }

    private void HandleEvoCommand(string[] parts)
    {
        string sub = parts.Length >= 2 ? parts[1].ToLowerInvariant() : "status";
        if (sub == "start")
        {
            _pendingEvoCommands.Enqueue("start");
            _commandChat?.AddLogMessage("[color=#00e5ff]🤖 /evo start:[/color] Spawning grounded Evolutionary Automaton squad ahead of Hero via 60Hz AabbVoxelCollider.");
            return;
        }
        if (sub == "stop")
        {
            _pendingEvoCommands.Enqueue("stop");
            _commandChat?.AddLogMessage("[color=#00e5ff]🤖 /evo stop:[/color] Halted Evolutionary Automaton squad.");
            return;
        }
        if (sub == "tp")
        {
            TeleportHero(new Vector3(_evoSpawnPos.X - 2.0f, _evoSpawnPos.Y + 1.0f, _evoSpawnPos.Z - 2.0f));
            _commandChat?.AddLogMessage($"[color=#00e5ff]🤖 /evo tp:[/color] Teleported to Evo Spawn ({_evoSpawnPos.X:F1}, {_evoSpawnPos.Y:F1}, {_evoSpawnPos.Z:F1}).");
            return;
        }
        _commandChat?.AddLogMessage(
            $"[color=#00e5ff]🤖 Evolutionary Tester:[/color] Active={_evoActive} | Gen={_evoGenSnapshot} | Reached={_evoReachedSnapshot}/{_evoActiveSnapshot} | Usage: /evo <start|stop|tp|status>");
    }
}
