using Microsoft.Maui.Controls;
using Microsoft.Maui.Graphics;
using Microsoft.Maui.Storage;

namespace PKHeX.Mobile.Reborn;

/// <summary>
/// Persisted presentation choices. These never bypass save validation or export safety.
/// Raticate #020 keeps the historical CompactCards key for older installations.
/// </summary>
public static class PokelabPreferences
{
    private const string StorageKey = "pokelab.defaultStorage";
    private const string CompactCardsKey = "pokelab.compactCards";
    private const string InterfaceStyleKey = "pokelab.interfaceStyle";
    private const string ShowEmptySlotsKey = "pokelab.showEmptyBoxSlots";
    private const string ReducedMotionKey = "pokelab.reducedMotion";
    private const string FoldableLayoutKey = "pokelab.foldableLayout";
    private const string ExportReminderKey = "pokelab.exportReminder";
    private const string ExperimentalHingeHoldKey = "pokelab.hingeHoldExperimental";

    public static string DefaultStorage
    {
        get => Preferences.Default.Get(StorageKey, "Party");
        set => Preferences.Default.Set(StorageKey, value == "PC Boxes" ? "PC Boxes" : "Party");
    }

    /// <summary>
    /// An existing Compact Pokémon cards choice automatically becomes Compact
    /// unless the user has explicitly chosen an interface style. Keeping both
    /// keys in sync protects older builds and existing installations.
    /// </summary>
    public static string InterfaceStyle
    {
        get
        {
            if (Preferences.Default.ContainsKey(InterfaceStyleKey))
                return Preferences.Default.Get(InterfaceStyleKey, "Original") == "Compact"
                    ? "Compact" : "Original";
            return Preferences.Default.Get(CompactCardsKey, false) ? "Compact" : "Original";
        }
        set
        {
            bool compact = value == "Compact";
            Preferences.Default.Set(InterfaceStyleKey, compact ? "Compact" : "Original");
            Preferences.Default.Set(CompactCardsKey, compact);
        }
    }

    // Backwards-compatible accessor used by the storage card renderer.
    public static bool CompactCards
    {
        get => InterfaceStyle == "Compact";
        set => InterfaceStyle = value ? "Compact" : "Original";
    }

    /// <summary>
    /// Opt-in experimental hinge drop target. Inactive on flat/cover display,
    /// without a valid half-folded hinge angle, or outside Book/Flex layouts.
    /// </summary>
    public static bool ExperimentalHingeHold
    {
        get => Preferences.Default.Get(ExperimentalHingeHoldKey, false);
        set => Preferences.Default.Set(ExperimentalHingeHoldKey, value);
    }

    public static bool ReducedMotion
    {
        get => Preferences.Default.Get(ReducedMotionKey, false);
        set => Preferences.Default.Set(ReducedMotionKey, value);
    }

    public static string FoldableLayout
    {
        get => Preferences.Default.Get(FoldableLayoutKey, "Automatic");
        set => Preferences.Default.Set(FoldableLayoutKey,
            value is "Single column" or "Side by side" or "Book (left/right)" or "Flex (top/bottom)"
                ? value : "Automatic");
    }

    public static bool ExportReminder
    {
        get => Preferences.Default.Get(ExportReminderKey, true);
        set => Preferences.Default.Set(ExportReminderKey, value);
    }

    public static bool ShowEmptyBoxSlots
    {
        get => Preferences.Default.Get(ShowEmptySlotsKey, true);
        set => Preferences.Default.Set(ShowEmptySlotsKey, value);
    }
}

/// <summary>
/// Raticate #020: space-efficient, accessible settings with inline mode selection.
/// Does not change the Fold6 posture detector, editor gestures or save data.
/// </summary>
public sealed class SettingsPage : ContentPage
{
    private static readonly string[] FoldModes =
        ["Automatic", "Single column", "Side by side", "Book (left/right)", "Flex (top/bottom)"];

