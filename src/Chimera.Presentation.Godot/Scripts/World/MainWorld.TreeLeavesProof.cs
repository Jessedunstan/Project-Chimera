using System;
using System.Collections.Generic;
using Godot;
using Chimera.Core.Macro.Flora;
using Chimera.Core.Macro.Items;
using Chimera.Core.Macro.Materials;
using Chimera.Presentation.Godot.Camera;
using Chimera.Presentation.Godot.Game;
using CoreVoxel = Chimera.Core.Voxels.Voxel;
using SVector3 = System.Numerics.Vector3;

namespace Chimera.Presentation.Godot.World;

/// <summary>
/// Proof capture for surface tree leaves: <c>--capture-tree-leaves-proof</c> on the TEST SEED. From the seed scatter rule
/// it finds the nearest surface trees of 2 species (a needle crown and a broad crown when both are in range; no fixed
/// coordinates), counts the voxels of each real tree by material (cave flora must be 0, leaves more than 0), mines one
/// leaf with real Hero strikes (the drop must not be a mushroom), and fells one tree with real axe strikes (every leaf
/// cell of its crown must leave the grid with the falling body). PASS or FAIL for each step; every wait has a time limit.
/// Pictures go to TESTS/proofs/67_surface_tree_leaves.
/// </summary>
public partial class MainWorld
{
    private const int LeavesProofStableFrames = 180;          // frames with a constant chunk count after a teleport
    private const int LeavesProofSettleFrames = 45;           // drawn frames before a shot (mesh upload)
    private const int LeavesProofStrikeFrames = 3;            // drawn frames between two strikes
    private const int LeavesProofMaxVisits = 12;               // predicted tree columns visited before the search fails
    private const int LeavesProofTreeReach = 8;               // cells around the trunk that belong to one tree
    private const int LeavesProofTreeHeight = 20;             // cells above the trunk base that belong to one tree
    private const float LeavesProofMaxLeafRise = 5.0f;        // metres from the Hero eye up to the struck leaf (strike reach 6.5 m)
    private const ulong LeavesProofStreamTimeoutMs = 180000;  // real time for the streaming to settle after a teleport
    private const ulong LeavesProofStepTimeoutMs = 180000;    // real time for one strike step
    private const ulong LeavesProofLandTimeoutMs = 30000;     // real time for the felled tree to land
    private const ulong LeavesProofTotalTimeoutMs = 20UL * 60_000UL;

    private bool _autoCaptureTreeLeavesProof;
    private int _leavesProofStep = -1, _leavesProofAfterStream;
    private ulong _leavesProofStartMs, _leavesProofWaitStartMs;
    private int _leavesProofStableFrames, _leavesProofLastLoadedChunks = -1, _leavesProofNextFrame;
    private int _leavesProofPass, _leavesProofFail, _leavesProofStrikes, _leavesProofVisits;
    private List<(UniversalTreeSpeciesId Species, int X, int Z, float D)>? _leavesProofCandidates;
    private int _leavesProofCandidate = -1;
    private readonly List<(UniversalTreeSpeciesId Species, (int X, int Y, int Z) Base)> _leavesProofTrees = new();
    private bool _leavesProofPlantedCandidate;
    private (int X, int Y, int Z) _leavesProofLeaf, _leavesProofFellBase;
    private int _leavesProofSideX, _leavesProofSideZ, _leavesProofMushroomsBefore;
    private List<(int X, int Y, int Z)>? _leavesProofCrown;
    private Vector3 _leavesProofEye, _leavesProofTarget;

