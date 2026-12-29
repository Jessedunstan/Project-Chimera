using System;
using Godot;
using Chimera.Core.Macro.Economy;
using Chimera.Core.Macro.History;
using Chimera.Core.Macro.Items;
using Chimera.Core.Physics;
using Chimera.Core.Voxels;
using Chimera.Presentation.Godot.Camera;

namespace Chimera.Presentation.Godot.World;

/// <summary>
/// Proof capture for economy round 4: <c>--capture-economy-round4-proof</c>. It sets a far-light rune into the Miner's Safety
/// Torch (<c>/enchant torch</c>) and measures the Hero light range; it sets a lodestone rune into a Malachor V shard
/// (<c>/enchant shard</c>) and measures the magnetic lift and the weight; it writes the live backpack in the save format and
/// reads it back in memory (no save file is read or written); it finds a storekeeper body behind its counter, sells there
/// and checks that the trade goes to the store's market; it waits for the mage body at its market. Each step logs PASS or
/// FAIL; each wait has a time limit.
/// </summary>
public partial class MainWorld
{
    private const int Round4ProofSettleFrames = 30;          // drawn frames between two steps, and before a picture
    private const int Round4ProofStableFrames = 120;         // frames with a constant chunk count before a step goes on
    private const ulong Round4ProofStreamTimeoutMs = 120000; // real time for the chunk streaming to settle
    private const ulong Round4ProofStepTimeoutMs = 30000;    // real time for one kit, enchant or trade
    private const ulong Round4ProofKeeperWaitMs = 400000;    // real time for a storekeeper to be at home (trips last minutes)
    private const ulong Round4ProofMageExtraMs = 90000;      // real time past the mage's arrival in the model
    private const double Round4ProofSlowPlayFactor = 3.0;    // play time can run slower than real time on a busy machine
    private const float Round4ProofDryMassKg = 75f;          // the body mass of the Hero collider call (AabbVoxelCollider default)
    private const float Round4ProofMageViewM = 5f;           // the Hero looks at the mage from this far

    private bool _autoCaptureEconomyRound4Proof;
    private int _round4Step = -1;
    private int _round4NextDrawnFrame;
    private int _round4StableFrames;
    private int _round4LastLoadedChunks = -1;
    private ulong _round4WaitStartMs;
    private ulong _round4WaitLimitMs;
    private int _round4EnchantsBefore;
    private int _round4TradesBefore;
    private float _round4LightBefore;
    private float _round4LightBaseBefore;
    private ShatteredSpireBuoyancyState _round4PlainLift;
    private float _round4PlainMassKg;
    private int _round4Keeper = -1;
    private int _round4Store = -1;
    private int _round4StoreMarket = -1;
    private int _round4Mage = -1;
    private int _round4Pass;
    private int _round4Fail;

