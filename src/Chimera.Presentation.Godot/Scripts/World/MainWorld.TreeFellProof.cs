using System;
using Godot;
using Chimera.Core.Macro.Flora;
using Chimera.Core.Macro.Materials;
using Chimera.Presentation.Godot.Camera;
using Chimera.Presentation.Godot.Game;
using CoreVoxel = Chimera.Core.Voxels.Voxel;
using SVector3 = System.Numerics.Vector3;

namespace Chimera.Presentation.Godot.World;

/// <summary>
/// Proof capture for tree felling: <c>--capture-tree-fall-proof</c> on the TEST SEED. Finds the nearest small tree in the
/// streamed world, chops it with real Hero strikes (battleaxe, the normal strike path) until it falls, and logs PASS or
/// FAIL for each step: a small gouge holds, the tree falls to the gouge side, the landed mass equals the start mass. When
/// the fall starts, the proof pours a strip of water on the fall line (set-up only), so the landing displaces water and
/// splashes. Then it sends a giant crab into a second tree. Every wait has a time limit.
/// </summary>
public partial class MainWorld
{
    private const int TreeProofStableFrames = 240;         // frames with a constant chunk count before the proof starts
    private const int TreeProofSettleFrames = 30;          // drawn frames before a shot
    private const int TreeProofStrikeFrames = 3;           // drawn frames between two strikes
    private const int TreeProofGougeStrikes = 24;          // strikes before the gouge shot (the tree must still stand)
    private const int TreeProofMaxStrikes = 900;           // strike budget before the chop step fails
    private const int TreeProofSearchRadius = 160;         // cells around the Hero searched for trees (about the streamed area; surface trees are rare)
    private const int TreeProofCandidateChunks = 96;       // chunk radius of the seed scatter search (1.5 km)
    private const int TreeProofCandidates = 6;             // predicted tree columns visited before the step fails
    private const int TreeProofWaterLength = 6;            // cells of the water strip on the fall line
    private const ulong TreeProofStreamTimeoutMs = 180000; // real time for the chunk streaming to settle
    private const ulong TreeProofStepTimeoutMs = 120000;   // real time for one step

    private bool _autoCaptureTreeFallProof;
    private int _treeProofStep = -1;
    private int _treeProofStableFrames;
    private int _treeProofLastLoadedChunks = -1;
    private int _treeProofNextFrame;
    private ulong _treeProofWaitStartMs;
    private int _treeProofStrikes;
    private int _treeProofPass, _treeProofFail;
    private System.Collections.Generic.List<(int X, int Z)>? _treeProofCandidates;
    private int _treeProofCandidateIndex;
    private (int X, int Y, int Z) _treeA, _treeB;
    private bool _treeBFound;
    private int _treeApproachX, _treeApproachZ;           // the Hero strikes from this side (unit axis)
    private int _treeProofFallSerialA;
    private int _treeProofScanBases;                     // natural wood bases (any trunk) found by the last search
    private Vector3 _treeProofViewEye, _treeProofViewTarget;