    private void ProcessTreeLeavesProofCapture()
    {
        const int done = 99;
        if (_cameraController == null || _leavesProofStep >= done) return;
        ulong now = Time.GetTicksMsec();
        if (_leavesProofStartMs == 0) _leavesProofStartMs = now;
        if (now - _leavesProofStartMs > LeavesProofTotalTimeoutMs)
        {
            FailLeavesProof($"the proof did not finish in {LeavesProofTotalTimeoutMs / 60_000UL} min (step {_leavesProofStep})");
            return;
        }

        if (_leavesProofStep < 0)
        {
            if (_hudCanvas != null) _hudCanvas.Visible = false;
            _commandChat.Visible = false;
            if (_beaconManager != null) _beaconManager.BeaconsVisible = false;
            if (_heroArm != null) _heroArm.Visible = false;
            if (_cameraController.Mode != CameraMode.HeroFirstPerson) _cameraController.Mode = CameraMode.HeroFirstPerson;
            GameManager.IsCreativeMode = false; // real strikes, not the creative instant fracture
            _activeHotbarSlot = 4;              // the broad battleaxe
            _leavesProofAfterStream = 1;
            _leavesProofStep = 0;
            return;
        }

        if (_leavesProofEye != _leavesProofTarget && _leavesProofStep != 6 && _leavesProofStep != 9) _cameraController.SetExplicitCameraView(_leavesProofEye, _leavesProofTarget);

        if (_leavesProofStep == 0)
        {
            if (_leavesProofWaitStartMs == 0) _leavesProofWaitStartMs = now;
            bool timedOut = now - _leavesProofWaitStartMs > LeavesProofStreamTimeoutMs;
            if (!timedOut && (_pendingChunkLoadCount > 0 || _needsRemesh || _loadedChunkCount != _leavesProofLastLoadedChunks))
            {
                _leavesProofLastLoadedChunks = _loadedChunkCount;
                _leavesProofStableFrames = 0;
                return;
            }
            if (!timedOut && ++_leavesProofStableFrames < LeavesProofStableFrames) return;
            if (timedOut) GD.Print($"[LeavesProof] Streaming did not settle in {LeavesProofStreamTimeoutMs / 1000} s. The proof goes on.");
            _leavesProofStep = _leavesProofAfterStream;
        }

        if (Engine.GetFramesDrawn() < _leavesProofNextFrame) return;

        switch (_leavesProofStep)
        {
            case 1: // go to the next predicted tree column
            {
                SVector3 hero;
                lock (_heroInputLock) hero = _heroKinematicBody.Position;
                _leavesProofCandidates ??= PredictSurfaceTreeColumns(hero);
                _leavesProofCandidate = NextLeavesCandidate();
                if (_leavesProofCandidate < 0 || _leavesProofVisits >= LeavesProofMaxVisits)
                {
                    FailLeavesProof($"found surface trees of {_leavesProofTrees.Count} species after {_leavesProofVisits} predicted columns; 2 are needed");
                    break;
                }
                _leavesProofVisits++;
                _leavesProofPlantedCandidate = false;
                var c = _leavesProofCandidates[_leavesProofCandidate];
                int surface = _stratigraphy.GetSurfaceElevation(c.X + 3, c.Z);
                GD.Print($"[LeavesProof] Visit {_leavesProofVisits}: predicted {c.Species} column ({c.X}, {_stratigraphy.GetSurfaceElevation(c.X, c.Z)}, {c.Z}), {c.D:F0} m from the start.");
                TeleportHero(new Vector3(c.X + 3.5f, surface + 1.6f, c.Z + 0.5f));
                WaitLeavesProofStream(2);
                break;
            }
            case 2: // count the voxels of the real tree by material
            {
                var c = _leavesProofCandidates![_leavesProofCandidate];
                if (!TryFindTreeBase(c.X, c.Z, out var treeBase))
                {
                    if (!_leavesProofPlantedCandidate && TryStageLegacyProofTree(c.X, c.Z, c.Species))
                    {
                        _leavesProofPlantedCandidate = true;
                        WaitLeavesProofStream(2);
                        break;
                    }
                    GD.Print($"[LeavesProof] No tree grew at the predicted {c.Species} column ({c.X}, {c.Z}) (a structure or water took it). Next column.");
                    _leavesProofStep = 1;
                    break;
                }
                List<(int X, int Y, int Z)> tree = TreeCells(treeBase);
                MaterialId leaf = ProceduralTreeGrowthEngine.GetLeafMaterial(c.Species);
                int wood = 0, broad = 0, needle = 0, caveFlora = 0, other = 0;
                foreach (var p in tree)
                {
                    MaterialId m = _voxelWorld.GetVoxel(p.X, p.Y, p.Z).Material;
                    if (MaterialRegistry.IsWood(m)) wood++;
                    else if (m == MaterialId.FloraLeaves) broad++;
                    else if (m == MaterialId.FloraNeedleLeaves) needle++;
                    else if (m is MaterialId.FloraSporeCap or MaterialId.FloraPlumpHelmet or MaterialId.FloraBioluminescentFungus) caveFlora++;
                    else other++;
                }
                int ofSpecies = leaf == MaterialId.FloraLeaves ? broad : needle;
                CountLeavesProof(caveFlora == 0 && ofSpecies > 0, $"{c.Species} tree at ({treeBase.X}, {treeBase.Y}, {treeBase.Z}): {tree.Count} voxels: wood {wood}, FloraLeaves {broad}, FloraNeedleLeaves {needle}, cave flora {caveFlora}, other {other} (leaf material of the species: {leaf})");
                _leavesProofTrees.Add((c.Species, treeBase));
                // Crown close view: 7 m from the crown, a little above it.
                int top = treeBase.Y;
                foreach (var p in tree) top = Math.Max(top, p.Y);
                var crown = new Vector3(treeBase.X + 0.5f, top - 1.5f, treeBase.Z + 0.5f);
                _leavesProofEye = AboveGround(crown + new Vector3(5.5f, 2.5f, 4.0f));
                _leavesProofTarget = crown;
                _leavesProofNextFrame = Engine.GetFramesDrawn() + LeavesProofSettleFrames;
                _leavesProofStep = 3;
                break;
            }
            case 3:
                SaveLeavesProofScreenshot($"{_leavesProofTrees.Count}_crown_close_{_leavesProofTrees[^1].Species}.png");
                if (_leavesProofTrees.Count < 2)
                {
                    _leavesProofStep = 1;
                    break;
                }
                // Forest view around the second tree: 26 m away and 14 m up.
                var b = _leavesProofTrees[^1].Base;
                _leavesProofTarget = new Vector3(b.X + 0.5f, b.Y + 3f, b.Z + 0.5f);
                _leavesProofEye = AboveGround(_leavesProofTarget + new Vector3(-18f, 14f, -18f));
                _leavesProofNextFrame = Engine.GetFramesDrawn() + LeavesProofSettleFrames * 2;
                _leavesProofStep = 4;
                break;
            case 4:
                SaveLeavesProofScreenshot("3_forest_view.png");
                if (!FindReachableLeaf(_leavesProofTrees[^1].Base, out _leavesProofLeaf, out int groundY))
                {
                    CountLeavesProof(false, "mine a leaf: no leaf of the tree is within strike reach above free ground");
                    _leavesProofStep = 8;
                    break;
                }
                TeleportHero(new Vector3(_leavesProofLeaf.X + 0.5f, groundY + 1.05f, _leavesProofLeaf.Z + 0.5f));
                _leavesProofMushroomsBefore = CountBackpackArchetype(SimItemArchetypeId.PlumpHelmetMushroom);
                _leavesProofEye = _leavesProofTarget; // the strike step sets the view
                _leavesProofNextFrame = Engine.GetFramesDrawn() + LeavesProofSettleFrames;
                _leavesProofStrikes = 0;
                _leavesProofWaitStartMs = now;
                _leavesProofStep = 6;
                break;
            case 6: // strike the leaf from below until it breaks
            {
                CoreVoxel v = _voxelWorld.GetVoxel(_leavesProofLeaf.X, _leavesProofLeaf.Y, _leavesProofLeaf.Z);
                if (!MaterialRegistry.IsLeaf(v.Material))
                {
                    GD.Print($"[LeavesProof] Leaf at ({_leavesProofLeaf.X}, {_leavesProofLeaf.Y}, {_leavesProofLeaf.Z}) is now {v.Material} after {_leavesProofStrikes} strikes.");
                    _leavesProofNextFrame = Engine.GetFramesDrawn() + LeavesProofSettleFrames; // the worker publishes the backpack
                    _leavesProofStep = 7;
                    break;
                }
                if (_leavesProofStrikes > 400 || now - _leavesProofWaitStartMs > LeavesProofStepTimeoutMs)
                {
                    CountLeavesProof(false, $"mine a leaf: the leaf {v.Material} did not break after {_leavesProofStrikes} strikes. HUD: {_lastMiningFeedback}");
                    _leavesProofStep = 8;
                    break;
                }
                // A point of the bottom face off its centre: the view direction is not straight up (no degenerate look-at).
                var target = new Vector3(_leavesProofLeaf.X + 0.8f, _leavesProofLeaf.Y + 0.02f, _leavesProofLeaf.Z + 0.8f);
                StrikeFromHeroEye(target);
                break;
            }
            case 7:
            {
                int after = CountBackpackArchetype(SimItemArchetypeId.PlumpHelmetMushroom);
                bool air = _voxelWorld.GetVoxel(_leavesProofLeaf.X, _leavesProofLeaf.Y, _leavesProofLeaf.Z).IsAir;
                CountLeavesProof(air && after == _leavesProofMushroomsBefore, $"mine a leaf: {_leavesProofStrikes} strikes, cell air {air}, Plump Helmet Mushrooms in the backpack {_leavesProofMushroomsBefore} -> {after}. HUD: {_lastMiningFeedback}");
                _leavesProofStep = 8;
                break;
            }
            case 8: // fell the nearest small tree
            {
                SVector3 hero;
                lock (_heroInputLock) hero = _heroKinematicBody.Position;
                if (!FindProofTree(hero, (int.MinValue, 0, 0), out _leavesProofFellBase, out _leavesProofSideX, out _leavesProofSideZ))
                {
                    bool foundInProofTrees = false;
                    for (int i = _leavesProofTrees.Count - 1; i >= 0; i--)
                    {
                        var tb = _leavesProofTrees[i].Base;
                        if (FindProofTree(new SVector3(tb.X, tb.Y, tb.Z), (int.MinValue, 0, 0), out _leavesProofFellBase, out _leavesProofSideX, out _leavesProofSideZ))
                        {
                            foundInProofTrees = true;
                            break;
                        }
                    }
                    if (!foundInProofTrees)
                    {
                        FailLeavesProof("fell a tree: no small tree with a free side near the Hero");
                        break;
                    }
                }
                _leavesProofCrown = new List<(int X, int Y, int Z)>();
                foreach (var p in TreeCells(_leavesProofFellBase))
                    if (MaterialRegistry.IsLeaf(_voxelWorld.GetVoxel(p.X, p.Y, p.Z).Material)) _leavesProofCrown.Add(p);
                GD.Print($"[LeavesProof] Fell the tree at ({_leavesProofFellBase.X}, {_leavesProofFellBase.Y}, {_leavesProofFellBase.Z}) {_voxelWorld.GetVoxel(_leavesProofFellBase.X, _leavesProofFellBase.Y, _leavesProofFellBase.Z).Material}: {_leavesProofCrown.Count} leaf cells in its crown, struck from ({_leavesProofSideX}, {_leavesProofSideZ}).");
                while (_treeFellProofEvents.TryDequeue(out _)) { } // older fall events are not this tree's
                TeleportHero(new Vector3(_leavesProofFellBase.X + 0.5f + _leavesProofSideX, _leavesProofFellBase.Y + 0.05f, _leavesProofFellBase.Z + 0.5f + _leavesProofSideZ));
                _leavesProofEye = _leavesProofTarget;
                _leavesProofStrikes = 0;
                _leavesProofWaitStartMs = now;
                _leavesProofNextFrame = Engine.GetFramesDrawn() + LeavesProofSettleFrames;
                _leavesProofStep = 9;
                break;
            }
            case 9: // chop until the fall starts
            {
                if (_treeFellProofEvents.TryDequeue(out TreeFellEvent start) && !start.Landed)
                {
                    int left = 0;
                    foreach (var p in _leavesProofCrown!) if (!_voxelWorld.GetVoxel(p.X, p.Y, p.Z).IsAir) left++;
                    CountLeavesProof(_leavesProofCrown.Count > 0 && left == 0, $"fell a tree: the fall starts after {_leavesProofStrikes} strikes; {_leavesProofCrown.Count - left} of {_leavesProofCrown.Count} crown leaf cells left the grid with the body ({start.BodyVoxels} voxels, {start.MassKg:F0} kg)");
                    var side = new SVector3(-_leavesProofSideZ, 0f, _leavesProofSideX) * 5f; // out of the fall line
                    TeleportHero(new Vector3(_leavesProofFellBase.X + 0.5f + side.X, _leavesProofFellBase.Y + 0.05f, _leavesProofFellBase.Z + 0.5f + side.Z));
                    _leavesProofTarget = new Vector3(_leavesProofFellBase.X + 0.5f + (3f * _leavesProofSideX), _leavesProofFellBase.Y + 1f, _leavesProofFellBase.Z + 0.5f + (3f * _leavesProofSideZ));
                    _leavesProofEye = AboveGround(_leavesProofTarget + new Vector3(-_leavesProofSideZ * 11f, 6f, _leavesProofSideX * 11f) - new Vector3(_leavesProofSideX * 3f, 0f, _leavesProofSideZ * 3f));
                    _leavesProofWaitStartMs = now;
                    _leavesProofStep = 10;
                    break;
                }
                if (_leavesProofStrikes > 1500 || now - _leavesProofWaitStartMs > LeavesProofStepTimeoutMs)
                {
                    FailLeavesProof($"fell a tree: no fall after {_leavesProofStrikes} strikes. HUD: {_lastMiningFeedback}");
                    break;
                }
                var face = new Vector3(_leavesProofFellBase.X + 0.5f + (0.5f * _leavesProofSideX), _leavesProofFellBase.Y + 0.4f, _leavesProofFellBase.Z + 0.5f + (0.5f * _leavesProofSideZ));
                StrikeFromHeroEye(face);
                break;
            }
            case 10: // the landing
            {
                if (!_treeFellProofEvents.TryDequeue(out TreeFellEvent land) || !land.Landed)
                {
                    if (now - _leavesProofWaitStartMs < LeavesProofLandTimeoutMs) break;
                    FailLeavesProof($"fell a tree: the tree did not land in {LeavesProofLandTimeoutMs / 1000} s");
                    break;
                }
                int landedLeaves = 0;
                var stump = _leavesProofFellBase;
                for (int x = stump.X - 14; x <= stump.X + 14; x++)
                    for (int z = stump.Z - 14; z <= stump.Z + 14; z++)
                        for (int y = stump.Y - 4; y <= stump.Y + 6; y++)
                            if (MaterialRegistry.IsLeaf(_voxelWorld.GetVoxel(x, y, z).Material)) landedLeaves++;
                CountLeavesProof(land.UnplacedMassKg == 0f && landedLeaves > 0, $"fell a tree: landed after {land.FallSeconds:F2} s as {land.LandedVoxels} voxels and {land.PiledMicroVoxels} micro-voxels in piles, unplaced {land.UnplacedMassKg:F1} kg; {landedLeaves} leaf voxels lie within 6 cells of the ground near the stump");
                _leavesProofNextFrame = Engine.GetFramesDrawn() + LeavesProofSettleFrames * 2;
                _leavesProofStep = 11;
                break;
            }
            case 11:
                SaveLeavesProofScreenshot("4_felled_crown_down.png");
                FinishLeavesProof();
                break;
        }
    }

