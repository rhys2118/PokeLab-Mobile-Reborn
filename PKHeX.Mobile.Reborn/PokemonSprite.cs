using Microsoft.Maui.Controls;
using PKHeX.Core;

namespace PKHeX.Mobile.Reborn;

/// <summary>Exact local form sprites bundled from the user-provided PKLumiHex assets.
/// Missing alternate-form artwork is NEVER replaced by an ordinary species sprite.</summary>
public static class PokemonSprite
{
    public sealed record SpriteArt(ImageSource? Source, string Caption)
    {
        public bool HasArtwork => Source is not null;
    }

    private static readonly Dictionary<(ushort Species, byte Form, bool Shiny), string> FormSprites = new()
    {
        [(19, 1, false)] = "lumi_form_19_1_art.png",
        [(19, 1, true)] = "lumi_form_19_1_shiny.png",
        [(20, 1, false)] = "lumi_form_20_1_art.png",
        [(20, 1, true)] = "lumi_form_20_1_shiny.png",
        [(25, 1, false)] = "lumi_form_25_1_art.png",
        [(25, 1, true)] = "lumi_form_25_1_shiny.png",
        [(25, 2, false)] = "lumi_form_25_2_art.png",
        [(25, 2, true)] = "lumi_form_25_2_shiny.png",
        [(25, 3, false)] = "lumi_form_25_3_art.png",
        [(25, 3, true)] = "lumi_form_25_3_shiny.png",
        [(25, 4, false)] = "lumi_form_25_4_art.png",
        [(25, 4, true)] = "lumi_form_25_4_shiny.png",
        [(25, 5, false)] = "lumi_form_25_5_art.png",
        [(25, 5, true)] = "lumi_form_25_5_shiny.png",
        [(25, 6, false)] = "lumi_form_25_6_art.png",
        [(25, 6, true)] = "lumi_form_25_6_shiny.png",
        [(26, 1, false)] = "lumi_form_26_1_art.png",
        [(26, 1, true)] = "lumi_form_26_1_shiny.png",
        [(27, 1, false)] = "lumi_form_27_1_art.png",
        [(27, 1, true)] = "lumi_form_27_1_shiny.png",
        [(28, 1, false)] = "lumi_form_28_1_art.png",
        [(28, 1, true)] = "lumi_form_28_1_shiny.png",
        [(37, 1, false)] = "lumi_form_37_1_art.png",
        [(37, 1, true)] = "lumi_form_37_1_shiny.png",
        [(38, 1, false)] = "lumi_form_38_1_art.png",
        [(38, 1, true)] = "lumi_form_38_1_shiny.png",
        [(50, 1, false)] = "lumi_form_50_1_art.png",
        [(50, 1, true)] = "lumi_form_50_1_shiny.png",
        [(51, 1, false)] = "lumi_form_51_1_art.png",
        [(51, 1, true)] = "lumi_form_51_1_shiny.png",
        [(52, 1, false)] = "lumi_form_52_1_art.png",
        [(52, 1, true)] = "lumi_form_52_1_shiny.png",
        [(52, 2, false)] = "lumi_form_52_2_art.png",
        [(52, 2, true)] = "lumi_form_52_2_shiny.png",
        [(53, 1, false)] = "lumi_form_53_1_art.png",
        [(53, 1, true)] = "lumi_form_53_1_shiny.png",
        [(74, 1, false)] = "lumi_form_74_1_art.png",
        [(74, 1, true)] = "lumi_form_74_1_shiny.png",
        [(75, 1, false)] = "lumi_form_75_1_art.png",
        [(75, 1, true)] = "lumi_form_75_1_shiny.png",
        [(76, 1, false)] = "lumi_form_76_1_art.png",
        [(76, 1, true)] = "lumi_form_76_1_shiny.png",
        [(77, 1, false)] = "lumi_form_77_1_art.png",
        [(77, 1, true)] = "lumi_form_77_1_shiny.png",
        [(78, 1, false)] = "lumi_form_78_1_art.png",
        [(78, 1, true)] = "lumi_form_78_1_shiny.png",
        [(79, 1, false)] = "lumi_form_79_1_art.png",
        [(79, 1, true)] = "lumi_form_79_1_shiny.png",
        [(80, 1, false)] = "lumi_form_80_1_art.png",
        [(80, 1, true)] = "lumi_form_80_1_shiny.png",
        [(83, 1, false)] = "lumi_form_83_1_art.png",
        [(83, 1, true)] = "lumi_form_83_1_shiny.png",
        [(88, 1, false)] = "lumi_form_88_1_art.png",
        [(88, 1, true)] = "lumi_form_88_1_shiny.png",
        [(89, 1, false)] = "lumi_form_89_1_art.png",
        [(89, 1, true)] = "lumi_form_89_1_shiny.png",
        [(103, 1, false)] = "lumi_form_103_1_art.png",
        [(103, 1, true)] = "lumi_form_103_1_shiny.png",
        [(105, 1, false)] = "lumi_form_105_1_art.png",
        [(105, 1, true)] = "lumi_form_105_1_shiny.png",
        [(110, 1, false)] = "lumi_form_110_1_art.png",
        [(110, 1, true)] = "lumi_form_110_1_shiny.png",
        [(122, 1, false)] = "lumi_form_122_1_art.png",
        [(122, 1, true)] = "lumi_form_122_1_shiny.png",
        [(133, 1, false)] = "lumi_form_133_1_art.png",
        [(133, 1, true)] = "lumi_form_133_1_shiny.png",
        [(172, 1, false)] = "lumi_form_172_1_art.png",
        [(172, 1, true)] = "lumi_form_172_1_shiny.png",
        [(201, 1, false)] = "lumi_form_201_1_art.png",
        [(201, 1, true)] = "lumi_form_201_1_shiny.png",
        [(201, 2, false)] = "lumi_form_201_2_art.png",
        [(201, 2, true)] = "lumi_form_201_2_shiny.png",
        [(201, 3, false)] = "lumi_form_201_3_art.png",
        [(201, 3, true)] = "lumi_form_201_3_shiny.png",
        [(201, 4, false)] = "lumi_form_201_4_art.png",
        [(201, 4, true)] = "lumi_form_201_4_shiny.png",
        [(201, 5, false)] = "lumi_form_201_5_art.png",
        [(201, 5, true)] = "lumi_form_201_5_shiny.png",
        [(201, 6, false)] = "lumi_form_201_6_art.png",
        [(201, 6, true)] = "lumi_form_201_6_shiny.png",
        [(201, 7, false)] = "lumi_form_201_7_art.png",
        [(201, 7, true)] = "lumi_form_201_7_shiny.png",
        [(201, 8, false)] = "lumi_form_201_8_art.png",
        [(201, 8, true)] = "lumi_form_201_8_shiny.png",
        [(201, 9, false)] = "lumi_form_201_9_art.png",
        [(201, 9, true)] = "lumi_form_201_9_shiny.png",
        [(201, 10, false)] = "lumi_form_201_10_art.png",
        [(201, 10, true)] = "lumi_form_201_10_shiny.png",
        [(201, 11, false)] = "lumi_form_201_11_art.png",
        [(201, 11, true)] = "lumi_form_201_11_shiny.png",
        [(201, 12, false)] = "lumi_form_201_12_art.png",
        [(201, 12, true)] = "lumi_form_201_12_shiny.png",
        [(201, 13, false)] = "lumi_form_201_13_art.png",
        [(201, 13, true)] = "lumi_form_201_13_shiny.png",
        [(201, 14, false)] = "lumi_form_201_14_art.png",
        [(201, 14, true)] = "lumi_form_201_14_shiny.png",
        [(201, 15, false)] = "lumi_form_201_15_art.png",
        [(201, 15, true)] = "lumi_form_201_15_shiny.png",
        [(201, 16, false)] = "lumi_form_201_16_art.png",
        [(201, 16, true)] = "lumi_form_201_16_shiny.png",
        [(201, 17, false)] = "lumi_form_201_17_art.png",
        [(201, 17, true)] = "lumi_form_201_17_shiny.png",
        [(201, 18, false)] = "lumi_form_201_18_art.png",
        [(201, 18, true)] = "lumi_form_201_18_shiny.png",
        [(201, 19, false)] = "lumi_form_201_19_art.png",
        [(201, 19, true)] = "lumi_form_201_19_shiny.png",
        [(201, 20, false)] = "lumi_form_201_20_art.png",
        [(201, 20, true)] = "lumi_form_201_20_shiny.png",
        [(201, 21, false)] = "lumi_form_201_21_art.png",
        [(201, 21, true)] = "lumi_form_201_21_shiny.png",
        [(201, 22, false)] = "lumi_form_201_22_art.png",
        [(201, 22, true)] = "lumi_form_201_22_shiny.png",
        [(201, 23, false)] = "lumi_form_201_23_art.png",
        [(201, 23, true)] = "lumi_form_201_23_shiny.png",
        [(201, 24, false)] = "lumi_form_201_24_art.png",
        [(201, 24, true)] = "lumi_form_201_24_shiny.png",
        [(201, 25, false)] = "lumi_form_201_25_art.png",
        [(201, 25, true)] = "lumi_form_201_25_shiny.png",
        [(201, 26, false)] = "lumi_form_201_26_art.png",
        [(201, 26, true)] = "lumi_form_201_26_shiny.png",
        [(201, 27, false)] = "lumi_form_201_27_art.png",
        [(201, 27, true)] = "lumi_form_201_27_shiny.png",
    };