    private void ProcessTreeFallProofCapture()
    {
        const int done = 99;
        if (_cameraController == null || _treeProofStep >= done) return;

        if (_treeProofStep < 0)
        {
            if (_hudCanvas != null) _hudCanvas.Visible = false;
            _commandChat.Visible = false;
            if (_beaconManager != null) _beaconManager.BeaconsVisible = false;
            if (_heroArm != null) _heroArm.Visible = false;
            if (_cameraController.Mode != CameraMode.HeroFirstPerson) _cameraController.Mode = CameraMode.HeroFirstPerson;
            GameManager.IsCreativeMode = false; // real strikes, not the creative instant fracture
            _activeHotbarSlot = 4;              // the broad battleaxe
            _treeProofStep = 0;
            return;
        }

        ulong now = Time.GetTicksMsec();
        if (_treeProofStep == 0)
        {
            if (_treeProofWaitStartMs == 0) _treeProofWaitStartMs = now;
            bool timedOut = now - _treeProofWaitStartMs > TreeProofStreamTimeoutMs;
            if (!timedOut && (_pendingChunkLoadCount > 0 || _needsRemesh || _loadedChunkCount != _treeProofLastLoadedChunks))
            {
                _treeProofLastLoadedChunks = _loadedChunkCount;
                _treeProofStableFrames = 0;
                return;
            }
            if (!timedOut && ++_treeProofStableFrames < TreeProofStableFrames) return;
            if (timedOut) GD.Print($"[TreeProof] Chunk streaming did not settle in {TreeProofStreamTimeoutMs / 1000} s. The proof goes on.");
            _treeProofStep = 1;
        }

        if (_treeProofStep != 3 && _treeProofStep != 5 && _treeProofViewEye != _treeProofViewTarget) _cameraController.SetExplicitCameraView(_treeProofViewEye, _treeProofViewTarget);
        if (Engine.GetFramesDrawn() < _treeProofNextFrame) return;

        switch (_treeProofStep)
        {
            case 1: // find the trees
            {
                SVector3 hero;
                lock (_heroInputLock) hero = _heroKinematicBody.Position;
                ulong scanStart = Time.GetTicksMsec();
                bool foundA = FindProofTree(hero, (int.MinValue, 0, 0), out _treeA, out _treeApproachX, out _treeApproachZ);
                GD.Print($"[TreeProof] Tree search: {_treeProofScanBases} trunk bases at least 3 cells tall within {TreeProofSearchRadius} cells of {hero}, {Time.GetTicksMsec() - scanStart} ms.");
                if (!foundA)
                {
                    // No tree in the streamed area: go to the next of the nearest tree columns that the seed scatter rule predicts.
                    if (_treeProofCandidates == null) _treeProofCandidates = PredictWoodyTreeColumns(hero);
                    if (_treeProofCandidateIndex >= _treeProofCandidates.Count)
                    {
                        FailTreeProof($"no small tree with a free side near the Hero or at {_treeProofCandidates.Count} predicted tree columns");
                        break;
                    }
                    var (cx, cz) = _treeProofCandidates[_treeProofCandidateIndex++];
                    int surface = _stratigraphy.GetSurfaceElevation(cx + 3, cz);
                    GD.Print($"[TreeProof] Teleport to predicted tree column {_treeProofCandidateIndex} of {_treeProofCandidates.Count}: ({cx}, {_stratigraphy.GetSurfaceElevation(cx, cz)}, {cz}), {MathF.Sqrt(((cx - hero.X) * (cx - hero.X)) + ((cz - hero.Z) * (cz - hero.Z))):F0} m away.");
                    TeleportHero(new Vector3(cx + 3.5f, surface + 1.6f, cz + 0.5f));
                    _treeProofWaitStartMs = 0;
                    _treeProofStableFrames = 0;
                    _treeProofStep = 0;
                    break;
                }
                _treeBFound = FindProofTree(new SVector3(_treeA.X, _treeA.Y, _treeA.Z), _treeA, out _treeB, out _, out _);
                CountTreeProof(true, $"tree A: trunk base ({_treeA.X}, {_treeA.Y}, {_treeA.Z}) {_voxelWorld.GetVoxel(_treeA.X, _treeA.Y, _treeA.Z).Material}, {TrunkHeight(_treeA)} cells tall, struck from ({_treeApproachX}, {_treeApproachZ}); tree B: {(_treeBFound ? $"({_treeB.X}, {_treeB.Y}, {_treeB.Z})" : "none")}");
                // The Hero stands one cell from the trunk on the strike side.
                TeleportHero(new Vector3(_treeA.X + 0.5f + (1.0f * _treeApproachX), _treeA.Y + 0.05f, _treeA.Z + 0.5f + (1.0f * _treeApproachZ)));
                SetTreeProofSideView(_treeA, 9f, 3f);
                _treeProofNextFrame = Engine.GetFramesDrawn() + TreeProofSettleFrames * 2;
                _treeProofStep = 2;
                break;
            }
            case 2:
                SaveTreeProofScreenshot("1_tree_before.png");
                _treeProofWaitStartMs = now;
                _treeProofStep = 3;
                break;
            case 3: // gouge strikes
                if (StrikeProofTree()) break;
                if (_treeProofStrikes < TreeProofGougeStrikes) break;
                _treeProofStep = 4;
                _treeProofNextFrame = Engine.GetFramesDrawn() + TreeProofSettleFrames; // the worker applies the last chops
                break;
            case 4:
            {
                bool chopped = _publishedTreeChop.TryRead(out TreeChopOutcome chop);
                bool holds = chopped && chop.Section.State == TreeSectionState.Holds && _treeFellProofEvents.IsEmpty;
                CountTreeProof(holds, $"small gouge holds after {_treeProofStrikes} strikes ({_treeChopCount} chops applied): section {chop.Section.State}, tension {chop.Section.TensionStressPa / 1e6f:F1} of {chop.Section.TensileFracturePa / 1e6f:F0} MPa, compression {chop.Section.CompressionStressPa / 1e6f:F1} of {chop.Section.CompressiveFracturePa / 1e6f:F0} MPa, {chop.Section.BodyMassKg:F0} kg above, last cut {chop.MicroVoxelsCut} micro-voxels");
                bool carved = _microBrickPool.TryGetBrick(_treeA.X, _treeA.Y, _treeA.Z, out var brick, out _);
                CountTreeProof(carved && brick.PopCount() < TreeChopEngine.SubVoxelsPerCell, $"gouge in the struck cell: {(carved ? brick.PopCount() : TreeChopEngine.SubVoxelsPerCell)} of {TreeChopEngine.SubVoxelsPerCell} micro-voxels left, MicroCarved flag {_voxelWorld.GetVoxel(_treeA.X, _treeA.Y, _treeA.Z).IsMicroCarved}");
                // Close view of the notch, from the strike side and a little to one side.
                var face = new Vector3(_treeA.X + 0.5f + (0.5f * _treeApproachX), _treeA.Y + 0.4f, _treeA.Z + 0.5f + (0.5f * _treeApproachZ));
                var side = new Vector3(-_treeApproachZ, 0f, _treeApproachX);
                _treeProofViewEye = face + new Vector3(_treeApproachX * 1.6f, 0.9f, _treeApproachZ * 1.6f) + (side * 1.2f);
                _treeProofViewTarget = face;
                _treeProofNextFrame = Engine.GetFramesDrawn() + TreeProofSettleFrames;
                _treeProofStep = 5;
                _cameraController.SetExplicitCameraView(_treeProofViewEye, _treeProofViewTarget);
                break;
            }
            case 5:
                if (_treeProofStrikes == TreeProofGougeStrikes)
                {
                    SaveTreeProofScreenshot("2_gouge_close.png");
                    _treeProofStrikes++; // the shot is taken once
                    _treeProofWaitStartMs = now;
                }
                // Chop on until the tree falls.
                if (_treeFellProofEvents.TryPeek(out TreeFellEvent start) && !start.Landed)
                {
                    _treeFellProofEvents.TryDequeue(out _);
                    _treeProofFallSerialA = start.Serial;
                    var cut = new SVector3(_treeApproachX, 0f, _treeApproachZ);
                    float along = SVector3.Dot(start.Direction, cut);
                    CountTreeProof(along > 0.7f, $"tree falls to the gouge side after {_treeProofStrikes - 1} strikes: direction ({start.Direction.X:F2}, {start.Direction.Z:F2}), gouge side ({_treeApproachX}, {_treeApproachZ}), dot {along:F2}; {start.BodyVoxels} voxels, {start.MassKg:F0} kg, hinge {start.Pivot}");
                    PourTreeProofWater();
                    // The Hero steps out of the fall line; the camera watches from the side.
                    var sideStep = new SVector3(-_treeApproachZ, 0f, _treeApproachX) * 5f;
                    TeleportHero(new Vector3(_treeA.X + 0.5f + sideStep.X, _treeA.Y + 0.05f, _treeA.Z + 0.5f + sideStep.Z));
                    SetTreeProofSideView(_treeA, 12f, 4f, along: 3f);
                    _treeProofWaitStartMs = now;
                    _treeProofStep = 6;
                    break;
                }
                if (_treeProofStrikes > TreeProofMaxStrikes || now - _treeProofWaitStartMs > TreeProofStepTimeoutMs)
                {
                    _publishedTreeChop.TryRead(out TreeChopOutcome last);
                    CountTreeProof(false, $"the tree did not fall after {_treeProofStrikes} strikes: section {last.Section.State}, tension {last.Section.TensionStressPa / 1e6f:F1} of {last.Section.TensileFracturePa / 1e6f:F0} MPa");
                    _treeProofStep = 9;
                    break;
                }
                StrikeProofTree();
                break;
            case 6: // the fall picture: when the tree has turned about 35 degrees
            {
                bool turned = _publishedTreeFallPose.TryRead(out TreeFallPose pose) && pose.Active && FallAngle(pose.Orientation) > 0.6f;
                bool landedAlready = _treeFellProofEvents.TryPeek(out TreeFellEvent e) && e.Landed;
                if (!turned && !landedAlready && now - _treeProofWaitStartMs < 10000) break;
                SaveTreeProofScreenshot("3_tree_falling.png");
                GD.Print($"[TreeProof] Fall picture at {FallAngle(pose.Orientation) * 180f / MathF.PI:F0} degrees (landed already: {landedAlready}).");
                _treeProofWaitStartMs = now;
                _treeProofStep = 7;
                break;
            }
            case 7: // the landing
            {
                if (!_treeFellProofEvents.TryDequeue(out TreeFellEvent land))
                {
                    if (now - _treeProofWaitStartMs < 30000) break;
                    CountTreeProof(false, "the tree did not land in 30 s");
                    _treeProofStep = 9;
                    break;
                }
                if (!land.Landed) break;
                // The start event carries the start mass; the landing event carries the placed mass.
                CountTreeProof(land.UnplacedMassKg == 0f, $"landed after {land.FallSeconds:F2} s as {land.LandedVoxels} voxels and {land.PiledMicroVoxels} micro-voxels in piles; placed {land.MassKg:F1} kg, unplaced {land.UnplacedMassKg:F1} kg");
                CountTreeProof(land.FluidCellsEntered > 0 && land.FluidNotMovedM3 == 0f, $"water: {land.FluidCellsEntered} water cells entered, {land.FluidMovedM3:F2} m3 moved to free cells, {land.FluidNotMovedM3:F2} m3 not moved, splash {land.SplashEnergyJoules:F0} J at {land.SplashPoint}");
                CountTreeProof(!land.HeroHit, "the Hero stood out of the fall line and was not hit");
                _treeProofNextFrame = Engine.GetFramesDrawn() + 6; // the splash is in the air
                _treeProofStep = 8;
                break;
            }
            case 8:
                SaveTreeProofScreenshot("4_landed_in_water_splash.png");
                SetTreeProofSideView(_treeA, 10f, 7f, along: 3f);
                _treeProofNextFrame = Engine.GetFramesDrawn() + TreeProofSettleFrames * 3; // the remesh shows the logs and piles
                _treeProofStep = 9;
                break;
            case 9:
                SaveTreeProofScreenshot("5_logs_and_chip_piles.png");
                if (!_treeBFound)
                {
                    CountTreeProof(false, "crab push: no second small tree near tree A");
                    _treeProofStep = 20;
                    break;
                }
                HandleChatCommand("/crab");
                _treeProofWaitStartMs = now;
                _treeProofStep = 10;
                break;
            case 10: // the crab walks to a point past tree B
            {
                if (_crabLatestPose.Tick == 0)
                {
                    if (now - _treeProofWaitStartMs < 30000) break;
                    CountTreeProof(false, "crab push: the crab did not spawn");
                    _treeProofStep = 20;
                    break;
                }
                SVector3 body = _crabLatestPose.BodyCenter;
                var toTree = new SVector3(_treeB.X + 0.5f - body.X, 0f, _treeB.Z + 0.5f - body.Z);
                SVector3 past = new SVector3(_treeB.X + 0.5f, 0f, _treeB.Z + 0.5f) + (SVector3.Normalize(toTree) * 12f);
                HandleChatCommand(FormattableString.Invariant($"/crab goto {past.X:F1} {past.Z:F1}"));
                GD.Print($"[TreeProof] Crab at {body}, {toTree.Length():F0} m from tree B; goal {past}.");
                _treeProofWaitStartMs = now;
                _treeProofStep = 11;
                break;
            }
            case 11:
            {
                SVector3 body = _crabLatestPose.BodyCenter;
                var eye = new SVector3(_treeB.X + 0.5f, _treeB.Y + 10f, _treeB.Z + 0.5f) + (SVector3.Normalize(new SVector3(_treeB.X - body.X, 0f, _treeB.Z - body.Z) + new SVector3(0.001f, 0f, 0f)) * 26f);
                _treeProofViewEye = new Vector3(eye.X, eye.Y, eye.Z);
                _treeProofViewTarget = new Vector3(_treeB.X + 0.5f, _treeB.Y + 3f, _treeB.Z + 0.5f);
                if (_treeFellProofEvents.TryDequeue(out TreeFellEvent push))
                {
                    if (push.Landed) break;
                    float d = MathF.Sqrt(((push.Pivot.X - _treeB.X - 0.5f) * (push.Pivot.X - _treeB.X - 0.5f)) + ((push.Pivot.Z - _treeB.Z - 0.5f) * (push.Pivot.Z - _treeB.Z - 0.5f)));
                    CountTreeProof(d < 3f, $"crab push breaks a small tree: fall {push.Serial}, {push.MassKg:F0} kg, hinge {push.Pivot} ({d:F1} m from tree B), direction ({push.Direction.X:F2}, {push.Direction.Z:F2}). {CrabStatusLine()}");
                    _treeProofWaitStartMs = now;
                    _treeProofStep = 12;
                    break;
                }
                if (now - _treeProofWaitStartMs < TreeProofStepTimeoutMs) break;
                CountTreeProof(false, $"crab push: no tree fell in {TreeProofStepTimeoutMs / 1000} s. {CrabStatusLine()}");
                _treeProofStep = 20;
                break;
            }
            case 12:
            {
                bool turned = _publishedTreeFallPose.TryRead(out TreeFallPose pose) && pose.Serial == _treeProofFallSerialA + 1 && (!pose.Active || FallAngle(pose.Orientation) > 0.6f); // the crab fall is the next serial
                if (!turned && now - _treeProofWaitStartMs < 10000) break;
                SaveTreeProofScreenshot("6_crab_pushes_tree.png");
                GD.Print($"[TreeProof] Crab push picture: fall {pose.Serial}, active {pose.Active}, {FallAngle(pose.Orientation) * 180f / MathF.PI:F0} degrees.");
                _treeProofStep = 20;
                break;
            }
            case 20:
                FinishTreeProof();
                break;
        }
    }

