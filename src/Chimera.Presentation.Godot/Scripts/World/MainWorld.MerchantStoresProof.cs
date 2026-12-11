using System;
using Godot;
using Chimera.Core.Macro.Economy;
using Chimera.Presentation.Godot.Camera;

namespace Chimera.Presentation.Godot.World;

/// <summary>
/// Proof capture for the merchant stores: <c>--capture-voxel-stores-proof</c>. It finds a store from the economy state (a
/// store whose merchant can pay for more land), goes to its door, counts the store's voxels in the real VoxelWorld against
/// the plan, checks the door and the headroom on the way to the counter, buys one item at the counter inside, then makes the
/// merchant buy its next plot and waits until the store has grown in the world. Each step logs PASS or FAIL with numbers;
/// each wait has a time limit. Pictures go to TESTS/proofs/66_voxel_stores/.
/// </summary>
public partial class MainWorld
{
    private const int StoreProofSettleFrames = 30;           // drawn frames between two steps, and before a picture
    private const int StoreProofStableFrames = 120;          // frames with a constant chunk count before a step goes on
    private const ulong StoreProofStreamTimeoutMs = 120000;  // real time for the chunk streaming to settle
    private const ulong StoreProofStepTimeoutMs = 30000;     // real time for one trade
    private const ulong StoreProofGrowthTimeoutMs = 120000;  // real time for the merchant to build the new storey
    private const double StoreProofFrameBudgetMs = 2.0;      // the frame budget of one sub-simulation

    private bool _autoCaptureVoxelStoresProof;
    private int _storeProofStep = -1;
    private int _storeProofNextDrawnFrame;
    private int _storeProofStableFrames;
    private int _storeProofLastLoadedChunks = -1;
    private ulong _storeProofWaitStartMs;
    private int _storeProofStore = -1;
    private int _storeProofFloorsBefore;
    private int _storeProofSolidsBefore;
    private int _storeProofTradesBefore;
    private int _storeProofBackpackBefore;
    private MarketGood _storeProofGood;
    private bool _storeProofMidPicture;
    private int _storeProofPass;
    private int _storeProofFail;