    private void ProcessEconomyRound4ProofCapture()
    {
        const int done = 17;
        if (_cameraController == null || _round4Step >= done) return;
        ulong now = Time.GetTicksMsec();

        if (_round4Step < 0)
        {
            if (_hudCanvas != null) _hudCanvas.Visible = false;
            if (_beaconManager != null) _beaconManager.BeaconsVisible = false;
            if (_cameraController.Mode != CameraMode.HeroFirstPerson) _cameraController.Mode = CameraMode.HeroFirstPerson;
            StartRound4StreamWait(now);
            _round4Step = 0;
            return;
        }

        // Streaming waits: at the start and after each travel.
        if (_round4Step is 0 or 9 or 14)
        {
            bool timedOut = now - _round4WaitStartMs > Round4ProofStreamTimeoutMs;
            if (!timedOut && (_pendingChunkLoadCount > 0 || _needsRemesh || _loadedChunkCount != _round4LastLoadedChunks))
            {
                _round4LastLoadedChunks = _loadedChunkCount;
                _round4StableFrames = 0;
                return;
            }
            if (!timedOut && ++_round4StableFrames < Round4ProofStableFrames) return;
            if (timedOut) GD.Print($"[Chimera.Round4Proof] Chunk streaming did not settle in {Round4ProofStreamTimeoutMs / 1000} s. The proof goes on.");
            _round4WaitStartMs = now;
            _round4Step++;
            return;
        }

        if (Engine.GetFramesDrawn() < _round4NextDrawnFrame) return;
        _round4NextDrawnFrame = Engine.GetFramesDrawn() + Round4ProofSettleFrames;

        switch (_round4Step)
        {
            case 1:
            {
                // Proof kit: two rune stones (the mage proof shows the purchase), one Malachor V shard and one grain sheaf to sell.
                GD.Print($"[Chimera.Round4Proof] Sliders: far light x{_runeSettings.FarLightFactor:F2} (1130), lodestone x{_runeSettings.LodestoneFactor:F2} (1131). Kit: 2 rune stones, 1 Malachor V shard, 1 grain sheaf{(CountBackpackArchetype(SimItemArchetypeId.MinersSafetyTorch) == 0 ? ", 1 torch" : "")}.");
                for (int i = 0; i < 2; i++)
                {
                    var stone = SimItemOwnershipEngine.CreateInstance(SimItemArchetypeId.Runestone, quality: SimItemQuality.Standard);
                    _heroInventoryCommands.EnqueueInsert(0, in stone);
                }
                var shard = SimItemOwnershipEngine.CreateInstance(SimItemArchetypeId.ShatteredSpireShard, quality: SimItemQuality.Standard);
                _heroInventoryCommands.EnqueueInsert(0, in shard);
                var sheaf = SimItemOwnershipEngine.CreateInstance(SimItemArchetypeId.CaveWheatSheaf, quality: SimItemQuality.Standard);
                _heroInventoryCommands.EnqueueInsert(0, in sheaf);
                if (CountBackpackArchetype(SimItemArchetypeId.MinersSafetyTorch) == 0)
                {
                    var torch = SimItemOwnershipEngine.CreateInstance(SimItemArchetypeId.MinersSafetyTorch, quality: SimItemQuality.Standard);
                    _heroInventoryCommands.EnqueueInsert(0, in torch);
                }
                _round4WaitStartMs = now;
                _round4Step = 2;
                break;
            }
            case 2:
            {
                bool kit = CountBackpackArchetype(SimItemArchetypeId.Runestone) >= 2 && CountBackpackArchetype(SimItemArchetypeId.ShatteredSpireShard) >= 1
                    && CountBackpackArchetype(SimItemArchetypeId.CaveWheatSheaf) >= 1 && CountBackpackArchetype(SimItemArchetypeId.MinersSafetyTorch) >= 1;
                if (!kit && now - _round4WaitStartMs < Round4ProofStepTimeoutMs) break;
                _round4LightBefore = _heroCavernLanternLight?.OmniRange ?? 0f;
                _round4LightBaseBefore = _heroLanternBaseRangeM;
                _round4PlainMassKg = ComputeCarriedMalachorMassKg();
                _round4PlainLift = ShatteredSpireBuoyancyEngine.EvaluateCarriedBuoyancy(Round4ProofDryMassKg, _round4PlainMassKg, _cameraController.HeroPosition.Y, ComputeMalachorLiftKg());
                _round4EnchantsBefore = _enchantsDone;
                HandleChatCommand("/enchant torch");
                Round4Result("enchant_torch_started", kit && _enchantTarget == SimItemArchetypeId.MinersSafetyTorch,
                    $"plain torch: light range {_round4LightBefore:F2} m (lantern rule {_round4LightBaseBefore:F2} m); the Hero holds still for {_runeSettings.EnchantSeconds:F0} s");
                _round4WaitStartMs = now;
                _round4Step = 3;
                break;
            }
            case 3:
            {
                float after = _heroCavernLanternLight?.OmniRange ?? 0f, baseNow = _heroLanternBaseRangeM;
                bool viewDone = !HasPlainItemInView(SimItemArchetypeId.MinersSafetyTorch);
                bool lightApplied = baseNow > 0f && MathF.Abs((after / baseNow) - _runeSettings.FarLightFactor) < 0.01f;
                if ((_enchantsDone == _round4EnchantsBefore || !viewDone || !lightApplied) && now - _round4WaitStartMs < Round4ProofStepTimeoutMs + (ulong)(_runeSettings.EnchantSeconds * 1000f)) break;
                float ratioBefore = _round4LightBefore / MathF.Max(0.001f, _round4LightBaseBefore), ratioAfter = after / MathF.Max(0.001f, baseNow);
                bool pass = _enchantsDone > _round4EnchantsBefore && _lastEnchantSucceeded && viewDone && baseNow > 0f
                    && MathF.Abs(ratioBefore - 1f) < 0.01f && MathF.Abs(ratioAfter - _runeSettings.FarLightFactor) < 0.01f;
                Round4Result("far_light_torch", pass,
                    $"light range {_round4LightBefore:F2} m -> {after:F2} m; lantern rule {_round4LightBaseBefore:F2} -> {baseNow:F2} m; ratio to the rule {ratioBefore:F2} -> {ratioAfter:F2} (slider factor {_runeSettings.FarLightFactor:F2})");
                _round4EnchantsBefore = _enchantsDone;
                HandleChatCommand("/enchant shard");
                _round4WaitStartMs = now;
                _round4Step = 4;
                break;
            }
            case 4:
            {
                bool viewDone = !HasPlainItemInView(SimItemArchetypeId.ShatteredSpireShard);
                if ((_enchantsDone == _round4EnchantsBefore || !viewDone) && now - _round4WaitStartMs < Round4ProofStepTimeoutMs + (ulong)(_runeSettings.EnchantSeconds * 1000f)) break;
                float mass = ComputeCarriedMalachorMassKg(), liftKg = ComputeMalachorLiftKg();
                // The same rule and the same values as the Hero collider call in MainWorld.HeroPhysics.cs.
                var rune = ShatteredSpireBuoyancyEngine.EvaluateCarriedBuoyancy(Round4ProofDryMassKg, mass, _cameraController.HeroPosition.Y, liftKg);
                float liftRatio = rune.UpwardMagneticLiftNewtons / MathF.Max(0.0001f, _round4PlainLift.UpwardMagneticLiftNewtons);
                bool pass = _enchantsDone > _round4EnchantsBefore && _lastEnchantSucceeded && viewDone && _round4PlainMassKg > 0f
                    && MathF.Abs(mass - _round4PlainMassKg) < 0.0001f && MathF.Abs(rune.DownwardGravityNewtons - _round4PlainLift.DownwardGravityNewtons) < 0.001f
                    && MathF.Abs(liftRatio - _runeSettings.LodestoneFactor) < 0.01f;
                Round4Result("lodestone_shard", pass,
                    $"Malachor mass {_round4PlainMassKg:F3} -> {mass:F3} kg; lift mass {liftKg:F3} kg; magnetic lift {_round4PlainLift.UpwardMagneticLiftNewtons:F3} -> {rune.UpwardMagneticLiftNewtons:F3} N = {liftRatio:F2} x (slider factor {_runeSettings.LodestoneFactor:F2}); weight {_round4PlainLift.DownwardGravityNewtons:F2} -> {rune.DownwardGravityNewtons:F2} N; gravity scale {_round4PlainLift.EffectiveGravityScale:F4} -> {rune.EffectiveGravityScale:F4}");
                _round4Step = 5;
                break;
            }
            case 5:
                Round4BackpackRoundTrip();
                _round4WaitStartMs = now;
                _round4Step = 6;
                break;
            case 6:
            {
                // A storekeeper at home: its body stands behind the counter (the owner of a store is on a trip about half the time).
                int found = -1;
                for (int i = 0; i < _marketBodyCount; i++) if (_marketBodies[i].Kind == MarketBodyKind.Storekeeper) { found = i; break; }
                if (found < 0 && now - _round4WaitStartMs < Round4ProofKeeperWaitMs) break;
                if (found < 0)
                {
                    Round4Result("storekeeper_found", false, $"no store owner was at home in {Round4ProofKeeperWaitMs / 1000} s");
                    _round4Step = 11;
                    break;
                }
                var b = _marketBodies[found];
                _round4Keeper = b.Merchant;
                _round4Store = b.Store;
                _round4StoreMarket = b.Market;
                MerchantStorePlan plan;
                lock (_economyLock) plan = _merchantStores!.Plan(_round4Store);
                Round4Result("storekeeper_found", true, $"merchant #{_round4Keeper} behind the counter of store {_round4Store} ({MarketName(_round4StoreMarket)}) at ({b.X:F1}, {b.Y:F0}, {b.Z:F1}); waited {(now - _round4WaitStartMs) / 1000.0:F0} s");
                TeleportHero(new Vector3(plan.CustomerX + 0.5f, plan.FloorY + 1, plan.CustomerZ + 0.5f)); // the customer's place before the counter
                StartRound4StreamWait(now);
                _round4Step = 9;
                break;
            }
            case 10:
            {
                // At the counter: wait (bounded) for the owner, who may have set out while the Hero travelled.
                bool here = TryGetMarketBody(_round4Keeper, out var b, out var rig) && b.Kind == MarketBodyKind.Storekeeper && b.Store == _round4Store;
                if (!here && now - _round4WaitStartMs < Round4ProofKeeperWaitMs) break;
                var hero = _cameraController.HeroPosition;
                if (here) _cameraController.SetHeroOrientation(MathF.Atan2(-(b.X - hero.X), -(b.Z - hero.Z)), -0.15f);
                int reach = MarketWithinReach();
                string ground = Round4BodyGround(b);
                Round4Result("storekeeper_behind_counter", here && rig != null && rig.Visible && reach == _round4StoreMarket && ground.Length == 0,
                    $"merchant #{_round4Keeper} {(here ? $"stands at ({b.X:F1}, {b.Y:F0}, {b.Z:F1}), {new Vector2(b.X - hero.X, b.Z - hero.Z).Length():F1} m from the Hero, rig visible {rig?.Visible}{ground}" : "is not in its store")}; the Hero's market here: {MarketName(reach)} (the store's market {MarketName(_round4StoreMarket)})");
                _round4NextDrawnFrame = Engine.GetFramesDrawn() + Round4ProofSettleFrames; // the turn is drawn before the picture
                _round4Step = 7;
                break;
            }
            case 7:
                SaveRound4Screenshot("01_storekeeper_in_store.png");
                _round4TradesBefore = _marketTradesDone;
                HandleChatCommand("/market sell grain 1");
                _round4WaitStartMs = now;
                _round4Step = 8;
                break;
            case 8:
            {
                if (_marketTradesDone == _round4TradesBefore && now - _round4WaitStartMs < Round4ProofStepTimeoutMs) break;
                var t = _lastMarketTrade;
                Round4Result("trade_near_keeper_uses_store_market", _marketTradesDone > _round4TradesBefore && t.Units == 1 && t.Market == _round4StoreMarket && t.StockAfter > t.StockBefore,
                    $"sold {t.Units} grain at {MarketName(t.Market)} (the store's market {MarketName(_round4StoreMarket)}): stock {t.StockBefore:F1} -> {t.StockAfter:F1}, price {t.Before:F1} -> {t.After:F1}");
                _round4Step = 11;
                break;
            }
            case 11:
            {
                // The mage body follows the model: on the road it is gone from the old market; then it stands at the new one.
                string detail = "no wandering mage lives now";
                double arriveSeconds = 0.0;
                bool pass = false;
                lock (_economyLock) _round4Mage = NearestMageLocked();
                if (_round4Mage >= 0 && TryGetMarketBody(_round4Mage, out var b, out _))
                {
                    lock (_economyLock)
                    {
                        var e = _marketWorld!.Economy;
                        var me = e.Merchants[_round4Mage];
                        var from = e.Markets[me.AtMarket];
                        float fromOld = new Vector2(b.X - (from.X + 0.5f), b.Z - (from.Z + 0.5f)).Length();
                        if (b.Walking)
                        {
                            var to = e.Markets[me.Destination];
                            float toNew = new Vector2(b.X - (to.X + 0.5f), b.Z - (to.Z + 0.5f)).Length();
                            arriveSeconds = Math.Max(0.0, ((double)me.ArriveTick - e.LastTick) / 60.0);
                            pass = fromOld > 1f && MathF.Abs(fromOld + toNew - e.DistanceBetween(me.AtMarket, me.Destination)) < 1f;
                            detail = $"mage #{_round4Mage} walks from {from.Name} to {to.Name}: {fromOld:F0} m from the old market, {toNew:F0} m to go on the straight road; arrival in {arriveSeconds:F0} s";
                        }
                        else
                        {
                            pass = fromOld < 1f;
                            detail = $"mage #{_round4Mage} stays at {from.Name}: its body is {fromOld:F1} m from the market";
                        }
                    }
                }
                Round4Result("mage_body_follows_the_model", pass, detail);
                if (_round4Mage < 0)
                {
                    _round4Step = 15;
                    break;
                }
                _round4WaitLimitMs = Round4ProofMageExtraMs + (ulong)(arriveSeconds * 1000.0 * Round4ProofSlowPlayFactor);
                _round4WaitStartMs = now;
                _round4Step = 12;
                break;
            }
            case 12:
            {
                bool standing = TryGetMarketBody(_round4Mage, out var b, out _) && !b.Walking;
                if (!standing && now - _round4WaitStartMs < _round4WaitLimitMs) break;
                if (!standing)
                {
                    double left;
                    lock (_economyLock) left = ((double)_marketWorld!.Economy.Merchants[_round4Mage].ArriveTick - _marketWorld.Economy.LastTick) / 60.0;
                    GD.Print($"[Chimera.Round4Proof] The mage did not stand at a market in {_round4WaitLimitMs / 1000} s of real time ({left:F0} s of play time to its arrival).");
                    _round4Step = 15;
                    break;
                }
                GD.Print($"[Chimera.Round4Proof] Mage #{_round4Mage} stands at {MarketName(b.Market)} after {(now - _round4WaitStartMs) / 1000.0:F0} s of waiting. The Hero goes there.");
                int vx = (int)MathF.Floor(b.X + Round4ProofMageViewM), vz = (int)MathF.Floor(b.Z);
                TeleportHero(new Vector3(vx + 0.5f, MarketBodyFeet(vx, vz), vz + 0.5f));
                StartRound4StreamWait(now);
                _round4Step = 14;
                break;
            }
            case 15:
            {
                // Turn the Hero to the mage; the picture is taken after the turn is drawn.
                var hero = _cameraController.HeroPosition;
                if (_round4Mage >= 0 && TryGetMarketBody(_round4Mage, out var b, out _) && !b.Walking)
                    _cameraController.SetHeroOrientation(MathF.Atan2(-(b.X - hero.X), -(b.Z - hero.Z)), -0.1f);
                _round4Step = 16;
                break;
            }
            case 16:
            {
                bool standing = TryGetMarketBody(_round4Mage, out var b, out var rig) && !b.Walking;
                var hero = _cameraController.HeroPosition;
                int reach = MarketWithinReach();
                if (_round4Mage >= 0)
                {
                    string ground = Round4BodyGround(b);
                    Round4Result("mage_at_its_market", standing && rig != null && rig.Visible && reach == b.Market && ground.Length == 0,
                        $"mage #{_round4Mage} {(standing ? $"stands at ({b.X:F1}, {b.Y:F0}, {b.Z:F1}) of {MarketName(b.Market)}, {new Vector2(b.X - hero.X, b.Z - hero.Z).Length():F1} m from the Hero, rig visible {rig?.Visible}{ground}" : "walks on")}; the Hero's market here: {MarketName(reach)}");
                    SaveRound4Screenshot("02_mage_at_its_market.png");
                }
                double meanMs = _marketBodyFrames == 0 ? 0.0 : _marketBodyMsSum / _marketBodyFrames;
                Round4Result("market_bodies_frame_cost", _marketBodyFrames > 0 && meanMs < 0.5,
                    $"mean {meanMs:F4} ms over {_marketBodyFrames} frames for the body update (budget 0.5 ms)");
                GD.Print($"[Chimera.Round4Proof] Result: {_round4Pass} PASS, {_round4Fail} FAIL.");
                _round4Step = done;
                SafeQuitAutomatedCapture("[MainWorld] Automated economy round 4 proof capture complete. Quitting.");
                break;
            }
        }
    }

