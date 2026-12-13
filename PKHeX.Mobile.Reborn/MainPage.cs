using Microsoft.Maui;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Controls.Shapes;
using Microsoft.Maui.Foldable;
using Microsoft.Maui.ApplicationModel;
using System.ComponentModel;
using Microsoft.Maui.Graphics;
using PKHeX.Core;

namespace PKHeX.Mobile.Reborn;

/// <summary>
/// Build #11.9.2: stable, sensor-aware Fold6 save browser, branded empty-slot flow, and
/// tablet dashboard, preserving the proven save and editing workflows.
/// </summary>
public sealed class MainPage : ContentPage
{
    private PokemonPreviewSession? session;
    private Color activeProfileAccent = PokemonTheme.ScarletDark;
    private SAV8BS? retailSave;
    private Grid? profileTopBar;
    private readonly Label profileCaption = new()
    {
        FontSize = 10, TextColor = Colors.White, MaxLines = 1,
        LineBreakMode = LineBreakMode.TailTruncation,
    };
    private readonly Button retailButton = PokemonTheme.PrimaryButton("▣ Open Pokémon storage · Brilliant Diamond");
    // Retail welcome page fully replaces the Luminescent-only storage grid.
    // Neither its ScrollView nor its controls are reparented on Fold6 changes.
    private readonly ScrollView retailHome = new() { IsVisible = false };
    private readonly Label retailHomeSummary = PokemonTheme.Hint("");
    private readonly Label retailHomeIntegrity = PokemonTheme.Hint("");
    private readonly Button retailOpenButton = PokemonTheme.SecondaryButton("◉ Open another save file");
    private int baseBoxOccupied;
    private string loadedFileName = "SaveData.bin";
    private bool showingParty = true;
    private bool? wideMode;

    private readonly Label status = new() { FontSize = 14, TextColor = PokemonTheme.Cream };
    private readonly Label integrity = PokemonTheme.Hint("");
    private readonly Label previewInfo = PokemonTheme.Hint("");
    private readonly Label slotHeading = PokemonTheme.Heading("YOUR POKÉMON", 20);
    private readonly Picker boxPicker = new() { Title = "Choose PC box", IsEnabled = false, IsVisible = false };
    private readonly VerticalStackLayout slotContents = new() { Spacing = 12 };
    private readonly Grid boxSlotsHost = new();
    private readonly Border leftBoxEdge = MakeBoxEdge("‹");
    private readonly Border rightBoxEdge = MakeBoxEdge("›");
    private DateTime dragStartedUtc = DateTime.MinValue;
    private DateTime lastEdgeSwitchUtc = DateTime.MinValue;
    private readonly PokemonTouchMotion touchMotion = new();
    private DateTime ignoreCardTapUntilUtc = DateTime.MinValue;
#if ANDROID
    private readonly List<(WeakReference<Border> Card, PokemonSlot Slot)> androidTouchCards = new();
    private CancellationTokenSource? pendingAndroidHold;
    private bool menuOpenedForTouch;
    // MAUI starts native dragging on its long-press timeout even if the
    // finger has not moved. Keep the popup alive until actual drag motion.
    private bool stationaryHoldEnteredNativeDrag;
#endif
    // Long-press and native drag can occur in the same touch sequence.
    // The version counter invalidates any pending menu selection on drag.
    private int pokemonMenuVersion;
    private DateTime miniMenuSuppressedUntilUtc = DateTime.MinValue;
#if ANDROID
    // No Android PopupMenu: the non-modal palette stays in the page tree.
#endif
    private readonly Button partyButton = PokemonTheme.SecondaryButton("⚡ PARTY");
    private readonly Button boxesButton = PokemonTheme.SecondaryButton("▣ PC BOXES");
    private readonly Button bagButton = PokemonTheme.SecondaryButton("🎒  Bag editor");
    private readonly Button dexButton = PokemonTheme.SecondaryButton("📖  Pokédex editor ⚠");
    private readonly Button boxLayoutButton = PokemonTheme.SecondaryButton("▦  Box layout editor");
    private readonly Button discardAllButton = PokemonTheme.SecondaryButton("Discard previews");
    private readonly Button exportButton = PokemonTheme.PrimaryButton("↓ Export edited COPY");
    private readonly Button emulatorZipButton = PokemonTheme.SecondaryButton("📦 Export emulator ZIP · SaveData + Backup");
    private readonly Button manageButton = PokemonTheme.PrimaryButton("▣ Manage Pokémon • Drag / Long Press");
    private readonly Button trainerButton = PokemonTheme.SecondaryButton("☆ Trainer editor");
    private readonly Button healthScanButton = PokemonTheme.SecondaryButton("🔎 Pidgey · Pokémon Health Scan");
    private readonly SearchBar slotSearch = new() { Placeholder = "Search Pokémon or Pokédex number", IsVisible = false };
    // Search is a fixed floating action, outside scroll content. The same
    // SearchBar keeps existing filtering while scrolling or rotating the Fold6.
    private readonly Button searchToggleButton = new()
    {
        Text = "🔎", FontSize = 22, WidthRequest = 52, HeightRequest = 52,
        MinimumWidthRequest = 52, MinimumHeightRequest = 52,
        Padding = new Thickness(0), CornerRadius = 26,
        BackgroundColor = PokemonTheme.PanelColor,
        HorizontalOptions = LayoutOptions.End,
        VerticalOptions = LayoutOptions.Center,
        IsVisible = false,
    };
    private readonly Button sortToggleButton = new()
    {
        Text = "⇅", FontSize = 23, WidthRequest = 52, HeightRequest = 52,
        MinimumWidthRequest = 52, MinimumHeightRequest = 52,
        Padding = new Thickness(0), CornerRadius = 26,
        BackgroundColor = PokemonTheme.PanelColor,
        HorizontalOptions = LayoutOptions.End, IsVisible = false,
    };
    private readonly VerticalStackLayout sortOptions = new()
    {
        IsVisible = false, Spacing = 5, HorizontalOptions = LayoutOptions.End,
    };
    // Overlay is attached to the same permanent layout cell as PC storage,
    // not to the scrolling box or to any native Pokémon drag target.
    private readonly Grid floatingToolsHost = new()
    {
        IsVisible = false, InputTransparent = true, CascadeInputTransparent = false,
        HorizontalOptions = LayoutOptions.End, VerticalOptions = LayoutOptions.End,
        ZIndex = 7,
    };
    private readonly Button previousBox = PokemonTheme.SecondaryButton("‹");
    private readonly Button nextBox = PokemonTheme.SecondaryButton("›");
    // Both ScrollViews own their content for the entire page lifetime. We change
    // *only* the containing Grid's rows/columns when posture changes. This avoids
    // native view reparenting and the Automatic/Flex transition crash.
    private readonly Grid layoutGrid = new() { ColumnSpacing = 12, RowSpacing = 12, Padding = new Thickness(12) };
    private readonly ScrollView dashboardScroll = new();
    private readonly ScrollView storageScroll = new();
    // Dedicated Book-mode party panel stays attached to the root Grid; switching
    // postures never reparents native Android views across the hinge.
    private readonly ScrollView bookPartyScroll = new() { IsVisible = false };
    private readonly VerticalStackLayout bookPartyLayout = new() { Spacing = 12 };
    private readonly VerticalStackLayout bookPartyContents = new() { Spacing = 12 };
    private readonly Grid storageTabs = new() { ColumnSpacing = 8 };
    // WEEDLE_SINGLE_STICKY_STORAGE_CONTROLS: retain the full navigation card
    // for Book, Tabletop and flat landscape, but avoid duplicating it in phone.
    private Border? storageNavigationPanel;
    // WEEDLE_STICKY_TOOLBAR_POLISH_V1: keep a compact opaque toolbar and
    // matching spacer so the scroll viewport never resizes mid-gesture.
    private const double PhoneStickyBarHeight = 130;
    // WEEDLE_SMOOTH_SINGLE_SCROLL_STICKY: the trainer card and Pokemon list
    // share one phone-mode ScrollView. A lightweight placeholder reserves the
    // toolbar space while the real toolbar tracks scrolling through TranslationY.
    // No Grid row resizing during a scroll, so the Pokémon grid cannot jump.
    private Border? phoneTrainerMirror;
    private readonly Grid phoneStickySpacer = new()
    {
        HeightRequest = PhoneStickyBarHeight,
        MinimumHeightRequest = PhoneStickyBarHeight,
        IsVisible = false,
    };
    // Phone/flat-portrait only. This overlay covers the trainer summary as the
    // PC list scrolls, instead of reparenting ScrollViews across Fold6 postures.
    private readonly Grid phoneStickyHost = new()
    {
        IsVisible = false, BackgroundColor = PokemonTheme.PanelColor,
        Padding = new Thickness(8, 6),
        HeightRequest = PhoneStickyBarHeight,
        VerticalOptions = LayoutOptions.Start,
    };
    private readonly Button stickyParty = PokemonTheme.SecondaryButton("⚡ PARTY");
    private readonly Button stickyBoxes = PokemonTheme.SecondaryButton("▣ BOXES");
    private readonly Button stickyMultiple = PokemonTheme.SecondaryButton("☐ Select");
    private readonly Button stickyUndoTrash = PokemonTheme.SecondaryButton("↶ Undo");
    private readonly Border stickyTrashZone = new()
    {
        MinimumHeightRequest = 55,
        Stroke = new SolidColorBrush(PokemonTheme.Scarlet), StrokeThickness = 2,
        BackgroundColor = PokemonTheme.Inset,
        StrokeShape = new RoundRectangle { CornerRadius = new CornerRadius(12) },
        Content = new Label
        {
            Text = "🗑 Trash Can", FontSize = 13,
            FontAttributes = FontAttributes.Bold, TextColor = PokemonTheme.Cream,
            HorizontalTextAlignment = TextAlignment.Center,
            VerticalTextAlignment = TextAlignment.Center,
        },
    };

    private bool bookPartyModeActive;
    private int displayedBookPartyColumns;
    private bool bookPartyReflowQueued;
    private bool IsBookPartyMode => (activeLayout is "book" or "flex" or "side") && session is not null;
    private PokemonSlot? activeBookDrag;
    private PokemonSlot[] activeDraggedGroup = Array.Empty<PokemonSlot>();

    // Experimental Rattata Hinge Hold. No mutation happens when caught:
    // only the explicit destination tap calls MovePokemon in the RAM sandbox.
    private sealed record HingeCarry(
        PokemonPreviewSession Owner, PokemonSlot Source,
        ushort Species, byte Form, uint Pid, uint Ec);
    private HingeCarry? hingeCarry;
    private DateTime hingeHoverStartedUtc = DateTime.MinValue;
    private readonly Border hingeCatchZone = new()
    {
        IsVisible = false, InputTransparent = false,
        // Keep the generous 56dp drop hit area, but draw a quiet guide until
        // the 300ms dwell actually arms the magnet.
        WidthRequest = 56,
        BackgroundColor = Color.FromArgb("#3A1E4A60"),
        Stroke = new SolidColorBrush(Color.FromArgb("#7394C9D0")),
        StrokeThickness = 1,
        StrokeShape = new RoundRectangle { CornerRadius = new CornerRadius(14) },
        HorizontalOptions = LayoutOptions.Center,
        VerticalOptions = LayoutOptions.Fill,
        ZIndex = 12,
    };
    private readonly Grid hingeHeldHost = new()
    {
        IsVisible = false, InputTransparent = true, CascadeInputTransparent = false,
        HorizontalOptions = LayoutOptions.Start,
        VerticalOptions = LayoutOptions.End,
        ZIndex = 13,
    };
    private readonly Label hingeHeldLabel = new()
    {
        TextColor = PokemonTheme.Cream, FontSize = 13,
        VerticalTextAlignment = TextAlignment.Center,
        MaxLines = 2, LineBreakMode = LineBreakMode.TailTruncation,
    };
    private readonly Button hingeCancelButton = PokemonTheme.SecondaryButton("✕ Cancel");
    private readonly HashSet<PokemonSlot> selectedPokemon = new();
    private bool multiSelectEnabled;
    private readonly Button multipleButton = PokemonTheme.SecondaryButton("☑ Select Multiple");
    private readonly Button selectedMoveButton = PokemonTheme.SecondaryButton("↪ Move selected to PC Box");
    private readonly Button selectedDeleteButton = PokemonTheme.SecondaryButton("🗑 Delete selected");
    private readonly Label selectedCountLabel = PokemonTheme.Hint("");
    private readonly Button undoTrashButton = PokemonTheme.SecondaryButton("↶ Undo last change");
    private readonly Border trashDropZone = PokemonWorkspaceChrome.CreateTrashDropZone();
    private int displayedStorageColumns;
    private bool storageReflowQueued;
    private readonly Label layoutStatus = PokemonTheme.Hint("");
    private string? activeLayout;
    private double activePanelHeight;
    private double activeWindowWidth;
    private double? currentHingeAngle;
    private string? spanOrientation;
    private bool observingHinge;
    private readonly Grid startupOverlay = new() { BackgroundColor = PokemonTheme.Background, IsVisible = true };
    private bool splashDismissScheduled;
    private readonly VerticalStackLayout dashboard = new() { Spacing = 13 };
    private readonly VerticalStackLayout storage = new() { Spacing = 12 };
    private readonly Grid pageRoot = new() { RowSpacing = 0 };
    // Non-modal glass palette. Its transparent parent does NOT receive hits,
    // and CascadeInputTransparent=false allows buttons to receive clicks.
    // Android drag/drop targets, swipes, and ScrollViews remain interactive
    // everywhere outside the small palette card.
    private readonly Grid pokemonContextLayer = new()
    {
        IsVisible = false, InputTransparent = true, CascadeInputTransparent = false,
        HorizontalOptions = LayoutOptions.Fill, VerticalOptions = LayoutOptions.Fill,
        ZIndex = 8,
    };
    private readonly Border pokemonContextCard = PokemonWorkspaceChrome.CreateActionPalette();
    private readonly VerticalStackLayout pokemonContextItems = new() { Spacing = 2 };
    private TaskCompletionSource<string?>? pokemonContextCompletion;
    private readonly Grid drawerOverlay = new() { IsVisible = false };
    private readonly Button hamburgerButton = PokemonTheme.SecondaryButton("☰");
    private readonly Button openSaveButton = PokemonTheme.PrimaryButton("◉  Open save file");
    private readonly Button settingsButton = PokemonTheme.SecondaryButton("⚙ Settings");
    private readonly List<(Button Primary, Button Drawer)> mirroredActions = new();
    private Border? tabletToolsPanel;
    private Border? tabletSavePanel;

    private void ApplySaveBanner(SaveExportNaming.GameProfile profile)
    {
        var color = SpearowGameTheme.Banner(profile);
        activeProfileAccent = color;
        // One profile tint is used for the header, storage controls and
        // drag/drop affordances; loading a different save cannot leak red.
        stickyTrashZone.Stroke = new SolidColorBrush(color);
        trashDropZone.Stroke = new SolidColorBrush(color);
        exportButton.BackgroundColor = color;
        if (profileTopBar is not null) profileTopBar.BackgroundColor = color;
        hamburgerButton.BackgroundColor = color;
        profileCaption.Text = SpearowGameTheme.Caption(profile);
        retailButton.BackgroundColor = color;
        // Shared NavigationPage also owns the bars of pushed retail/editor pages.
        if (Application.Current?.MainPage is NavigationPage nav)
            nav.BarBackgroundColor = color;
        bool originalBrilliantDiamond = profile == SaveExportNaming.GameProfile.BrilliantDiamond;
        retailHome.IsVisible = originalBrilliantDiamond;
        layoutGrid.IsVisible = !originalBrilliantDiamond;
        retailOpenButton.BackgroundColor = color;
        retailOpenButton.TextColor = Colors.White;
        openSaveButton.BackgroundColor = color;
    }

