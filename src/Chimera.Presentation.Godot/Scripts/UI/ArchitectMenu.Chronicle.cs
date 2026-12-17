using System;
using Godot;
using Chimera.Core.Logistics;
using Chimera.Core.Macro.History;
using Chimera.Core.Micro.Social;
using GColor = Godot.Color;

namespace Chimera.Presentation.Godot.UI;

/// <summary>
/// Header summary metrics for the Diegetic In-World Chronicle / Broadsheet panel.
/// </summary>
public readonly record struct ChronicleBroadsheetHeader(
    int SpanYears,
    string EraName,
    uint CurrentDayIndex,
    int LivingRealms,
    int TotalRealmsRose,
    int TotalRealmsFell,
    int ArtifactCount,
    int SpireCount,
    int OutsidersWithSkyTech,
    int LedgerEventCount,
    ulong TotalNotesExchanged,
    int CultureSeekingCount);

/// <summary>
/// Diegetic In-World Chronicle / Broadsheet UI panel inside <see cref="ArchitectMenu"/>.
/// Styled with the 8px grid (8/16) and Commander HUD palette (#111317..#D9534F).
/// Accessible via [V] Commander Mode dock button [📰 Chronicle] and /chronicle in Command Chat.
/// </summary>
public partial class ArchitectMenu
{
    private PanelContainer _chroniclePanel = null!;
    private Label _chronicleStatusBadge = null!;
    private VBoxContainer _chronicleHeadlinesContainer = null!;
    private VBoxContainer _chronicleAnnalsContainer = null!;
    private VBoxContainer _chronicleNotesContainer = null!;
    private VBoxContainer _chronicleMoraleContainer = null!;
    private long _lastRenderedChronicleVersion = -1;

    public bool IsChronicleOpen => _chroniclePanel != null && _chroniclePanel.Visible;

    private void BuildChroniclePanel()
    {
        _chroniclePanel = new PanelContainer
        {
            Visible = false,
            AnchorLeft = 0.02f,
            AnchorRight = 0.98f,
            AnchorTop = 0.0f,
            AnchorBottom = 0.96f,
            OffsetTop = 136,
            ClipContents = true,
            MouseFilter = MouseFilterEnum.Stop
        };
        _chroniclePanel.AddThemeStyleboxOverride("panel", MakePanelStyle(ColorBase, ColorBorder, 2, GridPad, GridPad, 6));
        AddChild(_chroniclePanel);

        var rootVbox = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill, SizeFlagsVertical = SizeFlags.ExpandFill };
        rootVbox.AddThemeConstantOverride("separation", GridPad);
        _chroniclePanel.AddChild(rootVbox);

        // Masthead bar
        var headerBar = new HBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        headerBar.AddThemeConstantOverride("separation", GridUnit);
        rootVbox.AddChild(headerBar);

        var titleLbl = new Label
        {
            Text = "📰 THE DEEP-DELVE BROADSHEET // DIEGETIC WORLD CHRONICLE",
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            CustomMinimumSize = new Vector2(1, 0),
            ClipText = true
        };
        titleLbl.AddThemeFontSizeOverride("font_size", 15);
        titleLbl.AddThemeColorOverride("font_color", ColorText);
        headerBar.AddChild(titleLbl);

        _chronicleStatusBadge = new Label
        {
            Text = "YEAR 2000 · DAY 0 · NOTES: 0 · TAVERN-SEEKING: 0"
        };
        _chronicleStatusBadge.AddThemeFontSizeOverride("font_size", 12);
        _chronicleStatusBadge.AddThemeColorOverride("font_color", ColorAction);
        headerBar.AddChild(_chronicleStatusBadge);

        var closeBtn = new Button { Text = "✕" };
        StyleButton(closeBtn, ColorElevated, ColorBorder, ColorText);
        closeBtn.Pressed += CloseChroniclePanel;
        headerBar.AddChild(closeBtn);

        // Two-column broadsheet body (Left: Headlines + Annals; Right: Peer Notes + Emergent Morale Meter)
        var columns = new HBoxContainer
        {
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            SizeFlagsVertical = SizeFlags.ExpandFill
        };
        columns.AddThemeConstantOverride("separation", GridGap);
        rootVbox.AddChild(columns);

