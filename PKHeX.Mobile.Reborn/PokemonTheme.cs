using Microsoft.Maui.Controls;
using Microsoft.Maui.Controls.Shapes;
using Microsoft.Maui.Graphics;

namespace PKHeX.Mobile.Reborn;

/// <summary>
/// A Pokédex-inspired, high-contrast theme built entirely from MAUI controls.
/// No proprietary artwork, fonts, or downloaded UI assets are required.
/// </summary>
public static class PokemonTheme
{
    public static readonly Color Background = Color.FromArgb("#101B2B");
    public static readonly Color PanelColor = Color.FromArgb("#1C3046");
    public static readonly Color Inset = Color.FromArgb("#152539");
    public static readonly Color BorderColor = Color.FromArgb("#35536B");
    public static readonly Color Scarlet = Color.FromArgb("#D94647");
    public static readonly Color ScarletDark = Color.FromArgb("#A92C37");
    public static readonly Color Yellow = Color.FromArgb("#FFD363");
    public static readonly Color Cream = Color.FromArgb("#F5F1E8");
    public static readonly Color Muted = Color.FromArgb("#B1C3D3");
    public static readonly Color Green = Color.FromArgb("#79D4A3");
    public static readonly Color White = Colors.White;

    private static Style MakeStyle(Type type, params Setter[] setters)
    {
        var result = new Style(type);
        foreach (var setter in setters)
            result.Setters.Add(setter);
        return result;
    }

    public static ResourceDictionary CreateResources() => new()
    {
        MakeStyle(typeof(Label), new Setter { Property = Label.TextColorProperty, Value = Cream }),
        MakeStyle(typeof(Button),
            new Setter { Property = Button.TextColorProperty, Value = Cream },
            new Setter { Property = Button.BackgroundColorProperty, Value = PanelColor },
            new Setter { Property = Button.CornerRadiusProperty, Value = 13 },
            new Setter { Property = Button.FontSizeProperty, Value = 16 },
            new Setter { Property = Button.MinimumHeightRequestProperty, Value = 56 }),
        MakeStyle(typeof(Entry),
            new Setter { Property = Entry.TextColorProperty, Value = Cream },
            new Setter { Property = Entry.PlaceholderColorProperty, Value = Muted },
            new Setter { Property = Entry.BackgroundColorProperty, Value = Inset }),
        MakeStyle(typeof(Picker),
            new Setter { Property = Picker.TextColorProperty, Value = Cream },
            new Setter { Property = Picker.TitleColorProperty, Value = Muted },
            new Setter { Property = Picker.BackgroundColorProperty, Value = Inset }),
        MakeStyle(typeof(SearchBar),
            new Setter { Property = SearchBar.TextColorProperty, Value = Cream },
            new Setter { Property = SearchBar.PlaceholderColorProperty, Value = Muted },
            new Setter { Property = SearchBar.BackgroundColorProperty, Value = PanelColor }),
    };

    public static Border Panel(View content, Color? background = null, Color? stroke = null, int padding = 15) => new()
    {
        BackgroundColor = background ?? PanelColor,
        Stroke = new SolidColorBrush(stroke ?? BorderColor),
        StrokeThickness = 1,
        StrokeShape = new RoundRectangle { CornerRadius = new CornerRadius(19) },
        Padding = new Thickness(padding),
        Content = content,
    };

    public static Label Eyebrow(string text) => new()
    {
        Text = text.ToUpperInvariant(),
        FontSize = 11,
        CharacterSpacing = 1.4,
        FontAttributes = FontAttributes.Bold,
        TextColor = Yellow,
    };

    public static Label Heading(string text, double size = 21) => new()
    {
        Text = text,
        FontSize = size,
        FontAttributes = FontAttributes.Bold,
        TextColor = Cream,
    };

    public static Label Hint(string text) => new()
    {
        Text = text,
        FontSize = 12,
        TextColor = Muted,
        LineBreakMode = LineBreakMode.WordWrap,
    };

    public static Button PrimaryButton(string label) => new()
    {
        Text = label,
        BackgroundColor = Scarlet,
        TextColor = Colors.White,
        FontAttributes = FontAttributes.Bold,
        CornerRadius = 13,
        MinimumHeightRequest = 64,
    };

    public static Button SecondaryButton(string label) => new()
    {
        Text = label,
        BackgroundColor = Inset,
        TextColor = Cream,
        CornerRadius = 13,
        MinimumHeightRequest = 60,
    };

    public static Image BrandLogo(double height = 58) => new()
    {
        Source = ImageSource.FromFile("pokelab_logo.png"),
        HeightRequest = height,
        Aspect = Aspect.AspectFit,
        HorizontalOptions = LayoutOptions.Center,
    };

    public static Border Chip(string label, Color color) => new()
    {
        Padding = new Thickness(9, 3),
        BackgroundColor = color,
        StrokeThickness = 0,
        StrokeShape = new RoundRectangle { CornerRadius = new CornerRadius(9) },
        Content = new Label
        {
            Text = label,
            TextColor = Colors.White,
            FontSize = 10,
            FontAttributes = FontAttributes.Bold,
            HorizontalTextAlignment = TextAlignment.Center,
        },
    };

    // PKHeX type ordering: Normal, Fighting, Flying, Poison, Ground, Rock,
    // Bug, Ghost, Steel, Fire, Water, Grass, Electric, Psychic, Ice, Dragon, Dark, Fairy.
    private static readonly string[] TypeNames =
    ["NORMAL", "FIGHT", "FLYING", "POISON", "GROUND", "ROCK", "BUG", "GHOST", "STEEL",
     "FIRE", "WATER", "GRASS", "ELECTRIC", "PSYCHIC", "ICE", "DRAGON", "DARK", "FAIRY"];

    private static readonly Color[] TypeColors =
    [Color.FromArgb("#828A98"), Color.FromArgb("#BD6155"), Color.FromArgb("#718ED6"),
     Color.FromArgb("#9867B4"), Color.FromArgb("#B69164"), Color.FromArgb("#A18B67"),
     Color.FromArgb("#7F9F46"), Color.FromArgb("#756BB0"), Color.FromArgb("#719AAB"),
     Color.FromArgb("#D46B44"), Color.FromArgb("#548FCB"), Color.FromArgb("#64A76D"),
     Color.FromArgb("#D7B548"), Color.FromArgb("#BA719C"), Color.FromArgb("#67B6BF"),
     Color.FromArgb("#6A78C2"), Color.FromArgb("#665E81"), Color.FromArgb("#D989B3")];

    public static Border TypeChip(int type)
    {
        if (type < 0 || type >= TypeNames.Length)
            return Chip("UNKNOWN", BorderColor);
        return Chip(TypeNames[type], TypeColors[type]);
    }
}
