using Chimera.Core.Macro.Biomes;
using Chimera.Core.Macro.Flora;
using Chimera.Core.Macro.Geology;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Macro.Structures;
using Chimera.Core.Voxels;
using Chimera.Staging.SubterraneanFauna;
using SVector3 = System.Numerics.Vector3;

namespace Chimera.Presentation.Godot.World;

/// <summary>
/// First world generation: the shelter, the first terrain chunks and the first cavern ecosystem.
/// </summary>
public partial class MainWorld
{
    private List<ChunkMeshData> GenerateInitialWorld(
        GeologicalStratigraphyGenerator stratigraphy,
        int centerChunkX,
        int centerChunkZ,
        int shelterX,
        int shelterY,
        int shelterZ)
    {
        int r = Math.Min(_config.RenderDistanceChunks, 6);
        int minCx = centerChunkX - r;
        int maxCx = centerChunkX + r;
        int minCz = centerChunkZ - r;
        int maxCz = centerChunkZ + r;

        // 1. Generate solid surface geological stratigraphy across render distance centered on player spawn
        // cy spans -6..24 (-96m..399m) so subterranean mantle, mountain peaks, sky islands, and mega-trees are generated
        var minRegion = new ChunkCoord(minCx, -6, minCz);
        var maxRegion = new ChunkCoord(maxCx, 24, maxCz);
        _voxelWorld.GenerateRegion(stratigraphy, minRegion, maxRegion);

        // 2. Carve subterranean cavern systems beneath the surface
        var minCavern = new ChunkCoord(minCx, -6, minCz);
        var maxCavern = new ChunkCoord(maxCx, 4, maxCz);
        CavernRegionCarver.CarveRegion(_voxelWorld, _cavernGen, minCavern, maxCavern);
        PopulateCavernLayer1Ecosystem(minCx, maxCx, minCz, maxCz);

        // 2b. Carve Macro-Geometry River Gorges & Fluvial Lithology into VoxelWorld
        // Strictly bounded to chunks inside the 512x512 drainage graph [-256..255] (cx, cz in [-16..15])
        // to eliminate diagonal heightfield-mismatch trenches outside graph bounds (Hook Request #4).
        if (_macroGeometryGen != null && _fluvialDrainageGraph != null)
        {
            for (int cx = Math.Max(minCx, -16); cx <= Math.Min(maxCx, 15); cx++)
            {
                for (int cz = Math.Max(minCz, -16); cz <= Math.Min(maxCz, 15); cz++)
                {
                    if (cx == centerChunkX && cz == centerChunkZ) continue;
                    for (int cy = -1; cy <= 4; cy++)
                    {
                        var coord = new ChunkCoord(cx, cy, cz);
                        if (_voxelWorld.TryGetChunk(coord, out var chunk))
                        {
                            VoxelWorld.CarveRiverGorgeChunk(chunk, _macroGeometryGen, _fluvialDrainageGraph, -256, -256);
                        }
                    }
                }
            }
        }

        // 3. Construct Physical Voxel Shelter (5x5 granite walls, limestone floor, oak roof) directly in VoxelWorld before initial meshing
        var doorApproaches = VoxelShelterBuilder.ConstructShelter(_voxelWorld, shelterX, shelterY, shelterZ);
        KeepDoorApproaches(doorApproaches.Main, doorApproaches.Brewery);

        // 3b. Statically evaluate and stamp biomatic procedural structures and flora across the initial region
        for (int cx = minCx; cx <= maxCx; cx++)
        {
            for (int cz = minCz; cz <= maxCz; cz++)
            {
                // Never stamp over player's immediate shelter chunk
                if (cx == centerChunkX && cz == centerChunkZ) continue;
                using var stamp = _voxelWorld.BeginStructureStamp(); // chunks created past the region edge await their terrain
                ProceduralStructurePlacer.TryGenerateStructureAt(_voxelWorld, stratigraphy, _config.Seed, cx, cz);

                // Legacy 1m cubic surface tree stamping is disabled here because smooth Chlorophyll surface trees
                // are rendered by MicroVoxelForestPresenter (NaturalForestPlacementEngine + ProceduralTreeGenomeEngine).
                // Keep GiantRedwoodCanopyGrove macro-landmark trees (ErdtreeMegaTreeGenerator) intact.
                int columnX = (cx * VoxelChunk.SizeX) + 8;
                int columnZ = (cz * VoxelChunk.SizeZ) + 8;
                int surfY = stratigraphy.GetSurfaceElevation(columnX, columnZ);
                var biome = ContinuousBiomeBlender.GetBiomeAt(_config.Seed, columnX, columnZ);
                if (biome == BiomeId.GiantRedwoodCanopyGrove)
                {
                    ProceduralTreeGrowthEngine.TryGenerateBiomeVegetationAt(_voxelWorld, _config.Seed, columnX, surfY, columnZ, biome);
                }
            }
        }

        // 3c. Construct canonical historical Necromancer Spire Tower with dark slab pedestal (Law IV & XI)
        if (_chronicleGenerator.Spires.Length > 0)
        {
            ref readonly var s = ref _chronicleGenerator.Spires[0];
            ProceduralStructurePlacer.GenerateNecromancerSpireTower(_voxelWorld, s.LocationX, s.LocationY, s.LocationZ);
        }

        for (int cx = minCx; cx <= maxCx; cx++)
        {
            for (int cz = minCz; cz <= maxCz; cz++)
            {
                for (int cy = -6; cy <= 24; cy++)
                {
                    var coord = new ChunkCoord(cx, cy, cz);
                    _streamer.MarkChunkLoaded(coord);
                    if (cy >= -1)
                    {
                        _fogOfWar.SeedSurfaceVisibilityForChunk(coord, stratigraphy);
                    }
                    else
                    {
                        _fogOfWar.SeedCavernVisibilityForChunk(coord, _voxelWorld);
                    }
                }
            }
        }
        _fogOfWar.SetHeroSight(shelterX - 6, shelterY + 2, shelterZ - 6, radius: 14);
        _fogOfWar.UpdateLineOfSight();
        _fogOfWar.DrainNewlyDiscoveredChunks(_newlyDiscoveredChunksScratch);
        _newlyDiscoveredChunksScratch.Clear();

        int centerChunkY = (int)MathF.Floor(shelterY / 16.0f);
        _streamer.UpdateCenter(centerChunkX, centerChunkY, centerChunkZ, minChunkY: -6, maxChunkY: 24);
        _loadedChunkCount = _streamer.LoadedCount; _pendingChunkLoadCount = _streamer.PendingLoadCount;

        var meshList = new List<ChunkMeshData>();
        _voxelWorld.RemeshDirty(_mesher, meshList, _fogOfWar);

        _totalQuads = 0;
        _totalTriangles = 0;
        _chunkQuadCounts.Clear();
        _chunkTriCounts.Clear();
        for (int i = 0; i < meshList.Count; i++)
        {
            _chunkQuadCounts[meshList[i].Coord] = meshList[i].QuadCount;
            _chunkTriCounts[meshList[i].Coord] = meshList[i].TriangleCount;
            _totalQuads += meshList[i].QuadCount;
            _totalTriangles += meshList[i].TriangleCount;
        }

        return meshList;
    }