    public MainPage()
    {
        Title = "PokeLab Mobile Reborn";
        // A pinned, in-page toolbar lets the portrait drawer open without
        // affecting the navigation bar on pushed editor pages.
        NavigationPage.SetHasNavigationBar(this, false);
        BackgroundColor = PokemonTheme.Background;
        status.Text = "Open a Luminescent Platinum 2.2F or original Brilliant Diamond save to begin.";
        partyButton.IsEnabled = boxesButton.IsEnabled = discardAllButton.IsEnabled = exportButton.IsEnabled = emulatorZipButton.IsEnabled = false;
        bagButton.IsEnabled = dexButton.IsEnabled = boxLayoutButton.IsEnabled = false;
        manageButton.IsEnabled = trainerButton.IsEnabled = healthScanButton.IsEnabled = false;

        // The Build Weedle banner lives in Settings > About PokeLab.
        openSaveButton.Clicked += async (_, _) => await OpenSave();
        dashboard.Children.Add(openSaveButton);
        retailButton.Clicked += async (_, _) =>
        {
            if (retailSave is null) return;
            try { await Navigation.PushAsync(new SpearowVanillaPage(retailSave, loadedFileName)); }
            catch (Exception ex) { await DisplayAlert("Could not open Brilliant Diamond browser", ex.Message, "OK"); }
        };
        // Retail editor button belongs on its dedicated landing page, not
        // in the Luminescent dashboard which must remain Raticate-compatible.

        var gameInfo = new VerticalStackLayout { Spacing = 7 };
        gameInfo.Children.Add(PokemonTheme.Eyebrow("Trainer card"));
        gameInfo.Children.Add(status);
        gameInfo.Children.Add(integrity);
        dashboard.Children.Add(PokemonTheme.Panel(gameInfo));

        partyButton.Clicked += (_, _) => { showingParty = true; RefreshSlots(); };
        boxesButton.Clicked += (_, _) => { showingParty = false; RefreshSlots(); };
        boxPicker.SelectedIndexChanged += (_, _) => { if (!showingParty || IsBookPartyMode) RefreshSlots(); };
        previousBox.Clicked += (_, _) => NavigateBoxBy(-1);
        nextBox.Clicked += (_, _) => NavigateBoxBy(1);
        // Keep gestures on the stable PC grid container, not reconstructed cards.
        // Vertical scrolling and native drag/drop remain independent.
        // The Android Activity observes horizontal motions on this PC area.
        // Nested MAUI SwipeGestureRecognizers were swallowed by the ScrollView
        // and card drag recognizers on the Fold6. Touch observation never
        // consumes input, so vertical scrolling and dragging remain intact.
        AttachEdgeBoxNavigation(leftBoxEdge, -1);
        AttachEdgeBoxNavigation(rightBoxEdge, 1);
        discardAllButton.Clicked += async (_, _) => await DiscardAllPreviews();
        exportButton.Clicked += async (_, _) => await ExportCopy();
        emulatorZipButton.Clicked += async (_, _) => await ExportEmulatorZip();
        slotSearch.TextChanged += (_, _) => RefreshSlots();
        SemanticProperties.SetDescription(sortToggleButton, "Sort the current PC box and save the order on export");
        sortToggleButton.Clicked += (_, _) =>
        {
            slotSearch.Unfocus();
            sortOptions.IsVisible = !sortOptions.IsVisible;
        };
        var floatingActions = new HorizontalStackLayout
        {
            Spacing = 7, HorizontalOptions = LayoutOptions.End,
        };
        floatingActions.Children.Add(sortToggleButton);
        floatingActions.Children.Add(searchToggleButton);
        foreach (var (mode, name) in new[]
        {
            (PokemonBoxSortOrder.Alphabetical, "A–Z (name)"),
            (PokemonBoxSortOrder.PokedexNumber, "Pokédex number"),
            (PokemonBoxSortOrder.RecentlyMet, "Recent (met date)"),
        })
        {
            var selectedMode = mode;
            string selectedName = name;
            var option = PokemonTheme.SecondaryButton(name);
            option.MinimumHeightRequest = 52;
            option.FontSize = 14;
            option.Clicked += async (_, _) => await SortCurrentBoxAsync(selectedMode, selectedName);
            sortOptions.Children.Add(option);
        }
        // Expanded controls grow UPWARDS from the bottom-right thumb buttons.
        // The permanent Pokémon card ScrollView stays underneath and scrolls
        // independently. Closed buttons occupy only two 52dp hit targets.
        var floatingContents = new VerticalStackLayout
        {
            Spacing = 6, HorizontalOptions = LayoutOptions.End,
        };
        floatingContents.Children.Add(sortOptions);
        floatingContents.Children.Add(slotSearch);
        floatingContents.Children.Add(floatingActions);
        floatingToolsHost.Children.Add(floatingContents);
        SemanticProperties.SetDescription(searchToggleButton, "Open Pokémon search");
        searchToggleButton.Clicked += (_, _) =>
        {
            if (session is null) return;
            if (!slotSearch.IsVisible)
            {
                sortOptions.IsVisible = false;
                slotSearch.IsVisible = true;
                searchToggleButton.Text = "✕";
                searchToggleButton.BackgroundColor = activeProfileAccent;
                SemanticProperties.SetDescription(searchToggleButton, "Close Pokémon search and clear the filter");
                Dispatcher.Dispatch(() => slotSearch.Focus());
            }
            else
            {
                slotSearch.Unfocus();
                slotSearch.IsVisible = false;
                searchToggleButton.Text = "🔎";
                searchToggleButton.BackgroundColor = PokemonTheme.PanelColor;
                SemanticProperties.SetDescription(searchToggleButton, "Open Pokémon search");
                // Closing a search restores all Pokémon, rather than leaving an
                // invisible filter active on the PC grid.
                slotSearch.Text = string.Empty;
            }
        };

        var tabs = storageTabs;
        tabs.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Star });
        tabs.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Star });
        Grid.SetColumn(boxesButton, 1);
        tabs.Children.Add(partyButton);
        tabs.Children.Add(boxesButton);
        var navigation = new VerticalStackLayout { Spacing = 9 };
        navigation.Children.Add(PokemonTheme.Eyebrow("Storage"));
        navigation.Children.Add(tabs);
        navigation.Children.Add(previewInfo);
        navigation.Children.Add(layoutStatus);
        multipleButton.MinimumHeightRequest = 58;
        multipleButton.Clicked += (_, _) => ToggleMultiSelection();
        selectedMoveButton.MinimumHeightRequest = 58;
        selectedMoveButton.Clicked += (_, _) =>
        {
            if (session is null || selectedPokemon.Count == 0 || boxPicker.SelectedIndex < 0) return;
            try
            {
                session.MovePokemonBatch(selectedPokemon, new PokemonSlot(false, boxPicker.SelectedIndex, 0));
                FinishBulkAction("Group moved to PC in RAM preview.");
            }
            catch (Exception ex) { layoutStatus.Text = "Group move refused: " + ex.Message; }
        };
        selectedDeleteButton.MinimumHeightRequest = 58;
        selectedDeleteButton.Clicked += async (_, _) => await DeleteSelectedPokemonFromTapAsync();
        undoTrashButton.MinimumHeightRequest = 58;
        undoTrashButton.Clicked += (_, _) => RestoreLastManagementAction();
        AttachTrashDropZone(trashDropZone);
        ConfigurePhoneStickyControls();
        navigation.Children.Add(multipleButton);
        navigation.Children.Add(selectedCountLabel);
        var bulkActionRow = new Grid { ColumnSpacing = 8 };
        bulkActionRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Star });
        bulkActionRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Star });
        Grid.SetColumn(selectedDeleteButton, 1);
        bulkActionRow.Children.Add(selectedMoveButton);
        bulkActionRow.Children.Add(selectedDeleteButton);
        navigation.Children.Add(bulkActionRow);
        navigation.Children.Add(trashDropZone);
        navigation.Children.Add(undoTrashButton);
        // Storage stays immediately above the party / box grid in both modes.
        storageNavigationPanel = PokemonTheme.Panel(navigation);
        storage.Children.Add(storageNavigationPanel);

        bagButton.IsEnabled = dexButton.IsEnabled = boxLayoutButton.IsEnabled = false;
        manageButton.IsEnabled = trainerButton.IsEnabled = healthScanButton.IsEnabled = false;
        bagButton.Clicked += async (_, _) =>
        {
            if (session is not null) await Navigation.PushAsync(new BagEditorPage(session));
        };
        dexButton.Clicked += async (_, _) => await OpenPokedexEditor();
        boxLayoutButton.Clicked += async (_, _) =>
        {
            if (session is not null) await Navigation.PushAsync(new BoxLayoutEditorPage(session));
        };
        manageButton.Text = "☑ Manage Pokémon · Select / Move / Copy";
        manageButton.Clicked += (_, _) =>
        {
            if (session is not null) ToggleMultiSelection();
        };
        trainerButton.Clicked += async (_, _) =>
        {
            if (session is not null) await Navigation.PushAsync(new TrainerEditorPage(session));
        };
        healthScanButton.Clicked += async (_, _) =>
        {
            if (session is not null) await Navigation.PushAsync(new PokemonHealthPage(session));
        };
        settingsButton.Clicked += async (_, _) => await Navigation.PushAsync(new SettingsPage(activeProfileAccent));
        tabletToolsPanel = PokemonTheme.Panel(new VerticalStackLayout
        {
            Spacing = 9,
            Children =
            {
                PokemonTheme.Eyebrow("PokéLab tools"),
                manageButton,
                trainerButton,
                healthScanButton,
                bagButton,
                dexButton,
                boxLayoutButton,
                settingsButton,
                PokemonTheme.Hint("All edits are RAM previews. Pokédex progress edits are experimental and may affect completion awards."),
            }
        });
        dashboard.Children.Add(tabletToolsPanel);

        var actions = new VerticalStackLayout { Spacing = 9 };
        actions.Children.Add(PokemonTheme.Eyebrow("Save workshop"));
        actions.Children.Add(exportButton);
        actions.Children.Add(emulatorZipButton);
        actions.Children.Add(discardAllButton);
        actions.Children.Add(PokemonTheme.Hint("Exports are always separate copies. Newly created Pokémon require at least one move. Keep your original SaveData.bin and Backup.bin."));
        tabletSavePanel = PokemonTheme.Panel(actions);
        dashboard.Children.Add(tabletSavePanel);

        var heading = new HorizontalStackLayout { Spacing = 9, MinimumHeightRequest = 52 };
        heading.Children.Add(new Label
        {
            Text = "▣", FontSize = 24, TextColor = PokemonTheme.Yellow,
            VerticalTextAlignment = TextAlignment.Center,
        });
        slotHeading.VerticalTextAlignment = TextAlignment.Center;
        heading.Children.Add(slotHeading);
        storage.Children.Add(heading);

        var boxesRow = new Grid { ColumnSpacing = 8, IsVisible = false };
        boxesRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(48) });
        boxesRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Star });
        boxesRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(48) });
        Grid.SetColumn(boxPicker, 1);
        Grid.SetColumn(nextBox, 2);
        boxesRow.Children.Add(previousBox);
        boxesRow.Children.Add(boxPicker);
        boxesRow.Children.Add(nextBox);
        boxNavigation = boxesRow;
        storage.Children.Add(boxNavigation);
        // Search belongs to floatingToolsHost, not the scrolling content.
        // Stable overlay rails provide left/right edge-hover box navigation
        // during an active native Pokémon drag. Invisible at all other times.
        boxSlotsHost.Children.Add(slotContents);
        boxSlotsHost.Children.Add(leftBoxEdge);
        boxSlotsHost.Children.Add(rightBoxEdge);
        storage.Children.Add(boxSlotsHost);

        // A phone-only trainer summary lives in the SAME scrollable content as
        // the Party/Box grid. Bind to the existing labels so edits, save loads
        // and exports update both summaries without duplicating state.
        var phoneTrainerBody = new VerticalStackLayout { Spacing = 7 };
        phoneTrainerBody.Children.Add(PokemonTheme.Eyebrow("Trainer card"));
        var phoneTrainerStatus = new Label { FontSize = 14, TextColor = PokemonTheme.Cream };
        phoneTrainerStatus.SetBinding(Label.TextProperty, new Binding(nameof(Label.Text), source: status));
        phoneTrainerBody.Children.Add(phoneTrainerStatus);
        var phoneTrainerIntegrity = PokemonTheme.Hint("");
        phoneTrainerIntegrity.SetBinding(Label.TextProperty, new Binding(nameof(Label.Text), source: integrity));
        phoneTrainerBody.Children.Add(phoneTrainerIntegrity);
        phoneTrainerMirror = PokemonTheme.Panel(phoneTrainerBody);
        phoneTrainerMirror.IsVisible = false;
        storage.Children.Insert(0, phoneTrainerMirror);
        storage.Children.Insert(1, phoneStickySpacer);
        phoneTrainerMirror.SizeChanged += (_, _) => UpdatePhoneStickyOverlay(storageScroll.ScrollY);

        // Book mode uses independent, touch-friendly party and box panes.
        // The hamburger drawer remains available to reach all tools and exports.
        var partyIntro = new VerticalStackLayout { Spacing = 8 };
        partyIntro.Children.Add(PokemonTheme.Eyebrow("BOOK MODE · PARTY"));
        partyIntro.Children.Add(PokemonTheme.Heading("YOUR PARTY", 20));
        partyIntro.Children.Add(PokemonTheme.Hint(
            "Tap ⋯ on a Pokémon for Edit, Send to, Copy or Select. " +
            "Hold and drag onto a slot to move/swap in RAM; Undo is available in Storage."));
        var changeSave = PokemonTheme.SecondaryButton("◉ Open another save");
        changeSave.MinimumHeightRequest = 56;
        changeSave.Clicked += async (_, _) => await OpenSave();
        partyIntro.Children.Add(changeSave);
        bookPartyLayout.Children.Add(PokemonTheme.Panel(partyIntro));
        bookPartyLayout.Children.Add(bookPartyContents);
        bookPartyScroll.Content = bookPartyLayout;
        bookPartyScroll.SizeChanged += (_, _) =>
        {
            if (!IsBookPartyMode || session is null || bookPartyScroll.Width <= 0 || bookPartyReflowQueued)
                return;
            int bookColumns = activeLayout == "flex" ? 6 : StorageColumnCount(bookPartyScroll.Width);
            if (bookColumns == displayedBookPartyColumns)
                return;
            bookPartyReflowQueued = true;
            Dispatcher.Dispatch(() =>
            {
                bookPartyReflowQueued = false;
                if (IsBookPartyMode && session is not null && bookPartyScroll.Width > 0 &&
                    (activeLayout == "flex" ? 6 : StorageColumnCount(bookPartyScroll.Width)) != displayedBookPartyColumns)
                    RefreshSlots();
            });
        };

        // Keep each panel attached to its own ScrollView, permanently.
        dashboardScroll.Content = dashboard;
        storageScroll.Content = storage;
        storageScroll.Scrolled += (_, e) => UpdatePhoneStickyOverlay(e.ScrollY);
        storageScroll.SizeChanged += (_, _) =>
        {
            // Rebuild slot cards only on a column breakpoint, not on every
            // intermediate frame of the Fold6's continuous hinge resizing.
            if (session is null || storageScroll.Width <= 0 || storageReflowQueued)
                return;
            if (StorageColumnCount(storageScroll.Width) == displayedStorageColumns)
                return;
            storageReflowQueued = true;
            Dispatcher.Dispatch(() =>
            {
                storageReflowQueued = false;
                if (session is not null && storageScroll.Width > 0 &&
                    StorageColumnCount(storageScroll.Width) != displayedStorageColumns)
                    RefreshSlots();
            });
        };
        layoutGrid.Children.Add(dashboardScroll);
        layoutGrid.Children.Add(storageScroll);
        layoutGrid.Children.Add(bookPartyScroll);
        // Draw after the permanent ScrollViews so the compact control strip
        // deliberately covers the trainer card, never the toolbar or drawer.
        layoutGrid.Children.Add(phoneStickyHost);
        // A floating toolbar stays visible while PC cards scroll underneath.
        // Only the circular buttons and expanded search/sort panel accept taps.
        layoutGrid.Children.Add(floatingToolsHost);
        ConfigureHingeHoldTargets();
        layoutGrid.Children.Add(hingeCatchZone);
        layoutGrid.Children.Add(hingeHeldHost);

        // Fixed title bar, scrollable content and an overlay drawer. The drawer
        // is not part of the scroll view, so it remains usable with long boxes.
        pageRoot.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        pageRoot.RowDefinitions.Add(new RowDefinition { Height = GridLength.Star });
        hamburgerButton.Clicked += (_, _) => OpenDrawer();
        var topBar = PokemonWorkspaceChrome.CreateHeader(hamburgerButton, profileCaption);
        profileTopBar = topBar;
        ApplySaveBanner(SaveExportNaming.GameProfile.Unknown);
        pageRoot.Children.Add(topBar);

        Grid.SetRow(layoutGrid, 1);
        pageRoot.Children.Add(layoutGrid);

        // Brilliant Diamond uses one honest, focused home screen: no inactive
        // Party/PC/Trash controls from the Luminescent-only storage editor.
        var retailLanding = new VerticalStackLayout
        {
            Spacing = 15,
            Padding = new Thickness(16, 18, 16, 30),
        };
        retailLanding.Children.Add(new Border
        {
            BackgroundColor = SpearowGameTheme.Banner(SaveExportNaming.GameProfile.BrilliantDiamond),
            StrokeThickness = 0,
            Padding = new Thickness(14),
            StrokeShape = new RoundRectangle { CornerRadius = new CornerRadius(18) },
            Content = new VerticalStackLayout
            {
                Spacing = 4,
                Children =
                {
                    new Label { Text = "ORIGINAL BRILLIANT DIAMOND", FontSize = 19,
                        FontAttributes = FontAttributes.Bold, TextColor = Colors.White },
                    new Label { Text = "FEAROW #022 · UNIFIED POKÉLAB STORAGE",
                        FontSize = 11, TextColor = Colors.White },
                },
            },
        });
        retailLanding.Children.Add(PokemonTheme.Panel(new VerticalStackLayout
        {
            Spacing = 9,
            Children =
            {
                PokemonTheme.Heading("Save recognised", 19),
                retailHomeSummary,
                retailHomeIntegrity,
            },
        }));
        retailButton.IsVisible = true;
        retailButton.MinimumHeightRequest = 72;
        retailLanding.Children.Add(retailButton);
        retailOpenButton.Clicked += async (_, _) => await OpenSave();
        retailOpenButton.MinimumHeightRequest = 60;
        retailLanding.Children.Add(retailOpenButton);
        retailLanding.Children.Add(PokemonTheme.Hint(
            "Brilliant Diamond and Luminescent Platinum now load in the same PokéLab application. " +
            "The original BD profile supports Party/PC, Mystery Gifts, Pokémon editing, trainer, Bag and Pokédex previews. " +
            "The original SaveData.bin and Backup.bin are never overwritten."));
        retailHome.Content = retailLanding;
        Grid.SetRow(retailHome, 1);
        pageRoot.Children.Add(retailHome);

        ConfigureDrawer();
        Grid.SetRowSpan(drawerOverlay, 2);
        pageRoot.Children.Add(drawerOverlay);

        // Unlike Android's native launch splash (which can vanish almost
        // instantly), this short in-app brand reveal is reliably visible.
        startupOverlay.Children.Add(new VerticalStackLayout
        {
            Spacing = 18,
            VerticalOptions = LayoutOptions.Center,
            HorizontalOptions = LayoutOptions.Fill,
            Padding = new Thickness(25),
            Children =
            {
                PokemonTheme.BrandLogo(110),
                new Label { Text = "POKELAB MOBILE REBORN", FontSize = 17,
                    FontAttributes = FontAttributes.Bold, TextColor = PokemonTheme.Cream,
                    HorizontalTextAlignment = TextAlignment.Center },
                new Label { Text = "Your Pokémon workshop", FontSize = 13,
                    TextColor = PokemonTheme.Muted,
                    HorizontalTextAlignment = TextAlignment.Center },
            },
        });
        var appSurface = new Grid();
        appSurface.Children.Add(pageRoot);
        // Unlike Android.Widget.PopupMenu, this stays inside the SAME window.
        // It cannot steal the whole touch stream from native drag/drop.
        pokemonContextCard.Content = pokemonContextItems;
        pokemonContextLayer.Children.Add(pokemonContextCard);
        appSurface.Children.Add(pokemonContextLayer);
        appSurface.Children.Add(startupOverlay);
        Content = appSurface;
        ApplyAdaptiveLayout();
        SizeChanged += (_, _) =>
        {
            if (Width > 0)
            {
                drawerOverlay.ColumnDefinitions[0].Width = new GridLength(Math.Min(318, Math.Max(120, Width - 42)));
                ApplyAdaptiveLayout();
            }
        };
    }

    private readonly Grid boxNavigation;

    private Button DrawerAction(string label, Button original, Func<Task> action)
    {
        var button = PokemonTheme.SecondaryButton(label);
        button.IsEnabled = original.IsEnabled;
        button.Clicked += async (_, _) =>
        {
            CloseDrawer();
            await action();
        };
        mirroredActions.Add((original, button));
        return button;
    }

    private void SyncDrawerActions()
    {
        foreach (var (original, drawer) in mirroredActions)
            drawer.IsEnabled = original.IsEnabled;
    }

    private void ConfigureDrawer()
    {
        var content = PokemonWorkspaceChrome.AttachDrawerShell(drawerOverlay, CloseDrawer);
        content.Children.Add(PokemonTheme.Eyebrow("PokéLab tools"));
        content.Children.Add(DrawerAction("▣ Manage Pokémon", manageButton, async () =>
        {
            if (session is not null) await Navigation.PushAsync(new PokemonManagementPage(session));
        }));
        content.Children.Add(DrawerAction("☆ Trainer editor", trainerButton, async () =>
        {
            if (session is not null) await Navigation.PushAsync(new TrainerEditorPage(session));
        }));
        content.Children.Add(DrawerAction("🎒 Bag editor", bagButton, async () =>
        {
            if (session is not null) await Navigation.PushAsync(new BagEditorPage(session));
        }));
        content.Children.Add(DrawerAction("📖 Pokédex editor ⚠", dexButton, OpenPokedexEditor));
        content.Children.Add(DrawerAction("▦ Box layout editor", boxLayoutButton, async () =>
        {
            if (session is not null) await Navigation.PushAsync(new BoxLayoutEditorPage(session));
        }));
        content.Children.Add(DrawerAction("🔎 Pokémon Health Scan", healthScanButton, async () =>
        {
            if (session is not null) await Navigation.PushAsync(new PokemonHealthPage(session));
        }));
        content.Children.Add(PokemonTheme.Eyebrow("Collection"));
        var collectionManager = PokemonTheme.SecondaryButton("🗂 PC Collection Manager");
        collectionManager.MinimumHeightRequest = 64;
        collectionManager.Clicked += async (_, _) =>
        {
            CloseDrawer();
            if (session is null) { await DisplayAlert("Open a save", "Load a Luminescent save first.", "OK"); return; }
            await Navigation.PushAsync(new PokemonCollectionPage(session));
        };
        content.Children.Add(collectionManager);
        content.Children.Add(PokemonTheme.Eyebrow("Mystery Gifts"));
        var giftBox = PokemonTheme.SecondaryButton("🎁 Mystery Gift Box");
        giftBox.Clicked += async (_, _) =>
        {
            CloseDrawer();
            await Navigation.PushAsync(new MysteryGiftGalleryPage(session));
        };
        content.Children.Add(giftBox);
        var giftWorkshop = PokemonTheme.SecondaryButton("🧰 Gift Workshop · Undo");
        giftWorkshop.MinimumHeightRequest = 64;
        giftWorkshop.Clicked += async (_, _) =>
        {
            CloseDrawer();
            await Navigation.PushAsync(new MysteryGiftWorkshopPage(session));
        };
        content.Children.Add(giftWorkshop);
        content.Children.Add(PokemonTheme.Eyebrow("Save workshop"));
        // Always offer file switching in the drawer, including after the big button disappears.
        var drawerOpenSave = PokemonTheme.SecondaryButton("◉  Open another save");
        drawerOpenSave.MinimumHeightRequest = 58;
        drawerOpenSave.Clicked += async (_, _) =>
        {
            CloseDrawer();
            await OpenSave();
        };
        content.Children.Add(drawerOpenSave);
        content.Children.Add(DrawerAction("↓ Export edited COPY", exportButton, ExportCopy));
        content.Children.Add(DrawerAction("📦 Export emulator ZIP", emulatorZipButton, ExportEmulatorZip));
        content.Children.Add(DrawerAction("Discard previews", discardAllButton, DiscardAllPreviews));
        content.Children.Add(PokemonTheme.Hint("Exports create separate files. Keep your original SaveData.bin and Backup.bin."));
        content.Children.Add(PokemonTheme.Eyebrow("Preferences"));
        var preferences = PokemonTheme.SecondaryButton("⚙ Settings");
        preferences.Clicked += async (_, _) =>
        {
            CloseDrawer();
            await Navigation.PushAsync(new SettingsPage(activeProfileAccent));
        };
        content.Children.Add(preferences);
        content.Children.Add(PokemonTheme.Hint("Only verified forms are offered for new selections; form safety checks always remain active."));

        SyncDrawerActions();
    }

    private void OpenDrawer()
    {
        CancelHingeCarry();
        HideHingeCatchZone();
        DismissPokemonMiniMenu(dragging: false);
        SyncDrawerActions();
        drawerOverlay.IsVisible = true;
    }

    private void CloseDrawer() => drawerOverlay.IsVisible = false;

    protected override bool OnBackButtonPressed()
    {
        if (hingeCarry is not null)
        {
            CancelHingeCarry();
            RefreshSlots();
            return true;
        }
        if (pokemonContextLayer.IsVisible)
        {
            DismissPokemonMiniMenu(dragging: false);
            return true;
        }
        if (drawerOverlay.IsVisible)
        {
            CloseDrawer();
            return true;
        }
        return base.OnBackButtonPressed();
    }

    private async Task OpenPokedexEditor()
    {
        if (session is null) return;
        bool accepted = await DisplayAlert("Pokédex progress warning",
            "PKLumiHex warns that changing seen/caught data can interfere with Luminescent Platinum Pokédex completion and digital certificates. " +
            "Only individual entries are available here, and edits stay in RAM until you export a new copy. Proceed?",
            "Open editor", "Cancel");
        if (accepted) await Navigation.PushAsync(new PokedexEditorPage(session));
    }

    private bool HingeHoldAvailable => PokemonHingeHoldPolicy.IsActive(
        PokelabPreferences.ExperimentalHingeHold, activeLayout, currentHingeAngle,
        session is not null, drawerOverlay.IsVisible, multiSelectEnabled);

    private void CancelHingeCarry()
    {
        hingeCarry = null;
        hingeHeldHost.IsVisible = false;
    }

    private void UpdateHingeCatchGeometry()
    {
        // Physical sensor is mandatory. Book has a vertical seam; tabletop
        // Flex has a horizontal seam. NEVER enable this on a flat screen,
        // phone/cover view or a generic (flat) side-by-side tablet layout.
        if (!HingeHoldAvailable)
        {
            CancelHingeCarry();
            hingeCatchZone.IsVisible = false;
            hingeHoverStartedUtc = DateTime.MinValue;
        }
        Grid.SetRow(hingeCatchZone, 0);
        Grid.SetColumn(hingeCatchZone, 0);
        Grid.SetRowSpan(hingeCatchZone, activeLayout == "flex" ? 2 : 1);
        Grid.SetColumnSpan(hingeCatchZone, activeLayout == "book" ? 2 : 1);
        if (activeLayout == "book")
        {
            hingeCatchZone.WidthRequest = 56;
            hingeCatchZone.HeightRequest = -1;
            hingeCatchZone.HorizontalOptions = LayoutOptions.Center;
            hingeCatchZone.VerticalOptions = LayoutOptions.Fill;
        }
        else if (activeLayout == "flex")
        {
            hingeCatchZone.WidthRequest = -1;
            hingeCatchZone.HeightRequest = 56;
            hingeCatchZone.HorizontalOptions = LayoutOptions.Fill;
            hingeCatchZone.VerticalOptions = LayoutOptions.Center;
        }
        // Keep the held Pokémon banner entirely within the PARTY pane.
        // In Book it lives in the left column; in Tabletop the upper row.
        // Crucially, the banner can no longer cover PC boxes, Search or Sort.
        Grid.SetRow(hingeHeldHost, 0);
        Grid.SetColumn(hingeHeldHost, 0);
        Grid.SetRowSpan(hingeHeldHost, 1);
        Grid.SetColumnSpan(hingeHeldHost, 1);
        hingeHeldHost.Margin = new Thickness(8, 0, 0, 12);
    }

    private bool CanCatchAtHinge() =>
        HingeHoldAvailable && activeBookDrag is not null &&
        activeDraggedGroup.Length == 1 && hingeCarry is null;

    private void HideHingeCatchZone()
    {
        hingeCatchZone.IsVisible = false;
        hingeHoverStartedUtc = DateTime.MinValue;
        hingeCatchZone.BackgroundColor = Color.FromArgb("#3A1E4A60");
        hingeCatchZone.Stroke = new SolidColorBrush(Color.FromArgb("#7394C9D0"));
        hingeCatchZone.StrokeThickness = 1;
    }

    private void ConfigureHingeHoldTargets()
    {
        hingeCatchZone.Content = new Label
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
            // Crossing this hinge strip is actual movement, not a stationary
            // long press. The existing menu may now safely close.
            if (CanCatchAtHinge())
            {
                CancelAndroidHold();
                if (stationaryHoldEnteredNativeDrag)
                    ConfirmActualPokemonDragMovement();
                else if (pokemonContextLayer.IsVisible)
                    DismissPokemonMiniMenu(dragging: true);
            }
#endif
            bool valid = CanCatchAtHinge();
            args.AcceptedOperation = valid
                ? Microsoft.Maui.Controls.DataPackageOperation.Copy
                : Microsoft.Maui.Controls.DataPackageOperation.None;
            if (!valid)
            {
                hingeHoverStartedUtc = DateTime.MinValue;
                return;
            }
            if (hingeHoverStartedUtc == DateTime.MinValue)
                hingeHoverStartedUtc = DateTime.UtcNow;
            bool armed = DateTime.UtcNow - hingeHoverStartedUtc >=
                PokemonHingeHoldPolicy.RequiredHover;
            hingeCatchZone.BackgroundColor = armed
                ? Color.FromArgb("#849B7428") : Color.FromArgb("#3A1E4A60");
            hingeCatchZone.Stroke = new SolidColorBrush(armed
                ? PokemonTheme.Yellow : Color.FromArgb("#7394C9D0"));
            hingeCatchZone.StrokeThickness = armed ? 2 : 1;
            if (hingeCatchZone.Content is Label label)
                label.Text = armed ? "🧲\nRELEASE" : "🧲\nHOLD";
        };
        catchDrop.DragLeave += (_, _) =>
        {
            hingeHoverStartedUtc = DateTime.MinValue;
            hingeCatchZone.BackgroundColor = Color.FromArgb("#3A1E4A60");
            hingeCatchZone.Stroke = new SolidColorBrush(Color.FromArgb("#7394C9D0"));
            hingeCatchZone.StrokeThickness = 1;
            if (hingeCatchZone.Content is Label label) label.Text = "🧲\nHOLD";
        };
        catchDrop.Drop += (_, _) =>
        {
            DateTime firstContact = hingeHoverStartedUtc;
            bool caught = CanCatchAtHinge() && PokemonHingeHoldPolicy.CanCatch(
                PokelabPreferences.ExperimentalHingeHold,
                activeLayout, currentHingeAngle, session is not null,
                drawerOverlay.IsVisible, multiSelectEnabled,
                activeDraggedGroup.Length,
                firstContact == DateTime.MinValue ? TimeSpan.Zero
                    : DateTime.UtcNow - firstContact);
            if (!caught)
            {
                HideHingeCatchZone();
                return;
            }
            var owner = session!;
            var source = activeDraggedGroup[0];
            var pokemon = owner.GetCurrent(source);
            if (pokemon.Species == 0) { HideHingeCatchZone(); return; }
            var carrying = new HingeCarry(owner, source,
                pokemon.Species, pokemon.Form, pokemon.PID, pokemon.EncryptionConstant);
            // Let native DragCompleted finish its UI teardown before redrawing
            // cards or showing an overlay. Nothing has moved yet.
            HideHingeCatchZone();
            Dispatcher.Dispatch(() =>
            {
                if (!ReferenceEquals(owner, session) || !HingeHoldAvailable) return;
                var now = owner.GetCurrent(source);
                if (!PokemonHingeHoldPolicy.MatchesSource(carrying.Species,
                        carrying.Form, carrying.Pid, carrying.Ec,
                        now.Species, now.Form, now.PID, now.EncryptionConstant))
                    return;
                hingeCarry = carrying;
                hingeHeldLabel.Text = $"🧲 {PokemonText.Name(now)} held\nTap a destination slot";
                hingeHeldHost.IsVisible = true;
                ignoreCardTapUntilUtc = DateTime.UtcNow.AddMilliseconds(280);
                RefreshSlots();
                layoutStatus.Text = $"🧲 Hinge Hold caught {PokemonText.Name(now)}. " +
                    "Tap a slot on the other panel, or Cancel.";
            });
        };
        hingeCatchZone.GestureRecognizers.Add(catchDrop);

        hingeCancelButton.MinimumHeightRequest = 52;
        hingeCancelButton.Clicked += (_, _) =>
        {
            CancelHingeCarry();
            RefreshSlots();
            layoutStatus.Text = "Hinge Hold cancelled. No Pokémon moved.";
        };
        var heldRow = new HorizontalStackLayout { Spacing = 9 };
        heldRow.Children.Add(hingeHeldLabel);
        heldRow.Children.Add(hingeCancelButton);
        var heldCard = PokemonTheme.Panel(
            heldRow, PokemonTheme.PanelColor, PokemonTheme.Yellow, 8);
        heldCard.WidthRequest = 250;
        hingeHeldHost.Children.Add(heldCard);
    }

    private async Task PlaceHingeHeldPokemonAsync(PokemonSlot destination)
    {
        var carried = hingeCarry;
        var owner = session;
        if (carried is null || owner is null || !ReferenceEquals(carried.Owner, owner))
        {
            CancelHingeCarry();
            return;
        }
        if (!HingeHoldAvailable || activeDraggedGroup.Length != 0)
        {
            CancelHingeCarry();
            RefreshSlots();
            return;
        }
        var sourcePk = owner.GetCurrent(carried.Source);
        if (!PokemonHingeHoldPolicy.MatchesSource(carried.Species,
                carried.Form, carried.Pid, carried.Ec,
                sourcePk.Species, sourcePk.Form,
                sourcePk.PID, sourcePk.EncryptionConstant))
        {
            CancelHingeCarry();
            RefreshSlots();
            await DisplayAlert("Hinge Hold ended",
                "The source Pokémon changed since it was held. Nothing was moved.", "OK");
            return;
        }
        if (carried.Source == destination) return;
        if (!CanDropPokemon(new[] { carried.Source }, destination))
        {
            await DisplayAlert("Cannot move here",
                "This destination is unavailable. Choose another empty slot or Cancel.", "OK");
            return;
        }

        var target = owner.GetCurrent(destination);
        if (target.Species != 0)
        {
            bool swap = await DisplayAlert("Swap Pokémon?",
                $"Swap {PokemonText.Name(sourcePk)} with {PokemonText.Name(target)} " +
                $"in {destination.Description}? You can Undo this move.",
                "Swap", "Cancel");
            if (!swap) return;
            // A modal confirmation can outlive a move, save switch or another
            // gesture. Never apply a stale source or changed destination.
            if (!ReferenceEquals(session, owner) || !ReferenceEquals(hingeCarry, carried) ||
                !HingeHoldAvailable || activeDraggedGroup.Length != 0)
                return;
            var now = owner.GetCurrent(carried.Source);
            var targetNow = owner.GetCurrent(destination);
            if (!PokemonHingeHoldPolicy.MatchesSource(carried.Species,
                    carried.Form, carried.Pid, carried.Ec,
                    now.Species, now.Form, now.PID, now.EncryptionConstant) ||
                !PokemonHingeHoldPolicy.MatchesSource(target.Species,
                    target.Form, target.PID, target.EncryptionConstant,
                    targetNow.Species, targetNow.Form,
                    targetNow.PID, targetNow.EncryptionConstant))
            {
                CancelHingeCarry();
                RefreshSlots();
                await DisplayAlert("Move cancelled",
                    "A Pokémon changed while confirming. No move was made.", "OK");
                return;
            }
        }
        try
        {
            owner.MovePokemon(carried.Source, destination);
            CancelHingeCarry();
            FinishBulkAction($"🧲 Hinge Hold moved {PokemonText.Name(sourcePk)} " +
                $"to {destination.Description} in RAM. Undo available.");
        }
        catch (Exception ex)
        {
            await DisplayAlert("Hinge Hold refused", ex.Message, "OK");
        }
    }

    private void ApplyAdaptiveLayout()
    {
        double width = Width > 0 ? Width : 400;
        double height = Height > 0 ? Height : 700;
        string preference = PokelabPreferences.FoldableLayout;
        bool halfOpen = currentHingeAngle is >= 25 and <= 150;
        // A valid flat/fully open hinge reading overrides a stale fold-region
        // hint. Only use spanning geometry when the angle is unavailable or
        // when the sensor confirms a partial fold.
        bool allowRegionHint = halfOpen || currentHingeAngle is null;

        // The hinge orientation follows the current screen orientation on a
        // book-style folding display: portrait -> left/right (book),
        // landscape -> top/bottom (tabletop). Manual preferences take priority.
        // Fold6: the same reported hinge angle has different UI meaning after
        // rotation. Decide top/bottom versus left/right from viewport geometry,
        // *not* the Foldable API's SpanMode names (which describe spanned regions).
        // Keep a distinct Book mode instead of reusing the flat tablet layout.
        bool landscape = width >= height;
        bool foldRegion = allowRegionHint && spanOrientation is not null;
        string layout = preference switch
        {
            "Single column" => "phone",
            "Side by side" => width >= 580 ? "side" : "phone",
            "Book (left/right)" => width >= 580 ? "book" : "phone",
            "Flex (top/bottom)" => height >= 400 ? "flex" : "phone",
            _ => (halfOpen || foldRegion)
                    ? (landscape ? "flex" : (width >= 600 ? "book" : "phone"))
                    : (landscape && width >= 620 ? "side" : "phone"),
        };
        // Apply at most once per mode/size-band change. MAUI may report many
        // SizeChanged callbacks while measuring a foldable layout.
        // Once a save is loaded, give the storage grid most of the phone display.
        // Keep a compact trainer summary visible above it, not an empty banner-sized row.
        // On an unopened app the old dashboard still offers Open save file.
        // After loading a save, phone mode uses one full-height storage scroller.
        // Keeping its viewport size fixed is critical for fluid scrolling.
        bool phoneWithSave = layout == "phone" && session is not null;
        double panelHeight = layout == "phone" && session is null
            ? Math.Clamp(height * .29, 190, 250) : 0;
        bool bookWithSave = (layout is "book" or "flex" or "side") && session is not null;
        if (layout == activeLayout && bookPartyModeActive == bookWithSave &&
            Math.Abs(width - activeWindowWidth) < 20 &&
            (layout != "phone" || Math.Abs(panelHeight - activePanelHeight) < 16))
        {
            UpdateHingeCatchGeometry();
            UpdateLayoutStatus(layout);
            return;
        }

        // A posture change moves the physical seam. Never leave a carried
        // Pokémon attached to an old orientation's touch targets.
        if (activeLayout != layout) CancelHingeCarry();
        HideHingeCatchZone();
        activeLayout = layout;
        bookPartyModeActive = bookWithSave;
        if (bookPartyLayout.Children.Count > 0 && bookPartyLayout.Children[0] is View partyIntroPanel)
            partyIntroPanel.IsVisible = layout == "book";
        dashboardScroll.IsVisible = !bookWithSave && !phoneWithSave;
        bookPartyScroll.IsVisible = bookWithSave;
        if (phoneTrainerMirror is not null) phoneTrainerMirror.IsVisible = phoneWithSave;
        phoneStickySpacer.IsVisible = phoneWithSave;
        storageTabs.IsVisible = !bookWithSave;
        // The full-size copy is only necessary on other layouts (or before a
        // save is loaded). Bulk operations and drop gestures remain available
        // through the compact phone strip and the management drawer.
        if (storageNavigationPanel is not null)
            storageNavigationPanel.IsVisible = layout != "phone" || session is null;
        activePanelHeight = panelHeight;
        activeWindowWidth = width;
        bool side = layout is "side" or "book";
        bool book = layout == "book";
        bool flex = layout == "flex";
        wideMode = side;
        hamburgerButton.IsVisible = true;
        // The hamburger drawer is the single home for advanced tools.
        if (tabletToolsPanel is not null) tabletToolsPanel.IsVisible = false;
        if (tabletSavePanel is not null) tabletSavePanel.IsVisible = false;
        if (side) CloseDrawer();

        layoutGrid.ColumnDefinitions.Clear();
        layoutGrid.RowDefinitions.Clear();
        if (side)
        {
            // Flat tablet: dashboard left, PC storage right.
            // Half-open Book: Party left and PC Box right, with the hinge gap.
            // Without a save, retain the dashboard on the left to allow opening one.
            // All ScrollViews stay attached to their parent across postures.
            layoutGrid.ColumnSpacing = book ? 20 : 12;
            layoutGrid.ColumnDefinitions.Add(new ColumnDefinition
            {
                Width = book ? GridLength.Star : new GridLength(Math.Clamp(width * .37, 230, 355))
            });
            layoutGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Star });
            layoutGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Star });
            Grid.SetColumn(dashboardScroll, 0); Grid.SetRow(dashboardScroll, 0);
            Grid.SetColumn(bookPartyScroll, 0); Grid.SetRow(bookPartyScroll, 0);
            Grid.SetColumn(storageScroll, 1); Grid.SetRow(storageScroll, 0);
            phoneStickyHost.IsVisible = false;
        }
        else
        {
            layoutGrid.ColumnSpacing = 12;
            layoutGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Star });
            if (phoneWithSave)
            {
                // One stable viewport. The trainer card and content scroll
                // underneath a translated, pinned toolbar. No resize-jank.
                layoutGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Star });
                layoutGrid.RowSpacing = 0;
            }
            else if (flex)
            {
                // Independent pane scrolling, with breathing room at the fold.
                layoutGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
                layoutGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
                layoutGrid.RowSpacing = 18;
            }
            else
            {
                // No save loaded: retain a dashboard with an Open save button.
                layoutGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(panelHeight) });
                layoutGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Star });
                layoutGrid.RowSpacing = 10;
            }
            Grid.SetColumn(dashboardScroll, 0); Grid.SetRow(dashboardScroll, 0);
            Grid.SetColumn(bookPartyScroll, 0); Grid.SetRow(bookPartyScroll, 0);
            Grid.SetColumn(storageScroll, 0); Grid.SetRow(storageScroll, phoneWithSave ? 0 : 1);
            // Tabletop uses independent panes, and never shows this overlay.
            Grid.SetColumn(phoneStickyHost, 0); Grid.SetRow(phoneStickyHost, 0);
            phoneStickyHost.IsVisible = phoneWithSave;
        }
        if (side) layoutGrid.RowSpacing = 0;
        Grid.SetColumn(floatingToolsHost, side ? 1 : 0);
        Grid.SetRow(floatingToolsHost, side ? 0 : phoneWithSave ? 0 : 1);
        // Keep Search and Sort visible at the bottom-right of whichever pane
        // contains PC cards. The top pinned Party/Trash/Undo controls are left
        // untouched; menus expand above these bottom controls, never below.
        floatingToolsHost.Margin = new Thickness(0, 0, 8, 14);
        double availableSearchWidth = side
            ? Math.Max(180, (width - (book ? 58 : 370)) - 30)
            : width - 46;
        slotSearch.WidthRequest = Math.Clamp(availableSearchWidth, 180, 330);
        sortOptions.WidthRequest = Math.Clamp(availableSearchWidth, 180, 250);
        sortOptions.IsVisible = false;
        UpdateHingeCatchGeometry();
        if (phoneWithSave) UpdatePhoneStickyOverlay(storageScroll.ScrollY);
        UpdateLayoutStatus(layout);
        if (session is not null) RefreshSlots();
    }

    private void UpdateLayoutStatus(string layout)
    {
        string posture = currentHingeAngle is double angle
            ? $" · hinge {angle:0}°" : " · no hinge-angle reading";
        string source = spanOrientation is null ? "" : $" · fold region {spanOrientation}";
        string name = layout switch
        {
            "side" => session is not null ? "Flat landscape · Party left / PC right" : "Flat landscape · open a save",
            "book" => session is not null
                ? "Book · Party left / PC Box right" : "Book · open a save to show Party + PC",
            "flex" => session is not null ? "Tabletop · Party above / PC below" : "Tabletop · open a save",
            _ => "Phone",
        };
        layoutStatus.Text = $"Layout: {name}{posture}{source}";
    }

    private void OnFoldInfoChanged(object? sender, PropertyChangedEventArgs e)
    {
        // WindowManager's spanning geometry is an additional posture signal
        // when the physical hinge-angle sensor is hidden by the manufacturer.
        MainThread.BeginInvokeOnMainThread(UpdateSpanMode);
    }

    private void UpdateSpanMode()
    {
        string? next = null;
        try
        {
            var info = DualScreenInfo.Current;
            if (info.SpanningBounds.Length >= 2)
            {
                string mode = info.SpanMode.ToString();
                if (mode is "Tall" or "Wide") next = mode;
            }
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"Foldable region unavailable: {ex.Message}");
        }
        if (next == spanOrientation) return;
        spanOrientation = next;
        ApplyAdaptiveLayout();
    }

    private void OnHingeAngleChanged(object? sender, HingeAngleChangedEventArgs e)
    {
        // Sensor events may arrive off the UI thread.
        MainThread.BeginInvokeOnMainThread(() => SetHingeAngle(e.HingeAngleInDegrees));
    }

    private void SetHingeAngle(double angle)
    {
        // Zero is the Foldable API's unsupported / unavailable fallback.
        // Ignore garbage readings and avoid relayout on tiny sensor movements.
        if (angle <= 0 || angle > 220 || double.IsNaN(angle))
        {
            if (currentHingeAngle is not null)
            {
                currentHingeAngle = null;
                ApplyAdaptiveLayout();
            }
            return;
        }
        if (currentHingeAngle is double old && Math.Abs(angle - old) < 4 &&
            (old is >= 25 and <= 150) == (angle is >= 25 and <= 150)) return;
        currentHingeAngle = angle;
        ApplyAdaptiveLayout();
    }

    private async Task RefreshHingeAngleAsync()
    {
        try
        {
            var angle = await DualScreenInfo.Current.GetHingeAngleAsync();
            MainThread.BeginInvokeOnMainThread(() => SetHingeAngle(angle));
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"Hinge sensor unavailable: {ex.Message}");
        }
    }

    // Rattata #019 changes spacing only, never the ScrollView ownership,
    // fold/hinge geometry, drag targets or pinned toolbar hit areas.
    private void ApplyInterfaceDensity()
    {
        bool compact = PokelabPreferences.InterfaceStyle == "Compact";
        storage.Spacing = compact ? 8 : 12;
        slotContents.Spacing = compact ? 8 : 12;
        bookPartyContents.Spacing = compact ? 8 : 12;
        bookPartyLayout.Spacing = compact ? 10 : 12;
        dashboard.Spacing = compact ? 10 : 13;
    }

    protected override void OnAppearing()
    {
        base.OnAppearing();
        ApplyInterfaceDensity();
#if ANDROID
        MainActivity.ObserveBrowserTouches(this);
#endif
        if (!observingHinge)
        {
            observingHinge = true;
            DualScreenInfo.Current.HingeAngleChanged += OnHingeAngleChanged;
            DualScreenInfo.Current.PropertyChanged += OnFoldInfoChanged;
        }
        UpdateSpanMode();
        _ = RefreshHingeAngleAsync();
        ApplyAdaptiveLayout();
        if (!splashDismissScheduled)
        {
            splashDismissScheduled = true;
            Dispatcher.DispatchDelayed(TimeSpan.FromMilliseconds(1500), () =>
            {
                startupOverlay.IsVisible = false;
                startupOverlay.Children.Clear();
            });
        }
        if (session is not null)
        {
            int previous = boxPicker.SelectedIndex;
            if (boxPicker.Items.Count == session.Save.BoxCount)
                for (int box = 0; box < session.Save.BoxCount; box++)
                    boxPicker.Items[box] = $"Box {box + 1} · {session.GetBoxName(box)}";
            boxPicker.SelectedIndex = previous;
            RefreshSlots();
        }
    }

    protected override void OnDisappearing()
    {
        CancelHingeCarry();
        HideHingeCatchZone();
        DismissPokemonMiniMenu(dragging: false);
#if ANDROID
        MainActivity.ObserveBrowserTouches(null);
        CancelAndroidHold();
        touchMotion.Reset();
#endif
        base.OnDisappearing();
        if (observingHinge)
        {
            DualScreenInfo.Current.HingeAngleChanged -= OnHingeAngleChanged;
            DualScreenInfo.Current.PropertyChanged -= OnFoldInfoChanged;
            observingHinge = false;
        }
    }

    private async Task OpenSave()
    {
        CancelHingeCarry();
        HideHingeCatchZone();
        // A save switch must not silently discard Pokémon, Bag or trainer drafts.
        if (session is { TotalDraftCount: > 0 } &&
            !await DisplayAlert("Unsaved preview changes",
                "Opening a different save will discard the current RAM previews. Export an edited COPY first if you want to keep them.",
                "Open another save", "Cancel"))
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
        if (picked is not null)
            await OpenPickedSaveAsync(picked);
    }

    // The native Brilliant Diamond workspace invokes this after the user has
    // already chosen a replacement file. The user never has to pass through
    // the redundant original-BD landing page just to open the file picker.
    internal Task<bool> OpenPickedSaveFromRetailAsync(FileResult picked) =>
        OpenPickedSaveAsync(picked);

    // Success is reported only after the target profile has been loaded.
    // The calling native page uses that result to remove itself without
    // ever revealing the obsolete "save recognised" landing screen.
    private async Task<bool> OpenPickedSaveAsync(FileResult picked)
    {
        try
        {
            await using var stream = await picked.OpenReadAsync();
            using var ms = new MemoryStream();
            await stream.CopyToAsync(ms);
            byte[] data = ms.ToArray();

            var loaded = SaveUtil.GetVariantSAV(data);
            // Spearow #021: original Brilliant Diamond gets a completely
            // separate reader/editor/export pipeline. No cross-format writes.
            if (loaded is SAV8BS vanilla && loaded is not SAV8BSLuminescent &&
                SaveExportNaming.ForParsedSave(vanilla) == SaveExportNaming.GameProfile.BrilliantDiamond)
            {
                if (!vanilla.ChecksumsValid)
                {
                    await DisplayAlert("Invalid original Brilliant Diamond checksum",
                        "Spearow requires a valid MD5. No editing was enabled.", "OK");
                    return false;
                }
                ClearSave();
                retailSave = vanilla;
                loadedFileName = picked.FileName;
                ApplySaveBanner(SaveExportNaming.GameProfile.BrilliantDiamond);
                status.Text = $"Game: {SaveExportNaming.DisplayName(SaveExportNaming.GameProfile.BrilliantDiamond)}\n" +
                              $"Loaded: {loadedFileName}\n" +
                              "Fearow #022: Brilliant Diamond recognised. Opening your Pokémon workspace.";
                integrity.Text = vanilla.Data.Length == SaveUtil.SIZE_G8BDSP_3
                    ? "Original BDSP MD5 passed. Exports are validated separate copies."
                    : "Original BDSP MD5 passed. This earlier save revision is read-only.";
                retailHomeSummary.Text = $"Pokémon Brilliant Diamond (original)\n" +
                                         $"Loaded: {loadedFileName}\n" +
                                         $"Save revision: {vanilla.SaveRevisionString.TrimStart('-')} · {data.Length:N0} bytes";
                retailHomeIntegrity.Text = integrity.Text + "\n" +
                    "The Pokédex picker follows original BDSP species restrictions. " +
                    "Native save validation does not guarantee full encounter legality.";
                ApplyAdaptiveLayout();
                // Same Open Save entry point for both game profiles. Keep the
                // separate native PB8 backend but immediately show the familiar
                // Pokémon workspace rather than requiring an extra browser tap.
                await Navigation.PushAsync(new SpearowVanillaPage(vanilla, loadedFileName));
                return true;
            }
            if (loaded is SAV8BS originalPearl && loaded is not SAV8BSLuminescent &&
                SaveExportNaming.ForParsedSave(originalPearl) == SaveExportNaming.GameProfile.ShiningPearl)
            {
                await DisplayAlert("Shining Pearl support is planned",
                    "Spearow #021 currently focuses on original Brilliant Diamond. Shining Pearl will be added after its separate format tests. No changes were made.", "OK");
                return false;
            }
            if (loaded is not SAV8BSLuminescent luminescent)
            {
                await DisplayAlert("Unsupported save",
                    $"Please choose a Luminescent Platinum 2.2F SaveData.bin.\n" +
                    $"Selected: {picked.FileName} ({data.Length:N0} bytes).", "OK");
                return false;
            }

            retailSave = null;
            ApplySaveBanner(SaveExportNaming.GameProfile.LuminescentPlatinum);
            session = new PokemonPreviewSession(luminescent);
            loadedFileName = picked.FileName;
            showingParty = PokelabPreferences.DefaultStorage == "Party";

            int occupied = 0;
            int firstOccupiedBox = -1;
            for (int box = 0; box < luminescent.BoxCount; box++)
            {
                for (int slot = 0; slot < luminescent.BoxSlotCount; slot++)
                {
                    if (luminescent.GetBoxSlotAtIndex(box, slot).Species == 0)
                        continue;
                    occupied++;
                    if (firstOccupiedBox < 0)
                        firstOccupiedBox = box;
                }
            }

            baseBoxOccupied = occupied;
            UpdateTrainerAndStorageStatus();
            integrity.Text = luminescent.ChecksumsValid
                ? "Original save MD5 passed. Export still requires validation and confirmation."
                : "⚠ Original MD5 mismatch. PKLumiHex can open the save, but exporting a repaired checksum is experimental. Keep your original and backup.";

            boxPicker.SelectedIndex = -1;
            boxPicker.Items.Clear();
            for (int box = 0; box < luminescent.BoxCount; box++)
                boxPicker.Items.Add($"Box {box + 1} · {session.GetBoxName(box)}");
            boxPicker.IsEnabled = luminescent.BoxCount > 0;
            if (luminescent.BoxCount > 0)
                boxPicker.SelectedIndex = firstOccupiedBox >= 0 ? firstOccupiedBox : 0;

            partyButton.IsEnabled = boxesButton.IsEnabled = true;
            bagButton.IsEnabled = dexButton.IsEnabled = boxLayoutButton.IsEnabled = true;
            manageButton.IsEnabled = trainerButton.IsEnabled = healthScanButton.IsEnabled = true;
            searchToggleButton.IsVisible = true;
            floatingToolsHost.IsVisible = true;
            sortOptions.IsVisible = false;
            slotSearch.IsVisible = false;
            slotSearch.Text = string.Empty;
            searchToggleButton.Text = "🔎";
            searchToggleButton.BackgroundColor = PokemonTheme.PanelColor;
            SemanticProperties.SetDescription(searchToggleButton, "Open Pokémon search");
            openSaveButton.IsVisible = false;
            ApplyAdaptiveLayout();
            RefreshSlots();
            return true;
        }
        catch (Exception ex)
        {
            // A failed file choice must not erase the previously loaded
            // profile, nor the native page's independent RAM previews.
            await DisplayAlert("Import failed", ex.Message, "OK");
            return false;
        }
    }

    private void UpdateTrainerAndStorageStatus()
    {
        if (session is null) return;
        int difference = 0;
        foreach (var location in session.DraftLocations.Where(x => !x.IsParty))
            difference += (session.GetCurrent(location).Species != 0 ? 1 : 0) -
                          (session.GetOriginal(location).Species != 0 ? 1 : 0);
        status.Text = $"Game: {SaveExportNaming.DisplayName(SaveExportNaming.ForParsedSave(session.Save))}\n" +
            $"Loaded: {loadedFileName}\nTrainer: {session.CurrentTrainer.Name}" +
            (session.HasTrainerDraft ? " (RAM preview)" : "") + "\n" +
            $"Party: {session.PartyCount}/6  •  Boxes: {session.Save.BoxCount}  •  Box Pokémon: {baseBoxOccupied + difference}";
    }

    private void RefreshSlots()
    {
        if (hingeCarry is { } held)
        {
            if (!HingeHoldAvailable || !ReferenceEquals(session, held.Owner))
                CancelHingeCarry();
            else
            {
                var now = held.Owner.GetCurrent(held.Source);
                if (!PokemonHingeHoldPolicy.MatchesSource(
                        held.Species, held.Form, held.Pid, held.Ec,
                        now.Species, now.Form, now.PID, now.EncryptionConstant))
                    CancelHingeCarry();
            }
        }
        DismissPokemonMiniMenu(dragging: false);
#if ANDROID
        CancelAndroidHold();
        androidTouchCards.Clear();
#endif
        SyncDrawerActions();
        slotContents.Children.Clear();
        bookPartyContents.Children.Clear();
        selectedPokemon.RemoveWhere(slot => session is null || session.GetCurrent(slot).Species == 0);
        multipleButton.Text = multiSelectEnabled ? "☑ Selecting • Done" : "☐ Select Multiple";
        selectedCountLabel.Text = multiSelectEnabled ? $"{selectedPokemon.Count} Pokémon selected · Tap cards to select" :
            "Drag a Pokémon to the Trash Can; Undo restores the last deletion.";
        selectedCountLabel.IsVisible = multiSelectEnabled;
        selectedMoveButton.IsVisible = selectedDeleteButton.IsVisible = multiSelectEnabled;
        undoTrashButton.IsVisible = session is not null && session.CanUndoManagement;
        selectedMoveButton.IsEnabled = selectedDeleteButton.IsEnabled = session is not null && selectedPokemon.Count != 0;
        undoTrashButton.IsEnabled = session is not null && session.CanUndoManagement;
        SyncPhoneStickyControls();
        floatingToolsHost.IsVisible = session is not null;
        searchToggleButton.IsVisible = session is not null;
        sortToggleButton.IsVisible = session is not null &&
            (!showingParty || IsBookPartyMode) && boxPicker.SelectedIndex >= 0;
        if (!sortToggleButton.IsVisible) sortOptions.IsVisible = false;
        if (session is null)
            return;
        try
        {
            UpdateTrainerAndStorageStatus();
            var sav = session.Save;
            bool bookDual = IsBookPartyMode;
            if (bookDual) showingParty = false; // Right pane ALWAYS shows PC slots.
            boxNavigation.IsVisible = !showingParty || bookDual;
            boxPicker.IsVisible = !showingParty || bookDual;
            previewInfo.Text = session.TotalDraftCount == 0
                ? "No unsaved previews"
                : $"✎ {session.DraftCount} Pokémon + {session.MetadataDraftCount} workbench edit(s)" +
                  (session.CanUndoManagement ? " • Undo available in Manager" : "");
            exportButton.IsEnabled = emulatorZipButton.IsEnabled = discardAllButton.IsEnabled = session.TotalDraftCount > 0;
            SyncDrawerActions();
            partyButton.Text = "⚡ PARTY";
            boxesButton.Text = "▣ BOXES";
            partyButton.BackgroundColor = showingParty ? activeProfileAccent : PokemonTheme.Inset;
            boxesButton.BackgroundColor = showingParty ? PokemonTheme.Inset : activeProfileAccent;
            if (bookDual)
            {
                if (activeLayout == "flex")
                    bookPartyContents.Children.Add(PokemonTheme.Heading("YOUR PARTY · DRAG & DROP", 17));
                ShowLocations(Enumerable.Range(0, 6)
                    .Select(i => new PokemonSlot(true, 0, i)),
                    bookPartyContents, bookPartyScroll.Width, true);
            }
            if (showingParty && !bookDual)
            {
                slotHeading.Text = "YOUR PARTY";
                ShowLocations(Enumerable.Range(0, Math.Clamp(session.PartyCount, 0, 6))
                    .Select(i => new PokemonSlot(true, 0, i)));
            }
            else
            {
                if (boxPicker.SelectedIndex < 0 || boxPicker.SelectedIndex >= sav.BoxCount)
                    return;
                int box = boxPicker.SelectedIndex;
                slotHeading.Text = $"PC BOX {box + 1}";
                previousBox.IsEnabled = box > 0;
                nextBox.IsEnabled = box + 1 < sav.BoxCount;
                ShowLocations(Enumerable.Range(0, sav.BoxSlotCount)
                    .Select(i => new PokemonSlot(false, box, i)));
            }
        }
        catch (Exception ex)
        {
            slotContents.Children.Clear();
            slotContents.Children.Add(PokemonTheme.Hint($"Could not display slots: {ex.Message}"));
        }
    }

    private static int StorageColumnCount(double paneWidth) => paneWidth switch
    {
        >= 940 => 5,
        >= 710 => 4,
        >= 510 => 3,
        >= 315 => 2,
        _ => 1,
    };

    private void ShowLocations(IEnumerable<PokemonSlot> locations,
        VerticalStackLayout? destination = null, double? measuredWidth = null, bool isPartyPane = false)
    {
        if (session is null)
            return;
        // Each Book half determines its own card count; both can scroll separately.
        var output = destination ?? slotContents;
        double width = Width > 0 ? Width : 400;
        double fallbackWidth = activeLayout switch
        {
            "side" => Math.Max(200, width - Math.Clamp(width * .37, 230, 355) - 40),
            "book" => Math.Max(190, (width - 58) / 2),
            _ => Math.Max(200, width - 34),
        };
        double paneWidth = measuredWidth is > 0 ? measuredWidth.Value :
            storageScroll.Width > 0 ? storageScroll.Width : fallbackWidth;
        int columns = isPartyPane && activeLayout == "flex" ? 6 : StorageColumnCount(paneWidth);
        if (isPartyPane) displayedBookPartyColumns = columns;
        else displayedStorageColumns = columns;
        bool compact = PokelabPreferences.CompactCards;
        // Book always exposes empty PC slots as drag/drop targets.
        bool showEmpty = PokelabPreferences.ShowEmptyBoxSlots || IsBookPartyMode;
        var grid = new Grid { ColumnSpacing = compact ? 6 : 9, RowSpacing = compact ? 6 : 9 };
        for (int c = 0; c < columns; c++)
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Star });

        // Book Party stays visible even when the user searches the PC Box.
        string filter = isPartyPane ? "" : slotSearch.Text?.Trim() ?? "";
        int visible = 0, occupied = 0, total = 0;
        foreach (var location in locations)
        {
            var pk = session.GetCurrent(location);
            bool hasPokemon = pk.Species != 0;
            total++;
            if (hasPokemon) occupied++;
            if (!location.IsParty && !hasPokemon && !showEmpty) continue;
            if (filter.Length != 0 && (!hasPokemon ||
                !(PokemonText.Name(pk).Contains(filter, StringComparison.OrdinalIgnoreCase) ||
                  pk.Species.ToString().Contains(filter, StringComparison.OrdinalIgnoreCase))))
                continue;

            int row = visible / columns;
            if (visible % columns == 0)
                grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            var body = new VerticalStackLayout { Spacing = compact ? 2 : 3, HorizontalOptions = LayoutOptions.Fill };
            if (hasPokemon)
                body.Children.Add(PokemonStorageCardContent.CreateOccupied(
                    pk, compact, session.HasDraft(location),
                    pk.Form == 0 ? null : LumiCompatibility.FormLabel(pk.Species, pk.Form)));
            else
            {
                var plusBadge = new Border
                {
                    WidthRequest = compact ? 42 : 52,
                    HeightRequest = compact ? 42 : 52,
                    Stroke = new SolidColorBrush(activeProfileAccent),
                    StrokeThickness = 2,
                    BackgroundColor = Color.FromArgb("#84445566"),
                    StrokeShape = new RoundRectangle { CornerRadius = new CornerRadius(14) },
                    HorizontalOptions = LayoutOptions.Center,
                    Content = new Label
                    {
                        Text = "+",
                        FontSize = compact ? 25 : 31,
                        FontAttributes = FontAttributes.Bold,
                        TextColor = PokemonTheme.Cream,
                        HorizontalTextAlignment = TextAlignment.Center,
                        VerticalTextAlignment = TextAlignment.Center,
                    }
                };
                body.Children.Add(plusBadge);
                body.Children.Add(new Label
                {
                    Text = "EMPTY SLOT",
                    TextColor = PokemonTheme.Cream,
                    FontSize = compact ? 11 : 12,
                    FontAttributes = FontAttributes.Bold,
                    HorizontalTextAlignment = TextAlignment.Center,
                });
                body.Children.Add(new Label
                {
                    Text = location.IsParty ? "DROP HERE" : "+ Add Pokémon",
                    TextColor = PokemonTheme.Cream,
                    FontSize = compact ? 12 : 14,
                    FontAttributes = FontAttributes.Bold,
                    HorizontalTextAlignment = TextAlignment.Center,
                });
                body.Children.Add(new Label
                {
                    Text = location.IsParty ? "Move from a PC box" :
                        compact ? $"Box slot {location.Slot + 1}" : "Create or import into this slot",
                    TextColor = PokemonTheme.Muted,
                    FontSize = 11,
                    HorizontalTextAlignment = TextAlignment.Center,
                    LineBreakMode = LineBreakMode.WordWrap,
                    MaxLines = 2,
                });
            }
            // Match Brilliant Diamond's visible glass-menu shortcut. Android
            // native DragStarting fires on LONG PRESS before finger motion:
            // the full card must remain a valid drag source. Using ⋯ for
            // actions keeps the OS drag and the glass menu independent.
            var cardBody = new Grid();
            cardBody.Children.Add(body);
            if (hasPokemon && !multiSelectEnabled)
            {
                var actions = PokemonTheme.SecondaryButton("⋯");
                actions.WidthRequest = 38;
                actions.HeightRequest = 34;
                actions.MinimumHeightRequest = 34;
                actions.FontSize = 17;
                actions.Padding = new Thickness(0);
                actions.HorizontalOptions = LayoutOptions.End;
                actions.VerticalOptions = LayoutOptions.Start;
                actions.Clicked += async (_, _) => await ShowPokemonMiniMenu(location, actions);
                cardBody.Children.Add(actions);
            }
            var card = PokemonTheme.Panel(cardBody,
                hasPokemon ? PokemonTheme.PanelColor : Color.FromArgb("#24203B"),
                selectedPokemon.Contains(location) ? PokemonTheme.Yellow :
                    hingeCarry?.Source == location ? PokemonTheme.Yellow :
                    hasPokemon && pk.IsShiny ? PokemonTheme.Yellow :
                    (hasPokemon ? PokemonTheme.BorderColor : activeProfileAccent),
                selectedPokemon.Contains(location) ? 4 : compact ? 6 : 8);
            if (selectedPokemon.Contains(location)) card.StrokeThickness = 3;
            card.MinimumHeightRequest = compact ? 115 : 145;
            if (hasPokemon)
                SemanticProperties.SetDescription(card,
                    $"{PokemonText.Name(pk)}{(pk.IsShiny ? ", shiny" : "")}{(session.HasDraft(location) ? ", draft" : "")}. Hold and drag to move; tap the three-dot button for glass actions.");
            // Allow the first available empty Party slot as a Hinge Hold tap
            // destination too. Normal empty-Party taps remain no-ops.
            if (hasPokemon || !location.IsParty || isPartyPane)
            {
                var tap = new TapGestureRecognizer();
                tap.Tapped += async (_, _) =>
                {
                    // A hold that opened the menu must never also open Edit
                    // when Android delivers the original finger-up event.
                    if (DateTime.UtcNow < ignoreCardTapUntilUtc) return;
                    if (hingeCarry is not null)
                    {
                        await PlaceHingeHeldPokemonAsync(location);
                        return;
                    }
                    if (multiSelectEnabled && hasPokemon)
                    {
                        if (!selectedPokemon.Add(location)) selectedPokemon.Remove(location);
                        RefreshSlots();
                    }
                    else if (!multiSelectEnabled)
                    {
                        if (hasPokemon) await OpenPokemon(location);
                        else if (!location.IsParty) await OpenEmptySlotPage(location);
                    }
                };
                card.GestureRecognizers.Add(tap);
            }
            // Drag/drop is supported in every storage view; Book and Tabletop
            // additionally expose Party and PC targets at the same time.
            AttachBookDragDrop(card, location, hasPokemon);
            if (hasPokemon) AttachPokemonLongPress(card, location);
            Grid.SetColumn(card, visible % columns);
            Grid.SetRow(card, row);
            grid.Children.Add(card);
            visible++;
        }
        var summary = PokemonTheme.Panel(new HorizontalStackLayout
        {
            Spacing = 8,
            Children =
            {
                PokemonTheme.Eyebrow($"{occupied} / {total} occupied"),
                PokemonTheme.Hint(filter.Length > 0 ? $" • {visible} matches" :
                    compact ? " • Tap to edit" : " • Tap a Pokémon to edit"),
            },
        }, PokemonTheme.Inset, PokemonTheme.BorderColor, compact ? 6 : 9);
        output.Children.Add(summary);
        if (visible == 0)
            output.Children.Add(PokemonTheme.Hint(
                isPartyPane ? "No Party Pokémon yet." :
                (!showingParty || IsBookPartyMode) && !showEmpty && filter.Length == 0
                    ? "No occupied Pokémon in this box. Enable empty PC slots in Settings to add new Pokémon."
                    : "No Pokémon matched your search."));
        else
            output.Children.Add(grid);
    }

    /// <summary>A full-height PC-box rail, only shown during a native Pokémon drag.</summary>
    private static Border MakeBoxEdge(string glyph) =>
        PokemonWorkspaceChrome.CreateBoxEdge(glyph);

    private bool CanBrowseBoxes => session is not null &&
        (!showingParty || IsBookPartyMode) && boxPicker.SelectedIndex >= 0;

    private void NavigateBoxBy(int direction, bool duringDrag = false)
    {
        if (!CanBrowseBoxes || (!duringDrag && activeDraggedGroup.Length != 0))
            return;
        if (direction is not (-1 or 1)) return;
        int next = boxPicker.SelectedIndex + direction;
        if (next < 0 || next >= boxPicker.Items.Count) return;
        boxPicker.SelectedIndex = next; // Existing change callback refreshes storage.
        layoutStatus.Text = duringDrag
            ? $"Box {next + 1} · release over a slot to move the Pokémon"
            : $"Box {next + 1} · swipe to switch boxes";
    }

    private void ShowBoxEdgeNavigation()
    {
        bool visible = CanBrowseBoxes && activeDraggedGroup.Length != 0;
        leftBoxEdge.IsVisible = visible && boxPicker.SelectedIndex > 0;
        rightBoxEdge.IsVisible = visible && boxPicker.SelectedIndex + 1 < boxPicker.Items.Count;
    }

    private void HideBoxEdgeNavigation()
    {
        leftBoxEdge.IsVisible = false;
        rightBoxEdge.IsVisible = false;
    }

    private void AttachEdgeBoxNavigation(Border zone, int direction)
    {
        var drop = new DropGestureRecognizer();
        drop.DragOver += (_, e) =>
        {
#if ANDROID
            // Reaching an edge means the finger actually travelled:
            // release the stationary hold popup before switching boxes.
            if (stationaryHoldEnteredNativeDrag)
                ConfirmActualPokemonDragMovement();
#endif
            if (activeDraggedGroup.Length == 0 || !CanBrowseBoxes)
            {
                e.AcceptedOperation = Microsoft.Maui.Controls.DataPackageOperation.None;
                return;
            }
            e.AcceptedOperation = Microsoft.Maui.Controls.DataPackageOperation.Copy;
            var now = DateTime.UtcNow;
            // Require a deliberate hover, valid neighbouring PC box and
            // cooldown before advancing. Pure policy is regression-tested.
            if (!BoxEdgeNavigationPolicy.CanSwitch(
                boxPicker.SelectedIndex, boxPicker.Items.Count, direction,
                now - dragStartedUtc, now - lastEdgeSwitchUtc))
                return;
            lastEdgeSwitchUtc = now;
            NavigateBoxBy(direction, duringDrag: true);
            ShowBoxEdgeNavigation();
        };
        // Edge areas are navigation only, NEVER Pokémon destinations.
        drop.Drop += (_, _) =>
        {
            if (activeDraggedGroup.Length != 0)
                layoutStatus.Text = "Box navigation only. Drop on an empty PC slot to move.";
        };
        zone.GestureRecognizers.Add(drop);
    }