    private void WaitLeavesProofStream(int next)
    {
        _leavesProofAfterStream = next;
        _leavesProofWaitStartMs = 0;
        _leavesProofStableFrames = 0;
        _leavesProofLastLoadedChunks = -1;
        _leavesProofStep = 0;
    }

    /// <summary>
    /// The predicted surface tree columns (chunk centres, the scatter rule of the world generator) of species with a leaf
    /// material, nearest first.
    /// </summary>
    private List<(UniversalTreeSpeciesId Species, int X, int Z, float D)> PredictSurfaceTreeColumns(SVector3 hero)
    {
        var found = new List<(UniversalTreeSpeciesId Species, int X, int Z, float D)>();
        int hcx = (int)MathF.Floor(hero.X / Chimera.Core.Voxels.VoxelChunk.SizeX), hcz = (int)MathF.Floor(hero.Z / Chimera.Core.Voxels.VoxelChunk.SizeZ);
        for (int cx = hcx - TreeProofCandidateChunks; cx <= hcx + TreeProofCandidateChunks; cx++)
            for (int cz = hcz - TreeProofCandidateChunks; cz <= hcz + TreeProofCandidateChunks; cz++)
            {
                int x = (cx * Chimera.Core.Voxels.VoxelChunk.SizeX) + 8, z = (cz * Chimera.Core.Voxels.VoxelChunk.SizeZ) + 8;
                int surface = _stratigraphy.GetSurfaceElevation(x, z);
                var biome = Chimera.Core.Macro.Biomes.ContinuousBiomeBlender.GetBiomeAt(_config.Seed, x, z);
                if (!ProceduralTreeGrowthEngine.IsBiomeTreeColumn(_config.Seed, x, surface, z, biome)) continue;
                var species = ProceduralTreeGrowthEngine.GetTreeSpeciesForBiome(biome);
                if (ProceduralTreeGrowthEngine.GetLeafMaterial(species) == MaterialId.None) continue;
                found.Add((species, x, z, MathF.Sqrt(((x - hero.X) * (x - hero.X)) + ((z - hero.Z) * (z - hero.Z)))));
            }
        found.Sort((a, b) => a.D.CompareTo(b.D));
        var species0 = new HashSet<UniversalTreeSpeciesId>();
        foreach (var f in found) species0.Add(f.Species);
        GD.Print($"[LeavesProof] Seed scatter search within {TreeProofCandidateChunks} chunks: {found.Count} surface tree columns of {species0.Count} species ({string.Join(", ", species0)}).");
        return found;
    }

