using System;
using System.Collections.Generic;
using System.Numerics;
using Chimera.Core.Ecology.Neuro;
using Chimera.Core.Macro.Geology;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Voxels;
using Chimera.Presentation.Godot.World;
using Godot;
using GVector3 = Godot.Vector3;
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
    private bool _siteBuilt;
    private ulong _tickCounter;
    private float _floorY;
    private SVector3 _hearthPos;
    private SVector3 _cachePos;
    private int _glbCount;
    private readonly List<Node3D> _visualNodes = new();
    private readonly List<SpeciesArchetype> _spawnedSpecies = new();

    public string TelemetrySummary { get; private set; } = "Creature Bestiary: Idle";

    public bool EnsureSiteBuilt(TestSiteDescriptor site, VoxelWorld world, GeologicalStratigraphyGenerator stratigraphy)
    {
        if (_siteBuilt) return false;
        _siteBuilt = true;

        int cx = site.WorldX;
        int cz = site.WorldZ;
        int surfY = stratigraphy.GetSurfaceElevation(cx, cz);
        int floorY = surfY - 5; // Partially sink the arena 5m into real TEST SEED terrain
        int wallTopY = surfY + 6;
        _floorY = floorY + 1.0f;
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

        _hearthPos = new SVector3(cx - 10.5f, _floorY, cz - 10.5f);
        _cachePos = new SVector3(cx + 10.5f, _floorY, cz - 10.5f);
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
            int idx = _engine.SpawnAgent(sp, (i & 1) == 0 ? BiologicalSex.Male : BiologicalSex.Female, 25f, new SVector3(cx + ox, _floorY, cz + oz), seed + (ulong)i, familyId: (uint)(i + 1));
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
            ag.Position = new SVector3(ag.Position.X, _floorY, ag.Position.Z);
        }
    }
}