#if ANDROID
    private void ConfirmActualPokemonDragMovement()
    {
        if (!menuOpenedForTouch && !stationaryHoldEnteredNativeDrag)
            return;
        stationaryHoldEnteredNativeDrag = false;
        menuOpenedForTouch = false;
        DismissPokemonMiniMenu(dragging: true);
        ShowBoxEdgeNavigation();
    }
#endif

    private void DismissPokemonMiniMenu(bool dragging)
    {
        pokemonMenuVersion++;
        if (dragging)
            miniMenuSuppressedUntilUtc = DateTime.UtcNow.AddMilliseconds(500);
        pokemonContextLayer.IsVisible = false;
        pokemonContextCard.IsVisible = false;
        var completion = pokemonContextCompletion;
        pokemonContextCompletion = null;
        completion?.TrySetResult(null);
    }

    private void CompletePokemonMenuAction(string action,
        TaskCompletionSource<string?> completion)
    {
        // Resolve the action WITHOUT incrementing pokemonMenuVersion.
        // This distinguishes a real user choice from drag/tap-away dismissal.
        if (!ReferenceEquals(pokemonContextCompletion, completion)) return;
        pokemonContextLayer.IsVisible = false;
        pokemonContextCard.IsVisible = false;
        pokemonContextCompletion = null;
        completion.TrySetResult(action);
    }