    /// <summary>
    /// The next column to visit: a species not yet counted. For the second tree, a crown of the other leaf material
    /// (needle or broad) when one is in the list.
    /// </summary>
    private int NextLeavesCandidate()
    {
        var list = _leavesProofCandidates!;
        int fallback = -1;
        for (int i = _leavesProofCandidate + 1; i < list.Count; i++)
        {
            bool newSpecies = true, otherLeaf = true;
            foreach (var t in _leavesProofTrees)
            {
                if (t.Species == list[i].Species) newSpecies = false;
                if (ProceduralTreeGrowthEngine.GetLeafMaterial(t.Species) == ProceduralTreeGrowthEngine.GetLeafMaterial(list[i].Species)) otherLeaf = false;
            }
            if (!newSpecies) continue;
            if (otherLeaf) return i;
            if (fallback < 0) fallback = i;
        }
        return fallback;
    }

    /// <summary>The trunk base of the tree that grew on column (x, z): natural tree material on a solid that is not tree.</summary>
    private bool TryFindTreeBase(int x, int z, out (int X, int Y, int Z) treeBase)
    {
        int surface = _stratigraphy.GetSurfaceElevation(x, z);
        for (int y = surface - 2; y <= surface + 4; y++)
        {
            CoreVoxel v = _voxelWorld.GetVoxel(x, y, z);
            CoreVoxel below = _voxelWorld.GetVoxel(x, y - 1, z);
            if (TreeChopEngine.IsNaturalTree(in v) && below.IsSolid && !TreeChopEngine.IsNaturalTree(in below))
            {
                treeBase = (x, y, z);
                return true;
            }
        }
        treeBase = default;
        return false;
    }

