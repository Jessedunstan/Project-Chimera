using System;
using Godot;
using Chimera.Core.Macro.Economy;
using Chimera.Core.Macro.Items;
using Chimera.Core.Physics;
using Chimera.Presentation.Godot.Camera;

namespace Chimera.Presentation.Godot.World;

/// <summary>
/// Proof capture for the wandering mage merchant: <c>--capture-mage-merchant-proof</c>. <c>/market mage</c> finds the nearest
/// mage; <c>/teleport</c> takes the Hero to the market where its stones are on sale (where it stays or that it just left; else
/// the proof waits at the market it walks to); it reads the rune stone price,
/// tries <c>/enchant bladder</c> without a stone (refused), buys a rune stone (coin, stock and price), sets it into an air
/// bladder with <c>/enchant bladder</c> and dives: the breath bonus is the slider factor times that of a plain bladder.
/// Each step logs PASS or FAIL; each wait has a time limit.
/// </summary>
public partial class MainWorld
{
    private const int MageProofSettleFrames = 30;           // drawn frames between two steps, and before a picture
    private const int MageProofStableFrames = 120;          // frames with a constant chunk count before a step goes on
    private const ulong MageProofStreamTimeoutMs = 120000;  // real time for the chunk streaming to settle
    private const ulong MageProofStepTimeoutMs = 30000;     // real time for one trade, one enchant or one wait
    private const float MageProofDiveMarginSeconds = 3f;    // the dive lasts this long past the breath of a plain bladder

    private bool _autoCaptureMageMerchantProof;
    private int _mageProofStep = -1;
    private int _mageProofNextDrawnFrame;
    private int _mageProofStableFrames;
    private int _mageProofLastLoadedChunks = -1;
    private ulong _mageProofWaitStartMs;
    private ulong _mageProofWaitLimitMs;
    private int _mageProofMage = -1;
    private int _mageProofMarket = -1;
    private int _mageProofTradesBefore;
    private int _mageProofEnchantsBefore;
    private double _mageProofCoinBefore;
    private float _mageProofPlainMaxBreath;
    private float _mageProofSubmergedSeconds;
    private bool _mageProofDiveAtSea;
    private int _mageProofPass;
    private int _mageProofFail;