#if ANDROID
    private void CancelAndroidHold()
    {
        var pending = pendingAndroidHold;
        pendingAndroidHold = null;
        if (pending is null) return;
        pending.Cancel();
        pending.Dispose();
    }

    private static bool AndroidHitTest(Microsoft.Maui.Controls.View view, float rawX, float rawY)
    {
        if (view.Handler?.PlatformView is not Android.Views.View native ||
            !native.IsShown || native.Width <= 0 || native.Height <= 0)
            return false;
        var at = new int[2];
        native.GetLocationOnScreen(at);
        return rawX >= at[0] && rawX <= at[0] + native.Width &&
               rawY >= at[1] && rawY <= at[1] + native.Height;
    }

    /// <summary>
    /// See the raw gesture BEFORE Android's nested ScrollView/card recognisers.
    /// Never consume MotionEvent: regular taps, vertical scrolling and native
    /// drag/drop still go to their original target views unchanged.
    /// </summary>
    internal void ObserveAndroidTouch(Android.Views.MotionEvent touch)
    {
        if (touch.ActionMasked == Android.Views.MotionEventActions.Down)
        {
            // A new outside touch dismisses the palette without stealing the
            // tap from its underlying Pokémon/grid. Taps on palette actions
            // are handled by their own MAUI Buttons.
            if (pokemonContextLayer.IsVisible)
            {
                if (AndroidHitTest(pokemonContextCard, touch.RawX, touch.RawY))
                {
                    CancelAndroidHold();
                    touchMotion.Reset();
                    return;
                }
                DismissPokemonMiniMenu(dragging: false);
            }
            CancelAndroidHold();
            menuOpenedForTouch = false;
            bool eligibleBox = CanBrowseBoxes && !drawerOverlay.IsVisible &&
                AndroidHitTest(boxSlotsHost, touch.RawX, touch.RawY);
            touchMotion.Begin(touch.RawX, touch.RawY, touch.EventTime, eligibleBox);
            if (drawerOverlay.IsVisible || session is null) return;

            for (int i = androidTouchCards.Count - 1; i >= 0; i--)
            {
                var candidate = androidTouchCards[i];
                if (!candidate.Card.TryGetTarget(out var card) ||
                    !AndroidHitTest(card, touch.RawX, touch.RawY) ||
                    session.GetCurrent(candidate.Slot).Species == 0)
                    continue;
                // Native long-click owns drag/drop. The three-dot button
                // supplies glass actions without a competing 350ms popup.
                break;
            }
        }
        else if (touch.ActionMasked == Android.Views.MotionEventActions.Move)
        {
            if (!touchMotion.Pressed) return;
            float density = (float)Math.Max(1, Microsoft.Maui.Devices.DeviceDisplay.MainDisplayInfo.Density);
            bool previouslyMoved = touchMotion.MovedBeyondHold;
            if (touchMotion.Move(touch.RawX, touch.RawY, density) && !previouslyMoved)
            {
                CancelAndroidHold();
                if (menuOpenedForTouch)
                {
                    // Movement, not time held, owns this transition.
                    ConfirmActualPokemonDragMovement();
                }
            }
        }
        else if (touch.ActionMasked == Android.Views.MotionEventActions.Up)
        {
            float density = (float)Math.Max(1, Microsoft.Maui.Devices.DeviceDisplay.MainDisplayInfo.Density);
            int direction = touchMotion.Finish(touch.RawX, touch.RawY,
                touch.EventTime, density,
                activeDraggedGroup.Length != 0 || activeBookDrag is not null,
                menuOpenedForTouch);
            CancelAndroidHold();
            menuOpenedForTouch = false;
            if (direction != 0 && !drawerOverlay.IsVisible)
            {
                ignoreCardTapUntilUtc = DateTime.UtcNow.AddMilliseconds(250);
                NavigateBoxBy(direction);
            }
        }
        else if (touch.ActionMasked == Android.Views.MotionEventActions.Cancel ||
                 touch.ActionMasked == Android.Views.MotionEventActions.PointerDown)
        {
            CancelAndroidHold();
            touchMotion.Reset();
        }
    }

    private async Task OpenStationaryHoldAsync(PokemonSlot location, Border card,
        PokemonPreviewSession originatingSession, CancellationTokenSource hold)
    {
        try
        {
            // Before Android's built-in drag long-click fires, allow a truly
            // stationary touch to summon the launcher-style Pokémon menu.
            await Task.Delay(350, hold.Token);
            if (hold.IsCancellationRequested ||
                !ReferenceEquals(pendingAndroidHold, hold) ||
                !touchMotion.Pressed || touchMotion.MovedBeyondHold ||
                activeDraggedGroup.Length != 0 || drawerOverlay.IsVisible ||
                !ReferenceEquals(session, originatingSession) ||
                originatingSession.GetCurrent(location).Species == 0)
                return;

            menuOpenedForTouch = true;
            ignoreCardTapUntilUtc = DateTime.UtcNow.AddMilliseconds(950);
            await ShowPokemonMiniMenu(location, card);
        }
        catch (OperationCanceledException) { /* finger released or started moving */ }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine("Pokémon long-hold menu: " + ex.Message);
        }
    }
