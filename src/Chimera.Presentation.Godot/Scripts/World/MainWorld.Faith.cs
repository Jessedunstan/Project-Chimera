using Godot;
using Chimera.Core.Macro.Economy;
using Chimera.Core.Macro.Items;
using Chimera.Core.Macro.Materials;
using Chimera.Core.MathEngine;
using Chimera.Core.Micro.AI;
using Chimera.Core.Micro.Fantasy;
using Chimera.Core.Micro.Psychology;
using Chimera.Core.Voxels;
using SVector3 = System.Numerics.Vector3;

namespace Chimera.Presentation.Godot.World;

/// <summary>
/// Faith Power Reservoir in the game. The colonist and the Hero believe in the dwarven Earth Forge faith.
/// Their devotion fills the reservoir. The colonist prays at the voxel altar after a recreation walk to the shrine.
/// The Hero prays (right click on the altar, or /pray) and offers the held item (/sacrifice only: a right click never
/// takes an item, so the start torch is safe).
/// /bless serenity|mending spends power on a blessing with a real effect. The simulation worker steps all of it.
/// </summary>
public partial class MainWorld
{
    private const ulong HeroFaithSalt = 941;     // salt of the deterministic devotion of the Hero
    private const ulong ColonistFaithSalt = 942; // salt of the deterministic devotion of the colonist
    private const ulong ColonistEntityId = 201;  // the colonist entity id (the same id as in the social memory pool)
    private const float FaithBannerSeconds = 6.0f; // UI display time

    private readonly FaithPowerSettings _faithSettings = FaithPowerSettings.FromBank(new ContinuousParameterBank());
    private readonly FaithPowerReservoir[] _faithReservoirs = CreateFaithReservoirs(); // simulation worker only
    // Simulation worker -> main thread: a copy of the reservoirs after each step, for /faith, the overlay and the proof.
    private readonly FaithPowerReservoir[] _faithReservoirsPublished = CreateFaithReservoirs();
    private readonly object _faithPublishLock = new();
    private PawnFaithProfile _heroFaith;
    private PawnFaithProfile _colonistFaith;

    private bool _faithAltarPlaced;
    private int _faithAltarX, _faithAltarZ, _faithAltarMinY, _faithAltarMaxY; // the altar voxels (x - 1 .. x + 1, one z)
    private SVector3 _faithAltarCenter;

    private int _colonistPrayerTicksLeft; // simulation worker
    private int _heroPrayerTicksLeft;     // main thread sets it (Interlocked), the simulation worker counts it down
    private int _faithLastHeroTicks;      // simulation worker: the Hero tick count after the last step (a larger count = a new session)
    private FaithRitualSession _faithRitualSession; // simulation worker: the ritual blessings of the current prayer session

    private readonly record struct FaithSacrificeRequest(SimItemArchetypeId Item); // the worker takes the item from the backpack
    // Main thread -> simulation worker
    private readonly System.Collections.Concurrent.ConcurrentQueue<FaithSacrificeRequest> _pendingFaithSacrifices = new();
    private readonly System.Collections.Concurrent.ConcurrentQueue<FaithBlessingKind> _pendingFaithBlessings = new();

    private bool IsColonistPraying => _colonistPrayerTicksLeft > 0;
    private bool IsHeroPraying => System.Threading.Volatile.Read(ref _heroPrayerTicksLeft) > 0;
    private ref FaithPowerReservoir ColonyFaithReservoir => ref _faithReservoirs[(int)_colonistFaith.Meme];

    /// <summary>Main thread: a consistent copy of one reservoir from the last simulation step.</summary>
    private FaithPowerReservoir ReadPublishedFaith(FaithMemeKind meme)
    {
        lock (_faithPublishLock) return _faithReservoirsPublished[(int)meme];
    }

    private FaithPowerReservoir PublishedColonyFaith => ReadPublishedFaith(_colonistFaith.Meme);

    private static FaithPowerReservoir[] CreateFaithReservoirs()
    {
        var reservoirs = new FaithPowerReservoir[(int)FaithMemeKind.MoonMystery + 1];
        for (int i = 0; i < reservoirs.Length; i++) reservoirs[i].Meme = (FaithMemeKind)i;
        return reservoirs;
    }

