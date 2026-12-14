using Microsoft.Maui;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Graphics;
using PKHeX.Core;

namespace PKHeX.Mobile.Reborn;

/// <summary>
/// Searchable, foldable-friendly move selector. Reference learnset moves are
/// shown first, with a green tint; no move is labelled encounter-legal.
/// </summary>
public sealed class MovePickerPage : ContentPage
{
    private const int MaxVisible = 35;
    private readonly int maxMove;
    private readonly bool isRetail;
    private readonly Action<ushort> selected;
    private readonly MoveSuggestions.Reference reference;
    private readonly SearchBar search = new() { Placeholder = "Search move name or ID" };
    private readonly Label resultCount = new() { FontSize = 13 };
    private readonly VerticalStackLayout results = new() { Spacing = 6 };
    private readonly Button showMore = PokemonTheme.SecondaryButton("Show 35 more moves");
    private int visibleLimit = MaxVisible;

    public MovePickerPage(int maxMove, ushort currentMove, Action<ushort> selected,
        ushort species = 0, byte form = 0, int currentLevel = 100, bool isRetail = false)
    {
        this.maxMove = maxMove;
        this.isRetail = isRetail;
        this.selected = selected;
        reference = isRetail
            ? MoveSuggestions.GetRetail(species, form, currentLevel, maxMove)
            : MoveSuggestions.Get(species, form, currentLevel, maxMove);
        Title = "Pokédex • Choose move";
        BackgroundColor = PokemonTheme.Background;
        search.TextChanged += (_, _) => { visibleLimit = MaxVisible; RefreshResults(); };
        showMore.Clicked += (_, _) => { visibleLimit += MaxVisible; RefreshResults(); };

        var infoText = isRetail
            ? "Original Brilliant Diamond level-up moves at the selected level are shown first, followed by native BDSP move references. These are learnset suggestions, not proof of a legal encounter or obtainable move."
            : reference.IsOfficialLumiData
            ? "Green moves come from Team Luminescent's 2.2F Pokédex game data (level-up, TM, egg, tutor). Level-up moves at your level appear first. This does not prove encounter legality."
            : reference.HasSource
                ? $"Green moves use {reference.SourceName} suggestions because 2.2F source data is missing for this form. These suggestions are NOT verified Luminescent learnsets."
                : "No move learnset was found for this species/form. All moves remain searchable, but no move is confirmed learnable.";

        var layout = new Grid { Padding = new Thickness(14), RowSpacing = 8 };
        for (int i = 0; i < 5; i++)
            layout.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        layout.RowDefinitions.Add(new RowDefinition { Height = GridLength.Star });
        layout.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        layout.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Star });

        View[] rows =
        [
            PokemonTheme.Panel(new VerticalStackLayout
            {
                Spacing = 5,
                Children =
                {
                    PokemonTheme.Eyebrow("MOVE LIBRARY"),
                    PokemonTheme.Heading($"Current: {PokemonText.Move(currentMove)}", 17),
                }
            }),
            PokemonTheme.Hint(infoText),
            PokemonTheme.Hint(isRetail ? "Search by move name or ID." :
                "Level-up means available at this level. Reference includes later-level, TM, egg and tutor moves; green does not mean a default move or legal encounter. Search by name or ID."),
            search,
            resultCount,
            new ScrollView { Content = results },
            showMore,
        ];
        for (int i = 0; i < rows.Length; i++)
        {
            Grid.SetRow(rows[i], i);
            layout.Children.Add(rows[i]);
        }
        Content = layout;
        RefreshResults();
    }

    private void RefreshResults()
    {
        results.Children.Clear();
        string query = search.Text?.Trim() ?? string.Empty;
        // A stable tiered order keeps relevant level-up moves up top, then
        // possible TM/egg/future-level sources, then the rest of the catalogue.
        var matches = Enumerable.Range(0, maxMove + 1)
            .Where(id => query.Length == 0 ||
                PokemonText.Move((ushort)id).Contains(query, StringComparison.OrdinalIgnoreCase) ||
                id.ToString().Contains(query, StringComparison.OrdinalIgnoreCase))
            .OrderBy(id => reference.Rank((ushort)id))
            .ThenBy(id => id)
            .ToArray();

        foreach (int id in matches.Take(visibleLimit))
        {
            ushort move = (ushort)id;
            int rank = reference.Rank(move);
            string prefix = rank switch { 0 => "✓ Level-up", 1 => "✓ Reference", _ => "✦" };
            var button = PokemonTheme.SecondaryButton($"{prefix}  {PokemonText.Move(move)}  (#{id})");
            if (rank < 2)
            {
                button.BackgroundColor = Color.FromArgb("#204A3C");
                button.TextColor = PokemonTheme.Green;
            }
            button.Clicked += async (_, _) =>
            {
                selected(move);
                await Navigation.PopAsync();
            };
            results.Children.Add(button);
        }
        resultCount.Text = $"Matches: {matches.Length}  •  Showing: {Math.Min(matches.Length, visibleLimit)}";
        showMore.IsVisible = visibleLimit < matches.Length;
        showMore.Text = $"Show {Math.Min(MaxVisible, Math.Max(0, matches.Length - visibleLimit))} more moves";
        if (matches.Length == 0)
            results.Children.Add(PokemonTheme.Hint("No matching moves."));
    }
}