#endif

    private void AttachPokemonLongPress(Border card, PokemonSlot location)
    {
#if ANDROID
        // Activity.DispatchTouchEvent observes touches even when a nested
        // ScrollView/DragGestureRecognizer consumes them. Only weak card
        // references are kept; rebuilding the box releases old cards.
        androidTouchCards.Add((new WeakReference<Border>(card), location));
#endif
    }

    private Task<string?> GetPokemonActionAsync(
        Microsoft.Maui.Controls.View? anchor, string title, string[] choices)
    {
        // In-page translucent palette rather than Android's modal PopupMenu.
        // Only the small card receives pointer input: the rest of the screen
        // still delivers gestures to MAUI's native drag/drop targets.
        var completion = new TaskCompletionSource<string?>(
            TaskCreationOptions.RunContinuationsAsynchronously);
        pokemonContextCompletion = completion;
        PokemonWorkspaceChrome.PopulateActionPalette(pokemonContextItems,
            title, choices, selected =>
                CompletePokemonMenuAction(selected, completion));
        double viewWidth = pageRoot.Width > 0 ? pageRoot.Width : Math.Max(300, Width);
        double viewHeight = pageRoot.Height > 0 ? pageRoot.Height : Math.Max(500, Height);
        double popupWidth = Math.Min(264, Math.Max(190, viewWidth - 30));
        double popupHeight = 49 + choices.Length * 46 + 20;
        double x = 12, y = 92;
#if ANDROID
        if (anchor?.Handler?.PlatformView is Android.Views.View native &&
            pageRoot.Handler?.PlatformView is Android.Views.View window)
        {
            var cardPosition = new int[2];
            var rootPosition = new int[2];
            native.GetLocationOnScreen(cardPosition);
            window.GetLocationOnScreen(rootPosition);
            double density = Math.Max(1, Microsoft.Maui.Devices.DeviceDisplay.MainDisplayInfo.Density);
            double cardX = (cardPosition[0] - rootPosition[0]) / density;
            double cardY = (cardPosition[1] - rootPosition[1]) / density;
            double cardWidth = native.Width / density;

            // Avoid covering the selected Pokémon and the 38dp edge rails.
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
        pokemonContextCard.WidthRequest = popupWidth;
        pokemonContextCard.Margin = new Thickness(x, y, 0, 0);
        pokemonContextCard.IsVisible = true;
        pokemonContextLayer.IsVisible = true;
        return completion.Task;
    }

    private async Task ShowPokemonMiniMenu(PokemonSlot location,
        Microsoft.Maui.Controls.View? anchor = null)
    {
        var currentSession = session;
        if (currentSession is null || activeDraggedGroup.Length != 0 ||
            DateTime.UtcNow < miniMenuSuppressedUntilUtc) return;
        var pokemon = currentSession.GetCurrent(location);
        if (pokemon.Species == 0) return;
        DismissPokemonMiniMenu(dragging: false);
        int thisMenuVersion = pokemonMenuVersion;
        string name = PokemonText.Name(pokemon);
        var choices = new List<string>
        {
            "✎ Edit Pokémon",
            "📦 Send to…",
            "▣ Copy to…",
            "☑ Select Pokémon",
            "🗑 Delete Pokémon",
        };
        if (currentSession.CanUndoManagement)
            choices.Add("↶ Undo last move / copy / delete");
        string? action = await GetPokemonActionAsync(
            anchor, $"{name} · {location.Description}", choices.ToArray());
        if (thisMenuVersion != pokemonMenuVersion ||
            activeDraggedGroup.Length != 0 ||
            DateTime.UtcNow < miniMenuSuppressedUntilUtc ||
            !ReferenceEquals(currentSession, session) ||
            currentSession.GetCurrent(location).Species == 0) return;
        switch (action)
        {
            case "✎ Edit Pokémon":
                await OpenPokemon(location);
                break;
            case "📦 Send to…":
                await SendOrCopyFromMenu(currentSession, location, copy: false);
                break;
            case "▣ Copy to…":
                await SendOrCopyFromMenu(currentSession, location, copy: true);
                break;
            case "☑ Select Pokémon":
                multiSelectEnabled = true;
                selectedPokemon.Add(location);
                RefreshSlots();
                layoutStatus.Text = $"{selectedPokemon.Count} selected for RAM-only management.";
                break;
            case "🗑 Delete Pokémon":
                if (await DisplayAlert("Delete Pokémon?",
                    $"Delete {name} at {location.Description} in the RAM preview? " +
                    "You can undo this before export. The original save remains unchanged.",
                    "Delete in RAM", "Cancel"))
                {
                    try
                    {
                        currentSession.DeletePokemon(location);
                        FinishBulkAction($"{name} deleted in RAM. Undo available.");
                    }
                    catch (Exception ex) { await DisplayAlert("Deletion refused", ex.Message, "OK"); }
                }
                break;
            case "↶ Undo last move / copy / delete":
                if (currentSession.CanUndoManagement)
                {
                    currentSession.UndoManagement();
                    FinishBulkAction("Last management operation undone in RAM.");
                }
                break;
        }
    }

    private async Task SendOrCopyFromMenu(PokemonPreviewSession active,
        PokemonSlot location, bool copy)
    {
        var available = PokemonSendTo.Available(active, location, copy);
        if (available.Count == 0)
        {
            await DisplayAlert(copy ? "No free PC slots" : "No available destination",
                copy
                    ? "Copy requires a reviewed Pokémon form and an empty PC slot."
                    : "No eligible empty destination is available. A party must keep at least one Pokémon.",
                "OK");
            return;
        }

        string name = PokemonText.Name(active.GetCurrent(location));
        string? picked = await DisplayActionSheet(
            $"{(copy ? "Copy" : "Send")} {name} to…", "Cancel", null,
            available.Select(x => x.Label).ToArray());
        if (!ReferenceEquals(session, active)) return;
        var destination = available.FirstOrDefault(x => x.Label == picked);
        if (destination is null) return;
        if (active.GetCurrent(location).Species == 0 ||
            active.GetCurrent(destination.Slot).Species != 0)
        {
            await DisplayAlert("Destination unavailable",
                "This Pokémon or the free destination has changed. Select a destination again.", "OK");
            return;
        }

        bool approved = await DisplayAlert(copy ? "Copy Pokémon?" : "Send Pokémon?",
            $"{name}: {location.Description} → {destination.Slot.Description}.\n\n" +
            (copy
                ? "The copy keeps the same PID and encounter data. The original Pokémon stays in place."
                : "The Pokémon moves to the first available slot. No occupied Pokémon will be overwritten.") +
            "\n\nChanges stay in RAM until a separate save is exported.",
            copy ? "Copy in RAM" : "Send in RAM", "Cancel");
        if (!approved || !ReferenceEquals(session, active)) return;
        try
        {
            if (copy) active.ClonePokemon(location, destination.Slot);
            else active.MovePokemon(location, destination.Slot);
            FinishBulkAction($"{name} {(copy ? "copied" : "moved")} to {destination.Slot.Description} in RAM.");
            if (!destination.Slot.IsParty && !copy)
            {
                showingParty = false;
                boxPicker.SelectedIndex = destination.Slot.Box;
                RefreshSlots();
            }
        }
        catch (Exception ex)
        {
            await DisplayAlert(copy ? "Copy refused" : "Move refused", ex.Message, "OK");
        }
    }

    // This is an actual, undoable rearrangement of PC slots, not a display-only
    // view sort. The written SaveData.bin keeps this order after export and reload.
    private async Task SortCurrentBoxAsync(PokemonBoxSortOrder order, string description)
    {
        sortOptions.IsVisible = false;
        var active = session;
        int box = boxPicker.SelectedIndex;
        if (active is null || box < 0 || box >= active.Save.BoxCount ||
            (showingParty && !IsBookPartyMode) || activeDraggedGroup.Length != 0)
            return;

        bool approved = await DisplayAlert($"Sort PC Box {box + 1}?",
            $"Sort every Pokémon in PC Box {box + 1} by {description}, moving empty slots to the end? " +
            "This changes the actual slot order in the RAM preview, including Pokémon hidden by a search. " +
            "Your Party and other boxes stay unchanged. Undo is available, and the order is saved only when you export an edited COPY.",
            "Sort this box", "Cancel");
        if (!approved || !ReferenceEquals(session, active) ||
            boxPicker.SelectedIndex != box || activeDraggedGroup.Length != 0)
            return;
        try
        {
            CancelHingeCarry();
            int moved = active.SortBox(box, order);
            if (moved == 0)
            {
                await DisplayAlert("Already sorted",
                    $"PC Box {box + 1} is already in that order.", "OK");
                return;
            }
            // Selections are slot-based, so clear them before cards change
            // identity. Keep all previously edited Pokémon intact.
            slotSearch.Unfocus();
            slotSearch.IsVisible = false;
            slotSearch.Text = string.Empty;
            searchToggleButton.Text = "🔎";
            searchToggleButton.BackgroundColor = PokemonTheme.PanelColor;
            SemanticProperties.SetDescription(searchToggleButton, "Open Pokémon search");
            FinishBulkAction($"PC Box {box + 1} sorted by {description}. " +
                "Undo is available. Export edited COPY to save this order.");
        }
        catch (Exception ex)
        {
            await DisplayAlert("Sort stopped", ex.Message + "\nYour original save was not changed.", "OK");
        }
    }

    private void FinishBulkAction(string description)
    {
        CancelHingeCarry();
        HideHingeCatchZone();
        selectedPokemon.Clear();
        multiSelectEnabled = false;
        activeDraggedGroup = Array.Empty<PokemonSlot>();
        activeBookDrag = null;
        HideBoxEdgeNavigation();
        RefreshSlots();
        layoutStatus.Text = description;
    }

    private bool CanDropPokemon(PokemonSlot[] sources, PokemonSlot target)
    {
        if (session is null || sources.Length == 0 || sources.Length > session.Save.BoxSlotCount) return false;
        if (sources.Length > 1 || multiSelectEnabled)
        {
            if (sources.Any(s => session.GetCurrent(s).Species == 0)) return false;
            if (target.IsParty)
                return sources.All(s => !s.IsParty) && target.Slot == session.PartyCount &&
                    sources.Length + session.PartyCount <= 6;
            int free = Enumerable.Range(0, session.Save.BoxSlotCount)
                .Count(i =>
                {
                    var slot = new PokemonSlot(false, target.Box, i);
                    return sources.Contains(slot) || session.GetCurrent(slot).Species == 0;
                });
            return free >= sources.Length && session.PartyCount - sources.Count(s => s.IsParty) >= 1;
        }
        var source = sources[0];
        if (source == target || session.GetCurrent(source).Species == 0) return false;
        if (target.IsParty && session.GetCurrent(target).Species == 0 &&
            (target.Slot != session.PartyCount || session.PartyCount >= 6)) return false;
        if (source.IsParty && !target.IsParty && session.GetCurrent(target).Species == 0 &&
            session.PartyCount <= 1) return false;
        return true;
    }

    private bool CanDropInTrash(PokemonSlot[] sources) => session is not null &&
        sources.Length > 0 && sources.Length <= session.Save.BoxSlotCount &&
        sources.All(s => session.GetCurrent(s).Species != 0) &&
        session.PartyCount - sources.Count(s => s.IsParty) > 0;

    private void DeleteDraggedSelection(PokemonSlot[] sources)
    {
        if (session is null || !CanDropInTrash(sources))
        {
            layoutStatus.Text = "Trash Can refused: keep at least one Party Pokémon.";
            return;
        }
        try
        {
            session.DeletePokemonBatch(sources);
            int count = sources.Length;
            FinishBulkAction($"🗑 {count} Pokémon removed in RAM. Tap Undo deletion to restore.");
        }
        catch (Exception ex) { layoutStatus.Text = "Trash Can refused: " + ex.Message; }
    }

    // Pidgeot 18.0.1: Phone's sticky Trash Can used to accept DROP only.
    // Give the selected group an explicit, accessible TAP path too. The
    // existing drag-to-Trash interaction remains unchanged.
    private async Task DeleteSelectedPokemonFromTapAsync()
    {
        var activeSession = session;
        if (activeSession is null) return;
        var selected = selectedPokemon.ToArray();

        if (selected.Length == 0)
        {
            await DisplayAlert("Nothing selected",
                "Tap Select, choose the Pokémon you want to remove, then tap Trash Can. " +
                "You can still drag Pokémon onto the Trash Can.", "OK");
            return;
        }

        // Preserve selection if a previous box is no longer available, but
        // refuse to act on stale or unexpectedly empty slots.
        if (selected.Any(slot => activeSession.GetCurrent(slot).Species == 0))
        {
            await DisplayAlert("Selection changed",
                "A selected slot is now empty. Select Pokémon again before deleting.", "OK");
            return;
        }

        if (!CanDropInTrash(selected))
        {
            string message = selected.Count(slot => slot.IsParty) >= activeSession.PartyCount
                ? "Keep at least one Pokémon in your party. Deselect one party Pokémon, then try again."
                : "This selection cannot be deleted together. Choose up to one full PC box of occupied Pokémon.";
            await DisplayAlert("Group deletion refused", message, "OK");
            return;
        }

        bool approved = await DisplayAlert("Delete selected Pokémon?",
            $"Remove {selected.Length} selected Pokémon from the RAM preview? " +
            "The original save remains unchanged. Use Undo to restore this deletion.",
            "Delete in RAM", "Cancel");
        if (!approved || !ReferenceEquals(session, activeSession)) return;

        // Validate again after the asynchronous confirmation, since the
        // selected slots or active save could have changed in the meantime.
        if (selectedPokemon.Count != selected.Length ||
            selected.Any(slot => !selectedPokemon.Contains(slot)) ||
            !CanDropInTrash(selected))
        {
            await DisplayAlert("Selection changed",
                "The selection changed while confirming. No Pokémon were deleted.", "OK");
            return;
        }

        DeleteDraggedSelection(selected);
    }

    private void ToggleMultiSelection()
    {
        CancelHingeCarry();
        multiSelectEnabled = !multiSelectEnabled;
        selectedPokemon.Clear();
        RefreshSlots();
    }

    // All visible Undo controls must follow the same management history as
    // the Pokémon mini-menu. CanUndoTrash only covers batch Trash operations
    // and incorrectly left the toolbar disabled after moves/copies/deletes.
    private void RestoreLastManagementAction()
    {
        if (session is null || !session.CanUndoManagement) return;
        bool wasTrash = session.CanUndoTrash;
        CancelHingeCarry();
        session.UndoManagement();
        RefreshSlots();
        layoutStatus.Text = wasTrash
            ? "Trash Can deletion restored in RAM preview."
            : "Last move, copy or deletion undone in RAM preview.";
    }

    private void ConfigurePhoneStickyControls()
    {
        // Still touch-friendly: never shrink the main hit targets below 50 dp.
        stickyParty.MinimumHeightRequest = 50;
        stickyBoxes.MinimumHeightRequest = 50;
        stickyMultiple.MinimumHeightRequest = 52;
        stickyUndoTrash.MinimumHeightRequest = 52;
        stickyTrashZone.MinimumHeightRequest = 52;
        stickyMultiple.FontSize = stickyUndoTrash.FontSize = 13;
        stickyParty.Clicked += (_, _) => { showingParty = true; RefreshSlots(); };
        stickyBoxes.Clicked += (_, _) => { showingParty = false; RefreshSlots(); };
        stickyMultiple.Clicked += (_, _) => ToggleMultiSelection();
        stickyUndoTrash.Clicked += (_, _) => RestoreLastManagementAction();
        SemanticProperties.SetDescription(stickyTrashZone,
            "Trash Can. Tap to delete selected Pokémon with confirmation, or drop Pokémon here. Undo can restore deletion.");
        AttachTrashDropZone(stickyTrashZone);

        var tabs = PokemonWorkspaceChrome.CreateStorageTabs(stickyParty, stickyBoxes);

        var actions = new Grid { ColumnSpacing = 6 };
        actions.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Star });
        actions.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Star });
        actions.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Star });
        Grid.SetColumn(stickyTrashZone, 1);
        Grid.SetColumn(stickyUndoTrash, 2);
        actions.Children.Add(stickyMultiple);
        actions.Children.Add(stickyTrashZone);
        actions.Children.Add(stickyUndoTrash);
        var contents = new VerticalStackLayout { Spacing = 5 };
        contents.Children.Add(tabs);
        contents.Children.Add(actions);
        phoneStickyHost.Children.Add(contents);

        // An opaque lower lip masks rows sliding behind the pinned controls.
        // It travels WITH the existing overlay, never touches scroll offsets,
        // and is input-transparent so drag/drop hit testing remains unchanged.
        var lowerEdgeMask = new Grid
        {
            HeightRequest = 5,
            VerticalOptions = LayoutOptions.End,
            BackgroundColor = PokemonTheme.Background,
            InputTransparent = true,
        };
        lowerEdgeMask.Children.Add(new BoxView
        {
            BackgroundColor = PokemonTheme.BorderColor,
            HeightRequest = 1,
            VerticalOptions = LayoutOptions.Start,
            HorizontalOptions = LayoutOptions.Fill,
            InputTransparent = true,
        });
        phoneStickyHost.Children.Add(lowerEdgeMask);
        SyncPhoneStickyControls();
    }

    private void SyncPhoneStickyControls()
    {
        bool loaded = session is not null;
        stickyParty.IsEnabled = stickyBoxes.IsEnabled = stickyMultiple.IsEnabled = loaded;
        stickyUndoTrash.IsEnabled = loaded && session!.CanUndoManagement;
        stickyParty.BackgroundColor = showingParty ? activeProfileAccent : PokemonTheme.Inset;
        stickyBoxes.BackgroundColor = showingParty ? PokemonTheme.Inset : activeProfileAccent;
        stickyMultiple.Text = multiSelectEnabled ? $"☑ {selectedPokemon.Count} selected" : "☐ Select";
        if (stickyTrashZone.Content is Label trashLabel)
            trashLabel.Text = selectedPokemon.Count > 0
                ? $"🗑 Delete {selectedPokemon.Count}" : "🗑 Trash Can";
    }

    private void UpdatePhoneStickyOverlay(double scrollY)
    {
        // TRUE sticky behavior. The phone trainer and control placeholder
        // scroll as normal content; this overlay follows the placeholder up
        // until it reaches the top, where it remains pinned. Translation does
        // not change grid measurement, scrolling offset, or native view parents.
        if (activeLayout != "phone" || session is null || !phoneStickyHost.IsVisible)
            return;
        double trainerHeight = phoneTrainerMirror?.Height ?? 0;
        if (trainerHeight <= 0) return; // SizeChanged positions us after first layout.
        double desiredY = Math.Max(0, trainerHeight + storage.Spacing - Math.Max(0, scrollY));
        if (Math.Abs(phoneStickyHost.TranslationY - desiredY) > 0.5)
            phoneStickyHost.TranslationY = desiredY;
    }

    private void AttachTrashDropZone(Border zone)
    {
        var normalStroke = zone.Stroke;
        var drop = new DropGestureRecognizer();
        drop.DragOver += (_, args) =>
        {
#if ANDROID
            // The Trash zone is reached by movement, not a long hold.
            if (stationaryHoldEnteredNativeDrag)
                ConfirmActualPokemonDragMovement();
#endif
            bool valid = CanDropInTrash(activeDraggedGroup);
            args.AcceptedOperation = valid
                ? Microsoft.Maui.Controls.DataPackageOperation.Copy
                : Microsoft.Maui.Controls.DataPackageOperation.None;
            zone.Stroke = valid ? new SolidColorBrush(PokemonTheme.Yellow) : normalStroke;
        };
        drop.DragLeave += (_, _) => zone.Stroke = normalStroke;
        drop.Drop += (_, _) =>
        {
            zone.Stroke = normalStroke;
#if ANDROID
            // Guard against the native drag timeout generating a drop while
            // the hold menu is still visible and no actual move happened.
            if (stationaryHoldEnteredNativeDrag) return;
#endif
            if (CanDropInTrash(activeDraggedGroup)) DeleteDraggedSelection(activeDraggedGroup);
        };
        zone.GestureRecognizers.Add(drop);

        // A tap now removes the selected group only after confirmation.
        // Drag/drop remains attached separately for the existing gesture.
        var tap = new TapGestureRecognizer();
        tap.Tapped += async (_, _) => await DeleteSelectedPokemonFromTapAsync();
        zone.GestureRecognizers.Add(tap);
    }

    private void AttachBookDragDrop(Border card, PokemonSlot location, bool hasPokemon)
    {
        if (hasPokemon)
        {
            var drag = new DragGestureRecognizer();
            drag.DragStarting += (_, args) =>
            {
                if (session is null || session.GetCurrent(location).Species == 0 ||
                    hingeCarry is not null)
                {
                    args.Cancel = true;
                    return;
                }
#if ANDROID
                // A stationary Android long-click IS the native drag-start.
                // Cancelling it prevents the finger from ever dragging during
                // that touch, as seen in the user's Fearow QA8 test. Let MAUI
                // start the real drag; use the card's ⋯ control for actions.
                CancelAndroidHold();
                menuOpenedForTouch = false;
                stationaryHoldEnteredNativeDrag = false;
                DismissPokemonMiniMenu(dragging: true);
#else
                DismissPokemonMiniMenu(dragging: true);
#endif
                activeBookDrag = location;
                // Normal mode drags one Pokémon. Multi-select mode drags the
                // whole highlighted selection, with its count shown in the UI.
                activeDraggedGroup = multiSelectEnabled && selectedPokemon.Contains(location)
                    ? selectedPokemon.ToArray() : new[] { location };
                args.Data.Text = activeDraggedGroup.Length == 1
                    ? location.Description : $"{activeDraggedGroup.Length} Pokémon";
                dragStartedUtc = DateTime.UtcNow;
                lastEdgeSwitchUtc = DateTime.MinValue;
                // Keep the edge rails available from the first native drag
                // event so dragging straight from an outermost Pokémon to the
                // screen edge works, even when a hold menu is still open.
                ShowBoxEdgeNavigation();
                hingeHoverStartedUtc = DateTime.MinValue;
                hingeCatchZone.IsVisible = CanCatchAtHinge();
                card.Opacity = stationaryHoldEnteredNativeDrag ? 1 : 0.65;
            };
            drag.DropCompleted += (_, _) =>
            {
                activeBookDrag = null;
                activeDraggedGroup = Array.Empty<PokemonSlot>();
#if ANDROID
                stationaryHoldEnteredNativeDrag = false;
#endif
                HideHingeCatchZone();
                HideBoxEdgeNavigation();
                card.Opacity = 1;
            };
            card.GestureRecognizers.Add(drag);
        }
        var normalStroke = card.Stroke;
        var normalThickness = card.StrokeThickness;
        var drop = new DropGestureRecognizer();
        drop.DragOver += (_, args) =>
        {
#if ANDROID
            // Crossing into another slot demonstrates real dragging; dismiss
            // the menu then, not at the original stationary long press.
            if (stationaryHoldEnteredNativeDrag &&
                activeBookDrag is { } source && source != location)
                ConfirmActualPokemonDragMovement();
#endif
            bool valid = CanDropPokemon(activeDraggedGroup, location);
            args.AcceptedOperation = valid
                ? Microsoft.Maui.Controls.DataPackageOperation.Copy
                : Microsoft.Maui.Controls.DataPackageOperation.None;
            card.Stroke = valid ? new SolidColorBrush(PokemonTheme.Yellow) : normalStroke;
            card.StrokeThickness = valid ? 3 : normalThickness;
        };
        drop.DragLeave += (_, _) =>
        {
            card.Stroke = normalStroke;
            card.StrokeThickness = normalThickness;
        };
        drop.Drop += (_, _) =>
        {
            card.Stroke = normalStroke;
            card.StrokeThickness = normalThickness;
#if ANDROID
            // A release on the source while its long-hold menu is visible
            // must never move/swap/delete a Pokémon.
            if (stationaryHoldEnteredNativeDrag) return;
#endif
            var sources = activeDraggedGroup;
            if (!CanDropPokemon(sources, location)) return;
            try
            {
                if (sources.Length > 1 || multiSelectEnabled)
                    session!.MovePokemonBatch(sources, location);
                else
                    session!.MovePokemon(sources[0], location);
                FinishBulkAction($"Moved {sources.Length} Pokémon in RAM preview.");
            }
            catch (Exception ex) { layoutStatus.Text = "Move not possible: " + ex.Message; }
        };
        card.GestureRecognizers.Add(drop);
    }

    private async Task OpenEmptySlotPage(PokemonSlot location)
    {
        if (session is null || location.IsParty || session.GetCurrent(location).Species != 0)
            return;
        await Navigation.PushAsync(new EmptySlotPage(session, location));
    }

    private async Task AddPokemonToBox(PokemonSlot location)
    {
        if (session is null || location.IsParty || session.GetCurrent(location).Species != 0)
            return;

        bool confirmed = await DisplayAlert("Experimental Pokémon creation",
            "This creates an in-memory Pokémon for an empty PC slot. Its origin data and moves will not be guaranteed legal. " +
            "Export only a new copy and test safely, keeping your originals untouched.",
            "Choose species", "Cancel");
        if (!confirmed)
            return;

        var active = session;
        await Navigation.PushAsync(new SpeciesPickerPage(active.Save, async species =>
        {
            if (active.GetCurrent(location).Species != 0)
                throw new InvalidOperationException("This PC slot is no longer empty.");
            var pokemon = PokemonFactory.CreateBoxPokemon(active.Save, species);
            active.StoreDraft(location, pokemon);
            await Navigation.PopAsync();
            RefreshSlots();
            await Navigation.PushAsync(new PokemonDetailPage(active, location));
        }));
    }

    private async Task OpenPokemon(PokemonSlot location)
    {
        if (session is null)
            return;
        try
        {
            await Navigation.PushAsync(new PokemonDetailPage(session, location));
        }
        catch (Exception ex)
        {
            await DisplayAlert("Could not open Pokémon", ex.Message, "OK");
        }
    }

    private async Task DiscardAllPreviews()
    {
        if (session is null || session.TotalDraftCount == 0)
            return;
        if (!await DisplayAlert("Discard all previews?",
                $"Discard {session.TotalDraftCount} RAM-only preview changes? Your save file is unaffected.",
                "Discard", "Cancel"))
            return;
        CancelHingeCarry();
        session.DiscardAll();
        RefreshSlots();
    }

    private Task ExportEmulatorZip() => ExportCopy(forEmulatorZip: true);
    private Task ExportCopy() => ExportCopy(forEmulatorZip: false);

    private async Task ExportCopy(bool forEmulatorZip)
    {
        if (session is null || session.TotalDraftCount == 0)
            return;
        try
        {
            // Validation is completed BEFORE asking Android to create a document.
            var result = SaveExportService.BuildValidatedCopy(session);
            string checksumWarning = result.OriginalChecksumValid
                ? "The source MD5 was valid."
                : "WARNING: The original MD5 was INVALID. This copy has a recalculated MD5 that PKLumiHex accepts, but it has NOT been tested in-game.";
            int filledSlots = session.DraftLocations.Count(location =>
                session.GetOriginal(location).Species == 0 && session.GetCurrent(location).Species != 0);
            string dexWarning = session.DexDrafts.Count != 0
                ? $"HIGH RISK: {session.DexDrafts.Count} Pokédex entries were edited. PKLumiHex warns that Dex edits may break completion progress and digital certificates.\n\n"
                : "";
            string trainerWarning = session.HasTrainerDraft
                ? "TRAINER EDIT WARNING: Changing name / IDs can change apparent Pokémon ownership. Test carefully.\n\n"
                : "";
            string createdWarning = filledSlots > 0
                ? $"NOTE: {filledSlots} previously empty Pokémon slots are now occupied by transferred, cloned or created Pokémon. Verify changes in a spare game save.\n\n"
                : "";
            var compatibilityWarnings = session.DraftLocations
                .Select(location =>
                {
                    var pk = session.GetCurrent(location);
                    return LumiCompatibility.LegacyWarning(pk.Species, pk.Form);
                }).Where(x => x is not null).Distinct().ToArray();
            string compatibilityWarning = compatibilityWarnings.Length == 0
                ? ""
                : $"OLDER PKLUMIHEX COMPATIBILITY WARNINGS: {compatibilityWarnings.Length}.\n" +
                  string.Join("\n", compatibilityWarnings.Take(3)) +
                  "\nThis warning data is older than your 2.2F game.\n\n";
            bool confirmed = await DisplayAlert(forEmulatorZip
                    ? "Experimental emulator ZIP export" : "Experimental edited save export",
                $"{result.EditedSlots} edited Pokémon; {session.MetadataDraftCount} Bag / Box / Dex / Trainer edits.\n{checksumWarning}\n\n" + dexWarning + trainerWarning + createdWarning + compatibilityWarning +
                "This creates a separate file with a new name. Do NOT select or overwrite your original SaveData.bin or Backup.bin. " +
                "Keep backups and test only with a spare copy of your save.",
                "Export new copy", "Cancel");
            if (!confirmed)
                return;

            if (PokelabPreferences.ExportReminder &&
                !await DisplayAlert("Backup reminder",
                    "Keep your untouched SaveData.bin and Backup.bin safely backed up before exporting. Export writes a NEW file, not the original. Continue?",
                    "Choose export location", "Cancel"))
                return;

            // Archive copies get a game-specific suggested name. Never rename
            // the original SaveData.bin or infer game identity from its path.
            var profile = SaveExportNaming.ForParsedSave(session.Save);
            if (forEmulatorZip)
            {
                // Luminescent Platinum is a mod on top of Brilliant Diamond.
                // Preserve the extended save bytes, but use the base game's
                // title ID as the FIRST ZIP folder for emulator import.
                const string brilliantMode = "Brilliant Diamond / Luminescent Platinum";
                const string shiningMode = "Shining Pearl";
                const string flatMode = "Flat archive (manual extraction only)";
                string? zipMode = await DisplayActionSheet(
                    "Choose emulator ZIP layout", "Cancel", null,
                    brilliantMode, shiningMode, flatMode);
                string? selectedTitleId = zipMode switch
                {
                    brilliantMode => PidgeottoEmulatorZip.BrilliantDiamondTitleId,
                    shiningMode => PidgeottoEmulatorZip.ShiningPearlTitleId,
                    flatMode => null,
                    _ => null,
                };
                if (zipMode is not (brilliantMode or shiningMode or flatMode)) return;
                string zipLayoutDescription = selectedTitleId is null
                    ? "SaveData.bin and Backup.bin at the ZIP root for manual extraction only."
                    : $"The ZIP contains {selectedTitleId}/SaveData.bin and {selectedTitleId}/Backup.bin " +
                      "for Eden/Yuzu-style save import. The modded save bytes are preserved.";

                if (!await DisplayAlert("Choose matching Backup.bin",
                    $"Game: {SaveExportNaming.DisplayName(profile)}\n\n" +
                    "Select the Backup.bin file belonging to the SAME emulator save " +
                    "as your loaded SaveData.bin. PokéLab will add your VALIDATED " +
                    "edited SaveData.bin and the unchanged backup. " +
                    zipLayoutDescription + "\n\n" +
                    "It cannot automatically verify that the backup belongs to this save. " +
                    "Import only into a disposable emulator game save first. " +
                    "Keep the original SaveData.bin and Backup.bin intact.",
                    "Choose Backup.bin", "Cancel"))
                    return;

                var backupFile = await FilePicker.Default.PickAsync(new PickOptions
                {
                    PickerTitle = "Choose Backup.bin from this game's save folder",
                });
                if (backupFile is null) return;
                PidgeottoEmulatorZip.ValidateBackupName(backupFile.FileName);

                await using var backupInput = await backupFile.OpenReadAsync();
                if (backupInput.CanSeek && backupInput.Length > PidgeottoEmulatorZip.MaxBackupBytes)
                    throw new InvalidDataException("Backup.bin is larger than the 32 MiB safety limit.");
                using var backupOutput = new MemoryStream();
                await backupInput.CopyToAsync(backupOutput);
                byte[] backupBytes = backupOutput.ToArray();
                byte[] zipBytes = selectedTitleId is null
                    ? PidgeottoEmulatorZip.Build(result.Bytes, backupBytes)
                    : PidgeottoEmulatorZip.BuildTitleIdImport(result.Bytes, backupBytes, selectedTitleId);
                string zipName = PidgeottoEmulatorZip.SuggestedFilename(profile, DateTime.Now);
                bool zipSaved = await AndroidSaveExporter.SaveCopyAsync(zipBytes, zipName, "application/zip");
                if (zipSaved)
                    await DisplayAlert("Emulator ZIP exported",
                        "ZIP created, validated and saved byte-for-byte. " +
                        zipLayoutDescription + "\n\n" +
                        "Import title-ID ZIPs via the emulator save-import function, " +
                        "or manually extract flat ZIPs, using a disposable " +
                        "game save first. ZIP integrity does not guarantee in-game compatibility.",
                        "OK");
                return;
            }
            string name = SaveExportNaming.SuggestedFilename(profile, DateTime.Now);
            string suggestedFolder = SaveExportNaming.SuggestedFolder(profile);
            if (!await DisplayAlert("Choose a save-copy folder",
                $"Game: {SaveExportNaming.DisplayName(profile)}\n" +
                $"Suggested folder: {suggestedFolder}\n" +
                $"Suggested filename: {name}\n\n" +
                "Android's document picker lets you choose the destination folder. " +
                "PokéLab will not move, rename or overwrite the original SaveData.bin. " +
                "To use the copy in your emulator, you may need to rename it to " +
                "SaveData.bin inside the correct game's save folder.",
                "Choose where to save", "Cancel"))
                return;
            bool saved = await AndroidSaveExporter.SaveCopyAsync(result.Bytes, name);
            if (saved)
                await DisplayAlert("New save copy exported",
                    "The new document was written and read back byte-for-byte. PKLumiHex reloaded it with a valid MD5. " +
                    "This is not a guarantee that the game will accept it. Keep the originals untouched.", "OK");
        }
        catch (Exception ex)
        {
            await DisplayAlert("Export stopped", ex.Message + "\n\nDo not use an unverified output file.", "OK");
        }
    }

    private void ClearSave()
    {
        CancelHingeCarry();
        HideHingeCatchZone();
        DismissPokemonMiniMenu(dragging: false);
        session = null;
        retailSave = null;
        retailHomeSummary.Text = retailHomeIntegrity.Text = string.Empty;
        ApplySaveBanner(SaveExportNaming.GameProfile.Unknown);
        openSaveButton.IsVisible = true;
        status.Text = "Open a Luminescent Platinum 2.2F or original Brilliant Diamond SaveData.bin to begin.";
        integrity.Text = previewInfo.Text = slotHeading.Text = string.Empty;
        boxPicker.SelectedIndex = -1;
        boxPicker.Items.Clear();
        boxPicker.IsEnabled = boxPicker.IsVisible = boxNavigation.IsVisible = false;
        partyButton.IsEnabled = boxesButton.IsEnabled = discardAllButton.IsEnabled = exportButton.IsEnabled = emulatorZipButton.IsEnabled = false;
        bagButton.IsEnabled = dexButton.IsEnabled = boxLayoutButton.IsEnabled = false;
        manageButton.IsEnabled = trainerButton.IsEnabled = healthScanButton.IsEnabled = false;
        slotSearch.Unfocus();
        slotSearch.IsVisible = false;
        slotSearch.Text = string.Empty;
        searchToggleButton.IsVisible = false;
        sortToggleButton.IsVisible = false;
        sortOptions.IsVisible = false;
        floatingToolsHost.IsVisible = false;
        searchToggleButton.Text = "🔎";
        searchToggleButton.BackgroundColor = PokemonTheme.PanelColor;
        slotContents.Children.Clear();
        bookPartyContents.Children.Clear();
        activeBookDrag = null;
        activeDraggedGroup = Array.Empty<PokemonSlot>();
#if ANDROID
        stationaryHoldEnteredNativeDrag = false;
#endif
        selectedPokemon.Clear();
        multiSelectEnabled = false;
        ApplyAdaptiveLayout();
        SyncDrawerActions();
    }
}
