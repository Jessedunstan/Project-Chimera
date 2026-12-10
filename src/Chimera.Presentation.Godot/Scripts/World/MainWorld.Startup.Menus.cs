using Godot;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Director;
using Chimera.Narrative;
using Chimera.Presentation.Godot.UI;

namespace Chimera.Presentation.Godot.World;

/// <summary>
/// Game start: the hero menus, the command chat and the narrative director.
/// </summary>
public partial class MainWorld
{
    /// <summary>Adds the creative, hero inventory and architect menus with their event handlers.</summary>
    private void InitializeHeroMenus()
    {
        // 6. Initialize Unified Hybrid Menus
        _creativeMenu = new CreativeInventoryMenu { Name = "CreativeInventoryMenu" };
        _creativeMenu.OnMaterialSelected += (matId) =>
        {
            _creativeEquippedMaterial = matId;
            string matName = MaterialRegistry.GetMaterialName(matId);
            _lastMiningFeedback = $"Creative Equip: [{matName}] equipped for block placement! [Right-Click to place]";
            GD.Print($"[Chimera.Creative] Equipped {matName} ({matId})");
        };
        AddChild(_creativeMenu);

        _heroInventoryMenu = new HeroInventoryMenu { Name = "HeroInventoryMenu" };
        _heroInventoryMenu.OnHoneRequested += () =>
        {
            int idx = Math.Clamp(_activeHotbarSlot - 1, 0, 3);
            lock (_hotbarLock)
            {
                float massLostGrams = _hotbarSlots[idx].HoneSharpness();
                float massPct = (_hotbarSlots[idx].CurrentGeometry.MassKg / _hotbarSlots[idx].PristineGeometry.MassKg) * 100.0f;
                _lastMiningFeedback = $"Honed [{_activeHotbarSlot}] {_hotbarSlots[idx].Name} with Whetstone! Edge restored, head eroded -{massLostGrams:F2}g (Mass: {massPct:F1}%)";
            }
        };
        _heroInventoryMenu.OnReforgeRequested += () =>
        {
            int idx = Math.Clamp(_activeHotbarSlot - 1, 0, 3);
            lock (_hotbarLock)
            {
                if (_metalIngotInventory > 0)
                {
                    _metalIngotInventory--;
                    float priorMass = _hotbarSlots[idx].CurrentGeometry.MassKg;
                    _hotbarSlots[idx].ReforgeAtAnvil();
                    _lastMiningFeedback = $"Reforged [{_activeHotbarSlot}] {_hotbarSlots[idx].Name} at Anvil! Head mass restored ({priorMass:F3}kg -> {_hotbarSlots[idx].PristineGeometry.MassKg:F2}kg). Ingots left: {_metalIngotInventory}";
                }
                else
                {
                    _lastMiningFeedback = "Anvil Reforge failed: No refined metal ingots available!";
                }
            }
        };
        _heroInventoryMenu.OnHotbarSlotSelected += (slot) =>
        {
            _activeHotbarSlot = slot;
            SyncHeroArmEquippedTool();
            _lastMiningFeedback = $"Selected Hotbar Slot [{slot}] via Character Sheet";
        };
        _heroInventoryMenu.OnArmorSlotChanged += (slotKey, itemText) =>
        {
            if (slotKey == "Head")
            {
                bool isMask = itemText.Contains("Mask");
                _heroRespiratory.IsGasMaskEquipped = isMask;
                string status = isMask ? "Sealed! Airway filtered against toxic spores." : "Unsealed! Standard airway.";
                _commandChat?.AddLogMessage($"[color=#81d4fa]🤿 Equipment:[/color] Head slot equipped with [b]{itemText}[/b]. ({status})");
                TriggerAlertBanner($"Head Slot: {itemText}", 2.0f, new Color(0.3f, 0.8f, 1.0f));
            }
            else
            {
                _commandChat?.AddLogMessage($"[color=#ffd700]🥋 Equipment:[/color] {slotKey} slot equipped with [b]{itemText}[/b].");
                TriggerAlertBanner($"{slotKey}: {itemText}", 2.0f, new Color(0.9f, 0.8f, 0.4f));
            }
        };
        AddChild(_heroInventoryMenu);

        _architectMenu = new ArchitectMenu { Name = "ArchitectMenu" };
        _architectMenu.OnSelectionChanged += (selection) =>
        {
            _lastMiningFeedback = $"Architect Mode: Selected [{selection.Name}] | Left-Click terrain to apply";
        };
        AddChild(_architectMenu);
    }

    /// <summary>Adds the command chat.</summary>
    private void InitializeCommandChat()
    {
        // 6b. Minecraft-Style Command Chat (Law VIII)
        _commandChat = new MinecraftCommandChat { Name = "MinecraftCommandChat" };
        _commandChat.OnCommandExecuted += HandleChatCommand;
        _commandChat.OnChatToggled += (isOpen) =>
        {
            if (_cameraController != null)
            {
                _cameraController.IsUiModalOpen = isOpen || _isPaused;
            }
        };
        AddChild(_commandChat);
    }

    /// <summary>Makes the narrative event sink and the director orchestrator.</summary>
    private void InitializeNarrativeDirector()
    {
        // 7. Initialize Narrative Director Event Sink & Orchestrator
        _narrativeEventSink = new NarrativeEventSink();
        _directorOrchestrator = new DirectorOrchestrator(_narrativeEventSink, new OllamaClient(), DirectorMode.OllamaWithProceduralFallback);
        _directorOrchestrator.OnPerformanceScriptProduced += OnDirectorPerformanceScript;
    }
}
