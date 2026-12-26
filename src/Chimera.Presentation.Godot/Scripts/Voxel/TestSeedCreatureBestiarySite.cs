using System;
using System.Collections.Generic;
using System.Numerics;
using Chimera.Core.Ecology.Neuro;
using Chimera.Core.Macro.Geology;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Physics;
using Chimera.Core.Voxels;
using Chimera.Presentation.Godot.World;
using Godot;
using GVector3 = Godot.Vector3;
using SVector2 = System.Numerics.Vector2;
using SVector3 = System.Numerics.Vector3;

namespace Chimera.Presentation.Godot.Voxel;

/// <summary>
/// Adjacent 49x49x49 Obsidian Cube Bestiary &amp; Playable Creature Arena (`creature_bestiary`)
/// showcasing Dwarf, Elf, Goblin, Uruk, Snaga, Bear, Giant, HillTroll, CaveTroll, FireDrake, &amp; GreatDragon.
/// Uses ForgeCreatureRigLoader (.glb UniRig first, articulated voxel rig fallback).
/// </summary>
public partial class TestSeedCreatureBestiarySite : Node3D
{
    public const int CubeHalfExtent = 24;

    private BiologicalImperativeNeuroEngine? _engine;
    private IVoxelVolume? _voxelWorld;
    private GeologicalStratigraphyGenerator? _stratigraphy;
    private bool _siteBuilt;
    private ulong _tickCounter;
    private SVector3 _hearthPos;
    private SVector3 _cachePos;
    private int _glbCount;
    private readonly KinematicBodyState[] _agentBodies = new KinematicBodyState[24];
    private readonly bool[] _agentBodyInitialized = new bool[24];
    private readonly List<Node3D> _visualNodes = new();
    private readonly List<SpeciesArchetype> _spawnedSpecies = new();

    public string TelemetrySummary { get; private set; } = "Creature Bestiary: Idle";

    public bool EnsureSiteBuilt(TestSiteDescriptor site, VoxelWorld world, GeologicalStratigraphyGenerator stratigraphy)
    {
        if (_siteBuilt) return false;
        _siteBuilt = true;
        _voxelWorld = world;
        _stratigraphy = stratigraphy;

        int cx = site.WorldX;
        int cz = site.WorldZ;
        int surfY = stratigraphy.GetSurfaceElevation(cx, cz);
        int floorY = surfY - 5; // Partially sink the arena 5m into real TEST SEED terrain
        int wallTopY = surfY + 6;
        float floorTopY = floorY + 1.0f;
        const int wallThickness = 3;

        // Open-top sunk 49x49 obsidian arena with 3m-thick walls embedded in real TEST SEED terrain
        for (int dx = -CubeHalfExtent; dx <= CubeHalfExtent; dx++)
        {
            for (int dz = -CubeHalfExtent; dz <= CubeHalfExtent; dz++)
            {
                int wx = cx + dx;
                int wz = cz + dz;
                bool isWall = Math.Abs(dx) >= CubeHalfExtent - (wallThickness - 1) || Math.Abs(dz) >= CubeHalfExtent - (wallThickness - 1);

                world.SetVoxel(wx, floorY, wz, Chimera.Core.Voxels.Voxel.CreateSolid(MaterialId.RockObsidian));
                for (int wy = floorY + 1; wy <= wallTopY + 8; wy++)
                {
                    if (isWall && wy <= wallTopY)
                    {
                        world.SetVoxel(wx, wy, wz, Chimera.Core.Voxels.Voxel.CreateSolid(MaterialId.RockObsidian));
                    }
                    else
                    {
                        world.SetVoxel(wx, wy, wz, Chimera.Core.Voxels.Voxel.Air);
                    }
                }
            }
        }

        for (int lx = -12; lx <= 12; lx += 24)
        {
            for (int lz = -12; lz <= 12; lz += 24)
            {
                AddChild(new OmniLight3D
                {
                    LightEnergy = 2.8f,
                    OmniRange = 44.0f,
                    LightColor = new Color(0.95f, 0.96f, 1.0f),
                    Position = new GVector3(cx + lx + 0.5f, floorY + 22.0f, cz + lz + 0.5f)
                });
            }
        }

        _hearthPos = new SVector3(cx - 10.5f, floorTopY, cz - 10.5f);
        _cachePos = new SVector3(cx + 10.5f, floorTopY, cz - 10.5f);
        world.SetVoxel(cx - 10, floorY + 1, cz - 10, Chimera.Core.Voxels.Voxel.CreateSolid(MaterialId.LiquidMagma));
        world.SetVoxel(cx + 10, floorY + 1, cz - 10, Chimera.Core.Voxels.Voxel.CreateSolid(MaterialId.FloraPlumpHelmet));

        _engine = new BiologicalImperativeNeuroEngine(maxAgents: 24, maxObjects: 4);
        _engine.SetArenaBounds(cx - (CubeHalfExtent - 4f), cx + (CubeHalfExtent - 4f), cz - (CubeHalfExtent - 4f), cz + (CubeHalfExtent - 4f));

        SpeciesArchetype[] roster =
        {
            SpeciesArchetype.Dwarf,
            SpeciesArchetype.Elf,
            SpeciesArchetype.Goblin,
            SpeciesArchetype.Uruk,
            SpeciesArchetype.Snaga,
            SpeciesArchetype.Bear,
            SpeciesArchetype.Giant,
            SpeciesArchetype.HillTroll,
            SpeciesArchetype.CaveTroll,
            SpeciesArchetype.FireDrake,
            SpeciesArchetype.GreatDragon
        };

        ulong seed = TestSeedSiteRegistry.CanonicalTestSeedHash ^ 0xBEE57UL;
        for (int i = 0; i < roster.Length; i++)
        {
            float ox = ((i % 4) - 1.5f) * 6.5f;
            float oz = ((i / 4) - 1.0f) * 6.5f;
            var sp = roster[i];
            int headroom = GetRequiredHeadroomVoxels(sp);
            float spawnY = TryProbeGroundSurfaceY(_voxelWorld, cx + ox, floorTopY, cz + oz, headroom, out float groundY) ? groundY : floorTopY;
            int idx = _engine.SpawnAgent(sp, (i & 1) == 0 ? BiologicalSex.Male : BiologicalSex.Female, 25f, new SVector3(cx + ox, spawnY, cz + oz), seed + (ulong)i, familyId: (uint)(i + 1));
            if (idx >= 0) _spawnedSpecies.Add(sp);
        }

        for (int k = 0; k < 15; k++) StepTick();
        return true;
    }

