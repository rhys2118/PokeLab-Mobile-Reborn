using Microsoft.Maui.Controls;
using PKHeX.Core;

namespace PKHeX.Mobile.Reborn;

/// <summary>
/// Virtualized, searchable species picker. The initial 40 are an optional preview,
/// NOT a restriction: the user can show more, show all, or jump to a generation.
/// </summary>
public sealed class SpeciesPickerPage : ContentPage
{
    private const int BatchSize = 40;

    private static readonly (string Name, int First, int Last)[] Generations =
    [
        ("All generations", 1, 1010),
        ("Gen 1 · Kanto", 1, 151),
        ("Gen 2 · Johto", 152, 251),
        ("Gen 3 · Hoenn", 252, 386),
        ("Gen 4 · Sinnoh", 387, 493),
        ("Gen 5 · Unova", 494, 649),
        ("Gen 6 · Kalos", 650, 721),
        ("Gen 7 · Alola", 722, 809),
        ("Gen 8 · Galar", 810, 905),
        ("Gen 9 · Paldea", 906, 1010),
    ];

    private readonly Func<ushort, Task> selected;
    private readonly bool isRetail;
    private readonly List<SpeciesEntry> allSpecies = [];
    private readonly SearchBar search = new() { Placeholder = "Search any Pokémon by name or Pokédex number" };
    private readonly Picker generation = new() { Title = "Jump to a generation" };
    private readonly Picker primaryType = new() { Title = "Type" };
    private readonly Picker secondaryType = new() { Title = "Optional second type" };
    private static readonly string[] Types =
    ["All types", "Normal", "Fighting", "Flying", "Poison", "Ground", "Rock", "Bug", "Ghost", "Steel", "Fire", "Water", "Grass", "Electric", "Psychic", "Ice", "Dragon", "Dark", "Fairy"];
    private readonly Label count = new() { FontSize = 13, TextColor = PokemonTheme.Muted };
    private readonly CollectionView results;
    private readonly Button showMore = PokemonTheme.SecondaryButton("Show 40 more");
    private readonly Button showAll = PokemonTheme.PrimaryButton("Show all");

    private int visibleLimit = BatchSize;
    private bool expanded;
    private bool isSelecting;

    // One searchable Pokédex picker for both game profiles. Existing
    // Luminescent callers retain identical visual behavior and compatibility.
    public SpeciesPickerPage(SAV8BSLuminescent save, Func<ushort, Task> selected)
        : this(save.MaxSpeciesID, false, selected) { }

    public SpeciesPickerPage(SAV8BS save, Func<ushort, Task> selected)
        : this(save.MaxSpeciesID, save is not SAV8BSLuminescent, selected) { }

    private SpeciesPickerPage(int maxSpeciesId, bool isRetail, Func<ushort, Task> selected)
    {
        this.selected = selected;
        this.isRetail = isRetail;
        // Only the save-profile accent differs between the two editors.
        // The shared picker must not display Luminescent's scarlet banner
        // and submit button while original Brilliant Diamond is selected.
        Color profileAccent = SpearowGameTheme.Banner(isRetail
            ? SaveExportNaming.GameProfile.BrilliantDiamond
            : SaveExportNaming.GameProfile.LuminescentPlatinum);
        Color profileBorder = profileAccent;
        showAll.BackgroundColor = profileAccent;
        Title = "Pokédex • Choose species";
        BackgroundColor = PokemonTheme.Background;

        for (int i = 1; i <= maxSpeciesId; i++)
        {
            ushort species = (ushort)i;
            if (PokemonSpeciesPickerPolicy.IsAvailable(species, maxSpeciesId, isRetail))
                allSpecies.Add(new SpeciesEntry(species, PokemonText.Species(species)));
        }

        results = new CollectionView
        {
            SelectionMode = SelectionMode.Single,
            ItemsLayout = new LinearItemsLayout(ItemsLayoutOrientation.Vertical) { ItemSpacing = 6 },
            ItemTemplate = new DataTemplate(() =>
            {
                var name = new Label
                {
                    FontSize = 16,
                    TextColor = PokemonTheme.Cream,
                    VerticalTextAlignment = TextAlignment.Center,
                    LineBreakMode = LineBreakMode.TailTruncation,
                };
                name.SetBinding(Label.TextProperty, nameof(SpeciesEntry.Name));

                var number = new Label
                {
                    FontSize = 13,
                    TextColor = PokemonTheme.Yellow,
                    HorizontalTextAlignment = TextAlignment.End,
                    VerticalTextAlignment = TextAlignment.Center,
                };
                number.SetBinding(Label.TextProperty, nameof(SpeciesEntry.Number));

                var line = new Grid
                {
                    ColumnSpacing = 12,
                    ColumnDefinitions =
                    {
                        new ColumnDefinition { Width = GridLength.Star },
                        new ColumnDefinition { Width = GridLength.Auto },
                    },
                };
                line.Children.Add(name);
                Grid.SetColumn(number, 1);
                line.Children.Add(number);
                return PokemonTheme.Panel(line, PokemonTheme.Inset, PokemonTheme.BorderColor, padding: 13);
            }),
        };
        results.SelectionChanged += OnSpeciesSelected;

        foreach (var (name, _, _) in Generations)
            generation.Items.Add(name);
        generation.SelectedIndex = 0;
        foreach (var type in Types)
        {
            primaryType.Items.Add(type);
            secondaryType.Items.Add(type);
        }
        primaryType.SelectedIndex = secondaryType.SelectedIndex = 0;

        // Editing the search or generation resets the preview to the first 40
        // rather than keeping a previously expanded 1,010-item display.
        search.TextChanged += (_, _) => ResetAndRefresh();
        generation.SelectedIndexChanged += (_, _) => ResetAndRefresh();
        primaryType.SelectedIndexChanged += (_, _) => ResetAndRefresh();
        secondaryType.SelectedIndexChanged += (_, _) => ResetAndRefresh();

        showMore.Clicked += (_, _) =>
        {
            visibleLimit += BatchSize;
            RefreshResults();
        };
        showAll.Clicked += (_, _) =>
        {
            expanded = !expanded;
            visibleLimit = BatchSize;
            RefreshResults();
        };

        var typeFilters = new Grid
        {
            ColumnSpacing = 8,
            ColumnDefinitions =
            {
                new ColumnDefinition { Width = GridLength.Star },
                new ColumnDefinition { Width = GridLength.Star },
            },
        };
        typeFilters.Children.Add(primaryType);
        Grid.SetColumn(secondaryType, 1);
        typeFilters.Children.Add(secondaryType);

        var controls = new Grid
        {
            ColumnSpacing = 8,
            ColumnDefinitions =
            {
                new ColumnDefinition { Width = GridLength.Star },
                new ColumnDefinition { Width = GridLength.Star },
            },
        };
        controls.Children.Add(showMore);
        Grid.SetColumn(showAll, 1);
        controls.Children.Add(showAll);

        var layout = new Grid
        {
            Padding = 14,
            RowSpacing = 9,
            ColumnDefinitions = { new ColumnDefinition { Width = GridLength.Star } },
            RowDefinitions =
            {
                new RowDefinition { Height = GridLength.Auto },
                new RowDefinition { Height = GridLength.Auto },
                new RowDefinition { Height = GridLength.Auto },
                new RowDefinition { Height = GridLength.Auto },
                new RowDefinition { Height = GridLength.Auto },
                new RowDefinition { Height = GridLength.Star },
                new RowDefinition { Height = GridLength.Auto },
            },
        };

        View[] content =
        [
            PokemonTheme.Panel(new VerticalStackLayout
            {
                Spacing = 5,
                Children =
                {
                    PokemonTheme.Eyebrow("NEW BOX POKÉMON"),
                    PokemonTheme.Hint(isRetail
                        ? "Search, filter by type or jump to a generation. Only original Brilliant Diamond species are listed. Newly created Pokémon have provisional encounter data; review legality before export."
                        : "Browse all species, search, or jump to a generation. Give new Pokémon a move before export. Listing a species does not guarantee 2.2F compatibility."),
                },
            }, profileAccent, profileBorder),
            search,
            generation,
            typeFilters,
            count,
            results,
            controls,
        ];
        for (int i = 0; i < content.Length; i++)
        {
            Grid.SetRow(content[i], i);
            layout.Children.Add(content[i]);
        }

        Content = layout;
        RefreshResults();
    }

