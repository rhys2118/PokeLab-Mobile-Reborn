using System.Collections.ObjectModel;
using Microsoft.Maui.ApplicationModel;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Controls.Foldable;
using PKHeX.Core;

namespace PKHeX.Mobile.Reborn;

/// <summary>
/// Read-only gallery of the PKHeX.Core bundled event templates. This does not
/// access a save file and deliberately does not redeem/convert event data.
/// </summary>
public sealed class MysteryGiftGalleryPage : ContentPage
{
    private const int PageSize = 30; // Build 12.4.3: smaller virtualized batches
    private readonly SearchBar search = new() { Placeholder = "Search event, species, game or card ID" };
    private readonly Picker generationPicker = new() { Title = "Generation" };
    private readonly Picker typePicker = new() { Title = "Gift type" };
    private readonly Picker shinyPicker = new() { Title = "Shiny status" };
    private readonly Label countLabel = PokemonTheme.Hint("Loading bundled event cards…");
    private readonly CollectionView results;
    private readonly Button showMore = PokemonTheme.SecondaryButton("Show more gifts");
    private readonly List<MysteryGift> allGifts = [];
    private int limit = PageSize;
    private MysteryGift[] filteredGifts = [];
    private readonly ObservableCollection<GiftRow> visibleRows = [];
    private readonly Dictionary<MysteryGift, GiftRow> rowCache = new();
    private CancellationTokenSource? searchDebounce;
    private readonly ContentView firstPane = new();
    private readonly ContentView secondPane = new();
    private readonly ContentView flatPane = new() { IsVisible = false };
    private View? galleryContent;
    private View? previewContent;
    private MysteryGiftLayoutMode? activeLayout;
    private int galleryColumns = 1;
    private int filterColumns = 2;
    private bool initialized;
    private bool loading;
    private readonly TwoPaneView foldView;
    private readonly MysteryGiftFoldCoordinator foldCoordinator;
    private readonly Button filterToggle = PokemonTheme.SecondaryButton("Show filters");
    private readonly Label previewTitle = PokemonTheme.Heading("Select a gift", 20);
    private readonly Label previewMeta = PokemonTheme.Hint("Choose an event card on the other side to inspect it here.");
    private readonly Label previewDescription = PokemonTheme.Hint("No changes to your save. Gifts cannot be redeemed in this release.");
    private readonly Image previewSprite = new() { HeightRequest = 96, WidthRequest = 96, Aspect = Aspect.AspectFit, IsVisible = false };
    private readonly Label previewArtNote = PokemonTheme.Hint("");
    private readonly Button openFullDetails = PokemonTheme.SecondaryButton("Open full gift details");
    private MysteryGift? selectedGift;
    private readonly PokemonPreviewSession? session;
    private readonly SpearowVanillaSession? retailSession;

    // Both original BD and Luminescent use this SAME Fold6 gallery. Only the
    // stage handler and save-profile accent differ; native WB8 cards never
    // enter the Luminescent event-writing path.
    public MysteryGiftGalleryPage(SpearowVanillaSession nativeSession)
        : this(null, nativeSession) { }