    /// <summary>
    /// _Ready: gives the Hero and the colonist their faith, and builds a small altar of real voxels beside the shrine
    /// (one block past the shrine, away from the base). Only air cells get a voxel.
    /// </summary>
    private void SetupFaithAltar()
    {
        _heroFaith = new PawnFaithProfile { Meme = FaithMemeKind.EarthForge, Devotion = FaithPowerEngine.BelieverDevotion(in _faithSettings, DeterministicUnitFloat(_config.Seed, HeroFaithSalt)) };
        _colonistFaith = new PawnFaithProfile { Meme = FaithMemeKind.EarthForge, Devotion = FaithPowerEngine.BelieverDevotion(in _faithSettings, DeterministicUnitFloat(_config.Seed, ColonistFaithSalt)) };

        if (_voxelWorld == null || _stratigraphy == null) return;
        _faithAltarX = Mathf.FloorToInt(_shrinePos.X);
        _faithAltarZ = Mathf.FloorToInt(_shrinePos.Z) - 1;
        _faithAltarMinY = int.MaxValue;
        _faithAltarMaxY = int.MinValue;
        for (int dx = -1; dx <= 1; dx++)
        {
            int x = _faithAltarX + dx;
            int baseY = _stratigraphy.GetSurfaceElevation(x, _faithAltarZ) + 1;
            PlaceFaithAltarVoxel(x, baseY, _faithAltarZ, MaterialId.RockMarble);
            if (dx == 0) PlaceFaithAltarVoxel(x, baseY + 1, _faithAltarZ, MaterialId.MetalGold);
        }
        _faithAltarCenter = new SVector3(_faithAltarX + 0.5f, _faithAltarMinY + 0.5f, _faithAltarZ + 0.5f);
        _faithAltarPlaced = _faithAltarMaxY >= _faithAltarMinY;
        _needsRemesh = true;
        GD.Print($"[MainWorld] Faith altar: {(_faithAltarPlaced ? "built" : "no free cell")} at ({_faithAltarX}, {_faithAltarMinY}..{_faithAltarMaxY}, {_faithAltarZ}), shrine {_shrinePos}. Devotion: Hero {_heroFaith.Devotion:F2}, colonist {_colonistFaith.Devotion:F2}.");
    }

    private void PlaceFaithAltarVoxel(int x, int y, int z, MaterialId material)
    {
        if (!_voxelWorld.GetVoxel(x, y, z).IsAir) return;
        _voxelWorld.SetVoxel(x, y, z, Chimera.Core.Voxels.Voxel.CreateArchitectural(material));
        _faithAltarMinY = System.Math.Min(_faithAltarMinY, y);
        _faithAltarMaxY = System.Math.Max(_faithAltarMaxY, y);
    }

    private bool IsTargetingFaithAltar(int vx, int vy, int vz)
    {
        if (!_faithAltarPlaced || vz != _faithAltarZ || System.Math.Abs(vx - _faithAltarX) > 1 || vy < _faithAltarMinY || vy > _faithAltarMaxY) return false;
        var material = _voxelWorld.GetVoxel(vx, vy, vz).Material;
        return material is MaterialId.RockMarble or MaterialId.MetalGold;
    }

    private float HeroDistanceToAltar() => SVector3.Distance(_heroKinematicBody.Position, _faithAltarCenter);

    /// <summary>Right click on the altar: pray, whatever item is held (a sacrifice is /sacrifice only). True: the event is consumed.</summary>
    private bool TryHandleFaithAltarInput(VoxelRaycastHit hit)
    {
        if (!IsTargetingFaithAltar(hit.VoxelX, hit.VoxelY, hit.VoxelZ)) return false;
        TriggerHeroPrayer();
        return true;
    }

    private int FindBackpackSlotOf(SimItemArchetypeId archetype)
    {
        if (_heroBackpack == null || archetype == SimItemArchetypeId.None) return -1;
        for (int i = 0; i < _heroBackpack.Capacity; i++)
        {
            if (_heroBackpack.IsSlotOccupied(i) && _heroBackpack.GetSlot(i).Archetype == archetype) return i;
        }
        return -1;
    }

