using System.Globalization;
using System.ComponentModel;
using Microsoft.Maui.ApplicationModel;
using Microsoft.Maui.Foldable;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Controls.Shapes;
using Microsoft.Maui.Graphics;
using Microsoft.Maui.Layouts;
using Microsoft.Maui.Storage;
using PKHeX.Core;

namespace PKHeX.Mobile.Reborn;

/// <summary>
/// Isolated original-BDSP interface. Existing Luminescent pages remain untouched.
/// Isolated original Brilliant Diamond test UI. Edits existing native PB8
/// records; occupied-PC swaps and validated exports remain separate from Luminescent.
/// </summary>
public sealed class SpearowVanillaPage : ContentPage
{
    private readonly SpearowVanillaSession session;
    private readonly SaveExportNaming.GameProfile profile;
    private readonly VerticalStackLayout partyItems = new() { Spacing = 7 };
    private readonly VerticalStackLayout boxItems = new() { Spacing = 7 };
    // A permanent two-section Grid is laid out once. Its children are never
    // reparented on Fold6 posture changes, avoiding Android native-view crashes.
    private readonly Grid retailPaneGrid = new() { ColumnSpacing = 12, RowSpacing = 12 };
    private readonly VerticalStackLayout partyPane = new() { Spacing = 10 };
    private readonly VerticalStackLayout pcPane = new() { Spacing = 10 };
    // The PC slots and their drag-hover rails stay in one permanent Grid.
    // Posture transitions only move grid coordinates, not native views.
    private readonly Grid retailPcSlotsHost = new();
    private readonly Border retailLeftBoxEdge = PokemonWorkspaceChrome.CreateBoxEdge("‹");
    private readonly Border retailRightBoxEdge = PokemonWorkspaceChrome.CreateBoxEdge("›");
    private DateTime retailDragStartedUtc = DateTime.MinValue;
    private DateTime retailLastEdgeSwitchUtc = DateTime.MinValue;
    // Independent scrolling Party and PC panes are never reparented on Fold6
    // posture changes. This mirrors the Luminescent storage architecture.
    private readonly ScrollView retailPartyScroll = new();
    private readonly ScrollView retailPcScroll = new();
    private readonly ScrollView retailToolsScroll = new() { IsVisible = false };
    private readonly Grid retailWorkspace = new();
    // A native Fold6 magnetic drop target. It is mounted once over the
    // permanent Party/PC grid, never reparented when the hinge rotates.
    // It is completely invisible and untouchable outside a valid single
    // Pokémon drag in physically half-folded book or tabletop mode.
    private readonly Border retailHingeCatchZone = new()
    {
        IsVisible = false, InputTransparent = false,
        WidthRequest = 56,
        BackgroundColor = Color.FromArgb("#3A1E4A60"),
        Stroke = new SolidColorBrush(Color.FromArgb("#7394C9D0")),
        StrokeThickness = 1,
        StrokeShape = new RoundRectangle { CornerRadius = new CornerRadius(14) },
        HorizontalOptions = LayoutOptions.Center,
        VerticalOptions = LayoutOptions.Fill,
        ZIndex = 12,
    };
    private readonly Grid retailHingeHeldHost = new()
    {
        IsVisible = false, InputTransparent = false, CascadeInputTransparent = false,
        HorizontalOptions = LayoutOptions.Start, VerticalOptions = LayoutOptions.End,
        ZIndex = 13,
    };
    private readonly Label retailHingeHeldLabel = new()
    {
        TextColor = PokemonTheme.Cream, FontSize = 13,
        VerticalTextAlignment = TextAlignment.Center,
        MaxLines = 2, LineBreakMode = LineBreakMode.TailTruncation,
    };
    private readonly Button retailHingeCancelButton = PokemonTheme.SecondaryButton("✕ Cancel");
    private sealed record RetailHingeCarry(
        PokemonSlot Source, ushort Species, byte Form, uint Pid, uint Ec);
    private RetailHingeCarry? retailHingeCarry;
    private DateTime retailHingeHoverStartedUtc = DateTime.MinValue;
    private readonly Grid retailDrawerOverlay = new() { IsVisible = false, ZIndex = 100 };
    // The non-modal action palette uses the same glass surface as Luminescent,
    // with a separate completion so save-profile actions never share state.
    private readonly Grid retailActionLayer = new()
    {
        IsVisible = false, InputTransparent = true, CascadeInputTransparent = false,
        HorizontalOptions = LayoutOptions.Fill, VerticalOptions = LayoutOptions.Fill,
        ZIndex = 8,
    };
    private readonly Border retailActionCard = PokemonWorkspaceChrome.CreateActionPalette();
    private readonly VerticalStackLayout retailActionItems = new() { Spacing = 2 };
    private TaskCompletionSource<string?>? retailActionCompletion;
    private readonly Label foldLayoutHint = PokemonTheme.Hint("");
    private readonly Label retailTrainerCard = PokemonTheme.Hint("");
    private readonly string retailLoadedFileName;
    private Border? retailTopTrainerPanel;
    private Border? retailPartyTrainerPanel;
    private Border? retailBookPartyIntro;
    private Label? retailPartyHeading;
    private HorizontalStackLayout? retailPartyHeadingRow;
    private Border? retailDualManagerPanel;
    private readonly Label retailDualStatus = PokemonTheme.Hint("");
    private readonly Label retailDualLayoutStatus = PokemonTheme.Hint("");
    private readonly Button retailDualSelectButton = PokemonTheme.SecondaryButton("☑ Select Multiple");
    private readonly Button retailDualUndoButton = PokemonTheme.SecondaryButton("↶ Undo");
    private readonly Border retailDualTrashDropZone = PokemonWorkspaceChrome.CreateTrashDropZone();
    // Phone PC view mirrors the same trainer label as Party, without
    // duplicating state or reparenting Android native views at the hinge.
    private Border? retailPcTrainerPanel;
    // Same two circular, bottom-right floating controls as Luminescent.
    // The host never leaves the stable Party/PC grid during Fold6 reflow.
    private readonly Grid retailFloatingToolsHost = new()
    {
        IsVisible = false, InputTransparent = true, CascadeInputTransparent = false,
        HorizontalOptions = LayoutOptions.End, VerticalOptions = LayoutOptions.End,
        Margin = new Thickness(0, 0, 8, 14), ZIndex = 7,
    };
    private readonly VerticalStackLayout retailSortOptions = new()
    {
        IsVisible = false, Spacing = 5, HorizontalOptions = LayoutOptions.End,
    };
    private VerticalStackLayout? retailManagerPanel;
    private Grid? retailStorageTabs;
    private Button? retailPartyShortcut;
    private Button? retailPcShortcut;
    private Button? retailToolsShortcut;
    private double retailWindowWidth;
    private double retailWindowHeight;
    private double? retailHingeAngle;
    private string? retailSpanMode;
    private string retailLayoutMode = "unknown";
    private bool retailShowParty = true;
    private bool retailShowTools;
    private int displayedPartyColumns = -1;
    private int displayedBoxColumns = -1;
    private bool observingRetailSpan;
    private readonly Picker boxPicker = new() { Title = "Choose a PC box" };
    private readonly Button previousBoxButton = PokemonTheme.SecondaryButton("◀ Previous box");
    private readonly Button nextBoxButton = PokemonTheme.SecondaryButton("Next box ▶");
    private readonly Label pendingLabel = PokemonTheme.Hint("");
    private readonly Button exportButton = PokemonTheme.PrimaryButton("↓ Export validated BDSP COPY");
    private readonly Button emulatorZipButton = PokemonTheme.SecondaryButton("Export Eden / emulator import ZIP");
    private readonly Button discardButton = PokemonTheme.SecondaryButton("Discard all retail previews");
    private readonly Button undoSwapButton = PokemonTheme.SecondaryButton("Undo last PC / Party action");
    private readonly SearchBar pcSearchEntry = new()
    {
        Placeholder = "Search Pokémon or Pokédex number",
        TextColor = PokemonTheme.Cream,
        IsVisible = false,
    };
    private readonly Button pcSearchToggleButton = PokemonTheme.SecondaryButton("🔎 Search");
    private readonly Button pcSortToggleButton = PokemonTheme.SecondaryButton("⇅ Sort");
    private readonly Picker pcSortPicker = new() { Title = "PC box sort order" };
    private readonly Button sortBoxButton = PokemonTheme.SecondaryButton("Sort selected PC box");
    private readonly Button metadataButton = PokemonTheme.SecondaryButton("Edit trainer money, PC, Bag and Pokédex");
    private readonly Button createButton = PokemonTheme.PrimaryButton("+ Create Pokémon in empty PC slot");
    private readonly Button giftsButton = PokemonTheme.SecondaryButton("Browse original BD Mystery Gifts");
    private readonly Label swapStatusLabel = PokemonTheme.Hint("");
    private readonly Button retailSelectButton = PokemonTheme.SecondaryButton("☑ Select multiple Pokémon");
    private readonly Button retailMoveSelectedButton = PokemonTheme.SecondaryButton("↪ Move selected to this PC box");
    private readonly Button retailPartySelectedButton = PokemonTheme.SecondaryButton("⚡ Send selected to Party");
    private readonly Border retailTrashDropZone = PokemonWorkspaceChrome.CreateTrashDropZone(compact: true);
    private Grid? retailBulkActionRow;
    private readonly Label retailSelectionLabel = PokemonTheme.Hint("Select multiple Pokémon to move or delete as one reversible action.");
    private readonly HashSet<PokemonSlot> selectedRetail = new();
    private bool retailMultiSelect;
    private PokemonSlot? pendingBoxSwap;
    private PokemonSlot? activeRetailDrag;
    private PokemonSlot[] activeRetailDragGroup = [];
    private bool pendingCopy;
#if ANDROID
    private readonly List<(WeakReference<Border> Card, PokemonSlot Slot)> retailTouchCards = new();
    private readonly PokemonTouchMotion retailTouchMotion = new();
    private CancellationTokenSource? pendingRetailHold;
    private bool retailMenuOpenedForTouch;
    private bool retailStationaryHoldEnteredNativeDrag;
    private DateTime retailIgnoreCardTapUntilUtc = DateTime.MinValue;
#endif

    public SpearowVanillaPage(SAV8BS save, string? sourceFileName = null)
    {
        retailLoadedFileName = string.IsNullOrWhiteSpace(sourceFileName)
            ? "SaveData.bin" : sourceFileName;
        session = new SpearowVanillaSession(save);
        profile = SaveExportNaming.ForParsedSave(save);
        string game = SaveExportNaming.DisplayName(profile);
        Title = "Fearow #022 · Brilliant Diamond";
        // Both profiles use the same in-page chrome and shared navigation
        // style instead of a native blue retail-only title bar.
        NavigationPage.SetHasNavigationBar(this, false);
        BackgroundColor = PokemonTheme.Background;
        exportButton.BackgroundColor = SpearowGameTheme.Banner(profile);
        exportButton.Clicked += async (_, _) => await ExportAsync();
        emulatorZipButton.Clicked += async (_, _) => await ExportEmulatorZipAsync();
        discardButton.Clicked += (_, _) =>
        {
            pendingBoxSwap = null;
            pendingCopy = false;
            retailMultiSelect = false;
            selectedRetail.Clear();
            session.DiscardAll();
            Render();
        };
        undoSwapButton.Clicked += (_, _) =>
        {
            pendingBoxSwap = null;
            pendingCopy = false;
            selectedRetail.Clear();
            if (session.UndoBoxSwap()) Render();
        };
        metadataButton.Clicked += async (_, _) => await OpenMetadataEditorAsync();
        createButton.Clicked += async (_, _) => await CreatePokemonAsync();
        giftsButton.Clicked += async (_, _) =>
            await Navigation.PushAsync(new MysteryGiftGalleryPage(session));
        retailSelectButton.Clicked += (_, _) => ToggleRetailSelectionMode();
        retailMoveSelectedButton.Clicked += async (_, _) => await MoveSelectedRetailAsync(false);
        retailPartySelectedButton.Clicked += async (_, _) => await MoveSelectedRetailAsync(true);
        // Original BD's accent must stay blue even on shared Trash drop targets.
        retailTrashDropZone.Stroke = new SolidColorBrush(SpearowGameTheme.Banner(profile));
        retailDualTrashDropZone.Stroke = new SolidColorBrush(SpearowGameTheme.Banner(profile));
        AttachRetailTrashDropZone(retailTrashDropZone);
        AttachRetailTrashDropZone(retailDualTrashDropZone);
        pcSearchEntry.TextChanged += (_, _) => RenderBox();
        foreach (string order in new[] { "Pokédex number", "Alphabetical", "Recently met" })
            pcSortPicker.Items.Add(order);
        pcSortPicker.SelectedIndex = 0;
        sortBoxButton.Clicked += async (_, _) =>
        {
            try
            {
                int box = boxPicker.SelectedIndex;
                if (box < 0) return;
                PokemonBoxSortOrder order = pcSortPicker.SelectedIndex switch
                {
                    1 => PokemonBoxSortOrder.Alphabetical,
                    2 => PokemonBoxSortOrder.RecentlyMet,
                    _ => PokemonBoxSortOrder.PokedexNumber,
                };
                int moved = session.SortBox(box, order);
                pendingBoxSwap = null;
                pendingCopy = false;
                Render();
                if (moved > 0)
                    await DisplayAlert("PC box sorted",
                        $"{moved} slot(s) staged. Export a separate validated copy to keep the change.", "OK");
            }
            catch (Exception ex)
            {
                await DisplayAlert("Sort blocked", ex.Message, "OK");
            }
        };

        var content = new VerticalStackLayout
        {
            Spacing = 12,
            Padding = new Thickness(14, 16, 14, 35),
        };

        content.Children.Add(new Border
        {
            BackgroundColor = SpearowGameTheme.Banner(profile),
            Padding = new Thickness(13),
            StrokeThickness = 0,
            Content = new VerticalStackLayout
            {
                Spacing = 4,
                Children =
                {
                    new Label { Text = game.ToUpperInvariant(), FontAttributes = FontAttributes.Bold,
                        TextColor = Colors.White, FontSize = 19 },
                    new Label { Text = "FEAROW #022 · UNIFIED POKÉLAB EDITOR",
                        TextColor = Colors.White, FontSize = 11 },
                },
            },
        });

        content.Children.Add(PokemonTheme.Panel(new VerticalStackLayout
        {
            Spacing = 6,
            Children =
            {
                PokemonTheme.Heading("Save recognised", 18),
                PokemonTheme.Hint($"Retail BDSP {save.SaveRevisionString.TrimStart('-')} · MD5 verified · {save.Data.Length:N0} bytes"),
                PokemonTheme.Hint("All-in-one PokéLab profile: native Brilliant Diamond PB8 editing, Party/PC management, shiny, trainer, Bag, Pokédex, Mystery Gifts and validated emulator export."),
                PokemonTheme.Hint("Supported by BDSP game data is NOT the same as legal or obtainable. Full encounter legality verification is still in development."),
                PokemonTheme.Hint(session.CanExport
                    ? "Exports create separate validated files. Keep SaveData.bin and Backup.bin untouched."
                    : "This older BDSP revision is view-only. Export is supported for revision 1.3.0 only."),
            },
        }));

        retailPartyScroll.Content = partyPane;
        retailPcScroll.Content = pcPane;
        partyPane.Padding = new Thickness(12, 12, 12, 30);
        pcPane.Padding = new Thickness(12, 12, 12, 30);
        retailPaneGrid.Children.Add(retailPartyScroll);
        retailPaneGrid.Children.Add(retailPcScroll);
        retailPaneGrid.Children.Add(retailHingeCatchZone);
        retailPaneGrid.Children.Add(retailHingeHeldHost);
        ConfigureRetailHingeHoldTargets();
        retailPartyTrainerPanel = PokemonTheme.Panel(new VerticalStackLayout
        {
            Spacing = 5,
            Children = { PokemonTheme.Eyebrow("TRAINER CARD"), retailTrainerCard },
        });
        partyPane.Children.Add(retailPartyTrainerPanel);
        var openAnotherSaveFromBook = PokemonTheme.SecondaryButton("◉ Open another save");
        openAnotherSaveFromBook.MinimumHeightRequest = 56;
        openAnotherSaveFromBook.Clicked += async (_, _) => await PickAnotherSaveAsync();
        retailBookPartyIntro = PokemonTheme.Panel(new VerticalStackLayout
        {
            Spacing = 8,
            Children =
            {
                PokemonTheme.Eyebrow("BOOK MODE · PARTY"),
                PokemonTheme.Heading("YOUR PARTY", 20),
                PokemonTheme.Hint("Tap ⋯ for Edit, Send to, Copy or Select. " +
                    "Hold and drag a Pokémon onto a slot to move/swap in RAM; Undo stays in Storage."),
                openAnotherSaveFromBook,
            },
        });
        partyPane.Children.Add(retailBookPartyIntro);
        retailPartyHeading = PokemonTheme.Heading("YOUR PARTY", 19);
        retailPartyHeading.VerticalTextAlignment = TextAlignment.Center;
        retailPartyHeadingRow = new HorizontalStackLayout
        {
            Spacing = 9, MinimumHeightRequest = 52,
            Children =
            {
                new Label
                {
                    Text = "▣", FontSize = 24, TextColor = PokemonTheme.Yellow,
                    VerticalTextAlignment = TextAlignment.Center,
                },
                retailPartyHeading,
            },
        };
        partyPane.Children.Add(retailPartyHeadingRow);
        partyPane.Children.Add(foldLayoutHint);
        partyPane.Children.Add(partyItems);
        var pcTrainerMirror = PokemonTheme.Hint("");
        pcTrainerMirror.SetBinding(Label.TextProperty,
            new Binding(nameof(Label.Text), source: retailTrainerCard));
        retailPcTrainerPanel = PokemonTheme.Panel(new VerticalStackLayout
        {
            Spacing = 5,
            Children = { PokemonTheme.Eyebrow("TRAINER CARD"), pcTrainerMirror },
        });
        retailPcTrainerPanel.IsVisible = false;
        pcPane.Children.Add(retailPcTrainerPanel);
        pcPane.Children.Add(PokemonTheme.Heading("PC BOXES", 19));
        for (int box = 0; box < save.BoxCount; box++)
            boxPicker.Items.Add($"Box {box + 1} · {save.GetBoxName(box)}");
        boxPicker.SelectedIndexChanged += (_, _) =>
        {
            RenderBox();
            ShowRetailBoxEdges();
        };
        pcPane.Children.Add(boxPicker);
        previousBoxButton.Clicked += (_, _) =>
        {
            if (boxPicker.SelectedIndex > 0) boxPicker.SelectedIndex--;
        };
        nextBoxButton.Clicked += (_, _) =>
        {
            if (boxPicker.SelectedIndex >= 0 && boxPicker.SelectedIndex < boxPicker.Items.Count - 1)
                boxPicker.SelectedIndex++;
        };
        pcPane.Children.Add(new HorizontalStackLayout
        {
            Spacing = 8,
            Children = { previousBoxButton, nextBoxButton },
        });
        // A horizontal swipe changes boxes while the vertical ScrollView still
        // owns vertical scrolling. Buttons remain available when gestures are
        // intercepted by a folded Android window.
        var swipeNext = new SwipeGestureRecognizer { Direction = SwipeDirection.Left };
        swipeNext.Swiped += (_, _) =>
        {
            if (boxPicker.SelectedIndex >= 0 && boxPicker.SelectedIndex < boxPicker.Items.Count - 1)
                boxPicker.SelectedIndex++;
        };
        var swipePrevious = new SwipeGestureRecognizer { Direction = SwipeDirection.Right };
        swipePrevious.Swiped += (_, _) =>
        {
            if (boxPicker.SelectedIndex > 0) boxPicker.SelectedIndex--;
        };
        boxItems.GestureRecognizers.Add(swipeNext);
        boxItems.GestureRecognizers.Add(swipePrevious);
        pcPane.Children.Add(swapStatusLabel);
        retailPcSlotsHost.Children.Add(boxItems);
        retailPcSlotsHost.Children.Add(retailLeftBoxEdge);
        retailPcSlotsHost.Children.Add(retailRightBoxEdge);
        AttachRetailBoxEdgeNavigation(retailLeftBoxEdge, -1);
        AttachRetailBoxEdgeNavigation(retailRightBoxEdge, 1);
        pcPane.Children.Add(retailPcSlotsHost);
        pcPane.Children.Add(createButton);
        pcPane.Children.Add(PokemonTheme.Hint("New Pokémon start with original Brilliant Diamond level-appropriate moves when available. Encounter data is provisional; review and edit the moves before exporting. Creation alone does not establish legality."));
        content.Children.Add(PokemonTheme.Heading("Mystery Gift events", 19));
        content.Children.Add(giftsButton);
        content.Children.Add(PokemonTheme.Hint("Only native WB8 retail Pokémon cards are eligible. Staging does not set redeemed-card flags or affect Luminescent gifts."));
        content.Children.Add(PokemonTheme.Heading("Retail save data", 19));
        content.Children.Add(metadataButton);
        content.Children.Add(PokemonTheme.Hint("Edits to money, box appearance, Bag quantities and the original 493-entry Pokédex are kept in RAM until a validated copy is exported."));
        content.Children.Add(PokemonTheme.Heading("Validated export", 19));
        content.Children.Add(pendingLabel);
        content.Children.Add(exportButton);
        content.Children.Add(emulatorZipButton);
        content.Children.Add(discardButton);
        content.Children.Add(PokemonTheme.Hint("Always test an exported copy in a disposable emulator save first. Spearow never writes to the imported document."));

        // Match Luminescent's bottom-right floating Search / Sort exactly.
        // The non-consuming overlay sits over the PC pane instead of occupying
        // a permanent full-width row below the scrollable Party/PC workspace.
        // Expanded options grow upwards, clear on search close, and never
        // replace native slot data or interfere with the validated save path.
        foreach (var (button, glyph, fontSize) in new[]
        {
            (pcSearchToggleButton, "🔎", 22.0),
            (pcSortToggleButton, "⇅", 23.0),
        })
        {
            button.Text = glyph;
            button.FontSize = fontSize;
            button.WidthRequest = button.HeightRequest = 52;
            button.MinimumWidthRequest = button.MinimumHeightRequest = 52;
            button.Padding = new Thickness(0);
            button.CornerRadius = 26;
            button.BackgroundColor = PokemonTheme.PanelColor;
            button.HorizontalOptions = LayoutOptions.End;
        }
        pcSearchEntry.WidthRequest = 250;
        var floatingActions = new HorizontalStackLayout
        {
            Spacing = 7, HorizontalOptions = LayoutOptions.End,
            Children = { pcSortToggleButton, pcSearchToggleButton },
        };
        foreach (var (order, label) in new[]
        {
            (PokemonBoxSortOrder.Alphabetical, "A–Z (name)"),
            (PokemonBoxSortOrder.PokedexNumber, "Pokédex number"),
            (PokemonBoxSortOrder.RecentlyMet, "Recent (met date)"),
        })
        {
            var selectedOrder = order;
            string selectedLabel = label;
            var option = PokemonTheme.SecondaryButton(label);
            option.MinimumHeightRequest = 52;
            option.FontSize = 14;
            option.Clicked += async (_, _) => await SortRetailBoxAsync(selectedOrder, selectedLabel);
            retailSortOptions.Children.Add(option);
        }
        var floatingContents = new VerticalStackLayout
        {
            Spacing = 6,
            HorizontalOptions = LayoutOptions.End,
            Children = { retailSortOptions, pcSearchEntry, floatingActions },
        };
        retailFloatingToolsHost.Children.Add(floatingContents);
        // Added once, after the pane ScrollViews, and never reparented on
        // hinge changes. Only Grid.Row/Column changes with the PC pane.
        retailPaneGrid.Children.Add(retailFloatingToolsHost);
        SemanticProperties.SetDescription(pcSearchToggleButton, "Open Pokémon search");
        SemanticProperties.SetDescription(pcSortToggleButton,
            "Sort the current PC box and preserve the order in an exported copy");
        pcSearchToggleButton.Clicked += (_, _) =>
        {
            bool opening = !pcSearchEntry.IsVisible;
            pcSearchEntry.IsVisible = opening;
            retailSortOptions.IsVisible = false;
            if (opening)
            {
                pcSearchToggleButton.Text = "✕";
                pcSearchToggleButton.BackgroundColor = SpearowGameTheme.Banner(profile);
                SemanticProperties.SetDescription(pcSearchToggleButton,
                    "Close Pokémon search and clear the filter");
                Dispatcher.Dispatch(() => pcSearchEntry.Focus());
            }
            else
            {
                pcSearchEntry.Unfocus();
                pcSearchToggleButton.Text = "🔎";
                pcSearchToggleButton.BackgroundColor = PokemonTheme.PanelColor;
                SemanticProperties.SetDescription(pcSearchToggleButton, "Open Pokémon search");
                pcSearchEntry.Text = string.Empty;
            }
        };
        pcSortToggleButton.Clicked += (_, _) =>
        {
            if (!pcSortToggleButton.IsVisible) return;
            pcSearchEntry.Unfocus();
            retailSortOptions.IsVisible = !retailSortOptions.IsVisible;
        };

        // Flat phone: Party or PC. Partially folded Book/Tabletop: both,
        // with independent scrolling. Gifts and advanced save tools get their
        // own page without inflating every Pokémon card's scrolling surface.
        retailToolsScroll.Content = content;
        retailWorkspace.Children.Add(retailPaneGrid);
        retailWorkspace.Children.Add(retailToolsScroll);
        // Use the Luminescent two-tab pattern on phone instead of a dormant
        // five-shortcut strip. Drawer retains Gifts, Save Tools and Home.
        var partyShortcut = PokemonTheme.SecondaryButton("⚡ PARTY");
        var boxesShortcut = PokemonTheme.SecondaryButton("▣ BOXES");
        partyShortcut.MinimumHeightRequest = boxesShortcut.MinimumHeightRequest = 50;
        retailPartyShortcut = partyShortcut;
        retailPcShortcut = boxesShortcut;
        var retailStorageTabs = PokemonWorkspaceChrome.CreateStorageTabs(
            partyShortcut, boxesShortcut);
        partyShortcut.Clicked += async (_, _) =>
        {
            retailShowParty = true;
            retailShowTools = false;
            ApplyRetailPaneLayout();
            await retailPartyScroll.ScrollToAsync(0, 0, false);
        };
        boxesShortcut.Clicked += async (_, _) =>
        {
            retailShowParty = false;
            retailShowTools = false;
            ApplyRetailPaneLayout();
            await retailPcScroll.ScrollToAsync(0, 0, false);
        };

        var managerButtons = new Grid
        {
            ColumnSpacing = 6,
            ColumnDefinitions =
            {
                new ColumnDefinition { Width = GridLength.Star },
                new ColumnDefinition { Width = GridLength.Star },
                new ColumnDefinition { Width = GridLength.Star },
            },
        };
        // The same three touch targets as the Luminescent compact toolbar.
        // The centre target accepts a native Pokémon drag and also supports
        // confirmation-based deletion when multiple slots are selected.
        var management = new View[] { retailSelectButton, retailTrashDropZone, undoSwapButton };
        for (int i = 0; i < management.Length; i++)
        {
            var control = management[i];
            if (control is Button button)
            {
                button.FontSize = 12;
                button.MinimumHeightRequest = 54;
                button.Padding = new Thickness(2, 0);
            }
            Grid.SetColumn(control, i);
            managerButtons.Children.Add(control);
        }
        var bulkButtons = new Grid
        {
            ColumnSpacing = 6,
            ColumnDefinitions =
            {
                new ColumnDefinition { Width = GridLength.Star },
                new ColumnDefinition { Width = GridLength.Star },
            },
        };
        retailMoveSelectedButton.FontSize = retailPartySelectedButton.FontSize = 12;
        retailMoveSelectedButton.MinimumHeightRequest = retailPartySelectedButton.MinimumHeightRequest = 42;
        Grid.SetColumn(retailPartySelectedButton, 1);
        bulkButtons.Children.Add(retailMoveSelectedButton);
        bulkButtons.Children.Add(retailPartySelectedButton);
        retailBulkActionRow = bulkButtons;
        bulkButtons.IsVisible = false;
        // A permanent Storage panel in the PC pane matches Luminescent's
        // book/tabletop/landscape composition. The phone's pinned buttons
        // remain a separate set of controls and are never reparented.
        retailDualSelectButton.MinimumHeightRequest = 58;
        retailDualUndoButton.MinimumHeightRequest = 50;
        retailDualSelectButton.Clicked += (_, _) => ToggleRetailSelectionMode();
        retailDualUndoButton.Clicked += (_, _) =>
        {
            pendingBoxSwap = null;
            pendingCopy = false;
            selectedRetail.Clear();
            if (session.UndoBoxSwap()) Render();
        };
        var dualStorageBody = new VerticalStackLayout
        {
            Spacing = 9,
            Children =
            {
                PokemonTheme.Eyebrow("STORAGE"),
                retailDualStatus,
                retailDualLayoutStatus,
                retailDualSelectButton,
                retailDualTrashDropZone,
                retailDualUndoButton,
            },
        };
        retailDualManagerPanel = PokemonTheme.Panel(dualStorageBody);
        pcPane.Children.Insert(1, retailDualManagerPanel);
        this.retailStorageTabs = retailStorageTabs;
        // Phone parity: same visual order as Luminescent: Trainer card,
        // Party/Boxes, Select/Trash/Undo, then the Pokémon list. The trainer
        // label remains owned by its original Party pane; this bound mirror
        // is mounted once and never reparented during Fold6 posture changes.
        var retailTopTrainerText = PokemonTheme.Hint("");
        retailTopTrainerText.SetBinding(Label.TextProperty,
            new Binding(nameof(Label.Text), source: retailTrainerCard));
        retailTopTrainerPanel = PokemonTheme.Panel(new VerticalStackLayout
        {
            Spacing = 6,
            Children = { PokemonTheme.Eyebrow("TRAINER CARD"), retailTopTrainerText },
        });
        retailManagerPanel = new VerticalStackLayout
        {
            Spacing = 4,
            Padding = new Thickness(9, 4, 9, 4),
            BackgroundColor = PokemonTheme.Background,
            Children = { retailTopTrainerPanel, retailStorageTabs, managerButtons, retailSelectionLabel, bulkButtons },
        };
        // The same fixed app header and drawer navigation as Luminescent.
        // Retail's legacy five-tab strip is no longer mounted in the page:
        // its Party, PC, Gifts, Tools and Home actions live in the drawer.
        // Keep existing shortcut handlers until the remaining shared storage
        // gestures have been migrated, avoiding changes to save editing.
        var menuButton = PokemonTheme.SecondaryButton("☰");
        var retailCaption = PokemonWorkspaceChrome.CreateProfileCaption(
            SpearowGameTheme.Caption(profile));
        var topBar = PokemonWorkspaceChrome.CreateHeader(menuButton, retailCaption, SpearowGameTheme.Banner(profile));
        menuButton.Clicked += (_, _) =>
        {
            DismissRetailActionPalette();
            retailDrawerOverlay.IsVisible = true;
        };
        ConfigureRetailDrawer();
        // Match Luminescent's trainer + storage controls ABOVE the Party/PC
        // cards. Crucially, the ScrollView still owns the Star row: a long
        // box can scroll beneath these stable, reachable controls.
        // The Fold6 Party/PC panes stay permanently mounted in retailWorkspace.
        var pageShell = new Grid
        {
            RowDefinitions =
            {
                new RowDefinition { Height = GridLength.Auto }, // branded header
                new RowDefinition { Height = GridLength.Auto }, // trainer + management
                new RowDefinition { Height = GridLength.Star }, // scrolling workspace
            },
        };
        pageShell.Children.Add(topBar);
        Grid.SetRow(retailManagerPanel, 1);
        pageShell.Children.Add(retailManagerPanel);
        Grid.SetRow(retailWorkspace, 2);
        pageShell.Children.Add(retailWorkspace);
        var appSurface = new Grid();
        appSurface.Children.Add(pageShell);
        retailActionCard.Content = retailActionItems;
        retailActionLayer.Children.Add(retailActionCard);
        appSurface.Children.Add(retailActionLayer);
        appSurface.Children.Add(retailDrawerOverlay);
        Content = appSurface;
        boxPicker.SelectedIndex = FindFirstOccupiedBox();
        ApplyRetailPaneLayout();
        Render();
    }