    /// <summary>One real Hero strike at the notch height on the strike face of tree A. Returns true while it waits.</summary>
    private bool StrikeProofTree()
    {
        if (Engine.GetFramesDrawn() < _treeProofNextFrame) return true;
        _treeProofNextFrame = Engine.GetFramesDrawn() + TreeProofStrikeFrames;
        SVector3 feet;
        lock (_heroInputLock) feet = _heroKinematicBody.Position;
        var eye = new Vector3(feet.X, feet.Y + CameraController.PlayerEyeHeight, feet.Z);
        var face = new Vector3(_treeA.X + 0.5f + (0.5f * _treeApproachX), _treeA.Y + 0.4f, _treeA.Z + 0.5f + (0.5f * _treeApproachZ));
        _cameraController.SetExplicitCameraView(eye, face);
        TryDeliverHeroMiningStrike();
        _treeProofStrikes++;
        return false;
    }

    /// <summary>
    /// The nearest small tree to <paramref name="from"/> (not <paramref name="exclude"/>): natural wood on a non-tree solid,
    /// a 1 x 1 trunk at least 3 cells tall, with a side where the Hero can stand (2 free cells of head room on solid ground).
    /// </summary>
    private bool FindProofTree(SVector3 from, (int X, int Y, int Z) exclude, out (int X, int Y, int Z) tree, out int sideX, out int sideZ)
    {
        tree = default;
        sideX = sideZ = 0;
        _treeProofScanBases = 0;
        int fx = (int)MathF.Floor(from.X), fz = (int)MathF.Floor(from.Z);
        float best = float.MaxValue;
        for (int x = fx - TreeProofSearchRadius; x <= fx + TreeProofSearchRadius; x++)
            for (int z = fz - TreeProofSearchRadius; z <= fz + TreeProofSearchRadius; z++)
            {
                int surface = _stratigraphy.GetSurfaceElevation(x, z);
                for (int y = surface - 2; y <= surface + 3; y++)
                {
                    CoreVoxel v = _voxelWorld.GetVoxel(x, y, z);
                    if (!TreeChopEngine.IsNaturalWood(in v)) continue;
                    CoreVoxel below = _voxelWorld.GetVoxel(x, y - 1, z);
                    if (!below.IsSolid || TreeChopEngine.IsNaturalTree(in below)) continue;
                    if ((x, y, z) == exclude) continue;
                    if (TrunkHeight((x, y, z)) < 3) continue;
                    bool thin = !TreeChopEngine.IsNaturalWood(_voxelWorld.GetVoxel(x + 1, y, z)) && !TreeChopEngine.IsNaturalWood(_voxelWorld.GetVoxel(x - 1, y, z))
                        && !TreeChopEngine.IsNaturalWood(_voxelWorld.GetVoxel(x, y, z + 1)) && !TreeChopEngine.IsNaturalWood(_voxelWorld.GetVoxel(x, y, z - 1));
                    _treeProofScanBases++;
                    if (!thin) continue;
                    float d = ((x - from.X) * (x - from.X)) + ((z - from.Z) * (z - from.Z));
                    if (d >= best) continue;
                    for (int s = 0; s < 4; s++)
                    {
                        int sx = s switch { 0 => 1, 1 => -1, _ => 0 };
                        int sz = s switch { 2 => 1, 3 => -1, _ => 0 };
                        bool stand = _voxelWorld.GetVoxel(x + sx, y - 1, z + sz).IsSolid
                            && !_voxelWorld.GetVoxel(x + sx, y, z + sz).IsSolid && !_voxelWorld.GetVoxel(x + sx, y + 1, z + sz).IsSolid
                            && !_voxelWorld.GetVoxel(x + (2 * sx), y, z + (2 * sz)).IsSolid && !_voxelWorld.GetVoxel(x + (2 * sx), y + 1, z + (2 * sz)).IsSolid;
                        if (!stand) continue;
                        best = d;
                        tree = (x, y, z);
                        sideX = sx;
                        sideZ = sz;
                        break;
                    }
                }
            }
        return best < float.MaxValue;
    }

