using Microsoft.Maui.Controls;
using Microsoft.Maui.Controls.Shapes;
using Microsoft.Maui.Graphics;

namespace PKHeX.Mobile.Reborn;

/// <summary>
/// Build #11.9 branding update: a dedicated empty-slot page with a large,
/// foldable-friendly add-Pokémon call-to-action.
/// </summary>
public sealed class EmptySlotPage : ContentPage
{
    private readonly PokemonPreviewSession? session;
    private readonly SpearowVanillaSession? retailSession;
    private readonly Func<ushort, int, int, Task>? retailCreate;
    private readonly PokemonSlot location;
    private readonly Button addButton;
    private int selectedStartingLevel = 5;
    private int selectedStartingIV = 20;
    private bool busy;

    public EmptySlotPage(PokemonPreviewSession session, PokemonSlot location)
        : this(location, session, null, null) { }

    // One identical starting-level / IV selection page for both formats.
    // The supplied callback stages native PB8 through its own validated
    // session; the Luminescent PB8LUMI path remains unchanged.
    public EmptySlotPage(SpearowVanillaSession nativeSession, PokemonSlot location,
        Func<ushort, int, int, Task> selected)
        : this(location, null, nativeSession, selected) { }

    private EmptySlotPage(PokemonSlot location, PokemonPreviewSession? session,
        SpearowVanillaSession? nativeSession, Func<ushort, int, int, Task>? selected)
    {
        this.session = session;
        retailSession = nativeSession;
        retailCreate = selected;
        this.location = location;

        Title = $"Box {location.Box + 1}, slot {location.Slot + 1}";
        NavigationPage.SetHasNavigationBar(this, false);
        BackgroundColor = PokemonTheme.Background;
        // Both formats use this exact control tree; only accent and the
        // validated save backend differ.
        var accent = SpearowGameTheme.Banner(retailSession is null
            ? SaveExportNaming.GameProfile.LuminescentPlatinum
            : SaveExportNaming.GameProfile.BrilliantDiamond);

        var topBar = new Grid
        {
            BackgroundColor = accent,
            ColumnSpacing = 10,
            Padding = new Thickness(11, 9),
            MinimumHeightRequest = 64,
        };
        topBar.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        topBar.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Star });

        var backButton = PokemonTheme.SecondaryButton("←");
        backButton.WidthRequest = 54;
        backButton.BackgroundColor = accent;
        backButton.Clicked += async (_, _) => await Navigation.PopAsync();
        topBar.Children.Add(backButton);

        var heading = new VerticalStackLayout
        {
            Spacing = 2,
            VerticalOptions = LayoutOptions.Center,
            Children =
            {
                PokemonTheme.Heading($"Box {location.Box + 1}, slot {location.Slot + 1}", 19),
                PokemonTheme.Hint("Create or import a Pokémon for this empty storage slot."),
            }
        };
        Grid.SetColumn(heading, 1);
        topBar.Children.Add(heading);

        var emptyOrb = new Border
        {
            WidthRequest = 138,
            HeightRequest = 138,
            BackgroundColor = Color.FromArgb("#243248"),
            Stroke = new SolidColorBrush(PokemonTheme.BorderColor),
            StrokeThickness = 1.5,
            StrokeShape = new RoundRectangle { CornerRadius = new CornerRadius(69) },
            HorizontalOptions = LayoutOptions.Center,
            Content = new Grid
            {
                Children =
                {
                    new PokeBallIcon(86) { Opacity = 0.34, HorizontalOptions = LayoutOptions.Center, VerticalOptions = LayoutOptions.Center },
                    new Label
                    {
                        Text = "✦",
                        FontSize = 18,
                        TextColor = PokemonTheme.Muted,
                        Margin = new Thickness(88, 24, 0, 0),
                        HorizontalOptions = LayoutOptions.Center,
                        VerticalOptions = LayoutOptions.Start,
                    }
                }
            }
        };

        addButton = new Button
        {
            Text = "+ Add Pokémon",
            BackgroundColor = accent,
            TextColor = Colors.White,
            FontAttributes = FontAttributes.Bold,
            FontSize = 21,
            CornerRadius = 22,
            MinimumHeightRequest = 78,
        };
        addButton.Clicked += async (_, _) => await BeginCreatePokemon();

        var addCard = new Border
        {
            BackgroundColor = Color.FromArgb("#263B52"),
            Stroke = new SolidColorBrush(Color.FromArgb("#9FB2C9")),
            StrokeThickness = 2,
            StrokeShape = new RoundRectangle { CornerRadius = new CornerRadius(28) },
            Padding = new Thickness(16),
            Content = new VerticalStackLayout
            {
                Spacing = 14,
                Children =
                {
                    new Border
                    {
                        WidthRequest = 90,
                        HeightRequest = 90,
                        BackgroundColor = Color.FromArgb("#354A60"),
                        Stroke = new SolidColorBrush(Color.FromArgb("#9FB2C9")),
                        StrokeThickness = 2,
                        StrokeShape = new RoundRectangle { CornerRadius = new CornerRadius(24) },
                        HorizontalOptions = LayoutOptions.Center,
                        Content = new Label
                        {
                            Text = "+",
                            FontSize = 52,
                            FontAttributes = FontAttributes.Bold,
                            TextColor = Colors.White,
                            HorizontalTextAlignment = TextAlignment.Center,
                            VerticalTextAlignment = TextAlignment.Center,
                        }
                    },
                    addButton,
                    new Label
                    {
                        Text = "Create or import a Pokémon into this slot.",
                        TextColor = Color.FromArgb("#E5EDF6"),
                        FontSize = 15,
                        HorizontalTextAlignment = TextAlignment.Center,
                    }
                }
            }
        };

        var levelOptions = new Grid { ColumnSpacing = 7 };
        var levelButtons = new List<(int Value, Button Button)>();
        foreach (int value in new[] { 1, 5, 50 })
        {
            int choice = value;
            var button = PokemonTheme.SecondaryButton($"Lv. {value}");
            button.BackgroundColor = value == selectedStartingLevel ? accent : PokemonTheme.Inset;
            button.Clicked += (_, _) =>
            {
                selectedStartingLevel = choice;
                foreach (var option in levelButtons)
                    option.Button.BackgroundColor = option.Value == choice ? accent : PokemonTheme.Inset;
            };
            levelButtons.Add((value, button));
            levelOptions.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Star });
            Grid.SetColumn(button, levelButtons.Count - 1);
            levelOptions.Children.Add(button);
        }
        var ivOptions = new Grid { ColumnSpacing = 7 };
        var ivButtons = new List<(int Value, Button Button)>();
        foreach (int value in new[] { 20, 31 })
        {
            int choice = value;
            var button = PokemonTheme.SecondaryButton(value == 20 ? "Balanced IVs (20)" : "Perfect IVs (31)");
            button.BackgroundColor = value == selectedStartingIV ? accent : PokemonTheme.Inset;
            button.Clicked += (_, _) =>
            {
                selectedStartingIV = choice;
                foreach (var option in ivButtons)
                    option.Button.BackgroundColor = option.Value == choice ? accent : PokemonTheme.Inset;
            };
            ivButtons.Add((value, button));
            ivOptions.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Star });
            Grid.SetColumn(button, ivButtons.Count - 1);
            ivOptions.Children.Add(button);
        }
        var creationDefaults = PokemonTheme.Panel(new VerticalStackLayout
        {
            Spacing = 9,
            Children =
            {
                PokemonTheme.Eyebrow("Starting values for new Pokémon"),
                PokemonTheme.Hint("Starting level (also used as the placeholder met level)"),
                levelOptions,
                PokemonTheme.Hint("Initial value for all six IVs"),
                ivOptions,
                PokemonTheme.Hint("OT from your save • Poké Ball • base ability • 0 EVs • suggested moves where bundled reference data exists. Please review moves and encounter data; presets are NOT legality templates."),
            }
        }, PokemonTheme.Inset, PokemonTheme.BorderColor, 12);

        var content = new VerticalStackLayout
        {
            Spacing = 16,
            Padding = new Thickness(18, 14, 18, 22),
            Children =
            {
                PokemonTheme.BrandLogo(64),
                PokemonTheme.Panel(new VerticalStackLayout
                {
                    Spacing = 12,
                    Children =
                    {
                        emptyOrb,
                        new Label
                        {
                            Text = "Empty Slot",
                            FontSize = 29,
                            FontAttributes = FontAttributes.Bold,
                            TextColor = PokemonTheme.Cream,
                            HorizontalTextAlignment = TextAlignment.Center,
                        },
                        new Label
                        {
                            Text = "This storage slot doesn’t have a Pokémon yet.",
                            FontSize = 17,
                            TextColor = PokemonTheme.Muted,
                            HorizontalTextAlignment = TextAlignment.Center,
                        },
                        creationDefaults,
                        addCard,
                    }
                }, PokemonTheme.PanelColor, accent, 18),
                PokemonTheme.Hint("Tip: the new Pokémon stays as a RAM preview until you export an edited copy of the save."),
            }
        };

        var root = new Grid();
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Star });
        root.Children.Add(topBar);
        var scroll = new ScrollView { Content = content };
        Grid.SetRow(scroll, 1);
        root.Children.Add(scroll);
        Content = root;
    }

    private async Task BeginCreatePokemon()
    {
        if (busy)
            return;
        bool occupied = session is not null
            ? session.GetCurrent(location).Species != 0
            : retailSession is null ||
              retailSession.GetCurrent(location).Species != 0 ||
              retailSession.Source.IsSlotOverwriteProtected(location.Box, location.Slot);
        if (occupied)
        {
            await DisplayAlert("Slot unavailable",
                "This PC slot is no longer empty or is protected.", "OK");
            await Navigation.PopAsync();
            return;
        }

        bool confirmed = await DisplayAlert(
            "Experimental Pokémon creation",
            "This creates an in-memory Pokémon for an empty PC slot. Its origin data and moves will not be guaranteed legal. Export only a new copy and test safely, keeping your originals untouched.",
            "Choose species",
            "Cancel");
        if (!confirmed)
            return;

        busy = true;
        addButton.IsEnabled = false;
        try
        {
            if (session is PokemonPreviewSession lumi)
            {
                await Navigation.PushAsync(new SpeciesPickerPage(lumi.Save, async species =>
                {
                    if (lumi.GetCurrent(location).Species != 0)
                        throw new InvalidOperationException("This PC slot is no longer empty.");
                    var pokemon = PokemonFactory.CreateBoxPokemon(lumi.Save, species,
                        selectedStartingLevel, selectedStartingIV);
                    lumi.StoreDraft(location, pokemon);
                    await Navigation.PopAsync(); // close species picker
                    var detail = new PokemonDetailPage(lumi, location);
                    Navigation.InsertPageBefore(detail, this);
                    await Navigation.PopAsync(); // replace this page with detail
                }));
            }
            else if (retailSession is SpearowVanillaSession native && retailCreate is not null)
            {
                await Navigation.PushAsync(new SpeciesPickerPage(native.Source, async species =>
                {
                    if (native.GetCurrent(location).Species != 0 ||
                        native.Source.IsSlotOverwriteProtected(location.Box, location.Slot))
                        throw new InvalidOperationException(
                            "This PC slot is no longer empty or is protected.");
                    await retailCreate(species, selectedStartingLevel, selectedStartingIV);
                }));
            }
        }
        finally
        {
            busy = false;
            addButton.IsEnabled = true;
        }
    }
}
