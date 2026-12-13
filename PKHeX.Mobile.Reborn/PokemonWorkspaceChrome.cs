using Microsoft.Maui.Controls;
using Microsoft.Maui.Controls.Shapes;
using Microsoft.Maui.Graphics;
using PKHeX.Core;

namespace PKHeX.Mobile.Reborn;

/// <summary>
/// One branded PokéLab storage chrome shared by the Luminescent and native
/// Brilliant Diamond save profiles. Never render a different app-level
/// navigation bar merely because the underlying save type changed.
/// </summary>
public static class PokemonWorkspaceChrome
{
    public static Grid CreateHeader(Button menuButton, Label profileCaption, Color? profileAccent = null)
    {
        var accent = profileAccent ?? PokemonTheme.ScarletDark;
        var topBar = new Grid
        {
            BackgroundColor = accent,
            ColumnSpacing = 10,
            Padding = new Thickness(11, 9),
            MinimumHeightRequest = 64,
        };
        topBar.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        topBar.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Star });
        menuButton.FontSize = 24;
        menuButton.WidthRequest = 54;
        menuButton.BackgroundColor = accent;
        SemanticProperties.SetDescription(menuButton, "Open PokéLab tools and settings");
        topBar.Children.Add(menuButton);
        var titleLabel = PokemonTheme.Heading("PokeLab Mobile Reborn", 21);
        titleLabel.LineBreakMode = LineBreakMode.TailTruncation;
        titleLabel.MaxLines = 1;
        var brandLabels = new VerticalStackLayout
        {
            Spacing = 1,
            VerticalOptions = LayoutOptions.Center,
            Children = { titleLabel, profileCaption },
        };
        Grid.SetColumn(brandLabels, 1);
        topBar.Children.Add(brandLabels);
        return topBar;
    }

    /// <summary>
    /// Shared slide-out drawer shell. Both game profiles mount the same
    /// dimmed backdrop, width, close control, spacing and scroll behavior.
    /// The actions themselves dispatch through the loaded save's safe session.
    /// </summary>
    public static VerticalStackLayout AttachDrawerShell(Grid overlay, Action close)
    {
        overlay.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(318) });
        overlay.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Star });
        var shade = new BoxView { BackgroundColor = Color.FromArgb("#B8000000") };
        Grid.SetColumnSpan(shade, 2);
        var dismiss = new TapGestureRecognizer();
        dismiss.Tapped += (_, _) => close();
        shade.GestureRecognizers.Add(dismiss);
        overlay.Children.Add(shade);
        var content = new VerticalStackLayout
        {
            Spacing = 10, Padding = new Thickness(15, 15, 15, 30),
        };
        var header = new Grid { ColumnSpacing = 8 };
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Star });
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var heading = PokemonTheme.Heading("Tools & Settings", 21);
        heading.VerticalOptions = LayoutOptions.Center;
        header.Children.Add(heading);
        var closeButton = PokemonTheme.SecondaryButton("✕");
        closeButton.WidthRequest = 48;
        closeButton.Clicked += (_, _) => close();
        SemanticProperties.SetDescription(closeButton, "Close navigation drawer");
        Grid.SetColumn(closeButton, 1);
        header.Children.Add(closeButton);
        content.Children.Add(header);
        var scroll = new ScrollView
        {
            BackgroundColor = PokemonTheme.PanelColor,
            Content = content,
            HorizontalOptions = LayoutOptions.Fill,
            VerticalOptions = LayoutOptions.Fill,
        };
        overlay.Children.Add(scroll);
        return content;
    }

    /// <summary>
    /// Shared non-modal glass menu surface. It sits inside the page overlay;
    /// only the menu card intercepts touch, leaving storage drags available.
    /// </summary>
    public static Border CreateActionPalette() => new()
    {
        BackgroundColor = Color.FromArgb("#E51B3047"),
        Stroke = new SolidColorBrush(Color.FromArgb("#99D7EAFB")),
        StrokeThickness = 1.2,
        StrokeShape = new RoundRectangle { CornerRadius = new CornerRadius(20) },
        Shadow = new Shadow
        {
            Brush = new SolidColorBrush(Color.FromArgb("#79061424")),
            Offset = new Point(0, 8), Radius = 18, Opacity = 0.8f,
        },
        Padding = new Thickness(10, 10), InputTransparent = false,
        HorizontalOptions = LayoutOptions.Start,
        VerticalOptions = LayoutOptions.Start,
        ZIndex = 9,
        IsVisible = false,
    };

    /// <summary>
    /// Populate the identical accessible action list for either game.
    /// A page retains responsibility for session safety and cancellation.
    /// </summary>
    public static void PopulateActionPalette(VerticalStackLayout items,
        string title, IEnumerable<string> actions, Action<string> onSelected)
    {
        items.Children.Clear();
        items.Children.Add(new Label
        {
            Text = title, TextColor = PokemonTheme.Yellow,
            FontSize = 13, FontAttributes = FontAttributes.Bold,
            MaxLines = 2, LineBreakMode = LineBreakMode.TailTruncation,
            Margin = new Thickness(8, 4, 8, 6),
        });
        foreach (string action in actions)
        {
            var selected = action;
            var button = new Button
            {
                Text = action,
                TextColor = PokemonTheme.Cream,
                BackgroundColor = Color.FromArgb("#554C6887"),
                FontSize = 14,
                HorizontalOptions = LayoutOptions.Fill,
                Padding = new Thickness(10, 4),
                CornerRadius = 12,
                MinimumHeightRequest = 44,
                HeightRequest = 44,
            };
            button.Clicked += (_, _) => onSelected(selected);
            SemanticProperties.SetDescription(button, selected);
            items.Children.Add(button);
        }
    }

    /// <summary>
    /// Full-height 48dp native drag-hover target with a small glass arrow,
    /// deliberately hidden outside an active PC drag gesture.
    /// </summary>
    public static Border CreateBoxEdge(string glyph) => new()
    {
        // Full-height native drop target, with a small floating glass marker
        // instead of the old solid yellow-outlined full-height arrow rail.
        // Keep the DropGestureRecognizer on this OUTER border: its whole 48dp
        // width remains an easy target as the Pokémon is dragged vertically.
        WidthRequest = 48,
        MinimumWidthRequest = 48,
        HorizontalOptions = glyph == "‹" ? LayoutOptions.Start : LayoutOptions.End,
        VerticalOptions = LayoutOptions.Fill,
        BackgroundColor = Color.FromArgb("#1822364C"),
        StrokeThickness = 0,
        IsVisible = false,
        ZIndex = 4,
        Content = new Border
        {
            WidthRequest = 40,
            HeightRequest = 98,
            InputTransparent = true,
            HorizontalOptions = LayoutOptions.Center,
            VerticalOptions = LayoutOptions.Center,
            Background = new LinearGradientBrush
            {
                StartPoint = new Point(0, 0),
                EndPoint = new Point(0.9, 1),
                GradientStops =
                {
                    new GradientStop { Color = Color.FromArgb("#D3445F78"), Offset = 0 },
                    new GradientStop { Color = Color.FromArgb("#D0223A53"), Offset = 1 },
                },
            },
            Stroke = new SolidColorBrush(Color.FromArgb("#A3D6E9F7")),
            StrokeThickness = 1,
            StrokeShape = new RoundRectangle { CornerRadius = new CornerRadius(19) },
            Shadow = new Shadow
            {
                Brush = new SolidColorBrush(Color.FromArgb("#66081429")),
                Offset = new Point(0, 4), Radius = 12, Opacity = 0.6f,
            },
            Content = new Label
            {
                Text = glyph,
                FontSize = 29,
                FontAttributes = FontAttributes.Bold,
                TextColor = Color.FromArgb("#ECF5FF"),
                HorizontalTextAlignment = TextAlignment.Center,
                VerticalTextAlignment = TextAlignment.Center,
                InputTransparent = true,
            },
        },
    };



    /// <summary>Both save profiles share exact size slider geometry.</summary>
    public static View CreateSizeSliderRow(Slider slider, Label rating)
    {
        var row = new Grid { ColumnSpacing = 8 };
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Star });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(143) });
        slider.HorizontalOptions = LayoutOptions.Fill;
        slider.VerticalOptions = LayoutOptions.Center;
        rating.LineBreakMode = LineBreakMode.WordWrap;
        Grid.SetColumn(rating, 1);
        row.Children.Add(slider);
        row.Children.Add(rating);
        return row;
    }

    public static string DescribeSizeScalar(byte value)
    {
        string category = PokeSizeUtil.GetSizeRating(value) switch
        {
            PokeSize.XS => "XS · Extra Small",
            PokeSize.S => "S · Small",
            PokeSize.AV => "M · Medium",
            PokeSize.L => "L · Large",
            PokeSize.XL => "XL · Extra Large",
            _ => "Unknown",
        };
        return $"{category}\n{value} / 255";
    }

    public static string DescribeDetailedSizeScalar(byte value)
    {
        string category = PokeSizeDetailedUtil.GetSizeRating(value) switch
        {
            PokeSizeDetailed.XXXS => "XXXS",
            PokeSizeDetailed.XXS => "XXS",
            PokeSizeDetailed.XS => "XS",
            PokeSizeDetailed.S => "S",
            PokeSizeDetailed.AV => "M · Medium",
            PokeSizeDetailed.L => "L",
            PokeSizeDetailed.XL => "XL",
            PokeSizeDetailed.XXL => "XXL",
            PokeSizeDetailed.XXXL => "XXXL",
            _ => "Unknown",
        };
        return $"{category}\n{value} / 255";
    }

    /// <summary>
    /// One Fold6 editor posture contract for BOTH save formats. Storage can
    /// have its own breakpoints, but a Pokémon editor must never change from
    /// left/right dossier to stacked forms merely because it is native PB8.
    /// Returns phone, tablet, book or flex.
    /// </summary>
    public static string GetEditorMode(double width, double height,
        double? hingeAngle, string preference)
    {
        bool landscape = width >= height;
        bool halfOpen = hingeAngle is >= 25 and <= 150;
        return preference switch
        {
            "Single column" => "phone",
            "Flex (top/bottom)" => height >= 360 ? "flex" : "phone",
            "Book (left/right)" => width >= 620 ? "book" : "phone",
            "Side by side" => width >= 620 ? "tablet" : "phone",
            _ => width < 500 ? "phone"
                : halfOpen ? (landscape ? "flex" : "book")
                : width >= 720 ? "tablet" : "phone",
        };
    }

    /// <summary>
    /// Identical editor tabs for both Pokémon formats. The current save
    /// profile supplies only its accent; a page supplies its own safe
    /// preview/edit callback.
    /// </summary>
    public static HorizontalStackLayout CreateEditorTabRow(
        Button[] buttons, Color accent, Func<int, Task> onSelected)
    {
        if (buttons.Length != 4)
            throw new ArgumentException("PokéLab editors have four sections.", nameof(buttons));
        string[] names = ["◉ INFO", "✦ STATS", "⚔ MOVES", "◇ EXTRA"];
        string[] descriptions =
        [
            "Pokémon information",
            "IVs, EVs, and battle stats",
            "Pokémon moves and PP",
            "Encounter and additional details",
        ];
        var row = new HorizontalStackLayout
        {
            Spacing = 7,
            Padding = new Thickness(10, 6),
        };
        for (int i = 0; i < buttons.Length; i++)
        {
            int selected = i;
            var tab = PokemonTheme.SecondaryButton(names[i]);
            tab.FontSize = 13;
            tab.MinimumHeightRequest = 52;
            tab.WidthRequest = 102;
            tab.CornerRadius = 15;
            SemanticProperties.SetDescription(tab, descriptions[i]);
            tab.Clicked += async (_, _) => await onSelected(selected);
            buttons[i] = tab;
            row.Children.Add(tab);
        }
        ApplyEditorTabSelection(buttons, 0, accent);
        return row;
    }

    /// <summary>
    /// Keep selection colour and unselected tint identical across both
    /// editor pages. No game save data is touched.
    /// </summary>
    public static void ApplyEditorTabSelection(Button[] buttons, int index, Color accent)
    {
        if ((uint)index >= (uint)buttons.Length)
            throw new ArgumentOutOfRangeException(nameof(index));
        for (int i = 0; i < buttons.Length; i++)
            buttons[i].BackgroundColor = i == index ? accent : PokemonTheme.PanelColor;
    }

    /// <summary>
    /// Consistent two-tab storage navigation. In one-handed phone mode this
    /// lives above the same Select / Trash / Undo management controls.
    /// </summary>
    public static Grid CreateStorageTabs(Button party, Button boxes)
    {
        var tabs = new Grid { ColumnSpacing = 7 };
        tabs.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Star });
        tabs.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Star });
        Grid.SetColumn(boxes, 1);
        tabs.Children.Add(party);
        tabs.Children.Add(boxes);
        return tabs;
    }

    /// <summary>
    /// The same reversible drag-to-trash target for both save profiles.
    /// Each page keeps its own validation, confirmation and undo handler.
    /// </summary>
    public static Border CreateTrashDropZone(Color? accent = null, bool compact = false)
    {
        int height = compact ? 54 : 64;
        return new Border
        {
            MinimumHeightRequest = height,
            Stroke = new SolidColorBrush(accent ?? PokemonTheme.Scarlet),
            StrokeThickness = compact ? 2 : 3,
            BackgroundColor = PokemonTheme.Inset,
            StrokeShape = new RoundRectangle { CornerRadius = new CornerRadius(14) },
            Padding = compact ? new Thickness(4, 6) : new Thickness(12, 14),
            Content = new Label
            {
                Text = compact ? "🗑 Trash Can" : "🗑 TRASH CAN · Drag Pokémon here",
                FontSize = compact ? 12 : 17,
                FontAttributes = FontAttributes.Bold,
                TextColor = PokemonTheme.Cream,
                HorizontalTextAlignment = TextAlignment.Center,
                VerticalTextAlignment = TextAlignment.Center,
            },
        };
    }

    public static Label CreateProfileCaption(string text) => new()
    {
        Text = text,
        FontSize = 10,
        TextColor = Colors.White,
        MaxLines = 1,
        LineBreakMode = LineBreakMode.TailTruncation,
    };
}