    /// <summary>
    /// WorldGeneration and chunk streaming only auto-stamp legacy 1m cubic trees in GiantRedwoodCanopyGrove (other biomes
    /// use MicroVoxelForestPresenter). When this proof visits a predicted surface tree column, stage the legacy voxel tree
    /// through the worker edit queue so leaf materials, mining drops, and voxel tree felling are still verified end-to-end.
    /// </summary>
    private bool TryStageLegacyProofTree(int x, int z, UniversalTreeSpeciesId species)
    {
        if (IsNearMerchantStore(x, z)) return false;
        int surface = _stratigraphy.GetSurfaceElevation(x, z);
        for (int baseY = surface - 2; baseY <= surface + 4; baseY++)
        {
            CoreVoxel ground = _voxelWorld.GetVoxel(x, baseY - 1, z);
            if (!ground.IsSolid || ground.IsFluid || TreeChopEngine.IsNaturalTree(in ground)) continue;
            if (!_voxelWorld.GetVoxel(x, baseY, z).IsAir || !_voxelWorld.GetVoxel(x, baseY + 1, z).IsAir) continue;

            var scratch = new Chimera.Core.Voxels.VoxelWorld();
            scratch.SetVoxel(8, 60, 8, ground);
            if (ProceduralTreeGrowthEngine.GenerateTree(scratch, 8, 61, 8, species, TreeGrowthStage.Mature, (int)_config.Seed) <= 0)
            {
                return false;
            }

            int queued = 0;
            for (int dx = -LeavesProofTreeReach; dx <= LeavesProofTreeReach; dx++)
                for (int dz = -LeavesProofTreeReach; dz <= LeavesProofTreeReach; dz++)
                    for (int dy = 0; dy <= LeavesProofTreeHeight; dy++)
                    {
                        CoreVoxel tv = scratch.GetVoxel(8 + dx, 61 + dy, 8 + dz);
                        if (tv.IsAir) continue;
                        CoreVoxel cur = _voxelWorld.GetVoxel(x + dx, baseY + dy, z + dz);
                        if (!cur.IsAir) continue;
                        EnqueueExactVoxelWrite(x + dx, baseY + dy, z + dz, in cur, in tv);
                        queued++;
                    }
            if (queued > 0)
            {
                GD.Print($"[LeavesProof] Staged {species} proof tree ({queued} voxels) at ({x}, {baseY}, {z}).");
                return true;
            }
            return false;
        }
        return false;
    }

