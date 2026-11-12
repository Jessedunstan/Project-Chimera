using System;
using Godot;
using Chimera.Presentation.Godot.UI;

namespace Chimera.Presentation.Godot.Scenes;

/// <summary>
/// Standalone 3D Item Viewer & Pixel Art Gallery (No playable character required).
/// Dedicated asset inspection studio featuring interactive 3D turntable,
/// 32x32 pixel art icon grid, and Dwarf Fortress / RimWorld material metrics.
/// </summary>
public partial class StandaloneItemGalleryViewer : Control
{
    private ItemViewerGalleryModal _galleryModal = null!;

    public override void _Ready()
    {
        AnchorLeft = 0; AnchorRight = 1;
        AnchorTop = 0; AnchorBottom = 1;

        // Dark studio background
        var bg = new ColorRect
        {
            Color = new Color(0.02f, 0.03f, 0.05f, 1.0f),
            AnchorLeft = 0,
            AnchorRight = 1,
            AnchorTop = 0,
            AnchorBottom = 1
        };
        AddChild(bg);

        // Instantiate gallery modal in Standalone Mode
        _galleryModal = new ItemViewerGalleryModal { Name = "GalleryModal" };
        _galleryModal.SetStandaloneMode(true);
        AddChild(_galleryModal);

        _galleryModal.OnItemEquipped += (itemDef) =>
        {
            _galleryModal.ShowToast($"⚔️ Equipped {itemDef.DisplayName} in Preview Rig! (Press [V] to toggle First-Person Hand view)");
        };

        _galleryModal.OnBlueprintSelected += (bp) =>
        {
            _galleryModal.ShowToast($"📐 Blueprint '{bp.DisplayName}' selected in 3D!\n(Launch Master Specimen Hub [1] to stamp onto live terrain)");
        };

        // Force modal open immediately upon scene launch
        _galleryModal.OpenModal();

        // Closing the modal in standalone mode gracefully exits the app
        _galleryModal.OnGalleryClosed += () =>
        {
            GD.Print("[StandaloneItemGalleryViewer] Exiting asset studio...");
            GetTree().Quit();
        };

        GD.Print("[StandaloneItemGalleryViewer] Asset Studio Standalone Viewer loaded successfully (No avatar required)!");
    }

    public override void _UnhandledInput(InputEvent @event)
    {
        if (@event is InputEventKey keyEvent && keyEvent.Pressed && !keyEvent.Echo)
        {
            if (keyEvent.Keycode == Key.Escape)
            {
                GetTree().Quit();
            }
        }
    }
}