    private bool CheckHeroAtAltar(string action)
    {
        if (!_faithAltarPlaced)
        {
            _commandChat?.AddLogMessage($"[color=#ffcc80]🙏 {action}:[/color] There is no altar in this world.");
            return false;
        }
        float distance = HeroDistanceToAltar();
        if (distance <= _faithSettings.AltarReachMeters) return true;
        _commandChat?.AddLogMessage($"[color=#ffcc80]🙏 {action}:[/color] Go to the altar beside the shrine. It is {distance:F1} m away (reach {_faithSettings.AltarReachMeters:F1} m).");
        return false;
    }

    /// <summary>Main thread: the Hero prays at the altar for one prayer session.</summary>
    private void TriggerHeroPrayer()
    {
        if (!CheckHeroAtAltar("Pray")) return;
        _cameraController?.TriggerHeroActionSwing();
        int ticks = Mathf.CeilToInt(_faithSettings.PrayerSessionSeconds * 60.0f);
        System.Threading.Interlocked.Exchange(ref _heroPrayerTicksLeft, ticks);
        _commandChat?.AddLogMessage($"[color=#ffe082]🙏 You pray at the altar[/color] for {_faithSettings.PrayerSessionSeconds:F0} s (devotion {_heroFaith.Devotion:F2}). Stay near the altar.");
        _lastMiningFeedback = $"[FAITH] Praying to the {_heroFaith.Meme} faith for {_faithSettings.PrayerSessionSeconds:F0} s.";
    }

    /// <summary>
    /// Main thread: the Hero offers one backpack item of the held kind. Its value and mass give power. The simulation
    /// worker takes the item from the backpack (it also puts mined drops in), so this only sends the request.
    /// </summary>
    private void TriggerFaithSacrifice()
    {
        if (!CheckHeroAtAltar("Sacrifice")) return;
        _cameraController?.TriggerHeroActionSwing();
        _heroArm?.TriggerSwing(0.25f);
        var held = GetActiveHeldSimItemArchetype();
        if (held == SimItemArchetypeId.None)
        {
            _commandChat?.AddLogMessage("[color=#ffcc80]🔥 Sacrifice:[/color] The held slot has no item kind. Hold an item that is in your backpack.");
            return;
        }
        _pendingFaithSacrifices.Enqueue(new FaithSacrificeRequest(held));
    }

    /// <summary>Simulation worker: takes one item of the requested kind from the backpack. False when there is none.</summary>
    private bool TryTakeFromHeroBackpack(SimItemArchetypeId archetype)
    {
        int slot = FindBackpackSlotOf(archetype);
        return slot >= 0 && _heroBackpack!.TryExtractItem(slot, out _);
    }

    /// <summary>
    /// Simulation worker, called right after the colonist job step. A colonist who ends a recreation walk at the shrine
    /// prays there for one session. A new job (for example a Commander order) ends the prayer.
    /// </summary>
    private void StepColonistPrayer(PawnJobKind priorJob)
    {
        if (!_faithAltarPlaced || !_creatureAgents[4].IsAlive) { _colonistPrayerTicksLeft = 0; return; }
        if (_colonistPrayerTicksLeft > 0)
        {
            if (_colonistJobDriver.CurrentJob != PawnJobKind.Idle) _colonistPrayerTicksLeft = 0;
            else _colonistPrayerTicksLeft--;
            return;
        }
        if (priorJob == PawnJobKind.SeekRecreation && _colonistJobDriver.CurrentJob == PawnJobKind.Idle &&
            SVector3.Distance(_creatureAgents[4].Position, _faithAltarCenter) <= _faithSettings.AltarReachMeters)
        {
            _colonistPrayerTicksLeft = Mathf.CeilToInt(_faithSettings.PrayerSessionSeconds * 60.0f);
            _faithRitualSession.Begin();
            _pendingSpeechBubbles.Enqueue(new SpeechBubbleEvent(ColonistEntityId, "🙏 \"Earth Forge, hear me. Keep the mountain strong.\"", "DogmaAligned", 3.5f));
            GD.Print($"[MainWorld] Faith: the colonist prays at the altar ({_creatureAgents[4].Position}), devotion {_colonistFaith.Devotion:F2}.");
        }
    }