    private readonly Color profileAccent;

    public SettingsPage(Color? activeSaveAccent = null)
    {
        // The active page provides the profile colour; a settings page
        // opened before loading a save uses the neutral silver palette.
        profileAccent = activeSaveAccent ??
            SpearowGameTheme.Banner(SaveExportNaming.GameProfile.LuminescentPlatinum);
        Title = "PokéLab Settings";
        BackgroundColor = PokemonTheme.Background;

        var content = new VerticalStackLayout { Spacing = 10, Padding = new Thickness(15, 14, 15, 26) };
        content.Children.Add(PokemonTheme.Heading("⚙ Settings", 25));
        content.Children.Add(PokemonTheme.Hint("Display choices stay on this device. Pokémon and game saves are unaffected."));

        var display = new VerticalStackLayout { Spacing = 10 };
        display.Children.Add(PokemonTheme.Eyebrow("Interface style"));

        var original = PokemonTheme.SecondaryButton("Original");
        var compact = PokemonTheme.SecondaryButton("Compact");
        original.MinimumHeightRequest = compact.MinimumHeightRequest = 54;
        original.FontAttributes = compact.FontAttributes = FontAttributes.Bold;
        var styleButtons = new Grid { ColumnSpacing = 8 };
        styleButtons.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Star });
        styleButtons.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Star });
        Grid.SetColumn(compact, 1);
        styleButtons.Children.Add(original);
        styleButtons.Children.Add(compact);

        var styleHint = PokemonTheme.Hint("");
        void SetStyle(string style)
        {
            PokelabPreferences.InterfaceStyle = style;
            bool isCompact = style == "Compact";
            original.BackgroundColor = isCompact ? PokemonTheme.Inset : profileAccent;
            compact.BackgroundColor = isCompact ? profileAccent : PokemonTheme.Inset;
            styleHint.Text = isCompact
                ? "Less padding and repeated text. Buttons, dragging and Trash remain easy to touch."
                : "Familiar Pidgeot card sizes and spacing.";
        }
        original.Clicked += (_, _) => SetStyle("Original");
        compact.Clicked += (_, _) => SetStyle("Compact");
        SetStyle(PokelabPreferences.InterfaceStyle);
        display.Children.Add(styleButtons);
        display.Children.Add(styleHint);
        display.Children.Add(PokemonTheme.Eyebrow("Default opening view"));

        var defaultView = new Picker
        {
            Title = "Opening view",
            ItemsSource = new[] { "Party", "PC Boxes" },
            MinimumHeightRequest = 54,
        };
        defaultView.SelectedIndex = PokelabPreferences.DefaultStorage == "PC Boxes" ? 1 : 0;
        defaultView.SelectedIndexChanged += (_, _) =>
        {
            if (defaultView.SelectedItem is string selected)
                PokelabPreferences.DefaultStorage = selected;
        };
        display.Children.Add(defaultView);
        display.Children.Add(PokemonTheme.Hint("The opening view changes the next time you load a save."));
        display.Children.Add(PreferenceToggle(
            "Show empty PC slots",
            "Keep blank slots available for adding or dropping Pokémon.",
            PokelabPreferences.ShowEmptyBoxSlots,
            value => PokelabPreferences.ShowEmptyBoxSlots = value));
        content.Children.Add(Section("Display & storage", display, initiallyExpanded: true));

        var foldable = new VerticalStackLayout { Spacing = 9 };
        foldable.Children.Add(PokemonTheme.Hint(
            "Automatic follows Fold6 hinge angle and orientation. Manual choices remain available."));

        // No native picker popup: narrow folded screens display choices inline.
        // The five always-visible 60dp buttons are replaced by one compact control.
        var layoutChooser = PokemonTheme.SecondaryButton("");
        layoutChooser.MinimumHeightRequest = 54;
        var layoutHint = PokemonTheme.Hint("");
        var inlineOptions = new VerticalStackLayout { Spacing = 5, IsVisible = false };
        var modeButtons = new List<(string Mode, Button Button)>();

        void UpdateLayoutChoice(string selected)
        {
            layoutChooser.Text = $"Layout: {selected}  ▾";
            layoutHint.Text = selected switch
            {
                "Single column" => "One vertically scrollable phone-style view.",
                "Side by side" => "Storage and tools in separate tablet columns.",
                "Book (left/right)" => "Party and boxes positioned across the hinge.",
                "Flex (top/bottom)" => "Top preview and bottom touch controls.",
                _ => "Cover screen: phone; half-folded portrait: Book; half-folded landscape: Flex; open landscape: tablet.",
            };
            foreach (var (mode, button) in modeButtons)
                button.BackgroundColor = mode == selected ? profileAccent : PokemonTheme.Inset;
        }

        layoutChooser.Clicked += (_, _) => inlineOptions.IsVisible = !inlineOptions.IsVisible;
        foreach (string mode in FoldModes)
        {
            string choice = mode;
            var button = PokemonTheme.SecondaryButton(mode);
            button.MinimumHeightRequest = 52;
            button.Clicked += (_, _) =>
            {
                PokelabPreferences.FoldableLayout = choice;
                UpdateLayoutChoice(choice);
                inlineOptions.IsVisible = false;
            };
            modeButtons.Add((choice, button));
            inlineOptions.Children.Add(button);
        }
        UpdateLayoutChoice(PokelabPreferences.FoldableLayout);
        foldable.Children.Add(layoutChooser);
        foldable.Children.Add(layoutHint);
        foldable.Children.Add(inlineOptions);
        foldable.Children.Add(PokemonTheme.Hint(
            "Applied when you return to Storage. If the hinge sensor is unavailable, Automatic uses window size. The detected angle remains visible in Storage."));
        foldable.Children.Add(PreferenceToggle(
            "Experimental Hinge Hold",
            "When half folded, drag a Pokémon into the narrow hinge strip, pause, " +
            "and release. Tap a destination slot on the other half. No hold " +
            "on flat screens or without a hinge-angle reading. Off by default.",
            PokelabPreferences.ExperimentalHingeHold,
            value => PokelabPreferences.ExperimentalHingeHold = value));
        content.Children.Add(Section("Foldable & tablet layout", foldable));

        var appearance = new VerticalStackLayout { Spacing = 9 };
        appearance.Children.Add(new Label
        {
            Text = "PokéLab Classic • Dark", FontSize = 16,
            FontAttributes = FontAttributes.Bold, TextColor = PokemonTheme.Cream,
        });
        appearance.Children.Add(PreferenceToggle(
            "Reduce editor animations",
            "Skip brief tab fades while preserving the automatic folding layouts.",
            PokelabPreferences.ReducedMotion,
            value => PokelabPreferences.ReducedMotion = value));
        content.Children.Add(Section("Appearance", appearance));

        var safety = new VerticalStackLayout { Spacing = 9 };
        safety.Children.Add(PreferenceToggle(
            "Extra backup reminder",
            "Remind me to preserve my original save before exporting.",
            PokelabPreferences.ExportReminder,
            value => PokelabPreferences.ExportReminder = value));
        safety.Children.Add(PokemonTheme.Hint(
            "Export edited COPY always makes a separate file. Validation, confirmation and unsupported-form safeguards cannot be switched off."));
        content.Children.Add(Section("Save safety", safety));

        var planned = new VerticalStackLayout { Spacing = 11 };
        planned.Children.Add(PokemonTheme.Eyebrow("Language"));
        planned.Children.Add(new Label
        {
            Text = "English", FontSize = 16, FontAttributes = FontAttributes.Bold,
            TextColor = PokemonTheme.Cream,
        });
        planned.Children.Add(PokemonTheme.Hint("Additional languages are planned, but aren't selectable yet."));
        planned.Children.Add(PokemonTheme.Eyebrow("Sprites & performance"));
        planned.Children.Add(PokemonTheme.Hint(
            "Sprites are bundled with the app. Quality and cache controls aren't available in this build."));
        content.Children.Add(Section("Language & performance", planned));

        var about = new VerticalStackLayout { Spacing = 9 };
        var packageName = Microsoft.Maui.ApplicationModel.AppInfo.Current.PackageName;
        string buildName = packageName.Contains("fearow", StringComparison.OrdinalIgnoreCase)
            ? "Fearow #022" : "Raticate #020";
        about.Children.Add(PokemonTheme.BrandLogo(70));
        about.Children.Add(new Label
        {
            Text = $"{buildName} · Version {Microsoft.Maui.ApplicationModel.AppInfo.Current.VersionString}",
            FontSize = 19, FontAttributes = FontAttributes.Bold,
            TextColor = PokemonTheme.Cream, HorizontalTextAlignment = TextAlignment.Center,
        });
        about.Children.Add(new Label
        {
            Text = "PokéLab Mobile Reborn · Brilliant Diamond & Luminescent Platinum",
            FontSize = 12, TextColor = PokemonTheme.Yellow,
            HorizontalTextAlignment = TextAlignment.Center,
        });
        about.Children.Add(PokemonTheme.Hint(
            "Your Pokémon workshop. All edits remain previews until you export a separate copy."));
        content.Children.Add(Section($"About PokéLab · {buildName}", about, accent: true));

        Content = new ScrollView { Content = content };
    }

    private View Section(string name, View sectionBody,
        bool initiallyExpanded = false, bool accent = false)
    {
        bool expanded = initiallyExpanded;
        sectionBody.IsVisible = expanded;
        var header = PokemonTheme.SecondaryButton($"{(expanded ? "▾" : "▸")}  {name}");
        header.MinimumHeightRequest = 54;
        header.FontAttributes = FontAttributes.Bold;
        header.FontSize = 16;
        header.BackgroundColor = accent ? profileAccent : PokemonTheme.Inset;
        header.Clicked += (_, _) =>
        {
            expanded = !expanded;
            sectionBody.IsVisible = expanded;
            header.Text = $"{(expanded ? "▾" : "▸")}  {name}";
        };
        var stack = new VerticalStackLayout { Spacing = 10 };
        stack.Children.Add(header);
        stack.Children.Add(sectionBody);
        return PokemonTheme.Panel(stack,
            accent ? profileAccent : null,
            accent ? profileAccent : null, 12);
    }

    private View PreferenceToggle(string title, string description,
        bool initial, Action<bool> changed)
    {
        var toggle = new Switch
        {
            IsToggled = initial,
            OnColor = profileAccent,
            MinimumWidthRequest = 52,
            MinimumHeightRequest = 52,
            VerticalOptions = LayoutOptions.Center,
        };
        toggle.Toggled += (_, e) => changed(e.Value);
        SemanticProperties.SetDescription(toggle, title + ". " + description);
        var descriptionColumn = new VerticalStackLayout
        {
            Spacing = 3,
            VerticalOptions = LayoutOptions.Center,
            Children =
            {
                new Label
                {
                    Text = title, FontSize = 16, FontAttributes = FontAttributes.Bold,
                    TextColor = PokemonTheme.Cream,
                },
                PokemonTheme.Hint(description),
            },
        };
        // Tapping either the label or the switch changes the setting.
        var labelTap = new TapGestureRecognizer();
        labelTap.Tapped += (_, _) => toggle.IsToggled = !toggle.IsToggled;
        descriptionColumn.GestureRecognizers.Add(labelTap);
        var row = new Grid { ColumnSpacing = 10, MinimumHeightRequest = 56 };
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Star });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        Grid.SetColumn(toggle, 1);
        row.Children.Add(descriptionColumn);
        row.Children.Add(toggle);
        return row;
    }
}
