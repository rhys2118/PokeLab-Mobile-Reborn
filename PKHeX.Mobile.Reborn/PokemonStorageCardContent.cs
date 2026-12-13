using Microsoft.Maui.Controls;
using Microsoft.Maui.Graphics;
using PKHeX.Core;

namespace PKHeX.Mobile.Reborn;

/// <summary>
/// The same occupied Pokémon card composition for Luminescent PB8LUMI and
/// original Brilliant Diamond PB8. Editing and save handling are intentionally
/// separate, while sprite, metadata, shiny and type presentation are identical.
/// </summary>
public static class PokemonStorageCardContent
{
    public static VerticalStackLayout CreateOccupied(PKM pokemon, bool compact,
        bool hasDraft, string? formLabel = null)
    {
        var body = new VerticalStackLayout
        {
            Spacing = compact ? 2 : 3,
            HorizontalOptions = LayoutOptions.Fill,
        };
        body.Children.Add(PokemonSprite.CreateView(pokemon,
            compact ? 57 : 72, compact ? 52 : 68));
        if (pokemon.Form != 0 && !string.IsNullOrWhiteSpace(formLabel))
            body.Children.Add(new Label
            {
                Text = formLabel,
                FontSize = 10,
                TextColor = PokemonTheme.Yellow,
                HorizontalTextAlignment = TextAlignment.Center,
                MaxLines = 2,
            });
        body.Children.Add(new Label
        {
            Text = PokemonText.Name(pokemon),
            FontSize = 13,
            FontAttributes = FontAttributes.Bold,
            HorizontalTextAlignment = TextAlignment.Center,
            LineBreakMode = LineBreakMode.TailTruncation,
            MaxLines = 1,
        });
        var metadata = new HorizontalStackLayout
        {
            Spacing = compact ? 2 : 4,
            HorizontalOptions = LayoutOptions.Center,
        };
        metadata.Children.Add(new Label
        {
            Text = $"#{pokemon.Species:000} · Lv.{pokemon.CurrentLevel}",
            FontSize = 11,
            TextColor = PokemonTheme.Muted,
            VerticalTextAlignment = TextAlignment.Center,
        });
        if (pokemon.IsShiny)
            metadata.Children.Add(new Label
            {
                Text = "✦",
                FontSize = 13,
                TextColor = PokemonTheme.Yellow,
                VerticalTextAlignment = TextAlignment.Center,
            });
        if (hasDraft)
            metadata.Children.Add(new Label
            {
                Text = "✎",
                FontSize = 12,
                TextColor = PokemonTheme.Green,
                VerticalTextAlignment = TextAlignment.Center,
            });
        body.Children.Add(metadata);
        var types = new HorizontalStackLayout
        {
            Spacing = 4,
            HorizontalOptions = LayoutOptions.Center,
        };
        int type1 = pokemon.PersonalInfo.Type1;
        int type2 = pokemon.PersonalInfo.Type2;
        types.Children.Add(PokemonTheme.TypeChip(type1));
        if (type1 != type2)
            types.Children.Add(PokemonTheme.TypeChip(type2));
        body.Children.Add(types);
        return body;
    }
}