    private void ProcessVoxelStoresProofCapture()
    {
        const int done = 9;
        if (_cameraController == null || _storeProofStep >= done) return;
        ulong now = Time.GetTicksMsec();

        if (_storeProofStep < 0)
        {
            if (_hudCanvas != null) _hudCanvas.Visible = false;
            if (_commandChat != null) _commandChat.Visible = false; // the pictures show the store; the log has the chat lines
            if (_beaconManager != null) _beaconManager.BeaconsVisible = false;
            if (_cameraController.Mode != CameraMode.HeroFirstPerson) _cameraController.Mode = CameraMode.HeroFirstPerson;
            _storeProofStep = 0;
            return;
        }

        // Streaming wait after each travel.
        if (_storeProofStep is 1 or 6)
        {
            bool timedOut = now - _storeProofWaitStartMs > StoreProofStreamTimeoutMs;
            if (!timedOut && (_pendingChunkLoadCount > 0 || _needsRemesh || _loadedChunkCount != _storeProofLastLoadedChunks))
            {
                _storeProofLastLoadedChunks = _loadedChunkCount;
                _storeProofStableFrames = 0;
                return;
            }
            if (!timedOut && ++_storeProofStableFrames < StoreProofStableFrames) return;
            if (timedOut) GD.Print($"[Chimera.StoreProof] Chunk streaming did not settle in {StoreProofStreamTimeoutMs / 1000} s. The proof goes on.");
        }

        if (Engine.GetFramesDrawn() < _storeProofNextDrawnFrame) return;
        _storeProofNextDrawnFrame = Engine.GetFramesDrawn() + StoreProofSettleFrames;

        switch (_storeProofStep)
        {
            case 0:
            {
                string found = FindStoreProofStore();
                StoreProofResult("store_found_in_economy", _storeProofStore >= 0, found);
                if (_storeProofStore < 0) { _storeProofStep = 8; break; }
                HandleChatCommand("/market stores");
                HandleChatCommand($"/market store {_storeProofStore}");
                StartStoreProofStreamWait(now);
                _storeProofStep = 1;
                break;
            }
            case 1:
            {
                var (pass, detail) = CountStoreProofVoxels(out _);
                StoreProofResult("store_voxels_match_plan", pass, detail);
                LookAtStoreProofStore(distance: 13f, height: 6f);
                _storeProofStep = 2;
                break;
            }
            case 2:
            {
                SaveStoreProofScreenshot("01_store_outside.png");
                var (pass, detail) = CheckStoreProofDoorAndHeadroom();
                StoreProofResult("door_and_headroom", pass, detail);
                // Walk in: the Hero stands just inside the door and faces the counter and the goods shelf.
                _cameraController.IsCameraLocked = false;
                Vector3 inside;
                float yaw;
                lock (_economyLock)
                {
                    var p = _merchantStores!.Plan(_storeProofStore);
                    inside = new Vector3(p.DoorX - p.DoorOutX + 0.5f, p.FloorY + 1.05f, p.DoorZ - p.DoorOutZ + 0.5f);
                    yaw = Mathf.Atan2(p.DoorOutX, p.DoorOutZ); // the camera looks along -Z turned by yaw: away from the door
                    _storeProofGood = StoreProofGoodToBuy();
                }
                TeleportHero(inside);
                _cameraController.SetHeroOrientation(yaw, -0.12f);
                _storeProofWaitStartMs = now;
                _storeProofStep = 3;
                break;
            }
            case 3:
            {
                int here = MarketWithinReach();
                int storeMarket, underHero;
                lock (_economyLock)
                {
                    storeMarket = _merchantStores!.MarketOf(_storeProofStore);
                    underHero = StoreUnderHeroLocked();
                }
                if (underHero != _storeProofStore && now - _storeProofWaitStartMs < StoreProofStepTimeoutMs) break; // the teleport lands
                GD.Print($"[Chimera.StoreProof] Inside store {underHero} (wanted {_storeProofStore}); trade market {here} ({MarketName(here)}), store market {storeMarket}; the Hero buys {_storeProofGood}.");
                _storeProofTradesBefore = _marketTradesDone;
                _storeProofBackpackBefore = CountBackpackArchetype(MarketGoods.ArchetypeOf(_storeProofGood));
                HandleChatCommand($"/market buy {_storeProofGood} 1");
                _storeProofWaitStartMs = now;
                _storeProofStep = 4;
                break;
            }
            case 4:
            {
                int have = CountBackpackArchetype(MarketGoods.ArchetypeOf(_storeProofGood));
                bool traded = _marketTradesDone > _storeProofTradesBefore && have > _storeProofBackpackBefore;
                if (!traded && now - _storeProofWaitStartMs < StoreProofStepTimeoutMs) break;
                int underHero;
                lock (_economyLock) underHero = StoreUnderHeroLocked();
                var t = _lastMarketTrade;
                StoreProofResult("trade_inside_store", traded && t.Units == 1 && underHero == _storeProofStore,
                    $"inside store {underHero}: bought {t.Units} {_storeProofGood} at {MarketName(MarketWithinReach())}, price {t.Before:F1} -> {t.After:F1}; backpack {_storeProofBackpackBefore} -> {have}; Hero coin {HeroCoin():F1}");
                SaveStoreProofScreenshot("02_store_inside.png");
                // Out again, to watch the growth from the front.
                HandleChatCommand($"/market store {_storeProofStore}");
                lock (_economyLock)
                {
                    _storeProofFloorsBefore = _merchantStores!.Plan(_storeProofStore).Floors;
                    _storeProofSolidsBefore = _merchantStores.CountInWorld(_voxelWorld, _storeProofStore).Solids;
                }
                HandleChatCommand($"/market expand {_storeProofStore}");
                GD.Print($"[Chimera.StoreProof] Chat reply: {_commandChat?.RecentLogText(1)}");
                LookAtStoreProofStore(distance: 16f, height: 9f);
                _storeProofWaitStartMs = now;
                _storeProofStep = 5;
                break;
            }
            case 5:
            {
                int floors, total, built;
                bool building;
                lock (_economyLock)
                {
                    var p = _merchantStores!.Plan(_storeProofStore);
                    floors = p.Floors;
                    total = p.Count;
                    building = _merchantStores.IsUnderConstruction(_storeProofStore);
                    built = _merchantStores.CountInWorld(_voxelWorld, _storeProofStore).Solids;
                }
                if (building && !_storeProofMidPicture && built > _storeProofSolidsBefore)
                {
                    _storeProofMidPicture = true;
                    SaveStoreProofScreenshot("03_store_growing.png");
                    GD.Print($"[Chimera.StoreProof] Growing: {built} solid voxels in the world (was {_storeProofSolidsBefore}).");
                }
                bool grown = floors > _storeProofFloorsBefore && !building;
                if (!grown && now - _storeProofWaitStartMs < StoreProofGrowthTimeoutMs) break;
                GD.Print($"[Chimera.StoreProof] Growth done after {(now - _storeProofWaitStartMs) / 1000.0:F1} s: floors {_storeProofFloorsBefore} -> {floors}, plan {total} cells, {_storeVoxelsBuiltView} voxels built by merchants so far.");
                StartStoreProofStreamWait(now); // the new storey is meshed before the picture
                _storeProofStep = 6;
                break;
            }
            case 6:
            {
                var (match, detail) = CountStoreProofVoxels(out int solids);
                int floors;
                lock (_economyLock) floors = _merchantStores!.Plan(_storeProofStore).Floors;
                StoreProofResult("expansion_grows_store", match && floors > _storeProofFloorsBefore && solids > _storeProofSolidsBefore,
                    $"floors {_storeProofFloorsBefore} -> {floors}; solid voxels in the world {_storeProofSolidsBefore} -> {solids}; {detail}");
                _storeProofStep = 7;
                break;
            }
            case 7:
                SaveStoreProofScreenshot("04_store_after_growth.png");
                StoreProofResult("frame_budget", _storeStepWorstMs < StoreProofFrameBudgetMs,
                    $"worst worker store step (sync each second, construction each tick) {_storeStepWorstMs:F3} ms of {StoreProofFrameBudgetMs} ms; worst economy step {_economyStepWorstMs:F3} ms");
                _storeProofStep = 8;
                break;
            case 8:
                GD.Print($"[Chimera.StoreProof] Result: {_storeProofPass} PASS, {_storeProofFail} FAIL.");
                _storeProofStep = done;
                SafeQuitAutomatedCapture("[MainWorld] Automated voxel stores proof capture complete. Quitting.");
                break;
        }
    }