    private void PopulateCavernLayer1Ecosystem(int minCx, int maxCx, int minCz, int maxCz)
    {
        if (_voxelWorld == null) return;

        int sx = (int)MathF.Floor(_shelterCenterPos.X);
        int sy = (int)MathF.Floor(_shelterCenterPos.Y);
        int sz = (int)MathF.Floor(_shelterCenterPos.Z);

        // Candidate trunk root positions for wild Tower Cap groves in Cavern Layer 1 centered beneath shelter
        (int X, int Z)[] groveRoots = new[]
        {
            (sx - 10, sz - 10),
            (sx - 16, sz - 6),
            (sx - 4, sz - 18),
            (sx + 12, sz - 14),
            (sx - 8, sz + 14)
        };

        for (int g = 0; g < groveRoots.Length; g++)
        {
            int gx = groveRoots[g].X;
            int gz = groveRoots[g].Z;

            // Search for cavern floor in Cavern Layer 1 beneath shelter
            int searchMaxY = sy - 15;
            int searchMinY = sy - 40;
            int floorY = int.MinValue;
            for (int y = searchMaxY; y >= searchMinY; y--)
            {
                var v = _voxelWorld.GetVoxel(gx, y, gz);
                var above = _voxelWorld.GetVoxel(gx, y + 1, gz);
                if (v.IsSolid && !above.IsSolid)
                {
                    floorY = y;
                    break;
                }
            }

            if (floorY == int.MinValue) floorY = sy - 28; // Fallback cavern floor beneath shelter

            // 1. Plant Arable Silt Bed and Plump Helmets at base
            for (int dx = -2; dx <= 2; dx++)
            {
                for (int dz = -2; dz <= 2; dz++)
                {
                    int vx = gx + dx;
                    int vz = gz + dz;
                    if (_voxelWorld.GetVoxel(vx, floorY, vz).IsSolid)
                    {
                        _voxelWorld.SetVoxel(vx, floorY, vz, Chimera.Core.Voxels.Voxel.CreateSolid(MaterialId.SoilSilt, 293));
                        if (Math.Abs(dx) == 1 && Math.Abs(dz) == 1)
                        {
                            _voxelWorld.SetVoxel(vx, floorY + 1, vz, Chimera.Core.Voxels.Voxel.CreateSolid(MaterialId.FloraPlumpHelmet, 293, bioluminescence: 60));
                        }
                    }
                }
            }

            // 2. Grow Woody Tower Cap Trunk
            int trunkHeight = 6;
            for (int dy = 1; dy <= trunkHeight; dy++)
            {
                _voxelWorld.SetVoxel(gx, floorY + dy, gz, Chimera.Core.Voxels.Voxel.CreateSolid(MaterialId.WoodTowerCap, 293, bioluminescence: 45));
            }

            // 3. Spore Cap Canopy (3x3 rounded shelf)
            int capY = floorY + trunkHeight;
            for (int dx = -2; dx <= 2; dx++)
            {
                for (int dz = -2; dz <= 2; dz++)
                {
                    if (Math.Abs(dx) == 2 && Math.Abs(dz) == 2) continue; // Rounded corners
                    _voxelWorld.SetVoxel(gx + dx, capY, gz + dz, Chimera.Core.Voxels.Voxel.CreateSolid(MaterialId.FloraSporeCap, 293, bioluminescence: 220));
                }
            }
            _voxelWorld.SetVoxel(gx, capY + 1, gz, Chimera.Core.Voxels.Voxel.CreateSolid(MaterialId.FloraBioluminescentFungus, 293, bioluminescence: 255));

            // 4. Initialize accompanying Troglodyte state for first 3 groves
            if (g < 3)
            {
                var trog = new TroglodyteState
                {
                    Position = g switch
                    {
                        0 => new SVector3(gx, capY + 1.2f, gz), // Nesting atop canopy
                        1 => new SVector3(gx, floorY + 3.0f, gz), // Mid-stem climbing
                        _ => new SVector3(gx + 1.5f, floorY + 1.0f, gz + 1.5f) // Foraging on floor
                    },
                    Velocity = SVector3.Zero,
                    TargetPosition = new SVector3(gx, capY + 1.2f, gz),
                    TrunkBase = new SVector3(gx, floorY + 1.0f, gz),
                    CanopyTopY = capY + 1.2f,
                    Yaw = g * 1.2f,
                    SubmersionFraction = 0f,
                    CanopyPerchTimer = g == 0 ? 5.0f : 0f,
                    IsInWater = false,
                    IsInCanopy = g == 0,
                    Behavior = g switch
                    {
                        0 => TroglodyteBehavior.NestingInCanopy,
                        1 => TroglodyteBehavior.ClimbingStem,
                        _ => TroglodyteBehavior.Stalking
                    },
                    HazardUrgency = 0f
                };

                if (_cavernTroglodytes.Count <= g)
                {
                    _cavernTroglodytes.Add(trog);
                }
                else
                {
                    _cavernTroglodytes[g] = trog;
                }
            }
        }
    }
}