    /// <summary>The live backpack in the save format and back, in memory (a capture run never reads or writes a save file).</summary>
    private void Round4BackpackRoundTrip()
    {
        var view = _heroBackpackView;
        if (view == null)
        {
            Round4Result("backpack_save_round_trip", false, "no backpack view");
            return;
        }
        var hero = _cameraController!.HeroPosition;
        var state = new PlayerSessionState(_config.Seed, hero.X, hero.Y, hero.Z, 0f, 0f, 1, 0L);
        string text = PlayerSessionFile.Write(in state, view);
        var copy = new SimItemContainer(101, new FixedString64("Hero Expedition Backpack"), view.Capacity, view.MaxWeightCapacityKg);
        string error = "the session did not read";
        bool read = PlayerSessionFile.TryRead(text, _config.Seed, out var back) && back.HeroBackpackJson != null
            && PlayerSessionFile.TryReadBackpack(back.HeroBackpackJson, copy, out error);
        int items = 0, same = 0, runes = 0;
        for (int i = 0; i < view.Capacity; i++)
        {
            if (!view.IsSlotOccupied(i)) continue;
            items++;
            var a = view.GetSlot(i);
            if (a.Enchantment != RuneEnchantment.None) runes++;
            if (read && copy.IsSlotOccupied(i) && copy.GetSlot(i).Archetype == a.Archetype && copy.GetSlot(i).Enchantment == a.Enchantment && copy.GetSlot(i).InstanceId == a.InstanceId) same++;
        }
        Round4Result("backpack_save_round_trip", read && items > 0 && same == items && runes >= 2,
            $"save format version {PlayerSessionFile.CurrentVersion}, {text.Length} characters: {same} of {items} items back with the same kind, rune and id ({runes} with a rune){(read ? "" : $"; error: {error}")}");
    }