    /// <summary>
    /// The good that the Hero buys at the counter: the merchant's own goods first, then any good of the store's market; the
    /// first one with one unit in stock that the Hero's coin pays for (the merchant can have just shipped all its stock).
    /// Main thread, under the economy lock.
    /// </summary>
    private MarketGood StoreProofGoodToBuy()
    {
        var e = _marketWorld!.Economy;
        var owner = e.Merchants[_merchantStores!.MerchantOf(_storeProofStore)];
        int market = _merchantStores.MarketOf(_storeProofStore);
        double coin = _heroCoinAccount >= 0 ? e.AccountCoin(_heroCoinAccount) : 0.0;
        bool Buyable(MarketGood g) => e.Stock(market, g) >= 1f && e.Price(market, g) <= coin;
        if (Buyable(owner.Specialty)) return owner.Specialty;
        if (owner.HasSecondGood && Buyable(owner.SecondGood)) return owner.SecondGood;
        for (int g = 0; g < MarketGoods.Count; g++) if (Buyable((MarketGood)g)) return (MarketGood)g;
        return owner.Specialty; // nothing to buy: the step fails and says so
    }

    private void StartStoreProofStreamWait(ulong now)
    {
        _storeProofWaitStartMs = now;
        _storeProofStableFrames = 0;
        _storeProofLastLoadedChunks = -1;
    }

    /// <summary>The store for the proof: complete, its merchant can pay for one more plot, and it can still grow a storey.</summary>
    private string FindStoreProofStore()
    {
        lock (_economyLock)
        {
            if (_merchantStores == null || _marketWorld == null) return "no economy or no store registry";
            var e = _marketWorld.Economy;
            double need = e.Settings.PlotPrice + (double)e.Settings.MerchantStartCapital;
            var depot = _tradeDepotState.AnchorPosition;
            float best = float.MaxValue;
            for (int i = 0; i < _merchantStores.Capacity; i++)
            {
                if (!_merchantStores.IsActive(i) || _merchantStores.IsUnderConstruction(i)) continue;
                var p = _merchantStores.Plan(i);
                var me = e.Merchants[_merchantStores.MerchantOf(i)];
                if (me.Coin < need || p.Floors >= _merchantStoreSettings.MaxFloors) continue;
                float d = new Vector2(p.DoorX - depot.X, p.DoorZ - depot.Z).Length();
                if (d < best) { best = d; _storeProofStore = i; }
            }
            return _storeProofStore < 0
                ? $"{_merchantStores.Count} stores, none can grow (a merchant needs {need:F0} coin and fewer than {_merchantStoreSettings.MaxFloors} floors)"
                : $"{DescribeStore(e, _merchantStores, _storeProofStore)}; {best:F0} m from the colony depot";
        }
    }

