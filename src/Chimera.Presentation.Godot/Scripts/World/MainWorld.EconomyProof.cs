using System;
using Godot;
using Chimera.Core.Macro.Economy;
using Chimera.Core.Macro.Items;
using Chimera.Core.Physics;
using Chimera.Presentation.Godot.Camera;

namespace Chimera.Presentation.Godot.World;

/// <summary>
/// Proof capture for the market economy: <c>--capture-economy-proof</c>. At the trade depot it shows the market board,
/// sells a stack of grain from the backpack and logs the price drop. It sends a caravan merchant to the depot. It goes to
/// the sea merchant (the coast market nearest to the depot), buys a Diver Air Bladder and logs the price rise, then dives
/// with it and logs the longer breath. It prints the 2,000-year summary. Each step logs PASS or FAIL; each wait has a time limit.
/// The caravan is summoned at the start of play: a summon finds a merchant only while the new depot has demand that no
/// merchant answers yet. On the TEST SEED that is the first 5 s of play (merchants that open for the depot); after that the
/// merchants' own loads are on the way and no load earns at the depot for more than an hour (MarketEconomyTests).
/// </summary>
public partial class MainWorld
{
    private const int EconomyProofSettleFrames = 30;          // drawn frames between two steps, and before a shot
    private const int EconomyProofStableFrames = 120;         // frames with a constant chunk count before a step goes on
    private const ulong EconomyProofStreamTimeoutMs = 120000; // real time for the chunk streaming to settle
    private const ulong EconomyProofStepTimeoutMs = 30000;    // real time for one trade or one wait of the proof
    private const int EconomyProofGrainStack = 12;            // the grain stack that the Hero sells (proof kit)
    private const float EconomyProofDiveSeconds = FluidSubmersionState.DefaultMaxBreathSeconds + 3f; // past one plain breath

    private bool _autoCaptureEconomyProof;
    private int _economyProofStep = -1;
    private int _economyProofNextDrawnFrame;
    private int _economyProofStableFrames;
    private int _economyProofLastLoadedChunks = -1;
    private ulong _economyProofWaitStartMs;
    private string _economyProofCaravan = "";  // the answer of the summon at the start of play
    private int _economyProofCaravanMerchant = -1;
    private int _economyProofDiveKeyReleases;  // times the dive key was found released during the dive (window focus)
    private int _economyProofTradesBefore;
    private int _economyProofSeaMarket = -1;
    private float _economyProofSubmergedSeconds;
    private int _economyProofPass;
    private int _economyProofFail;