    // Team Lumi's published 2.2F Pokédex assets. These are URL references:
    // the app does not redistribute Team Lumi images. Only exact filenames
    // checked in the published pkm/shinypkm listings are listed here.
    // Network access is required for these fallback portraits.
    private static readonly Dictionary<(ushort Species, byte Form), (string Normal, string Shiny)> TeamLumiArt = new()
    {
        // Regional portraits verified in the pinned Team Lumi 2.2F asset tree.
        [(58, 1)] = ("pm0058_01_00_00_L.webp", "pm0058_01_01_L.webp"),
        [(59, 1)] = ("pm0059_01_00_00_L.webp", "pm0059_01_01_L.webp"),
        [(100, 1)] = ("pm0100_01_00_00_L.webp", "pm0100_01_21_L.webp"),
        [(101, 1)] = ("pm0101_01_00_00_L.webp", "pm0101_01_21_L.webp"),
        [(157, 1)] = ("pm0157_01_00_00_L.webp", "pm0157_01_01_L.webp"),
        [(199, 1)] = ("pm0199_01_00_00_L.webp", "pm0199_01_01_L.webp"),
        [(211, 1)] = ("pm0211_01_00_00_L.webp", "pm0211_01_01_L.webp"),
        [(215, 1)] = ("pm0215_01_00_00_L.webp", "pm0215_01_01_L.webp"),
        [(222, 1)] = ("pm0222_01_00_00_L.webp", "pm0222_01_01_L.webp"),
        [(263, 1)] = ("pm0263_01_00_00_L.webp", "pm0263_01_01_L.webp"),
        [(264, 1)] = ("pm0264_01_00_00_L.webp", "pm0264_01_01_L.webp"),
        [(3, 3)] = ("pm0003_03_00_00_L.webp", "pm0003_03_01_L.webp"),
        [(6, 4)] = ("pm0006_04_00_00_L.webp", "pm0006_04_01_L.webp"),
        [(9, 3)] = ("pm0009_03_00_00_L.webp", "pm0009_03_01_L.webp"),
        [(94, 3)] = ("pm0094_03_00_00_L.webp", "pm0094_03_01_L.webp"),
        [(95, 1)] = ("pm0095_01_00_00_L.webp", "pm0095_01_01_L.webp"),
        [(133, 3)] = ("pm0133_03_00_00_L.webp", "pm0133_03_01_L.webp"),
        [(150, 3)] = ("pm0150_03_00_00_L.webp", "pm0150_03_21_L.webp"),
        [(150, 4)] = ("pm0150_04_00_00_L.webp", "pm0150_04_21_L.webp"),
        [(172, 1)] = ("pm0172_01_00_00_L.webp", "pm0172_01_11_L.webp"),
        [(386, 1)] = ("pm0386_01_00_00_L.webp", "pm0386_01_21_L.webp"),
        [(386, 2)] = ("pm0386_02_00_00_L.webp", "pm0386_02_21_L.webp"),
        [(386, 3)] = ("pm0386_03_00_00_L.webp", "pm0386_03_21_L.webp"),
        [(412, 1)] = ("pm0412_01_00_00_L.webp", "pm0412_01_01_L.webp"),
        [(412, 2)] = ("pm0412_02_00_00_L.webp", "pm0412_02_01_L.webp"),
        [(413, 1)] = ("pm0413_01_00_00_L.webp", "pm0413_01_11_L.webp"),
        [(413, 2)] = ("pm0413_02_00_00_L.webp", "pm0413_02_11_L.webp"),
        [(422, 1)] = ("pm0422_01_00_00_L.webp", "pm0422_01_01_L.webp"),
        [(423, 1)] = ("pm0423_01_00_00_L.webp", "pm0423_01_01_L.webp"),
        [(479, 1)] = ("pm0479_01_00_00_L.webp", "pm0479_01_21_L.webp"),
        [(479, 2)] = ("pm0479_02_00_00_L.webp", "pm0479_02_21_L.webp"),
        [(479, 3)] = ("pm0479_03_00_00_L.webp", "pm0479_03_21_L.webp"),
        [(479, 4)] = ("pm0479_04_00_00_L.webp", "pm0479_04_21_L.webp"),
        [(479, 5)] = ("pm0479_05_00_00_L.webp", "pm0479_05_21_L.webp"),
        [(487, 1)] = ("pm0487_01_00_00_L.webp", "pm0487_01_21_L.webp"),
        [(492, 1)] = ("pm0492_01_00_00_L.webp", "pm0492_01_21_L.webp"),
    };