    // Fearow #022: the same opt-in physical Fold6 handoff used by Luminescent,
    // but backed exclusively by native Brilliant Diamond PB8 slot previews.
    // Merely catching a Pokémon at the hinge never mutates the save.
    private bool RetailHingeHoldAvailable => session.CanExport && !retailShowTools &&
        PokemonHingeHoldPolicy.IsActive(
            PokelabPreferences.ExperimentalHingeHold, retailLayoutMode,
            retailHingeAngle, true, retailDrawerOverlay.IsVisible, retailMultiSelect);

    private bool CanRetailCatchAtHinge() => RetailHingeHoldAvailable &&
        retailHingeCarry is null && activeRetailDrag is not null &&
        activeRetailDragGroup.Length == 1;

    private void CancelRetailHingeCarry()
    {
        retailHingeCarry = null;
        retailHingeHeldHost.IsVisible = false;
    }

    private void HideRetailHingeCatchZone()
    {
        retailHingeCatchZone.IsVisible = false;
        retailHingeHoverStartedUtc = DateTime.MinValue;
        retailHingeCatchZone.BackgroundColor = Color.FromArgb("#3A1E4A60");
        retailHingeCatchZone.Stroke =
            new SolidColorBrush(Color.FromArgb("#7394C9D0"));
        retailHingeCatchZone.StrokeThickness = 1;
        if (retailHingeCatchZone.Content is Label label)
            label.Text = "🧲\nHOLD";
    }

    private void UpdateRetailHingeCatchGeometry()
    {
        if (!RetailHingeHoldAvailable)
        {
            CancelRetailHingeCarry();
            HideRetailHingeCatchZone();
            return;
        }
        // Both permanent ScrollViews keep their parent throughout reflow.
        // Only Grid coordinates/geometry change with the actual physical seam.
        Grid.SetRow(retailHingeCatchZone, 0);
        Grid.SetColumn(retailHingeCatchZone, 0);
        Grid.SetRowSpan(retailHingeCatchZone, retailLayoutMode == "flex" ? 2 : 1);
        Grid.SetColumnSpan(retailHingeCatchZone, retailLayoutMode == "book" ? 2 : 1);
        if (retailLayoutMode == "book")
        {
            retailHingeCatchZone.WidthRequest = 56;
            retailHingeCatchZone.HeightRequest = -1;
            retailHingeCatchZone.HorizontalOptions = LayoutOptions.Center;
            retailHingeCatchZone.VerticalOptions = LayoutOptions.Fill;
        }
        else
        {
            retailHingeCatchZone.WidthRequest = -1;
            retailHingeCatchZone.HeightRequest = 56;
            retailHingeCatchZone.HorizontalOptions = LayoutOptions.Fill;
            retailHingeCatchZone.VerticalOptions = LayoutOptions.Center;
        }
        retailHingeCatchZone.IsVisible = CanRetailCatchAtHinge();
        Grid.SetRow(retailHingeHeldHost, 0);
        Grid.SetColumn(retailHingeHeldHost, 0);
        Grid.SetRowSpan(retailHingeHeldHost, 1);
        Grid.SetColumnSpan(retailHingeHeldHost, 1);
        retailHingeHeldHost.Margin = new Thickness(8, 0, 0, 12);
    }

    private void ConfigureRetailHingeHoldTargets()
    {
        retailHingeCatchZone.Content = new Label
        {
            Text = "🧲\nHOLD", TextColor = PokemonTheme.Cream, FontSize = 12,
            FontAttributes = FontAttributes.Bold,
            HorizontalTextAlignment = TextAlignment.Center,
            VerticalTextAlignment = TextAlignment.Center,
            InputTransparent = true,
        };
        var catchDrop = new DropGestureRecognizer();
        catchDrop.DragOver += (_, args) =>
        {
#if ANDROID
            if (CanRetailCatchAtHinge()) ConfirmRetailNativeMovement();
#endif
            bool valid = CanRetailCatchAtHinge();
            args.AcceptedOperation = valid
                ? DataPackageOperation.Copy : DataPackageOperation.None;
            if (!valid)
            {
                retailHingeHoverStartedUtc = DateTime.MinValue;
                return;
            }
            if (retailHingeHoverStartedUtc == DateTime.MinValue)
                retailHingeHoverStartedUtc = DateTime.UtcNow;
            bool armed = DateTime.UtcNow - retailHingeHoverStartedUtc >=
                PokemonHingeHoldPolicy.RequiredHover;
            retailHingeCatchZone.BackgroundColor = armed
                ? Color.FromArgb("#849B7428") : Color.FromArgb("#3A1E4A60");
            retailHingeCatchZone.Stroke = new SolidColorBrush(armed
                ? PokemonTheme.Yellow : Color.FromArgb("#7394C9D0"));
            retailHingeCatchZone.StrokeThickness = armed ? 2 : 1;
            if (retailHingeCatchZone.Content is Label label)
                label.Text = armed ? "🧲\nRELEASE" : "🧲\nHOLD";
        };
        // Leaving the seam resets its dwell timer without removing the
        // target mid-drag. Android can re-enter if the finger slips away.
        catchDrop.DragLeave += (_, _) =>
        {
            retailHingeHoverStartedUtc = DateTime.MinValue;
            retailHingeCatchZone.BackgroundColor = Color.FromArgb("#3A1E4A60");
            retailHingeCatchZone.Stroke =
                new SolidColorBrush(Color.FromArgb("#7394C9D0"));
            retailHingeCatchZone.StrokeThickness = 1;
            if (retailHingeCatchZone.Content is Label label)
                label.Text = "🧲\nHOLD";
        };
        catchDrop.Drop += (_, _) =>
        {
            TimeSpan hover = retailHingeHoverStartedUtc == DateTime.MinValue
                ? TimeSpan.Zero : DateTime.UtcNow - retailHingeHoverStartedUtc;
            bool caught = CanRetailCatchAtHinge() && PokemonHingeHoldPolicy.CanCatch(
                PokelabPreferences.ExperimentalHingeHold, retailLayoutMode,
                retailHingeAngle, true, retailDrawerOverlay.IsVisible,
                retailMultiSelect, activeRetailDragGroup.Length, hover);
            if (!caught)
            {
                HideRetailHingeCatchZone();
                return;
            }
            var source = activeRetailDragGroup[0];
            var pokemon = session.GetCurrent(source);
            if (pokemon.Species == 0)
            {
                HideRetailHingeCatchZone();
                return;
            }
            var carry = new RetailHingeCarry(source, pokemon.Species,
                pokemon.Form, pokemon.PID, pokemon.EncryptionConstant);
            HideRetailHingeCatchZone();
            // Run after Android DropCompleted clears its drag shadow.
            Dispatcher.Dispatch(() =>
            {
                if (!RetailHingeHoldAvailable || retailHingeCarry is not null)
                    return;
                var latest = session.GetCurrent(source);
                if (!PokemonHingeHoldPolicy.MatchesSource(carry.Species, carry.Form,
                    carry.Pid, carry.Ec, latest.Species, latest.Form,
                    latest.PID, latest.EncryptionConstant))
                    return;
                retailHingeCarry = carry;
                retailHingeHeldLabel.Text =
                    $"🧲 {PokemonText.Name(latest)} held\nTap a destination slot";
                retailHingeHeldHost.IsVisible = true;
#if ANDROID
                retailIgnoreCardTapUntilUtc = DateTime.UtcNow.AddMilliseconds(280);
#endif
                swapStatusLabel.Text = "Hinge Hold caught. Tap the destination in Party or PC, or Cancel.";
            });
        };
        retailHingeCatchZone.GestureRecognizers.Add(catchDrop);

        retailHingeCancelButton.MinimumHeightRequest = 52;
        retailHingeCancelButton.Clicked += (_, _) =>
        {
            CancelRetailHingeCarry();
            Render();
        };
        var heldRow = new HorizontalStackLayout
        {
            Spacing = 9,
            Children = { retailHingeHeldLabel, retailHingeCancelButton },
        };
        var heldCard = PokemonTheme.Panel(
            heldRow, PokemonTheme.PanelColor, PokemonTheme.Yellow, 8);
        heldCard.WidthRequest = 250;
        retailHingeHeldHost.Children.Add(heldCard);
    }

    private async Task PlaceRetailHingeHeldPokemonAsync(PokemonSlot destination)
    {
        var carry = retailHingeCarry;
        if (carry is null) return;
        if (!RetailHingeHoldAvailable || activeRetailDragGroup.Length != 0)
        {
            CancelRetailHingeCarry();
            Render();
            return;
        }
        var source = carry.Source;
        var sourcePokemon = session.GetCurrent(source);
        if (!PokemonHingeHoldPolicy.MatchesSource(carry.Species, carry.Form,
            carry.Pid, carry.Ec, sourcePokemon.Species, sourcePokemon.Form,
            sourcePokemon.PID, sourcePokemon.EncryptionConstant))
        {
            CancelRetailHingeCarry();
            Render();
            await DisplayAlert("Hinge Hold ended",
                "The source Pokémon changed. Nothing was moved.", "OK");
            return;
        }
        if (source == destination) return;
        var target = session.GetCurrent(destination);
        bool valid = session.SupportedInRetail(sourcePokemon) &&
            (target.Species == 0 || session.SupportedInRetail(target)) &&
            (source.IsParty || !session.Source.IsSlotOverwriteProtected(source.Box, source.Slot)) &&
            (destination.IsParty || !session.Source.IsSlotOverwriteProtected(destination.Box, destination.Slot)) &&
            (!destination.IsParty || target.Species != 0 ||
                (!source.IsParty && destination.Slot == session.PartyCount && session.PartyCount < 6)) &&
            (!source.IsParty || destination.IsParty || target.Species != 0 ||
                session.PartyCount > 1);
        if (!valid)
        {
            await DisplayAlert("Hinge Hold refused",
                "That slot is protected or would leave the Party invalid. Choose another destination.", "OK");
            return;
        }
        if (target.Species != 0)
        {
            bool approved = await DisplayAlert("Swap Pokémon?",
                $"Swap {PokemonText.Name(sourcePokemon)} with {PokemonText.Name(target)}? " +
                "You can Undo this change.", "Swap", "Cancel");
            if (!approved || !ReferenceEquals(retailHingeCarry, carry) ||
                !RetailHingeHoldAvailable || activeRetailDragGroup.Length != 0)
                return;
            var newSource = session.GetCurrent(source);
            var newTarget = session.GetCurrent(destination);
            if (!PokemonHingeHoldPolicy.MatchesSource(carry.Species, carry.Form,
                    carry.Pid, carry.Ec, newSource.Species, newSource.Form,
                    newSource.PID, newSource.EncryptionConstant) ||
                !PokemonHingeHoldPolicy.MatchesSource(target.Species, target.Form,
                    target.PID, target.EncryptionConstant, newTarget.Species,
                    newTarget.Form, newTarget.PID, newTarget.EncryptionConstant))
            {
                CancelRetailHingeCarry();
                Render();
                return;
            }
        }
        try
        {
            session.MovePokemon(source, destination);
            CancelRetailHingeCarry();
            Render();
            swapStatusLabel.Text =
                $"🧲 Hinge Hold moved {PokemonText.Name(sourcePokemon)} to {destination.Description}. Undo available.";
        }
        catch (Exception ex)
        {
            await DisplayAlert("Hinge Hold refused", ex.Message, "OK");
        }
    }

    private Button RetailDrawerAction(string title, Func<Task> callback)
    {
        var button = PokemonTheme.SecondaryButton(title);
        button.MinimumHeightRequest = 58;
        button.Clicked += async (_, _) =>
        {
            retailDrawerOverlay.IsVisible = false;
            await callback();
        };
        return button;
    }

    private void ConfigureRetailDrawer()
    {
        var content = PokemonWorkspaceChrome.AttachDrawerShell(
            retailDrawerOverlay, () => retailDrawerOverlay.IsVisible = false);
        content.Children.Add(PokemonTheme.Eyebrow("Pokémon storage"));
        content.Children.Add(RetailDrawerAction("⚡ Party", async () =>
        {
            retailShowParty = true;
            retailShowTools = false;
            ApplyRetailPaneLayout();
            await retailPartyScroll.ScrollToAsync(0, 0, false);
        }));
        content.Children.Add(RetailDrawerAction("▣ PC Boxes", async () =>
        {
            retailShowParty = false;
            retailShowTools = false;
            ApplyRetailPaneLayout();
            await retailPcScroll.ScrollToAsync(0, 0, false);
        }));
        content.Children.Add(RetailDrawerAction("🛠 Save tools", async () =>
        {
            retailShowTools = true;
            ApplyRetailPaneLayout();
            await retailToolsScroll.ScrollToAsync(0, 0, false);
        }));
        content.Children.Add(PokemonTheme.Eyebrow("PokéLab tools"));
        content.Children.Add(RetailDrawerAction("▣ Manage Pokémon", () =>
        {
            retailShowTools = false;
            ApplyRetailPaneLayout();
            ToggleRetailSelectionMode();
            return Task.CompletedTask;
        }));
        content.Children.Add(RetailDrawerAction("↶ Undo last storage action", () =>
        {
            pendingBoxSwap = null;
            pendingCopy = false;
            selectedRetail.Clear();
            if (session.UndoBoxSwap()) Render();
            return Task.CompletedTask;
        }));
        content.Children.Add(RetailDrawerAction("☆ Trainer, Bag & Pokédex editor",
            OpenMetadataEditorAsync));
        content.Children.Add(RetailDrawerAction("▦ PC box layout and names",
            OpenMetadataEditorAsync));
        content.Children.Add(PokemonTheme.Eyebrow("Mystery Gifts"));
        content.Children.Add(RetailDrawerAction("🎁 Mystery Gift Box", async () =>
            await Navigation.PushAsync(new MysteryGiftGalleryPage(session))));
        content.Children.Add(PokemonTheme.Eyebrow("Save workshop"));
        content.Children.Add(RetailDrawerAction("◉ Open another save", PickAnotherSaveAsync));
        content.Children.Add(RetailDrawerAction("↓ Export edited COPY", ExportAsync));
        content.Children.Add(RetailDrawerAction("📦 Export emulator ZIP", ExportEmulatorZipAsync));
        content.Children.Add(RetailDrawerAction("Discard previews", () =>
        {
            pendingBoxSwap = null;
            pendingCopy = false;
            retailMultiSelect = false;
            selectedRetail.Clear();
            session.DiscardAll();
            Render();
            return Task.CompletedTask;
        }));
        content.Children.Add(PokemonTheme.Hint(
            "Exports create separate validated files. Keep your original SaveData.bin and Backup.bin."));
        content.Children.Add(PokemonTheme.Eyebrow("Preferences"));
        content.Children.Add(RetailDrawerAction("⚙ Settings", async () =>
            await Navigation.PushAsync(new SettingsPage(SpearowGameTheme.Banner(profile)))));
        content.Children.Add(PokemonTheme.Hint(
            "Original Brilliant Diamond uses native PB8 validation. Encounter legality is not guaranteed."));
    }

    // Switch profiles safely: never discard Brilliant Diamond's RAM-only
    // previews by navigating away without a clear warning.
    private async Task PickAnotherSaveAsync()
    {
        // Keep the retail editor visible until the Android file picker
        // actually returns a file. Cancelling the picker retains this save,
        // its RAM previews, and the current Fold6 posture.
        if (session.TotalDraftCount > 0 &&
            !await DisplayAlert("Unsaved Pokémon edits",
                "You have RAM-only changes. Export a validated COPY before changing saves.",
                "Choose another save", "Keep editing"))
            return;
        FileResult? picked;
        try
        {
            picked = await FilePicker.Default.PickAsync();
        }
        catch (Exception ex)
        {
            await DisplayAlert("File picker unavailable", ex.Message, "OK");
            return;
        }
        if (picked is null) return;
        if (Navigation.NavigationStack.FirstOrDefault() is not MainPage browser)
        {
            await DisplayAlert("Cannot switch saves",
                "The shared PokéLab save browser is unavailable. No changes were discarded.", "OK");
            return;
        }
        // Import while THIS editor still covers the browser. Earlier code
        // popped first, exposing the blue "save recognised" landing page,
        // sometimes for several frames while Android reads the next file.
        // A rejected/invalid file leaves this editor and its drafts intact.
        bool loaded = await browser.OpenPickedSaveFromRetailAsync(picked);
        if (!loaded) return;
        if (!Navigation.NavigationStack.Contains(this)) return;
        if (Navigation.NavigationStack.LastOrDefault() == this)
        {
            // Brilliant Diamond -> Luminescent: only reveal the browser once
            // its new data and UI have been populated.
            await Navigation.PopAsync(animated: false);
        }
        else
        {
            // Brilliant Diamond -> Brilliant Diamond: the new editor was
            // pushed above this one; remove this stale page underneath it.
            Navigation.RemovePage(this);
        }
    }

