using Microsoft.Maui.Controls;
using PKHeX.Core;

namespace PKHeX.Mobile.Reborn;

/// <summary>Searchable held-item selector restricted to PKLumiHex's held-item list.</summary>
public sealed class ItemPickerPage : ContentPage
{
    private const int MaxVisible = 35;
    private readonly ushort[] allowed;
    private readonly Action<ushort> selected;
    private readonly SearchBar search = new() { Placeholder = "Search held item or ID" };
    private readonly Label count = new() { FontSize = 13 };
    private readonly VerticalStackLayout results = new() { Spacing = 6 };

    public ItemPickerPage(SAV8BSLuminescent save, ushort current, Action<ushort> selected)
        : this(save.HeldItems.ToArray(), current, selected)
    {
    }

    // Reuse the same searchable catalogue with original BD's distinct held-
    // item allowlist. This never substitutes Luminescent-exclusive items.
    public ItemPickerPage(IEnumerable<ushort> permitted, ushort current, Action<ushort> selected)
    {
        this.selected = selected;
        allowed = permitted.Append((ushort)0).Append(current).Distinct().OrderBy(x => x).ToArray();
        Title = "Pokédex • Held items";
        BackgroundColor = PokemonTheme.Background;
        search.TextChanged += (_, _) => RefreshResults();

        var layout = new Grid { Padding = 14, RowSpacing = 8 };
        for (int i = 0; i < 3; i++)
            layout.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        layout.RowDefinitions.Add(new RowDefinition { Height = GridLength.Star });
        layout.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Star });
        View[] views =
        [
            PokemonTheme.Panel(new VerticalStackLayout { Spacing = 5, Children = { PokemonTheme.Eyebrow("HELD ITEMS"), PokemonTheme.Heading($"Current: {PokemonText.Item(current)}", 17) } }),
            search,
            count,
            new ScrollView { Content = results },
        ];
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
        string query = search.Text?.Trim() ?? string.Empty;
        int matches = 0;
        int shown = 0;
        foreach (ushort item in allowed)
        {
            string name = PokemonText.Item(item);
            if (query.Length != 0 && !name.Contains(query, StringComparison.OrdinalIgnoreCase) &&
                !item.ToString().Contains(query, StringComparison.OrdinalIgnoreCase))
                continue;
            matches++;
            if (shown >= MaxVisible)
                continue;
            ushort choice = item;
            var button = PokemonTheme.SecondaryButton($"▣  {name} (#{item})");
            button.Clicked += async (_, _) =>
            {
                selected(choice);
                await Navigation.PopAsync();
            };
            results.Children.Add(button);
            shown++;
        }
        count.Text = $"Matches: {matches}  •  Showing: {shown}";
        if (matches == 0)
            results.Children.Add(new Label { Text = "No matching held items." });
    }
}