    private void ProcessMageMerchantProofCapture()
    {
        const int done = 14;
        if (_cameraController == null || _mageProofStep >= done) return;
        ulong now = Time.GetTicksMsec();

        if (_mageProofStep < 0)
        {
            if (_hudCanvas != null) _hudCanvas.Visible = false;
            if (_beaconManager != null) _beaconManager.BeaconsVisible = false;
            if (_cameraController.Mode != CameraMode.HeroFirstPerson) _cameraController.Mode = CameraMode.HeroFirstPerson;
            StartMageProofStreamWait(now);
            _mageProofStep = 0;
            return;
        }

        // Streaming waits: at the start and after the travel.
        if (_mageProofStep is 0 or 2 or 11)
        {
            bool timedOut = now - _mageProofWaitStartMs > MageProofStreamTimeoutMs;
            if (!timedOut && (_pendingChunkLoadCount > 0 || _needsRemesh || _loadedChunkCount != _mageProofLastLoadedChunks))
            {
                _mageProofLastLoadedChunks = _loadedChunkCount;
                _mageProofStableFrames = 0;
                return;
            }
            if (!timedOut && ++_mageProofStableFrames < MageProofStableFrames) return;
            if (timedOut) GD.Print($"[Chimera.MageProof] Chunk streaming did not settle in {MageProofStreamTimeoutMs / 1000} s. The proof goes on.");
        }

        if (_mageProofStep == 12)
        {
            StepMageProofDive(now);
            return;
        }

        if (Engine.GetFramesDrawn() < _mageProofNextDrawnFrame) return;
        _mageProofNextDrawnFrame = Engine.GetFramesDrawn() + MageProofSettleFrames;

        switch (_mageProofStep)
        {
            case 0:
            {
                HandleChatCommand("/market mage");
                Vector3 target = Vector3.Zero;
                string detail = "no wandering mage lives now";
                double arriveSeconds = 0.0;
                lock (_economyLock)
                {
                    _mageProofMage = NearestMageLocked();
                    if (_mageProofMage >= 0)
                    {
                        var e = _marketWorld!.Economy;
                        var me = e.Merchants[_mageProofMage];
                        _mageProofMarket = MageStoneMarket(e, me);
                        var r = e.Markets[_mageProofMarket];
                        target = new Vector3(r.X + 0.5f, Math.Max(_stratigraphy.GetSurfaceElevation(r.X, r.Z), (int)_config.WaterSeaLevelY) + 1, r.Z + 0.5f); // a voxel centre
                        arriveSeconds = me.Destination == _mageProofMarket ? Math.Max(0.0, ((double)me.ArriveTick - e.LastTick) / 60.0) : 0.0;
                        detail = DescribeMage(e, _mageProofMage);
                    }
                }
                MageProofResult("mage_found", _mageProofMage >= 0, detail);
                if (_mageProofMage < 0)
                {
                    _mageProofStep = 13;
                    break;
                }
                HandleChatCommand($"/teleport {target.X:F1} {target.Y:F1} {target.Z:F1}"); // the existing travel command
                _mageProofWaitLimitMs = MageProofStepTimeoutMs + (ulong)(arriveSeconds * 1000.0);
                StartMageProofStreamWait(now);
                _mageProofStep = 2;
                break;
            }
            case 2:
            {
                int here = MarketWithinReach();
                MageProofResult("travel_to_mage_market", here == _mageProofMarket, $"the Hero stands at {MarketName(here)} (the mage's market is {MarketName(_mageProofMarket)})");
                _mageProofWaitStartMs = now;
                _mageProofStep = 3;
                break;
            }
            case 3:
            {
                bool here, onSale;
                lock (_economyLock)
                {
                    var e = _marketWorld!.Economy;
                    var me = e.Merchants[_mageProofMage];
                    here = me.Active && me.AtMarket == _mageProofMarket; // it stays here, or it just left with its stones on sale here
                    onSale = e.Stock(_mageProofMarket, MarketGood.RuneStone) >= 1f;
                }
                if (!(here && onSale) && now - _mageProofWaitStartMs < _mageProofWaitLimitMs) break; // the mage walks here: wait for it
                string line;
                lock (_economyLock) line = DescribeMage(_marketWorld!.Economy, _mageProofMage);
                HandleChatCommand("/market");
                MageProofResult("mage_stones_on_sale_here", here && onSale, $"{line} Waited {(now - _mageProofWaitStartMs) / 1000.0:F0} s of at most {_mageProofWaitLimitMs / 1000} s.");
                _mageProofStep = 4;
                break;
            }
            case 4:
            {
                SaveMageProofScreenshot("01_mage_at_market_board.png");
                float gear;
                lock (_economyLock) gear = _marketWorld!.Economy.Stock(_mageProofMarket, MarketGood.WaterGear);
                GD.Print($"[Chimera.MageProof] Sea merchant goods here: {gear:F0} water gear in stock at {MarketName(_mageProofMarket)}. Proof kit: one Diver Air Bladder goes into the backpack (the economy proof shows the purchase of a bladder).");
                var bladder = SimItemOwnershipEngine.CreateInstance(SimItemArchetypeId.DiverAirBladder, quality: SimItemQuality.Standard);
                _heroInventoryCommands.EnqueueInsert(0, in bladder);
                _mageProofWaitStartMs = now;
                _mageProofStep = 5;
                break;
            }
            case 5:
            {
                if (CountBackpackArchetype(SimItemArchetypeId.DiverAirBladder) < 1 && now - _mageProofWaitStartMs < MageProofStepTimeoutMs) break;
                HandleChatCommand("/enchant bladder"); // no rune stone yet: refused
                bool refused = _enchantTarget == SimItemArchetypeId.None && CountBackpackArchetype(SimItemArchetypeId.RuneStone) == 0;
                MageProofResult("no_stone_no_enchant", refused, $"/enchant bladder with {CountBackpackArchetype(SimItemArchetypeId.RuneStone)} rune stones and {CountBackpackArchetype(SimItemArchetypeId.DiverAirBladder)} bladder(s) in the backpack: {(refused ? "refused" : "started")}");
                _mageProofStep = 6;
                break;
            }
            case 6:
            {
                float price, stock, ceiling;
                lock (_economyLock)
                {
                    var e = _marketWorld!.Economy;
                    price = e.Price(_mageProofMarket, MarketGood.RuneStone);
                    stock = e.Stock(_mageProofMarket, MarketGood.RuneStone);
                    ceiling = e.PriceCeiling(MarketGood.RuneStone);
                }
                _mageProofCoinBefore = HeroCoin();
                MageProofResult("rune_price_read", stock >= 1f && price < ceiling && price <= _mageProofCoinBefore,
                    $"rune stone at {MarketName(_mageProofMarket)}: price {price:F1} (cost {MarketGoods.UnitCost(MarketGood.RuneStone):F1}, ceiling {ceiling:F1} where no mage sells), stock {stock:F2}; Hero coin {_mageProofCoinBefore:F1}");
                _mageProofTradesBefore = _marketTradesDone;
                HandleChatCommand("/market buy runestone 1");
                _mageProofWaitStartMs = now;
                _mageProofStep = 7;
                break;
            }
            case 7:
            {
                if (_marketTradesDone == _mageProofTradesBefore && now - _mageProofWaitStartMs < MageProofStepTimeoutMs) break;
                var t = _lastMarketTrade;
                double coin = HeroCoin();
                MageProofResult("buy_rune_stone", _marketTradesDone > _mageProofTradesBefore && t.Units == 1 && coin < _mageProofCoinBefore && t.StockAfter < t.StockBefore && t.After > t.Before,
                    $"bought {t.Units} rune stone: Hero coin {_mageProofCoinBefore:F1} -> {coin:F1}, stock {t.StockBefore:F2} -> {t.StockAfter:F2}, price {t.Before:F1} -> {t.After:F1}");
                _mageProofWaitStartMs = now;
                _mageProofStep = 8;
                break;
            }
            case 8:
                if (CountBackpackArchetype(SimItemArchetypeId.RuneStone) < 1 && now - _mageProofWaitStartMs < MageProofStepTimeoutMs) break;
                SaveMageProofScreenshot("02_rune_stone_bought.png");
                _mageProofPlainMaxBreath = _heroSubmersion.MaxBreathSeconds; // one plain bladder in the backpack
                GD.Print($"[Chimera.MageProof] Max breath with the plain bladder: {_mageProofPlainMaxBreath:F1} s (no bladder {FluidSubmersionState.DefaultMaxBreathSeconds:F0} s).");
                _mageProofEnchantsBefore = _enchantsDone;
                HandleChatCommand("/enchant bladder");
                MageProofResult("enchant_started", _enchantTarget == SimItemArchetypeId.DiverAirBladder, $"the Hero holds still for {_runeSettings.EnchantSeconds:F0} s");
                _mageProofWaitStartMs = now;
                _mageProofStep = 9;
                break;
            case 9:
            {
                bool viewDone = CountBackpackArchetype(SimItemArchetypeId.RuneStone) == 0 && !HasPlainItemInView(SimItemArchetypeId.DiverAirBladder);
                bool timedOut = now - _mageProofWaitStartMs > MageProofStepTimeoutMs + (ulong)(_runeSettings.EnchantSeconds * 1000f);
                if ((_enchantsDone == _mageProofEnchantsBefore || !viewDone) && !timedOut) break;
                MageProofResult("enchant_bladder", _enchantsDone > _mageProofEnchantsBefore && _lastEnchantSucceeded && viewDone,
                    $"after {(now - _mageProofWaitStartMs) / 1000.0:F1} s: rune stones {CountBackpackArchetype(SimItemArchetypeId.RuneStone)}, plain bladders {(HasPlainItemInView(SimItemArchetypeId.DiverAirBladder) ? 1 : 0)}, extra breaths {_heroBreathAids:F1}");
                SaveMageProofScreenshot("03_bladder_enchanted.png");
                _mageProofWaitStartMs = now;
                _mageProofStep = 10;
                break;
            }
            case 10:
            {
                // The deep-breath bladder fills in open air first: wait until the Hero has the full breath.
                if (_heroSubmersion.BreathRemainingSeconds < _heroSubmersion.MaxBreathSeconds - 0.01f && now - _mageProofWaitStartMs < MageProofStepTimeoutMs) break;
                GD.Print($"[Chimera.MageProof] Breath before the dive: {_heroSubmersion.BreathRemainingSeconds:F1} of {_heroSubmersion.MaxBreathSeconds:F1} s.");
                if (!TryFindEconomyProofWater(_cameraController.HeroPosition, out Vector3 water))
                {
                    int sea = FindEconomyProofSeaMarket(out Vector3 shore);
                    if (sea < 0 || _mageProofDiveAtSea)
                    {
                        MageProofResult("deep_breath_dive", false, "no water 3 m deep near the mage's market or the nearest coast market");
                        _mageProofStep = 13;
                        break;
                    }
                    _mageProofDiveAtSea = true; // no water here: the Hero goes to the nearest coast market to dive
                    GD.Print($"[Chimera.MageProof] No water near {MarketName(_mageProofMarket)}: the Hero goes to {MarketName(sea)} to dive.");
                    HandleChatCommand($"/teleport {shore.X:F1} {shore.Y + 1f:F1} {shore.Z:F1}");
                    StartMageProofStreamWait(now);
                    _mageProofStep = 11;
                    break;
                }
                TeleportHero(water);
                _cameraController.SetHeroOrientation(0f, 0.1f);
                _mageProofSubmergedSeconds = 0f;
                _mageProofWaitStartMs = now;
                SetEconomyProofDiveKey(true); // the player's dive control (Ctrl)
                GD.Print($"[Chimera.MageProof] The Hero dives at ({water.X:F0}, {water.Y:F0}, {water.Z:F0}).");
                _mageProofStep = 12;
                break;
            }
            case 11:
                _mageProofWaitStartMs = now;
                _mageProofStep = 10; // streaming done at the coast: breath check and dive
                break;
            case 13:
                GD.Print($"[Chimera.MageProof] Result: {_mageProofPass} PASS, {_mageProofFail} FAIL. Worst worker economy step {_economyStepWorstMs:F3} ms.");
                _mageProofStep = done;
                SafeQuitAutomatedCapture("[MainWorld] Automated mage merchant proof capture complete. Quitting.");
                break;
        }
    }

