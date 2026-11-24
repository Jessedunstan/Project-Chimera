using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

namespace Chimera.Presentation.Godot.UI;

/// <summary>
/// Unmanaged descriptor for a console command and its categorization.
/// </summary>
public record CommandDescriptor(
    string Command,
    string Usage,
    string Description,
    string Category,
    string Example = ""
);

/// <summary>
/// Minecraft-Style Command Chat Overlay [T] / [/] with Categorized Down-Arrow Command Palette.
/// Strictly enforces Law VIII (Anti-Fake-Control Mandate):
/// All out-of-game simulation overrides, scenario triggers, and camera jumps pass through
/// this Command Chat or clickable UI overlays, never polluting character locomotion keys.
///
/// Features:
/// - Categorized Command Palette: hitting [Down Arrow] displays all commands grouped into
///   World & Geology, Hydrology, Physics, Avatar & Kinematics, Visuals, and System.
/// - Live Substring & Keyword Filtering as the user types.
/// - Keyboard navigation: [Up / Down Arrows] to navigate, [Tab / Enter] to auto-complete, [ESC] to dismiss.
/// - Clean dark glass aesthetic with category badge headers.
/// </summary>
public partial class MinecraftCommandChat : Control
{
    private PanelContainer _inputPanel = null!;
    private LineEdit _inputEdit = null!;
    private RichTextLabel _historyLabel = null!;
    private PanelContainer _historyPanel = null!;

    // Categorized Command Palette Popup
    private PanelContainer _palettePanel = null!;
    private ScrollContainer _paletteScroll = null!;
    private VBoxContainer _paletteList = null!;
    private bool _isPaletteOpen = false;
    private int _selectedPaletteIndex = -1;
    private readonly List<CommandItemView> _visibleCommandViews = new();

    private readonly List<string> _history = new();
    private const int MaxHistoryLines = 8;
    private bool _isOpen = false;

    public bool IsOpen => _isOpen;

    public event Action<string>? OnCommandExecuted;