    /// <summary>
    /// The nearest surface columns (up to <see cref="TreeProofCandidates"/>) where the seed scatter rule grows a tree of a
    /// species with a wood trunk. The species check grows the tree once in a scratch world.
    /// </summary>
    private System.Collections.Generic.List<(int X, int Z)> PredictWoodyTreeColumns(SVector3 hero)
    {
        ulong start = Time.GetTicksMsec();
        var woody = new System.Collections.Generic.Dictionary<UniversalTreeSpeciesId, bool>();
        var found = new System.Collections.Generic.List<(float D, int X, int Z)>();
        int hcx = (int)MathF.Floor(hero.X / Chimera.Core.Voxels.VoxelChunk.SizeX), hcz = (int)MathF.Floor(hero.Z / Chimera.Core.Voxels.VoxelChunk.SizeZ);
        int columns = 0;
        for (int cx = hcx - TreeProofCandidateChunks; cx <= hcx + TreeProofCandidateChunks; cx++)
            for (int cz = hcz - TreeProofCandidateChunks; cz <= hcz + TreeProofCandidateChunks; cz++)
            {
                int x = (cx * Chimera.Core.Voxels.VoxelChunk.SizeX) + 8, z = (cz * Chimera.Core.Voxels.VoxelChunk.SizeZ) + 8;
                int surface = _stratigraphy.GetSurfaceElevation(x, z);
                var biome = Chimera.Core.Macro.Biomes.ContinuousBiomeBlender.GetBiomeAt(_config.Seed, x, z);
                columns++;
                if (!ProceduralTreeGrowthEngine.IsBiomeTreeColumn(_config.Seed, x, surface, z, biome)) continue;
                var species = ProceduralTreeGrowthEngine.GetTreeSpeciesForBiome(biome);
                if (!woody.TryGetValue(species, out bool isWoody))
                {
                    var scratch = new Chimera.Core.Voxels.VoxelWorld();
                    scratch.SetVoxel(0, 60, 0, CoreVoxel.CreateSolid(MaterialId.RockGranite));
                    ProceduralTreeGrowthEngine.GenerateTree(scratch, 0, 61, 0, species, TreeGrowthStage.Mature, (int)_config.Seed);
                    isWoody = TreeChopEngine.IsNaturalWood(scratch.GetVoxel(0, 61, 0)) && TreeChopEngine.IsNaturalWood(scratch.GetVoxel(0, 63, 0));
                    woody[species] = isWoody;
                }
                if (isWoody) found.Add((((x - hero.X) * (x - hero.X)) + ((z - hero.Z) * (z - hero.Z)), x, z));
            }
        found.Sort((a, b) => a.D.CompareTo(b.D));
        var result = new System.Collections.Generic.List<(int X, int Z)>();
        for (int i = 0; i < found.Count && i < TreeProofCandidates; i++) result.Add((found[i].X, found[i].Z));
        GD.Print($"[TreeProof] Seed scatter search: {columns} chunk columns within {TreeProofCandidateChunks} chunks, {found.Count} wood-trunk tree columns, {woody.Count} species checked, {Time.GetTicksMsec() - start} ms.");
        return result;
    }