    private void ProcessMainWorldEconomyProofCapture()
    {
        const int done = 13;
        if (_cameraController == null || _economyProofStep >= done) return;
        ulong now = Time.GetTicksMsec();

        if (_economyProofStep < 0)
        {
            if (_hudCanvas != null) _hudCanvas.Visible = false;
            if (_beaconManager != null) _beaconManager.BeaconsVisible = false;
            if (_cameraController.Mode != CameraMode.HeroFirstPerson) _cameraController.Mode = CameraMode.HeroFirstPerson;
            _economyProofWaitStartMs = now;
            _economyProofStep = 0;
            return;
        }

        // Streaming waits (start and after the travel to the sea merchant).
        if (_economyProofStep is 0 or 7)
        {
            bool timedOut = now - _economyProofWaitStartMs > EconomyProofStreamTimeoutMs;
            if (!timedOut && (_pendingChunkLoadCount > 0 || _needsRemesh || _loadedChunkCount != _economyProofLastLoadedChunks))
            {
                _economyProofLastLoadedChunks = _loadedChunkCount;
                _economyProofStableFrames = 0;
                return;
            }
            if (!timedOut && ++_economyProofStableFrames < EconomyProofStableFrames) return;
            if (timedOut) GD.Print($"[Chimera.EconomyProof] Chunk streaming did not settle in {EconomyProofStreamTimeoutMs / 1000} s. The proof goes on.");
        }

        // The dive is measured each physics frame, not each settle interval.
        if (_economyProofStep == 10)
        {
            StepEconomyProofDive(now);
            return;
        }

        if (Engine.GetFramesDrawn() < _economyProofNextDrawnFrame) return;
        _economyProofNextDrawnFrame = Engine.GetFramesDrawn() + EconomyProofSettleFrames;

        switch (_economyProofStep)
        {
            case 0:
            {
                var depot = _tradeDepotState.AnchorPosition;
                TeleportHero(new Vector3(depot.X - 1.8f, depot.Y + 1.2f, depot.Z - 2.8f));
                _cameraController.SetHeroOrientation(0.25f, -0.45f);
                HandleChatCommand("/market");
                ShowDepotMarketBoard();
                bool hasPrices;
                lock (_economyLock) hasPrices = _marketWorld != null && _depotMarket >= 0 && _marketWorld.Economy.Price(_depotMarket, MarketGood.Grain) > 0f;
                EconomyProofResult("depot_board", hasPrices, MarketBoard(_depotMarket));
                for (int i = 0; i < EconomyProofGrainStack; i++)
                {
                    var sheaf = SimItemOwnershipEngine.CreateInstance(SimItemArchetypeId.CaveWheatSheaf, quality: SimItemQuality.Standard);
                    _heroInventoryCommands.EnqueueInsert(0, in sheaf);
                }
                GD.Print($"[Chimera.EconomyProof] Proof kit: {EconomyProofGrainStack} Cave Wheat sheaves go into the backpack (the proof does not farm them).");
                _economyProofWaitStartMs = now;
                _economyProofStep = 1;
                break;
            }
            case 1:
                if (CountBackpackArchetype(SimItemArchetypeId.CaveWheatSheaf) < EconomyProofGrainStack && now - _economyProofWaitStartMs < EconomyProofStepTimeoutMs) break;
                SaveEconomyProofScreenshot("01_depot_market_board.png");
                _economyProofTradesBefore = _marketTradesDone;
                HandleChatCommand($"/market sell grain {EconomyProofGrainStack}");
                _economyProofWaitStartMs = now;
                _economyProofStep = 2;
                break;
            case 2:
            {
                if (_marketTradesDone == _economyProofTradesBefore && now - _economyProofWaitStartMs < EconomyProofStepTimeoutMs) break;
                var t = _lastMarketTrade;
                EconomyProofResult("sell_lowers_price", _marketTradesDone > _economyProofTradesBefore && t.Units > 0 && t.After < t.Before,
                    $"sold {t.Units} grain at the depot: price {t.Before:F1} -> {t.After:F1}; Hero coin {HeroCoin():F1}; grain left in the backpack {CountBackpackArchetype(SimItemArchetypeId.CaveWheatSheaf)}");
                _economyProofStep = 3;
                break;
            }
            case 3:
            {
                SaveEconomyProofScreenshot("02_depot_after_sale.png");
                // The summon came at the start of play (TakeEconomyProofCaravanAtPlayStart); the model must show its trip now.
                string detail;
                bool onTheWay;
                lock (_economyLock)
                {
                    var e = _marketWorld!.Economy;
                    int k = _economyProofCaravanMerchant;
                    var me = k >= 0 ? e.Merchants[k] : default;
                    onTheWay = k >= 0 && me.Active && ((me.Destination == _depotMarket && me.CargoUnits > 0f) || me.AtMarket == _depotMarket);
                    detail = k < 0 ? _economyProofCaravan
                        : $"{_economyProofCaravan} Now: merchant #{k} {(me.Destination == _depotMarket ? $"is on the way with {me.CargoUnits:F1} {me.CargoGood}, {Math.Max(0.0, ((double)me.ArriveTick - e.LastTick) / Chimera.Core.MathEngine.FixedTimeStep.MicroTicksPerSimulationTick):F0} s from the depot" : $"is at {e.Markets[me.AtMarket].Name}")}.";
                }
                string later = SummonDepotCaravan(seaGoodsOnly: false);
                _commandChat?.AddLogMessage($"[color=#ffd54f]🐫 Caravan:[/color] {_economyProofCaravan}");
                EconomyProofResult("caravan_merchant_sets_out", onTheWay, $"{detail} A summon now: {later}");
                _economyProofStep = 4;
                break;
            }
            case 4:
            {
                _economyProofSeaMarket = FindEconomyProofSeaMarket(out Vector3 at);
                if (_economyProofSeaMarket < 0)
                {
                    EconomyProofResult("sea_merchant_found", false, "no living coast market");
                    _economyProofStep = 11;
                    break;
                }
                EconomyProofResult("sea_merchant_found", true, $"{MarketName(_economyProofSeaMarket)} at ({at.X:F0}, {at.Y:F0}, {at.Z:F0})");
                TeleportHero(at + new Vector3(0f, 2f, 0f));
                _economyProofWaitStartMs = now;
                _economyProofStableFrames = 0;
                _economyProofLastLoadedChunks = -1;
                _economyProofStep = 7; // streaming wait at the sea merchant
                break;
            }
            case 7:
                HandleChatCommand("/market");
                _economyProofTradesBefore = _marketTradesDone;
                HandleChatCommand("/market buy watergear 1");
                _economyProofWaitStartMs = now;
                _economyProofStep = 8;
                break;
            case 8:
            {
                if (_marketTradesDone == _economyProofTradesBefore && now - _economyProofWaitStartMs < EconomyProofStepTimeoutMs) break;
                var t = _lastMarketTrade;
                EconomyProofResult("buy_rare_raises_price", _marketTradesDone > _economyProofTradesBefore && t.Units > 0 && t.After > t.Before,
                    $"bought {t.Units} Diver Air Bladder at {MarketName(_economyProofSeaMarket)}: price {t.Before:F1} -> {t.After:F1}; Hero coin {HeroCoin():F1}");
                SaveEconomyProofScreenshot("03_sea_merchant_gear.png");
                _economyProofWaitStartMs = now;
                _economyProofStep = 9;
                break;
            }
            case 9:
            {
                CountHeroAirBladders();
                // The new bladder fills in open air first (breath recovers in air): wait until the Hero has the full breath.
                if (_heroSubmersion.BreathRemainingSeconds < _heroSubmersion.MaxBreathSeconds - 0.01f && now - _economyProofWaitStartMs < EconomyProofStepTimeoutMs) break;
                GD.Print($"[Chimera.EconomyProof] Breath before the dive: {_heroSubmersion.BreathRemainingSeconds:F1} of {_heroSubmersion.MaxBreathSeconds:F1} s.");
                if (!TryFindEconomyProofWater(_cameraController.HeroPosition, out Vector3 water))
                {
                    EconomyProofResult("air_bladder_extends_breath", false, "no water 3 m deep near the sea merchant");
                    _economyProofStep = 11;
                    break;
                }
                TeleportHero(water);
                _cameraController.SetHeroOrientation(0f, 0.1f);
                _economyProofSubmergedSeconds = 0f;
                _economyProofWaitStartMs = now;
                SetEconomyProofDiveKey(true); // the player's dive control (Ctrl): the Hero is lighter than water and floats up
                GD.Print($"[Chimera.EconomyProof] The Hero dives at ({water.X:F0}, {water.Y:F0}, {water.Z:F0}) with {_heroAirBladders} air bladder(s).");
                _economyProofStep = 10;
                break;
            }
            case 11:
                lock (_economyLock)
                {
                    if (_marketWorld != null) _economySummary = BuildEconomySummary(_marketWorld);
                }
                GD.Print($"[Chimera.EconomyProof] 2,000-year summary: {_economySummary}");
                HandleChatCommand("/market all");
                _economyProofStep = 12;
                break;
            case 12:
                SaveEconomyProofScreenshot("04_market_all_summary.png");
                GD.Print($"[Chimera.EconomyProof] Result: {_economyProofPass} PASS, {_economyProofFail} FAIL. Worst worker economy step {_economyStepWorstMs:F3} ms.");
                _economyProofStep = done;
                SafeQuitAutomatedCapture("[MainWorld] Automated market economy proof capture complete. Quitting.");
                break;
        }
    }