    private void ResetAndRefresh()
    {
        expanded = false;
        visibleLimit = BatchSize;
        RefreshResults();
    }

    private void RefreshResults()
    {
        string query = search.Text?.Trim() ?? "";
        int selectedGeneration = Math.Clamp(generation.SelectedIndex, 0, Generations.Length - 1);
        var (_, first, last) = Generations[selectedGeneration];

        int firstType = primaryType.SelectedIndex - 1;
        int secondType = secondaryType.SelectedIndex - 1;
        var matches = allSpecies.Where(s =>
        {
            if (s.Id < first || s.Id > last) return false;
            if (!s.Name.Contains(query, StringComparison.OrdinalIgnoreCase) &&
                !s.Id.ToString().Contains(query, StringComparison.OrdinalIgnoreCase)) return false;
            var types = PokemonSpeciesPickerPolicy.GetTypes(s.Id, isRetail);
            bool firstOk = firstType < 0 || types.First == firstType || types.Second == firstType;
            bool secondOk = secondType < 0 || types.First == secondType || types.Second == secondType;
            return firstOk && secondOk;
        }).ToList();
        int shown = expanded ? matches.Count : Math.Min(visibleLimit, matches.Count);

        // CollectionView virtualizes cells: even "Show all" doesn't create
        // hundreds of Android buttons at once.
        results.SelectedItem = null;
        results.ItemsSource = matches.Take(shown).ToList();
        count.Text = matches.Count == 0
            ? "No matches in this generation. Try another search or select all generations."
            : $"Showing {shown:N0} of {matches.Count:N0} Pokémon  •  Tap one to create";

        showMore.IsVisible = !expanded && shown < matches.Count;
        showMore.Text = $"Show {Math.Min(BatchSize, matches.Count - shown)} more";
        showAll.IsVisible = matches.Count > BatchSize || expanded;
        showAll.Text = expanded ? "Show first 40" : $"Show all {matches.Count:N0}";
    }

    private async void OnSpeciesSelected(object? sender, SelectionChangedEventArgs e)
    {
        if (e.CurrentSelection.FirstOrDefault() is not SpeciesEntry entry)
            return;
        results.SelectedItem = null;
        if (isSelecting)
            return;

        isSelecting = true;
        try
        {
            if (!isRetail)
            {
                string? compatibilityWarning = LumiCompatibility.LegacyWarning(entry.Id, 0);
                if (compatibilityWarning is not null && !await DisplayAlert("⚠ Version compatibility",
                    compatibilityWarning + "\n\nThis selection may not behave correctly in-game. Continue?",
                    "Continue", "Cancel")) return;
            }
            await selected(entry.Id);
        }
        catch (Exception ex)
        {
            await DisplayAlert("Could not create Pokémon", ex.Message, "OK");
        }
        finally
        {
            isSelecting = false;
        }
    }

    // Public properties allow MAUI's standard Binding engine to read these
    // without compiled bindings or any extra NuGet dependency.
    public sealed record SpeciesEntry(ushort Id, string Name)
    {
        public string Number => $"#{Id:0000}";
    }
}