    /// <summary>Each frame of the dive: past the breath of a plain bladder, the Hero must still have air, and the bonus is the slider factor.</summary>
    private void StepMageProofDive(ulong now)
    {
        if (_heroSubmersion.IsSubmerged) _mageProofSubmergedSeconds += (float)GetProcessDeltaTime();
        float goal = _mageProofPlainMaxBreath + MageProofDiveMarginSeconds;
        bool timedOut = now - _mageProofWaitStartMs > MageProofStepTimeoutMs + (ulong)(2000f * goal);
        if (_mageProofSubmergedSeconds < goal && !timedOut) return;
        SetEconomyProofDiveKey(false);
        float max = _heroSubmersion.MaxBreathSeconds, left = _heroSubmersion.BreathRemainingSeconds, plain = FluidSubmersionState.DefaultMaxBreathSeconds;
        float factor = _runeSettings.DeepBreathFactor;
        float bonusRatio = (max - plain) / MathF.Max(0.01f, _mageProofPlainMaxBreath - plain);
        bool pass = !timedOut && left > 0f && Math.Abs(bonusRatio - factor) < 0.01f && _mageProofSubmergedSeconds > _mageProofPlainMaxBreath;
        MageProofResult("deep_breath_dive", pass,
            $"max breath {max:F1} s with the deep-breath bladder, {_mageProofPlainMaxBreath:F1} s with the plain bladder, {plain:F0} s with none: bonus {max - plain:F1} s = {bonusRatio:F2} x the plain bonus (slider factor {factor:F2}); submerged {_mageProofSubmergedSeconds:F1} s, breath left {left:F1} s, drowning {_heroSubmersion.IsDrowning}{(timedOut ? "; the Hero did not stay under water long enough" : "")}");
        SaveMageProofScreenshot("04_deep_breath_dive.png");
        _mageProofStep = 13;
    }

    private void StartMageProofStreamWait(ulong now)
    {
        _mageProofWaitStartMs = now;
        _mageProofStableFrames = 0;
        _mageProofLastLoadedChunks = -1;
    }

    private void MageProofResult(string step, bool pass, string detail)
    {
        if (pass) _mageProofPass++; else _mageProofFail++;
        GD.Print($"[Chimera.MageProof] {(pass ? "PASS" : "FAIL")} {step}: {detail}");
    }

    private void SaveMageProofScreenshot(string fileName)
    {
        var img = GetViewport()?.GetTexture()?.GetImage();
        if (img == null || img.IsEmpty())
        {
            GD.PrintErr($"[Chimera.MageProof] No viewport image for {fileName}.");
            return;
        }
        string targetDir = ResolveProofOutputDirectory("69_mage_merchant");
        System.IO.Directory.CreateDirectory(targetDir);
        string targetFile = System.IO.Path.Combine(targetDir, fileName);
        Error result = img.SavePng(targetFile);
        GD.Print($"[Chimera.MageProof] Screenshot {targetFile}: {result}");
    }
}