    // Master Catalog of Categorized Commands
    private static readonly List<CommandDescriptor> MasterCommands = new()
    {
        // 🌍 World & Geology
        new("/seed", "/seed [number|text]", "Inspect or switch procedural world seed across 64-bit space", "🌍 World & Geology", "/seed 1337"),
        new("/formation", "/formation <lake|canyon|cavern|aquifer|caldera|spire>", "Teleport to authentic geological formation in Seed 1337UL", "🌍 World & Geology", "/formation lake"),
        new("/macro", "/macro", "Inspect Continentalness, Erosion, and Relief noise", "🌍 World & Geology"),
        new("/slice", "/slice <height>", "Set Dwarf Fortress Z-level slicing cutaway plane", "🌍 World & Geology", "/slice 64"),
        new("/spillway", "/spillway", "Highlight depression lake saddle pass spillway breach", "🌍 World & Geology"),
        new("/time", "/time <day|noon|sunset|night>", "Advance world sun angle and day/night cycle", "🌍 World & Geology", "/time noon"),

        // 🧪 Proving Ground Scenarios (Design Lab & Sovereign R&D)
        new("/test", "/test <dam|debris|magma|troglodytes|forge|brewery|farming|spire>", "Execute authentic in-world proving ground scenario on dedicated test seed", "🧪 Proving Grounds", "/test dam"),
        new("/scenario", "/scenario <01..15>", "Switch active 3D Proving Ground in infinite real-seed world", "🧪 Proving Grounds", "/scenario 01_hydrology"),
        new("/dam", "/dam", "Spawn/reset authentic dual-material dam across gorge lake outflow", "🧪 Proving Grounds"),
        new("/breach", "/breach", "Mine breach channel through dam to trigger continuous lake flood", "🧪 Proving Grounds"),

        // 🌊 Hydrology & Fluids
        new("/surge", "/surge", "Trigger pressurized aquifer reservoir breach surge", "🌊 Hydrology & Fluids"),
        new("/drain", "/drain", "Step steepest-descent fluvial drainage accumulation", "🌊 Hydrology & Fluids"),
        new("/flood", "/flood <volume>", "Discharge continuous water volume into lowest sink", "🌊 Hydrology & Fluids", "/flood 128"),
        new("/dry", "/dry", "Evaporate standing surface fluids in local sector", "🌊 Hydrology & Fluids"),

        // 🔬 Physics & Atmosphere
        new("/steam", "/steam", "Vent high-pressure geothermal steam geyser plume", "🔬 Physics & Atmosphere"),
        new("/magma", "/magma", "Trigger subterranean magma caldera thermal pulse", "🔬 Physics & Atmosphere"),
        new("/cavein", "/cavein", "Trigger structural cantilever overhang shear collapse", "🔬 Physics & Atmosphere"),
        new("/fracture", "/fracture", "Apply progressive kinetic striker stress cracking", "🔬 Physics & Atmosphere"),

        // 👤 Avatar & Kinematics
        new("/camera", "/camera <fp|orbit>", "Swap between Hero First-Person and Commander Orbit [V]", "👤 Avatar & Kinematics", "/camera fp"),
        new("/speed", "/speed <multiplier>", "Adjust avatar walking locomotion speed multiplier", "👤 Avatar & Kinematics", "/speed 2.0"),
        new("/tp", "/tp <x> <y> <z>", "Teleport avatar to authoritative world coordinates", "👤 Avatar & Kinematics", "/tp 0 75 0"),
        new("/spawn", "/spawn", "Reset avatar to surface elevation with 2-block clearance", "👤 Avatar & Kinematics"),

        // 🧠 Psychology & Mentorship
        new("/teach", "/teach", "Trigger an Elder Dwarf teaching session (cognitive fatigue & joy habit formation)", "🧠 Psychology & Mentorship"),
        new("/lesson", "/lesson", "Inspect active apprentice lesson status, habit strength, and joy accumulator", "🧠 Psychology & Mentorship"),

        // 👁️ Visuals & Overlays
        new("/wireframe", "/wireframe", "Toggle polygon wireframe mesh overlay [F1]", "👁️ Visuals & Overlays"),
        new("/vectors", "/vectors", "Toggle hydrological drainage runoff vector lines [F2]", "👁️ Visuals & Overlays"),
        new("/lithology", "/lithology", "Toggle geological lithology & talus angle-of-repose tint [F3]", "👁️ Visuals & Overlays"),
        new("/fow", "/fow", "Toggle subterranean Fog of War & memory culling", "👁️ Visuals & Overlays"),

        // ⚙️ System & Lab Controls
        new("/help", "/help [category]", "Print full categorized command dictionary into log", "⚙️ System & Lab Controls", "/help world"),
        new("/clear", "/clear", "Clear command chat log history lines", "⚙️ System & Lab Controls"),
        new("/fps", "/fps", "Display 60Hz tick telemetry, frame budget & GC allocs", "⚙️ System & Lab Controls"),
        new("/capture", "/capture [filename]", "Capture high-resolution GPU proof screenshot [F12]", "⚙️ System & Lab Controls", "/capture proof.png"),
        new("/quit", "/quit", "Gracefully terminate the current session", "⚙️ System & Lab Controls")
    };