    /// <summary>
    /// Proof argument parse, right after the worker starts (the first economy step is 1 s later): the storyteller caravan
    /// summon for the new depot. The proof checks the merchant's trip in the model later (step caravan_merchant_sets_out).
    /// </summary>
    private void TakeEconomyProofCaravanAtPlayStart()
    {
        _economyProofCaravan = SummonDepotCaravan(seaGoodsOnly: false);
        lock (_economyLock)
        {
            _economyProofCaravanMerchant = _lastSummonedCaravan;
            GD.Print($"[Chimera.EconomyProof] Caravan summoned at play second {(_marketWorld == null ? 0 : (double)(_marketWorld.Economy.LastTick - _marketWorld.HistoryEndTick) / Chimera.Core.MathEngine.FixedTimeStep.MicroTicksPerSimulationTick):F0}: {_economyProofCaravan}");
        }
    }

    /// <summary>Each frame of the dive: counts the submerged time; past one plain breath, the Hero must still have air.</summary>
    private void StepEconomyProofDive(ulong now)
    {
        // The dive key is the player's Ctrl key. A window focus change releases every pressed key in Godot: then the Hero floats
        // up and the dive ends early. A player holds the key the whole dive, so the proof presses it again.
        if (!Input.IsKeyPressed(Key.Ctrl))
        {
            if (_economyProofDiveKeyReleases++ == 0) GD.Print($"[Chimera.EconomyProof] The dive key was released during the dive (submerged {_economyProofSubmergedSeconds:F1} s); the proof presses it again.");
            SetEconomyProofDiveKey(true);
        }
        if (_heroSubmersion.IsSubmerged) _economyProofSubmergedSeconds += (float)GetProcessDeltaTime();
        bool timedOut = now - _economyProofWaitStartMs > 2 * EconomyProofStepTimeoutMs;
        if (_economyProofSubmergedSeconds < EconomyProofDiveSeconds && !timedOut) return;
        SetEconomyProofDiveKey(false);
        float max = _heroSubmersion.MaxBreathSeconds, left = _heroSubmersion.BreathRemainingSeconds;
        bool pass = !timedOut && _heroAirBladders > 0 && max >= FluidSubmersionState.DefaultMaxBreathSeconds * (1 + _heroAirBladders) - 0.01f && left > 0f;
        EconomyProofResult("air_bladder_extends_breath", pass,
            $"{_heroAirBladders} bladder(s): max breath {max:F1} s (plain {FluidSubmersionState.DefaultMaxBreathSeconds:F0} s), submerged {_economyProofSubmergedSeconds:F1} s, breath left {left:F1} s, drowning {_heroSubmersion.IsDrowning}, dive key pressed again {_economyProofDiveKeyReleases} time(s){(timedOut ? "; the Hero did not stay under water long enough" : "")}");
        SaveEconomyProofScreenshot("05_diving_with_air_bladder.png");
        _economyProofStep = 11;
    }