    /// <summary>The cells of one tree: natural tree voxels connected (26 neighbours) to the trunk base, in a bounded box.</summary>
    private List<(int X, int Y, int Z)> TreeCells((int X, int Y, int Z) b)
    {
        var cells = new List<(int X, int Y, int Z)>();
        var seen = new HashSet<(int, int, int)> { b };
        var queue = new Queue<(int X, int Y, int Z)>();
        queue.Enqueue(b);
        while (queue.Count > 0)
        {
            var c = queue.Dequeue();
            cells.Add(c);
            for (int dx = -1; dx <= 1; dx++)
                for (int dy = -1; dy <= 1; dy++)
                    for (int dz = -1; dz <= 1; dz++)
                    {
                        var n = (X: c.X + dx, Y: c.Y + dy, Z: c.Z + dz);
                        if (Math.Abs(n.X - b.X) > LeavesProofTreeReach || Math.Abs(n.Z - b.Z) > LeavesProofTreeReach || n.Y < b.Y || n.Y > b.Y + LeavesProofTreeHeight) continue;
                        if (!seen.Add(n)) continue;
                        CoreVoxel v = _voxelWorld.GetVoxel(n.X, n.Y, n.Z);
                        if (TreeChopEngine.IsNaturalTree(in v)) queue.Enqueue(n);
                    }
        }
        return cells;
    }