    /// <summary>Simulation worker, 60 Hz: steps each faith reservoir, then does the sacrifices and blessings that were asked for.</summary>
    private void StepFaith()
    {
        if (!_faithAltarPlaced) return;
        ServiceFaithProofWound();
        bool heroAlive = !_heroHealth.IsDead;
        int heroTicks = System.Threading.Volatile.Read(ref _heroPrayerTicksLeft);
        if (heroTicks > _faithLastHeroTicks) _faithRitualSession.Begin(); // the Hero started a prayer session
        bool inReach = heroTicks > 0 && HeroDistanceToAltar() <= _faithSettings.AltarReachMeters;
        var heroPrayer = FaithPowerEngine.StepHeroPrayer(heroTicks, heroAlive, inReach, out int nextHeroTicks);
        // A new /pray of the main thread in this tick wins over the count of the worker.
        if (heroPrayer != HeroPrayerTick.NotPraying) System.Threading.Interlocked.CompareExchange(ref _heroPrayerTicksLeft, nextHeroTicks, heroTicks);
        bool heroPrays = FaithPowerEngine.PraysThisTick(heroPrayer);
        if (heroPrayer == HeroPrayerTick.Stopped)
        {
            _commandChat?.AddLogMessage("[color=#ffcc80]🙏 Your prayer stops:[/color] you left the altar.");
        }
        else if (heroPrayer == HeroPrayerTick.Ended)
        {
            _commandChat?.AddLogMessage($"[color=#ffe082]🙏 Your prayer ends.[/color] {_heroFaith.Meme} power: {ColonyFaithReservoir.Power:F1}.");
        }

        bool colonistAlive = _creatureAgents[4].IsAlive;
        for (int i = 1; i < _faithReservoirs.Length; i++)
        {
            var faith = (FaithMemeKind)i;
            var congregation = new FaithCongregationSample();
            if (colonistAlive) congregation.AddBeliever(in _colonistFaith, faith, IsColonistPraying);
            if (heroAlive) congregation.AddBeliever(in _heroFaith, faith, heroPrays);
            FaithPowerEngine.Step(ref _faithReservoirs[i], in _faithSettings, in congregation, 1);
        }

        while (_pendingFaithSacrifices.TryDequeue(out var offering))
        {
            if (!TryTakeFromHeroBackpack(offering.Item))
            {
                GD.Print($"[MainWorld] Faith: sacrifice of {offering.Item} refused on the worker: the backpack holds none.");
                _commandChat?.AddLogMessage($"[color=#ffcc80]🔥 Sacrifice:[/color] Your backpack holds no {offering.Item}. Hold an item that is in your backpack.");
                continue;
            }
            DwarvenTradeDepotStation.ResolveCommodityFromArchetype(offering.Item, out float value, out float massKg, out _);
            ref var reservoir = ref _faithReservoirs[(int)_heroFaith.Meme];
            double before = reservoir.Power;
            double gain = FaithPowerEngine.OfferSacrifice(ref reservoir, in _faithSettings, value, massKg);
            string line = $"Faith: sacrifice of {offering.Item} ({value:F0} coins, {massKg:F1} kg) taken on the worker (thread {System.Environment.CurrentManagedThreadId}, backpack items now {_heroBackpack?.ItemCount ?? -1}) adds {gain:F1} power. {reservoir.Meme} power {before:F1} -> {reservoir.Power:F1}.";
            GD.Print($"[MainWorld] {line}");
            _commandChat?.AddLogMessage($"[color=#ffab40]🔥 You lay {offering.Item} on the altar[/color] ({value:F0}☼, {massKg:F1} kg). It is gone from your backpack. +{gain:F1} power ({reservoir.Meme}: {reservoir.Power:F1}).");
        }

        while (_pendingFaithBlessings.TryDequeue(out var kind))
        {
            ApplyFaithBlessing(kind);
        }

        if (FaithPowerEngine.IsRitualTick(IsColonistPraying || heroPrays, (ulong)_currentSimMicroTick)) StepFaithRitual(heroPrays); // 1 Hz
        _faithLastHeroTicks = System.Threading.Volatile.Read(ref _heroPrayerTicksLeft);

        lock (_faithPublishLock) System.Array.Copy(_faithReservoirs, _faithReservoirsPublished, _faithReservoirs.Length);
    }