    public override void _Ready()
    {
        // Anchor to bottom-left
        AnchorLeft = 0.0f;
        AnchorRight = 0.0f;
        AnchorTop = 1.0f;
        AnchorBottom = 1.0f;

        OffsetLeft = 16f;
        OffsetBottom = -84f;

        // 1. History Log Panel
        _historyPanel = new PanelContainer
        {
            Position = new Vector2(0, -180),
            Size = new Vector2(460, 140)
        };
        var historyStyle = new StyleBoxFlat
        {
            BgColor = new Color(0.04f, 0.06f, 0.09f, 0.70f),
            CornerRadiusBottomLeft = 4,
            CornerRadiusBottomRight = 4,
            CornerRadiusTopLeft = 4,
            CornerRadiusTopRight = 4,
            ContentMarginLeft = 8,
            ContentMarginRight = 8,
            ContentMarginTop = 6,
            ContentMarginBottom = 6
        };
        _historyPanel.AddThemeStyleboxOverride("panel", historyStyle);
        AddChild(_historyPanel);

        _historyLabel = new RichTextLabel
        {
            BbcodeEnabled = true,
            FitContent = true,
            ScrollActive = false,
            CustomMinimumSize = new Vector2(444, 128)
        };
        _historyLabel.AddThemeFontSizeOverride("normal_font_size", 12);
        _historyPanel.AddChild(_historyLabel);

        // 2. Categorized Command Palette Popup (Above Input Bar)
        _palettePanel = new PanelContainer
        {
            Position = new Vector2(0, -290),
            Size = new Vector2(460, 248),
            Visible = false
        };
        var paletteStyle = new StyleBoxFlat
        {
            BgColor = new Color(0.06f, 0.09f, 0.14f, 0.94f),
            BorderWidthBottom = 2,
            BorderWidthLeft = 2,
            BorderWidthRight = 2,
            BorderWidthTop = 2,
            BorderColor = new Color(0.18f, 0.65f, 0.95f, 0.85f),
            CornerRadiusBottomLeft = 6,
            CornerRadiusBottomRight = 6,
            CornerRadiusTopLeft = 6,
            CornerRadiusTopRight = 6,
            ContentMarginLeft = 8,
            ContentMarginRight = 8,
            ContentMarginTop = 8,
            ContentMarginBottom = 8
        };
        _palettePanel.AddThemeStyleboxOverride("panel", paletteStyle);
        AddChild(_palettePanel);

        _paletteScroll = new ScrollContainer
        {
            CustomMinimumSize = new Vector2(444, 232),
            HorizontalScrollMode = ScrollContainer.ScrollMode.ShowNever
        };
        _palettePanel.AddChild(_paletteScroll);

        _paletteList = new VBoxContainer();
        _paletteScroll.AddChild(_paletteList);

        // 3. Input Line Panel
        _inputPanel = new PanelContainer
        {
            Position = new Vector2(0, -36),
            Size = new Vector2(460, 32),
            Visible = false
        };
        var inputStyle = new StyleBoxFlat
        {
            BgColor = new Color(0.08f, 0.12f, 0.18f, 0.96f),
            BorderWidthBottom = 2,
            BorderWidthLeft = 2,
            BorderWidthRight = 2,
            BorderWidthTop = 2,
            BorderColor = new Color(0.25f, 0.55f, 0.95f, 0.9f),
            CornerRadiusBottomLeft = 4,
            CornerRadiusBottomRight = 4,
            CornerRadiusTopLeft = 4,
            CornerRadiusTopRight = 4,
            ContentMarginLeft = 6,
            ContentMarginRight = 6
        };
        _inputPanel.AddThemeStyleboxOverride("panel", inputStyle);
        AddChild(_inputPanel);

        _inputEdit = new LineEdit
        {
            PlaceholderText = "Type command (/help, or press [↓ Down Arrow] for organized menu)...",
            CustomMinimumSize = new Vector2(444, 28)
        };
        _inputEdit.AddThemeFontSizeOverride("font_size", 12);
        _inputEdit.TextSubmitted += OnTextSubmitted;
        _inputEdit.TextChanged += OnInputTextChanged;
        _inputEdit.GuiInput += OnInputEditGuiInput;
        _inputPanel.AddChild(_inputEdit);

        AddLogMessage("[color=#00e5ff][System][/color] Command Chat online. Press [b][T][/b] or [b][/][/b], then hit [b][↓ Down Arrow][/b] for categorized command menu.");
    }