    public static SpriteArt Resolve(ushort species, byte form, bool shiny)
    {
        if (form == 0)
        {
            string shinyPart = shiny ? "shiny/" : string.Empty;
            return new SpriteArt(ImageSource.FromUri(new Uri(
                $"https://raw.githubusercontent.com/PokeAPI/sprites/master/sprites/pokemon/{shinyPart}{species}.png")),
                shiny ? "Base form • shiny sprite" : "Base form");
        }

        string name = LumiCompatibility.FormLabel(species, form);
        if (LumiCompatibility.IsReviewedForm(species, form) &&
            FormSprites.TryGetValue((species, form, shiny), out string? file))
            return new SpriteArt(ImageSource.FromFile(file), $"{name}" + (shiny ? " ✨" : ""));

        if (LumiCompatibility.IsReviewedForm(species, form) &&
            TeamLumiArt.TryGetValue((species, form), out var asset))
        {
            string folder = shiny ? "shinypkm" : "pkm";
            string filename = shiny ? asset.Shiny : asset.Normal;
            // New regional assets are pinned to the same revision as the 2.2F move data.
            string revision = form == 1 && species is (58 or 59 or 100 or 101 or 157 or 199 or 211 or 215 or 222 or 263 or 264)
                ? "0f60f128e28c8c365bdec025cbe18d8d39d9ba06" : "main";
            string url = $"https://raw.githubusercontent.com/TeamLumi/luminescent-team/{revision}/static/img/{folder}/{filename}";
            return new SpriteArt(ImageSource.FromUri(new Uri(url)),
                $"{name} • Team Lumi artwork" + (shiny ? " ✨" : ""));
        }

        string reason = !LumiCompatibility.IsReviewedForm(species, form)
            ? "Unverified form: artwork intentionally hidden"
            : shiny ? "No verified shiny form sprite available"
            : "No verified artwork for this special form";
        return new SpriteArt(null, $"{name} • {reason}");
    }

    public static SpriteArt Resolve(PKM pokemon) =>
        Resolve(pokemon.Species, pokemon.Form, pokemon.IsShiny);

    public static ImageSource? For(PKM pokemon) => Resolve(pokemon).Source;

    public static View CreateView(PKM pokemon, double width, double height)
    {
        var art = Resolve(pokemon);
        if (art.Source is not null)
            return new Image { Source = art.Source, WidthRequest = width, HeightRequest = height,
                Aspect = Aspect.AspectFit, HorizontalOptions = LayoutOptions.Center };
        return new PokeBallIcon(Math.Min(width, height)) { Opacity = 0.72 };
    }
}