    /// <summary>
    /// Simulation worker, 1 Hz while a believer prays: the ritual. The praying believers ask by themselves for the
    /// blessing with the larger desire (urgency x strength), if the ritual rule says yes. Mending urgency comes from the
    /// health of each believer; Serenity urgency comes from the colonist mood.
    /// </summary>
    private void StepFaithRitual(bool heroPrays)
    {
        ref var reservoir = ref ColonyFaithReservoir;
        float mending = 0.0f;
        if (_heroFaith.Meme == reservoir.Meme) mending = MathF.Max(mending, FaithPowerEngine.MendingUrgency(in _heroHealth));
        if (_colonistFaith.Meme == reservoir.Meme && _creatureAgents[4].IsAlive) mending = MathF.Max(mending, FaithPowerEngine.MendingUrgency(in _colonistHealth));
        // Serenity urgency from the mood target: a blessing that was just granted lowers it at once.
        float blessingMood = _colonistMemoryPool.GetMoodOffsetOf(ThoughtMemoryDefId.DivineBlessing, _currentSimMicroTick);
        float serenity = _colonistFaith.Meme == reservoir.Meme && _creatureAgents[4].IsAlive ? FaithPowerEngine.SerenityUrgencyFromTarget(in _faithSettings, _colonistCurrentMood, blessingMood) : 0.0f;

        var kind = FaithPowerEngine.ChooseRitualBlessing(in reservoir, in _faithSettings, ref _faithRitualSession, mending, serenity, out float urgency, out float desire);
        if (kind == FaithBlessingKind.None) return;
        string who = IsColonistPraying ? (heroPrays ? "the colonist and the Hero" : "the colonist") : "the Hero";
        string line = $"Faith ritual: {who} at the altar ask for {kind} (urgency {urgency:P0}, power {reservoir.Power:F1}, desire {desire:F2} >= {_faithSettings.RitualAskThreshold:F2}).";
        GD.Print($"[MainWorld] {line}");
        _commandChat?.AddLogMessage($"[color=#ffe082]🙏 {line}[/color]");
        ApplyFaithBlessing(kind);
    }

    /// <summary>Simulation worker: one blessing of the colony faith. It spends power and changes the state that the mood and health systems read.</summary>
    private void ApplyFaithBlessing(FaithBlessingKind kind)
    {
        ref var reservoir = ref ColonyFaithReservoir;
        double powerBefore = reservoir.Power;
        if (!FaithPowerEngine.TryInvokeBlessing(ref reservoir, in _faithSettings, out double spent, out float strength))
        {
            string refusal = $"Faith: no {kind} blessing. The {reservoir.Meme} reservoir holds {powerBefore:F1} power; a blessing spends {_faithSettings.BlessingSpendFraction:P0} and needs at least {_faithSettings.BlessingMinimumSpend:F1}.";
            GD.Print($"[MainWorld] {refusal}");
            _commandChat?.AddLogMessage($"[color=#b0bec5]✨ {refusal}[/color] Pray or sacrifice to gather power.");
            return;
        }

        long tick = _currentSimMicroTick;
        string effect;
        if (kind == FaithBlessingKind.Serenity)
        {
            float points = FaithPowerEngine.SerenityMoodPoints(in _faithSettings, strength);
            float memoryBefore = _colonistMemoryPool.GetAggregateMoodOffset(tick);
            _colonistMemoryPool.AddMemory(ThoughtMemoryDefId.DivineBlessing, points, 0.0f, tick,
                (long)(_faithSettings.SerenityDurationSeconds * 60.0f), _faithSettings.SerenityHalfLifeSeconds * 60.0f);
            float memoryAfter = _colonistMemoryPool.GetAggregateMoodOffset(tick);
            effect = $"colonist thought mood {memoryBefore:+0.0;-0.0} -> {memoryAfter:+0.0;-0.0} points (mood now {_colonistCurrentMood * 100f:F0}%, it rises toward the new target)";
        }
        else
        {
            float heroBefore = _heroHealth.GetOverallHealthFraction();
            float heroPainBefore = _heroHealth.Pain;
            float colonistBefore = _colonistHealth.GetOverallHealthFraction();
            float healed = 0.0f;
            if (_heroFaith.Meme == reservoir.Meme) healed += FaithPowerEngine.ApplyMending(ref _heroHealth, in _faithSettings, strength);
            if (_colonistFaith.Meme == reservoir.Meme) healed += FaithPowerEngine.ApplyMending(ref _colonistHealth, in _faithSettings, strength);
            effect = $"Hero health {heroBefore:P0} -> {_heroHealth.GetOverallHealthFraction():P0} (pain {heroPainBefore:P0} -> {_heroHealth.Pain:P0}), colonist health {colonistBefore:P0} -> {_colonistHealth.GetOverallHealthFraction():P0}, {healed:F1} part HP back";
        }

        string summary = $"{kind} blessing of {reservoir.Meme}: spent {spent:F1} of {powerBefore:F1} power, strength {strength:P0}. {effect}.";
        GD.Print($"[MainWorld] Faith: {summary}");
        _commandChat?.AddLogMessage($"[color=#fff59d]✨ {summary}[/color]");
        TriggerAlertBanner($"✨ BLESSING OF {kind.ToString().ToUpperInvariant()}: the {reservoir.Meme} faith answers (strength {strength:P0})", FaithBannerSeconds, new Color(1.0f, 0.92f, 0.55f));
    }