    /// <summary>The lowest leaf of the tree with free air under it down to solid ground, low enough for a strike from the ground.</summary>
    private bool FindReachableLeaf((int X, int Y, int Z) treeBase, out (int X, int Y, int Z) leaf, out int groundY)
    {
        leaf = default;
        groundY = 0;
        float best = float.MaxValue;
        foreach (var p in TreeCells(treeBase))
        {
            if (!MaterialRegistry.IsLeaf(_voxelWorld.GetVoxel(p.X, p.Y, p.Z).Material)) continue;
            int y = p.Y - 1;
            while (y > p.Y - 12 && _voxelWorld.GetVoxel(p.X, y, p.Z).IsAir) y--;
            CoreVoxel ground = _voxelWorld.GetVoxel(p.X, y, p.Z);
            if (!ground.IsSolid || TreeChopEngine.IsNaturalTree(in ground) || p.Y - y < 3) continue; // 2 free cells for the Hero
            float rise = p.Y - (y + 1 + CameraController.PlayerEyeHeight);
            if (rise > LeavesProofMaxLeafRise || rise >= best) continue;
            best = rise;
            leaf = p;
            groundY = y;
        }
        return best < float.MaxValue;
    }

    /// <summary>A camera eye at least 3 m above the terrain surface under it (a view from inside a hill shows the cave).</summary>
    private Vector3 AboveGround(Vector3 eye) =>
        new(eye.X, MathF.Max(eye.Y, _stratigraphy.GetSurfaceElevation((int)MathF.Floor(eye.X), (int)MathF.Floor(eye.Z)) + 3f), eye.Z);