    private async Task ConfirmReturnHomeAsync()
    {
        if (session.TotalDraftCount > 0 &&
            !await DisplayAlert("Unsaved Pokémon edits",
                "You have RAM-only changes. Export a validated COPY before switching saves, or return without exporting.",
                "Return without exporting", "Keep editing"))
            return;
        await Navigation.PopAsync();
    }

    protected override bool OnBackButtonPressed()
    {
        if (retailActionLayer.IsVisible)
        {
            DismissRetailActionPalette();
            return true;
        }
        if (retailHingeCarry is not null)
        {
            CancelRetailHingeCarry();
            Render();
            return true;
        }
        if (retailDrawerOverlay.IsVisible)
        {
            retailDrawerOverlay.IsVisible = false;
            return true;
        }
        _ = ConfirmReturnHomeAsync();
        return true;
    }

    protected override void OnAppearing()
    {
        base.OnAppearing();
#if ANDROID
        MainActivity.ObserveRetailTouches(this);
#endif
        if (Application.Current?.MainPage is NavigationPage nav)
            nav.BarBackgroundColor = SpearowGameTheme.Banner(profile);
        if (!observingRetailSpan)
        {
            observingRetailSpan = true;
            DualScreenInfo.Current.PropertyChanged += OnRetailFoldChanged;
            DualScreenInfo.Current.HingeAngleChanged += OnRetailHingeAngleChanged;
        }
        UpdateRetailSpanMode();
        _ = RefreshRetailHingeAngleAsync();
        // Gift staging happens on another page and can change PC previews.
        // Refresh when returning so the added Pokémon becomes visible.
        Render();
    }

    protected override void OnDisappearing()
    {
        if (observingRetailSpan)
        {
            DualScreenInfo.Current.PropertyChanged -= OnRetailFoldChanged;
            DualScreenInfo.Current.HingeAngleChanged -= OnRetailHingeAngleChanged;
            observingRetailSpan = false;
        }
        activeRetailDrag = null;
        activeRetailDragGroup = [];
        HideRetailBoxEdges();
        CancelRetailHingeCarry();
        HideRetailHingeCatchZone();
        DismissRetailActionPalette();
#if ANDROID
        MainActivity.ObserveRetailTouches(null);
        CancelRetailHold();
        retailTouchMotion.Reset();
        retailTouchCards.Clear();
        retailMenuOpenedForTouch = false;
        retailStationaryHoldEnteredNativeDrag = false;
#endif
        base.OnDisappearing();
    }

    protected override void OnSizeAllocated(double width, double height)
    {
        base.OnSizeAllocated(width, height);
        if (width <= 0 || height <= 0) return;
        retailWindowWidth = width;
        retailWindowHeight = height;
        if (retailDrawerOverlay.ColumnDefinitions.Count > 0)
            retailDrawerOverlay.ColumnDefinitions[0].Width =
                new GridLength(Math.Min(318, Math.Max(120, width - 42)));
        ApplyRetailPaneLayout();
    }

    private void OnRetailFoldChanged(object? sender, PropertyChangedEventArgs e) =>
        MainThread.BeginInvokeOnMainThread(UpdateRetailSpanMode);

    private void OnRetailHingeAngleChanged(object? sender, HingeAngleChangedEventArgs e) =>
        MainThread.BeginInvokeOnMainThread(() => SetRetailHingeAngle(e.HingeAngleInDegrees));

    private void SetRetailHingeAngle(double degrees)
    {
        double? next = !double.IsFinite(degrees) || degrees <= 0 || degrees > 220
            ? null : degrees;
        if (next == retailHingeAngle ||
            (next is double angle && retailHingeAngle is double previous &&
             Math.Abs(angle - previous) < 4 &&
             (angle is >= 25 and <= 150) == (previous is >= 25 and <= 150)))
            return;
        retailHingeAngle = next;
        ApplyRetailPaneLayout();
    }

    private async Task RefreshRetailHingeAngleAsync()
    {
        try
        {
            double angle = await DualScreenInfo.Current.GetHingeAngleAsync();
            MainThread.BeginInvokeOnMainThread(() => SetRetailHingeAngle(angle));
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine("Retail hinge angle unavailable: " + ex.Message);
        }
    }

    private void UpdateRetailSpanMode()
    {
        string? span = null;
        try
        {
            var info = DualScreenInfo.Current;
            if (info.SpanningBounds.Length >= 2)
            {
                string reported = info.SpanMode.ToString();
                if (reported is "Tall" or "Wide") span = reported;
            }
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine("Retail fold regions unavailable: " + ex.Message);
        }
        if (retailSpanMode == span) return;
        retailSpanMode = span;
        ApplyRetailPaneLayout();
    }

    private void ApplyRetailPaneLayout()
    {
        double width = retailWindowWidth > 0 ? retailWindowWidth : 400;
        double height = retailWindowHeight > 0 ? retailWindowHeight : 700;
        string nextMode = SpearowRetailLayoutPolicy.GetLayout(
            width, height, retailHingeAngle, retailSpanMode,
            PokelabPreferences.FoldableLayout);
        bool modeChanged = retailLayoutMode != nextMode;
        retailLayoutMode = nextMode;
        if (modeChanged)
        {
            // A Fold6 posture change moves every native drag hit target.
            // Cancel any in-flight retail transfer instead of completing it
            // against a different physical panel or an obsolete PC box.
            activeRetailDrag = null;
            activeRetailDragGroup = [];
            HideRetailBoxEdges();
            CancelRetailHingeCarry();
            HideRetailHingeCatchZone();
#if ANDROID
            // A pending 350ms long hold is bound to the OLD card coordinates.
            // Cancel it before any pane movement; otherwise the glass menu can
            // reopen over the new pane after the posture change.
            CancelRetailHold();
            retailTouchMotion.Reset();
            retailMenuOpenedForTouch = false;
            retailStationaryHoldEnteredNativeDrag = false;
#endif
            DismissRetailActionPalette();
            // No .Children.Remove/Add or Content reparenting here. Only
            // coordinates and Grid definitions change during hinge rotation.
            retailPaneGrid.ColumnDefinitions.Clear();
            retailPaneGrid.RowDefinitions.Clear();
            retailPaneGrid.ColumnSpacing = nextMode == "book" ? 20 : 12;
            retailPaneGrid.RowSpacing = nextMode == "flex" ? 18 : 10;
            if (nextMode is "book" or "side")
            {
                retailPaneGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Star });
                retailPaneGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Star });
                retailPaneGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Star });
                Grid.SetRow(retailPartyScroll, 0); Grid.SetColumn(retailPartyScroll, 0);
                Grid.SetRow(retailPcScroll, 0); Grid.SetColumn(retailPcScroll, 1);
            }
            else if (nextMode == "flex")
            {
                retailPaneGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Star });
                retailPaneGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Star });
                retailPaneGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Star });
                Grid.SetRow(retailPartyScroll, 0); Grid.SetColumn(retailPartyScroll, 0);
                Grid.SetRow(retailPcScroll, 1); Grid.SetColumn(retailPcScroll, 0);
            }
            else
            {
                retailPaneGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Star });
                retailPaneGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Star });
                Grid.SetRow(retailPartyScroll, 0); Grid.SetColumn(retailPartyScroll, 0);
                Grid.SetRow(retailPcScroll, 0); Grid.SetColumn(retailPcScroll, 0);
            }
        }
        bool dual = nextMode != "phone";
        retailPaneGrid.IsVisible = !retailShowTools;
        retailToolsScroll.IsVisible = retailShowTools;
        retailPartyScroll.IsVisible = !retailShowTools && (dual || retailShowParty);
        retailPcScroll.IsVisible = !retailShowTools && (dual || !retailShowParty);
        if (retailManagerPanel is not null)
            retailManagerPanel.IsVisible = !retailShowTools && !dual;
        if (retailDualManagerPanel is not null)
            retailDualManagerPanel.IsVisible = !retailShowTools && dual;
        // Phone uses the bound summary above the tabs, not a second copy
        // inside the scroller. Dual-pane Fold6 keeps the Book/Storage panels.
        if (retailPartyTrainerPanel is not null)
            retailPartyTrainerPanel.IsVisible = false;
        if (retailBookPartyIntro is not null)
            retailBookPartyIntro.IsVisible = dual;
        if (retailPartyHeadingRow is not null)
            retailPartyHeadingRow.IsVisible = !dual;
        // The old one-line retail-specific Party/PC hint was absent from the
        // Luminescent workspace and made the two phone layouts visibly differ.
        // Dual-pane posture information remains in the Storage panel.
        foldLayoutHint.IsVisible = false;
        Grid.SetRow(retailFloatingToolsHost, nextMode == "flex" ? 1 : 0);
        Grid.SetColumn(retailFloatingToolsHost, nextMode is "book" or "side" ? 1 : 0);
        double searchPaneWidth = nextMode is "book" or "side"
            ? Math.Max(190, (width - 54) / 2) : width - 34;
        pcSearchEntry.WidthRequest = Math.Clamp(searchPaneWidth - 25, 180, 330);
        retailSortOptions.WidthRequest = Math.Clamp(searchPaneWidth - 25, 180, 250);
        retailFloatingToolsHost.IsVisible = !retailShowTools && activeRetailDragGroup.Length == 0;
        pcSortToggleButton.IsVisible = session.CanExport &&
            boxPicker.SelectedIndex >= 0 && (dual || !retailShowParty);
        if (!pcSortToggleButton.IsVisible) retailSortOptions.IsVisible = false;
        if (retailStorageTabs is not null)
            retailStorageTabs.IsVisible = !retailShowTools && !dual;
        if (retailPcTrainerPanel is not null)
            retailPcTrainerPanel.IsVisible = false;
        ShowRetailBoxEdges();
        if (retailPartyShortcut is not null)
            retailPartyShortcut.BackgroundColor = !retailShowTools && (dual || retailShowParty)
                ? SpearowGameTheme.Banner(profile) : PokemonTheme.Inset;
        if (retailPcShortcut is not null)
            retailPcShortcut.BackgroundColor = !retailShowTools && (dual || !retailShowParty)
                ? SpearowGameTheme.Banner(profile) : PokemonTheme.Inset;
        if (retailToolsShortcut is not null)
            retailToolsShortcut.BackgroundColor = retailShowTools ? SpearowGameTheme.Banner(profile) : PokemonTheme.Inset;
        foldLayoutHint.Text = nextMode switch
        {
            "book" => "Book · Party left / PC Box right",
            "flex" => "Tabletop · Party above / PC Box below",
            "side" => "Flat landscape · Party left / PC Box right",
            _ => "Use Party / PC in the storage toolbar to change pages",
        };
        retailDualLayoutStatus.Text = "Layout: " + foldLayoutHint.Text;
        int pCols = RetailStorageColumns(isParty: true);
        int bCols = RetailStorageColumns(isParty: false);
        if (modeChanged || pCols != displayedPartyColumns || bCols != displayedBoxColumns)
        {
            displayedPartyColumns = pCols;
            displayedBoxColumns = bCols;
            Render();
        }
        UpdateRetailHingeCatchGeometry();
    }

    private int RetailStorageColumns(bool isParty)
    {
        double width = retailWindowWidth > 0 ? retailWindowWidth : 400;
        double paneWidth = retailLayoutMode is "book" or "side"
            ? Math.Max(190, (width - (retailLayoutMode == "book" ? 54 : 40)) / 2)
            : Math.Max(200, width - 32);
        return isParty && retailLayoutMode == "flex"
            ? 6 : SpearowRetailLayoutPolicy.StorageColumns(paneWidth);
    }

    private int FindFirstOccupiedBox()
    {
        for (int box = 0; box < session.Source.BoxCount; box++)
            for (int slot = 0; slot < session.Source.BoxSlotCount; slot++)
                if (session.Source.GetBoxSlotAtIndex(box, slot).Species != 0)
                    return box;
        return session.Source.BoxCount > 0 ? 0 : -1;
    }

    // Use exactly the responsive column thresholds and card proportions of
    // the Luminescent Party/PC browser. The save session remains native PB8.
    private static Grid NewRetailCardGrid(int columns)
    {
        var grid = new Grid
        {
            ColumnSpacing = PokelabPreferences.CompactCards ? 6 : 9,
            RowSpacing = PokelabPreferences.CompactCards ? 6 : 9,
        };
        for (int i = 0; i < columns; i++)
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Star });
        return grid;
    }

    private static void PlaceRetailCard(Grid grid, Border card, int index, int columns)
    {
        if (index % columns == 0)
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        Grid.SetColumn(card, index % columns);
        Grid.SetRow(card, index / columns);
        grid.Children.Add(card);
    }

    private Border CreateRetailEmptyCard(PokemonSlot slot)
    {
        bool compact = PokelabPreferences.CompactCards;
        var plus = new Border
        {
            WidthRequest = compact ? 42 : 52,
            HeightRequest = compact ? 42 : 52,
            BackgroundColor = PokemonTheme.Inset,
            Stroke = new SolidColorBrush(SpearowGameTheme.Banner(profile)),
            StrokeThickness = 2,
            StrokeShape = new RoundRectangle { CornerRadius = new CornerRadius(14) },
            HorizontalOptions = LayoutOptions.Center,
            Content = new Label
            {
                Text = "+", FontSize = compact ? 25 : 31,
                FontAttributes = FontAttributes.Bold, TextColor = PokemonTheme.Cream,
                HorizontalTextAlignment = TextAlignment.Center,
                VerticalTextAlignment = TextAlignment.Center,
            },
        };
        var body = new VerticalStackLayout
        {
            Spacing = compact ? 2 : 3,
            HorizontalOptions = LayoutOptions.Fill,
            Children =
            {
                plus,
                new Label { Text = "EMPTY SLOT", TextColor = PokemonTheme.Cream,
                    FontSize = compact ? 11 : 12, FontAttributes = FontAttributes.Bold,
                    HorizontalTextAlignment = TextAlignment.Center },
                new Label { Text = slot.IsParty ? "DROP HERE" : "+ Add Pokémon",
                    FontSize = compact ? 12 : 14, FontAttributes = FontAttributes.Bold,
                    HorizontalTextAlignment = TextAlignment.Center },
                new Label { Text = slot.IsParty ? "Move from PC" : $"Box slot {slot.Slot + 1}",
                    FontSize = 11, TextColor = PokemonTheme.Muted,
                    HorizontalTextAlignment = TextAlignment.Center },
            },
        };
        var card = PokemonTheme.Panel(body, PokemonTheme.PanelColor,
            SpearowGameTheme.Banner(profile), compact ? 6 : 8);
        card.MinimumHeightRequest = compact ? 115 : 145;
        AttachRetailDragDrop(card, slot, false);
        var tap = new TapGestureRecognizer();
        tap.Tapped += async (_, _) =>
        {
            if (retailHingeCarry is not null)
            {
                await PlaceRetailHingeHeldPokemonAsync(slot);
                return;
            }
            if (pendingBoxSwap is PokemonSlot selected && (!slot.IsParty || !pendingCopy))
                await CompleteRetailEmptyActionAsync(selected, slot);
            else if (!slot.IsParty && !retailMultiSelect)
                await CreatePokemonAsync(slot);
        };
        card.GestureRecognizers.Add(tap);
        return card;
    }

    private async Task CompleteRetailEmptyActionAsync(PokemonSlot selected, PokemonSlot destination)
    {
        if (destination.IsParty)
        {
            if (pendingCopy) return;
            pendingBoxSwap = null;
            try
            {
                session.MovePokemon(selected, destination);
                Render();
            }
            catch (Exception ex)
            {
                Render();
                await DisplayAlert("Party transfer blocked", ex.Message, "OK");
            }
        }
        else
            await CompleteEmptyPcActionAsync(selected, destination);
    }

    private static Border RetailCardSummary(int occupied, int total, int visible, bool filtered)
    {
        bool compact = PokelabPreferences.CompactCards;
        return PokemonTheme.Panel(new HorizontalStackLayout
        {
            Spacing = 8,
            Children =
            {
                PokemonTheme.Eyebrow($"{occupied} / {total} occupied"),
                PokemonTheme.Hint(filtered ? $" · {visible} matches" : " · Tap a Pokémon to edit"),
            },
        }, PokemonTheme.Inset, PokemonTheme.BorderColor, compact ? 6 : 9);
    }

    private void Render()
    {
#if ANDROID
        // Card controls will be recreated. A delayed hold must never open
        // actions for a detached card or a now-different Party/PC slot.
        CancelRetailHold();
        retailTouchMotion.Reset();
        retailMenuOpenedForTouch = false;
        retailTouchCards.Clear();
#endif
        selectedRetail.RemoveWhere(slot => session.GetCurrent(slot).Species == 0);
        // Trainer summary deliberately mirrors the Luminescent phone card.
        // Box occupancy is read from the RAM preview, not the imported bytes.
        int occupiedPc = 0;
        for (int box = 0; box < session.Source.BoxCount; box++)
            for (int index = 0; index < session.Source.BoxSlotCount; index++)
                if (session.GetCurrent(new PokemonSlot(false, box, index)).Species != 0)
                    occupiedPc++;
        retailTrainerCard.Text = $"Game: Pokémon Brilliant Diamond\n" +
            $"Loaded: {retailLoadedFileName}\n" +
            $"Trainer: {session.CurrentTrainer.Name}\n" +
            $"Party: {session.PartyCount}/6  •  Boxes: {session.Source.BoxCount}  •  Box Pokémon: {occupiedPc}\n" +
            "Original MD5 verified. Export a separate validated copy; keep your original and Backup.bin.";
        partyItems.Children.Clear();
        int limit = session.PartyCount;
        int columns = Math.Max(1, displayedPartyColumns > 0 ? displayedPartyColumns : RetailStorageColumns(true));
        var cards = NewRetailCardGrid(columns);
        for (int i = 0; i < limit; i++)
            AddPokemonCard(cards, new PokemonSlot(true, 0, i), i, columns);
        if (limit < 6)
            PlaceRetailCard(cards, CreateRetailEmptyCard(new PokemonSlot(true, 0, limit)), limit, columns);
        partyItems.Children.Add(RetailCardSummary(limit, 6, limit, false));
        partyItems.Children.Add(cards);
        if (limit < 6 && !pendingCopy && pendingBoxSwap is PokemonSlot chosenSource)
        {
            var nextParty = new PokemonSlot(true, 0, limit);
            var appendButton = PokemonTheme.PrimaryButton($"+ Move selected Pokémon to Party slot {limit + 1}");
            appendButton.Clicked += async (_, _) =>
            {
                try
                {
                    pendingBoxSwap = null;
                    session.MovePokemon(chosenSource, nextParty);
                    Render();
                }
                catch (Exception ex)
                {
                    pendingBoxSwap = null;
                    Render();
                    await DisplayAlert("Party transfer blocked", ex.Message, "OK");
                }
            };
            partyItems.Children.Add(appendButton);
        }
        for (int i = 0; i < boxPicker.Items.Count; i++)
        {
            string label = $"Box {i + 1} · {session.GetBoxName(i)}";
            if (boxPicker.Items[i] != label) boxPicker.Items[i] = label;
        }
        RenderBox();
        pendingLabel.Text = $"{session.DraftCount} pending Pokémon slot(s), {session.MetadataDraftCount} save-data preview(s) stored only in RAM.";
        exportButton.IsEnabled = session.CanExport && session.TotalDraftCount > 0;
        emulatorZipButton.IsEnabled = session.CanExport && session.TotalDraftCount > 0;
        discardButton.IsEnabled = session.TotalDraftCount > 0;
        undoSwapButton.IsEnabled = session.CanUndoBoxSwap;
        retailDualUndoButton.IsEnabled = session.CanUndoBoxSwap;
        retailDualUndoButton.IsVisible = session.CanUndoBoxSwap;
        retailDualStatus.Text = session.TotalDraftCount == 0
            ? "No unsaved previews"
            : $"{session.DraftCount} Pokémon + {session.MetadataDraftCount} save-data preview(s)";
        metadataButton.IsEnabled = session.CanExport;
        createButton.IsEnabled = session.CanExport;
        giftsButton.IsEnabled = session.CanExport;
        sortBoxButton.IsEnabled = session.CanExport && !retailMultiSelect;
        pcSortToggleButton.IsEnabled = session.CanExport && !retailMultiSelect;
        pcSortToggleButton.IsVisible = session.CanExport && boxPicker.SelectedIndex >= 0 &&
            (retailLayoutMode != "phone" || !retailShowParty);
        if (!pcSortToggleButton.IsVisible) retailSortOptions.IsVisible = false;
        pcSearchToggleButton.IsEnabled = boxPicker.SelectedIndex >= 0;
        retailSelectButton.IsEnabled = retailDualSelectButton.IsEnabled = session.CanExport;
        retailSelectButton.Text = retailDualSelectButton.Text =
            retailMultiSelect ? "☑ Selecting • Done" : "☐ Select";
        if (retailTrashDropZone.Content is Label trashLabel)
            trashLabel.Text = selectedRetail.Count > 0
                ? $"🗑 Delete {selectedRetail.Count}" : "🗑 Trash Can";
        if (retailDualTrashDropZone.Content is Label dualTrashLabel)
            dualTrashLabel.Text = selectedRetail.Count > 0
                ? $"🗑 Delete {selectedRetail.Count} selected"
                : "🗑 TRASH CAN · Drag Pokémon here";
        undoSwapButton.Text = "↶ Undo";
        retailSelectionLabel.Text = $"{selectedRetail.Count} selected · Hold and drag a group, or use the batch actions";
        retailSelectionLabel.IsVisible = retailMultiSelect;
        retailMoveSelectedButton.IsVisible = retailPartySelectedButton.IsVisible = retailMultiSelect;
        bool hasSelection = retailMultiSelect && selectedRetail.Count != 0;
        if (retailBulkActionRow is not null)
            retailBulkActionRow.IsVisible = hasSelection;
        retailTrashDropZone.IsEnabled = retailDualTrashDropZone.IsEnabled = session.CanExport;
        retailMoveSelectedButton.IsEnabled = hasSelection && boxPicker.SelectedIndex >= 0;
        retailPartySelectedButton.IsEnabled = hasSelection &&
            selectedRetail.All(slot => !slot.IsParty) &&
            session.PartyCount + selectedRetail.Count <= 6;

    }

    private async Task SortRetailBoxAsync(PokemonBoxSortOrder order, string description)
    {
        retailSortOptions.IsVisible = false;
        if (!session.CanExport || retailMultiSelect ||
            activeRetailDragGroup.Length != 0 || boxPicker.SelectedIndex < 0 ||
            (retailLayoutMode == "phone" && retailShowParty)) return;
        int box = boxPicker.SelectedIndex;
        bool approved = await DisplayAlert($"Sort PC Box {box + 1}?",
            $"Sort every Pokémon in PC Box {box + 1} by {description}, moving empty slots to the end? " +
            "This also reorders Pokémon hidden by a search. Your Party and other boxes remain unchanged. " +
            "Undo restores the entire operation, and only a validated exported COPY saves it.",
            "Sort this box", "Cancel");
        if (!approved || boxPicker.SelectedIndex != box || activeRetailDragGroup.Length != 0)
            return;
        try
        {
            int moved = session.SortBox(box, order);
            pendingBoxSwap = null;
            pendingCopy = false;
            Render();
            if (moved > 0)
                await DisplayAlert("PC box sorted",
                    $"{moved} slot(s) staged in RAM. Undo reverses the sort until a validated copy is exported.", "OK");
        }
        catch (Exception ex)
        {
            await DisplayAlert("Sort blocked", ex.Message, "OK");
        }
    }

    private void RenderBox()
    {
#if ANDROID
        // Switching boxes replaces every PC card; invalidate the old hold
        // and any stale native drag before repopulating its hit targets.
        CancelRetailHold();
        retailTouchMotion.Reset();
        retailMenuOpenedForTouch = false;
        retailStationaryHoldEnteredNativeDrag = false;
        retailTouchCards.RemoveAll(candidate => !candidate.Slot.IsParty);
#endif
        boxItems.Children.Clear();
        previousBoxButton.IsEnabled = boxPicker.SelectedIndex > 0;
        nextBoxButton.IsEnabled = boxPicker.SelectedIndex >= 0 &&
            boxPicker.SelectedIndex < boxPicker.Items.Count - 1;
        swapStatusLabel.Text = pendingBoxSwap is PokemonSlot selected
            ? (pendingCopy ? $"Copy from {selected.Description}: choose an empty PC slot"
                           : $"Move from {selected.Description}: choose a destination")
            : "Tap to edit · hold and drag to move · ⋯ for glass actions";
        if (boxPicker.SelectedIndex < 0) return;
        int box = boxPicker.SelectedIndex;
        int columns = Math.Max(1, displayedBoxColumns > 0 ? displayedBoxColumns : RetailStorageColumns(false));
        var cards = NewRetailCardGrid(columns);
        int found = 0, visible = 0, occupied = 0;
        string filter = (pcSearchEntry.Text ?? "").Trim();
        bool showEmpty = PokelabPreferences.ShowEmptyBoxSlots || pendingBoxSwap is not null;
        for (int i = 0; i < session.Source.BoxSlotCount; i++)
        {
            var slot = new PokemonSlot(false, box, i);
            var pk = session.GetCurrent(slot);
            if (pk.Species == 0)
            {
                if (showEmpty && filter.Length == 0)
                    PlaceRetailCard(cards, CreateRetailEmptyCard(slot), visible++, columns);
                continue;
            }
            occupied++;
            if (filter.Length != 0 &&
                !PokemonText.Name(pk).Contains(filter, StringComparison.OrdinalIgnoreCase) &&
                !pk.Species.ToString(CultureInfo.InvariantCulture).Contains(filter, StringComparison.OrdinalIgnoreCase))
                continue;
            found++;
            AddPokemonCard(cards, slot, visible++, columns);
        }
        boxItems.Children.Add(RetailCardSummary(occupied, session.Source.BoxSlotCount, found, filter.Length > 0));
        if (visible > 0) boxItems.Children.Add(cards);
        else boxItems.Children.Add(PokemonTheme.Hint(
            filter.Length != 0 ? "No matching Pokémon in this box."
                : "No occupied Pokémon. Turn on empty slots or use + Create Pokémon."));
    }

    private bool CanRetailDragTo(PokemonSlot destination)
    {
        if (!session.CanExport || activeRetailDrag is not PokemonSlot source)
            return false;
        if (retailMultiSelect)
        {
            var group = activeRetailDragGroup;
            if (group.Length == 0 || group.Length > session.Source.BoxSlotCount ||
                !group.Contains(source)) return false;
            var selectedSet = group.ToHashSet();
            if (group.Any(slot =>
            {
                var pk = session.GetCurrent(slot);
                return !session.SupportedInRetail(pk) ||
                    (!slot.IsParty && session.Source.IsSlotOverwriteProtected(slot.Box, slot.Slot));
            }))
                return false;
            if (destination.IsParty)
                return group.All(slot => !slot.IsParty) &&
                    destination.Slot == session.PartyCount &&
                    session.PartyCount + group.Length <= 6;
            if (group.Count(slot => slot.IsParty) >= session.PartyCount)
                return false;
            // The target may be occupied by one of the selected Pokémon;
            // unselected occupied PC slots and protected slots are skipped.
            int available = Enumerable.Range(0, session.Source.BoxSlotCount)
                .Select(i => new PokemonSlot(false, destination.Box,
                    (destination.Slot + i) % session.Source.BoxSlotCount))
                .Count(slot => !session.Source.IsSlotOverwriteProtected(slot.Box, slot.Slot) &&
                    (selectedSet.Contains(slot) || session.GetCurrent(slot).Species == 0));
            return available >= group.Length &&
                (group.Length != 1 || source != destination);
        }
        if (source == destination) return false;
        var moved = session.GetCurrent(source);
        var target = session.GetCurrent(destination);
        if (!session.SupportedInRetail(moved) ||
            (target.Species != 0 && !session.SupportedInRetail(target)))
            return false;
        if ((!source.IsParty && session.Source.IsSlotOverwriteProtected(source.Box, source.Slot)) ||
            (!destination.IsParty && session.Source.IsSlotOverwriteProtected(destination.Box, destination.Slot)))
            return false;
        int count = session.PartyCount;
        if (destination.IsParty && target.Species == 0 &&
            (destination.Slot != count || count >= 6 || source.IsParty))
            return false;
        if (source.IsParty && !destination.IsParty && target.Species == 0 && count <= 1)
            return false;
        return true;
    }

    private bool CanRetailDropInTrash()
    {
        var group = activeRetailDragGroup;
        if (!session.CanExport || activeRetailDrag is null || group.Length == 0)
            return false;
        int partyDeleteCount = group.Count(slot => slot.IsParty);
        // A party must never become empty; the underlying session repeats
        // this and other save-specific checks before staging the deletion.
        if (partyDeleteCount >= session.PartyCount)
            return false;
        return group.All(slot =>
            session.GetCurrent(slot).Species != 0 &&
            session.SupportedInRetail(session.GetCurrent(slot)) &&
            (slot.IsParty || !session.Source.IsSlotOverwriteProtected(slot.Box, slot.Slot)));
    }

    private void AttachRetailTrashDropZone(Border target)
    {
        var normalStroke = target.Stroke;
        var drop = new DropGestureRecognizer();
        drop.DragOver += (_, args) =>
        {
#if ANDROID
            ConfirmRetailNativeMovement();
#endif
            bool allowed = CanRetailDropInTrash();
            args.AcceptedOperation = allowed
                ? DataPackageOperation.Copy : DataPackageOperation.None;
            target.Stroke = allowed
                ? new SolidColorBrush(PokemonTheme.Yellow) : normalStroke;
        };
        drop.DragLeave += (_, _) => target.Stroke = normalStroke;
        drop.Drop += async (_, _) =>
        {
            target.Stroke = normalStroke;
#if ANDROID
            // A stationary hold that entered MAUI native drag must not
            // trigger deletion without real motion to the Trash Can.
            if (retailStationaryHoldEnteredNativeDrag) return;
#endif
            if (!CanRetailDropInTrash()) return;
            // Snapshot before awaiting the confirmation dialog. MAUI may fire
            // DropCompleted on the source and clear the drag state meantime.
            var dragged = activeRetailDragGroup.ToArray();
            activeRetailDrag = null;
            activeRetailDragGroup = [];
            HideRetailBoxEdges();
            await TrashRetailSlotsAsync(dragged);
        };
        target.GestureRecognizers.Add(drop);
        var tap = new TapGestureRecognizer();
        tap.Tapped += async (_, _) => await TrashSelectedRetailAsync();
        target.GestureRecognizers.Add(tap);
    }

    private void ShowRetailBoxEdges()
    {
        bool visible = activeRetailDragGroup.Length != 0 &&
            !retailShowTools && retailPcScroll.IsVisible &&
            boxPicker.SelectedIndex >= 0;
        retailFloatingToolsHost.IsVisible = !retailShowTools &&
            activeRetailDragGroup.Length == 0;
        retailLeftBoxEdge.IsVisible = visible && boxPicker.SelectedIndex > 0;
        retailRightBoxEdge.IsVisible = visible &&
            boxPicker.SelectedIndex + 1 < boxPicker.Items.Count;
    }

    private void HideRetailBoxEdges()
    {
        retailLeftBoxEdge.IsVisible = false;
        retailRightBoxEdge.IsVisible = false;
        retailFloatingToolsHost.IsVisible = !retailShowTools;
    }

    private void AttachRetailBoxEdgeNavigation(Border edge, int direction)
    {
        var drop = new DropGestureRecognizer();
        drop.DragOver += (_, args) =>
        {
#if ANDROID
            ConfirmRetailNativeMovement();
#endif
            bool valid = activeRetailDragGroup.Length != 0 &&
                !retailShowTools && retailPcScroll.IsVisible &&
                boxPicker.SelectedIndex >= 0;
            args.AcceptedOperation = valid
                ? DataPackageOperation.Copy : DataPackageOperation.None;
            if (!valid) return;
            var now = DateTime.UtcNow;
            // Use the existing, regression-tested hover delay and cooldown:
            // a stationary long press does not instantly change the PC box.
            if (!BoxEdgeNavigationPolicy.CanSwitch(
                boxPicker.SelectedIndex, boxPicker.Items.Count, direction,
                now - retailDragStartedUtc, now - retailLastEdgeSwitchUtc))
                return;
            retailLastEdgeSwitchUtc = now;
            boxPicker.SelectedIndex += direction;
            swapStatusLabel.Text = $"Box {boxPicker.SelectedIndex + 1} · drop on a Pokémon slot to move";
            ShowRetailBoxEdges();
        };
        // The edge is exclusively navigation, never a Pokémon destination.
        drop.Drop += (_, _) =>
        {
            if (activeRetailDragGroup.Length != 0)
                swapStatusLabel.Text = "Box navigation only. Drop onto a PC slot to move.";
        };
        edge.GestureRecognizers.Add(drop);
    }

    // Gesture-only convenience. Every transfer still goes through the native
    // save session's guarded MovePokemon operation, including Party compaction,
    // battle-team protection and reversible RAM previews.
    private void AttachRetailDragDrop(Border card, PokemonSlot destination, bool occupied)
    {
        if (occupied)
        {
            var drag = new DragGestureRecognizer();
            drag.DragStarting += (_, args) =>
            {
#if ANDROID
                // QA8 showed why cancel-on-stationary breaks real dragging:
                // Android invokes DragStarting at the long-click timeout
                // BEFORE the finger moves. Cancelling here permanently aborts
                // this touch sequence; later motion cannot restart the drag.
                // Let MAUI create its drag shadow and accept the subsequent
                // movement. Both profiles expose a visible ⋯ menu for actions
                // without stealing the drag's Android long-click.
                CancelRetailHold();
                retailMenuOpenedForTouch = false;
                retailStationaryHoldEnteredNativeDrag = false;
                DismissRetailActionPalette();
#else
                DismissRetailActionPalette();
#endif
                if (!session.CanExport ||
                    !session.SupportedInRetail(session.GetCurrent(destination)) ||
                    (!destination.IsParty && session.Source.IsSlotOverwriteProtected(destination.Box, destination.Slot)) ||
                    (retailMultiSelect && !selectedRetail.Contains(destination)))
                {
                    args.Cancel = true;
                    return;
                }
                CancelRetailHingeCarry();
                activeRetailDrag = destination;
                activeRetailDragGroup = retailMultiSelect
                    ? selectedRetail.OrderBy(slot => slot.IsParty ? 0 : 1)
                        .ThenBy(slot => slot.Box).ThenBy(slot => slot.Slot).ToArray()
                    : [destination];
                args.Data.Text = activeRetailDragGroup.Length == 1
                    ? destination.Description : $"{activeRetailDragGroup.Length} selected Pokémon";
                retailDragStartedUtc = DateTime.UtcNow;
                retailLastEdgeSwitchUtc = DateTime.MinValue;
                ShowRetailBoxEdges();
                UpdateRetailHingeCatchGeometry();
                card.Opacity = 0.65;
            };
            drag.DropCompleted += (_, _) =>
            {
                activeRetailDrag = null;
                activeRetailDragGroup = [];
#if ANDROID
                retailStationaryHoldEnteredNativeDrag = false;
#endif
                HideRetailBoxEdges();
                HideRetailHingeCatchZone();
                card.Opacity = 1;
            };
            card.GestureRecognizers.Add(drag);
        }

        var normalStroke = card.Stroke;
        var drop = new DropGestureRecognizer();
        drop.DragOver += (_, args) =>
        {
#if ANDROID
            ConfirmRetailNativeMovement();
#endif
            bool allowed = CanRetailDragTo(destination);
            args.AcceptedOperation = allowed
                ? DataPackageOperation.Copy : DataPackageOperation.None;
            card.Stroke = allowed ? new SolidColorBrush(PokemonTheme.Yellow) : normalStroke;
        };
        drop.DragLeave += (_, _) => card.Stroke = normalStroke;
        drop.Drop += async (_, _) =>
        {
            card.Stroke = normalStroke;
#if ANDROID
            if (retailStationaryHoldEnteredNativeDrag) return;
#endif
            if (!CanRetailDragTo(destination) || activeRetailDrag is not PokemonSlot source)
                return;
            var dragged = activeRetailDragGroup;
            bool groupMode = retailMultiSelect;
            activeRetailDrag = null;
            activeRetailDragGroup = [];
            HideRetailBoxEdges();
            try
            {
                if (groupMode)
                {
                    session.MovePokemonBatch(dragged, destination);
                    selectedRetail.Clear();
                    retailMultiSelect = false;
                }
                else
                    session.MovePokemon(source, destination);
                pendingBoxSwap = null;
                pendingCopy = false;
                Render();
            }
            catch (Exception ex)
            {
                Render();
                await DisplayAlert("Drag transfer blocked", ex.Message, "OK");
            }
        };
        card.GestureRecognizers.Add(drop);
    }

    private void AddPokemonCard(Grid target, PokemonSlot slot, int index, int columns)
    {
        var pk = session.GetCurrent(slot);
        if (pk.Species == 0) return;
        bool compact = PokelabPreferences.CompactCards;
        bool compatible = session.SupportedInRetail(pk);
        var body = PokemonStorageCardContent.CreateOccupied(
            pk, compact, session.HasDraft(slot),
            pk.Form == 0 ? null : $"Form {pk.Form}");
        var cardBody = new Grid();
        cardBody.Children.Add(body);
        if (compatible && session.CanExport && !retailMultiSelect)
        {
            // Small overflow target, not another full-height button row.
            var actions = PokemonTheme.SecondaryButton("⋯");
            actions.WidthRequest = 38;
            actions.HeightRequest = 34;
            actions.MinimumHeightRequest = 34;
            actions.FontSize = 17;
            actions.Padding = new Thickness(0);
            actions.HorizontalOptions = LayoutOptions.End;
            actions.VerticalOptions = LayoutOptions.Start;
            actions.Clicked += async (_, _) => await ShowRetailPokemonMenuAsync(slot, actions);
            cardBody.Children.Add(actions);
        }
        var card = PokemonTheme.Panel(cardBody, PokemonTheme.PanelColor,
            selectedRetail.Contains(slot) || (compatible && pk.IsShiny)
                ? PokemonTheme.Yellow : PokemonTheme.BorderColor,
            selectedRetail.Contains(slot) ? 4 : compact ? 6 : 8);
        if (selectedRetail.Contains(slot)) card.StrokeThickness = 3;
        card.MinimumHeightRequest = compact ? 115 : 145;
        SemanticProperties.SetDescription(card,
            $"{PokemonText.Name(pk)}{(pk.IsShiny ? ", shiny" : "")}" +
            (compatible ? ". Tap to edit; overflow for actions; hold to drag."
                        : ". Unsupported original BD form; editing disabled."));
        var tap = new TapGestureRecognizer();
        tap.Tapped += async (_, _) =>
        {
            if (retailHingeCarry is not null)
            {
                await PlaceRetailHingeHeldPokemonAsync(slot);
                return;
            }
#if ANDROID
            // A long hold is not an accidental ordinary tap-to-edit.
            if (DateTime.UtcNow < retailIgnoreCardTapUntilUtc) return;
#endif
            if (retailMultiSelect)
                ToggleRetailSelection(slot);
            else if (compatible && session.CanExport)
                await OpenEditorAsync(slot);
        };
        card.GestureRecognizers.Add(tap);
#if ANDROID
        if (compatible && session.CanExport)
            retailTouchCards.Add((new WeakReference<Border>(card), slot));
#endif
        AttachRetailDragDrop(card, slot, true);
        PlaceRetailCard(target, card, index, columns);
    }

    private void ToggleRetailSelectionMode()
    {
        // Drawer and compact toolbar must have identical state transitions.
        retailMultiSelect = !retailMultiSelect;
        selectedRetail.Clear();
        pendingBoxSwap = null;
        pendingCopy = false;
        activeRetailDrag = null;
        activeRetailDragGroup = [];
        CancelRetailHingeCarry();
        HideRetailHingeCatchZone();
        Render();
    }

    private void ToggleRetailSelection(PokemonSlot slot)
    {
        if (!retailMultiSelect || !session.CanExport) return;
        var pk = session.GetCurrent(slot);
        if (!session.SupportedInRetail(pk) ||
            (!slot.IsParty && session.Source.IsSlotOverwriteProtected(slot.Box, slot.Slot)))
            return;
        if (!selectedRetail.Add(slot)) selectedRetail.Remove(slot);
        Render();
    }