    /// <summary>/faith, /pray, /sacrifice, /bless &lt;serenity|mending&gt;.</summary>
    private bool TryHandleFaithCommand(string verb, string[] parts)
    {
        switch (verb)
        {
            case "/faith":
                for (int i = 1; i < _faithReservoirsPublished.Length; i++)
                {
                    var r = ReadPublishedFaith((FaithMemeKind)i);
                    _commandChat?.AddLogMessage($"[color=#ffe082]🙏 {r.Meme}:[/color] power [b]{r.Power:F1}[/b] | in {r.LastInflowPerSecond:F3}/s, decay {r.LastDecayPerSecond:F3}/s | believers {r.LastBelieverCount}, praying {r.LastPrayingCount} | in total {r.TotalInflow:F1} (devotion {r.TotalDevotionInflow:F1}, prayer {r.TotalPrayerInflow:F1}, sacrifice {r.TotalSacrificeInflow:F1}), out {r.TotalOutflow:F1} | sacrifices {r.SacrificeCount}, blessings {r.BlessingCount}");
                }
                _commandChat?.AddLogMessage($"[color=#b0bec5]Altar: {(_faithAltarPlaced ? $"{HeroDistanceToAltar():F1} m away" : "none")}. Use /pray, /sacrifice (the held item), /bless serenity|mending.[/color]");
                return true;
            case "/pray":
                TriggerHeroPrayer();
                return true;
            case "/sacrifice":
                TriggerFaithSacrifice();
                return true;
            case "/bless":
            {
                string name = parts.Length >= 2 ? parts[1].ToLowerInvariant() : "";
                var kind = name switch
                {
                    "serenity" or "mood" => FaithBlessingKind.Serenity,
                    "mending" or "heal" or "healing" => FaithBlessingKind.Mending,
                    _ => FaithBlessingKind.None
                };
                if (kind == FaithBlessingKind.None)
                {
                    _commandChat?.AddLogMessage("[color=#b0bec5]Usage: /bless serenity (colonist mood) | /bless mending (heals the believers).[/color]");
                    return true;
                }
                _pendingFaithBlessings.Enqueue(kind);
                _commandChat?.AddLogMessage($"[color=#fff59d]✨ The faithful ask the {_colonistFaith.Meme} faith for {kind}...[/color]");
                return true;
            }
        }
        return false;
    }

    /// <summary>F3 debug overlay line of the colony faith.</summary>
    private string FaithOverlayLine()
    {
        var r = PublishedColonyFaith;
        string praying = IsColonistPraying ? (IsHeroPraying ? "colonist + Hero" : "colonist") : (IsHeroPraying ? "Hero" : "nobody");
        return $"Faith ({r.Meme}): Power {r.Power:F1} | +{r.LastInflowPerSecond:F2}/s, -{r.LastDecayPerSecond:F3}/s | Believers {r.LastBelieverCount}, praying: {praying} | Sacrifices {r.SacrificeCount}, Blessings {r.BlessingCount} [/faith /pray /sacrifice /bless]";
    }
}