    public override void _Input(InputEvent @event)
    {
        if (@event is InputEventKey keyEvent && keyEvent.Pressed && !keyEvent.Echo)
        {
            if (!_isOpen)
            {
                if (keyEvent.Keycode == Key.T)
                {
                    OpenChat("");
                    GetViewport().SetInputAsHandled();
                }
                else if (keyEvent.Keycode == Key.Slash)
                {
                    OpenChat("/");
                    GetViewport().SetInputAsHandled();
                }
            }
            else
            {
                if (keyEvent.Keycode == Key.Escape)
                {
                    if (_isPaletteOpen)
                    {
                        ClosePalette();
                    }
                    else
                    {
                        CloseChat();
                    }
                    GetViewport().SetInputAsHandled();
                }
            }
        }
    }

    private void OnInputEditGuiInput(InputEvent @event)
    {
        if (@event is InputEventKey keyEvent && keyEvent.Pressed)
        {
            if (keyEvent.Keycode == Key.Down)
            {
                if (!_isPaletteOpen)
                {
                    OpenPalette();
                    _selectedPaletteIndex = 0;
                    UpdatePaletteSelection();
                }
                else
                {
                    if (_visibleCommandViews.Count > 0)
                    {
                        _selectedPaletteIndex = (_selectedPaletteIndex + 1) % _visibleCommandViews.Count;
                        UpdatePaletteSelection();
                    }
                }
                GetViewport().SetInputAsHandled();
            }
            else if (keyEvent.Keycode == Key.Up)
            {
                if (_isPaletteOpen && _visibleCommandViews.Count > 0)
                {
                    _selectedPaletteIndex--;
                    if (_selectedPaletteIndex < 0) _selectedPaletteIndex = _visibleCommandViews.Count - 1;
                    UpdatePaletteSelection();
                    GetViewport().SetInputAsHandled();
                }
            }
            else if (keyEvent.Keycode == Key.Tab)
            {
                if (_isPaletteOpen && _selectedPaletteIndex >= 0 && _selectedPaletteIndex < _visibleCommandViews.Count)
                {
                    AutoCompleteCommand(_visibleCommandViews[_selectedPaletteIndex].Descriptor);
                    GetViewport().SetInputAsHandled();
                }
                else if (!_isPaletteOpen)
                {
                    OpenPalette();
                    _selectedPaletteIndex = 0;
                    UpdatePaletteSelection();
                    GetViewport().SetInputAsHandled();
                }
            }
        }
    }

    private void OnInputTextChanged(string newText)
    {
        if (_isOpen)
        {
            RefreshPalette(newText);
        }
    }

    public void OpenChat(string initialText = "")
    {
        _isOpen = true;
        _inputPanel.Visible = true;
        _inputEdit.Text = initialText;
        _inputEdit.CaretColumn = initialText.Length;
        _inputEdit.GrabFocus();

        // Release mouse capture for typing
        Input.MouseMode = Input.MouseModeEnum.Visible;

        // If opened with '/', immediately open palette
        if (initialText == "/")
        {
            OpenPalette();
        }
        else
        {
            ClosePalette();
        }
    }

    public void CloseChat()
    {
        _isOpen = false;
        _inputPanel.Visible = false;
        ClosePalette();
        _inputEdit.ReleaseFocus();
        _inputEdit.Text = "";

        // Recapture mouse for hero walking
        Input.MouseMode = Input.MouseModeEnum.Captured;
    }

    private void OpenPalette()
    {
        _isPaletteOpen = true;
        _palettePanel.Visible = true;
        RefreshPalette(_inputEdit.Text);
    }

    private void ClosePalette()
    {
        _isPaletteOpen = false;
        _palettePanel.Visible = false;
        _selectedPaletteIndex = -1;
    }

