using Microsoft.Maui.Controls;
using PKHeX.Core;

namespace PKHeX.Mobile.Reborn;

/// <summary>
/// Gallery-only sprite resolution. The editor's existing exact-form rules
/// remain unchanged. Base species use PokeAPI's much wider HOME artwork set;
/// verified flower forms use exact Pokémon Showdown pixel sprites.
/// Other unfamiliar form codes show *labelled base art*, never claim to
/// depict the actual alternate form. Images require an Internet connection.
/// </summary>
internal static class MysteryGiftArtwork
{
    public sealed record Art(ImageSource? Source, string Caption, bool Exact);

    private const string Home = "https://raw.githubusercontent.com/PokeAPI/sprites/master/sprites/pokemon/other/home/";
    private const string Showdown = "https://play.pokemonshowdown.com/sprites/";

    private static readonly Dictionary<ushort, string> FlowerSpecies = new()
    {
        [669] = "flabebe", [670] = "floette", [671] = "florges",
    };
    private static readonly string[] FlowerColours = ["red", "yellow", "orange", "blue", "white"];

    public static Art Resolve(MysteryGift gift)
    {
        if (!gift.IsEntity || gift.Species == 0)
            return new Art(null, gift.IsItem ? "🎁 Item gift" : "🎁 Event card", false);
        ushort species = gift.Species;
        byte form = gift.Form;
        bool shiny = gift.IsShiny;
        if (form == 0)
        {
            // Use lightweight classic sprites where they exist. HOME fills
            // the later-generation coverage gap (e.g. Flabébé and Gen 9).
            string baseUrl = species < 650
                ? "https://raw.githubusercontent.com/PokeAPI/sprites/master/sprites/pokemon/" +
                  (shiny ? "shiny/" : "") + species + ".png"
                : Home + (shiny ? "shiny/" : "") + species + ".png";
            return new Art(FromUrl(baseUrl), "Species artwork (online)", true);
        }

        // The flower colour indexes are stable for Flabébé / Floette / Florges.
        if (FlowerSpecies.TryGetValue(species, out string? flower) && form < FlowerColours.Length)
        {
            string folder = shiny ? "gen5-shiny" : "gen5";
            string name = flower + "-" + FlowerColours[form];
            return new Art(FromUrl($"{Showdown}{folder}/{name}.png"),
                $"{FlowerColours[form]} flower sprite (online)", true);
        }

        // Keep the app's pre-verified local/TeamLumi special-form artwork.
        var reviewed = PokemonSprite.Resolve(species, form, shiny);
        if (reviewed.Source is not null)
            return new Art(reviewed.Source, reviewed.Caption, true);

        // A base-species image is useful for navigation but MUST NOT be
        // presented as if it depicts the exact unverified event form.
        return new Art(FromUrl(Home + (shiny ? "shiny/" : "") + species + ".png"),
            $"Base species illustration only · gift form {form} not pictured", false);
    }

    private static ImageSource FromUrl(string address) => ImageSource.FromUri(new Uri(address));
}
