using Microsoft.Maui.Controls;
using PKHeX.Core;

namespace PKHeX.Mobile.Reborn;

/// <summary>
/// Experimental per-species seen/caught editing. Never mass-completes the Dex or edits
/// gender, language, form, shiny or certificate flags; changes are saved to RAM drafts.
/// </summary>
public sealed class PokedexEditorPage : ContentPage
{
    private readonly PokemonPreviewSession session;
    private readonly SearchBar search = new() { Placeholder = "Find a Pokémon or Pokédex number" };
    private readonly Label summary = PokemonTheme.Hint("");
    private readonly CollectionView results = new()
    {
        SelectionMode = SelectionMode.Single,
        ItemsLayout = new LinearItemsLayout(ItemsLayoutOrientation.Vertical) { ItemSpacing = 7 },
    };

    private sealed record DexLine(ushort Id, string Label);

    public PokedexEditorPage(PokemonPreviewSession session)
    {
        this.session = session;
        Title = "PokéLab • Pokédex ⚠";
        BackgroundColor = PokemonTheme.Background;
        results.ItemTemplate = new DataTemplate(() =>
        {
            var label = new Label { FontSize = 15, TextColor = PokemonTheme.Cream };
            label.SetBinding(Label.TextProperty, nameof(DexLine.Label));
            return PokemonTheme.Panel(label, PokemonTheme.Inset, PokemonTheme.BorderColor, padding: 14);
        });
        results.SelectionChanged += async (_, e) =>
        {
            if (e.CurrentSelection.FirstOrDefault() is not DexLine selected) return;
            results.SelectedItem = null;
            await EditState(selected.Id);
        };
        search.TextChanged += (_, _) => Refresh();
        var layout = new Grid
        {
            Padding = 14, RowSpacing = 10,
            RowDefinitions =
            {
                new RowDefinition { Height = GridLength.Auto },
                new RowDefinition { Height = GridLength.Auto },
                new RowDefinition { Height = GridLength.Auto },
                new RowDefinition { Height = GridLength.Star },
            },
        };
        View[] views =
        [
            PokemonTheme.Panel(new VerticalStackLayout
            {
                Spacing = 6,
                Children =
                {
                    PokemonTheme.Eyebrow("⚠ Experimental Pokédex Editor"),
                    PokemonTheme.Hint("PKLumiHex warns that Dex editing can disrupt completion tasks and digital certificates. This editor changes only one species' Seen/Caught state at a time. It never offers 'Complete Dex'. All changes remain RAM-only until exported separately."),
                },
            }, SpearowGameTheme.Banner(SaveExportNaming.GameProfile.LuminescentPlatinum), SpearowGameTheme.Banner(SaveExportNaming.GameProfile.LuminescentPlatinum)),
            search,
            summary,
            results,
        ];
        for (int i = 0; i < views.Length; i++)
        {
            Grid.SetRow(views[i], i);
            layout.Children.Add(views[i]);
        }
        Content = layout;
        Refresh();
    }

    private void Refresh()
    {
        string query = search.Text?.Trim() ?? "";
        var matches = new List<DexLine>();
        for (ushort id = 1; id <= 1010; id++)
        {
            string name = PokemonText.Species(id);
            if (query.Length > 0 && !name.Contains(query, StringComparison.OrdinalIgnoreCase) &&
                !id.ToString().Contains(query, StringComparison.OrdinalIgnoreCase)) continue;
            string marker = session.DexDrafts.ContainsKey(id) ? " ✎" : "";
            matches.Add(new DexLine(id, $"#{id:0000}   {name}    •    {session.GetDexState(id)}{marker}"));
        }
        summary.Text = $"{matches.Count} entries • {session.DexDrafts.Count} RAM Dex changes. Select one species to edit Seen/Caught.";
        results.ItemsSource = matches;
    }

    private async Task EditState(ushort id)
    {
        ZukanState8b old = session.GetDexState(id);
        string? choice = await DisplayActionSheet($"{PokemonText.Species(id)}: currently {old}", "Cancel", null,
            "Unknown", "Heard of", "Seen", "Caught");
        if (choice is null or "Cancel") return;
        var target = choice switch
        {
            "Unknown" => ZukanState8b.None,
            "Heard of" => ZukanState8b.HeardOf,
            "Seen" => ZukanState8b.Seen,
            _ => ZukanState8b.Caught,
        };
        if (target == old) return;
        if (!await DisplayAlert("⚠ Pokédex progress warning",
            $"Change {PokemonText.Species(id)} from {old} to {target}? PKLumiHex warns that changing Pokédex data can interfere with completion tasks and certificates. This is only a RAM preview.",
            "Preview change", "Cancel")) return;
        try
        {
            session.SetDexState(id, target);
            Refresh();
        }
        catch (Exception ex) { await DisplayAlert("Pokédex edit blocked", ex.Message, "OK"); }
    }
}
