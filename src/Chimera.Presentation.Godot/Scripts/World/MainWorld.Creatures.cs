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
    private float ComputeCarriedMalachorMassKg() => _heroBackpackView == null ? 0f : RuneEnchanting.MalachorMassKg(_heroBackpackView);

    /// <summary>Main thread: the carried Malachor V mass that pulls on the magnetic field (a lodestone rune shard pulls more).</summary>
    private float ComputeMalachorLiftKg() => _heroBackpackView == null ? 0f : RuneEnchanting.MalachorLiftKg(_heroBackpackView, _runeSettings.LodestoneFactor);

    private Vector3 FindNearestSkyIslandPoint()
    {
        var heroPos = _cameraController?.HeroPosition ?? _shelterCenterPos;
        float hx = heroPos.X;
        float hz = heroPos.Z;

        // 1. Check active sailing sky island if directly overhead or closer than the nearest anchored island.
        SVector3? sailingBoard = null;
        float sailingDistSq = float.MaxValue;
        bool sailingOverhead = false;
        var replica = _skyIslandReplica;
        if (replica != null && _skyIslandLatestPose.Tick != 0)
        {
            SVector3 com = _skyIslandLatestPose.CenterOfMass;
            float dx = com.X - hx;
            float dz = com.Z - hz;
            sailingDistSq = (dx * dx) + (dz * dz);
            float halfSpan = MathF.Max(replica.Body.SizeX, replica.Body.SizeZ) * 0.55f;
            sailingOverhead = sailingDistSq <= (halfSpan * halfSpan);
            SVector3 board = SkyIslandBoardPointWorld();
            sailingBoard = new SVector3(board.X, board.Y + 0.15f, board.Z);
        }

        if (sailingOverhead && sailingBoard.HasValue)
        {
            return new Vector3(sailingBoard.Value.X, sailingBoard.Value.Y, sailingBoard.Value.Z);
        }

        // 2. Resolve nearest anchored Malachor V island top deck (prioritizing any island directly overhead).
        if (Chimera.Core.Voxels.SkyArchipelagoGenerator.TryResolveSafeDeckArrival(
                _config.Seed, hx, hz, out SVector3 anchoredFeet, _voxelWorld))
        {
            if (sailingBoard.HasValue)
            {
                float adx = anchoredFeet.X - hx;
                float adz = anchoredFeet.Z - hz;
                float anchoredDistSq = (adx * adx) + (adz * adz);
                if (sailingDistSq < anchoredDistSq)
                {
                    return new Vector3(sailingBoard.Value.X, sailingBoard.Value.Y, sailingBoard.Value.Z);
                }
            }
            return new Vector3(anchoredFeet.X, anchoredFeet.Y, anchoredFeet.Z);
        }

        if (sailingBoard.HasValue)
        {
            return new Vector3(sailingBoard.Value.X, sailingBoard.Value.Y, sailingBoard.Value.Z);
        }

        return new Vector3(hx, 160f, hz);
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