    private static void SetEconomyProofDiveKey(bool pressed) =>
        Input.ParseInputEvent(new InputEventKey { Keycode = Key.Ctrl, PhysicalKeycode = Key.Ctrl, Pressed = pressed });

    private void EconomyProofResult(string step, bool pass, string detail)
    {
        if (pass) _economyProofPass++; else _economyProofFail++;
        GD.Print($"[Chimera.EconomyProof] {(pass ? "PASS" : "FAIL")} {step}: {detail}");
    }

    /// <summary>The living coast market nearest to the depot (the sea merchant), and a dry standing point at it.</summary>
    private int FindEconomyProofSeaMarket(out Vector3 at)
    {
        at = Vector3.Zero;
        lock (_economyLock)
        {
            if (_marketWorld == null) return -1;
            var e = _marketWorld.Economy;
            var depot = _tradeDepotState.AnchorPosition;
            int best = -1;
            float bestD = float.MaxValue;
            for (int m = 0; m < e.MarketCount; m++)
            {
                var r = e.Markets[m];
                if (!r.Alive || r.Kind != MarketKind.CoastPost) continue;
                float d = new Vector2(r.X - depot.X, r.Z - depot.Z).Length();
                if (d < bestD) { bestD = d; best = m; }
            }
            if (best < 0) return -1;
            var b = e.Markets[best];
            at = new Vector3(b.X + 0.5f, Mathf.Max(_stratigraphy.GetSurfaceElevation(b.X, b.Z), _config.WaterSeaLevelY) + 1f, b.Z + 0.5f);
            return best;
        }
    }

    /// <summary>A water column at least 3 m deep near <paramref name="from"/>; the point is 2 m under the surface.</summary>
    private bool TryFindEconomyProofWater(Vector3 from, out Vector3 water)
    {
        int sea = (int)_config.WaterSeaLevelY;
        for (int r = 0; r <= 64; r += 2)
        {
            for (int dx = -r; dx <= r; dx += 2)
            {
                for (int dz = -r; dz <= r; dz += 2)
                {
                    if (Math.Max(Math.Abs(dx), Math.Abs(dz)) != r) continue;
                    int x = (int)from.X + dx, z = (int)from.Z + dz;
                    if (_stratigraphy.GetSurfaceElevation(x, z) > sea - 4) continue;
                    water = new Vector3(x + 0.5f, sea - 2f, z + 0.5f);
                    return true;
                }
            }
        }
        water = Vector3.Zero;
        return false;
    }

    /// <summary>Main thread: items of one kind in the published backpack view.</summary>
    private int CountBackpackArchetype(SimItemArchetypeId archetype)
    {
        var view = _heroBackpackView;
        if (view == null) return 0;
        int n = 0;
        for (int i = 0; i < view.Capacity; i++) if (view.IsSlotOccupied(i) && view.GetSlot(i).Archetype == archetype) n++;
        return n;
    }

    private void SaveEconomyProofScreenshot(string fileName)
    {
        var img = GetViewport()?.GetTexture()?.GetImage();
        if (img == null || img.IsEmpty())
        {
            GD.PrintErr($"[Chimera.EconomyProof] No viewport image for {fileName}.");
            return;
        }
        string targetDir = ResolveProofOutputDirectory("59_market_economy");
        System.IO.Directory.CreateDirectory(targetDir);
        string targetFile = System.IO.Path.Combine(targetDir, fileName);
        Error result = img.SavePng(targetFile);
        GD.Print($"[Chimera.EconomyProof] Screenshot {targetFile}: {result}");
    }
}