        // Left Column
        var leftPanel = new PanelContainer
        {
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            SizeFlagsStretchRatio = 1.05f,
            SizeFlagsVertical = SizeFlags.ExpandFill,
            CustomMinimumSize = new Vector2(1, 0),
            ClipContents = true
        };
        leftPanel.AddThemeStyleboxOverride("panel", MakePanelStyle(ColorSurface, ColorBorder, 1, GridPad, GridPad, 6));
        columns.AddChild(leftPanel);

        var leftVbox = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill, SizeFlagsVertical = SizeFlags.ExpandFill };
        leftVbox.AddThemeConstantOverride("separation", GridUnit);
        leftPanel.AddChild(leftVbox);

        var headlinesHdr = new Label { Text = "LIVE COLONY BROADSHEET & MILESTONES" };
        headlinesHdr.AddThemeFontSizeOverride("font_size", 12);
        headlinesHdr.AddThemeColorOverride("font_color", ColorText);
        leftVbox.AddChild(headlinesHdr);

        var headlinesScroll = new ScrollContainer
        {
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            SizeFlagsVertical = SizeFlags.ExpandFill,
            SizeFlagsStretchRatio = 1.15f,
            HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled
        };
        leftVbox.AddChild(headlinesScroll);

        _chronicleHeadlinesContainer = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        _chronicleHeadlinesContainer.AddThemeConstantOverride("separation", GridUnit);
        headlinesScroll.AddChild(_chronicleHeadlinesContainer);

        var annalsHdr = new Label { Text = "WORLD ANNALS // ERAS, REALMS & FORGED ARTIFACTS" };
        annalsHdr.AddThemeFontSizeOverride("font_size", 12);
        annalsHdr.AddThemeColorOverride("font_color", ColorMuted);
        leftVbox.AddChild(annalsHdr);

        var annalsScroll = new ScrollContainer
        {
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            SizeFlagsVertical = SizeFlags.ExpandFill,
            SizeFlagsStretchRatio = 0.85f,
            HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled
        };
        leftVbox.AddChild(annalsScroll);

        _chronicleAnnalsContainer = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        _chronicleAnnalsContainer.AddThemeConstantOverride("separation", GridUnit);
        annalsScroll.AddChild(_chronicleAnnalsContainer);

        // Right Column
        var rightPanel = new PanelContainer
        {
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            SizeFlagsStretchRatio = 0.95f,
            SizeFlagsVertical = SizeFlags.ExpandFill,
            CustomMinimumSize = new Vector2(1, 0),
            ClipContents = true
        };
        rightPanel.AddThemeStyleboxOverride("panel", MakePanelStyle(ColorSurface, ColorBorder, 1, GridPad, GridPad, 6));
        columns.AddChild(rightPanel);

        var rightVbox = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill, SizeFlagsVertical = SizeFlags.ExpandFill };
        rightVbox.AddThemeConstantOverride("separation", GridUnit);
        rightPanel.AddChild(rightVbox);

        var notesHdr = new Label { Text = "DAILY PEER OBSERVATION & GOSSIP RING (<= 1/DAY PER PAIR)" };
        notesHdr.AddThemeFontSizeOverride("font_size", 12);
        notesHdr.AddThemeColorOverride("font_color", ColorText);
        rightVbox.AddChild(notesHdr);

        var notesScroll = new ScrollContainer
        {
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            SizeFlagsVertical = SizeFlags.ExpandFill,
            SizeFlagsStretchRatio = 0.95f,
            HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled
        };
        rightVbox.AddChild(notesScroll);

        _chronicleNotesContainer = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        _chronicleNotesContainer.AddThemeConstantOverride("separation", GridUnit);
        notesScroll.AddChild(_chronicleNotesContainer);

        var moraleHdr = new Label { Text = "EMERGENT COLONIST MORALE & ISOLATION METER" };
        moraleHdr.AddThemeFontSizeOverride("font_size", 12);
        moraleHdr.AddThemeColorOverride("font_color", ColorMuted);
        rightVbox.AddChild(moraleHdr);

        var moraleScroll = new ScrollContainer
        {
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            SizeFlagsVertical = SizeFlags.ExpandFill,
            SizeFlagsStretchRatio = 1.05f,
            HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled
        };
        rightVbox.AddChild(moraleScroll);

        _chronicleMoraleContainer = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        _chronicleMoraleContainer.AddThemeConstantOverride("separation", GridUnit);
        moraleScroll.AddChild(_chronicleMoraleContainer);
    }

    public void OpenChroniclePanel()
    {
        if (_chroniclePanel == null) return;
        CloseChoreCouncilPanel();
        _subPalettePanel.Visible = false;
        _activeCategory = ArchitectCategory.None;
        _chroniclePanel.Visible = true;
        _lastRenderedChronicleVersion = -1;
        if (_chronicleToggleBtn != null)
        {
            StyleButton(_chronicleToggleBtn, ColorAction, ColorAction, ColorBase);
        }
    }

    public void CloseChroniclePanel()
    {
        if (_chroniclePanel == null) return;
        _chroniclePanel.Visible = false;
        if (_chronicleToggleBtn != null)
        {
            StyleButton(_chronicleToggleBtn, ColorElevated, ColorAction, ColorAction);
        }
    }

    public void ToggleChroniclePanel()
    {
        if (IsChronicleOpen) CloseChroniclePanel();
        else OpenChroniclePanel();
    }

    /// <summary>
    /// Refreshes the Diegetic In-World Chronicle / Broadsheet UI from the latest double-buffered snapshot.
    /// </summary>
    public void UpdateChronicleBroadsheetState(
        long version,
        in ChronicleBroadsheetHeader header,
        ReadOnlySpan<LiveChronicleEntry> liveEntries,
        ReadOnlySpan<HistoricalCivilizationRecord> civilizations,
        ReadOnlySpan<HistoricalArtifactRecord> artifacts,
        ReadOnlySpan<NecromancerSpireRecord> spires,
        ReadOnlySpan<PeerObservationNote> recentNotes,
        ReadOnlySpan<ColonistSocialPulseState> pulses,
        ReadOnlySpan<string> colonistNames)
    {
        if (_chroniclePanel == null || !_chroniclePanel.Visible) return;
        if (version == _lastRenderedChronicleVersion) return;
        _lastRenderedChronicleVersion = version;

        _chronicleStatusBadge.Text =
            $"YR {header.SpanYears} ({header.EraName}) · DAY {header.CurrentDayIndex} · NOTES {header.TotalNotesExchanged} · TAVERN-SEEK {header.CultureSeekingCount}";
        _chronicleStatusBadge.AddThemeColorOverride("font_color",
            header.CultureSeekingCount > 0 ? ColorAlert :
            header.TotalNotesExchanged > 0 ? ColorOk : ColorAction);

        RebuildBroadsheetHeadlines(liveEntries, in header);
        RebuildWorldAnnals(in header, civilizations, artifacts, spires);
        RebuildPeerNotesList(recentNotes, colonistNames);
        RebuildMoraleMeterRows(pulses, colonistNames);
    }

    private void RebuildBroadsheetHeadlines(ReadOnlySpan<LiveChronicleEntry> entries, in ChronicleBroadsheetHeader header)
    {
        ClearContainer(_chronicleHeadlinesContainer);

        // Lead Masthead Dispatch
        var leadCard = new PanelContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        leadCard.AddThemeStyleboxOverride("panel", MakeAccentRowStyle(ColorElevated, ColorAction, GridPad, GridUnit));
        _chronicleHeadlinesContainer.AddChild(leadCard);

        var leadLbl = new Label
        {
            Text = $"EDITION #{header.TotalNotesExchanged + 1} — {header.EraName} (Year {header.SpanYears}, Day {header.CurrentDayIndex}) | {header.LivingRealms} Living Realms, {header.LedgerEventCount} Ledger Annals",
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            CustomMinimumSize = new Vector2(1, 0)
        };
        leadLbl.AddThemeFontSizeOverride("font_size", 12);
        leadLbl.AddThemeColorOverride("font_color", ColorText);
        leadCard.AddChild(leadLbl);

        if (entries.Length == 0)
        {
            var emptyLbl = new Label
            {
                Text = "Press awaits field dispatches. Colonists exchange daily notes when paths cross.",
                AutowrapMode = TextServer.AutowrapMode.WordSmart
            };
            emptyLbl.AddThemeFontSizeOverride("font_size", 12);
            emptyLbl.AddThemeColorOverride("font_color", ColorMuted);
            _chronicleHeadlinesContainer.AddChild(emptyLbl);
            return;
        }

        int maxRows = Math.Min(entries.Length, 10);
        for (int i = 0; i < maxRows; i++)
        {
            ref readonly var e = ref entries[i];
            GColor accent = e.Severity switch
            {
                2 => ColorAlert,
                1 => ColorOk,
                _ => ColorAction
            };

            var row = new PanelContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
            row.AddThemeStyleboxOverride("panel", MakeAccentRowStyle(ColorBase, accent, GridPad, GridUnit));
            _chronicleHeadlinesContainer.AddChild(row);

            string tag = e.IsPeerNote != 0 ? "GOSSIP" : "MILESTONE";
            var lbl = new Label
            {
                Text = $"[Yr {e.Year} · Day {e.DayIndex} · {tag}] {e.Headline}",
                AutowrapMode = TextServer.AutowrapMode.WordSmart,
                SizeFlagsHorizontal = SizeFlags.ExpandFill,
                CustomMinimumSize = new Vector2(1, 0)
            };
            lbl.AddThemeFontSizeOverride("font_size", 12);
            lbl.AddThemeColorOverride("font_color", e.Severity == 2 ? ColorAlert : ColorText);
            row.AddChild(lbl);
        }
    }

    private void RebuildWorldAnnals(
        in ChronicleBroadsheetHeader header,
        ReadOnlySpan<HistoricalCivilizationRecord> civilizations,
        ReadOnlySpan<HistoricalArtifactRecord> artifacts,
        ReadOnlySpan<NecromancerSpireRecord> spires)
    {
        ClearContainer(_chronicleAnnalsContainer);

        var eraRow = new PanelContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        eraRow.AddThemeStyleboxOverride("panel", MakeAccentRowStyle(ColorBase, ColorOk, GridPad, GridUnit));
        _chronicleAnnalsContainer.AddChild(eraRow);

        var eraLbl = new Label
        {
            Text = $"Realms: {header.TotalRealmsRose} rose / {header.TotalRealmsFell} fell ({header.LivingRealms} stand) · Relics: {header.ArtifactCount} · Spires: {header.SpireCount} · Sky-Tech Leaks: {header.OutsidersWithSkyTech}/4",
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            CustomMinimumSize = new Vector2(1, 0)
        };
        eraLbl.AddThemeFontSizeOverride("font_size", 12);
        eraLbl.AddThemeColorOverride("font_color", ColorText);
        eraRow.AddChild(eraLbl);

        for (int i = 0; i < civilizations.Length; i++)
        {
            ref readonly var c = ref civilizations[i];
            bool active = c.IsActive != 0;
            var civRow = new PanelContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
            civRow.AddThemeStyleboxOverride("panel", MakeAccentRowStyle(ColorBase, active ? ColorOk : ColorBorder, GridPad, GridUnit));
            _chronicleAnnalsContainer.AddChild(civRow);

            var lbl = new Label
            {
                Text = $"{c.Name} — Ruler: {c.RulerName} (Founded Yr {c.FoundedYear}) [{(active ? "REIGN" : "RUINS")}]",
                AutowrapMode = TextServer.AutowrapMode.WordSmart,
                SizeFlagsHorizontal = SizeFlags.ExpandFill,
                CustomMinimumSize = new Vector2(1, 0)
            };
            lbl.AddThemeFontSizeOverride("font_size", 11);
            lbl.AddThemeColorOverride("font_color", active ? ColorText : ColorMuted);
            civRow.AddChild(lbl);
        }

        int maxArt = Math.Min(artifacts.Length, 4);
        for (int i = artifacts.Length - 1; i >= artifacts.Length - maxArt && i >= 0; i--)
        {
            ref readonly var a = ref artifacts[i];
            var artRow = new PanelContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
            artRow.AddThemeStyleboxOverride("panel", MakeAccentRowStyle(ColorBase, ColorAction, GridPad, GridUnit));
            _chronicleAnnalsContainer.AddChild(artRow);

            var lbl = new Label
            {
                Text = $"Relic (Yr {a.CreatedYear}): '{a.Name}' [{a.ArchetypeId}] forged by {a.CreatorName}",
                AutowrapMode = TextServer.AutowrapMode.WordSmart,
                SizeFlagsHorizontal = SizeFlags.ExpandFill,
                CustomMinimumSize = new Vector2(1, 0)
            };
            lbl.AddThemeFontSizeOverride("font_size", 11);
            lbl.AddThemeColorOverride("font_color", ColorText);
            artRow.AddChild(lbl);
        }

        for (int i = 0; i < spires.Length; i++)
        {
            ref readonly var s = ref spires[i];
            var spireRow = new PanelContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
            spireRow.AddThemeStyleboxOverride("panel", MakeAccentRowStyle(ColorBase, ColorAlert, GridPad, GridUnit));
            _chronicleAnnalsContainer.AddChild(spireRow);

            var lbl = new Label
            {
                Text = $"Spire (Yr {s.YearErected}): '{s.TowerName}' raised by {s.NecromancerName} at ({s.LocationX}, {s.LocationZ})",
                AutowrapMode = TextServer.AutowrapMode.WordSmart,
                SizeFlagsHorizontal = SizeFlags.ExpandFill,
                CustomMinimumSize = new Vector2(1, 0)
            };
            lbl.AddThemeFontSizeOverride("font_size", 11);
            lbl.AddThemeColorOverride("font_color", ColorAlert);
            spireRow.AddChild(lbl);
        }
    }

    private void RebuildPeerNotesList(ReadOnlySpan<PeerObservationNote> notes, ReadOnlySpan<string> colonistNames)
    {
        ClearContainer(_chronicleNotesContainer);

        if (notes.Length == 0)
        {
            var noneLbl = new Label
            {
                Text = "No peer observation notes recorded today yet.",
                AutowrapMode = TextServer.AutowrapMode.WordSmart
            };
            noneLbl.AddThemeFontSizeOverride("font_size", 12);
            noneLbl.AddThemeColorOverride("font_color", ColorMuted);
            _chronicleNotesContainer.AddChild(noneLbl);
            return;
        }

        int maxNotes = Math.Min(notes.Length, 10);
        for (int i = 0; i < maxNotes; i++)
        {
            ref readonly var n = ref notes[i];
            GColor accent = n.Category switch
            {
                PeerNoteCategory.MoraleWarning or PeerNoteCategory.IsolationConcern => ColorAlert,
                PeerNoteCategory.RumorDiscovery or PeerNoteCategory.TavernInvite => ColorAction,
                _ => ColorOk
            };

            var card = new PanelContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
            card.AddThemeStyleboxOverride("panel", MakeAccentRowStyle(ColorBase, accent, GridPad, GridUnit));
            _chronicleNotesContainer.AddChild(card);

            string obsName = ResolveColonistDisplayName(n.ObserverId, colonistNames);
            string subName = ResolveColonistDisplayName(n.SubjectId, colonistNames);
            string sign = n.TrustDelta >= 0f ? "+" : "";

            var lbl = new Label
            {
                Text = $"[Day {n.DayIndex} · {n.Category}] {obsName} ↔ {subName} (Trust {sign}{n.TrustDelta:F2}) — {n.Summary}",
                AutowrapMode = TextServer.AutowrapMode.WordSmart,
                SizeFlagsHorizontal = SizeFlags.ExpandFill,
                CustomMinimumSize = new Vector2(1, 0)
            };
            lbl.AddThemeFontSizeOverride("font_size", 12);
            lbl.AddThemeColorOverride("font_color", accent == ColorAlert ? ColorAlert : ColorText);
            card.AddChild(lbl);
        }
    }

    private void RebuildMoraleMeterRows(ReadOnlySpan<ColonistSocialPulseState> pulses, ReadOnlySpan<string> colonistNames)
    {
        ClearContainer(_chronicleMoraleContainer);

        if (pulses.Length == 0)
        {
            var noneLbl = new Label { Text = "Colonist social pulse buffers initializing..." };
            noneLbl.AddThemeFontSizeOverride("font_size", 12);
            noneLbl.AddThemeColorOverride("font_color", ColorMuted);
            _chronicleMoraleContainer.AddChild(noneLbl);
            return;
        }

        // Prioritize culture-seeking / isolated colonists first, then remaining colonists up to 10 rows.
        Span<int> picked = stackalloc int[10];
        int pickedCount = 0;

        for (int i = 0; i < pulses.Length && pickedCount < picked.Length; i++)
        {
            if (pulses[i].CultureSeekingFlag != 0 || pulses[i].IsolationScore01 >= 0.35f)
            {
                picked[pickedCount++] = i;
            }
        }
        for (int i = 0; i < pulses.Length && pickedCount < picked.Length; i++)
        {
            bool already = false;
            for (int p = 0; p < pickedCount; p++)
            {
                if (picked[p] == i) { already = true; break; }
            }
            if (!already) picked[pickedCount++] = i;
        }

        for (int k = 0; k < pickedCount; k++)
        {
            ref readonly var s = ref pulses[picked[k]];
            bool seeking = s.CultureSeekingFlag != 0;
            bool lowMorale = s.Morale01 < 0.42f;
            GColor statusColor = seeking ? ColorAction : (lowMorale ? ColorAlert : ColorOk);

            var row = new PanelContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
            row.AddThemeStyleboxOverride("panel", MakeAccentRowStyle(ColorBase, statusColor, GridPad, GridUnit));
            _chronicleMoraleContainer.AddChild(row);

            var vbox = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
            vbox.AddThemeConstantOverride("separation", GridUnit);
            row.AddChild(vbox);

            var topLine = new HBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
            topLine.AddThemeConstantOverride("separation", GridUnit);
            vbox.AddChild(topLine);

            string name = ResolveColonistDisplayName(s.ColonistId, colonistNames);
            string actionName = ((ColonistUtilityAction)s.ActiveAction).ToString();
            string badge = seeking ? "SEEKING TAVERN" : (s.IsolationScore01 >= 0.30f ? "ISOLATING" : "BALANCED");

            var nameLbl = new Label
            {
                Text = $"{name} · {actionName}",
                SizeFlagsHorizontal = SizeFlags.ExpandFill,
                CustomMinimumSize = new Vector2(1, 0),
                ClipText = true
            };
            nameLbl.AddThemeFontSizeOverride("font_size", 12);
            nameLbl.AddThemeColorOverride("font_color", seeking ? ColorAction : ColorText);
            topLine.AddChild(nameLbl);

            var badgeLbl = new Label
            {
                Text = $"[{badge}]",
                HorizontalAlignment = HorizontalAlignment.Right
            };
            badgeLbl.AddThemeFontSizeOverride("font_size", 11);
            badgeLbl.AddThemeColorOverride("font_color", statusColor);
            topLine.AddChild(badgeLbl);

            var statsLbl = new Label
            {
                Text = $"Morale {s.Morale01 * 100f:F0}% | Momentum {s.MoraleMomentum:+0.00;-0.00;0.00} | Iso {s.IsolationScore01 * 100f:F0}% | Work {s.CumulativeTaskOutput:F1} | Soc {s.SocialInteractionsToday}",
                ClipText = true
            };
            statsLbl.AddThemeFontSizeOverride("font_size", 11);
            statsLbl.AddThemeColorOverride("font_color", ColorMuted);
            vbox.AddChild(statsLbl);

            var bar = new ProgressBar
            {
                MinValue = 0.0,
                MaxValue = 100.0,
                Value = Math.Clamp(s.Morale01 * 100.0f, 0.0f, 100.0f),
                ShowPercentage = false,
                CustomMinimumSize = new Vector2(0, 8),
                SizeFlagsHorizontal = SizeFlags.ExpandFill
            };
            bar.AddThemeStyleboxOverride("background", MakePanelStyle(ColorSurface, ColorBorder, 1, 0, 0, 2));
            bar.AddThemeStyleboxOverride("fill", MakePanelStyle(statusColor, statusColor, 0, 0, 0, 2));
            vbox.AddChild(bar);
        }
    }

    private static string ResolveColonistDisplayName(ushort id, ReadOnlySpan<string> colonistNames)
    {
        if (id < colonistNames.Length && !string.IsNullOrEmpty(colonistNames[id]))
        {
            return $"{colonistNames[id]} (#{id})";
        }
        return $"Colonist #{id}";
    }
}