    private void RefreshPalette(string query)
    {
        // Clear children
        foreach (Node child in _paletteList.GetChildren())
        {
            child.QueueFree();
        }
        _visibleCommandViews.Clear();

        string filter = query.Trim().TrimStart('/').ToLowerInvariant();

        // Group master commands by category
        var categories = MasterCommands
            .GroupBy(c => c.Category)
            .ToList();

        int itemIndex = 0;

        foreach (var group in categories)
        {
            var matching = group.Where(c =>
                string.IsNullOrEmpty(filter) ||
                c.Command.ToLowerInvariant().Contains(filter) ||
                c.Description.ToLowerInvariant().Contains(filter) ||
                c.Category.ToLowerInvariant().Contains(filter)
            ).ToList();

            if (matching.Count == 0) continue;

            // Category Header with pill design
            var catHeader = new Label
            {
                Text = $"  {group.Key.ToUpperInvariant()}  ",
                Modulate = new Color(0.20f, 0.85f, 1.0f)
            };
            catHeader.AddThemeFontSizeOverride("font_size", 11);
            _paletteList.AddChild(catHeader);

            foreach (var cmd in matching)
            {
                var view = new CommandItemView(cmd, itemIndex, this);
                _paletteList.AddChild(view);
                _visibleCommandViews.Add(view);
                itemIndex++;
            }

            // Separator between categories
            var spacer = new Control { CustomMinimumSize = new Vector2(0, 4) };
            _paletteList.AddChild(spacer);
        }

        if (_visibleCommandViews.Count > 0)
        {
            if (_selectedPaletteIndex < 0 || _selectedPaletteIndex >= _visibleCommandViews.Count)
            {
                _selectedPaletteIndex = 0;
            }
            UpdatePaletteSelection();
            _palettePanel.Visible = true;
        }
        else
        {
            var emptyLabel = new Label
            {
                Text = "  No matching commands found. Type /help for all.",
                Modulate = new Color(0.6f, 0.6f, 0.7f)
            };
            emptyLabel.AddThemeFontSizeOverride("font_size", 11);
            _paletteList.AddChild(emptyLabel);
        }
    }

    private void UpdatePaletteSelection()
    {
        for (int i = 0; i < _visibleCommandViews.Count; i++)
        {
            _visibleCommandViews[i].SetSelected(i == _selectedPaletteIndex);
        }

        // Scroll to keep selected item in view
        if (_selectedPaletteIndex >= 0 && _selectedPaletteIndex < _visibleCommandViews.Count)
        {
            var view = _visibleCommandViews[_selectedPaletteIndex];
            _paletteScroll.EnsureControlVisible(view);
        }
    }

    public void AutoCompleteCommand(CommandDescriptor cmd)
    {
        string fill = cmd.Command + " ";
        _inputEdit.Text = fill;
        _inputEdit.CaretColumn = fill.Length;
        ClosePalette();
        _inputEdit.GrabFocus();
    }

    private void OnTextSubmitted(string text)
    {
        string raw = text.Trim();

        // If palette is open and user presses enter with a selected command that is different from text
        if (_isPaletteOpen && _selectedPaletteIndex >= 0 && _selectedPaletteIndex < _visibleCommandViews.Count)
        {
            var selected = _visibleCommandViews[_selectedPaletteIndex].Descriptor;
            if (!raw.StartsWith(selected.Command, StringComparison.OrdinalIgnoreCase))
            {
                AutoCompleteCommand(selected);
                return;
            }
        }

        CloseChat();

        if (string.IsNullOrWhiteSpace(raw))
            return;

        AddLogMessage($"[color=#ffd700]>[/color] {raw}");

        // Intercept built-in commands
        if (raw.Equals("/help", StringComparison.OrdinalIgnoreCase))
        {
            PrintHelp();
            return;
        }
        if (raw.Equals("/clear", StringComparison.OrdinalIgnoreCase))
        {
            _history.Clear();
            _historyLabel.Text = "";
            return;
        }

        OnCommandExecuted?.Invoke(raw);
    }

