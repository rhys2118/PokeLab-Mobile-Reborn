using Microsoft.Maui.Controls;
using PKHeX.Core;

namespace PKHeX.Mobile.Reborn;

/// <summary>All-box search, safe clone/move/swap/delete, and existing management undo.</summary>
public sealed class PokemonCollectionPage : ContentPage
{
    private sealed record Entry(PokemonSlot Slot, ushort Species, byte Form, bool Shiny, int Level, string Name)
    {
        public string Label => $"{Name} {(Shiny ? "✨" : "")} · Lv. {Level} · {Slot.Description}";
    }
    private readonly PokemonPreviewSession session;
    private readonly SearchBar search = new() { Placeholder = "Search species or box number", MinimumHeightRequest = 58 };
    private readonly Picker filter = new() { Title = "Collection filter", MinimumHeightRequest = 58 };
    private readonly Label summary = PokemonTheme.Hint("");
    private readonly Label selectedInfo = PokemonTheme.Hint("Select a Pokémon below to manage it.");
    private readonly CollectionView list;
    private readonly Button move = PokemonTheme.PrimaryButton("↔ Move / swap");
    private readonly Button clone = PokemonTheme.SecondaryButton("▣ Clone into empty slot");
    private readonly Button delete = PokemonTheme.SecondaryButton("✕ Delete preview");
    private readonly Button undo = PokemonTheme.SecondaryButton("↶ Undo last PC action");
    private Entry? selected;
    private Entry[] all = [];