    /// <summary>Empty when the body has two free voxels for its feet and head and solid ground or water under it; else the problem.</summary>
    private string Round4BodyGround(in MarketBody b)
    {
        int x = (int)MathF.Floor(b.X), y = (int)MathF.Floor(b.Y), z = (int)MathF.Floor(b.Z);
        if (_voxelWorld.GetVoxel(x, y, z).IsSolid || _voxelWorld.GetVoxel(x, y + 1, z).IsSolid) return "; FAIL: the body is inside solid voxels";
        var below = _voxelWorld.GetVoxel(x, y - 1, z);
        return below.IsSolid || below.IsFluid ? "" : "; FAIL: the body stands on air";
    }

    private void StartRound4StreamWait(ulong now)
    {
        _round4WaitStartMs = now;
        _round4StableFrames = 0;
        _round4LastLoadedChunks = -1;
    }

    private void Round4Result(string step, bool pass, string detail)
    {
        if (pass) _round4Pass++; else _round4Fail++;
        GD.Print($"[Chimera.Round4Proof] {(pass ? "PASS" : "FAIL")} {step}: {detail}");
    }

    private void SaveRound4Screenshot(string fileName)
    {
        var img = GetViewport()?.GetTexture()?.GetImage();
        if (img == null || img.IsEmpty())
        {
            GD.PrintErr($"[Chimera.Round4Proof] No viewport image for {fileName}.");
            return;
        }
        string targetDir = ResolveProofOutputDirectory("71_economy_round_4");
        System.IO.Directory.CreateDirectory(targetDir);
        string targetFile = System.IO.Path.Combine(targetDir, fileName);
        Error result = img.SavePng(targetFile);
        GD.Print($"[Chimera.Round4Proof] Screenshot {targetFile}: {result}");
    }
}