    private void PrintHelp()
    {
        AddLogMessage("[b][color=#00e5ff]--- CHIMERA COMMAND DIRECTORY ---[/color][/b]");
        var categories = MasterCommands.GroupBy(c => c.Category);
        foreach (var cat in categories)
        {
            AddLogMessage($"[color=#00e676]{cat.Key}:[/color]");
            foreach (var cmd in cat)
            {
                AddLogMessage($"  [b]{cmd.Usage}[/b] - [color=#aaaaaa]{cmd.Description}[/color]");
            }
        }
    }

    public void AddLogMessage(string bbcodeMessage)
    {
        _history.Add(bbcodeMessage);
        if (_history.Count > MaxHistoryLines)
        {
            _history.RemoveAt(0);
        }

        _historyLabel.Text = string.Join("\n", _history);
    }

    /// <summary>
    /// Interactive single row widget for a command in the categorized palette.
    /// </summary>
    private partial class CommandItemView : PanelContainer
    {
        public readonly CommandDescriptor Descriptor;
        public readonly int Index;
        private readonly MinecraftCommandChat _parent;
        private readonly StyleBoxFlat _style;
        private readonly Label _cmdLabel;
        private readonly Label _descLabel;

        public CommandItemView(CommandDescriptor desc, int index, MinecraftCommandChat parent)
        {
            Descriptor = desc;
            Index = index;
            _parent = parent;

            _style = new StyleBoxFlat
            {
                BgColor = new Color(0.10f, 0.14f, 0.20f, 0.5f),
                CornerRadiusBottomLeft = 3,
                CornerRadiusBottomRight = 3,
                CornerRadiusTopLeft = 3,
                CornerRadiusTopRight = 3,
                ContentMarginLeft = 6,
                ContentMarginRight = 6,
                ContentMarginTop = 3,
                ContentMarginBottom = 3
            };
            AddThemeStyleboxOverride("panel", _style);

            var hbox = new HBoxContainer();
            AddChild(hbox);

            _cmdLabel = new Label
            {
                Text = desc.Usage,
                Modulate = new Color(1.0f, 0.85f, 0.25f),
                CustomMinimumSize = new Vector2(170, 0)
            };
            _cmdLabel.AddThemeFontSizeOverride("font_size", 11);
            hbox.AddChild(_cmdLabel);

            _descLabel = new Label
            {
                Text = desc.Description,
                Modulate = new Color(0.75f, 0.80f, 0.88f),
                ClipText = true,
                CustomMinimumSize = new Vector2(240, 0)
            };
            _descLabel.AddThemeFontSizeOverride("font_size", 10);
            hbox.AddChild(_descLabel);

            MouseEntered += OnMouseEntered;
            GuiInput += OnGuiInput;
        }

        public void SetSelected(bool selected)
        {
            if (selected)
            {
                _style.BgColor = new Color(0.18f, 0.45f, 0.85f, 0.85f);
                _style.BorderWidthLeft = 2;
                _style.BorderColor = new Color(0.40f, 0.85f, 1.0f);
                _cmdLabel.Modulate = new Color(1.0f, 1.0f, 1.0f);
            }
            else
            {
                _style.BgColor = new Color(0.10f, 0.14f, 0.20f, 0.5f);
                _style.BorderWidthLeft = 0;
                _cmdLabel.Modulate = new Color(1.0f, 0.85f, 0.25f);
            }
        }

        private void OnMouseEntered()
        {
            _parent._selectedPaletteIndex = Index;
            _parent.UpdatePaletteSelection();
        }

        private void OnGuiInput(InputEvent @event)
        {
            if (@event is InputEventMouseButton mb && mb.Pressed && mb.ButtonIndex == MouseButton.Left)
            {
                _parent.AutoCompleteCommand(Descriptor);
            }
        }
    }
}