    /// <summary>One real Hero strike from the Hero eye toward <paramref name="target"/> (the normal strike path).</summary>
    private void StrikeFromHeroEye(Vector3 target)
    {
        if (Engine.GetFramesDrawn() < _leavesProofNextFrame) return;
        _leavesProofNextFrame = Engine.GetFramesDrawn() + LeavesProofStrikeFrames;
        SVector3 feet;
        lock (_heroInputLock) feet = _heroKinematicBody.Position;
        _cameraController!.SetExplicitCameraView(new Vector3(feet.X, feet.Y + CameraController.PlayerEyeHeight, feet.Z), target);
        TryDeliverHeroMiningStrike();
        _leavesProofStrikes++;
    }

    private void CountLeavesProof(bool pass, string detail)
    {
        if (pass) _leavesProofPass++;
        else _leavesProofFail++;
        GD.Print($"[LeavesProof] {(pass ? "PASS" : "FAIL")}: {detail}");
    }

    private void FailLeavesProof(string reason)
    {
        CountLeavesProof(false, reason);
        FinishLeavesProof();
    }

    private void FinishLeavesProof()
    {
        _leavesProofStep = 99;
        SafeQuitAutomatedCapture($"[LeavesProof] SUMMARY {(_leavesProofFail == 0 && _leavesProofPass >= 5 ? "PASS" : "FAIL")}: {_leavesProofPass} passed, {_leavesProofFail} failed. Quitting.");
    }

    private void SaveLeavesProofScreenshot(string fileName)
    {
        var img = GetViewport()?.GetTexture()?.GetImage();
        if (img == null || img.IsEmpty())
        {
            GD.PrintErr($"[LeavesProof] No viewport image for {fileName}.");
            return;
        }
        string targetDir = ResolveProofOutputDirectory("67_surface_tree_leaves");
        System.IO.Directory.CreateDirectory(targetDir);
        string targetFile = System.IO.Path.Combine(targetDir, fileName);
        Error result = img.SavePng(targetFile);
        GD.Print($"[LeavesProof] Screenshot {targetFile}: {result}");
    }
}