    public void UpdateFrame(float delta)
    {
        if (!_siteBuilt || _engine == null) return;
        StepTick();

        while (_visualNodes.Count < _engine.AgentCount)
        {
            int idx = _visualNodes.Count;
            var sp = idx < _spawnedSpecies.Count ? _spawnedSpecies[idx] : SpeciesArchetype.Humanoid;
            var node = ForgeCreatureRigLoader.CreateCreatureVisualNode(sp, $"BestiaryRig_{sp}_{idx}", out bool glb);
            if (glb) _glbCount++;
            AddChild(node);
            _visualNodes.Add(node);
        }

        for (int i = 0; i < _engine.AgentCount; i++)
        {
            var ag = _engine.GetAgent(i);
            var sp = i < _spawnedSpecies.Count ? _spawnedSpecies[i] : ag.Genome.Species;
            ForgeCreatureRigLoader.UpdateCreatureNode(_visualNodes[i], sp, in ag, _tickCounter, i);
        }

        TelemetrySummary = $"Creature Bestiary (49x49x49 Obsidian Cube): {_engine.AgentCount} Species Active | GLB Rigs={_glbCount} | Articulated Voxel Fallbacks={_engine.AgentCount - _glbCount}";
    }

    private void StepTick()
    {
        if (_engine == null) return;
        _tickCounter++;
        _engine.StepMicroTick(_tickCounter, _hearthPos, 950.0f, _cachePos, TestSeedSiteRegistry.CanonicalTestSeedHash);
        for (int i = 0; i < _engine.AgentCount; i++)
        {
            var ag = _engine.GetAgent(i);
            if (_voxelWorld == null || i >= _agentBodies.Length)
                continue;

            var sp = i < _spawnedSpecies.Count ? _spawnedSpecies[i] : ag.Genome.Species;
            int headroom = GetRequiredHeadroomVoxels(sp);

            if (!_agentBodyInitialized[i])
            {
                float initY = TryProbeGroundSurfaceY(_voxelWorld, ag.Position.X, ag.Position.Y, ag.Position.Z, headroom, out float groundY)
                    ? groundY
                    : ag.Position.Y;
                _agentBodies[i] = new KinematicBodyState(
                    feetPosition: new SVector3(ag.Position.X, initY, ag.Position.Z),
                    halfExtents: GetColliderHalfExtents(sp));
                _agentBodyInitialized[i] = true;
            }
            else
            {
                StepBodyAgainstVoxelWorld(_voxelWorld, _stratigraphy, ref _agentBodies[i], ag.Position.X, ag.Position.Z, headroom);
            }

            ag.Position = _agentBodies[i].Position;
            ag.Velocity = new SVector3(_agentBodies[i].Velocity.X, _agentBodies[i].Velocity.Y, _agentBodies[i].Velocity.Z);
        }
    }

