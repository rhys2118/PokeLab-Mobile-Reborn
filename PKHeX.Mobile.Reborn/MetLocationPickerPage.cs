using Microsoft.Maui.Controls;
using PKHeX.Core;

namespace PKHeX.Mobile.Reborn;

/// <summary>Search BDSP/Lumi encounter locations by name or ID, preserving raw IDs.</summary>
public sealed class MetLocationPickerPage : ContentPage
{
    private const int MaxVisible = 60;
    private readonly ComboItem[] options;
    private readonly Action<int> onSelected;
    private readonly SearchBar search = new() { Placeholder = "Search location by name or ID" };
    private readonly Label counter = PokemonTheme.Hint("Loading locations…");
    private readonly VerticalStackLayout results = new() { Spacing = 6 };

    public MetLocationPickerPage(GameVersion game, int current, bool egg, Action<int> onSelected,
        EntityContext? gameContext = null)
    {
        this.onSelected = onSelected;
        Title = egg ? "PokéLab • Egg location" : "PokéLab • Met location";
        BackgroundColor = PokemonTheme.Background;
        // Original Brilliant Diamond must use PB8's native context.
        // The original Luminescent picker retains its existing default.
        options = GameInfo.GetLocationList(game, gameContext ?? EntityContext.Gen8bLumi, egg)
            .Append(new ComboItem($"Current saved value (#{current})", current))
            .GroupBy(x => x.Value).Select(x => x.First()).ToArray();
        search.TextChanged += (_, _) => RefreshResults();
        var panel = new VerticalStackLayout { Spacing = 8, Children =
        {
            PokemonTheme.Eyebrow(egg ? "EGG LOCATION" : "MET LOCATION"),
            PokemonTheme.Hint("Only choose locations that match the Pokémon's actual history. This is not a legality checker."),
        } };
        var layout = new Grid { Padding = 14, RowSpacing = 8 };
        layout.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        layout.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        layout.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        layout.RowDefinitions.Add(new RowDefinition { Height = GridLength.Star });
        View[] views = [PokemonTheme.Panel(panel), search, counter, new ScrollView { Content = results }];
        for (int i = 0; i < views.Length; i++)
        {
            Grid.SetRow(views[i], i);
            layout.Children.Add(views[i]);
        }
        Content = layout;
        RefreshResults();
    }

    private void RefreshResults()
    {
        results.Children.Clear();
        string query = search.Text?.Trim() ?? "";
        int matches = 0;
        int shown = 0;
        foreach (var item in options)
        {
            if (query.Length > 0 && !item.Text.Contains(query, StringComparison.OrdinalIgnoreCase) &&
                !item.Value.ToString().Contains(query, StringComparison.OrdinalIgnoreCase))
                continue;
            matches++;
            if (shown++ >= MaxVisible)
                continue;
            var choice = item.Value;
            var button = PokemonTheme.SecondaryButton($"{item.Text}  (#{choice})");
            button.HorizontalOptions = LayoutOptions.Fill;
            button.Clicked += async (_, _) =>
            {
                onSelected(choice);
                await Navigation.PopAsync();
            };
            results.Children.Add(button);
        }
        counter.Text = $"{matches} location(s) match • Showing up to {MaxVisible}. Search to narrow results.";
    }
}