#if ANDROID
    private static bool RetailHitTest(View view, float rawX, float rawY)
    {
        if (view.Handler?.PlatformView is not Android.Views.View native ||
            !native.IsShown || native.Width <= 0 || native.Height <= 0)
            return false;
        var point = new int[2];
        native.GetLocationOnScreen(point);
        return rawX >= point[0] && rawX <= point[0] + native.Width &&
               rawY >= point[1] && rawY <= point[1] + native.Height;
    }

    private void ConfirmRetailNativeMovement()
    {
        // DragOver on a different native drop target proves the gesture
        // moved; the long-hold menu no longer owns this touch.
        if (!retailStationaryHoldEnteredNativeDrag) return;
        retailStationaryHoldEnteredNativeDrag = false;
        retailMenuOpenedForTouch = false;
        DismissRetailActionPalette();
    }

    private void CancelRetailHold()
    {
        var previous = pendingRetailHold;
        pendingRetailHold = null;
        if (previous is null) return;
        previous.Cancel();
        previous.Dispose();
    }

    /// <summary>
    /// Observes Android motion without consuming it. The glass menu opens
    /// after a stationary hold, but actual movement belongs to MAUI drag/drop.
    /// </summary>
    internal void ObserveAndroidTouch(Android.Views.MotionEvent touch)
    {
        if (touch.ActionMasked == Android.Views.MotionEventActions.Down)
        {
            if (retailActionLayer.IsVisible)
            {
                if (RetailHitTest(retailActionCard, touch.RawX, touch.RawY))
                {
                    CancelRetailHold();
                    retailTouchMotion.Reset();
                    return;
                }
                DismissRetailActionPalette();
            }
            CancelRetailHold();
            retailMenuOpenedForTouch = false;
            retailStationaryHoldEnteredNativeDrag = false;
            retailTouchMotion.Begin(touch.RawX, touch.RawY, touch.EventTime, false);
            if (retailDrawerOverlay.IsVisible || retailShowTools || !session.CanExport)
                return;
            for (int i = retailTouchCards.Count - 1; i >= 0; i--)
            {
                var candidate = retailTouchCards[i];
                if (!candidate.Card.TryGetTarget(out var card))
                {
                    retailTouchCards.RemoveAt(i);
                    continue;
                }
                if (!RetailHitTest(card, touch.RawX, touch.RawY))
                    continue;
                var pk = session.GetCurrent(candidate.Slot);
                if (pk.Species == 0 || !session.SupportedInRetail(pk) ||
                    (!candidate.Slot.IsParty &&
                        session.Source.IsSlotOverwriteProtected(
                            candidate.Slot.Box, candidate.Slot.Slot)))
                    continue;
                // The native DragGestureRecognizer handles the long-click.
                // Starting a 350ms popup here would compete with Android's
                // 500ms drag and cancel the only DragStarting event.
                // Users can tap the card's visible ⋯ button for the glass menu.
                break;
            }
        }
        else if (touch.ActionMasked == Android.Views.MotionEventActions.Move)
        {
            if (!retailTouchMotion.Pressed) return;
            float density = (float)Math.Max(1,
                Microsoft.Maui.Devices.DeviceDisplay.MainDisplayInfo.Density);
            bool previouslyMoved = retailTouchMotion.MovedBeyondHold;
            if (retailTouchMotion.Move(touch.RawX, touch.RawY, density) &&
                !previouslyMoved)
            {
                CancelRetailHold();
                // Do not dismiss a hold menu because of elapsed time alone.
                // The measured movement is the hand-off to the native drag.
                if (retailMenuOpenedForTouch)
                    DismissRetailActionPalette();
                retailMenuOpenedForTouch = false;
                retailStationaryHoldEnteredNativeDrag = false;
            }
        }
        else if (touch.ActionMasked is Android.Views.MotionEventActions.Up
                     or Android.Views.MotionEventActions.Cancel
                     or Android.Views.MotionEventActions.PointerDown
                     or Android.Views.MotionEventActions.PointerUp)
        {
            // A second finger (fold grip / pinch / accessibility gesture)
            // invalidates the stationary single-finger long press.
            CancelRetailHold();
            retailTouchMotion.Reset();
            retailMenuOpenedForTouch = false;
            retailStationaryHoldEnteredNativeDrag = false;
        }
    }

    private async Task OpenRetailStationaryHoldAsync(
        PokemonSlot slot, Border anchor, CancellationTokenSource hold)
    {
        try
        {
            await Task.Delay(350, hold.Token);
            if (hold.IsCancellationRequested ||
                !ReferenceEquals(pendingRetailHold, hold) ||
                !retailTouchMotion.Pressed || retailTouchMotion.MovedBeyondHold ||
                retailDrawerOverlay.IsVisible || retailShowTools ||
                activeRetailDragGroup.Length != 0 ||
                anchor.Handler?.PlatformView is not Android.Views.View native ||
                !native.IsShown ||
                session.GetCurrent(slot).Species == 0)
                return;
            retailMenuOpenedForTouch = true;
            retailIgnoreCardTapUntilUtc = DateTime.UtcNow.AddMilliseconds(950);
            await ShowRetailPokemonMenuAsync(slot, anchor);
        }
        catch (OperationCanceledException) { }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine("Fearow stationary hold menu: " + ex.Message);
        }
    }