    private static int GetRequiredHeadroomVoxels(SpeciesArchetype sp) => sp switch
    {
        SpeciesArchetype.Giant => 4,
        SpeciesArchetype.GreatDragon or SpeciesArchetype.HillTroll or SpeciesArchetype.CaveTroll or SpeciesArchetype.FireDrake => 3,
        _ => 2
    };

    private static SVector3 GetColliderHalfExtents(SpeciesArchetype sp) => sp switch
    {
        SpeciesArchetype.Giant => new SVector3(0.65f, 1.95f, 0.65f),
        SpeciesArchetype.GreatDragon => new SVector3(0.85f, 1.25f, 0.85f),
        SpeciesArchetype.HillTroll or SpeciesArchetype.CaveTroll => new SVector3(0.55f, 1.40f, 0.55f),
        SpeciesArchetype.FireDrake => new SVector3(0.55f, 1.15f, 0.55f),
        SpeciesArchetype.Bear => new SVector3(0.52f, 0.85f, 0.52f),
        SpeciesArchetype.Wolf or SpeciesArchetype.CaveLizard => new SVector3(0.40f, 0.45f, 0.40f),
        SpeciesArchetype.Dwarf or SpeciesArchetype.Goblin or SpeciesArchetype.Snaga => new SVector3(0.32f, 0.62f, 0.32f),
        _ => new SVector3(0.35f, 0.85f, 0.35f)
    };

    private static void StepBodyAgainstVoxelWorld(
        IVoxelVolume world,
        GeologicalStratigraphyGenerator? stratigraphy,
        ref KinematicBodyState body,
        float targetX,
        float targetZ,
        int headroomVoxels)
    {
        float dx = targetX - body.Position.X;
        float dz = targetZ - body.Position.Z;
        float horizDistSq = dx * dx + dz * dz;

        if (horizDistSq > 16.0f)
        {
            float snapY = TryProbeGroundSurfaceY(world, targetX, body.Position.Y, targetZ, headroomVoxels, out float probeY) ? probeY : body.Position.Y;
            body.Position = new SVector3(targetX, snapY, targetZ);
            body.Velocity = SVector3.Zero;
            return;
        }

        float horizDist = MathF.Sqrt(horizDistSq);
        var moveDir = horizDist > 1e-5f ? new SVector2(dx / horizDist, dz / horizDist) : SVector2.Zero;
        float moveSpeed = MathF.Min(12.0f, horizDist / AabbVoxelCollider.Dt);
        var input = new KinematicInput(
            moveDirection: moveDir,
            jump: false,
            dive: false,
            moveSpeed: moveSpeed,
            jumpVelocity: 0.0f,
            gravity: 9.81f);
        AabbVoxelCollider.Step(world, ref body, in input, stratigraphy);

        int bx = (int)MathF.Floor(body.Position.X);
        int by = (int)MathF.Floor(body.Position.Y + 0.1f);
        int bz = (int)MathF.Floor(body.Position.Z);
        if (world.GetVoxel(bx, by, bz).IsSolid &&
            TryProbeGroundSurfaceY(world, body.Position.X, body.Position.Y, body.Position.Z, headroomVoxels, out float rescueY))
        {
            body.Position = new SVector3(body.Position.X, rescueY, body.Position.Z);
            body.Velocity = new SVector3(body.Velocity.X, 0.0f, body.Velocity.Z);
        }
    }

    private static bool TryProbeGroundSurfaceY(
        IVoxelVolume? volume,
        float x,
        float hintY,
        float z,
        int headroomVoxels,
        out float surfaceY,
        int searchUp = 8,
        int searchDown = 16)
    {
        surfaceY = hintY;
        if (volume == null) return false;

        int vx = (int)MathF.Floor(x);
        int vz = (int)MathF.Floor(z);
        int baseY = (int)MathF.Floor(hintY);
        int maxY = baseY + searchUp;
        int minY = baseY - searchDown;

        bool found = false;
        float bestDist = float.MaxValue;
        for (int y = maxY; y >= minY; y--)
        {
            if (!volume.GetVoxel(vx, y, vz).IsSolid)
                continue;

            bool hasHeadroom = true;
            for (int h = 1; h <= headroomVoxels; h++)
            {
                if (volume.GetVoxel(vx, y + h, vz).IsSolid)
                {
                    hasHeadroom = false;
                    break;
                }
            }
            if (!hasHeadroom) continue;

            float candidateY = y + 1.0f;
            float dist = MathF.Abs(candidateY - hintY);
            if (!found || dist < bestDist)
            {
                found = true;
                bestDist = dist;
                surfaceY = candidateY;
            }
        }
        return found;
    }
}