    /// <summary>The store's plan cells in the real VoxelWorld: solids of the right material and air cells that are empty.</summary>
    private (bool Match, string Detail) CountStoreProofVoxels(out int solids)
    {
        lock (_economyLock)
        {
            var p = _merchantStores!.Plan(_storeProofStore);
            var (s, a) = _merchantStores.CountInWorld(_voxelWorld, _storeProofStore);
            solids = s;
            return (s == p.SolidCount && a == p.AirCount, $"{s} of {p.SolidCount} solid voxels and {a} of {p.AirCount} air cells of the plan are in the VoxelWorld ({p.Floors} floor(s))");
        }
    }

    /// <summary>The door (2 m of air over the floor), the porch, and the floor and 2 m of headroom from the door to the counter, read from the world.</summary>
    private (bool Pass, string Detail) CheckStoreProofDoorAndHeadroom()
    {
        lock (_economyLock)
        {
            var p = _merchantStores!.Plan(_storeProofStore);
            int f = p.FloorY;
            bool Air(int x, int y, int z) => _voxelWorld.GetVoxel(x, y, z).IsAir;
            bool Solid(int x, int y, int z) => _voxelWorld.GetVoxel(x, y, z).IsSolid;
            bool door = Solid(p.DoorX, f, p.DoorZ) && Air(p.DoorX, f + 1, p.DoorZ) && Air(p.DoorX, f + 2, p.DoorZ);
            int px = p.DoorX + p.DoorOutX, pz = p.DoorZ + p.DoorOutZ;
            bool porch = Solid(px, f, pz) && Air(px, f + 1, pz) && Air(px, f + 2, pz);
            bool wallBeside = Solid(p.DoorX + p.DoorOutZ, f + 1, p.DoorZ + p.DoorOutX) && Solid(p.DoorX - p.DoorOutZ, f + 1, p.DoorZ - p.DoorOutX);
            int x = p.DoorX, z = p.DoorZ, cells = 0, clear = 0;
            while ((x, z) != (p.CustomerX, p.CustomerZ) && cells < p.PlotSize)
            {
                x -= p.DoorOutX;
                z -= p.DoorOutZ;
                cells++;
                if (Solid(x, f, z) && Air(x, f + 1, z) && Air(x, f + 2, z)) clear++;
            }
            bool counter = Solid(x - p.DoorOutX, f + 1, z - p.DoorOutZ);
            bool pass = door && porch && wallBeside && cells > 0 && clear == cells && counter;
            return (pass, $"door 2 m open {door}, porch step {porch}, walls beside the door {wallBeside}, {clear} of {cells} cells from the door to the counter have a floor and 2 m of headroom, counter {counter}");
        }
    }

    /// <summary>Locks the camera on a view of the store front from the side of the door.</summary>
    private void LookAtStoreProofStore(float distance, float height)
    {
        Vector3 eye, target;
        lock (_economyLock)
        {
            var p = _merchantStores!.Plan(_storeProofStore);
            float half = p.PlotSize * 0.5f;
            target = new Vector3(p.PlotX + half, p.FloorY + 3f, p.PlotZ + half);
            var side = new Vector3(-p.DoorOutZ, 0f, p.DoorOutX);
            eye = new Vector3(p.DoorX + 0.5f, p.FloorY + height, p.DoorZ + 0.5f) + (new Vector3(p.DoorOutX, 0f, p.DoorOutZ) * distance) + (side * (distance * 0.45f));
        }
        _cameraController!.SetExplicitCameraView(eye, target);
    }

    private void StoreProofResult(string step, bool pass, string detail)
    {
        if (pass) _storeProofPass++; else _storeProofFail++;
        GD.Print($"[Chimera.StoreProof] {(pass ? "PASS" : "FAIL")} {step}: {detail}");
    }

    private void SaveStoreProofScreenshot(string fileName)
    {
        var img = GetViewport()?.GetTexture()?.GetImage();
        if (img == null || img.IsEmpty())
        {
            GD.PrintErr($"[Chimera.StoreProof] No viewport image for {fileName}.");
            return;
        }
        string targetDir = ResolveProofOutputDirectory("66_voxel_stores");
        System.IO.Directory.CreateDirectory(targetDir);
        string targetFile = System.IO.Path.Combine(targetDir, fileName);
        Error result = img.SavePng(targetFile);
        GD.Print($"[Chimera.StoreProof] Screenshot {targetFile}: {result}");
    }
}