#endif

    private void DismissRetailActionPalette()
    {
        retailActionLayer.IsVisible = false;
        retailActionCard.IsVisible = false;
        var completion = retailActionCompletion;
        retailActionCompletion = null;
        completion?.TrySetResult(null);
    }

    private Task<string?> GetRetailPokemonActionAsync(View? anchor,
        string title, string[] choices)
    {
        // Only the glass card consumes input. Native card drag and box scroll
        // keep working outside it, just as in the Luminescent workspace.
        DismissRetailActionPalette();
        var completion = new TaskCompletionSource<string?>(
            TaskCreationOptions.RunContinuationsAsynchronously);
        retailActionCompletion = completion;
        var actions = choices.Concat(["✕ Close menu"]).ToArray();
        PokemonWorkspaceChrome.PopulateActionPalette(retailActionItems,
            title, actions, selected =>
            {
                if (!ReferenceEquals(retailActionCompletion, completion)) return;
                retailActionCompletion = null;
                retailActionLayer.IsVisible = false;
                retailActionCard.IsVisible = false;
                completion.TrySetResult(selected == "✕ Close menu" ? null : selected);
            });

        double viewWidth = retailActionLayer.Width > 0
            ? retailActionLayer.Width
            : Math.Max(300, retailWindowWidth > 0 ? retailWindowWidth : Width);
        double viewHeight = retailActionLayer.Height > 0
            ? retailActionLayer.Height
            : Math.Max(500, retailWindowHeight > 0 ? retailWindowHeight : Height);
        double popupWidth = Math.Min(264, Math.Max(190, viewWidth - 30));
        double popupHeight = 49 + actions.Length * 46 + 20;
        double x = 12, y = 92;
#if ANDROID
        if (anchor?.Handler?.PlatformView is Android.Views.View native &&
            retailActionLayer.Handler?.PlatformView is Android.Views.View window)
        {
            var cardPosition = new int[2];
            var rootPosition = new int[2];
            native.GetLocationOnScreen(cardPosition);
            window.GetLocationOnScreen(rootPosition);
            double density = Math.Max(1, Microsoft.Maui.Devices.DeviceDisplay.MainDisplayInfo.Density);
            double cardX = (cardPosition[0] - rootPosition[0]) / density;
            double cardY = (cardPosition[1] - rootPosition[1]) / density;
            double cardWidth = native.Width / density;
            double right = cardX + cardWidth + 8;
            double left = cardX - popupWidth - 8;
            x = right + popupWidth < viewWidth - 46 ? right :
                left >= 46 ? left :
                Math.Max(8, Math.Min(viewWidth - popupWidth - 8, cardX + 10));
            y = cardY;
        }
#endif
        x = Math.Clamp(x, 8, Math.Max(8, viewWidth - popupWidth - 8));
        y = Math.Clamp(y, 8, Math.Max(8, viewHeight - popupHeight - 8));
        retailActionCard.WidthRequest = popupWidth;
        retailActionCard.Margin = new Thickness(x, y, 0, 0);
        retailActionCard.IsVisible = true;
        retailActionLayer.IsVisible = true;
        return completion.Task;
    }

    private async Task ShowRetailPokemonMenuAsync(PokemonSlot slot, View? anchor = null)
    {
        if (!session.CanExport || retailMultiSelect) return;
        var pokemon = session.GetCurrent(slot);
        if (!session.SupportedInRetail(pokemon)) return;
        const string edit = "✎ Edit Pokémon";
        const string send = "📦 Send to…";
        const string copy = "▣ Copy to…";
        const string move = "↔ Move / swap with a slot";
        const string select = "☑ Select Pokémon";
        const string trash = "🗑 Trash Pokémon";
        const string undo = "↶ Undo last PC / Party action";
        var choices = new List<string> { edit, send, copy, move, select, trash };
        if (session.CanUndoBoxSwap) choices.Add(undo);
        string? chosen = await GetRetailPokemonActionAsync(anchor,
            $"{PokemonText.Name(pokemon)} · {slot.Description}",
            choices.ToArray());
        if (chosen is null) return;

        // The action sheet can close after a separate gesture or a save preview
        // change. Never act on an empty, replaced or protected source record.
        if (session.GetCurrent(slot).Species != pokemon.Species ||
            (!slot.IsParty && session.Source.IsSlotOverwriteProtected(slot.Box, slot.Slot)))
            return;

        try
        {
            switch (chosen)
            {
                case edit:
                    await OpenEditorAsync(slot);
                    break;
                case send:
                    await SendRetailPokemonAsync(slot, copy: false);
                    break;
                case copy:
                    await SendRetailPokemonAsync(slot, copy: true);
                    break;
                case move:
                    if (pendingBoxSwap is PokemonSlot earlier && earlier != slot)
                    {
                        pendingBoxSwap = null;
                        pendingCopy = false;
                        session.MovePokemon(earlier, slot);
                    }
                    else
                    {
                        pendingBoxSwap = pendingBoxSwap == slot ? null : slot;
                        pendingCopy = false;
                    }
                    Render();
                    break;
                case select:
                    retailMultiSelect = true;
                    selectedRetail.Clear();
                    ToggleRetailSelection(slot);
                    break;
                case trash:
                    if (!await DisplayAlert("Trash Pokémon preview",
                        $"Remove {PokemonText.Name(pokemon)} from {slot.Description}? " +
                        "Undo can restore the entire action. The imported save is untouched.",
                        "Trash preview", "Cancel")) return;
                    session.DeletePokemon(slot);
                    pendingBoxSwap = null;
                    pendingCopy = false;
                    Render();
                    break;
                case undo:
                    if (session.CanUndoBoxSwap && session.UndoBoxSwap())
                    {
                        pendingBoxSwap = null;
                        pendingCopy = false;
                        Render();
                    }
                    break;
            }
        }
        catch (Exception ex)
        {
            pendingBoxSwap = null;
            pendingCopy = false;
            Render();
            await DisplayAlert("Pokémon action blocked", ex.Message, "OK");
        }
    }

    private async Task SendRetailPokemonAsync(PokemonSlot source, bool copy)
    {
        var pokemon = session.GetCurrent(source);
        if (!session.SupportedInRetail(pokemon)) return;
        var destinations = new List<(string Label, PokemonSlot Slot)>();
        if (!copy && !source.IsParty && session.PartyCount < 6)
        {
            destinations.Add(("⚡ Party · next empty slot",
                new PokemonSlot(true, 0, session.PartyCount)));
        }

        // Only show a box if an unprotected, empty target exists. Do not offer
        // a destination that would empty the user's final Party Pokémon.
        if (copy || !source.IsParty || session.PartyCount > 1)
        {
            for (int box = 0; box < session.Source.BoxCount; box++)
            {
                for (int index = 0; index < session.Source.BoxSlotCount; index++)
                {
                    var slot = new PokemonSlot(false, box, index);
                    if (session.GetCurrent(slot).Species != 0 ||
                        session.Source.IsSlotOverwriteProtected(box, index))
                        continue;
                    destinations.Add(($"▣ Box {box + 1}: {session.GetBoxName(box)}",
                        slot));
                    break;
                }
            }
        }
        if (destinations.Count == 0)
        {
            await DisplayAlert("No available destination",
                copy ? "There are no unprotected empty PC slots for a copy."
                     : "No eligible Party or PC destination is available. The last Party Pokémon must stay.",
                "OK");
            return;
        }

        string? choice = await DisplayActionSheet(
            $"{(copy ? "Copy" : "Send")} {PokemonText.Name(pokemon)} to…",
            "Cancel", null, destinations.Select(item => item.Label).ToArray());
        var found = destinations.FirstOrDefault(item => item.Label == choice);
        if (found.Label is null) return;
        if (session.GetCurrent(source).Species != pokemon.Species ||
            session.GetCurrent(found.Slot).Species != 0)
        {
            await DisplayAlert("Destination unavailable",
                "The source or destination changed. Choose again.", "OK");
            return;
        }
        bool approved = await DisplayAlert(copy ? "Copy Pokémon?" : "Send Pokémon?",
            $"{PokemonText.Name(pokemon)}: {source.Description} → {found.Slot.Description}.\n\n" +
            (copy ? "This exact copy keeps its PID and encounter data."
                  : "The Pokémon moves into an empty slot.") +
            "\nChanges remain in RAM until a validated copy is exported.",
            copy ? "Copy in RAM" : "Move in RAM", "Cancel");
        if (!approved) return;

        try
        {
            if (copy) session.CopyPokemonToEmptyBox(source, found.Slot);
            else session.MovePokemon(source, found.Slot);
            pendingBoxSwap = null;
            pendingCopy = false;
            if (!found.Slot.IsParty && boxPicker.SelectedIndex != found.Slot.Box)
                boxPicker.SelectedIndex = found.Slot.Box;
            Render();
        }
        catch (Exception ex)
        {
            Render();
            await DisplayAlert(copy ? "Copy blocked" : "Move blocked", ex.Message, "OK");
        }
    }

    private async Task MoveSelectedRetailAsync(bool toParty)
    {
        if (selectedRetail.Count == 0) return;
        try
        {
            var destination = toParty
                ? new PokemonSlot(true, 0, session.PartyCount)
                : new PokemonSlot(false, boxPicker.SelectedIndex, 0);
            int moved = selectedRetail.Count;
            // The session checks free destinations, protected battle-team
            // slots, contiguous Party and the final-party-member invariant.
            session.MovePokemonBatch(selectedRetail.ToArray(), destination);
            selectedRetail.Clear();
            retailMultiSelect = false;
            pendingBoxSwap = null;
            pendingCopy = false;
            Render();
            await DisplayAlert("Batch preview staged",
                $"{moved} Pokémon moved in RAM. Undo reverses the entire batch; export a validated COPY to save it.",
                "OK");
        }
        catch (Exception ex)
        {
            Render();
            await DisplayAlert("Batch move blocked", ex.Message, "OK");
        }
    }

    private Task TrashSelectedRetailAsync() =>
        TrashRetailSlotsAsync(selectedRetail.ToArray());

    private async Task TrashRetailSlotsAsync(PokemonSlot[] slots)
    {
        if (slots.Length == 0 || !session.CanExport) return;
        bool confirmed = await DisplayAlert("Trash selected Pokémon",
            $"Remove {slots.Length} Pokémon from the RAM preview? You can undo the entire batch before exporting.",
            "Trash preview", "Cancel");
        if (!confirmed) return;
        try
        {
            // The same guarded, undoable session operation powers touch
            // deletion and a native drop onto the Trash Can.
            session.DeletePokemonBatch(slots);
            selectedRetail.Clear();
            retailMultiSelect = false;
            pendingBoxSwap = null;
            pendingCopy = false;
            Render();
        }
        catch (Exception ex)
        {
            Render();
            await DisplayAlert("Batch Trash blocked", ex.Message, "OK");
        }
    }

    private async Task CompleteEmptyPcActionAsync(PokemonSlot first, PokemonSlot destination)
    {
        bool wasCopy = pendingCopy;
        pendingBoxSwap = null;
        pendingCopy = false;
        try
        {
            if (wasCopy) session.CopyPokemonToEmptyBox(first, destination);
            else session.MovePokemon(first, destination);
            Render();
        }
        catch (Exception ex)
        {
            Render();
            await DisplayAlert(wasCopy ? "Copy blocked" : "Move blocked", ex.Message, "OK");
        }
    }

    private async Task OpenEditorAsync(PokemonSlot slot)
    {
        var pk = session.GetCurrent(slot);
        if (!session.SupportedInRetail(pk) || !session.CanExport) return;

        string[] statNames = ["HP", "Attack", "Defense", "Sp. Attack", "Sp. Defense", "Speed"];
        int[] ivs = [pk.IV_HP, pk.IV_ATK, pk.IV_DEF, pk.IV_SPA, pk.IV_SPD, pk.IV_SPE];
        int[] evs = [pk.EV_HP, pk.EV_ATK, pk.EV_DEF, pk.EV_SPA, pk.EV_SPD, pk.EV_SPE];
        var ivEntries = new Entry[6];
        var evEntries = new Entry[6];
        // Share Luminescent's four-tab editing navigation while keeping the
        // proven native retail save session and input validation unchanged.
        var overviewPanel = new VerticalStackLayout { Spacing = 12, Padding = new Thickness(14, 12, 14, 20) };
        var statsPanel = new VerticalStackLayout { Spacing = 12, Padding = new Thickness(14, 12, 14, 20) };
        var movesPanel = new VerticalStackLayout { Spacing = 12, Padding = new Thickness(14, 12, 14, 20) };
        var extrasPanel = new VerticalStackLayout { Spacing = 12, Padding = new Thickness(14, 12, 14, 20) };
        VerticalStackLayout body = overviewPanel;
        // A permanent Pokémon dossier, matching Luminescent's detail page,
        // stays visible above the tabs on phone/tabletop or beside them in
        // book/landscape. Never reparent native views across Fold6 postures.
        var retailEggIndicator = PokemonTheme.Panel(
            PokemonTheme.Hint(pk.IsEgg ? "◉ EGG" : "✓ NOT AN EGG"),
            PokemonTheme.Inset, PokemonTheme.BorderColor, padding: 7);
        var retailPokerusIndicator = PokemonTheme.Panel(
            PokemonTheme.Hint(pk.PKRS_Days > 0 ? "POKÉRUS: INFECTED" :
                pk.PKRS_Strain > 0 ? "POKÉRUS: CURED" : "POKÉRUS: NONE"),
            PokemonTheme.Inset, PokemonTheme.BorderColor, padding: 7);
        var retailSpriteHost = new Grid { WidthRequest = 120, HeightRequest = 120 };
        retailSpriteHost.Children.Add(PokemonSprite.CreateView(pk, 120, 120));
        var retailSpriteCaption = PokemonTheme.Hint(
            $"Form {pk.Form}" + (pk.IsShiny ? " · shiny sprite" : ""));
        var retailDossierPortrait = new HorizontalStackLayout
        {
            Spacing = 12,
            HorizontalOptions = LayoutOptions.Center,
            Children =
            {
                retailSpriteHost,
                new VerticalStackLayout
                {
                    Spacing = 7,
                    WidthRequest = 145,
                    VerticalOptions = LayoutOptions.Center,
                    Children = { retailEggIndicator, retailPokerusIndicator },
                },
            },
        };
        var retailDetailLayoutStatus = PokemonTheme.Hint("");
        var retailDossierTitle = PokemonTheme.Heading(
            $"{PokemonText.Species(pk.Species)} · Lv. {pk.CurrentLevel}" +
            (pk.IsShiny ? " ✨" : ""), 23);
        retailDossierTitle.HorizontalTextAlignment = TextAlignment.Center;
        var retailIdentityContent = new VerticalStackLayout
        {
            Spacing = 8,
            HorizontalOptions = LayoutOptions.Center,
            Children =
            {
                PokemonTheme.Eyebrow("Pokémon dossier"),
                retailDossierPortrait,
                retailSpriteCaption,
                retailDossierTitle,
                PokemonTheme.Hint(slot.Description),
                PokemonTheme.Hint(session.HasDraft(slot)
                    ? "✎ Preview active (RAM only)" : "Showing original Pokémon data"),
                retailDetailLayoutStatus,
                PokemonTheme.Hint("Changes are RAM previews until you export a new copy."),
            },
        };
        var editorIdentity = new ScrollView
        {
            Content = PokemonTheme.Panel(retailIdentityContent,
                SpearowGameTheme.Banner(profile),
                SpearowGameTheme.Banner(profile), 12),
        };
        body.Children.Add(PokemonTheme.Hint("Native retail PB8 editor. Supported species and forms are NOT the same as valid encounters. The original save remains read-only."));
        byte[] availableForms = session.GetRetailForms(slot);
        var formPicker = new Picker { Title = "Retail BDSP form" };
        foreach (byte form in availableForms)
            formPicker.Items.Add($"Form {form}" + (form == 0 ? " · base" : " · alternate"));
        formPicker.SelectedIndex = Array.IndexOf(availableForms, pk.Form);
        if (availableForms.Length > 1)
        {
            body.Children.Add(PokemonTheme.Hint("Original BD species form. Unsupported or unknown forms are blocked."));
            body.Children.Add(formPicker);
        }
        var nicknameEntry = new Entry { Text = pk.Nickname, MaxLength = 12, Placeholder = "Nickname" };
        body.Children.Add(PokemonTheme.Hint("Nickname (maximum 12 characters)"));
        body.Children.Add(nicknameEntry);
        var levelEntry = new Entry { Text = pk.CurrentLevel.ToString(CultureInfo.InvariantCulture),
            Keyboard = Keyboard.Numeric, MaxLength = 3 };
        body.Children.Add(PokemonTheme.Hint("Level (1–100)"));
        body.Children.Add(levelEntry);
        var naturePicker = new Picker { Title = "Original nature" };
        var statNaturePicker = new Picker { Title = "Stat nature (mint)" };
        for (int n = 0; n < 25; n++)
        {
            naturePicker.Items.Add(PokemonText.Nature(n));
            statNaturePicker.Items.Add(PokemonText.Nature(n));
        }
        naturePicker.SelectedIndex = pk.Nature;
        statNaturePicker.SelectedIndex = pk.StatNature;
        body.Children.Add(PokemonTheme.Hint("Original nature"));
        body.Children.Add(naturePicker);
        body.Children.Add(PokemonTheme.Hint("Stat nature (mint)"));
        body.Children.Add(statNaturePicker);
        body.Children.Add(PokemonTheme.Heading("Ability, gender and shiny", 18));
        var abilityPicker = new Picker { Title = "Choose native retail ability" };
        var abilityChoiceSlots = new List<int>();
        void RefreshRetailAbilityOptions()
        {
            int form = formPicker.SelectedIndex >= 0 &&
                formPicker.SelectedIndex < availableForms.Length
                ? availableForms[formPicker.SelectedIndex] : pk.Form;
            abilityChoiceSlots.Clear();
            abilityPicker.Items.Clear();
            abilityChoiceSlots.Add(-1);
            abilityPicker.Items.Add("Keep current ability (auto-fix if changing form)");
            foreach (var choice in session.GetRetailAbilitySlots(slot, (byte)form))
            {
                abilityChoiceSlots.Add(choice.Slot);
                abilityPicker.Items.Add(
                    $"Slot {choice.Slot + 1}: {PokemonText.Ability(choice.Ability)}");
            }
            // Do not carry a manually selected ability from the *previous*
            // form. Target-form choices must be explicitly selected again.
            abilityPicker.SelectedIndex = 0;
        }
        body.Children.Add(PokemonTheme.Hint(
            "Ability choices follow the selected form. Changing form refreshes the list and keeps the current ability only when it remains compatible."));
        body.Children.Add(abilityPicker);
        var genderPicker = new Picker { Title = "Gender" };
        var genderChoiceValues = new List<int>();
        void RefreshRetailGenderOptions()
        {
            int preferred = genderPicker.SelectedIndex >= 0 &&
                genderPicker.SelectedIndex < genderChoiceValues.Count
                ? genderChoiceValues[genderPicker.SelectedIndex] : -1;
            int targetForm = formPicker.SelectedIndex >= 0 &&
                formPicker.SelectedIndex < availableForms.Length
                ? availableForms[formPicker.SelectedIndex] : pk.Form;
            // Editing validates candidate gender against the CURRENT native
            // PB8, then SetPokemonForm safely normalises target-form gender.
            // Only offer manual genders compatible with BOTH forms.
            int[] current = SpearowVanillaSession.AllowedGenderValues(pk.PersonalInfo.Gender);
            int[] target = SpearowVanillaSession.AllowedGenderValues(
                PersonalTable.BDSP.GetFormEntry(pk.Species, (byte)targetForm).Gender);
            genderChoiceValues.Clear();
            genderPicker.Items.Clear();
            genderChoiceValues.Add(-1);
            genderPicker.Items.Add("Keep current gender (auto-fix when changing form)");
            foreach (int value in current.Where(value => target.Contains(value)))
            {
                genderChoiceValues.Add(value);
                genderPicker.Items.Add(value switch
                {
                    0 => "♂ Male",
                    1 => "♀ Female",
                    _ => "◇ Genderless",
                });
            }
            genderPicker.SelectedIndex = Math.Max(0, genderChoiceValues.IndexOf(preferred));
            genderPicker.IsEnabled = genderChoiceValues.Count > 1;
        }
        formPicker.SelectedIndexChanged += (_, _) =>
        {
            RefreshRetailGenderOptions();
            RefreshRetailAbilityOptions();
        };
        RefreshRetailGenderOptions();
        RefreshRetailAbilityOptions();
        body.Children.Add(PokemonTheme.Hint("Only compatible genders are shown. Changing form automatically fixes incompatible gender."));
        body.Children.Add(genderPicker);
        var shinySwitch = new Switch { IsToggled = pk.IsShiny };
        void RefreshRetailDossierArtwork()
        {
            byte targetForm = formPicker.SelectedIndex >= 0 &&
                formPicker.SelectedIndex < availableForms.Length
                ? availableForms[formPicker.SelectedIndex] : pk.Form;
            var art = PokemonSprite.Resolve(pk.Species, targetForm, shinySwitch.IsToggled);
            retailSpriteHost.Children.Clear();
            if (art.Source is not null)
                retailSpriteHost.Children.Add(new Image
                {
                    Source = art.Source, WidthRequest = 120, HeightRequest = 120,
                    Aspect = Aspect.AspectFit, HorizontalOptions = LayoutOptions.Center,
                });
            else
                retailSpriteHost.Children.Add(new PokeBallIcon(110) { Opacity = 0.72 });
            retailSpriteCaption.Text = art.Caption;
            retailDossierTitle.Text =
                $"{PokemonText.Species(pk.Species)} · Lv. {pk.CurrentLevel}" +
                (shinySwitch.IsToggled ? " ✨" : "");
        }
        formPicker.SelectedIndexChanged += (_, _) => RefreshRetailDossierArtwork();
        shinySwitch.Toggled += (_, _) => RefreshRetailDossierArtwork();
        RefreshRetailDossierArtwork();
        var shinyRow = new Grid { ColumnSpacing = 8 };
        shinyRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Star });
        shinyRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        shinyRow.Children.Add(new VerticalStackLayout
        {
            Spacing = 3,
            Children =
            {
                PokemonTheme.Heading("✨ Shiny Pokémon", 16),
                PokemonTheme.Hint(pk.IsShiny ? "Currently shiny ✨" : "Not shiny"),
            },
        });
        Grid.SetColumn(shinySwitch, 1);
        shinyRow.Children.Add(shinySwitch);
        body.Children.Add(shinyRow);
        var heldItemEntry = new Entry { Text = pk.HeldItem.ToString(CultureInfo.InvariantCulture),
            Keyboard = Keyboard.Numeric, MaxLength = 5 };
        var heldItemButton = PokemonTheme.SecondaryButton(
            $"Held item: {PokemonText.Item(pk.HeldItem)} (#{pk.HeldItem})");
        heldItemEntry.TextChanged += (_, _) =>
        {
            if (ushort.TryParse(heldItemEntry.Text, NumberStyles.None,
                CultureInfo.InvariantCulture, out ushort item))
                heldItemButton.Text = $"Held item: {PokemonText.Item(item)} (#{item})";
        };
        heldItemButton.Clicked += async (_, _) =>
        {
            ushort current = ushort.TryParse(heldItemEntry.Text, NumberStyles.None,
                CultureInfo.InvariantCulture, out ushort item) ? item : (ushort)0;
            await Navigation.PushAsync(new ItemPickerPage(
                session.Source.HeldItems.ToArray(), current, chosen =>
                {
                    heldItemEntry.Text = chosen.ToString(CultureInfo.InvariantCulture);
                }));
        };
        body.Children.Add(PokemonTheme.Hint($"Held item ID (0 = none): {PokemonText.Item(pk.HeldItem)}"));
        body.Children.Add(heldItemEntry);

        // Rebuild the native Info tab in the exact semantic order of the
        // Luminescent Info tab. The controls and handlers are created above,
        // before the editor is mounted; no Fold6 live-view reparenting occurs.
        overviewPanel.Children.Clear();
        overviewPanel.Children.Add(PokemonTheme.Eyebrow("Identity"));
        overviewPanel.Children.Add(PokemonTheme.Hint("Nickname (up to 12 characters)"));
        overviewPanel.Children.Add(nicknameEntry);
        overviewPanel.Children.Add(PokemonTheme.Hint("Gender"));
        overviewPanel.Children.Add(genderPicker);
        overviewPanel.Children.Add(PokemonTheme.Hint(
            "Only genders compatible with the selected original Brilliant Diamond form are offered."));
        overviewPanel.Children.Add(PokemonTheme.Panel(shinyRow, PokemonTheme.Inset));
        overviewPanel.Children.Add(PokemonTheme.Hint(
            "Shiny editing changes the PID. A supported form or shiny sprite is not proof of encounter legality."));
        overviewPanel.Children.Add(PokemonTheme.Eyebrow("Form & equipment"));
        overviewPanel.Children.Add(PokemonTheme.Hint("Form (original Brilliant Diamond personal data)"));
        overviewPanel.Children.Add(formPicker);
        overviewPanel.Children.Add(PokemonTheme.Hint(
            "Only forms present in the original Brilliant Diamond personal table are selectable."));
        overviewPanel.Children.Add(PokemonTheme.Hint("Held item"));
        overviewPanel.Children.Add(heldItemButton);
        heldItemEntry.IsVisible = false;
        overviewPanel.Children.Add(heldItemEntry);
        var itemAdvancedToggle = PokemonTheme.SecondaryButton("Advanced: held item ID ▾");
        itemAdvancedToggle.Clicked += (_, _) =>
        {
            heldItemEntry.IsVisible = !heldItemEntry.IsVisible;
            itemAdvancedToggle.Text = heldItemEntry.IsVisible
                ? "Advanced: held item ID ▴" : "Advanced: held item ID ▾";
        };
        overviewPanel.Children.Add(itemAdvancedToggle);
        overviewPanel.Children.Add(PokemonTheme.Eyebrow("Nature & ability"));
        overviewPanel.Children.Add(PokemonTheme.Hint("Original nature"));
        overviewPanel.Children.Add(naturePicker);
        overviewPanel.Children.Add(PokemonTheme.Hint("Effective nature (mint effect)"));
        overviewPanel.Children.Add(statNaturePicker);
        overviewPanel.Children.Add(PokemonTheme.Hint("Ability (species- and form-specific slots)"));
        overviewPanel.Children.Add(abilityPicker);
        overviewPanel.Children.Add(PokemonTheme.Hint(
            "Changing form refreshes compatible abilities. Choose one explicitly when needed."));
        overviewPanel.Children.Add(PokemonTheme.Hint("Level (1–100)"));
        overviewPanel.Children.Add(levelEntry);
        body = extrasPanel;
        // The native record stores the same six 3-state markings as PB8LUMI.
        // They remain in this editor until a RAM-only Apply preview.
        body.Children.Add(PokemonTheme.Eyebrow("Pokémon markings"));
        body.Children.Add(PokemonTheme.Hint(
            "Tap to cycle Off → Blue → Pink. Only Apply changes the Pokémon's preview."));
        string[] nativeMarkShapes = ["●", "▲", "■", "♥", "★", "◆"];
        int[] nativeMarkingStates = Enumerable.Range(0, 6).Select(pk.GetMarking).ToArray();
        var nativeMarksGrid = new Grid { ColumnSpacing = 5 };
        for (int i = 0; i < 6; i++)
        {
            int index = i;
            nativeMarksGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Star });
            var mark = PokemonTheme.SecondaryButton("");
            mark.MinimumHeightRequest = 55;
            mark.FontSize = 12;
            mark.Padding = new Thickness(0, 3);
            void RefreshMark()
            {
                int value = nativeMarkingStates[index];
                mark.Text = $"{nativeMarkShapes[index]}\n{(value == 0 ? "Off" : value == 1 ? "Blue" : "Pink")}";
                mark.TextColor = value switch
                {
                    1 => Color.FromArgb("#78B6FA"),
                    2 => Color.FromArgb("#F2A4CF"),
                    _ => PokemonTheme.Cream,
                };
            }
            mark.Clicked += (_, _) =>
            {
                nativeMarkingStates[index] = (nativeMarkingStates[index] + 1) % 3;
                RefreshMark();
            };
            RefreshMark();
            Grid.SetColumn(mark, index);
            nativeMarksGrid.Children.Add(mark);
        }
        body.Children.Add(nativeMarksGrid);
        body.Children.Add(PokemonTheme.Eyebrow("Egg & Pokérus"));
        body.Children.Add(PokemonTheme.Hint(
            "Egg state is displayed in the dossier. It is not toggled here because valid native hatch/egg history needs additional safeguards."));
        var nativePokerus = new Picker { Title = "Pokérus status" };
        nativePokerus.Items.Add("None");
        nativePokerus.Items.Add("Infected");
        nativePokerus.Items.Add("Cured / immune");
        nativePokerus.SelectedIndex = pk.PKRS_Days > 0 ? 1 :
            pk.PKRS_Strain > 0 ? 2 : 0;
        var nativePokerusDays = new Picker { Title = "Infectious days remaining" };
        for (int day = 1; day <= 4; day++)
            nativePokerusDays.Items.Add($"{day} day{(day == 1 ? "" : "s")}");
        nativePokerusDays.SelectedIndex = Math.Clamp(pk.PKRS_Days > 0 ? pk.PKRS_Days : 1, 1, 4) - 1;
        nativePokerusDays.IsEnabled = nativePokerus.SelectedIndex == 1;
        var nativePokerusHint = PokemonTheme.Hint("");
        void RefreshNativePokerus()
        {
            nativePokerusDays.IsEnabled = nativePokerus.SelectedIndex == 1;
            int selectedDays = nativePokerusDays.SelectedIndex + 1;
            int proposedStrain = pk.PKRS_Strain > 0 &&
                Pokerus.IsDurationValid(pk.PKRS_Strain, selectedDays, out _)
                    ? pk.PKRS_Strain : Math.Max(1, selectedDays - 1);
            nativePokerusHint.Text = nativePokerus.SelectedIndex switch
            {
                1 => $"Pending infection · {selectedDays} day(s) · strain {proposedStrain}. A compatible strain is selected only on Apply.",
                2 => "Cured Pokérus is immune; its infection countdown is zero.",
                _ => "No Pokérus. A change is not applied until you save the RAM preview.",
            };
        }
        nativePokerus.SelectedIndexChanged += (_, _) => RefreshNativePokerus();
        nativePokerusDays.SelectedIndexChanged += (_, _) => RefreshNativePokerus();
        RefreshNativePokerus();
        body.Children.Add(nativePokerus);
        body.Children.Add(nativePokerusDays);
        body.Children.Add(nativePokerusHint);

        var nativeFatefulEncounter = new CheckBox { IsChecked = pk.FatefulEncounter };
        var nativeFatefulRow = new HorizontalStackLayout
        {
            Spacing = 8,
            Children =
            {
                nativeFatefulEncounter,
                new Label
                {
                    Text = "Fateful encounter (special origin flag)",
                    TextColor = PokemonTheme.Cream, VerticalTextAlignment = TextAlignment.Center,
                },
            },
        };
        body.Children.Add(nativeFatefulRow);
        body.Children.Add(PokemonTheme.Heading("Met data and size", 18));
        body.Children.Add(PokemonTheme.Hint("Raw size/weight scalars 0–255. Encounter location and Poké Ball IDs are format-checked, not proof of a legal encounter."));
        var ballEntry = new Entry { Text = pk.Ball.ToString(CultureInfo.InvariantCulture),
            Keyboard = Keyboard.Numeric, MaxLength = 5 };
        var metLevelEntry = new Entry { Text = pk.Met_Level.ToString(CultureInfo.InvariantCulture),
            Keyboard = Keyboard.Numeric, MaxLength = 3 };
        var metLocationEntry = new Entry { Text = pk.Met_Location.ToString(CultureInfo.InvariantCulture),
            Keyboard = Keyboard.Numeric, MaxLength = 5 };
        var friendshipEntry = new Entry { Text = pk.CurrentFriendship.ToString(CultureInfo.InvariantCulture),
            Keyboard = Keyboard.Numeric, MaxLength = 3 };
        var heightEntry = new Entry { Text = pk.HeightScalar.ToString(CultureInfo.InvariantCulture),
            Keyboard = Keyboard.Numeric, MaxLength = 3 };
        var weightEntry = new Entry { Text = pk.WeightScalar.ToString(CultureInfo.InvariantCulture),
            Keyboard = Keyboard.Numeric, MaxLength = 3 };
        body.Children.Add(PokemonTheme.Eyebrow("Encounter details"));
        // Match Luminescent's named ball picker, bounded by native BD's
        // maximum ball ID. Raw IDs remain editable for exact preservation.
        var nativeBallPicker = new Picker { Title = "Poké Ball" };
        var nativeBallIds = new List<ushort>();
        var nativeBallNames = GameInfo.Strings.balllist;
        int upperBall = Math.Min((int)session.Source.MaxBallID, nativeBallNames.Length - 1);
        for (int id = 0; id <= upperBall; id++)
        {
            nativeBallIds.Add((ushort)id);
            nativeBallPicker.Items.Add($"{nativeBallNames[id]} (#{id})");
        }
        if (!nativeBallIds.Contains((ushort)pk.Ball))
        {
            nativeBallIds.Add((ushort)pk.Ball);
            nativeBallPicker.Items.Add($"Keep original Poké Ball ID #{pk.Ball} (unverified)");
        }
        nativeBallPicker.SelectedIndex = nativeBallIds.IndexOf((ushort)pk.Ball);
        nativeBallPicker.SelectedIndexChanged += (_, _) =>
        {
            if (nativeBallPicker.SelectedIndex >= 0 &&
                nativeBallPicker.SelectedIndex < nativeBallIds.Count)
                ballEntry.Text = nativeBallIds[nativeBallPicker.SelectedIndex]
                    .ToString(CultureInfo.InvariantCulture);
        };
        ballEntry.TextChanged += (_, _) =>
        {
            if (ushort.TryParse(ballEntry.Text, NumberStyles.None,
                CultureInfo.InvariantCulture, out ushort id))
                nativeBallPicker.SelectedIndex = nativeBallIds.IndexOf(id);
        };
        body.Children.Add(PokemonTheme.Hint("Poké Ball"));
        body.Children.Add(nativeBallPicker);
        body.Children.Add(PokemonTheme.Hint("Poké Ball ID (exact)"));
        body.Children.Add(ballEntry);
        body.Children.Add(PokemonTheme.Hint("Met level"));
        body.Children.Add(metLevelEntry);
        var metLocationButton = PokemonTheme.SecondaryButton(
            $"Met location: #{pk.Met_Location} · choose by name");
        metLocationButton.Clicked += async (_, _) =>
        {
            int current = int.TryParse(metLocationEntry.Text, NumberStyles.None,
                CultureInfo.InvariantCulture, out int id) ? id : pk.Met_Location;
            await Navigation.PushAsync(new MetLocationPickerPage(GameVersion.BD,
                current, false, selected =>
                {
                    if (selected is >= 0 and <= ushort.MaxValue)
                    {
                        metLocationEntry.Text = selected.ToString(CultureInfo.InvariantCulture);
                        metLocationButton.Text = $"Met location: #{selected} · choose by name";
                    }
                }, pk.Context));
        };
        body.Children.Add(PokemonTheme.Hint("Met location"));
        body.Children.Add(metLocationButton);
        body.Children.Add(PokemonTheme.Hint("Met location ID (exact)"));
        body.Children.Add(metLocationEntry);
        var nativeMetDateEnabled = new CheckBox { IsChecked = pk.MetDate is not null };
        var nativeMetDatePicker = new DatePicker
        {
            MinimumDate = new DateTime(2000, 1, 1),
            MaximumDate = new DateTime(2099, 12, 31),
            Date = pk.MetDate?.ToDateTime(TimeOnly.MinValue) ?? DateTime.Today,
            IsEnabled = pk.MetDate is not null,
        };
        nativeMetDateEnabled.CheckedChanged += (_, _) =>
            nativeMetDatePicker.IsEnabled = nativeMetDateEnabled.IsChecked;
        var nativeMetDateRow = new HorizontalStackLayout
        {
            Spacing = 8,
            Children =
            {
                nativeMetDateEnabled,
                new Label
                {
                    Text = "Record met date", TextColor = PokemonTheme.Cream,
                    VerticalTextAlignment = TextAlignment.Center,
                },
                nativeMetDatePicker,
            },
        };
        body.Children.Add(PokemonTheme.Hint("Met date (original BDSP encounter record)"));
        body.Children.Add(nativeMetDateRow);
        body.Children.Add(PokemonTheme.Eyebrow("Egg information (read-only)"));
        body.Children.Add(PokemonTheme.Hint(
            $"Egg flag: {(pk.IsEgg ? "Egg" : "Not an egg")} · Egg location ID: {pk.Egg_Location}. " +
            "Changing egg status without matching hatch/encounter history is disabled to protect the native save."));

        // Native BD and Luminescent use identical scalar values and slider
        // geometry. Entries remain available for precise numeric editing;
        // moving a slider edits only the in-memory editor fields until Apply.
        var friendshipSlider = new Slider
        {
            Minimum = 0, Maximum = 255, Value = pk.CurrentFriendship,
        };
        var friendshipLabel = PokemonTheme.Hint("");
        bool syncingFriendship = false;
        void RefreshFriendship()
        {
            if (byte.TryParse(friendshipEntry.Text, NumberStyles.None,
                    CultureInfo.InvariantCulture, out byte value))
                friendshipLabel.Text = $"Current friendship: {value} / 255 (RAM preview pending)";
            else
                friendshipLabel.Text = "Enter a whole number from 0 to 255.";
        }
        friendshipEntry.TextChanged += (_, _) =>
        {
            if (syncingFriendship) return;
            if (byte.TryParse(friendshipEntry.Text, NumberStyles.None,
                CultureInfo.InvariantCulture, out byte value))
            {
                syncingFriendship = true;
                friendshipSlider.Value = value;
                syncingFriendship = false;
            }
            RefreshFriendship();
        };
        friendshipSlider.ValueChanged += (_, e) =>
        {
            if (syncingFriendship) return;
            syncingFriendship = true;
            friendshipEntry.Text = Math.Clamp((int)Math.Round(e.NewValue), 0, 255)
                .ToString(CultureInfo.InvariantCulture);
            syncingFriendship = false;
            RefreshFriendship();
        };
        var maxFriendship = PokemonTheme.SecondaryButton("♥ Set maximum (255)");
        maxFriendship.Clicked += (_, _) => friendshipEntry.Text = "255";
        var friendshipGroup = new VerticalStackLayout
        {
            Spacing = 6,
            Children =
            {
                friendshipLabel,
                friendshipSlider,
                PokemonTheme.Hint("Friendship value (0–255)"),
                friendshipEntry,
                maxFriendship,
                PokemonTheme.Hint("Only the active handler's friendship is updated on Apply."),
            },
        };
        var friendshipToggle = PokemonTheme.SecondaryButton("♥ FRIENDSHIP ▾");
        friendshipGroup.IsVisible = false;
        friendshipToggle.Clicked += (_, _) =>
        {
            friendshipGroup.IsVisible = !friendshipGroup.IsVisible;
            friendshipToggle.Text = friendshipGroup.IsVisible ? "♥ FRIENDSHIP ▴" : "♥ FRIENDSHIP ▾";
        };
        overviewPanel.Children.Add(friendshipToggle);
        overviewPanel.Children.Add(PokemonTheme.Panel(friendshipGroup, PokemonTheme.Inset));
        RefreshFriendship();

        body.Children.Add(PokemonTheme.Eyebrow("Size information"));
        var sizeReference = PokemonTheme.Hint("");
        var actualSizeEstimate = PokemonTheme.Hint("");
        var sizeReferencePanel = PokemonTheme.Panel(new VerticalStackLayout
        {
            Spacing = 5, Children = { sizeReference, actualSizeEstimate },
        }, PokemonTheme.Inset);
        body.Children.Add(sizeReferencePanel);
        body.Children.Add(PokemonTheme.Hint(
            "Native BDSP stores height and weight scalars (0–255). Metres and kilograms below are estimates using PKHeX's scalar model, not physical measurements."));
        var heightSlider = new Slider { Minimum = 0, Maximum = 255, Value = pk.HeightScalar };
        var weightSlider = new Slider { Minimum = 0, Maximum = 255, Value = pk.WeightScalar };
        var scaleSlider = new Slider { Minimum = 0, Maximum = 255, Value = pk.HeightScalar };
        var heightSizeLabel = PokemonTheme.Hint("");
        var weightSizeLabel = PokemonTheme.Hint("");
        var scaleSizeLabel = PokemonTheme.Hint("");
        bool syncingSize = false;
        void UpdateNativeSizeEstimate()
        {
            byte h = (byte)Math.Clamp((int)Math.Round(heightSlider.Value), 0, 255);
            byte w = (byte)Math.Clamp((int)Math.Round(weightSlider.Value), 0, 255);
            heightSizeLabel.Text = PokemonWorkspaceChrome.DescribeSizeScalar(h);
            weightSizeLabel.Text = PokemonWorkspaceChrome.DescribeSizeScalar(w);
            scaleSizeLabel.Text = PokemonWorkspaceChrome.DescribeDetailedSizeScalar(h);
            int selectedForm = formPicker.SelectedIndex >= 0 &&
                formPicker.SelectedIndex < availableForms.Length
                ? availableForms[formPicker.SelectedIndex] : pk.Form;
            var reference = PersonalTable.BDSP.GetFormEntry(pk.Species, (byte)selectedForm);
            if (reference.Height <= 0 || reference.Weight <= 0)
            {
                sizeReference.Text = "Pokédex standard measurements unavailable for this form.";
                actualSizeEstimate.Text = "Estimated individual size unavailable.";
                return;
            }
            sizeReference.Text =
                $"Pokédex standard: {reference.Height / 100.0:0.0} m tall · {reference.Weight / 10.0:0.0} kg";
            double metres = PB7.GetHeightAbsolute(reference, h) / 100.0;
            double kilograms = PB7.GetWeightAbsolute(reference, h, w) / 10.0;
            actualSizeEstimate.Text = $"Estimated individual: {metres:0.00} m · {kilograms:0.00} kg";
            heightSizeLabel.Text += $"\n≈ {metres:0.00} m";
            weightSizeLabel.Text += $"\n≈ {kilograms:0.00} kg";
        }
        void LinkSizeSlider(Slider slider, Entry entry)
        {
            slider.ValueChanged += (_, e) =>
            {
                if (syncingSize) return;
                syncingSize = true;
                string value = Math.Clamp((int)Math.Round(e.NewValue), 0, 255)
                    .ToString(CultureInfo.InvariantCulture);
                entry.Text = value;
                if (ReferenceEquals(slider, heightSlider))
                    scaleSlider.Value = e.NewValue;
                if (ReferenceEquals(slider, scaleSlider))
                    heightSlider.Value = e.NewValue;
                syncingSize = false;
                UpdateNativeSizeEstimate();
            };
            entry.TextChanged += (_, _) =>
            {
                if (syncingSize) return;
                if (!byte.TryParse(entry.Text, NumberStyles.None,
                    CultureInfo.InvariantCulture, out byte value)) return;
                syncingSize = true;
                slider.Value = value;
                if (ReferenceEquals(slider, heightSlider))
                    scaleSlider.Value = value;
                syncingSize = false;
                UpdateNativeSizeEstimate();
            };
        }
        LinkSizeSlider(heightSlider, heightEntry);
        LinkSizeSlider(weightSlider, weightEntry);
        scaleSlider.ValueChanged += (_, e) =>
        {
            if (syncingSize) return;
            syncingSize = true;
            heightSlider.Value = e.NewValue;
            heightEntry.Text = Math.Clamp((int)Math.Round(e.NewValue), 0, 255)
                .ToString(CultureInfo.InvariantCulture);
            syncingSize = false;
            UpdateNativeSizeEstimate();
        };
        formPicker.SelectedIndexChanged += (_, _) => UpdateNativeSizeEstimate();
        body.Children.Add(PokemonTheme.Hint("Height · five broad sizes"));
        body.Children.Add(PokemonWorkspaceChrome.CreateSizeSliderRow(heightSlider, heightSizeLabel));
        body.Children.Add(PokemonTheme.Hint("Weight · five broad sizes"));
        body.Children.Add(PokemonWorkspaceChrome.CreateSizeSliderRow(weightSlider, weightSizeLabel));
        body.Children.Add(PokemonTheme.Hint("Scale · XXXS to XXXL (fine size category)"));
        body.Children.Add(PokemonWorkspaceChrome.CreateSizeSliderRow(scaleSlider, scaleSizeLabel));
        body.Children.Add(PokemonTheme.Hint(
            "Original BDSP has no separate Scale save field. Scale modifies Height, exactly as in the Luminescent editor."));
        body.Children.Add(PokemonTheme.Eyebrow("Tera type / Stellar"));
        var retailUnavailableTera = PokemonTheme.SecondaryButton(
            "✦ Stellar Tera • Not available in Brilliant Diamond");
        retailUnavailableTera.IsEnabled = false;
        body.Children.Add(retailUnavailableTera);
        body.Children.Add(PokemonTheme.Hint(
            "Original BDSP has no Tera Type or Stellar save field. A fake value would not persist."));
        body.Children.Add(PokemonTheme.Hint("Exact height scalar (0–255)"));
        body.Children.Add(heightEntry);
        body.Children.Add(PokemonTheme.Hint("Exact weight scalar (0–255)"));
        body.Children.Add(weightEntry);
        UpdateNativeSizeEstimate();
        body = statsPanel;
        body.Children.Add(PokemonTheme.Heading("IVs and EVs", 18));
        body.Children.Add(PokemonTheme.Hint("IV: 0–31 · EV: 0–252 · Total EVs: maximum 510"));

        for (int i = 0; i < 6; i++)
        {
            var row = new HorizontalStackLayout { Spacing = 8 };
            row.Children.Add(new Label { Text = statNames[i], WidthRequest = 105,
                VerticalTextAlignment = TextAlignment.Center, TextColor = PokemonTheme.Cream });
            row.Children.Add(new Label { Text = "IV", VerticalTextAlignment = TextAlignment.Center,
                TextColor = PokemonTheme.Muted });
            ivEntries[i] = new Entry { Text = ivs[i].ToString(CultureInfo.InvariantCulture),
                Keyboard = Keyboard.Numeric, WidthRequest = 60, MaxLength = 3 };
            row.Children.Add(ivEntries[i]);
            row.Children.Add(new Label { Text = "EV", VerticalTextAlignment = TextAlignment.Center,
                TextColor = PokemonTheme.Muted });
            evEntries[i] = new Entry { Text = evs[i].ToString(CultureInfo.InvariantCulture),
                Keyboard = Keyboard.Numeric, WidthRequest = 65, MaxLength = 3 };
            row.Children.Add(evEntries[i]);
            body.Children.Add(row);
        }
        // Share Luminescent's IV potential/Hidden Power experience while
        // keeping the original BD editor's native PB8 Apply/Discard boundary.
        // These controls only change text entries; nothing touches the save
        // until the user explicitly applies and validates a RAM preview.
        string[] hiddenPowerTypes =
        [
            "Fighting", "Flying", "Poison", "Ground", "Rock", "Bug",
            "Ghost", "Steel", "Fire", "Water", "Grass", "Electric",
            "Psychic", "Ice", "Dragon", "Dark",
        ];
        var nativeIVSummary = PokemonTheme.Hint("");
        var nativeEVSummary = PokemonTheme.Hint("");
        var nativeHiddenPowerButton = PokemonTheme.SecondaryButton("Hidden Power type");
        var nativeStatsHint = PokemonTheme.Hint(
            "All stat shortcuts edit only these fields. Tap Apply preview before export.");
        bool nativeHiddenPowerModalOpen = false;
        void RefreshNativeStatSummary()
        {
            var values = new int[6];
            bool validIV = true;
            bool validEV = true;
            int ivSum = 0, evSum = 0;
            for (int i = 0; i < 6; i++)
            {
                if (!int.TryParse(ivEntries[i].Text, NumberStyles.None,
                        CultureInfo.InvariantCulture, out int iv) || iv is < 0 or > 31)
                    validIV = false;
                else
                {
                    values[i] = iv;
                    ivSum += iv;
                }
                if (!int.TryParse(evEntries[i].Text, NumberStyles.None,
                        CultureInfo.InvariantCulture, out int ev) || ev is < 0 or > 252)
                    validEV = false;
                else
                    evSum += ev;
            }
            nativeIVSummary.Text = validIV
                ? $"IV total: {ivSum}/186 · " + (ivSum switch
                  {
                      <= 90 => "★☆☆☆",
                      <= 120 => "★★☆☆",
                      <= 150 => "★★★☆",
                      _ => "★★★★",
                  })
                : "Enter six IVs from 0 to 31";
            nativeEVSummary.Text = validEV
                ? $"EV total: {evSum}/510" + (evSum > 510 ? " · OVER LIMIT" : "")
                : "Enter six EVs from 0 to 252";
            nativeEVSummary.TextColor = !validEV || evSum > 510
                ? PokemonTheme.Yellow : PokemonTheme.Muted;
            if (validIV)
            {
                // UI order HP, Atk, Def, SpA, SpD, Speed differs from Core's
                // HP, Atk, Def, Speed, SpA, SpD. Never calculate from UI order.
                int type = HiddenPower.GetType(
                    [values[0], values[1], values[2], values[5], values[3], values[4]]);
                nativeHiddenPowerButton.Text = $"Hidden Power: {hiddenPowerTypes[type]} ▾";
            }
            else
                nativeHiddenPowerButton.Text = "Choose Hidden Power type";
        }
        void WriteNativeIVPreset(int value)
        {
            for (int i = 0; i < 6; i++)
                ivEntries[i].Text = value.ToString(CultureInfo.InvariantCulture);
            nativeStatsHint.Text = $"All six IVs set to {value} in the form only. Apply preview to stage.";
            RefreshNativeStatSummary();
        }
        var nativePerfectIVButton = PokemonTheme.SecondaryButton("31 IVs · Max");
        var nativeZeroIVButton = PokemonTheme.SecondaryButton("0 IVs · Zero");
        nativePerfectIVButton.MinimumHeightRequest = nativeZeroIVButton.MinimumHeightRequest = 46;
        nativePerfectIVButton.Clicked += (_, _) => WriteNativeIVPreset(31);
        nativeZeroIVButton.Clicked += (_, _) => WriteNativeIVPreset(0);
        var nativeIVPresets = new Grid { ColumnSpacing = 8 };
        nativeIVPresets.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Star });
        nativeIVPresets.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Star });
        nativeIVPresets.Children.Add(nativePerfectIVButton);
        Grid.SetColumn(nativeZeroIVButton, 1);
        nativeIVPresets.Children.Add(nativeZeroIVButton);
        var nativeSummary = new VerticalStackLayout
        {
            Spacing = 6,
            Children =
            {
                PokemonTheme.Eyebrow("Overall IV potential"),
                nativeIVSummary,
                nativeEVSummary,
                PokemonTheme.Eyebrow("Hidden Power type"),
                nativeHiddenPowerButton,
                PokemonTheme.Hint("IV-based type preview only. This does not teach a move or claim that Hidden Power is usable by this species in Brilliant Diamond."),
                nativeIVPresets,
                nativeStatsHint,
            },
        };
        body.Children.Add(PokemonTheme.Panel(nativeSummary));
        foreach (var field in ivEntries.Concat(evEntries))
            field.TextChanged += (_, _) => RefreshNativeStatSummary();
        nativeHiddenPowerButton.Clicked += async (_, _) =>
        {
            if (nativeHiddenPowerModalOpen) return;
            var ivsForType = new int[6];
            for (int i = 0; i < 6; i++)
                if (!int.TryParse(ivEntries[i].Text, NumberStyles.None,
                        CultureInfo.InvariantCulture, out ivsForType[i]) ||
                    ivsForType[i] is < 0 or > 31)
                {
                    await DisplayAlert("IVs needed",
                        "Enter six valid IVs (0–31) before choosing a Hidden Power type.", "OK");
                    return;
                }
            nativeHiddenPowerModalOpen = true;
            var choices = new VerticalStackLayout
            {
                Spacing = 8,
                Padding = new Thickness(18, 14, 18, 28),
                Children =
                {
                    PokemonTheme.Heading("Hidden Power type", 22),
                    PokemonTheme.Hint("Changes only adjust the six IV fields. No move is taught and the imported save is untouched."),
                },
            };
            var modal = new ContentPage
            {
                Title = "Hidden Power type",
                BackgroundColor = PokemonTheme.Background,
                Content = new ScrollView { Content = choices },
            };
            modal.Disappearing += (_, _) => nativeHiddenPowerModalOpen = false;
            var cancelType = PokemonTheme.SecondaryButton("Cancel");
            cancelType.Clicked += async (_, _) => await modal.Navigation.PopModalAsync();
            choices.Children.Add(cancelType);
            for (int i = 0; i < hiddenPowerTypes.Length; i++)
            {
                int chosenType = i;
                var option = PokemonTheme.SecondaryButton(hiddenPowerTypes[i]);
                option.MinimumHeightRequest = 46;
                option.Clicked += async (_, _) =>
                {
                    // Re-read the IVs on selection, not only at modal opening.
                    // Never carry stale values across an interrupted gesture.
                    int[] currentIVs = new int[6];
                    for (int k = 0; k < 6; k++)
                        if (!int.TryParse(ivEntries[k].Text, NumberStyles.None,
                                CultureInfo.InvariantCulture, out currentIVs[k]) ||
                            currentIVs[k] is < 0 or > 31)
                        {
                            await modal.DisplayAlert("Invalid IVs",
                                "One or more IVs changed to an invalid value. Reopen the chooser.", "OK");
                            return;
                        }
                    HiddenPowerIVEditor.Apply(currentIVs, chosenType);
                    await modal.Navigation.PopModalAsync();
                    for (int k = 0; k < 6; k++)
                        ivEntries[k].Text = currentIVs[k].ToString(CultureInfo.InvariantCulture);
                    nativeStatsHint.Text = $"Hidden Power {hiddenPowerTypes[chosenType]} IVs selected. Apply preview to stage.";
                    RefreshNativeStatSummary();
                };
                choices.Children.Add(option);
            }
            try { await Navigation.PushModalAsync(modal); }
            catch
            {
                nativeHiddenPowerModalOpen = false;
                throw;
            }
        };
        RefreshNativeStatSummary();

        // Match Luminescent's optional stat randomisers. Only edit local
        // entries; the native session remains unchanged until Apply preview.
        var randomIVs = PokemonTheme.SecondaryButton("🎲 Randomize IVs");
        var randomEVs = PokemonTheme.SecondaryButton("🎲 Randomize EVs");
        randomIVs.Clicked += (_, _) =>
        {
            var temporary = session.GetCurrent(slot);
            int[] coreOrder = new int[6];
            temporary.SetRandomIVs(coreOrder); // HP, Atk, Def, Speed, SpA, SpD
            int[] uiOrder =
                [coreOrder[0], coreOrder[1], coreOrder[2],
                 coreOrder[4], coreOrder[5], coreOrder[3]];
            for (int i = 0; i < uiOrder.Length; i++)
                ivEntries[i].Text = uiOrder[i].ToString(CultureInfo.InvariantCulture);
            RefreshNativeStatSummary();
        };
        randomEVs.Clicked += (_, _) =>
        {
            int[] values = new int[6];
            EffortValues.SetRandom(values, session.GetCurrent(slot).Format);
            for (int i = 0; i < values.Length; i++)
                evEntries[i].Text = values[i].ToString(CultureInfo.InvariantCulture);
            RefreshNativeStatSummary();
        };
        var randomRows = new Grid { ColumnSpacing = 8 };
        randomRows.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Star });
        randomRows.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Star });
        Grid.SetColumn(randomEVs, 1);
        randomRows.Children.Add(randomIVs);
        randomRows.Children.Add(randomEVs);
        statsPanel.Children.Add(randomRows);
        statsPanel.Children.Add(PokemonTheme.Hint(
            "Random values are staged in the editor only. They are not evidence of encounter legality. Apply preview to keep them in RAM."));

        body = movesPanel;
        var moveEntries = new Entry[4];
        var relearnEntries = new Entry[4];
        var ppEntries = new Entry[4];
        var ppUpsEntries = new Entry[4];
        var movePickerButtons = new Button[4];
        var relearnPickerButtons = new Button[4];
        body.Children.Add(PokemonTheme.Eyebrow("Battle moves"));
        body.Children.Add(PokemonTheme.Hint(
            "Tap a move to choose it. PP is the current remaining amount; PP Ups range from 0 to 3. Original Brilliant Diamond learnsets are suggestions, not encounter legality."));

        ushort CurrentMoveId(int index) =>
            ushort.TryParse(moveEntries[index].Text, NumberStyles.None,
                CultureInfo.InvariantCulture, out ushort result) ? result : (ushort)0;

        void RefreshMovePickerButton(int index)
        {
            if (movePickerButtons[index] is Button button)
                button.Text = $"Move {index + 1}: {PokemonText.Move(CurrentMoveId(index))}";
        }

        void SwapMoveRow(int first, int second)
        {
            if (second is < 0 or > 3) return;
            (moveEntries[first].Text, moveEntries[second].Text) =
                (moveEntries[second].Text, moveEntries[first].Text);
            (ppEntries[first].Text, ppEntries[second].Text) =
                (ppEntries[second].Text, ppEntries[first].Text);
            (ppUpsEntries[first].Text, ppUpsEntries[second].Text) =
                (ppUpsEntries[second].Text, ppUpsEntries[first].Text);
            RefreshMovePickerButton(first);
            RefreshMovePickerButton(second);
        }

        void ClearMoveRow(int index)
        {
            moveEntries[index].Text = "0";
            ppEntries[index].Text = "0";
            ppUpsEntries[index].Text = "0";
            RefreshMovePickerButton(index);
        }

        var advancedMoveFields = new VerticalStackLayout
        {
            Spacing = 5, IsVisible = false,
        };

        for (int i = 0; i < 4; i++)
        {
            int moveIndex = i;
            int id = pk.GetMove(i);
            moveEntries[i] = new Entry
            {
                Text = id.ToString(CultureInfo.InvariantCulture),
                Keyboard = Keyboard.Numeric, MaxLength = 4,
            };
            moveEntries[i].TextChanged += (_, _) => RefreshMovePickerButton(moveIndex);
            var exactMoveId = new VerticalStackLayout
            {
                Spacing = 3,
                Children =
                {
                    PokemonTheme.Hint($"Move {i + 1} numeric ID"),
                    moveEntries[i],
                },
            };
            advancedMoveFields.Children.Add(exactMoveId);

            var moveCard = new VerticalStackLayout { Spacing = 6 };
            var chooseMove = PokemonTheme.SecondaryButton($"Move {i + 1}: {PokemonText.Move((ushort)id)}");
            chooseMove.FontSize = 15;
            movePickerButtons[i] = chooseMove;
            chooseMove.Clicked += async (_, _) =>
            {
                ushort current = CurrentMoveId(moveIndex);
                int chosenLevel = int.TryParse(levelEntry.Text, NumberStyles.None,
                    CultureInfo.InvariantCulture, out int lvl)
                    ? Math.Clamp(lvl, 1, 100) : pk.CurrentLevel;
                await Navigation.PushAsync(new MovePickerPage(session.Source.MaxMoveID,
                    current, chosen =>
                    {
                        moveEntries[moveIndex].Text = chosen.ToString(CultureInfo.InvariantCulture);
                        ppUpsEntries[moveIndex].Text = "0";
                        ppEntries[moveIndex].Text =
                            pk.GetMovePP(chosen, 0).ToString(CultureInfo.InvariantCulture);
                        RefreshMovePickerButton(moveIndex);
                    }, pk.Species, pk.Form, chosenLevel, isRetail: true));
            };
            moveCard.Children.Add(chooseMove);

            int pp = i switch
            {
                0 => pk.Move1_PP, 1 => pk.Move2_PP,
                2 => pk.Move3_PP, _ => pk.Move4_PP,
            };
            int ups = i switch
            {
                0 => pk.Move1_PPUps, 1 => pk.Move2_PPUps,
                2 => pk.Move3_PPUps, _ => pk.Move4_PPUps,
            };
            ppEntries[i] = new Entry
            {
                Text = pp.ToString(CultureInfo.InvariantCulture),
                Keyboard = Keyboard.Numeric, MaxLength = 3,
            };
            ppUpsEntries[i] = new Entry
            {
                Text = ups.ToString(CultureInfo.InvariantCulture),
                Keyboard = Keyboard.Numeric, MaxLength = 1,
            };
            var ppGrid = new Grid { ColumnSpacing = 8, RowSpacing = 3 };
            ppGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Star });
            ppGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Star });
            ppGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var ppColumn = new VerticalStackLayout
            {
                Spacing = 2,
                Children =
                {
                    PokemonTheme.Hint("PP (current / maximum)"),
                    ppEntries[i],
                },
            };
            var upsColumn = new VerticalStackLayout
            {
                Spacing = 2,
                Children =
                {
                    PokemonTheme.Hint("PP Ups (0–3)"),
                    ppUpsEntries[i],
                },
            };
            var maxPP = PokemonTheme.SecondaryButton("Max PP");
            maxPP.FontSize = 12;
            maxPP.Padding = new Thickness(8, 0);
            maxPP.VerticalOptions = LayoutOptions.End;
            maxPP.Clicked += async (_, _) =>
            {
                if (!int.TryParse(ppUpsEntries[moveIndex].Text, NumberStyles.None,
                        CultureInfo.InvariantCulture, out int ppUps) ||
                    ppUps is < 0 or > 3)
                {
                    await DisplayAlert("PP Ups",
                        "Enter a PP Ups value from 0 to 3 first.", "OK");
                    return;
                }
                ushort move = CurrentMoveId(moveIndex);
                ppEntries[moveIndex].Text = (move == 0 ? 0 :
                    pk.GetMovePP(move, ppUps)).ToString(CultureInfo.InvariantCulture);
            };
            Grid.SetColumn(upsColumn, 1);
            Grid.SetColumn(maxPP, 2);
            ppGrid.Children.Add(ppColumn);
            ppGrid.Children.Add(upsColumn);
            ppGrid.Children.Add(maxPP);
            moveCard.Children.Add(ppGrid);

            var controls = new Grid { ColumnSpacing = 7 };
            for (int col = 0; col < 3; col++)
                controls.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Star });
            var up = PokemonTheme.SecondaryButton("↑ Up");
            var down = PokemonTheme.SecondaryButton("↓ Down");
            var clear = PokemonTheme.SecondaryButton("✕ Clear");
            up.MinimumHeightRequest = down.MinimumHeightRequest = clear.MinimumHeightRequest = 42;
            up.IsEnabled = moveIndex > 0;
            down.IsEnabled = moveIndex < 3;
            up.Clicked += (_, _) => SwapMoveRow(moveIndex, moveIndex - 1);
            down.Clicked += (_, _) => SwapMoveRow(moveIndex, moveIndex + 1);
            clear.Clicked += (_, _) => ClearMoveRow(moveIndex);
            Grid.SetColumn(down, 1);
            Grid.SetColumn(clear, 2);
            controls.Children.Add(up);
            controls.Children.Add(down);
            controls.Children.Add(clear);
            moveCard.Children.Add(controls);
            body.Children.Add(PokemonTheme.Panel(moveCard, PokemonTheme.Inset,
                PokemonTheme.BorderColor, 9));
        }

        var compactMoves = PokemonTheme.SecondaryButton("↧ Compact moves into slots 1–4");
        compactMoves.Clicked += (_, _) =>
        {
            var occupied = Enumerable.Range(0, 4)
                .Where(i => CurrentMoveId(i) != 0)
                .Select(i => (
                    Move: moveEntries[i].Text ?? "0",
                    PP: ppEntries[i].Text ?? "0",
                    Ups: ppUpsEntries[i].Text ?? "0"))
                .ToArray();
            for (int i = 0; i < 4; i++)
            {
                moveEntries[i].Text = i < occupied.Length ? occupied[i].Move : "0";
                ppEntries[i].Text = i < occupied.Length ? occupied[i].PP : "0";
                ppUpsEntries[i].Text = i < occupied.Length ? occupied[i].Ups : "0";
                RefreshMovePickerButton(i);
            }
        };
        body.Children.Add(compactMoves);

        body.Children.Add(PokemonTheme.Eyebrow("Relearn moves"));
        body.Children.Add(PokemonTheme.Hint(
            "These are four independent encounter-record slots. Choosing a move does not teach it, and an available move ID does not prove the encounter was legal."));
        var advancedRelearnFields = new VerticalStackLayout { Spacing = 5, IsVisible = false };
        for (int i = 0; i < 4; i++)
        {
            int relearnIndex = i;
            int initial = pk.GetRelearnMove(i);
            relearnEntries[i] = new Entry
            {
                Text = initial.ToString(CultureInfo.InvariantCulture),
                Keyboard = Keyboard.Numeric, MaxLength = 4,
            };
            relearnEntries[i].TextChanged += (_, _) =>
            {
                if (relearnPickerButtons[relearnIndex] is Button button)
                {
                    ushort val = ushort.TryParse(relearnEntries[relearnIndex].Text,
                        NumberStyles.None, CultureInfo.InvariantCulture, out ushort id)
                        ? id : (ushort)0;
                    button.Text = $"Relearn {relearnIndex + 1}: {PokemonText.Move(val)}";
                }
            };
            advancedRelearnFields.Children.Add(new VerticalStackLayout
            {
                Spacing = 3,
                Children =
                {
                    PokemonTheme.Hint($"Relearn {i + 1} numeric ID"),
                    relearnEntries[i],
                },
            });
            var row = new Grid { ColumnSpacing = 8 };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Star });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(83) });
            var chooseRelearn = PokemonTheme.SecondaryButton(
                $"Relearn {i + 1}: {PokemonText.Move((ushort)initial)}");
            relearnPickerButtons[i] = chooseRelearn;
            chooseRelearn.Clicked += async (_, _) =>
            {
                ushort current = ushort.TryParse(relearnEntries[relearnIndex].Text,
                    NumberStyles.None, CultureInfo.InvariantCulture, out ushort id)
                    ? id : (ushort)0;
                int chosenLevel = int.TryParse(levelEntry.Text, NumberStyles.None,
                    CultureInfo.InvariantCulture, out int lvl)
                    ? Math.Clamp(lvl, 1, 100) : pk.CurrentLevel;
                await Navigation.PushAsync(new MovePickerPage(session.Source.MaxMoveID,
                    current, chosen =>
                    {
                        relearnEntries[relearnIndex].Text =
                            chosen.ToString(CultureInfo.InvariantCulture);
                    }, pk.Species, pk.Form, chosenLevel, isRetail: true));
            };
            var clear = PokemonTheme.SecondaryButton("Clear");
            clear.Clicked += (_, _) => relearnEntries[relearnIndex].Text = "0";
            Grid.SetColumn(clear, 1);
            row.Children.Add(chooseRelearn);
            row.Children.Add(clear);
            body.Children.Add(row);
        }
        var showRawMoves = PokemonTheme.SecondaryButton("Advanced: numeric move IDs ▾");
        showRawMoves.Clicked += (_, _) =>
        {
            bool reveal = !advancedMoveFields.IsVisible;
            advancedMoveFields.IsVisible = advancedRelearnFields.IsVisible = reveal;
            showRawMoves.Text = reveal
                ? "Advanced: numeric move IDs ▴" : "Advanced: numeric move IDs ▾";
        };
        body.Children.Add(showRawMoves);
        body.Children.Add(advancedMoveFields);
        body.Children.Add(advancedRelearnFields);
        body.Children.Add(PokemonTheme.Hint(
            "Move order, current PP and PP Ups move together. Choosing another move resets its PP Ups and restores base PP. Edits remain RAM previews until Apply."));
        var editor = new ContentPage
        {
            Title = slot.Description,
            BackgroundColor = PokemonTheme.Background,
        };
        // The original BDSP editor now uses the SAME pane composition as
        // Luminescent: each tab has a rounded dark content panel, separate
        // from the permanently mounted, independently scrolling dossier.
        var sections = new View[]
        {
            PokemonTheme.Panel(overviewPanel),
            PokemonTheme.Panel(statsPanel),
            PokemonTheme.Panel(movesPanel),
            PokemonTheme.Panel(extrasPanel),
        };
        var sectionButtons = new Button[4];
        var editorScroll = new ScrollView
        {
            Content = new VerticalStackLayout
            {
                Padding = new Thickness(0, 9, 0, 9),
                Children = { sections[0], sections[1], sections[2], sections[3] },
            },
        };
        var sectionRow = PokemonWorkspaceChrome.CreateEditorTabRow(
            sectionButtons, SpearowGameTheme.Banner(profile),
            async selectedIndex =>
            {
                for (int i = 0; i < sections.Length; i++)
                    sections[i].IsVisible = i == selectedIndex;
                PokemonWorkspaceChrome.ApplyEditorTabSelection(
                    sectionButtons, selectedIndex, SpearowGameTheme.Banner(profile));
                await editorScroll.ScrollToAsync(0, 0, false);
            });
        for (int i = 0; i < sections.Length; i++)
            sections[i].IsVisible = i == 0;
        var tabStrip = new ScrollView
        {
            Orientation = ScrollOrientation.Horizontal,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Never,
            Content = sectionRow,
        };
        // Match Luminescent's fixed Apply / Discard footer. Keep legality
        // separate below the two primary actions and outside editor scrolling.
        var footer = new Grid
        {
            RowSpacing = 7, ColumnSpacing = 9,
            Padding = new Thickness(12, 6, 12, 10),
            BackgroundColor = PokemonTheme.Background,
            RowDefinitions =
            {
                new RowDefinition { Height = GridLength.Auto },
                new RowDefinition { Height = GridLength.Auto },
            },
            ColumnDefinitions =
            {
                new ColumnDefinition { Width = new GridLength(2, GridUnitType.Star) },
                new ColumnDefinition { Width = GridLength.Star },
            },
        };
        var editorGrid = new Grid
        {
            RowDefinitions =
            {
                new RowDefinition { Height = GridLength.Auto },
                new RowDefinition { Height = GridLength.Star },
            },
        };
        editorGrid.Children.Add(tabStrip);
        Grid.SetRow(editorScroll, 1);
        editorGrid.Children.Add(editorScroll);
        var editorDetailRegion = new Grid
        {
            Padding = new Thickness(12, 12, 12, 8),
            ColumnSpacing = 12,
            RowSpacing = 10,
        };
        editorDetailRegion.Children.Add(editorIdentity);
        editorDetailRegion.Children.Add(editorGrid);
        // Apply/Discard are pinned across the FULL screen, not confined to
        // the right editor column. Exactly the Luminescent layout contract.
        var retailEditorRoot = new Grid
        {
            RowDefinitions =
            {
                new RowDefinition { Height = GridLength.Star },
                new RowDefinition { Height = GridLength.Auto },
            },
        };
        retailEditorRoot.Children.Add(editorDetailRegion);
        Grid.SetRow(footer, 1);
        retailEditorRoot.Children.Add(footer);
        editor.Content = retailEditorRoot;
        double? editorHingeAngle = retailHingeAngle;
        string editorLayoutMode = "";
        double lastEditorWidth = 0, lastEditorHeight = 0;

        void ApplyRetailEditorLayout()
        {
            double width = editor.Width > 0 ? editor.Width : Math.Max(320, retailWindowWidth);
            double height = editor.Height > 0 ? editor.Height : Math.Max(600, retailWindowHeight);
            // Both PB8 and PB8LUMI now use identical 720dp tablet and
            // half-fold thresholds, instead of reusing storage breakpoints.
            string mode = PokemonWorkspaceChrome.GetEditorMode(
                width, height, editorHingeAngle, PokelabPreferences.FoldableLayout);
            if (mode == editorLayoutMode &&
                Math.Abs(width - lastEditorWidth) < 15 &&
                Math.Abs(height - lastEditorHeight) < 15)
                return;
            editorLayoutMode = mode;
            retailDetailLayoutStatus.Text = mode switch
            {
                "book" => "Book · left dossier, right editor",
                "flex" => "Flex · dossier above, editor below",
                "tablet" => "Tablet · side-by-side editor",
                _ => "Phone",
            };
            lastEditorWidth = width;
            lastEditorHeight = height;
            editorDetailRegion.ColumnDefinitions.Clear();
            editorDetailRegion.RowDefinitions.Clear();
            editorDetailRegion.ColumnSpacing = mode == "book" ? 20 : 12;
            editorDetailRegion.RowSpacing = mode == "flex" ? 18 : 10;
            if (mode is "book" or "tablet")
            {
                editorDetailRegion.ColumnDefinitions.Add(new ColumnDefinition
                {
                    Width = mode == "book" ? GridLength.Star :
                        new GridLength(Math.Clamp(width * 0.34, 315, 390)),
                });
                editorDetailRegion.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Star });
                editorDetailRegion.RowDefinitions.Add(new RowDefinition { Height = GridLength.Star });
                Grid.SetRow(editorIdentity, 0); Grid.SetColumn(editorIdentity, 0);
                Grid.SetRow(editorGrid, 0); Grid.SetColumn(editorGrid, 1);
            }
            else
            {
                editorDetailRegion.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Star });
                if (mode == "flex")
                {
                    editorDetailRegion.RowDefinitions.Add(new RowDefinition
                        { Height = new GridLength(0.9, GridUnitType.Star) });
                    editorDetailRegion.RowDefinitions.Add(new RowDefinition
                        { Height = new GridLength(1.1, GridUnitType.Star) });
                }
                else
                {
                    editorDetailRegion.RowDefinitions.Add(new RowDefinition
                        { Height = new GridLength(Math.Clamp(height * 0.30, 175, 275)) });
                    editorDetailRegion.RowDefinitions.Add(new RowDefinition { Height = GridLength.Star });
                }
                Grid.SetRow(editorIdentity, 0); Grid.SetColumn(editorIdentity, 0);
                Grid.SetRow(editorGrid, 1); Grid.SetColumn(editorGrid, 0);
            }
            // Keep the four shared tabs usable on a half-width book pane.
            double paneWidth = mode == "book" ? width * 0.5 - 24
                : mode == "tablet" ? width - Math.Clamp(width * 0.34, 315, 390) - 30
                : width - 24;
            double tabWidth = Math.Max(102, (paneWidth - 21) / 4);
            foreach (var tab in sectionButtons)
                tab.WidthRequest = tabWidth;
        }

        void HandleEditorHingeChanged(object? sender, HingeAngleChangedEventArgs args)
        {
            MainThread.BeginInvokeOnMainThread(() =>
            {
                double angle = args.HingeAngleInDegrees;
                editorHingeAngle = double.IsFinite(angle) && angle is > 0 and <= 220
                    ? angle : null;
                ApplyRetailEditorLayout();
            });
        }

        async Task RefreshEditorHingeAsync()
        {
            try
            {
                double angle = await DualScreenInfo.Current.GetHingeAngleAsync();
                MainThread.BeginInvokeOnMainThread(() =>
                {
                    editorHingeAngle = double.IsFinite(angle) && angle is > 0 and <= 220
                        ? angle : null;
                    ApplyRetailEditorLayout();
                });
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine("Retail editor hinge unavailable: " + ex.Message);
            }
        }
        editor.SizeChanged += (_, _) => ApplyRetailEditorLayout();
        editor.Appearing += (_, _) =>
        {
            DualScreenInfo.Current.HingeAngleChanged += HandleEditorHingeChanged;
            ApplyRetailEditorLayout();
            _ = RefreshEditorHingeAsync();
        };
        editor.Disappearing += (_, _) =>
            DualScreenInfo.Current.HingeAngleChanged -= HandleEditorHingeChanged;
        ApplyRetailEditorLayout();
        var apply = PokemonTheme.PrimaryButton("✓ Apply preview");
        apply.MinimumHeightRequest = 56;
        SemanticProperties.SetDescription(apply, "Apply the pending Pokémon edits to an in-memory preview");
        apply.BackgroundColor = SpearowGameTheme.Banner(profile);
        apply.Clicked += async (_, _) =>
        {
            try
            {
                int[] newIV = new int[6], newEV = new int[6];
                for (int i = 0; i < 6; i++)
                {
                    if (!int.TryParse(ivEntries[i].Text, NumberStyles.None, CultureInfo.InvariantCulture, out newIV[i]) ||
                        !int.TryParse(evEntries[i].Text, NumberStyles.None, CultureInfo.InvariantCulture, out newEV[i]))
                        throw new ArgumentException("All IV and EV fields need whole numbers.");
                }
                if (!int.TryParse(levelEntry.Text, NumberStyles.None, CultureInfo.InvariantCulture, out int level) ||
                    level is < 1 or > 100)
                    throw new ArgumentException("Level must be 1–100.");
                if (!int.TryParse(heldItemEntry.Text, NumberStyles.None, CultureInfo.InvariantCulture, out int item) ||
                    item < 0 || item > ushort.MaxValue)
                    throw new ArgumentException("Enter a valid held item ID, or 0 for none.");
                if (naturePicker.SelectedIndex < 0 || statNaturePicker.SelectedIndex < 0 ||
                    formPicker.SelectedIndex < 0)
                    throw new ArgumentException("Choose natures and a supported original BD form.");
                if (!ushort.TryParse(ballEntry.Text, NumberStyles.None, CultureInfo.InvariantCulture, out ushort ball) ||
                    ball > session.Source.MaxBallID ||
                    !byte.TryParse(metLevelEntry.Text, NumberStyles.None, CultureInfo.InvariantCulture, out byte metLevel) ||
                    metLevel > 100 ||
                    !ushort.TryParse(metLocationEntry.Text, NumberStyles.None, CultureInfo.InvariantCulture, out ushort metLocation) ||
                    !byte.TryParse(friendshipEntry.Text, NumberStyles.None, CultureInfo.InvariantCulture, out byte friendship) ||
                    !byte.TryParse(heightEntry.Text, NumberStyles.None, CultureInfo.InvariantCulture, out byte height) ||
                    !byte.TryParse(weightEntry.Text, NumberStyles.None, CultureInfo.InvariantCulture, out byte weight))
                    throw new ArgumentException("Ball, encounter, friendship or raw size/weight values are invalid.");
                string nickname = nicknameEntry.Text?.Trim() ?? "";
                if (nickname.Length > 12 || nickname.Any(char.IsControl))
                    throw new ArgumentException("Nickname must be at most 12 characters.");
                var changed = session.GetCurrent(slot);
                changed.Nickname = nickname.Length == 0 ? PokemonText.Species(changed.Species) : nickname;
                changed.IsNicknamed = !string.Equals(changed.Nickname,
                    PokemonText.Species(changed.Species), StringComparison.OrdinalIgnoreCase);
                changed.CurrentLevel = level;
                changed.Nature = naturePicker.SelectedIndex;
                changed.StatNature = statNaturePicker.SelectedIndex;
                changed.HeldItem = item;
                changed.Ball = ball;
                changed.Met_Level = metLevel;
                changed.Met_Location = metLocation;
                changed.CurrentFriendship = friendship;
                changed.HeightScalar = height;
                changed.WeightScalar = weight;
                for (int i = 0; i < nativeMarkingStates.Length; i++)
                    if (changed.GetMarking(i) != nativeMarkingStates[i])
                        changed.SetMarking(i, nativeMarkingStates[i]);
                changed.FatefulEncounter = nativeFatefulEncounter.IsChecked;
                DateOnly? newMetDate = nativeMetDateEnabled.IsChecked &&
                    nativeMetDatePicker.Date is DateTime selectedMetDate
                    ? DateOnly.FromDateTime(selectedMetDate) : null;
                changed.MetDate = newMetDate;
                if (nativePokerus.SelectedIndex == 0)
                {
                    changed.PKRS_Days = 0;
                    changed.PKRS_Strain = 0;
                }
                else if (nativePokerus.SelectedIndex == 2)
                {
                    changed.PKRS_Strain = changed.PKRS_Strain == 0
                        ? 1 : changed.PKRS_Strain;
                    changed.PKRS_Days = 0;
                }
                else if (nativePokerus.SelectedIndex == 1)
                {
                    int days = nativePokerusDays.SelectedIndex + 1;
                    if (days is < 1 or > 4)
                        throw new ArgumentException("Choose between 1 and 4 days for active Pokérus.");
                    changed.PKRS_Strain = changed.PKRS_Strain > 0 &&
                        Pokerus.IsDurationValid(changed.PKRS_Strain, days, out _)
                            ? changed.PKRS_Strain : Math.Max(1, days - 1);
                    changed.PKRS_Days = days;
                }
                int selectedAbilitySlot = abilityPicker.SelectedIndex >= 0 &&
                    abilityPicker.SelectedIndex < abilityChoiceSlots.Count
                    ? abilityChoiceSlots[abilityPicker.SelectedIndex] : -1;
                // Do not apply this ability before form conversion: it may be
                // unavailable on the old form and fail native PB8 validation.
                if (genderPicker.SelectedIndex > 0)
                    changed.Gender = genderChoiceValues[genderPicker.SelectedIndex];
                changed.IV_HP = newIV[0]; changed.IV_ATK = newIV[1]; changed.IV_DEF = newIV[2];
                changed.IV_SPA = newIV[3]; changed.IV_SPD = newIV[4]; changed.IV_SPE = newIV[5];
                changed.EV_HP = newEV[0]; changed.EV_ATK = newEV[1]; changed.EV_DEF = newEV[2];
                changed.EV_SPA = newEV[3]; changed.EV_SPD = newEV[4]; changed.EV_SPE = newEV[5];
                bool movesChanged = false;
                for (int i = 0; i < 4; i++)
                {
                    if (!ushort.TryParse(moveEntries[i].Text, NumberStyles.None, CultureInfo.InvariantCulture, out ushort move) ||
                        !ushort.TryParse(relearnEntries[i].Text, NumberStyles.None, CultureInfo.InvariantCulture, out ushort relearn))
                        throw new ArgumentException($"Move and relearn IDs must be whole numbers at row {i + 1}.");
                    if (changed.GetMove(i) != move)
                    {
                        changed.SetMove(i, move);
                        movesChanged = true;
                    }
                    changed.SetRelearnMove(i, relearn);
                }
                if (movesChanged) changed.HealPP();
                var ppValues = new int[4];
                var ppUpValues = new int[4];
                for (int i = 0; i < 4; i++)
                {
                    if (!int.TryParse(ppEntries[i].Text, NumberStyles.None, CultureInfo.InvariantCulture,
                            out ppValues[i]) ||
                        !int.TryParse(ppUpsEntries[i].Text, NumberStyles.None, CultureInfo.InvariantCulture,
                            out ppUpValues[i]) ||
                        ppUpValues[i] is < 0 or > 3 || ppValues[i] < 0 ||
                        ppValues[i] > changed.GetMovePP(changed.GetMove(i), ppUpValues[i]))
                        throw new ArgumentException($"Move {i + 1} PP exceeds its maximum or PP Ups exceed 3.");
                }
                changed.Move1_PPUps = ppUpValues[0]; changed.Move2_PPUps = ppUpValues[1];
                changed.Move3_PPUps = ppUpValues[2]; changed.Move4_PPUps = ppUpValues[3];
                changed.Move1_PP = ppValues[0]; changed.Move2_PP = ppValues[1];
                changed.Move3_PP = ppValues[2]; changed.Move4_PP = ppValues[3];
                session.ApplyPokemonEdit(slot, changed,
                    availableForms[formPicker.SelectedIndex], shinySwitch.IsToggled,
                    selectedAbilitySlot);
                Render();
                await Navigation.PopAsync();
            }
            catch (Exception ex)
            {
                await editor.DisplayAlert("Preview not applied", ex.Message, "OK");
            }
        };
        footer.Children.Add(apply);
        var discard = PokemonTheme.SecondaryButton("↺ Discard");
        discard.MinimumHeightRequest = 56;
        SemanticProperties.SetDescription(discard, "Discard this Pokémon's RAM preview without changing other Pokémon or save data");
        discard.Clicked += async (_, _) =>
        {
            try
            {
                // Only standalone editor drafts may be discarded in isolation.
                // A created/moved Party or PC Pokémon must use the grouped Undo.
                session.DiscardPokemonPreview(slot);
                Render();
                await Navigation.PopAsync();
            }
            catch (InvalidOperationException ex)
            {
                await editor.DisplayAlert("Use Undo for this Pokémon", ex.Message, "OK");
            }
        };
        Grid.SetColumn(discard, 1);
        footer.Children.Add(discard);
        var legalityButton = PokemonTheme.SecondaryButton("Check Pokémon encounter legality");
        legalityButton.Clicked += async (_, _) =>
            await editor.DisplayAlert("Original BD Pokémon legality",
                session.GetLegalityReport(slot), "OK");
        Grid.SetRow(legalityButton, 1);
        Grid.SetColumnSpan(legalityButton, 2);
        footer.Children.Add(legalityButton);
        await Navigation.PushAsync(editor);
    }


    private async Task CreatePokemonAsync(PokemonSlot? preferredSlot = null)
    {
        if (!session.CanExport) return;
        // Exactly the same intermediate Add Pokémon page, starting-level
        // presets and initial IV choices as Luminescent. The card's actual
        // slot remains the target even when earlier PC boxes are empty.
        PokemonSlot? choice = preferredSlot ??
            session.FindAvailablePcSlot(Math.Max(0, boxPicker.SelectedIndex));
        if (choice is not PokemonSlot selected || selected.IsParty ||
            session.GetCurrent(selected).Species != 0 ||
            session.Source.IsSlotOverwriteProtected(selected.Box, selected.Slot))
        {
            await DisplayAlert("No empty PC slot",
                "Choose an unprotected empty PC slot before creating a Pokémon.", "OK");
            return;
        }
        await Navigation.PushAsync(new EmptySlotPage(session, selected,
            async (species, level, iv) =>
            {
                var destination = session.CreateBoxPokemon(species, level, iv, selected);
                pendingBoxSwap = null;
                pendingCopy = false;
                retailMultiSelect = false;
                selectedRetail.Clear();
                boxPicker.SelectedIndex = destination.Box;
                // The shared creation page and picker have completed before
                // the native editor opens. No extra welcome/browser step.
                await Navigation.PopAsync(animated: false); // species picker
                await Navigation.PopAsync(animated: false); // empty-slot page
                Render();
                await OpenEditorAsync(destination);
            }));
    }

    private async Task OpenMetadataEditorAsync()
    {
        if (!session.CanExport) return;
        int box = Math.Max(0, boxPicker.SelectedIndex);
        var body = new VerticalStackLayout
        {
            Spacing = 10,
            Padding = new Thickness(14, 16, 14, 30),
        };
        body.Children.Add(PokemonTheme.Heading("Original BD save data", 21));
        body.Children.Add(PokemonTheme.Hint("Changes are previews only. Export creates a NEW checked copy, leaving the imported save untouched. This editor does not unlock items or Pokémon unavailable in original BD."));

        body.Children.Add(PokemonTheme.Heading("Trainer", 18));
        var trainer = session.CurrentTrainer;
        body.Children.Add(PokemonTheme.Hint("Changing trainer name or IDs may make existing Pokémon appear traded or outsider-owned. Badge count here does not set story progression flags."));
        var trainerNameEntry = new Entry { Text = trainer.Name, MaxLength = 12 };
        body.Children.Add(PokemonTheme.Hint("Trainer name"));
        body.Children.Add(trainerNameEntry);
        var tidEntry = new Entry { Text = trainer.TID.ToString(CultureInfo.InvariantCulture),
            Keyboard = Keyboard.Numeric, MaxLength = 5 };
        var sidEntry = new Entry { Text = trainer.SID.ToString(CultureInfo.InvariantCulture),
            Keyboard = Keyboard.Numeric, MaxLength = 5 };
        body.Children.Add(PokemonTheme.Hint("Trainer ID (0–65535)"));
        body.Children.Add(tidEntry);
        body.Children.Add(PokemonTheme.Hint("Secret ID (0–65535)"));
        body.Children.Add(sidEntry);
        var trainerGenderPicker = new Picker { Title = "Trainer gender" };
        trainerGenderPicker.Items.Add("Male");
        trainerGenderPicker.Items.Add("Female");
        trainerGenderPicker.SelectedIndex = trainer.Male ? 0 : 1;
        body.Children.Add(trainerGenderPicker);
        var badgesEntry = new Entry { Text = trainer.Badges.ToString(CultureInfo.InvariantCulture),
            Keyboard = Keyboard.Numeric, MaxLength = 1 };
        body.Children.Add(PokemonTheme.Hint("Displayed badge count (0–8)"));
        body.Children.Add(badgesEntry);
        var hoursEntry = new Entry { Text = trainer.Hours.ToString(CultureInfo.InvariantCulture),
            Keyboard = Keyboard.Numeric, MaxLength = 5 };
        var minutesEntry = new Entry { Text = trainer.Minutes.ToString(CultureInfo.InvariantCulture),
            Keyboard = Keyboard.Numeric, MaxLength = 2 };
        var secondsEntry = new Entry { Text = trainer.Seconds.ToString(CultureInfo.InvariantCulture),
            Keyboard = Keyboard.Numeric, MaxLength = 2 };
        body.Children.Add(PokemonTheme.Hint("Playtime hours (0–65535)"));
        body.Children.Add(hoursEntry);
        body.Children.Add(PokemonTheme.Hint("Playtime minutes (0–59)"));
        body.Children.Add(minutesEntry);
        body.Children.Add(PokemonTheme.Hint("Playtime seconds (0–59)"));
        body.Children.Add(secondsEntry);
        var moneyEntry = new Entry { Text = session.CurrentMoney.ToString(CultureInfo.InvariantCulture),
            Keyboard = Keyboard.Numeric, MaxLength = 6 };
        body.Children.Add(PokemonTheme.Hint("Money (0–999,999)"));
        body.Children.Add(moneyEntry);

        body.Children.Add(PokemonTheme.Heading($"Box {box + 1}", 18));
        var boxNameEntry = new Entry { Text = session.GetBoxName(box), MaxLength = 16 };
        body.Children.Add(PokemonTheme.Hint("Box name (16 characters maximum)"));
        body.Children.Add(boxNameEntry);
        var wallpaperEntry = new Entry { Text = session.GetBoxWallpaper(box).ToString(CultureInfo.InvariantCulture),
            Keyboard = Keyboard.Numeric, MaxLength = 2 };
        body.Children.Add(PokemonTheme.Hint("Wallpaper ID (0–31)"));
        body.Children.Add(wallpaperEntry);

        body.Children.Add(PokemonTheme.Heading("Bag", 18));
        body.Children.Add(PokemonTheme.Hint("Enter a retail item ID and its quantity. Unsupported items and excessive quantities are blocked."));
        var itemIdEntry = new Entry { Text = "1", Keyboard = Keyboard.Numeric, MaxLength = 5 };
        var itemQtyEntry = new Entry
        {
            Text = session.GetItemQuantity(1).ToString(CultureInfo.InvariantCulture),
            Keyboard = Keyboard.Numeric, MaxLength = 3,
        };
        body.Children.Add(PokemonTheme.Hint("Item ID (1 = Master Ball)"));
        body.Children.Add(itemIdEntry);
        body.Children.Add(PokemonTheme.Hint("Quantity"));
        body.Children.Add(itemQtyEntry);
        itemIdEntry.TextChanged += (_, _) =>
        {
            if (ushort.TryParse(itemIdEntry.Text, NumberStyles.None,
                CultureInfo.InvariantCulture, out ushort id) &&
                ItemStorage8BDSP.GetInventoryPouch(id) != InventoryType.None)
                itemQtyEntry.Text = session.GetItemQuantity(id).ToString(CultureInfo.InvariantCulture);
        };

        body.Children.Add(PokemonTheme.Heading("Pokédex", 18));
        body.Children.Add(PokemonTheme.Hint("Original BD national Pokédex entries 1–493. State changes do not automatically create Pokémon or set shiny/form/language flags."));
        var dexSpeciesEntry = new Entry { Text = "25", Keyboard = Keyboard.Numeric, MaxLength = 3 };
        var dexStatePicker = new Picker { Title = "Pokédex state" };
        foreach (string stateName in new[] { "None", "Heard of", "Seen", "Caught" })
            dexStatePicker.Items.Add(stateName);
        dexStatePicker.SelectedIndex = (int)session.GetDexState(25);
        body.Children.Add(PokemonTheme.Hint("Pokédex species number"));
        body.Children.Add(dexSpeciesEntry);
        body.Children.Add(dexStatePicker);
        dexSpeciesEntry.TextChanged += (_, _) =>
        {
            if (ushort.TryParse(dexSpeciesEntry.Text, NumberStyles.None,
                CultureInfo.InvariantCulture, out ushort species) && species is >= 1 and <= 493)
                dexStatePicker.SelectedIndex = (int)session.GetDexState(species);
        };

        var editor = new ContentPage
        {
            Title = "Spearow · retail save data",
            BackgroundColor = PokemonTheme.Background,
            Content = new ScrollView { Content = body },
        };
        var apply = PokemonTheme.PrimaryButton("Apply save-data previews");
        apply.BackgroundColor = SpearowGameTheme.Banner(profile);
        apply.Clicked += async (_, _) =>
        {
            try
            {
                if (!uint.TryParse(moneyEntry.Text, NumberStyles.None,
                    CultureInfo.InvariantCulture, out uint money) || money > MyStatus8b.MAX_MONEY)
                    throw new ArgumentException("Money must be 0–999,999.");
                if (!int.TryParse(wallpaperEntry.Text, NumberStyles.None,
                    CultureInfo.InvariantCulture, out int wallpaper) || wallpaper is < 0 or > 31)
                    throw new ArgumentException("Wallpaper must be 0–31.");
                if (!ushort.TryParse(itemIdEntry.Text, NumberStyles.None,
                    CultureInfo.InvariantCulture, out ushort itemId))
                    throw new ArgumentException("Enter a retail Bag item ID.");
                if (!int.TryParse(itemQtyEntry.Text, NumberStyles.None,
                    CultureInfo.InvariantCulture, out int itemQty))
                    throw new ArgumentException("Enter a valid Bag quantity.");
                if (!ushort.TryParse(dexSpeciesEntry.Text, NumberStyles.None,
                    CultureInfo.InvariantCulture, out ushort species) ||
                    species is 0 or > 493 || dexStatePicker.SelectedIndex < 0)
                    throw new ArgumentException("Select a Pokédex species 1–493 and a valid state.");
                string name = boxNameEntry.Text?.Trim() ?? "";
                if (name.Length > 16 || name.Any(char.IsControl))
                    throw new ArgumentException("Box name must be at most 16 characters.");
                string trainerName = trainerNameEntry.Text?.Trim() ?? "";
                if (trainerName.Length > 12 || trainerName.Any(char.IsControl))
                    throw new ArgumentException("Trainer name must be at most 12 printable characters.");
                if (!ushort.TryParse(tidEntry.Text, NumberStyles.None, CultureInfo.InvariantCulture, out ushort tid) ||
                    !ushort.TryParse(sidEntry.Text, NumberStyles.None, CultureInfo.InvariantCulture, out ushort sid) ||
                    !byte.TryParse(badgesEntry.Text, NumberStyles.None, CultureInfo.InvariantCulture, out byte badges) ||
                    !ushort.TryParse(hoursEntry.Text, NumberStyles.None, CultureInfo.InvariantCulture, out ushort hours) ||
                    !byte.TryParse(minutesEntry.Text, NumberStyles.None, CultureInfo.InvariantCulture, out byte minutes) ||
                    !byte.TryParse(secondsEntry.Text, NumberStyles.None, CultureInfo.InvariantCulture, out byte seconds) ||
                    badges > 8 || minutes > 59 || seconds > 59 ||
                    trainerGenderPicker.SelectedIndex < 0)
                    throw new ArgumentException("Trainer IDs, badges or playtime are invalid.");
                var trainerPreview = new SpearowVanillaSession.TrainerPreview(
                    trainerName, tid, sid, trainerGenderPicker.SelectedIndex == 0,
                    badges, hours, minutes, seconds);
                session.ApplyMetadataBatch(money, box, name, wallpaper, itemId, itemQty,
                    species, (ZukanState8b)dexStatePicker.SelectedIndex, trainerPreview);
                Render();
                await Navigation.PopAsync();
            }
            catch (Exception ex)
            {
                await editor.DisplayAlert("Save-data preview not applied", ex.Message, "OK");
            }
        };
        body.Children.Add(apply);
        await Navigation.PushAsync(editor);
    }

    private async Task ExportEmulatorZipAsync()
    {
        if (!session.CanExport || session.TotalDraftCount == 0) return;
        try
        {
            // Build the checked save FIRST. No output is created on validation failure.
            byte[] validated = session.BuildValidatedCopy();
            bool confirmed = await DisplayAlert("Prepare original Brilliant Diamond emulator ZIP?",
                "Select the matching Backup.bin from the SAME disposable Eden save. " +
                "The ZIP will contain exactly two files under original BD's title ID. " +
                "Neither the imported SaveData.bin nor the selected Backup.bin will be overwritten. " +
                "ZIP integrity does not guarantee the game accepts every edited Pokémon.",
                "Choose matching Backup.bin", "Cancel");
            if (!confirmed) return;
            var backupFile = await FilePicker.Default.PickAsync(new PickOptions
            {
                PickerTitle = "Select matching original BD Backup.bin",
            });
            if (backupFile is null) return;
            PidgeottoEmulatorZip.ValidateBackupName(backupFile.FileName);
            await using var input = await backupFile.OpenReadAsync();
            if (input.CanSeek && input.Length > PidgeottoEmulatorZip.MaxBackupBytes)
                throw new InvalidDataException("Backup.bin exceeds the 32 MiB safety limit.");
            using var buffer = new MemoryStream();
            await input.CopyToAsync(buffer);
            byte[] backup = buffer.ToArray();
            byte[] zip = PidgeottoEmulatorZip.BuildTitleIdImport(validated, backup,
                PidgeottoEmulatorZip.BrilliantDiamondTitleId);
            string proposed = PidgeottoEmulatorZip.SuggestedFilename(profile, DateTime.Now);
            bool saved = await AndroidSaveExporter.SaveCopyAsync(zip, proposed, "application/zip");
            if (saved)
                await DisplayAlert("Eden import ZIP saved",
                    "A separate ZIP containing 0100000011D90000/SaveData.bin and Backup.bin was verified byte-for-byte. " +
                    "Import it only into a disposable original Brilliant Diamond emulator save, not Luminescent or Shining Pearl.",
                    "OK");
        }
        catch (Exception ex)
        {
            await DisplayAlert("Emulator ZIP blocked", ex.Message +
                "\n\nNo output is created if an integrity check fails.", "OK");
        }
    }

    private async Task ExportAsync()
    {
        if (session.TotalDraftCount == 0) return;
        try
        {
            // Do all save and checksum validation before offering a file picker.
            byte[] output = session.BuildValidatedCopy();
            string proposed = SaveExportNaming.SuggestedFilename(profile, DateTime.Now);
            if (!await DisplayAlert("Export experimental original BDSP copy?",
                $"{session.DraftCount} Pokémon slot(s) and {session.MetadataDraftCount} save-data preview(s).\n" +
                $"Game: {SaveExportNaming.DisplayName(profile)}\n" +
                $"Suggested filename: {proposed}\n\n" +
                "Checksums, byte ranges and game identity have been validated, but this has NOT yet been verified in game. " +
                "Keep your original SaveData.bin and Backup.bin. Import the copy into a disposable emulator save only.",
                "Create NEW copy", "Cancel"))
                return;
            bool saved = await AndroidSaveExporter.SaveCopyAsync(output, proposed);
            if (saved)
                await DisplayAlert("Separate save copy exported",
                    "A new save file was written and verified. This is not an in-game compatibility guarantee. Test on a disposable emulator save only.", "OK");
        }
        catch (Exception ex)
        {
            await DisplayAlert("Export blocked", ex.Message +
                "\n\nNo output was created if validation failed.", "OK");
        }
    }
}
