using System.IO;
using Xunit;

namespace Chimera.Tests;

/// <summary>
/// Faith and held-item input rules in MainWorld (Godot code). The test reads the source text, because the input
/// handlers and the simulation worker hooks are Godot classes.
/// </summary>
public class FaithInputContractTests
{
    private static string WorldScript(string file)
    {
        string solutionDir = Path.GetFullPath(Path.Combine(System.AppContext.BaseDirectory, "..", "..", "..", "..", ".."));
        return File.ReadAllText(Path.Combine(solutionDir, "src", "Chimera.Presentation.Godot", "Scripts", "World", file)).Replace("\r\n", "\n");
    }

    /// <summary>The text of one method: from the signature to its closing brace at class level ("\n    }\n").</summary>
    private static string Method(string code, string signature)
    {
        int start = code.IndexOf(signature, System.StringComparison.Ordinal);
        Assert.True(start >= 0, $"'{signature}' is not in the source.");
        int end = code.IndexOf("\n    }\n", start + signature.Length, System.StringComparison.Ordinal);
        Assert.True(end > 0, $"The method '{signature}' has no closing brace.");
        return code[start..end];
    }

    /// <summary>Wiring check (source text): the behaviour is tested in FaithPowerReservoirTests.HeroPrayer_*.</summary>
    [Fact]
    public void WiringCheck_StepFaith_UsesTheCoreHeroPrayerRule()
    {
        string step = Method(WorldScript("MainWorld.Faith.cs"), "private void StepFaith()");
        Assert.Contains("FaithPowerEngine.StepHeroPrayer(", step);
        Assert.Contains("congregation.AddBeliever(in _heroFaith, faith, heroPrays)", step);
        Assert.Contains("FaithPowerEngine.IsRitualTick(", step);
    }

    [Fact]
    public void Sacrifice_MainThreadOnlySendsTheRequest_TheWorkerTakesTheItem()
    {
        string faith = WorldScript("MainWorld.Faith.cs");
        string trigger = Method(faith, "private void TriggerFaithSacrifice()");
        Assert.DoesNotContain("_heroBackpack", trigger);
        Assert.DoesNotContain("TryExtractItem", trigger);
        Assert.Contains("_pendingFaithSacrifices.Enqueue", trigger);
        Assert.Contains("TryTakeFromHeroBackpack(offering.Item)", Method(faith, "private void StepFaith()"));
    }

    [Fact]
    public void RightClickOnTheAltar_AlwaysPrays_AndNeverTakesTheHeldItem()
    {
        string altar = Method(WorldScript("MainWorld.Faith.cs"), "private bool TryHandleFaithAltarInput(");
        Assert.Contains("TriggerHeroPrayer();", altar);
        Assert.DoesNotContain("TriggerFaithSacrifice", altar);
        Assert.DoesNotContain("_heroBackpack", altar);
    }

    [Fact]
    public void EatingInOpenAir_TakesTheItemFromTheBackpackOnTheWorker_BeforeStaminaRises()
    {
        string input = WorldScript("MainWorld.Input.Interactions.cs");
        string handler = Method(input, "private bool TryHandleEntityAndItemTargetInput(");
        Assert.DoesNotContain("_heroStaminaCurrent", handler); // no free stamina from the input handler
        Assert.Contains("_pendingHeroFoodRequests.Enqueue", handler);
        Assert.Contains("TryTakeFromHeroBackpack(food.Item)", Method(input, "private void StepHeroFoodRequests()"));
        Assert.Contains("StepHeroFoodRequests();", WorldScript("MainWorld.SimulationWorker.cs"));
        Assert.Contains("ApplyEatenHeroFood();", WorldScript("MainWorld.HeroPhysics.cs"));
    }

    [Fact]
    public void ColonistHealWithNoHandler_FallsThroughToTheDialogue()
    {
        string handler = Method(WorldScript("MainWorld.Input.Interactions.cs"), "private bool TryHandleEntityAndItemTargetInput(");
        int heal = handler.IndexOf("case SimItemActionDispatcher.ItemActionOutcomeKind.ColonistHeal:", System.StringComparison.Ordinal);
        int dialogue = handler.IndexOf("TriggerColonistDialogue(_targetedEntityId);", heal, System.StringComparison.Ordinal);
        Assert.True(heal > 0 && dialogue > heal);
        string healCase = handler[heal..dialogue];
        // Each handled item returns inside its own branch; the case itself ends with break, not with return true.
        Assert.Equal(3, System.Text.RegularExpressions.Regex.Matches(healCase, @"\{ Trigger\w+\(\); return true; \}").Count);
        Assert.Contains("break;", healCase);
    }

    /// <summary>Wiring check (source text): the depot trade asks the worker to take the item; the rules are tested in TradeOfferRulesTests.</summary>
    [Fact]
    public void WiringCheck_TradeDepot_TakesTheItemOnTheWorker_AndWarnsBeforeATabooOffer()
    {
        string interactions = WorldScript("MainWorld.Interactions.cs");
        string trigger = Method(interactions, "private void TriggerTradeDepotInteraction(");
        Assert.Contains("DfTradeAndDiplomacyEngine.ShouldWarnInsteadOfOffering(", trigger);
        Assert.DoesNotContain("TryExecuteTrade", trigger);
        Assert.Contains("_pendingTradeOffers.Enqueue(held)", trigger);
        Assert.Contains("TryExtractFirstOf(offered", Method(interactions, "private void StepHeroTradeRequests()"));
        Assert.Contains("StepHeroTradeRequests();", WorldScript("MainWorld.SimulationWorker.cs"));
        Assert.Contains("ApplyTakenTradeOffers();", WorldScript("MainWorld.HeroPhysics.cs"));
    }
}