    private int TrunkHeight((int X, int Y, int Z) b)
    {
        int h = 0;
        while (h < 256 && TreeChopEngine.IsNaturalWood(_voxelWorld.GetVoxel(b.X, b.Y + h, b.Z))) h++;
        return h;
    }

    /// <summary>Set-up: a strip of water on the ground of the fall line (air cells only), written by the worker.</summary>
    private void PourTreeProofWater()
    {
        int poured = 0;
        for (int k = 2; k < 2 + TreeProofWaterLength; k++)
            for (int lateral = -1; lateral <= 1; lateral++)
            {
                int x = _treeA.X + (k * _treeApproachX) + (lateral * -_treeApproachZ);
                int z = _treeA.Z + (k * _treeApproachZ) + (lateral * _treeApproachX);
                int y = _stratigraphy.GetSurfaceElevation(x, z) + 1;
                for (int probe = 0; probe < 4 && !_voxelWorld.GetVoxel(x, y - 1, z).IsSolid; probe++) y--;
                CoreVoxel cell = _voxelWorld.GetVoxel(x, y, z);
                if (!cell.IsAir) continue;
                EnqueueExactVoxelWrite(x, y, z, cell, CoreVoxel.CreateFluid(MaterialId.LiquidWater, fluidVolume: 255));
                poured++;
            }
        GD.Print($"[TreeProof] Set-up: poured {poured} full water cells on the fall line (cells 2 to {1 + TreeProofWaterLength} from the trunk, 3 wide).");
    }