    public MysteryGiftGalleryPage(
        PokemonPreviewSession? previewSession = null,
        SpearowVanillaSession? nativeSession = null)
    {
        session = previewSession;
        retailSession = nativeSession;
        Title = "Mystery Gift Box";
        BackgroundColor = PokemonTheme.Background;

        foreach (string generation in new[] { "All generations", "Gen 3", "Gen 4", "Gen 5", "Gen 6", "Gen 7", "Gen 8", "Gen 9" })
            generationPicker.Items.Add(generation);
        foreach (string type in new[] { "All gift types", "Pokémon", "Items", "Other", "BDSP Pokémon gifts" })
            typePicker.Items.Add(type);
        foreach (string status in new[] { "All shiny statuses", "Shiny flagged", "Other / unknown" })
            shinyPicker.Items.Add(status);
        generationPicker.SelectedIndex = typePicker.SelectedIndex = shinyPicker.SelectedIndex = 0;

        search.TextChanged += (_, _) => _ = DebounceSearchAsync();
        generationPicker.SelectedIndexChanged += (_, _) => ResetAndRefresh();
        typePicker.SelectedIndexChanged += (_, _) => ResetAndRefresh();
        shinyPicker.SelectedIndexChanged += (_, _) => ResetAndRefresh();
        showMore.Clicked += (_, _) =>
        {
            limit += PageSize;
            AppendRows(); // Do not recreate existing rows or sprites.
        };

        results = new CollectionView
        {
            SelectionMode = SelectionMode.Single,
            ItemsSource = visibleRows,
            ItemsLayout = new LinearItemsLayout(ItemsLayoutOrientation.Vertical) { ItemSpacing = 8 },
            ItemTemplate = new DataTemplate(() =>
            {
                var sprite = new Image
                {
                    WidthRequest = 67,
                    HeightRequest = 67,
                    Aspect = Aspect.AspectFit,
                    HorizontalOptions = LayoutOptions.Center,
                    VerticalOptions = LayoutOptions.Center,
                };
                sprite.SetBinding(Image.SourceProperty, nameof(GiftRow.Sprite));

                var name = new Label
                {
                    FontSize = 16,
                    FontAttributes = FontAttributes.Bold,
                    TextColor = PokemonTheme.Cream,
                    LineBreakMode = LineBreakMode.TailTruncation,
                    MaxLines = 2,
                };
                name.SetBinding(Label.TextProperty, nameof(GiftRow.Title));
                var subtitle = PokemonTheme.Hint("");
                subtitle.SetBinding(Label.TextProperty, nameof(GiftRow.Subtitle));
                var cardNote = new Label { FontSize = 11, TextColor = PokemonTheme.Yellow, MaxLines = 2 };
                cardNote.SetBinding(Label.TextProperty, nameof(GiftRow.Detail));

                var textStack = new VerticalStackLayout { Spacing = 4, Children = { name, subtitle, cardNote } };
                var row = new Grid { ColumnSpacing = 12 };
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(72) });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Star });
                var spriteHost = new Grid();
                spriteHost.Children.Add(sprite);
                var placeholder = new Label
                {
                    Text = "🎁", FontSize = 29, TextColor = PokemonTheme.Yellow,
                    HorizontalOptions = LayoutOptions.Center, VerticalOptions = LayoutOptions.Center,
                };
                placeholder.SetBinding(VisualElement.IsVisibleProperty, nameof(GiftRow.ShowPlaceholder));
                spriteHost.Children.Add(placeholder);
                row.Children.Add(spriteHost);
                Grid.SetColumn(textStack, 1);
                row.Children.Add(textStack);
                return PokemonTheme.Panel(row, PokemonTheme.Inset, PokemonTheme.BorderColor, 10);
            }),
        };
        // Build 12.4.1 gallery layout: synchronize search/filters with preview.
        results.SelectionChanged += async (_, args) =>
        {
            if (args.CurrentSelection.FirstOrDefault() is not GiftRow selected)
                return;
            results.SelectedItem = null;
            if (activeLayout is MysteryGiftLayoutMode.Flat or MysteryGiftLayoutMode.Single)
                await Navigation.PushAsync(CreateProfileGiftDetail(selected.Gift));
            else
                UpdatePreview(selected.Gift);
        };

        var filters = new Grid { ColumnSpacing = 8, RowSpacing = 6 };
        filters.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Star });
        filters.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Star });
        filters.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        filters.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        Grid.SetColumn(typePicker, 1);
        Grid.SetRow(shinyPicker, 1);
        Grid.SetColumnSpan(shinyPicker, 2);
        filters.Children.Add(generationPicker);
        filters.Children.Add(typePicker);
        filters.Children.Add(shinyPicker);

        var descriptionHint = PokemonTheme.Hint("Browse the event templates bundled with PKHeX.Core. Covers several generations, not just Luminescent Platinum. Viewing gifts never alters your save.");
        var description = new VerticalStackLayout
        {
            Spacing = 7,
            Children =
            {
                PokemonTheme.Eyebrow("🎁 Mystery Gift Box"),
                PokemonTheme.Heading("Event gift gallery", 22),
                descriptionHint,
            },
        };

        filterToggle.IsVisible = false;
        filterToggle.Clicked += (_, _) =>
        {
            filters.IsVisible = !filters.IsVisible;
            filterToggle.Text = filters.IsVisible ? "Hide filters" : "Show filters";
        };
        var foldStatus = PokemonTheme.Hint("Mystery Gift layout: detecting hinge…");
        var bottom = new VerticalStackLayout { Spacing = 7, Children = { countLabel, showMore, foldStatus } };
        var root = new Grid { Padding = new Thickness(13), RowSpacing = 8 };
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Star });
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        var accent = retailSession is null ? SpearowGameTheme.Banner(SaveExportNaming.GameProfile.LuminescentPlatinum) :
            SpearowGameTheme.Banner(SaveExportNaming.GameProfile.BrilliantDiamond);
        var galleryHeader = PokemonTheme.Panel(description, accent, accent);
        var flatHeader = new VerticalStackLayout
        {
            Padding = new Thickness(4, 5, 4, 2),
            Spacing = 4,
            IsVisible = false,
            Children =
            {
                PokemonTheme.Heading("🎁 Event gift gallery", 22),
                PokemonTheme.Hint("Browse the bundled event templates. Browsing gifts never changes your save."),
            }
        };
        root.Children.Add(galleryHeader);
        root.Children.Add(flatHeader);
        Grid.SetRow(search, 1);
        root.Children.Add(search);
        Grid.SetRow(filterToggle, 2);
        root.Children.Add(filterToggle);
        Grid.SetRow(filters, 3);
        root.Children.Add(filters);
        Grid.SetRow(results, 4);
        root.Children.Add(results);
        Grid.SetRow(bottom, 5);
        root.Children.Add(bottom);
        showMore.IsVisible = false;

        var previewPanel = new VerticalStackLayout
        {
            Padding = new Thickness(14, 14, 14, 24),
            Spacing = 12,
            Children =
            {
                PokemonTheme.Eyebrow("🎁 Selected Mystery Gift"),
                previewTitle, previewSprite, previewArtNote, previewMeta, previewDescription,
                PokemonTheme.Hint(retailSession is null
                    ? "Event template previews are not proof of Luminescent Platinum compatibility."
                    : "Only native WB8 Pokémon cards can be staged into original Brilliant Diamond. The original save remains read-only."),
                openFullDetails,
            }
        };
        openFullDetails.IsEnabled = false;
        openFullDetails.Clicked += async (_, _) =>
        {
            if (selectedGift is not null)
                await Navigation.PushAsync(CreateProfileGiftDetail(selectedGift));
        };
        galleryContent = root;
        previewContent = new ScrollView { Content = PokemonTheme.Panel(previewPanel) };
        firstPane.Content = galleryContent;
        secondPane.Content = previewContent;
        foldView = new TwoPaneView
        {
            MinWideModeWidth = 760,
            MinTallModeHeight = 1150,
            Pane1 = firstPane,
            Pane2 = secondPane,
        };
        // Build 12.4.4: flat mode must NOT depend on TwoPaneView.Mode.
        // Samsung may continue reporting a Tall spanning layout at 180 degrees.
        // A separate full-width host makes Flat genuinely single-gallery.
        var pageHost = new Grid();
        pageHost.Children.Add(foldView);
        pageHost.Children.Add(flatPane);
        Content = pageHost;

        void RefreshGalleryColumns()
        {
            // MAUI reports Width in device-independent units, not screenshot pixels.
            // Virtualized tiles: 3 across for the open Fold6, 2 for narrower views.
            int columns = activeLayout == MysteryGiftLayoutMode.Flat
                ? Width >= 640 ? 3 : Width >= 440 ? 2 : 1
                : 1;
            if (columns != galleryColumns)
            {
                galleryColumns = columns;
                results.ItemsLayout = columns > 1
                    ? new GridItemsLayout(columns, ItemsLayoutOrientation.Vertical)
                      { HorizontalItemSpacing = 8, VerticalItemSpacing = 8 }
                    : new LinearItemsLayout(ItemsLayoutOrientation.Vertical) { ItemSpacing = 8 };
            }

            // On a wide flat screen, all filters fit across a single row.
            int targetFilterColumns = columns == 3 ? 3 : 2;
            if (targetFilterColumns == filterColumns)
                return;
            filterColumns = targetFilterColumns;
            filters.ColumnDefinitions.Clear();
            filters.RowDefinitions.Clear();
            for (int i = 0; i < filterColumns; i++)
                filters.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Star });
            filters.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            if (filterColumns == 2)
                filters.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            Grid.SetRow(generationPicker, 0);
            Grid.SetColumn(generationPicker, 0);
            Grid.SetRow(typePicker, 0);
            Grid.SetColumn(typePicker, 1);
            Grid.SetRow(shinyPicker, filterColumns == 3 ? 0 : 1);
            Grid.SetColumn(shinyPicker, filterColumns == 3 ? 2 : 0);
            Grid.SetColumnSpan(shinyPicker, filterColumns == 3 ? 1 : 2);
        }

        void ApplyDisplayMode(MysteryGiftLayoutMode target)
        {
            if (activeLayout != target)
            {
                // Move the *existing* gallery view; don't recreate its cards,
                // collection or current selection when the Fold6 changes posture.
                firstPane.Content = null;
                secondPane.Content = null;
                flatPane.Content = null;
                bool fullGallery = target is MysteryGiftLayoutMode.Flat or MysteryGiftLayoutMode.Single;
                if (fullGallery)
                {
                    flatPane.Content = galleryContent;
                }
                else if (target == MysteryGiftLayoutMode.Flex)
                {
                    firstPane.Content = previewContent;  // physical top
                    secondPane.Content = galleryContent; // physical bottom
                }
                else
                {
                    firstPane.Content = galleryContent;  // physical left
                    secondPane.Content = previewContent; // physical right
                }
                // Hide the entire foldable surface when flat, bypassing
                // any stale Wide/Tall mode reported by Android WindowManager.
                foldView.IsVisible = !fullGallery;
                flatPane.IsVisible = fullGallery;
                activeLayout = target;
            }

            bool tabletop = target == MysteryGiftLayoutMode.Flex;
            galleryHeader.IsVisible = !tabletop && target != MysteryGiftLayoutMode.Flat;
            flatHeader.IsVisible = target == MysteryGiftLayoutMode.Flat;
            filterToggle.IsVisible = tabletop;
            filters.IsVisible = !tabletop;
            filterToggle.Text = "Show filters";
            descriptionHint.IsVisible = !tabletop;
            results.HeightRequest = -1;
            results.MinimumHeightRequest = -1;
            RefreshGalleryColumns();
        }

        // Rotation can change the optimal number of flat-gallery columns
        // without changing the actual hinge posture.
        SizeChanged += (_, _) => RefreshGalleryColumns();
        foldCoordinator = new MysteryGiftFoldCoordinator(
            foldView, this,
            status => foldStatus.Text = status,
            ApplyDisplayMode);
    }

    protected override void OnDisappearing()
    {
        searchDebounce?.Cancel();
        foldCoordinator.Stop();
        base.OnDisappearing();
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        foldCoordinator.Start();
        if (initialized || loading)
            return;
        loading = true;
        try
        {
            var gifts = await Task.Run(() =>
            {
                if (!EncounterEvent.Initialized)
                    EncounterEvent.RefreshMGDB();
                var found = new List<MysteryGift>();
                found.AddRange(EncounterEvent.MGDB_G3);
                found.AddRange(EncounterEvent.MGDB_G4);
                found.AddRange(EncounterEvent.MGDB_G5);
                found.AddRange(EncounterEvent.MGDB_G6);
                found.AddRange(EncounterEvent.MGDB_G7);
                found.AddRange(EncounterEvent.MGDB_G7GG);
                found.AddRange(EncounterEvent.MGDB_G8);
                found.AddRange(EncounterEvent.MGDB_G8A);
                found.AddRange(EncounterEvent.MGDB_G8B); // Native WB8 gifts; do not duplicate entries
                found.AddRange(EncounterEvent.MGDB_G9);
                return found.OrderByDescending(x => x.Generation).ThenBy(x => x.CardTitle).ToArray();
            });
            allGifts.AddRange(gifts);
            initialized = true;
            Refresh();
        }
        catch (Exception ex)
        {
            countLabel.Text = "Could not load the bundled event database.";
            await DisplayAlert("Mystery Gift database", ex.Message, "OK");
        }
        finally
        {
            loading = false;
        }
    }

    private MysteryGiftDetailPage CreateProfileGiftDetail(MysteryGift gift) =>
        retailSession is null ? new MysteryGiftDetailPage(gift, session) :
            new MysteryGiftDetailPage(gift, retailSession);

    private void UpdatePreview(MysteryGift gift)
    {
        selectedGift = gift;
        bool pokemon = gift.IsEntity && gift.Species > 0;
        string species = pokemon ? PokemonText.Species(gift.Species) : gift.IsItem ? "Item gift" : "Event card";
        previewTitle.Text = species + (gift.IsShiny ? " ✨" : "");
        var artwork = MysteryGiftArtwork.Resolve(gift);
        previewSprite.Source = pokemon ? artwork.Source : null;
        previewSprite.IsVisible = pokemon && previewSprite.Source is not null;
        previewArtNote.Text = !artwork.Exact ? artwork.Caption : string.Empty;
        previewArtNote.IsVisible = !artwork.Exact;
        previewMeta.Text = $"Generation {gift.Generation} · {gift.Version} · Card #{gift.CardID}\n" +
            (pokemon ? $"Level {gift.Level} · {gift.Type}" : gift.IsItem ? $"Item #{gift.ItemID} × {gift.Quantity}" : gift.Type);
        previewDescription.Text = string.IsNullOrWhiteSpace(gift.CardTitle) ? gift.CardHeader : gift.CardTitle.Trim();
        openFullDetails.IsEnabled = true;
    }

    private async Task DebounceSearchAsync()
    {
        searchDebounce?.Cancel();
        var tokenSource = new CancellationTokenSource();
        searchDebounce = tokenSource;
        try
        {
            await Task.Delay(220, tokenSource.Token);
            if (!tokenSource.IsCancellationRequested)
                MainThread.BeginInvokeOnMainThread(ResetAndRefresh);
        }
        catch (TaskCanceledException) { }
        finally
        {
            if (ReferenceEquals(searchDebounce, tokenSource))
                searchDebounce = null;
            tokenSource.Dispose();
        }
    }

    private void ResetAndRefresh()
    {
        limit = PageSize;
        if (initialized)
            Refresh();
    }

    private void AppendRows()
    {
        int target = Math.Min(limit, filteredGifts.Length);
        for (int i = visibleRows.Count; i < target; ++i)
        {
            var gift = filteredGifts[i];
            if (!rowCache.TryGetValue(gift, out var row))
                rowCache[gift] = row = new GiftRow(gift);
            visibleRows.Add(row);
        }
        countLabel.Text = $"{filteredGifts.Length:N0} matching gifts · showing {visibleRows.Count:N0} · read-only";
        showMore.IsVisible = visibleRows.Count < filteredGifts.Length;
    }

    private void Refresh()
    {
        string query = search.Text?.Trim() ?? string.Empty;
        int gen = generationPicker.SelectedIndex <= 0 ? 0 : generationPicker.SelectedIndex + 2;
        int type = typePicker.SelectedIndex;
        int shiny = shinyPicker.SelectedIndex;
        var filtered = allGifts.Where(g =>
            (gen == 0 || g.Generation == gen) &&
            (type == 0 || (type == 1 && g.IsEntity) || (type == 2 && g.IsItem) || (type == 3 && !g.IsEntity && !g.IsItem) || (type == 4 && g is WB8 && g.IsEntity)) &&
            (shiny == 0 || (shiny == 1 && g.IsShiny) || (shiny == 2 && !g.IsShiny)) &&
            (query.Length == 0 || MatchesSearch(g, query))).ToArray();

        filteredGifts = filtered;
        visibleRows.Clear();
        AppendRows();
        // Keep a still-matching selection; otherwise choose the first filtered gift.
        if (filtered.Length == 0)
        {
            selectedGift = null;
            previewTitle.Text = "No matching gifts";
            previewMeta.Text = "Try changing the search or filters.";
            previewDescription.Text = "No changes to your save.";
            previewSprite.Source = null;
            previewSprite.IsVisible = false;
            openFullDetails.IsEnabled = false;
        }
        else if (selectedGift is null || !filtered.Any(g => ReferenceEquals(g, selectedGift)))
        {
            UpdatePreview(filtered[0]);
        }
    }

    private static bool MatchesSearch(MysteryGift gift, string query)
    {
        if (gift.CardTitle.Contains(query, StringComparison.OrdinalIgnoreCase) ||
            gift.CardID.ToString().Contains(query, StringComparison.OrdinalIgnoreCase) ||
            gift.Version.ToString().Contains(query, StringComparison.OrdinalIgnoreCase))
            return true;
        if (gift.IsEntity && gift.Species > 0 &&
            (gift.Species.ToString().Contains(query, StringComparison.OrdinalIgnoreCase) ||
             PokemonText.Species(gift.Species).Contains(query, StringComparison.OrdinalIgnoreCase)))
            return true;
        return gift.IsItem && (gift.ItemID.ToString().Contains(query, StringComparison.OrdinalIgnoreCase) ||
                               PokemonText.Item(gift.ItemID).Contains(query, StringComparison.OrdinalIgnoreCase));
    }

    public sealed class GiftRow
    {
        public MysteryGift Gift { get; }
        public string Title { get; }
        public string Subtitle { get; }
        public string Detail { get; }
        public ImageSource? Sprite { get; }
        public bool ShowPlaceholder => Sprite is null;

        public GiftRow(MysteryGift gift)
        {
            Gift = gift;
            bool pokemon = gift.IsEntity && gift.Species > 0;
            string name = pokemon ? PokemonText.Species(gift.Species) : gift.IsItem ? "Item gift" : "Event gift";
            Title = name + (pokemon && gift.IsShiny ? " ✨" : "");
            Subtitle = $"Gen {gift.Generation} · {gift.Version} · Card #{gift.CardID}";
            Detail = string.IsNullOrWhiteSpace(gift.CardTitle) ? gift.CardHeader : gift.CardTitle.Trim();
            Sprite = pokemon ? MysteryGiftArtwork.Resolve(gift).Source : null;
        }
    }
}