    public PokemonCollectionPage(PokemonPreviewSession session)
    {
        this.session = session;
        Title = "PC Collection Manager";
        BackgroundColor = PokemonTheme.Background;
        move.BackgroundColor = SpearowGameTheme.Banner(SaveExportNaming.GameProfile.LuminescentPlatinum);
        foreach (var option in new[] { "All PC Pokémon", "Shiny ✨", "Legendary / Mythical", "Duplicate species / forms" }) filter.Items.Add(option);
        filter.SelectedIndex = 0;
        list = new CollectionView
        {
            SelectionMode = SelectionMode.None,
            ItemSizingStrategy = ItemSizingStrategy.MeasureFirstItem,
            ItemTemplate = new DataTemplate(() =>
            {
                var button = PokemonTheme.SecondaryButton("");
                button.MinimumHeightRequest = 66;
                button.FontSize = 16;
                button.HorizontalOptions = LayoutOptions.Fill;
                button.SetBinding(Button.TextProperty, nameof(Entry.Label));
                button.Clicked += (sender, _) =>
                {
                    if (sender is Button b && b.BindingContext is Entry item)
                    {
                        selected = item;
                        selectedInfo.Text = $"Selected: {item.Label}\nMoves and copies are RAM previews only.";
                        UpdateButtons();
                    }
                };
                return new ContentView { Padding = new Thickness(0, 5), Content = button };
            }),
        };
        search.TextChanged += (_, _) => ApplyFilter();
        filter.SelectedIndexChanged += (_, _) => ApplyFilter();
        move.Clicked += async (_, _) => await Relocate(false);
        clone.Clicked += async (_, _) => await Relocate(true);
        delete.Clicked += async (_, _) => await DeleteSelected();
        undo.Clicked += async (_, _) =>
        {
            if (!session.CanUndoManagement) return;
            session.UndoManagement();
            await DisplayAlert("PC action undone", "The previous PC management action was reversed in RAM.", "OK");
            Refresh();
        };
        var toolbar = new VerticalStackLayout
        {
            Spacing = 8,
            Children = { PokemonTheme.Eyebrow("Collection manager"), search, filter, selectedInfo },
        };
        // Delete and Undo have separate full-width rows so they are never adjacent.
        var actions = new VerticalStackLayout { Spacing = 10, Children =
        {
            new Grid { ColumnSpacing = 10, ColumnDefinitions =
            {
                new ColumnDefinition { Width = GridLength.Star }, new ColumnDefinition { Width = GridLength.Star }
            }, Children = { move, clone } },
            delete, undo,
        }};
        Grid.SetColumn(clone, 1);
        var pageGrid = new Grid { Padding = new Thickness(14, 12, 14, 15), RowSpacing = 9 };
        pageGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        pageGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        pageGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Star });
        pageGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        Grid.SetRow(summary, 1); Grid.SetRow(list, 2); Grid.SetRow(actions, 3);
        pageGrid.Children.Add(toolbar); pageGrid.Children.Add(summary);
        pageGrid.Children.Add(list); pageGrid.Children.Add(actions);
        Content = pageGrid;
        Refresh();
    }

    protected override void OnAppearing() { base.OnAppearing(); Refresh(); }

    private void Refresh()
    {
        var found = new List<Entry>();
        for (int box = 0; box < session.Save.BoxCount; box++)
            for (int slot = 0; slot < session.Save.BoxSlotCount; slot++)
            {
                var place = new PokemonSlot(false, box, slot);
                var pokemon = session.GetCurrent(place);
                if (pokemon.Species == 0) continue;
                found.Add(new Entry(place, pokemon.Species, pokemon.Form, pokemon.IsShiny,
                    pokemon.CurrentLevel, PokemonText.Species(pokemon.Species)));
            }
        all = found.ToArray();
        selected = null;
        selectedInfo.Text = "Tap a Pokémon to select it. All actions are RAM previews and can be undone.";
        ApplyFilter();
    }

    private void ApplyFilter()
    {
        var filtered = all.AsEnumerable();
        var query = search.Text?.Trim() ?? "";
        if (query.Length > 0) filtered = filtered.Where(e =>
            e.Name.Contains(query, StringComparison.OrdinalIgnoreCase) ||
            (e.Slot.Box + 1).ToString() == query || e.Species.ToString() == query);
        switch (filter.SelectedIndex)
        {
            case 1: filtered = filtered.Where(e => e.Shiny); break;
            case 2: filtered = filtered.Where(e => SpeciesCategory.IsLegendary(e.Species) ||
                                                     SpeciesCategory.IsSubLegendary(e.Species) ||
                                                     SpeciesCategory.IsMythical(e.Species)); break;
            case 3:
                var duplicates = all.GroupBy(e => (e.Species, e.Form))
                    .Where(g => g.Count() > 1).Select(g => g.Key).ToHashSet();
                filtered = filtered.Where(e => duplicates.Contains((e.Species, e.Form)));
                break;
        }
        var shown = filtered.ToArray();
        list.ItemsSource = shown;
        summary.Text = $"{shown.Length} shown · {all.Length} Pokémon in {session.Save.BoxCount} boxes · RAM only";
        UpdateButtons();
    }

    private void UpdateButtons()
    {
        bool usable = selected is not null && session.GetCurrent(selected.Slot).Species != 0;
        move.IsEnabled = clone.IsEnabled = delete.IsEnabled = usable;
        undo.IsEnabled = session.CanUndoManagement;
    }

    private async Task Relocate(bool copying)
    {
        if (selected is not { } source) return;
        var boxes = Enumerable.Range(0, session.Save.BoxCount).ToArray();
        var boxIndex = await TouchChoicePage.ChooseAsync(this, copying ? "Clone to which box?" : "Move to which box?",
            boxes.Select(b => $"Box {b + 1} · {session.GetBoxName(b)}").ToArray());
        if (boxIndex is null) return;
        int targetBox = boxes[boxIndex.Value];
        var options = Enumerable.Range(0, session.Save.BoxSlotCount)
            .Where(slot => !copying || session.GetCurrent(new PokemonSlot(false, targetBox, slot)).Species == 0).ToArray();
        var chosen = await TouchChoicePage.ChooseAsync(this, "Choose PC destination",
            options.Select(slot =>
            {
                var p = session.GetCurrent(new PokemonSlot(false, targetBox, slot));
                return $"Slot {slot + 1} · {(p.Species == 0 ? "Empty" : PokemonText.Species(p.Species) + " (swap)")}";
            }).ToArray());
        if (chosen is null) return;
        var dest = new PokemonSlot(false, targetBox, options[chosen.Value]);
        if (dest == source.Slot) return;
        bool confirmed = await TouchConfirmPage.ConfirmAsync(this, copying ? "Clone Pokémon?" : "Move or swap Pokémon?",
            $"{source.Label}\n\nDestination: {dest.Description}\n\n" +
            (copying ? "Cloning keeps the original and creates a copy in an empty PC slot." :
                "An occupied destination will swap Pokémon; an empty destination will move the original.") +
            "\n\nChanges remain in RAM until an edited COPY is exported.", copying ? "Clone in RAM" : "Move / swap in RAM");
        if (!confirmed) return;
        try
        {
            if (copying) session.ClonePokemon(source.Slot, dest);
            else session.MovePokemon(source.Slot, dest);
            try { _ = SaveExportService.BuildValidatedCopy(session); }
            catch { session.UndoManagement(); throw; }
            Refresh();
        }
        catch (Exception ex) { await DisplayAlert("PC action blocked", ex.Message, "OK"); }
    }

    private async Task DeleteSelected()
    {
        if (selected is not { } entry) return;
        if (!await TouchConfirmPage.ConfirmAsync(this, "Delete Pokémon preview?",
            $"{entry.Label}\n\nThe removal can be undone in this page. The source save remains unchanged.", "Delete from RAM")) return;
        try
        {
            session.DeletePokemon(entry.Slot);
            try { _ = SaveExportService.BuildValidatedCopy(session); }
            catch { session.UndoManagement(); throw; }
            Refresh();
        }
        catch (Exception ex) { await DisplayAlert("Delete blocked", ex.Message, "OK"); }
    }
}