    /// <summary>A view from the side of the fall line of a tree, <paramref name="distance"/> away and <paramref name="height"/> up.</summary>
    private void SetTreeProofSideView((int X, int Y, int Z) t, float distance, float height, float along = 0f)
    {
        var side = new Vector3(-_treeApproachZ, 0f, _treeApproachX);
        var fall = new Vector3(_treeApproachX, 0f, _treeApproachZ);
        var target = new Vector3(t.X + 0.5f, t.Y + 2f, t.Z + 0.5f) + (fall * along);
        _treeProofViewEye = target + (side * distance) + new Vector3(0f, height, 0f) - (fall * 2f);
        _treeProofViewTarget = target;
        _cameraController.SetExplicitCameraView(_treeProofViewEye, _treeProofViewTarget);
    }

    private static float FallAngle(System.Numerics.Quaternion q) => 2f * MathF.Acos(Math.Clamp(MathF.Abs(q.W), 0f, 1f));

    private void CountTreeProof(bool pass, string detail)
    {
        if (pass) _treeProofPass++;
        else _treeProofFail++;
        GD.Print($"[TreeProof] {(pass ? "PASS" : "FAIL")}: {detail}");
    }

    private void FailTreeProof(string reason)
    {
        CountTreeProof(false, reason);
        FinishTreeProof();
    }

    private void FinishTreeProof()
    {
        _treeProofStep = 99;
        SafeQuitAutomatedCapture($"[TreeProof] SUMMARY {(_treeProofFail == 0 ? "PASS" : "FAIL")}: {_treeProofPass} passed, {_treeProofFail} failed. Quitting.");
    }

    private void SaveTreeProofScreenshot(string fileName)
    {
        var img = GetViewport()?.GetTexture()?.GetImage();
        if (img == null || img.IsEmpty())
        {
            GD.PrintErr($"[TreeProof] No viewport image for {fileName}.");
            return;
        }
        string targetDir = ResolveProofOutputDirectory("59_tree_felling");
        System.IO.Directory.CreateDirectory(targetDir);
        string targetFile = System.IO.Path.Combine(targetDir, fileName);
        Error result = img.SavePng(targetFile);
        GD.Print($"[TreeProof] Screenshot {targetFile}: {result}");
    }
}
