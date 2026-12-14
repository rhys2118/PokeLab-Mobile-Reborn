using System.Globalization;
using Microsoft.Maui;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Foldable;
using Microsoft.Maui.ApplicationModel;
using PKHeX.Core;

namespace PKHeX.Mobile.Reborn;

/// <summary>
/// Inspect Pokémon and experiment with edits on cloned PKM objects only.
/// Nothing here writes to SAV8BSLuminescent or the Android document provider.
/// </summary>
public sealed class PokemonDetailPage : ContentPage
{
    private static readonly string[] StatNames = ["HP", "Attack", "Defense", "Sp. Atk", "Sp. Def", "Speed"];

    private readonly PokemonPreviewSession session;
    private readonly PokemonSlot location;
    private readonly Image sprite = new() { HeightRequest = 120, WidthRequest = 120, Aspect = Aspect.AspectFit };
    private readonly PokeBallIcon spriteFallback = new(110);
    private readonly Label spriteCaption = PokemonTheme.Hint("Form preview");
    // Read-only dossier status pills. The Extra tab remains the only editing
    // surface: these must never write to the Pokémon or to the save.
    private readonly Label eggDossierStatus = new()
    {
        FontSize = 12,
        FontAttributes = FontAttributes.Bold,
        LineBreakMode = LineBreakMode.WordWrap,
        HorizontalTextAlignment = TextAlignment.Center,
    };
    private readonly Label pokerusDossierStatus = new()
    {
        FontSize = 12,
        FontAttributes = FontAttributes.Bold,
        LineBreakMode = LineBreakMode.WordWrap,
        HorizontalTextAlignment = TextAlignment.Center,
    };
    private readonly Picker formPicker = new() { Title = "Pokémon form" };
    private readonly Picker genderPicker = new() { Title = "Pokémon gender" };
    private readonly List<int> visibleGenderIds = new();
    private bool updatingGenderOptions;
    private int SelectedGender => genderPicker.SelectedIndex >= 0 &&
        genderPicker.SelectedIndex < visibleGenderIds.Count
            ? visibleGenderIds[genderPicker.SelectedIndex] : -1;
    private readonly Label genderCompatibilityInfo = PokemonTheme.Hint("Gender must match the selected species and form.");
    private readonly List<byte> visibleFormIds = new();
    private readonly Label formSafetyInfo = PokemonTheme.Hint("Only checked 2.2F forms are offered. Unknown or older Ditto-risk forms are hidden.");
    private readonly Switch shinySwitch = new();
    private readonly Label shinyInfo = new() { FontSize = 13 };
    private readonly Entry nicknameEntry = new() { Placeholder = "Pokémon nickname (optional)", MaxLength = 12 };
    private readonly Button heldItemButton = new() { Text = "Choose held item" };
    private ushort heldItemId;
    private readonly Label heading = new() { FontSize = 22, FontAttributes = FontAttributes.Bold };
    private readonly Label previewStatus = new() { FontSize = 13 };
    private readonly Label statSummary = new() { FontSize = 13 };
    private readonly Label statsNote = new() { FontSize = 12 };
    private readonly Label ivPotentialLabel = PokemonTheme.Heading("★☆☆☆", 21);
    private readonly Label ivTotalLabel = PokemonTheme.Hint("IV total: 0 / 186");
    private readonly Label evTotalLabel = PokemonTheme.Hint("EV total: 0 / 510");
    // Selecting a Hidden Power type edits the six IV text fields, not the move slot.
    // The existing Apply preview / Export flow remains the only way to retain changes.
    private readonly Button hiddenPowerTypeButton = PokemonTheme.SecondaryButton("Choose Hidden Power type");
    // Keep tab and summary controls attached while the hinge changes.
    private readonly Button[] editorTabButtons = new Button[4];
    private readonly Grid ivSummaryGrid = new() { ColumnSpacing = 12, RowSpacing = 8 };
    private readonly VerticalStackLayout potentialSection = new() { Spacing = 5 };
    private readonly VerticalStackLayout hiddenPowerSection = new() { Spacing = 5 };
    private readonly ScrollView tabStrip = new() { Orientation = ScrollOrientation.Horizontal, HorizontalScrollBarVisibility = ScrollBarVisibility.Never };
    private bool compactIvSummary;
    private bool switchingTab;
    private int currentTab;
    private bool hiddenPowerChooserOpen;
    private bool auditOpen;
    private static readonly string[] HiddenPowerTypeNames =
    [
        "Fighting", "Flying", "Poison", "Ground", "Rock", "Bug", "Ghost", "Steel",
        "Fire", "Water", "Grass", "Electric", "Psychic", "Ice", "Dragon", "Dark",
    ];
    private readonly Label randomizeHint = PokemonTheme.Hint("IV and EV changes stay in these fields until you tap Apply preview.");
    private bool updatingIVFields;
    private readonly Entry levelEntry = new() { Keyboard = Keyboard.Numeric, Placeholder = "1–100" };
    private readonly Entry[] ivEntries = new Entry[6];
    private readonly Entry[] evEntries = new Entry[6];
    private readonly ushort[] moveIds = new ushort[4];
    // Keep PP and PP Ups paired with each move when reordering slots.
    private readonly int[] movePPs = new int[4];
    private readonly int[] movePPUps = new int[4];
    private readonly Entry[] movePPEntries = new Entry[4];
    private readonly Entry[] movePPUpsEntries = new Entry[4];
    private readonly Label[] moveMaxPPLabels = new Label[4];
    private bool syncingMoveEditors;
    private readonly Button[] moveButtons = new Button[4];
    private readonly ushort[] relearnMoveIds = new ushort[4];
    private readonly Button[] relearnMoveButtons = new Button[4];
    private readonly Label encounterIdentity = PokemonTheme.Hint("");
    private readonly Label moveSummary = PokemonTheme.Hint("");
    private readonly Picker naturePicker = new() { Title = "Original nature" };
    private readonly Picker statNaturePicker = new() { Title = "Effective nature (mint)" };
    private readonly Picker abilityPicker = new() { Title = "Ability slot" };
    // PB8LUMI uses Gen 8's current-handler friendship field. It has no
    // independent Scarlet/Violet-style affection property.
    private readonly Entry friendshipEntry = new() { Keyboard = Keyboard.Numeric, Placeholder = "0–255", MaxLength = 3 };
    private readonly Slider friendshipSlider = new() { Minimum = 0, Maximum = 255 };
    private readonly Label friendshipValueLabel = PokemonTheme.Hint("Current friendship: 0 / 255");
    private readonly Label friendshipHandlerLabel = PokemonTheme.Hint("Active handler: Original Trainer");
    // Gen 8 Luminescent Pokémon store encounter information and six 3-state markings.
    // Their PB8LUMI format does NOT store a Scarlet/Violet Tera Type.
    private static readonly string[] MarkShapes = ["●", "▲", "■", "♥", "★", "◆"];
    private readonly int[] markingStates = new int[6];
    private readonly Button[] markingButtons = new Button[6];
    private readonly Picker originGamePicker = new() { Title = "Origin game" };
    private readonly List<int> originGameIds = new();
    private readonly Picker ballPicker = new() { Title = "Poké Ball" };
    private readonly List<int> ballIds = new();
    private readonly Button metLocationButton = PokemonTheme.SecondaryButton("Choose encounter location");
    private readonly Button eggLocationButton = PokemonTheme.SecondaryButton("Choose egg location");
    private int metLocationId;
    private int eggLocationId;
    private readonly Entry metLevelEntry = new() { Keyboard = Keyboard.Numeric, Placeholder = "Encounter level (0–100)" };
    private readonly CheckBox fatefulEncounterBox = new();
    // These are real PB8LUMI data fields. Pokérus is stored as a strain and
    // days remaining: infected and cured are mutually exclusive states.
    private readonly CheckBox isEggBox = new();
    private readonly CheckBox pokerusInfectedBox = new();
    private readonly CheckBox pokerusCuredBox = new();
    private readonly Label pokerusStatusLabel = PokemonTheme.Hint("Pokérus: None");
    private readonly Picker pokerusDaysPicker = new() { Title = "Infectious days remaining" };
    private readonly Label pokerusDaysHint = PokemonTheme.Hint("Choose 1–4 calendar days remaining while infected.");
    private bool pokerusDurationChanged;
    private bool syncingPokerusBoxes;
    private readonly CheckBox metDateEnabled = new();
    private readonly CheckBox eggDateEnabled = new();
    private readonly DatePicker metDatePicker = new() { MinimumDate = new DateTime(2000, 1, 1), MaximumDate = new DateTime(2099, 12, 31) };
    private readonly DatePicker eggDatePicker = new() { MinimumDate = new DateTime(2000, 1, 1), MaximumDate = new DateTime(2099, 12, 31) };
    // The game stores byte-sized scalars. Use PKHeX.Core's own XS/S/M/L/XL
    // thresholds and show the exact byte alongside each touch-friendly slider.
    private readonly Slider heightScalarSlider = new() { Minimum = 0, Maximum = 255 };
    private readonly Slider weightScalarSlider = new() { Minimum = 0, Maximum = 255 };
    // PB8LUMI has no separate Gen 9 Scale field. This fine-grained scale
    // slider edits the same stored HeightScalar as the height slider.
    private readonly Slider scaleScalarSlider = new() { Minimum = 0, Maximum = 255 };
    private readonly Label heightSizeLabel = new() { FontSize = 12, TextColor = PokemonTheme.Yellow, HorizontalTextAlignment = TextAlignment.End, VerticalTextAlignment = TextAlignment.Center };
    private readonly Label weightSizeLabel = new() { FontSize = 12, TextColor = PokemonTheme.Yellow, HorizontalTextAlignment = TextAlignment.End, VerticalTextAlignment = TextAlignment.Center };
    private readonly Label scaleSizeLabel = new() { FontSize = 12, TextColor = PokemonTheme.Yellow, HorizontalTextAlignment = TextAlignment.End, VerticalTextAlignment = TextAlignment.Center };
    // Species averages come from the bundled Luminescent personal table.
    // Individual Pokémon store separate 0–255 size scalars that remain editable.
    private readonly Label speciesSizeReference = PokemonTheme.Hint("Pokédex standard size: loading...");
    private readonly Label loadedSizeReference = PokemonTheme.Hint("");
    // Estimated display values only. BDSP actually saves 0-255 scalars, not metres/kg.
    // The preview follows PKHeX's Let's Go size model for those scalars.
    private readonly Label estimatedIndividualSize = PokemonTheme.Hint("");
    private ushort sizeReferenceSpecies;
    private byte sizeReferenceForm;
    private readonly List<int> abilitySlots = new();
    private bool loadingCurrent;

    public PokemonDetailPage(PokemonPreviewSession session, PokemonSlot location)
    {
        this.session = session;
        this.location = location;
        Title = location.Description;
        BackgroundColor = PokemonTheme.Background;
        // Density only changes decorative gaps. Editing controls, form
        // validation, hinge positioning and the sticky Apply footer are intact.
        bool compactStyle = PokelabPreferences.InterfaceStyle == "Compact";

        // Share the portrait row between the art and the two independent status
        // indicators. This makes use of the spare space to the right of the sprite
        // on the folded phone instead of making the red dossier taller.
        var spriteFrame = new Grid { WidthRequest = 120, HeightRequest = 120 };
        spriteFrame.Children.Add(sprite);
        spriteFrame.Children.Add(spriteFallback);
        var statusPills = new VerticalStackLayout
        {
            Spacing = 7,
            WidthRequest = 145,
            VerticalOptions = LayoutOptions.Center,
            Children =
            {
                PokemonTheme.Panel(eggDossierStatus, PokemonTheme.Inset, PokemonTheme.BorderColor, padding: 7),
                PokemonTheme.Panel(pokerusDossierStatus, PokemonTheme.Inset, PokemonTheme.BorderColor, padding: 7),
            },
        };
        var portraitRow = new HorizontalStackLayout
        {
            Spacing = 12,
            HorizontalOptions = LayoutOptions.Center,
            Children = { spriteFrame, statusPills },
        };

        // The portrait view stacks the trainer card above the editor. On Fold6's
        // unfolded/wide display the same controls occupy independent left/right panes.
        var identity = new VerticalStackLayout
        {
            Spacing = 8,
            HorizontalOptions = LayoutOptions.Center,
            Children =
            {
                PokemonTheme.Eyebrow("Pokémon dossier"),
                portraitRow,
                spriteCaption,
                heading,
                PokemonTheme.Hint(location.Description),
                previewStatus,
                detailLayoutStatus,
                PokemonTheme.Hint("Changes are RAM previews until you export a new copy."),
            },
        };
        sprite.HorizontalOptions = LayoutOptions.Center;
        spriteCaption.HorizontalTextAlignment = TextAlignment.Center;
        heading.HorizontalTextAlignment = TextAlignment.Center;
        heading.TextColor = PokemonTheme.Cream;
        previewStatus.TextColor = PokemonTheme.Yellow;
        identityPanel = PokemonTheme.Panel(identity, SpearowGameTheme.Banner(SaveExportNaming.GameProfile.LuminescentPlatinum), SpearowGameTheme.Banner(SaveExportNaming.GameProfile.LuminescentPlatinum));

        var overview = new VerticalStackLayout { Spacing = compactStyle ? 7 : 10 };
        overview.Children.Add(PokemonTheme.Eyebrow("Identity"));
        overview.Children.Add(PokemonTheme.Hint("Nickname (up to 12 characters)"));
        overview.Children.Add(nicknameEntry);
        overview.Children.Add(PokemonTheme.Hint("Gender"));
        // Populate from each species/form's Luminescent gender rules on load.
        // Male-only, female-only and genderless forms have a locked single option.
        overview.Children.Add(genderPicker);
        overview.Children.Add(genderCompatibilityInfo);
        overview.Children.Add(PokemonTheme.Hint("Gender is stored separately from the PID. Edits stay in RAM until you export."));
        var shiny = new Grid { ColumnSpacing = 8 };
        shiny.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Star });
        shiny.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var shinyLabel = new VerticalStackLayout
        {
            Spacing = 3,
            Children =
            {
                PokemonTheme.Heading("✨ Shiny Pokémon", 16),
                shinyInfo,
            },
        };
        Grid.SetColumn(shinySwitch, 1);
        shiny.Children.Add(shinyLabel);
        shiny.Children.Add(shinySwitch);
        overview.Children.Add(PokemonTheme.Panel(shiny, PokemonTheme.Inset));
        overview.Children.Add(PokemonTheme.Hint("Shiny editing changes the Pokémon's PID. New Pokémon can have incomplete encounter information."));
        overview.Children.Add(PokemonTheme.Eyebrow("Form & equipment"));
        overview.Children.Add(PokemonTheme.Hint("Form (reviewed against the 2.2F Pokédex)"));
        overview.Children.Add(formPicker);
        overview.Children.Add(formSafetyInfo);
        overview.Children.Add(PokemonTheme.Hint("Held item"));
        heldItemButton.Clicked += async (_, _) => await ChooseHeldItem();
        overview.Children.Add(heldItemButton);
        overview.Children.Add(PokemonTheme.Eyebrow("Nature & ability"));
        overview.Children.Add(PokemonTheme.Hint("Original nature"));
        overview.Children.Add(naturePicker);
        overview.Children.Add(PokemonTheme.Hint("Effective nature (mint effect)"));
        overview.Children.Add(statNaturePicker);
        overview.Children.Add(PokemonTheme.Hint("Ability (species-specific slots)"));
        overview.Children.Add(abilityPicker);
        var infoAuditButton = PokemonTheme.SecondaryButton("✓ Check current editor data");
        infoAuditButton.Clicked += async (_, _) => await ShowPreviewAuditAsync();
        overview.Children.Add(infoAuditButton);

        // Keep the main Info tab tidy: touch to open this section only when needed.
        var bondContents = new VerticalStackLayout { Spacing = 8, IsVisible = false };
        bondContents.Children.Add(PokemonTheme.Hint(
            "In Luminescent Platinum / BDSP, friendship also drives the affection-style battle effects. " +
            "There is no separate affection value in this Pokémon format."));
        bondContents.Children.Add(friendshipHandlerLabel);
        bondContents.Children.Add(friendshipValueLabel);
        bondContents.Children.Add(friendshipSlider);
        bondContents.Children.Add(PokemonTheme.Hint("Friendship value (0–255)"));
        bondContents.Children.Add(friendshipEntry);
        var maxFriendship = PokemonTheme.SecondaryButton("♥ Set maximum (255)");
        maxFriendship.Clicked += (_, _) => friendshipEntry.Text = "255";
        bondContents.Children.Add(maxFriendship);
        bondContents.Children.Add(PokemonTheme.Hint(
            "Only the active handler's friendship changes when you apply the RAM preview. " +
            "Other trainer friendship data is preserved."));
        var bondToggle = PokemonTheme.SecondaryButton("♥ FRIENDSHIP ▾");
        bondToggle.Clicked += (_, _) =>
        {
            bondContents.IsVisible = !bondContents.IsVisible;
            bondToggle.Text = bondContents.IsVisible
                ? "♥ FRIENDSHIP ▴" : "♥ FRIENDSHIP ▾";
        };
        friendshipEntry.TextChanged += (_, _) =>
        {
            if (loadingCurrent)
                return;
            if (int.TryParse(friendshipEntry.Text, NumberStyles.Integer,
                CultureInfo.InvariantCulture, out int value) && value is >= 0 and <= 255)
            {
                friendshipValueLabel.Text = $"Current friendship: {value} / 255 (RAM preview pending)";
                if ((int)Math.Round(friendshipSlider.Value) != value)
                    friendshipSlider.Value = value;
            }
            else
                friendshipValueLabel.Text = "Enter a whole number between 0 and 255.";
        };
        friendshipSlider.ValueChanged += (_, e) =>
        {
            if (loadingCurrent)
                return;
            string value = ((int)Math.Round(e.NewValue)).ToString(CultureInfo.InvariantCulture);
            if (friendshipEntry.Text != value)
                friendshipEntry.Text = value;
        };
        overview.Children.Add(bondToggle);
        overview.Children.Add(PokemonTheme.Panel(bondContents, PokemonTheme.Inset));
        formPicker.SelectedIndexChanged += (_, _) =>
        {
            if (loadingCurrent || formPicker.SelectedIndex < 0)
                return;
            var preview = session.GetCurrent(location);
            preview.Form = visibleFormIds[formPicker.SelectedIndex];
            PopulateAbilityPicker(preview);
            UpdateFormArtwork(preview.Species, preview.Form, shinySwitch.IsToggled);
            UpdateSpeciesSizeReference(preview.Species, preview.Form);
            formSafetyInfo.Text = LumiCompatibility.FormWarning(preview.Species, preview.Form)
                ?? "Only selected, reviewed form indices are shown. The artwork follows the chosen form.";
            int previousGender = SelectedGender;
            RefreshGenderOptions(preview.Species, preview.Form,
                previousGender >= 0 ? previousGender : preview.Gender);
        };
        genderPicker.SelectedIndexChanged += (_, _) =>
        {
            if (!loadingCurrent && !updatingGenderOptions)
                RefreshGenderCompatibilityHint();
        };
        shinySwitch.Toggled += (_, _) =>
        {
            if (!loadingCurrent)
            {
                shinyInfo.Text = shinySwitch.IsToggled
                    ? "Preview selection: shiny ✨ (apply to update PID)"
                    : "Preview selection: not shiny (apply to update PID)";
                var selected = session.GetCurrent(location);
                byte form = formPicker.SelectedIndex >= 0 && formPicker.SelectedIndex < visibleFormIds.Count
                    ? visibleFormIds[formPicker.SelectedIndex] : selected.Form;
                UpdateFormArtwork(selected.Species, form, shinySwitch.IsToggled);
            }
        };
        overviewPanel = PokemonTheme.Panel(overview);

        var stats = new VerticalStackLayout { Spacing = compactStyle ? 8 : 11 };
        stats.Children.Add(PokemonTheme.Eyebrow("Battle stats"));
        stats.Children.Add(PokemonTheme.Hint("Level (1–100)"));
        stats.Children.Add(levelEntry);
        stats.Children.Add(statSummary);
        stats.Children.Add(PokemonTheme.Eyebrow("IVs & EVs"));
        stats.Children.Add(PokemonTheme.Hint("IV: 0–31 each  •  EV: 0–252 each, 510 total"));
        var statsGrid = new Grid { ColumnSpacing = 7, RowSpacing = 5 };
        statsGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.4, GridUnitType.Star) });
        statsGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Star });
        statsGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Star });
        statsGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Star });
        statsGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        AddStatCell(statsGrid, PokemonTheme.Eyebrow("STAT"), 0, 0);
        AddStatCell(statsGrid, PokemonTheme.Eyebrow("IV"), 1, 0);
        AddStatCell(statsGrid, PokemonTheme.Eyebrow("EV"), 2, 0);
        AddStatCell(statsGrid, PokemonTheme.Eyebrow("CALC"), 3, 0);
        for (int i = 0; i < 6; i++)
        {
            int row = i + 1;
            statsGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            ivEntries[i] = new Entry { Keyboard = Keyboard.Numeric, FontSize = 14 };
            evEntries[i] = new Entry { Keyboard = Keyboard.Numeric, FontSize = 14 };
            AddStatCell(statsGrid, new Label
            {
                Text = StatNames[i], FontSize = 12, VerticalTextAlignment = TextAlignment.Center,
            }, 0, row);
            // Keep the IV potential rating and EV total in sync while typing.
            ivEntries[i].TextChanged += (_, _) =>
            {
                if (!updatingIVFields)
                    RefreshIvEvIndicators();
            };
            evEntries[i].TextChanged += (_, _) => RefreshIvEvIndicators();
            AddStatCell(statsGrid, ivEntries[i], 1, row);
            AddStatCell(statsGrid, evEntries[i], 2, row);
            var calculated = new Label
            {
                Text = "–", FontSize = 14, TextColor = PokemonTheme.Green,
                FontAttributes = FontAttributes.Bold, VerticalTextAlignment = TextAlignment.Center,
            };
            battleStatLabels[i] = calculated;
            AddStatCell(statsGrid, calculated, 3, row);
        }
        stats.Children.Add(statsGrid);

        // PKLumiHex uses a four-star potential rating calculated from IVTotal:
        // <=90 = 1 star, <=120 = 2, <=150 = 3, otherwise 4.
        // This is a visual IV rating, not an independent editable game field.
        ivPotentialLabel.TextColor = PokemonTheme.Yellow;
        // Use the free space beside the stars for an always-current Hidden Power type.
        potentialSection.Children.Add(PokemonTheme.Eyebrow("Overall IV potential"));
        potentialSection.Children.Add(ivPotentialLabel);
        potentialSection.Children.Add(ivTotalLabel);
        potentialSection.Children.Add(evTotalLabel);
        hiddenPowerSection.Children.Add(PokemonTheme.Eyebrow("Hidden Power type"));
        // Avoid Android's native Picker AlertDialog: its 16-item list can freeze
        // the app on narrow/folded displays. Use a scrollable MAUI modal instead.
        hiddenPowerTypeButton.Clicked += async (_, _) => await ShowHiddenPowerChooserAsync();
        hiddenPowerSection.Children.Add(hiddenPowerTypeButton);
        hiddenPowerSection.Children.Add(PokemonTheme.Hint("Choose a type to adjust IVs. Apply preview to keep changes; this does not teach a move."));
        ivSummaryGrid.Children.Add(potentialSection);
        ivSummaryGrid.Children.Add(hiddenPowerSection);
        ConfigureIvSummaryLayout(narrow: true);
        stats.Children.Add(ivSummaryGrid);

        // A compact two-column preset row stays usable in folded phone mode.
        // Presets only change text fields; the save is untouched until Apply preview.
        var perfectIVButton = PokemonTheme.SecondaryButton("31 IVs · Max");
        var zeroIVButton = PokemonTheme.SecondaryButton("0 IVs · Zero");
        perfectIVButton.MinimumHeightRequest = 46;
        zeroIVButton.MinimumHeightRequest = 46;
        perfectIVButton.FontSize = 13;
        zeroIVButton.FontSize = 13;
        perfectIVButton.Clicked += (_, _) => SetIVPreset(31);
        zeroIVButton.Clicked += (_, _) => SetIVPreset(0);
        var ivPresetButtons = new Grid { ColumnSpacing = 8 };
        ivPresetButtons.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Star });
        ivPresetButtons.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Star });
        Grid.SetColumn(zeroIVButton, 1);
        ivPresetButtons.Children.Add(perfectIVButton);
        ivPresetButtons.Children.Add(zeroIVButton);
        stats.Children.Add(ivPresetButtons);

        var randomIvButton = PokemonTheme.SecondaryButton("🎲 Randomize IVs");
        var randomEvButton = PokemonTheme.SecondaryButton("🎲 Randomize EVs");
        randomIvButton.Clicked += (_, _) => RandomizeIVs();
        randomEvButton.Clicked += (_, _) => RandomizeEVs();
        var randomButtons = new Grid { ColumnSpacing = 8 };
        randomButtons.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Star });
        randomButtons.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Star });
        Grid.SetColumn(randomEvButton, 1);
        randomButtons.Children.Add(randomIvButton);
        randomButtons.Children.Add(randomEvButton);
        stats.Children.Add(randomButtons);
        stats.Children.Add(randomizeHint);
        stats.Children.Add(statsNote);
        var statAuditButton = PokemonTheme.SecondaryButton("✓ Check IVs, EVs, moves and encounter");
        statAuditButton.Clicked += async (_, _) => await ShowPreviewAuditAsync();
        stats.Children.Add(statAuditButton);
        statsPanel = PokemonTheme.Panel(stats);

        var moves = new VerticalStackLayout { Spacing = compactStyle ? 7 : 10 };
        moves.Children.Add(PokemonTheme.Eyebrow("Battle moves"));
        moves.Children.Add(PokemonTheme.Hint("Tap a move to choose it. PP is the current remaining amount (0 to its maximum); PP Ups range from 0 to 3. Editing does not verify learnset legality."));
        for (int i = 0; i < moveButtons.Length; i++)
        {
            int moveIndex = i;
            var container = new VerticalStackLayout { Spacing = 5 };
            var button = PokemonTheme.SecondaryButton("Move " + (i + 1));
            button.FontSize = 15;
            button.Clicked += async (_, _) => await ChooseMove(moveIndex);
            moveButtons[i] = button;
            container.Children.Add(button);
            var ppInputs = new Grid { ColumnSpacing = 8, RowSpacing = 3 };
            ppInputs.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Star });
            ppInputs.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Star });
            ppInputs.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var ppColumn = new VerticalStackLayout { Spacing = 2 };
            var ppMax = PokemonTheme.Hint("PP (current / maximum)");
            moveMaxPPLabels[i] = ppMax;
            var ppEntry = new Entry { Keyboard = Keyboard.Numeric, Placeholder = "PP", MaxLength = 3 };
            movePPEntries[i] = ppEntry;
            ppColumn.Children.Add(ppMax);
            ppColumn.Children.Add(ppEntry);
            var upsColumn = new VerticalStackLayout { Spacing = 2 };
            upsColumn.Children.Add(PokemonTheme.Hint("PP Ups (0–3)"));
            var upsEntry = new Entry { Keyboard = Keyboard.Numeric, Placeholder = "0", MaxLength = 1 };
            movePPUpsEntries[i] = upsEntry;
            upsColumn.Children.Add(upsEntry);
            var maxButton = PokemonTheme.SecondaryButton("Max PP");
            maxButton.FontSize = 12;
            maxButton.Padding = new Thickness(8, 0);
            maxButton.VerticalOptions = LayoutOptions.End;
            maxButton.Clicked += async (_, _) =>
            {
                if (!int.TryParse(upsEntry.Text, NumberStyles.None, CultureInfo.InvariantCulture, out int ups) || ups is < 0 or > 3)
                {
                    await DisplayAlert("PP Ups", "Enter a PP Ups value from 0 to 3 first.", "OK");
                    return;
                }
                ppEntry.Text = moveIds[moveIndex] == 0 ? "0" : MaximumMovePP(moveIndex, ups).ToString(CultureInfo.InvariantCulture);
            };
            ppEntry.TextChanged += (_, _) => { if (!syncingMoveEditors && !loadingCurrent) UpdateMoveButton(moveIndex); };
            upsEntry.TextChanged += (_, _) =>
            {
                if (!syncingMoveEditors && !loadingCurrent)
                {
                    UpdateMoveMaxPPLabel(moveIndex);
                    UpdateMoveButton(moveIndex);
                }
            };
            Grid.SetColumn(upsColumn, 1);
            Grid.SetColumn(maxButton, 2);
            ppInputs.Children.Add(ppColumn);
            ppInputs.Children.Add(upsColumn);
            ppInputs.Children.Add(maxButton);
            container.Children.Add(ppInputs);
            var controls = new Grid { ColumnSpacing = 7 };
            controls.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Star });
            controls.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Star });
            controls.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Star });
            var up = PokemonTheme.SecondaryButton("↑ Up");
            var down = PokemonTheme.SecondaryButton("↓ Down");
            var clear = PokemonTheme.SecondaryButton("✕ Clear");
            up.MinimumHeightRequest = down.MinimumHeightRequest = clear.MinimumHeightRequest = 42;
            up.IsEnabled = moveIndex > 0;
            down.IsEnabled = moveIndex < moveButtons.Length - 1;
            up.Clicked += async (_, _) => await MoveSlot(moveIndex, -1);
            down.Clicked += async (_, _) => await MoveSlot(moveIndex, +1);
            clear.Clicked += async (_, _) => await ClearMoveSlot(moveIndex);
            Grid.SetColumn(down, 1);
            Grid.SetColumn(clear, 2);
            controls.Children.Add(up);
            controls.Children.Add(down);
            controls.Children.Add(clear);
            container.Children.Add(controls);
            moves.Children.Add(PokemonTheme.Panel(container, PokemonTheme.Inset, PokemonTheme.BorderColor, 9));
        }
        var defaultMovesButton = PokemonTheme.SecondaryButton("Use default moves for selected form");
        defaultMovesButton.Clicked += async (_, _) => await ApplyFormDefaultMovesAsync();
        moves.Children.Add(defaultMovesButton);
        moves.Children.Add(PokemonTheme.Hint("Changing a form preserves existing moves. Use this button to review and replace them with level-appropriate 2.2F suggestions."));
        moves.Children.Add(moveSummary);
        var tidyMoves = PokemonTheme.SecondaryButton("↧ Compact moves into slots 1–4");
        tidyMoves.Clicked += async (_, _) => await CompactMoves();
        moves.Children.Add(tidyMoves);
        moves.Children.Add(PokemonTheme.Eyebrow("Relearn moves"));
        moves.Children.Add(PokemonTheme.Hint("These four slots are stored in the encounter record. Choose or clear them separately from battle moves. Valid move IDs do not prove an encounter was legal."));
        for (int i = 0; i < relearnMoveButtons.Length; i++)
        {
            int slot = i;
            var row = new Grid { ColumnSpacing = 8 };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Star });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(83) });
            var select = PokemonTheme.SecondaryButton($"Relearn {slot + 1}: Empty");
            select.Clicked += async (_, _) => await ChooseRelearnMove(slot);
            relearnMoveButtons[slot] = select;
            var clear = PokemonTheme.SecondaryButton("Clear");
            clear.Clicked += (_, _) =>
            {
                relearnMoveIds[slot] = 0;
                UpdateRelearnMoveButton(slot);
            };
            Grid.SetColumn(clear, 1);
            row.Children.Add(select);
            row.Children.Add(clear);
            moves.Children.Add(row);
        }
        var moveAudit = PokemonTheme.SecondaryButton("✓ Preview audit and encounter summary");
        moveAudit.Clicked += async (_, _) => await ShowPreviewAuditAsync();
        moves.Children.Add(moveAudit);
        moves.Children.Add(PokemonTheme.Hint("Move order, current PP and PP Ups stay together. Choosing a different move resets it to full base PP and zero PP Ups. Edits stay in RAM until Apply preview."));
        movesPanel = PokemonTheme.Panel(moves);

        var extras = new VerticalStackLayout { Spacing = compactStyle ? 8 : 12 };
        extras.Children.Add(PokemonTheme.Eyebrow("Pokémon markings"));
        extras.Children.Add(PokemonTheme.Hint("Tap each symbol to cycle Off → Blue → Pink. Markings are saved on the Pokémon."));
        var marksGrid = new Grid { ColumnSpacing = 5 };
        for (int i = 0; i < 6; i++)
        {
            marksGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Star });
            int index = i;
            var mark = PokemonTheme.SecondaryButton(MarkShapes[i]);
            mark.FontSize = 12;
            mark.MinimumHeightRequest = 55;
            mark.Padding = new Thickness(0, 3);
            mark.Clicked += (_, _) =>
            {
                markingStates[index] = (markingStates[index] + 1) % 3;
                UpdateMarkingButtons();
            };
            markingButtons[i] = mark;
            Grid.SetColumn(mark, i);
            marksGrid.Children.Add(mark);
        }
        extras.Children.Add(marksGrid);
        extras.Children.Add(PokemonTheme.Eyebrow("Encounter information"));
        var encounterAudit = PokemonTheme.SecondaryButton("✓ Review pending encounter and move data");
        encounterAudit.Clicked += async (_, _) => await ShowPreviewAuditAsync();
        extras.Children.Add(encounterAudit);
        extras.Children.Add(PokemonTheme.Hint("The quick audit catches common input problems, but cannot establish full Luminescent encounter legality."));
        extras.Children.Add(PokemonTheme.Eyebrow("Original trainer / provenance (read-only)"));
        extras.Children.Add(encounterIdentity);
        extras.Children.Add(PokemonTheme.Hint("Origin game"));
        extras.Children.Add(originGamePicker);
        extras.Children.Add(PokemonTheme.Hint("Poké Ball"));
        extras.Children.Add(ballPicker);
        extras.Children.Add(PokemonTheme.Hint("Met location"));
        extras.Children.Add(metLocationButton);
        extras.Children.Add(PokemonTheme.Hint("Met level"));
        extras.Children.Add(metLevelEntry);
        extras.Children.Add(PokemonTheme.Hint("Met date"));
        extras.Children.Add(DateLine(metDateEnabled, metDatePicker, "Record date"));
        extras.Children.Add(DateLine(fatefulEncounterBox, null, "Fateful encounter"));
        extras.Children.Add(PokemonTheme.Eyebrow("Egg & Pokérus"));
        extras.Children.Add(DateLine(isEggBox, null, "Is Egg"));
        isEggBox.CheckedChanged += (_, _) => RefreshDossierStatuses();
        extras.Children.Add(PokemonTheme.Hint(
            "Marking a Pokémon as an egg changes its game state. Egg location, hatch counter and encounter information must also make sense."));
        var pokerusRow = new HorizontalStackLayout { Spacing = 22 };
        pokerusRow.Children.Add(DateLine(pokerusInfectedBox, null, "Infected"));
        pokerusRow.Children.Add(DateLine(pokerusCuredBox, null, "Cured"));
        extras.Children.Add(pokerusRow);
        extras.Children.Add(pokerusStatusLabel);
        extras.Children.Add(PokemonTheme.Eyebrow("Days remaining (infected only)"));
        for (int day = 1; day <= 4; day++)
            pokerusDaysPicker.Items.Add($"{day} day{(day == 1 ? "" : "s")}");
        extras.Children.Add(pokerusDaysPicker);
        extras.Children.Add(pokerusDaysHint);
        extras.Children.Add(PokemonTheme.Hint(
            "Infected means currently contagious; Cured means previously infected but now immune. " +
            "Only one can be active. Clearing both removes Pokérus. The existing strain is kept if it supports the chosen days."));
        pokerusDaysPicker.SelectedIndexChanged += (_, _) =>
        {
            if (loadingCurrent)
                return;
            pokerusDurationChanged = true;
            RefreshPokerusStatus();
            RefreshDossierStatuses();
        };
        pokerusInfectedBox.CheckedChanged += (_, e) =>
        {
            if (loadingCurrent || syncingPokerusBoxes)
                return;
            syncingPokerusBoxes = true;
            if (e.Value)
                pokerusCuredBox.IsChecked = false;
            syncingPokerusBoxes = false;
            RefreshPokerusStatus();
            RefreshDossierStatuses();
        };
        pokerusCuredBox.CheckedChanged += (_, e) =>
        {
            if (loadingCurrent || syncingPokerusBoxes)
                return;
            syncingPokerusBoxes = true;
            if (e.Value)
                pokerusInfectedBox.IsChecked = false;
            syncingPokerusBoxes = false;
            RefreshPokerusStatus();
            RefreshDossierStatuses();
        };
        extras.Children.Add(PokemonTheme.Eyebrow("Egg details (if applicable)"));
        extras.Children.Add(eggLocationButton);
        extras.Children.Add(DateLine(eggDateEnabled, eggDatePicker, "Record egg date"));
        extras.Children.Add(PokemonTheme.Eyebrow("Size information"));
        extras.Children.Add(PokemonTheme.Panel(new VerticalStackLayout
        {
            Spacing = 5,
            Children = { speciesSizeReference, loadedSizeReference, estimatedIndividualSize }
        }, PokemonTheme.Inset));
        extras.Children.Add(PokemonTheme.Hint(
            "The Pokédex measurements are read-only reference averages for this species/form. " +
            "The sliders below still edit the stored 0–255 scalars. Metres and kilograms are live estimates using " +
            "PKHeX's Let's Go-style scalar model, not physical measurements made by BDSP."));
        heightScalarSlider.ValueChanged += (_, e) =>
        {
            UpdateSizeText(heightSizeLabel, e.NewValue);
            int rounded = RoundSizeScalar(e.NewValue);
            if (RoundSizeScalar(scaleScalarSlider.Value) != rounded)
                scaleScalarSlider.Value = rounded;
            UpdateDetailedScaleText(scaleSizeLabel, rounded);
            UpdateIndividualSizeEstimate();
        };
        weightScalarSlider.ValueChanged += (_, e) =>
        {
            UpdateSizeText(weightSizeLabel, e.NewValue);
            UpdateIndividualSizeEstimate();
        };
        scaleScalarSlider.ValueChanged += (_, e) =>
        {
            int rounded = RoundSizeScalar(e.NewValue);
            UpdateDetailedScaleText(scaleSizeLabel, rounded);
            if (RoundSizeScalar(heightScalarSlider.Value) != rounded)
                heightScalarSlider.Value = rounded;
            UpdateSizeText(heightSizeLabel, rounded);
            UpdateIndividualSizeEstimate();
        };
        extras.Children.Add(PokemonTheme.Hint("Height · five broad sizes"));
        extras.Children.Add(CreateSizeSliderRow(heightScalarSlider, heightSizeLabel));
        extras.Children.Add(PokemonTheme.Hint("Weight · five broad sizes"));
        extras.Children.Add(CreateSizeSliderRow(weightScalarSlider, weightSizeLabel));
        extras.Children.Add(PokemonTheme.Hint("Scale · XXXS to XXXL (fine size category)"));
        extras.Children.Add(CreateSizeSliderRow(scaleScalarSlider, scaleSizeLabel));
        extras.Children.Add(PokemonTheme.Hint("Luminescent / BDSP stores height and weight, but no independent Scale field. The Scale slider uses the stored height value, so changing it also changes Height. It is not a separate save attribute."));
        UpdateSizeText(heightSizeLabel, heightScalarSlider.Value);
        UpdateSizeText(weightSizeLabel, weightScalarSlider.Value);
        UpdateDetailedScaleText(scaleSizeLabel, heightScalarSlider.Value);
        UpdateIndividualSizeEstimate();
        extras.Children.Add(PokemonTheme.Eyebrow("Tera type / Stellar"));
        var unavailableTera = PokemonTheme.SecondaryButton("✦ Stellar Tera • Not available in Luminescent");
        unavailableTera.IsEnabled = false;
        extras.Children.Add(unavailableTera);
        extras.Children.Add(PokemonTheme.Hint("Terastallization is a Scarlet/Violet mechanic. PB8LUMI has no Tera Type or Stellar field, so an on/off switch here would not save anything."));
        extrasPanel = PokemonTheme.Panel(extras);

        for (int id = 1; id <= (int)GameVersion.BDSPLUMI; id++)
        {
            // Scarlet/Violet Pokémon cannot originate in a BDSP/Luminescent save.
            if (id is (int)GameVersion.SL or (int)GameVersion.VL || !Enum.IsDefined(typeof(GameVersion), (byte)id))
                continue;
            originGameIds.Add(id);
            originGamePicker.Items.Add(GetOriginGameName(id));
        }
        var ballNames = GameInfo.Strings.balllist;
        for (int id = 0; id < ballNames.Length; id++)
        {
            ballIds.Add(id);
            ballPicker.Items.Add($"{ballNames[id]} (#{id})");
        }
        originGamePicker.SelectedIndexChanged += (_, _) => UpdateLocationButtons();
        metLocationButton.Clicked += async (_, _) => await ChooseLocation(false);
        eggLocationButton.Clicked += async (_, _) => await ChooseLocation(true);
        metDateEnabled.CheckedChanged += (_, _) => metDatePicker.IsEnabled = metDateEnabled.IsChecked;
        eggDateEnabled.CheckedChanged += (_, _) => eggDatePicker.IsEnabled = eggDateEnabled.IsChecked;

        var editorScroll = new ScrollView();
        // Fearow #022: same editor section labels, layout and accent-handling
        // as the native BDSP editor; underlying Pokémon models stay isolated.
        var tabRow = PokemonWorkspaceChrome.CreateEditorTabRow(
            editorTabButtons, SpearowGameTheme.Banner(SaveExportNaming.GameProfile.LuminescentPlatinum),
            async tabIndex => await SelectEditorTabAsync(tabIndex, editorScroll));
        tabStrip.Content = tabRow;
        statsPanel.IsVisible = movesPanel.IsVisible = extrasPanel.IsVisible = false;

        var scrollContents = new VerticalStackLayout
        {
            Padding = compactStyle ? new Thickness(0, 5, 0, 5) : new Thickness(0, 9, 0, 9),
            Children = { overviewPanel, statsPanel, movesPanel, extrasPanel },
        };
        editorPanel = new Grid { RowSpacing = compactStyle ? 6 : 8 };
        editorPanel.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        editorPanel.RowDefinitions.Add(new RowDefinition { Height = GridLength.Star });
        Grid.SetRow(tabStrip, 0);
        editorScroll.Content = scrollContents;
        Grid.SetRow(editorScroll, 1);
        editorPanel.Children.Add(tabStrip);
        editorPanel.Children.Add(editorScroll);
        editorPanel.SizeChanged += (_, _) => UpdateEditorControlWidths();

        // The dossier always lives in its own scroll view. Only Grid positions
        // change between phone, tablet, book and Flex, so no native control is
        // detached/reparented during a hinge movement.
        identityScroll.Content = identityPanel;
        detailRegion = new Grid
        {
            Padding = compactStyle ? new Thickness(9, 8, 9, 7) : new Thickness(12, 12, 12, 8),
            ColumnSpacing = 12, RowSpacing = 10,
        };
        detailRegion.Children.Add(identityScroll);
        detailRegion.Children.Add(editorPanel);

        var apply = PokemonTheme.PrimaryButton("✓ Apply preview");
        apply.MinimumHeightRequest = 56;
        apply.BackgroundColor = SpearowGameTheme.Banner(SaveExportNaming.GameProfile.LuminescentPlatinum);
        SemanticProperties.SetDescription(apply, "Apply the pending Pokémon edits to an in-memory preview");
        apply.Clicked += async (_, _) => await ApplyPreview();
        var discard = PokemonTheme.SecondaryButton("↺ Discard");
        discard.MinimumHeightRequest = 56;
        SemanticProperties.SetDescription(discard, "Discard the in-memory preview for this Pokémon");
        discard.Clicked += async (_, _) =>
        {
            session.Discard(location);
            LoadCurrent();
            await DisplayAlert("Preview discarded", "Original save data is unchanged.", "OK");
        };
        var footer = new Grid
        {
            BackgroundColor = PokemonTheme.Background,
            Padding = new Thickness(12, 6, 12, 12), ColumnSpacing = 9,
        };
        footer.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(2, GridUnitType.Star) });
        footer.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Star });
        Grid.SetColumn(discard, 1);
        footer.Children.Add(apply);
        footer.Children.Add(discard);

        var page = new Grid();
        page.RowDefinitions.Add(new RowDefinition { Height = GridLength.Star });
        page.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        Grid.SetRow(footer, 1);
        page.Children.Add(detailRegion);
        page.Children.Add(footer);
        Content = page;
        ApplyDetailLayout();
        SizeChanged += (_, _) =>
        {
            if (Width > 0 && Height > 0)
                ApplyDetailLayout();
        };

        for (int i = 0; i < 25; i++)
        {
            naturePicker.Items.Add(PokemonText.Nature(i));
            statNaturePicker.Items.Add(PokemonText.Nature(i));
        }
        LoadCurrent();
    }

    private readonly Grid detailRegion;
    private readonly Grid editorPanel;
    private readonly ScrollView identityScroll = new();
    private readonly Label detailLayoutStatus = PokemonTheme.Hint("");
    private readonly Border identityPanel;
    private readonly Border overviewPanel;
    private readonly Border statsPanel;
    private readonly Border movesPanel;
    private readonly Border extrasPanel;
    private bool observingDetailHinge;
    private double? detailHingeAngle;
    private string? detailMode;
    private double lastDetailWidth;
    private double lastDetailHeight;

    private void ConfigureIvSummaryLayout(bool narrow)
    {
        if (compactIvSummary == narrow && ivSummaryGrid.RowDefinitions.Count > 0)
            return;
        compactIvSummary = narrow;
        ivSummaryGrid.ColumnDefinitions.Clear();
        ivSummaryGrid.RowDefinitions.Clear();
        ivSummaryGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Star });
        if (narrow)
        {
            ivSummaryGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            ivSummaryGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            Grid.SetColumn(potentialSection, 0);
            Grid.SetRow(potentialSection, 0);
            Grid.SetColumn(hiddenPowerSection, 0);
            Grid.SetRow(hiddenPowerSection, 1);
        }
        else
        {
            ivSummaryGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Star });
            ivSummaryGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            Grid.SetColumn(potentialSection, 0);
            Grid.SetRow(potentialSection, 0);
            Grid.SetColumn(hiddenPowerSection, 1);
            Grid.SetRow(hiddenPowerSection, 0);
        }
    }

    private void UpdateEditorControlWidths()
    {
        // Editor width is different from window width in Book/tablet modes.
        double paneWidth = editorPanel.Width > 0 ? editorPanel.Width : Math.Max(300, Width - 25);
        bool narrow = paneWidth < 500;
        ConfigureIvSummaryLayout(narrow);
        // The strip scrolls horizontally when four good-sized touch targets
        // cannot fit on the folded phone or one half of a Book display.
        double tabWidth = Math.Max(102, (paneWidth - 21) / 4);
        for (int i = 0; i < editorTabButtons.Length; i++)
            editorTabButtons[i].WidthRequest = tabWidth;
    }

    private async Task SelectEditorTabAsync(int index, ScrollView scroll)
    {
        if (switchingTab || index == currentTab)
            return;
        switchingTab = true;
        try
        {
            bool animate = !PokelabPreferences.ReducedMotion;
            if (animate)
                await scroll.FadeTo(0.35, 65);

            currentTab = index;
            overviewPanel.IsVisible = index == 0;
            statsPanel.IsVisible = index == 1;
            movesPanel.IsVisible = index == 2;
            extrasPanel.IsVisible = index == 3;
            PokemonWorkspaceChrome.ApplyEditorTabSelection(
                editorTabButtons, index, SpearowGameTheme.Banner(SaveExportNaming.GameProfile.LuminescentPlatinum));
            await scroll.ScrollToAsync(0, 0, false);
            if (animate)
                await scroll.FadeTo(1, 115);
        }
        finally
        {
            scroll.Opacity = 1;
            switchingTab = false;
        }
    }

    private void ApplyDetailLayout()
    {
        double width = Width > 0 ? Width : 400;
        double height = Height > 0 ? Height : 700;
        string mode = PokemonWorkspaceChrome.GetEditorMode(
            width, height, detailHingeAngle, PokelabPreferences.FoldableLayout);

        if (mode == detailMode && Math.Abs(width - lastDetailWidth) < 15 &&
            Math.Abs(height - lastDetailHeight) < 15)
            return;

        detailMode = mode;
        lastDetailWidth = width;
        lastDetailHeight = height;
        detailRegion.ColumnDefinitions.Clear();
        detailRegion.RowDefinitions.Clear();
        detailRegion.RowSpacing = mode == "flex" ? 18 : 10;
        detailRegion.ColumnSpacing = mode == "book" ? 20 : 12;

        if (mode is "tablet" or "book")
        {
            // A usable dossier width fixes the cut-off egg/Pokérus pills seen
            // in the original 225-dp tablet column. Book uses balanced halves.
            double dossierWidth = Math.Clamp(width * 0.34, 315, 390);
            detailRegion.ColumnDefinitions.Add(new ColumnDefinition
            {
                Width = mode == "book" ? GridLength.Star : new GridLength(dossierWidth),
            });
            detailRegion.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Star });
            detailRegion.RowDefinitions.Add(new RowDefinition { Height = GridLength.Star });
            Grid.SetColumn(identityScroll, 0); Grid.SetRow(identityScroll, 0);
            Grid.SetColumn(editorPanel, 1); Grid.SetRow(editorPanel, 0);
        }
        else if (mode == "flex")
        {
            // Partially folded in landscape: sprite/dossier above the hinge;
            // tabs and editor below. Each zone scrolls within its own half.
            detailRegion.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Star });
            detailRegion.RowDefinitions.Add(new RowDefinition { Height = new GridLength(0.9, GridUnitType.Star) });
            detailRegion.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1.1, GridUnitType.Star) });
            Grid.SetColumn(identityScroll, 0); Grid.SetRow(identityScroll, 0);
            Grid.SetColumn(editorPanel, 0); Grid.SetRow(editorPanel, 1);
        }
        else
        {
            detailRegion.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Star });
            // Bound the dossier height on cover-screen mode so the editor and
            // its action buttons do not start below the visible viewport.
            detailRegion.RowDefinitions.Add(new RowDefinition
            {
                Height = new GridLength(Math.Clamp(height * 0.30, 175, 275))
            });
            detailRegion.RowDefinitions.Add(new RowDefinition { Height = GridLength.Star });
            Grid.SetColumn(identityScroll, 0); Grid.SetRow(identityScroll, 0);
            Grid.SetColumn(editorPanel, 0); Grid.SetRow(editorPanel, 1);
        }
        string name = mode switch
        {
            "tablet" => "Tablet · side-by-side editor",
            "book" => "Book · left dossier, right editor",
            "flex" => "Flex · dossier above, editor below",
            _ => "Phone",
        };
        string angle = detailHingeAngle is double value ? $" · hinge {value:0}°" : "";
        detailLayoutStatus.Text = name + angle;
        UpdateEditorControlWidths();
    }

    private void OnDetailHingeChanged(object? sender, HingeAngleChangedEventArgs e)
    {
        MainThread.BeginInvokeOnMainThread(() => SetDetailHingeAngle(e.HingeAngleInDegrees));
    }

    private void SetDetailHingeAngle(double angle)
    {
        double? next = angle is > 0 and <= 220 && !double.IsNaN(angle) ? angle : null;
        if (next == detailHingeAngle ||
            (next is double n && detailHingeAngle is double prior &&
             Math.Abs(prior - n) < 4 &&
             (prior is >= 25 and <= 150) == (n is >= 25 and <= 150)))
            return;
        detailHingeAngle = next;
        ApplyDetailLayout();
    }

    private async Task RefreshDetailHingeAsync()
    {
        try
        {
            double angle = await DualScreenInfo.Current.GetHingeAngleAsync();
            MainThread.BeginInvokeOnMainThread(() => SetDetailHingeAngle(angle));
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"Detail hinge sensor unavailable: {ex.Message}");
        }
    }

    protected override void OnAppearing()
    {
        base.OnAppearing();
        if (!observingDetailHinge)
        {
            observingDetailHinge = true;
            DualScreenInfo.Current.HingeAngleChanged += OnDetailHingeChanged;
        }
        _ = RefreshDetailHingeAsync();
        ApplyDetailLayout();
    }

    protected override void OnDisappearing()
    {
        base.OnDisappearing();
        if (observingDetailHinge)
        {
            DualScreenInfo.Current.HingeAngleChanged -= OnDetailHingeChanged;
            observingDetailHinge = false;
        }
    }

    private readonly Label[] battleStatLabels = new Label[6];

    private static Label Section(string title) => new()
    {
        Text = title,
        FontSize = 18,
        FontAttributes = FontAttributes.Bold,
        Margin = new Thickness(0, 10, 0, 0),
    };

    private static void AddStatCell(Grid grid, View view, int column, int row)
    {
        Grid.SetColumn(view, column);
        Grid.SetRow(view, row);
        grid.Children.Add(view);
    }

    /// <summary>
    /// Rebuild the Info gender control whenever the form changes. The picker
    /// contains only compatible choices; singleton choices are visible but
    /// disabled. The underlying PKM is NOT changed until Apply preview.
    /// </summary>
    private void RefreshGenderOptions(ushort species, byte form, int preferredGender)
    {
        var allowed = LumiCompatibility.AllowedGenders(species, form);
        int selection = allowed.Contains(preferredGender) ? preferredGender : allowed[0];
        updatingGenderOptions = true;
        try
        {
            genderPicker.Items.Clear();
            visibleGenderIds.Clear();
            foreach (int value in allowed)
            {
                visibleGenderIds.Add(value);
                genderPicker.Items.Add(value switch
                {
                    0 => "♂ Male",
                    1 => "♀ Female",
                    _ => "◇ Genderless",
                });
            }
            genderPicker.SelectedIndex = visibleGenderIds.IndexOf(selection);
            genderPicker.IsEnabled = allowed.Count > 1;
        }
        finally
        {
            updatingGenderOptions = false;
        }
        RefreshGenderCompatibilityHint();
    }

    private void RefreshGenderCompatibilityHint()
    {
        var pokemon = session.GetCurrent(location);
        byte form = formPicker.SelectedIndex >= 0 && formPicker.SelectedIndex < visibleFormIds.Count
            ? visibleFormIds[formPicker.SelectedIndex] : pokemon.Form;
        int gender = SelectedGender;
        if (gender < 0)
        {
            genderCompatibilityInfo.Text = "No compatible gender selection available.";
            genderCompatibilityInfo.TextColor = PokemonTheme.Yellow;
            return;
        }

        int? fixedGender = LumiCompatibility.RequiredGender(pokemon.Species, form);
        if (fixedGender is int required)
        {
            string rule = required switch
            {
                0 => "Male only",
                1 => "Female only",
                _ => "Genderless",
            };
            bool correctingRecord = pokemon.Gender != required;
            genderCompatibilityInfo.Text = correctingRecord
                ? $"🔒 {rule} for this form. Gender is locked; Apply preview will propose a correction to the original gender."
                : $"🔒 {rule} for this species/form. Gender is locked by Luminescent's personal table.";
            genderCompatibilityInfo.TextColor = correctingRecord ? PokemonTheme.Yellow : PokemonTheme.Green;
            return;
        }

        var warning = LumiCompatibility.FormGenderWarning(pokemon.Species, form, gender);
        if (warning is not null)
        {
            genderCompatibilityInfo.Text = "⚠ " + warning;
            genderCompatibilityInfo.TextColor = PokemonTheme.Yellow;
            return;
        }
        genderCompatibilityInfo.Text = "✓ Male or Female supported. Genderless is not available for this form.";
        genderCompatibilityInfo.TextColor = PokemonTheme.Green;
    }

    private void LoadCurrent()
    {
        loadingCurrent = true;
        var pk = session.GetCurrent(location);
        heading.Text = PokemonText.Summary(pk);
        // The displayed sprite must reflect the currently selected form, not just the species.
        UpdateFormArtwork(pk.Species, pk.Form, pk.IsShiny);
        heldItemId = (ushort)pk.HeldItem;
        UpdateHeldItemButton();
        formPicker.Items.Clear();
        visibleFormIds.Clear();
        int formCount = Math.Max(1, (int)PersonalTable.BDSPLUMI.GetFormEntry(pk.Species, 0).FormCount);
        foreach (var option in LumiCompatibility.GetFormChoices(pk.Species, pk.Form, formCount))
        {
            visibleFormIds.Add(option.Value);
            formPicker.Items.Add(option.Label);
        }
        int hidden = Math.Max(0, formCount - visibleFormIds.Count);
        formSafetyInfo.Text = LumiCompatibility.FormWarning(pk.Species, pk.Form)
            ?? (hidden > 0
                ? $"{hidden} unverified alternate form(s) hidden to avoid Ditto or incorrect models in-game."
                : "Only forms reviewed against the official 2.2F Pokédex are available.");
        formPicker.IsEnabled = visibleFormIds.Count > 1;
        formPicker.SelectedIndex = visibleFormIds.IndexOf(pk.Form);
        RefreshGenderOptions(pk.Species, pk.Form, pk.Gender);
        nicknameEntry.Text = pk.IsNicknamed ? pk.Nickname : "";
        shinySwitch.IsToggled = pk.IsShiny;
        shinyInfo.Text = pk.IsShiny ? "Currently shiny ✨" : "Currently not shiny";
        previewStatus.Text = session.HasDraft(location)
            ? "✎ Preview active (RAM only)"
            : "Showing original Pokémon data";

        // The active friendship value selects OT or HT based on CurrentHandler.
        // Neither value is overwritten merely by opening the editor.
        friendshipEntry.Text = pk.CurrentFriendship.ToString(CultureInfo.InvariantCulture);
        friendshipSlider.Value = pk.CurrentFriendship;
        friendshipValueLabel.Text = $"Current friendship: {pk.CurrentFriendship} / 255";
        friendshipHandlerLabel.Text = pk.CurrentHandler == 0
            ? "Active handler: Original Trainer (OT)"
            : "Active handler: Handling Trainer (HT)";
        levelEntry.Text = pk.CurrentLevel.ToString(CultureInfo.InvariantCulture);
        int[] ivs = [pk.IV_HP, pk.IV_ATK, pk.IV_DEF, pk.IV_SPA, pk.IV_SPD, pk.IV_SPE];
        int[] evs = [pk.EV_HP, pk.EV_ATK, pk.EV_DEF, pk.EV_SPA, pk.EV_SPD, pk.EV_SPE];
        for (int i = 0; i < 6; i++)
        {
            ivEntries[i].Text = ivs[i].ToString(CultureInfo.InvariantCulture);
            evEntries[i].Text = evs[i].ToString(CultureInfo.InvariantCulture);
        }

        naturePicker.SelectedIndex = pk.Nature is >= 0 and < 25 ? pk.Nature : -1;
        statNaturePicker.SelectedIndex = pk.StatNature is >= 0 and < 25 ? pk.StatNature : -1;

        PopulateAbilityPicker(pk);
        for (int i = 0; i < 6; i++)
            markingStates[i] = pk.GetMarking(i);
        UpdateMarkingButtons();
        // A save can retain historical/unknown values. Never force users to replace
        // them just to edit IVs, moves or markings.
        if (!originGameIds.Contains(pk.Version))
        {
            originGameIds.Add(pk.Version);
            originGamePicker.Items.Add($"Keep current origin ID #{pk.Version} (unverified)");
        }
        if (!ballIds.Contains(pk.Ball))
        {
            ballIds.Add(pk.Ball);
            ballPicker.Items.Add($"Keep current ball ID #{pk.Ball} (unverified)");
        }
        originGamePicker.SelectedIndex = originGameIds.IndexOf(pk.Version);
        ballPicker.SelectedIndex = ballIds.IndexOf(pk.Ball);
        metLocationId = pk.Met_Location;
        eggLocationId = pk.Egg_Location;
        metLevelEntry.Text = pk.Met_Level.ToString(CultureInfo.InvariantCulture);
        metDateEnabled.IsChecked = pk.MetDate.HasValue;
        metDatePicker.Date = pk.MetDate?.ToDateTime(TimeOnly.MinValue) ?? DateTime.Today;
        metDatePicker.IsEnabled = metDateEnabled.IsChecked;
        eggDateEnabled.IsChecked = pk.EggMetDate.HasValue;
        eggDatePicker.Date = pk.EggMetDate?.ToDateTime(TimeOnly.MinValue) ?? DateTime.Today;
        eggDatePicker.IsEnabled = eggDateEnabled.IsChecked;
        fatefulEncounterBox.IsChecked = pk.FatefulEncounter;
        encounterIdentity.Text = $"Original Trainer: {pk.OT_Name}  •  TID: {pk.TID16}  •  SID: {pk.SID16}\n" +
            $"PID: 0x{pk.PID:X8}  •  Encryption Constant: 0x{pk.EncryptionConstant:X8}  •  Handler: {(pk.CurrentHandler == 0 ? "OT" : "HT")}";
        for (int i = 0; i < relearnMoveIds.Length; i++)
        {
            relearnMoveIds[i] = pk.GetRelearnMove(i);
            UpdateRelearnMoveButton(i);
        }
        isEggBox.IsChecked = pk.IsEgg;
        syncingPokerusBoxes = true;
        pokerusInfectedBox.IsChecked = pk.PKRS_Days > 0;
        pokerusCuredBox.IsChecked = pk.PKRS_Days == 0 && pk.PKRS_Strain > 0;
        syncingPokerusBoxes = false;
        // The picker supports standard infectious durations (1–4). If an unusual
        // record exceeds that range, merely opening the editor must NOT alter it.
        pokerusDaysPicker.SelectedIndex = Math.Clamp(pk.PKRS_Days > 0 ? pk.PKRS_Days : 1, 1, 4) - 1;
        pokerusDurationChanged = false;
        UpdateSpeciesSizeReference(pk.Species, pk.Form);
        loadedSizeReference.Text = $"Loaded individual values: Height {pk.HeightScalar}/255 · Weight {pk.WeightScalar}/255";
        heightScalarSlider.Value = pk.HeightScalar;
        weightScalarSlider.Value = pk.WeightScalar;
        scaleScalarSlider.Value = pk.HeightScalar; // PB8LUMI does not store Scale separately.
        UpdateSizeText(heightSizeLabel, heightScalarSlider.Value);
        UpdateSizeText(weightSizeLabel, weightScalarSlider.Value);
        UpdateDetailedScaleText(scaleSizeLabel, scaleScalarSlider.Value);
        UpdateIndividualSizeEstimate();

        int[] storedPP = [pk.Move1_PP, pk.Move2_PP, pk.Move3_PP, pk.Move4_PP];
        int[] storedUps = [pk.Move1_PPUps, pk.Move2_PPUps, pk.Move3_PPUps, pk.Move4_PPUps];
        for (int i = 0; i < 4; i++)
        {
            moveIds[i] = pk.GetMove(i);
            movePPs[i] = storedPP[i];
            movePPUps[i] = storedUps[i];
            RefreshMoveEditors(i);
        }
        RefreshMoveSummary();
        UpdateBattleStats(pk);
        loadingCurrent = false;
        UpdateLocationButtons();
        RefreshIvEvIndicators();
        RefreshPokerusStatus();
        RefreshDossierStatuses();
    }

    /// <summary>
    /// Keep the dossier badges in sync with the saved/RAM-preview Pokémon and
    /// any still-unapplied changes in the Extra tab. Egg and Pokérus are
    /// independent: an egg can also be infected or cured.
    /// </summary>
    private void RefreshDossierStatuses()
    {
        if (loadingCurrent)
            return;

        PB8LUMI pk = session.GetCurrent(location);
        bool eggPending = pk.IsEgg != isEggBox.IsChecked;
        eggDossierStatus.Text = isEggBox.IsChecked
            ? (eggPending ? "🥚 EGG · pending" : "🥚 EGG")
            : (eggPending ? "✓ NOT AN EGG · pending" : "✓ NOT AN EGG");
        eggDossierStatus.TextColor = eggPending ? PokemonTheme.Yellow
            : isEggBox.IsChecked ? PokemonTheme.Cream : PokemonTheme.Muted;

        int status = SelectedPokerusState;
        bool pokerusPending = status != GetPokerusState(pk) ||
            (status == 1 && pokerusDurationChanged && pk.PKRS_Days != SelectedPokerusDays);
        int days = pokerusPending ? SelectedPokerusDays : pk.PKRS_Days;
        string text = status switch
        {
            1 => $"🦠 INFECTED · {days}d",
            2 => "✓ POKÉRUS CURED",
            _ => "POKÉRUS: NONE",
        };
        pokerusDossierStatus.Text = pokerusPending ? text + " · pending" : text;
        pokerusDossierStatus.TextColor = pokerusPending ? PokemonTheme.Yellow : status switch
        {
            1 => Microsoft.Maui.Graphics.Color.FromArgb("#FFBE7C"),
            2 => PokemonTheme.Green,
            _ => PokemonTheme.Muted,
        };
    }

    // Off = never infected, Active = remaining days > 0, Cured = strain > 0 and days == 0.
    private static int GetPokerusState(PB8LUMI pk) =>
        pk.PKRS_Days > 0 ? 1 : pk.PKRS_Strain > 0 ? 2 : 0;

    private int SelectedPokerusState =>
        pokerusCuredBox.IsChecked ? 2 : pokerusInfectedBox.IsChecked ? 1 : 0;

    private int SelectedPokerusDays => pokerusDaysPicker.SelectedIndex + 1;

    // A strain's legal infectious duration is (strain & 3) + 1.
    // Never replace a compatible existing strain. If more days are requested,
    // use a strain that supports that duration and disclose the change in UI.
    private static int GetCompatiblePokerusStrain(int existingStrain, int days)
    {
        if (existingStrain > 0 && Pokerus.IsDurationValid(existingStrain, days, out _))
            return existingStrain;
        return Math.Max(1, days - 1); // 1/2 days: strain 1; 3: strain 2; 4: strain 3.
    }

    private void RefreshPokerusStatus()
    {
        if (loadingCurrent)
            return;
        var pk = session.GetCurrent(location);
        int state = SelectedPokerusState;
        int original = GetPokerusState(pk);
        pokerusDaysPicker.IsEnabled = state == 1;
        int requestedDays = SelectedPokerusDays;
        if (state == 1 && requestedDays is >= 1 and <= 4)
        {
            int proposedStrain = GetCompatiblePokerusStrain(pk.PKRS_Strain, requestedDays);
            pokerusDaysHint.Text = proposedStrain != pk.PKRS_Strain && pk.PKRS_Strain != 0
                ? $"Strain {pk.PKRS_Strain} allows up to {Pokerus.GetMaxDuration(pk.PKRS_Strain)} day(s). " +
                  $"Choosing {requestedDays} day(s) requires changing the strain to {proposedStrain} on Apply preview."
                : "Duration is compatible with the strain. Countdown follows game-day transitions, not time spent in the app.";
        }
        else
        {
            pokerusDaysHint.Text = "Select Infected to edit the remaining 1–4 calendar days.";
        }

        bool dayChanged = state == 1 && pokerusDurationChanged && pk.PKRS_Days != requestedDays;
        if (state != original || dayChanged)
        {
            pokerusStatusLabel.Text = state switch
            {
                1 => $"Pending: infected • {requestedDays} day(s) • strain {GetCompatiblePokerusStrain(pk.PKRS_Strain, requestedDays)}",
                2 => $"Pending: cured / immune • strain {Math.Max(1, pk.PKRS_Strain)} • 0 days",
                _ => "Pending: no Pokérus • strain 0 • 0 days",
            };
            return;
        }
        pokerusStatusLabel.Text = state switch
        {
            1 => $"Currently infected • strain {pk.PKRS_Strain} • {pk.PKRS_Days} day(s) remaining",
            2 => $"Cured / immune • strain {pk.PKRS_Strain} • 0 days remaining",
            _ => "No Pokérus • strain 0 • 0 days remaining",
        };
    }

    private static void ApplyPokerusState(PB8LUMI pk, int desiredState, int requestedDays, bool durationEdited)
    {
        int originalState = GetPokerusState(pk);
        if (desiredState == originalState && !(desiredState == 1 && durationEdited))
            return; // No Pokérus changes, so preserve all original bytes.

        if (desiredState == 0)
        {
            pk.PKRS_Days = 0;
            pk.PKRS_Strain = 0;
        }
        else if (desiredState == 2)
        {
            if (pk.PKRS_Strain == 0)
                pk.PKRS_Strain = 1;
            pk.PKRS_Days = 0;
        }
        else
        {
            if (requestedDays is < 1 or > 4)
                throw new ArgumentOutOfRangeException(nameof(requestedDays));
            pk.PKRS_Strain = GetCompatiblePokerusStrain(pk.PKRS_Strain, requestedDays);
            pk.PKRS_Days = requestedDays;
        }
    }

    private void UpdateSpeciesSizeReference(ushort species, byte form)
    {
        // BDSP/Luminescent personal-table height is in centimetres, and
        // weight is in hectograms. Divide by 100 for metres, 10 for kg.
        sizeReferenceSpecies = species;
        sizeReferenceForm = form;
        var info = PersonalTable.BDSPLUMI.GetFormEntry(species, form);
        speciesSizeReference.Text = info.Height > 0 && info.Weight > 0
            ? $"Pokédex standard: {info.Height / 100.0:0.0} m tall · {info.Weight / 10.0:0.0} kg"
            : "Pokédex standard measurements unavailable for this species/form.";
        UpdateIndividualSizeEstimate();
    }

    private void UpdateIndividualSizeEstimate()
    {
        if (sizeReferenceSpecies == 0)
            return;
        var info = PersonalTable.BDSPLUMI.GetFormEntry(sizeReferenceSpecies, sizeReferenceForm);
        if (info.Height <= 0 || info.Weight <= 0)
        {
            estimatedIndividualSize.Text = "Estimated individual size: unavailable for this form.";
            return;
        }

        byte h = (byte)RoundSizeScalar(heightScalarSlider.Value);
        byte w = (byte)RoundSizeScalar(weightScalarSlider.Value);
        // Reuse PKHeX.Core's actual scalar model instead of inventing a linear kg/m mapping.
        // Species table values here are centimetres and hectograms respectively.
        double metres = PB7.GetHeightAbsolute(info, h) / 100.0;
        double kilograms = PB7.GetWeightAbsolute(info, h, w) / 10.0;
        estimatedIndividualSize.Text = $"Estimated individual: {metres:0.00} m · {kilograms:0.00} kg";
        UpdateSizeText(heightSizeLabel, h);
        heightSizeLabel.Text += $"\n≈ {metres:0.00} m";
        UpdateSizeText(weightSizeLabel, w);
        weightSizeLabel.Text += $"\n≈ {kilograms:0.00} kg";
    }

    private static View CreateSizeSliderRow(Slider slider, Label rating) =>
        PokemonWorkspaceChrome.CreateSizeSliderRow(slider, rating);

    private static int RoundSizeScalar(double value) =>
        Math.Clamp((int)Math.Round(value, MidpointRounding.AwayFromZero), 0, 255);

    private static void UpdateSizeText(Label target, double sliderValue) =>
        target.Text = PokemonWorkspaceChrome.DescribeSizeScalar((byte)RoundSizeScalar(sliderValue));

    private static void UpdateDetailedScaleText(Label target, double sliderValue) =>
        target.Text = PokemonWorkspaceChrome.DescribeDetailedSizeScalar((byte)RoundSizeScalar(sliderValue));

    private static View DateLine(CheckBox check, DatePicker? picker, string label)
    {
        var row = new HorizontalStackLayout { Spacing = 7, VerticalOptions = LayoutOptions.Center };
        row.Children.Add(check);
        row.Children.Add(new Label { Text = label, VerticalTextAlignment = TextAlignment.Center });
        if (picker is not null)
        {
            picker.HorizontalOptions = LayoutOptions.Fill;
            row.Children.Add(picker);
        }
        return row;
    }

    private void UpdateMarkingButtons()
    {
        for (int i = 0; i < markingButtons.Length; i++)
        {
            int state = markingStates[i];
            markingButtons[i].Text = $"{MarkShapes[i]}\n{(state == 0 ? "Off" : state == 1 ? "Blue" : state == 2 ? "Pink" : "Other")}";
            markingButtons[i].TextColor = state switch
            {
                1 => Microsoft.Maui.Graphics.Color.FromArgb("#78B6FA"),
                2 => Microsoft.Maui.Graphics.Color.FromArgb("#F2A4CF"),
                _ => PokemonTheme.Cream,
            };
        }
    }

    private static string GetOriginGameName(int id)
    {
        if (id == (int)GameVersion.BDSPLUMI)
            return "Luminescent Platinum";
        var names = GameInfo.Strings.gamelist;
        return id >= 0 && id < names.Length && !string.IsNullOrWhiteSpace(names[id])
            ? names[id] : ((GameVersion)id).ToString();
    }

    private GameVersion SelectedOriginGame =>
        originGamePicker.SelectedIndex >= 0 && originGamePicker.SelectedIndex < originGameIds.Count
            ? (GameVersion)originGameIds[originGamePicker.SelectedIndex]
            : GameVersion.BDSPLUMI;

    private void UpdateLocationButtons()
    {
        if (loadingCurrent)
            return;
        metLocationButton.Text = LocationLabel(false, metLocationId);
        eggLocationButton.Text = LocationLabel(true, eggLocationId);
    }

    private string LocationLabel(bool egg, int id)
    {
        try
        {
            var list = GameInfo.GetLocationList(SelectedOriginGame, EntityContext.Gen8bLumi, egg);
            var match = list.FirstOrDefault(x => x.Value == id);
            return $"{(egg ? "Egg" : "Met")}: {(match?.Text ?? "Unknown location")} (#{id})";
        }
        catch
        {
            return $"{(egg ? "Egg" : "Met")} location ID #{id}";
        }
    }

    private async Task ChooseLocation(bool egg)
    {
        int current = egg ? eggLocationId : metLocationId;
        await Navigation.PushAsync(new MetLocationPickerPage(SelectedOriginGame, current, egg, chosen =>
        {
            if (egg) eggLocationId = chosen;
            else metLocationId = chosen;
            UpdateLocationButtons();
        }));
    }

    private void UpdateFormArtwork(ushort species, byte form, bool shiny)
    {
        var artwork = PokemonSprite.Resolve(species, form, shiny);
        sprite.Source = artwork.Source;
        sprite.IsVisible = artwork.HasArtwork;
        spriteFallback.IsVisible = !artwork.HasArtwork;
        spriteCaption.Text = artwork.Caption;
        spriteCaption.TextColor = artwork.HasArtwork ? PokemonTheme.Cream : PokemonTheme.Yellow;
    }

    private void PopulateAbilityPicker(PB8LUMI pk)
    {
        abilityPicker.Items.Clear();
        abilitySlots.Clear();
        int selectedAbility = -1;
        int count = Math.Min(3, pk.PersonalInfo.AbilityCount);
        for (int i = 0; i < count; i++)
        {
            int id = pk.PersonalInfo.GetAbilityAtIndex(i);
            abilityPicker.Items.Add($"{(i == 2 ? "Hidden" : $"Slot {i + 1}")}: {PokemonText.Ability(id)} (#{id})");
            abilitySlots.Add(i);
            if (id == pk.Ability && (selectedAbility < 0 || pk.AbilityNumber == (1 << i)))
                selectedAbility = i;
        }
        if (selectedAbility < 0)
        {
            abilityPicker.Items.Insert(0, $"Keep current: {PokemonText.Ability(pk.Ability)} (#{pk.Ability})");
            abilitySlots.Insert(0, -1);
            selectedAbility = 0;
        }
        abilityPicker.SelectedIndex = selectedAbility;

    }

    /// <summary>
    /// Matches PKHeX.Core's PKM.PotentialRating and GetPotentialString() thresholds.
    /// IVs and EVs are shown in UI order: HP, Atk, Def, SpA, SpD, Speed.
    /// </summary>
    private void RefreshIvEvIndicators()
    {
        if (loadingCurrent || ivEntries.Any(entry => entry is null) || evEntries.Any(entry => entry is null))
            return;

        int ivSum = 0;
        int[] ivValues = new int[6];
        bool validIVs = true;
        for (int i = 0; i < 6; i++)
        {
            if (!int.TryParse(ivEntries[i].Text?.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out int iv) || iv is < 0 or > 31)
            {
                validIVs = false;
                break;
            }
            ivSum += iv;
            ivValues[i] = iv;
        }
        // Updating a plain button does not trigger an Android Picker re-layout.
        // In particular, this avoids re-selecting a native dialog during IV edits.
        int selectedType = -1;
        if (validIVs)
        {
            // PKHeX.Core order: HP, Atk, Def, Speed, SpA, SpD.
            int[] coreIVs = [ivValues[0], ivValues[1], ivValues[2], ivValues[5], ivValues[3], ivValues[4]];
            selectedType = HiddenPower.GetType(coreIVs);
        }
        string typeLabel = selectedType is >= 0 and < 16
            ? HiddenPowerTypeNames[selectedType]
            : "Choose Hidden Power type";
        string buttonText = $"Hidden Power: {typeLabel}  ▾";
        if (hiddenPowerTypeButton.Text != buttonText)
            hiddenPowerTypeButton.Text = buttonText;
        ivPotentialLabel.Text = validIVs ? GetPotentialStars(ivSum) : "Enter six valid IVs";
        ivTotalLabel.Text = validIVs
            ? $"IV total: {ivSum} / 186  •  {RatingDescription(ivSum)}"
            : "IV total: incomplete or invalid (0–31 per stat)";

        int evSum = 0;
        bool validEVs = true;
        for (int i = 0; i < 6; i++)
        {
            if (!int.TryParse(evEntries[i].Text?.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out int ev) || ev is < 0 or > 252)
            {
                validEVs = false;
                break;
            }
            evSum += ev;
        }
        evTotalLabel.Text = validEVs
            ? $"EV total: {evSum} / 510" + (evSum > 510 ? "  •  Over the limit!" : "")
            : "EV total: incomplete or invalid (0–252 per stat)";
        evTotalLabel.TextColor = !validEVs || evSum > 510 ? PokemonTheme.Scarlet : PokemonTheme.Muted;
    }

    /// <summary>
    /// A managed, scrollable chooser is more reliable than Android's native
    /// Picker dialog on narrow foldable displays. No native list dialog is used.
    /// </summary>
    private async Task ShowHiddenPowerChooserAsync()
    {
        if (hiddenPowerChooserOpen || loadingCurrent)
            return;

        hiddenPowerChooserOpen = true;
        var choices = new VerticalStackLayout { Spacing = 8, Padding = new Thickness(18, 14, 18, 28) };
        choices.Children.Add(PokemonTheme.Heading("Hidden Power type", 22));
        choices.Children.Add(PokemonTheme.Hint("Select a type to adjust the six IVs. Changes remain a preview until applied."));
        var cancel = PokemonTheme.SecondaryButton("Cancel");
        var page = new ContentPage
        {
            Title = "Hidden Power type",
            BackgroundColor = PokemonTheme.Background,
            Content = new ScrollView { Content = choices },
        };
        cancel.Clicked += async (_, _) => await Navigation.PopModalAsync();
        choices.Children.Add(cancel);

        for (int i = 0; i < HiddenPowerTypeNames.Length; i++)
        {
            int selectedIndex = i;
            var option = PokemonTheme.SecondaryButton(HiddenPowerTypeNames[i]);
            option.MinimumHeightRequest = 46;
            option.Clicked += async (_, _) =>
            {
                // Close the modal before changing the IV fields. This keeps
                // the editor layout detached from selection and navigation.
                await Navigation.PopModalAsync();
                ApplySelectedHiddenPowerType(selectedIndex);
            };
            choices.Children.Add(option);
        }

        // Also clear the guard on the system Back gesture.
        page.Disappearing += (_, _) => hiddenPowerChooserOpen = false;
        try
        {
            await Navigation.PushModalAsync(page);
        }
        catch
        {
            hiddenPowerChooserOpen = false;
            throw;
        }
    }

    private void ApplySelectedHiddenPowerType(int chosenType)
    {
        if (loadingCurrent || chosenType is < 0 or >= 16)
            return;

        int[] ivs = new int[6];
        for (int i = 0; i < ivs.Length; i++)
        {
            if (!int.TryParse(ivEntries[i].Text?.Trim(), NumberStyles.Integer,
                    CultureInfo.InvariantCulture, out ivs[i]) || ivs[i] is < 0 or > 31)
            {
                randomizeHint.Text = "Enter six valid IVs (0–31) before selecting a Hidden Power type.";
                RefreshIvEvIndicators();
                return;
            }
        }

        HiddenPowerIVEditor.Apply(ivs, chosenType);
        SetIVFieldValues(ivs, $"Hidden Power {HiddenPowerTypeNames[chosenType]} IVs selected. Tap Apply preview to retain them in RAM.");
    }

    private static string GetPotentialStars(int ivSum) => ivSum switch
    {
        <= 90 => "★☆☆☆",
        <= 120 => "★★☆☆",
        <= 150 => "★★★☆",
        _ => "★★★★",
    };

    private static string RatingDescription(int ivSum) => ivSum switch
    {
        <= 90 => "1/4 stars",
        <= 120 => "2/4 stars",
        <= 150 => "3/4 stars",
        _ => "4/4 stars",
    };

    // PKHeX.Core orders the last three values Speed, SpA, SpD; our UI orders
    // them SpA, SpD, Speed. Never randomise without remapping these positions.
    private static void SetRandomizedValues(Entry[] entries, ReadOnlySpan<int> values)
    {
        int[] uiOrder = [values[0], values[1], values[2], values[4], values[5], values[3]];
        for (int i = 0; i < entries.Length; i++)
            entries[i].Text = uiOrder[i].ToString(CultureInfo.InvariantCulture);
    }

    /// <summary>
    /// Batch all six field writes so the live Hidden Power and IV rating are
    /// recalculated exactly once. UI order: HP, Atk, Def, SpA, SpD, Speed.
    /// This never modifies a Pokémon or save until Apply preview is selected.
    /// </summary>
    private void SetIVFieldValues(ReadOnlySpan<int> values, string notice)
    {
        if (values.Length != ivEntries.Length)
            throw new ArgumentException("Expected six IV values.", nameof(values));
        if (loadingCurrent)
            return;
        for (int i = 0; i < values.Length; i++)
            if (values[i] is < 0 or > 31)
                throw new ArgumentOutOfRangeException(nameof(values), "IVs must be 0–31.");

        updatingIVFields = true;
        try
        {
            for (int i = 0; i < values.Length; i++)
                ivEntries[i].Text = values[i].ToString(CultureInfo.InvariantCulture);
        }
        finally
        {
            updatingIVFields = false;
        }
        RefreshIvEvIndicators();
        randomizeHint.Text = notice;
    }

    private void SetIVPreset(int value)
    {
        if (value is not (0 or 31))
            throw new ArgumentOutOfRangeException(nameof(value));
        int[] values = [value, value, value, value, value, value];
        SetIVFieldValues(values,
            $"All six IVs set to {value}. Hidden Power updated automatically. Tap Apply preview to retain them in RAM.");
    }

    private void RandomizeIVs()
    {
        // GetCurrent returns a clone. The session and original save remain untouched.
        var copy = session.GetCurrent(location);
        Span<int> values = stackalloc int[6];
        copy.SetRandomIVs(values); // Same generator the desktop StatEditor uses.
        // PKHeX.Core order: HP, Atk, Def, Speed, SpA, SpD.
        int[] uiValues = [values[0], values[1], values[2], values[4], values[5], values[3]];
        SetIVFieldValues(uiValues,
            "New IVs are in the form only. Hidden Power updated automatically. Tap Apply preview to retain them in RAM.");
    }

    private void RandomizeEVs()
    {
        Span<int> values = stackalloc int[6];
        EffortValues.SetRandom(values, session.GetCurrent(location).Format);
        SetRandomizedValues(evEntries, values);
        RefreshIvEvIndicators();
        randomizeHint.Text = "New EVs total 510. Tap Apply preview to retain them in RAM.";
    }

    private void UpdateBattleStats(PB8LUMI pk)
    {
        // Recalculated, not copied from the save's potentially injured party stats.
        ushort[] stats = pk.GetStats(pk.PersonalInfo); // H, Atk, Def, Speed, SpA, SpD
        int[] display = [stats[0], stats[1], stats[2], stats[4], stats[5], stats[3]];
        for (int i = 0; i < 6; i++)
            battleStatLabels[i].Text = display[i].ToString(CultureInfo.InvariantCulture);
        statSummary.Text = $"Stored HP: {pk.Stat_HPCurrent}/{pk.Stat_HPMax}  •  Friendship: {pk.CurrentFriendship}  •  " +
                           $"{(pk.IsShiny ? "Shiny ✨" : "Not shiny")}";
        statsNote.Text = "Battle column shows calculated stats at the selected Pokémon's current level. " +
                         "Apply a preview to recalculate after changing IVs, EVs, level or effective nature. " +
                         "Randomised IVs/EVs are not guaranteed encounter-legal.";
    }

    private int MaximumMovePP(int index, int ppUps) =>
        moveIds[index] == 0 ? 0 : session.GetCurrent(location).GetMovePP(moveIds[index], ppUps);

    private void UpdateMoveMaxPPLabel(int index)
    {
        if (moveMaxPPLabels[index] is null || movePPUpsEntries[index] is null)
            return;
        var text = movePPUpsEntries[index].Text;
        moveMaxPPLabels[index].Text =
            int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out int ups) && ups is >= 0 and <= 3
            ? $"PP (0–{MaximumMovePP(index, ups)})"
            : "PP (choose 0–3 PP Ups)";
    }

    private void UpdateMoveButton(int index)
    {
        ushort move = moveIds[index];
        string pp = movePPEntries[index]?.Text ?? movePPs[index].ToString(CultureInfo.InvariantCulture);
        string ups = movePPUpsEntries[index]?.Text ?? movePPUps[index].ToString(CultureInfo.InvariantCulture);
        moveButtons[index].Text = move == 0
            ? $"Move {index + 1}: Empty • tap to choose"
            : $"Move {index + 1}: {PokemonText.Move(move)} (#{move}) • PP {pp} • PP Ups {ups}";
    }

    private void RefreshMoveEditors(int index)
    {
        syncingMoveEditors = true;
        try
        {
            movePPEntries[index].Text = movePPs[index].ToString(CultureInfo.InvariantCulture);
            movePPUpsEntries[index].Text = movePPUps[index].ToString(CultureInfo.InvariantCulture);
        }
        finally
        {
            syncingMoveEditors = false;
        }
        UpdateMoveMaxPPLabel(index);
        UpdateMoveButton(index);
    }

    /// <summary>
    /// Read all four live PP fields before moving, exporting, or choosing a new
    /// attack. Never overwrite in-progress edits or silently clamp exhausted PP.
    /// </summary>
    private bool TryReadMoveEditors(out string error)
    {
        int[] pps = new int[4];
        int[] upsValues = new int[4];
        for (int i = 0; i < moveIds.Length; i++)
        {
            string? upsText = movePPUpsEntries[i].Text?.Trim();
            if (!int.TryParse(upsText, NumberStyles.None, CultureInfo.InvariantCulture, out int ups) || ups is < 0 or > 3)
            {
                error = $"Move {i + 1}: PP Ups must be a number from 0 to 3.";
                return false;
            }
            string? ppText = movePPEntries[i].Text?.Trim();
            if (!int.TryParse(ppText, NumberStyles.None, CultureInfo.InvariantCulture, out int pp))
            {
                error = $"Move {i + 1}: enter a whole-number PP value.";
                return false;
            }
            int maximum = MaximumMovePP(i, ups);
            if (pp < 0 || pp > maximum || (moveIds[i] == 0 && ups != 0))
            {
                error = moveIds[i] == 0
                    ? $"Move {i + 1} is empty. Set both PP and PP Ups to zero."
                    : $"Move {i + 1}: PP must be between 0 and {maximum} with {ups} PP Ups.";
                return false;
            }
            pps[i] = pp;
            upsValues[i] = ups;
        }
        Array.Copy(pps, movePPs, pps.Length);
        Array.Copy(upsValues, movePPUps, upsValues.Length);
        error = string.Empty;
        return true;
    }

    private void RefreshMoveSummary()
    {
        var present = moveIds.Where(x => x != 0).ToArray();
        bool duplicate = present.Distinct().Count() != present.Length;
        bool gap = false, seenEmpty = false;
        foreach (ushort move in moveIds)
        {
            if (move == 0) seenEmpty = true;
            else if (seenEmpty) gap = true;
        }
        moveSummary.Text = $"{present.Length}/4 moves selected" +
            (duplicate ? " • Duplicate moves: review" : "") +
            (gap ? " • Empty slot before another move" : "");
        moveSummary.TextColor = duplicate || gap ? PokemonTheme.Yellow : PokemonTheme.Muted;
    }

    private async Task MoveSlot(int index, int direction)
    {
        int target = index + direction;
        if (target < 0 || target >= moveIds.Length || loadingCurrent)
            return;
        if (!TryReadMoveEditors(out string error))
        {
            await DisplayAlert("Review PP values", error, "OK");
            return;
        }
        (moveIds[index], moveIds[target]) = (moveIds[target], moveIds[index]);
        (movePPs[index], movePPs[target]) = (movePPs[target], movePPs[index]);
        (movePPUps[index], movePPUps[target]) = (movePPUps[target], movePPUps[index]);
        RefreshMoveEditors(index);
        RefreshMoveEditors(target);
        RefreshMoveSummary();
    }

    private async Task ClearMoveSlot(int index)
    {
        if (loadingCurrent)
            return;
        // Clear this slot even if the user was correcting an invalid value.
        // Other live PP entry fields are not touched.
        moveIds[index] = 0;
        movePPs[index] = 0;
        movePPUps[index] = 0;
        RefreshMoveEditors(index);
        RefreshMoveSummary();
        await Task.CompletedTask;
    }

    private async Task CompactMoves()
    {
        if (loadingCurrent)
            return;
        if (!TryReadMoveEditors(out string error))
        {
            await DisplayAlert("Review PP values", error, "OK");
            return;
        }
        var selected = Enumerable.Range(0, 4).Where(i => moveIds[i] != 0)
            .Select(i => (Move: moveIds[i], PP: movePPs[i], Ups: movePPUps[i])).ToArray();
        for (int i = 0; i < 4; i++)
        {
            moveIds[i] = i < selected.Length ? selected[i].Move : (ushort)0;
            movePPs[i] = i < selected.Length ? selected[i].PP : 0;
            movePPUps[i] = i < selected.Length ? selected[i].Ups : 0;
            RefreshMoveEditors(i);
        }
        RefreshMoveSummary();
    }

    private void UpdateRelearnMoveButton(int index) =>
        relearnMoveButtons[index].Text = relearnMoveIds[index] == 0
            ? $"Relearn {index + 1}: Empty • choose move"
            : $"Relearn {index + 1}: {PokemonText.Move(relearnMoveIds[index])} (#{relearnMoveIds[index]})";

    private async Task ChooseRelearnMove(int index)
    {
        var pokemon = session.GetCurrent(location);
        byte form = formPicker.SelectedIndex >= 0 && formPicker.SelectedIndex < visibleFormIds.Count
            ? visibleFormIds[formPicker.SelectedIndex] : pokemon.Form;
        int level = int.TryParse(levelEntry.Text, out int selectedLevel) ? Math.Clamp(selectedLevel, 1, 100) : pokemon.CurrentLevel;
        await Navigation.PushAsync(new MovePickerPage(session.Save.MaxMoveID, relearnMoveIds[index], selected =>
        {
            relearnMoveIds[index] = selected;
            UpdateRelearnMoveButton(index);
        }, pokemon.Species, form, level));
    }

    private void UpdateHeldItemButton() =>
        heldItemButton.Text = $"Held item: {PokemonText.Item(heldItemId)} (#{heldItemId})";

    private async Task ChooseHeldItem()
    {
        await Navigation.PushAsync(new ItemPickerPage(session.Save, heldItemId, chosen =>
        {
            heldItemId = chosen;
            UpdateHeldItemButton();
        }));
    }

    // Never rewrite moves or relearn data merely because a form was selected.
    // Defaults are an explicit, confirmed RAM-only edit, using the live form and level.
    private async Task ApplyFormDefaultMovesAsync()
    {
        var pk = session.GetCurrent(location);
        if (formPicker.SelectedIndex < 0 || formPicker.SelectedIndex >= visibleFormIds.Count ||
            !int.TryParse(levelEntry.Text, out int level) || level is < 1 or > 100)
        {
            await DisplayAlert("Review form and level", "Choose a form and a level from 1 to 100 first.", "OK");
            return;
        }
        byte form = visibleFormIds[formPicker.SelectedIndex];
        if (!LumiCompatibility.IsReviewedForm(pk.Species, form))
        {
            await DisplayAlert("Unverified form", "No defaults will be applied to an unverified form.", "OK");
            return;
        }
        var reference = MoveSuggestions.Get(pk.Species, form, level, session.Save.MaxMoveID);
        if (!reference.IsOfficialLumiData || reference.DefaultMoves.Length == 0)
        {
            await DisplayAlert("No verified 2.2F defaults", "No level-appropriate defaults were found in the bundled 2.2F data for this form. Choose moves manually; other-game fallback data will not be applied.", "OK");
            return;
        }
        var defaults = reference.DefaultMoves;
        string name = form == 0 ? PokemonText.Species(pk.Species) : LumiCompatibility.FormLabel(pk.Species, form);
        string proposed = string.Join("\n", defaults.Select(PokemonText.Move));
        if (!await DisplayAlert("Use 2.2F default moves?",
            $"{name} • Lv. {level}\n\n{proposed}\n\nReplace the four battle move slots and reset PP Ups? Relearn moves and encounter data are not changed. These are suggestions, not proof of encounter legality.",
            "Use defaults", "Cancel"))
            return;
        for (int i = 0; i < moveIds.Length; i++)
        {
            ushort move = i < defaults.Length ? defaults[i] : (ushort)0;
            moveIds[i] = move;
            movePPUps[i] = 0;
            movePPs[i] = move == 0 ? 0 : pk.GetMovePP(move, 0);
            RefreshMoveEditors(i);
        }
        RefreshMoveSummary();
    }

    private async Task ChooseMove(int index)
    {
        if (!TryReadMoveEditors(out string error))
        {
            await DisplayAlert("Review PP values", error, "OK");
            return;
        }
        var pokemon = session.GetCurrent(location);
        byte form = formPicker.SelectedIndex >= 0 && formPicker.SelectedIndex < visibleFormIds.Count
            ? visibleFormIds[formPicker.SelectedIndex] : pokemon.Form;
        int level = int.TryParse(levelEntry.Text, out int selectedLevel) ? Math.Clamp(selectedLevel, 1, 100) : pokemon.CurrentLevel;
        await Navigation.PushAsync(new MovePickerPage(session.Save.MaxMoveID, moveIds[index], chosen =>
        {
            if (moveIds[index] != chosen)
            {
                moveIds[index] = chosen;
                movePPUps[index] = 0;
                movePPs[index] = chosen == 0 ? 0 : session.GetCurrent(location).GetMovePP(chosen, 0);
            }
            RefreshMoveEditors(index);
            RefreshMoveSummary();
        }, pokemon.Species, form, level));
    }

    /// <summary>
    /// Review the live text fields, including unapplied edits, without changing
    /// the Pokémon or triggering the export path. This is NOT an encounter
    /// legality analysis: PKHeX.Core deliberately bypasses most PB8LUMI checks.
    /// </summary>
    private async Task ShowPreviewAuditAsync()
    {
        if (auditOpen || loadingCurrent)
            return;
        auditOpen = true;
        try
        {
            var pk = session.GetCurrent(location);
            byte selectedForm = formPicker.SelectedIndex >= 0 && formPicker.SelectedIndex < visibleFormIds.Count
                ? visibleFormIds[formPicker.SelectedIndex] : pk.Form;
            int selectedBall = ballPicker.SelectedIndex >= 0 && ballPicker.SelectedIndex < ballIds.Count
                ? ballIds[ballPicker.SelectedIndex] : pk.Ball;
            int selectedOrigin = originGamePicker.SelectedIndex >= 0 && originGamePicker.SelectedIndex < originGameIds.Count
                ? originGameIds[originGamePicker.SelectedIndex] : pk.Version;
            DateOnly? date = metDateEnabled.IsChecked && metDatePicker.Date is DateTime value
                ? DateOnly.FromDateTime(value) : null;
            DateOnly? eggDate = eggDateEnabled.IsChecked && eggDatePicker.Date is DateTime eValue
                ? DateOnly.FromDateTime(eValue) : null;
            var auditedPokemon = pk.Clone();
            if (SelectedGender is >= 0 and <= 2)
                auditedPokemon.Gender = (byte)SelectedGender;
            var findings = PreviewAudit.Check(auditedPokemon, selectedForm, moveIds,
                ivEntries.Select(e => e.Text).ToArray(),
                evEntries.Select(e => e.Text).ToArray(),
                levelEntry.Text, metLevelEntry.Text, session.Save.MaxMoveID,
                selectedBall, selectedOrigin, metLocationId, isEggBox.IsChecked, date,
                movePPEntries.Select(e => e.Text).ToArray(),
                movePPUpsEntries.Select(e => e.Text).ToArray(), relearnMoveIds,
                eggLocationId, eggDate, fatefulEncounterBox.IsChecked);

            int count = findings.Count(f => f.NeedsAttention);
            var items = new VerticalStackLayout
            {
                Spacing = 10,
                Padding = new Thickness(16, 16, 16, 28),
            };
            items.Children.Add(PokemonTheme.Heading("Preview audit", 24));
            items.Children.Add(PokemonTheme.Hint(
                "Diagnostics examine the live editor, including unapplied edits. " +
                "The bundled PKHeX.Core bypasses most general legality checks for PB8LUMI. " +
                "This is NOT a legality certificate, even when no warnings appear."));
            items.Children.Add(new Label
            {
                Text = count == 0 ? "No problems detected by the limited checks (not legality-verified)" : $"{count} diagnostic warning(s) to review",
                TextColor = PokemonTheme.Yellow,
                FontAttributes = FontAttributes.Bold,
                FontSize = 17,
            });
            var proposals = GetProposedAutoFixes();
            var review = proposals.Count > 0
                ? PokemonTheme.PrimaryButton($"Review Auto-Fix ({proposals.Count} available)")
                : PokemonTheme.SecondaryButton("Auto-Fix (0 safe fixes available)");
            review.Clicked += async (_, _) => await ShowAutoFixReviewAsync();
            items.Children.Add(review);
            if (proposals.Count == 0)
                items.Children.Add(PokemonTheme.Hint(
                    "No safe automatic corrections are available for these warnings. " +
                    "Missing moves, invalid IV entries, and encounter data require manual review. " +
                    "Tap Auto-Fix for an explanation; no changes will be made."));
            var close = PokemonTheme.PrimaryButton("Close audit");
            items.Children.Add(close);
            items.Children.Add(PokemonTheme.Eyebrow("Encounter snapshot (live editor)"));
            items.Children.Add(PokemonTheme.Panel(new Label
            {
                Text = $"Origin game ID: {selectedOrigin}\nBall ID: {selectedBall}\n" +
                       $"Met location ID: {metLocationId}\nMet level: {metLevelEntry.Text}\n" +
                       $"Met date: {(date.HasValue ? date.Value.ToString() : "not recorded")}\n" +
                       $"Current level: {levelEntry.Text}  •  Egg: {(isEggBox.IsChecked ? "Yes" : "No")}",
                FontSize = 14,
                TextColor = PokemonTheme.Cream,
            }, PokemonTheme.Inset));
            items.Children.Add(PokemonTheme.Eyebrow("Battle and relearn move values"));
            for (int i = 0; i < 4; i++)
                items.Children.Add(PokemonTheme.Hint($"Slot {i + 1}: {(moveIds[i] == 0 ? "Empty" : PokemonText.Move(moveIds[i]))} • PP {movePPEntries[i].Text} • Ups {movePPUpsEntries[i].Text} • Relearn {(relearnMoveIds[i] == 0 ? "Empty" : PokemonText.Move(relearnMoveIds[i]))}"));
            items.Children.Add(PokemonTheme.Eyebrow("Diagnostics and suggested corrections"));
            foreach (var group in findings.GroupBy(f => f.Category))
            {
                var groupContents = new VerticalStackLayout { Spacing = 8 };
                groupContents.Children.Add(PokemonTheme.Eyebrow(group.Key));
                foreach (var finding in group)
                {
                    var body = new VerticalStackLayout
                    {
                        Spacing = 4,
                        Children =
                        {
                            new Label
                            {
                                Text = finding.NeedsAttention ? "⚠ Needs review" : "ℹ Informational",
                                FontAttributes = FontAttributes.Bold,
                                TextColor = finding.NeedsAttention ? PokemonTheme.Yellow : PokemonTheme.Green,
                                FontSize = 13,
                            },
                            PokemonTheme.Hint(finding.Description),
                        },
                    };
                    if (!string.IsNullOrWhiteSpace(finding.SuggestedAction))
                        body.Children.Add(new Label
                        {
                            Text = "Suggested: " + finding.SuggestedAction,
                            TextColor = PokemonTheme.Cream,
                            FontSize = 12,
                        });
                    groupContents.Children.Add(body);
                }
                items.Children.Add(PokemonTheme.Panel(groupContents, PokemonTheme.PanelColor));
            }
            items.Children.Add(PokemonTheme.Hint(
                "This is a data-integrity report, not a legality verdict. Auto-Fix only changes live editor fields " +
                "after your confirmation. Apply preview and export a separate copy to retain changes. " +
                "Verify encounter information and learnsets using reliable sources."));
            var page = new ContentPage
            {
                Title = "Preview audit",
                BackgroundColor = PokemonTheme.Background,
                Content = new ScrollView { Content = items },
            };
            close.Clicked += async (_, _) => await Navigation.PopModalAsync();
            page.Disappearing += (_, _) => auditOpen = false;
            await Navigation.PushModalAsync(page);
        }
        catch (Exception ex)
        {
            auditOpen = false;
            await DisplayAlert("Audit unavailable", ex.Message, "OK");
        }
    }

    /// <summary>
    /// Build the proposals from the current text, not cached Pokémon data. The
    /// proposal stage is pure; neither editor fields nor saves are modified.
    /// </summary>
    private IReadOnlyList<PreviewAutoFix.ProposedChange> GetProposedAutoFixes() =>
        PreviewAutoFix.Plan(session.GetCurrent(location),
            evEntries.Select(e => e.Text).ToArray(), moveIds,
            movePPEntries.Select(e => e.Text).ToArray(),
            movePPUpsEntries.Select(e => e.Text).ToArray(),
            session.Save.MaxMoveID);

    private async Task ShowAutoFixReviewAsync()
    {
        var proposals = GetProposedAutoFixes();
        if (proposals.Count == 0)
        {
            await DisplayAlert("Auto-Fix: no safe changes",
                "No supported numeric EV/PP or duplicate-move corrections were found. " +
                "Auto-Fix will not guess missing battle moves, change IVs or Hidden Power, " +
                "or invent encounter information. Review the warnings and edit these fields manually.", "OK");
            return;
        }

        var evToggle = new CheckBox { IsChecked = true };
        var ppToggle = new CheckBox { IsChecked = true };
        var duplicateToggle = new CheckBox { IsChecked = false };
        var options = new (string Title, string Description, CheckBox Toggle, Func<PreviewAutoFix.ProposedChange, bool> Includes)[]
        {
            ("Adjust EV limits", "Clamp numeric EVs to 0–252 and reduce totals over 510. Affects battle stats.", evToggle, c => c.Category == PreviewAutoFix.Kind.EV),
            ("Correct PP and PP Ups", "Clamp numeric values to their permitted ranges. An exhausted move can still have 0 PP.", ppToggle, c => c.Category is PreviewAutoFix.Kind.PP or PreviewAutoFix.Kind.PPUps),
            ("Remove repeated battle moves", "OFF by default: clears each later duplicate move, its PP and PP Ups. Does not invent a replacement.", duplicateToggle, c => c.Category == PreviewAutoFix.Kind.DuplicateMove),
        };

        var content = new VerticalStackLayout { Spacing = 12, Padding = new Thickness(16, 18, 16, 28) };
        content.Children.Add(PokemonTheme.Heading("Review Auto-Fix", 24));
        content.Children.Add(PokemonTheme.Hint(
            "Select which corrections to make to the LIVE EDITOR. This does not edit your original save, " +
            "apply a RAM preview or touch PID, IVs, trainer identity, origin, ball, dates or relearn moves."));
        foreach (var option in options)
        {
            var group = proposals.Where(option.Includes).ToArray();
            if (group.Length == 0) continue;
            var row = new HorizontalStackLayout { Spacing = 10 };
            row.Children.Add(option.Toggle);
            row.Children.Add(new Label
            {
                Text = $"{option.Title} ({group.Length})",
                TextColor = PokemonTheme.Cream,
                FontAttributes = FontAttributes.Bold,
                FontSize = 15,
                VerticalTextAlignment = TextAlignment.Center,
            });
            var section = new VerticalStackLayout { Spacing = 7 };
            section.Children.Add(row);
            section.Children.Add(PokemonTheme.Hint(option.Description));
            foreach (var change in group)
                section.Children.Add(new Label
                {
                    Text = $"{change.Label}: {change.Before} → {change.After}",
                    TextColor = PokemonTheme.Cream,
                    FontSize = 13,
                });
            content.Children.Add(PokemonTheme.Panel(section));
        }
        content.Children.Add(PokemonTheme.Hint(
            "Unparseable text and other warnings are never guessed or fixed automatically. " +
            "After applying corrections, rerun the audit and use Apply preview."));
        var apply = PokemonTheme.PrimaryButton("Apply selected fixes to editor");
        var cancel = PokemonTheme.SecondaryButton("Cancel");
        content.Children.Add(apply);
        content.Children.Add(cancel);
        var page = new ContentPage
        {
            Title = "Review Auto-Fix",
            BackgroundColor = PokemonTheme.Background,
            Content = new ScrollView { Content = content },
        };
        cancel.Clicked += async (_, _) => await Navigation.PopModalAsync();
        apply.Clicked += async (_, _) =>
        {
            var selected = proposals.Where(c => c.Category switch
            {
                PreviewAutoFix.Kind.EV => evToggle.IsChecked,
                PreviewAutoFix.Kind.PP or PreviewAutoFix.Kind.PPUps => ppToggle.IsChecked,
                PreviewAutoFix.Kind.DuplicateMove => duplicateToggle.IsChecked,
                _ => false,
            }).ToArray();
            if (selected.Length == 0)
            {
                await DisplayAlert("Nothing selected", "Select at least one Auto-Fix category.", "OK");
                return;
            }
            bool confirmed = await DisplayAlert("Confirm live editor corrections",
                $"Apply {selected.Length} reviewed field correction(s)?" +
                (selected.Any(c => c.Category == PreviewAutoFix.Kind.DuplicateMove)
                    ? "\n\nLater duplicate battle moves will be cleared." : "") +
                "\n\nYour original save and encounter identity will remain untouched. Use Apply preview separately.",
                "Apply to editor", "Cancel");
            if (!confirmed) return;
            ApplyAutoFixesToEditor(selected);
            await Navigation.PopModalAsync(); // Auto-Fix review
            await Navigation.PopModalAsync(); // stale audit report; rerun it for fresh results
            await DisplayAlert("Editor fields corrected",
                $"Updated {selected.Length} field(s). Review the values, run the audit again, then tap Apply preview to retain the changes in RAM.", "OK");
        };
        await Navigation.PushModalAsync(page);
    }

    /// <summary>Apply only selected, reviewed proposals to the live form.</summary>
    private void ApplyAutoFixesToEditor(IEnumerable<PreviewAutoFix.ProposedChange> fixes)
    {
        foreach (var fix in fixes)
        {
            switch (fix.Category)
            {
                case PreviewAutoFix.Kind.EV:
                    evEntries[fix.Slot].Text = fix.After;
                    break;
                case PreviewAutoFix.Kind.PP:
                    movePPEntries[fix.Slot].Text = fix.After;
                    break;
                case PreviewAutoFix.Kind.PPUps:
                    movePPUpsEntries[fix.Slot].Text = fix.After;
                    break;
                case PreviewAutoFix.Kind.DuplicateMove:
                    moveIds[fix.Slot] = 0;
                    movePPs[fix.Slot] = 0;
                    movePPUps[fix.Slot] = 0;
                    RefreshMoveEditors(fix.Slot);
                    break;
            }
        }
        RefreshMoveSummary();
        RefreshIvEvIndicators();
    }

    private async Task ApplyPreview()
    {
        try
        {
            var pk = session.GetCurrent(location);
            if (!TryReadMoveEditors(out string moveError))
                throw new ArgumentException(moveError);
            foreach (ushort relearn in relearnMoveIds)
                if (relearn > session.Save.MaxMoveID)
                    throw new ArgumentException($"Relearn move #{relearn} exceeds the supported move ID range.");
            int level = ReadNumber(levelEntry, "Level", 1, 100);
            int friendship = ReadNumber(friendshipEntry, "Friendship", 0, 255);
            int[] ivs = new int[6];
            int[] evs = new int[6];
            for (int i = 0; i < 6; i++)
            {
                ivs[i] = ReadNumber(ivEntries[i], $"{StatNames[i]} IV", 0, 31);
                evs[i] = ReadNumber(evEntries[i], $"{StatNames[i]} EV", 0, 252);
            }
            if (evs.Sum() > 510)
                throw new ArgumentException($"EV total is {evs.Sum()}. The maximum is 510.");
            if (naturePicker.SelectedIndex is < 0 or >= 25 || statNaturePicker.SelectedIndex is < 0 or >= 25)
                throw new ArgumentException("Select both a nature and an effective nature.");
            if (formPicker.SelectedIndex < 0 || formPicker.SelectedIndex >= visibleFormIds.Count)
                throw new ArgumentException("Select an available Pokémon form.");
            byte chosenForm = visibleFormIds[formPicker.SelectedIndex];
            if (SelectedGender is < 0 or > 2)
                throw new ArgumentException("Select an available gender in the Info panel.");
            byte chosenGender = (byte)SelectedGender;
            if (chosenForm != pk.Form && !LumiCompatibility.IsReviewedForm(pk.Species, chosenForm))
                throw new ArgumentException("That form is unverified for 2.2F and cannot be newly selected.");
            if (abilityPicker.SelectedIndex < 0 || abilityPicker.SelectedIndex >= abilitySlots.Count)
                throw new ArgumentException("Select an ability.");
            foreach (ushort move in moveIds)
                if (move > session.Save.MaxMoveID)
                    throw new ArgumentException($"Move #{move} exceeds the supported move ID range.");

            if (originGamePicker.SelectedIndex < 0 || originGamePicker.SelectedIndex >= originGameIds.Count)
                throw new ArgumentException("Choose a supported origin game.");
            if (ballPicker.SelectedIndex < 0 || ballPicker.SelectedIndex >= ballIds.Count)
                throw new ArgumentException("Choose a Poké Ball.");
            int newBall = ballIds[ballPicker.SelectedIndex];
            if (newBall > pk.MaxBallID && newBall != pk.Ball)
                throw new ArgumentException("The chosen ball is not supported by this save format.");
            int metLevel = ReadNumber(metLevelEntry, "Encounter level", 0, 100);
            // The displayed value and the saved value use the same rounding.
            int height = RoundSizeScalar(heightScalarSlider.Value);
            int weight = RoundSizeScalar(weightScalarSlider.Value);
            var newMetDate = metDateEnabled.IsChecked
                ? DateOnly.FromDateTime(metDatePicker.Date ?? throw new ArgumentException("Choose a met date or turn off Record date."))
                : (DateOnly?)null;
            var newEggDate = eggDateEnabled.IsChecked
                ? DateOnly.FromDateTime(eggDatePicker.Date ?? throw new ArgumentException("Choose an egg date or turn off Record egg date."))
                : (DateOnly?)null;
            bool eggStatusChanged = pk.IsEgg != isEggBox.IsChecked;
            bool pokerusStatusChanged = GetPokerusState(pk) != SelectedPokerusState ||
                (SelectedPokerusState == 1 && pokerusDurationChanged && pk.PKRS_Days != SelectedPokerusDays);
            if (eggStatusChanged && !await DisplayAlert("⚠ Egg status",
                "Changing Is Egg changes how the game treats this Pokémon. Confirm its egg location, date, and hatch counter are appropriate before exporting. Continue with a RAM-only preview?",
                "Preview anyway", "Cancel"))
                return;
            if (pokerusStatusChanged && !await DisplayAlert("⚠ Pokérus status",
                SelectedPokerusState == 1
                    ? $"This will set an active infection to {SelectedPokerusDays} day(s) remaining with strain {GetCompatiblePokerusStrain(pk.PKRS_Strain, SelectedPokerusDays)}. The strain may change if it cannot support the chosen duration. Continue with a RAM-only preview?"
                    : "This changes the Pokémon's Pokérus status. Cured Pokémon retain their strain but cannot spread Pokérus. Continue with a RAM-only preview?",
                "Preview anyway", "Cancel"))
                return;
            bool changedEncounter = pk.Version != originGameIds[originGamePicker.SelectedIndex] ||
                pk.Ball != newBall || pk.Met_Location != metLocationId || pk.Egg_Location != eggLocationId ||
                pk.Met_Level != metLevel || pk.MetDate != newMetDate || pk.EggMetDate != newEggDate ||
                pk.FatefulEncounter != fatefulEncounterBox.IsChecked;
            if (changedEncounter && !await DisplayAlert("⚠ Encounter information",
                "These fields are stored in the Gen 8 Pokémon record, but incorrect origin, ball, location or date values can make the Pokémon invalid. Changes remain in RAM until you export a separate copy. Continue?",
                "Apply RAM preview", "Cancel"))
                return;

            string nickname = nicknameEntry.Text?.Trim() ?? "";
            if (nickname.Length == 0)
            {
                // Preserve the original localized default name when it wasn't nicknamed.
                if (pk.IsNicknamed)
                    pk.Nickname = PokemonText.Species(pk.Species);
                pk.IsNicknamed = false;
            }
            else if (nickname != pk.Nickname || !pk.IsNicknamed)
            {
                pk.Nickname = nickname;
                pk.IsNicknamed = true;
            }
            if (pk.IsShiny != shinySwitch.IsToggled)
                pk.SetIsShiny(shinySwitch.IsToggled);

            if (pk.CurrentLevel != level)
                pk.CurrentLevel = level; // Preserve existing EXP if level was not edited.
            if (pk.CurrentFriendship != friendship)
                pk.CurrentFriendship = friendship; // Writes only the active handler's byte.
            pk.IV_HP = ivs[0]; pk.IV_ATK = ivs[1]; pk.IV_DEF = ivs[2];
            pk.IV_SPA = ivs[3]; pk.IV_SPD = ivs[4]; pk.IV_SPE = ivs[5];
            pk.EV_HP = evs[0]; pk.EV_ATK = evs[1]; pk.EV_DEF = evs[2];
            pk.EV_SPA = evs[3]; pk.EV_SPD = evs[4]; pk.EV_SPE = evs[5];
            // Form changes can lock gender to a different value. Ask before
            // applying an automatic correction to a previously incompatible record.
            if (pk.Gender != chosenGender &&
                LumiCompatibility.FormGenderWarning(pk.Species, chosenForm, pk.Gender) is not null)
            {
                string name = chosenGender switch { 0 => "male", 1 => "female", _ => "genderless" };
                if (!await DisplayAlert("⚠ Form requires a gender correction",
                    $"This species/form only supports {name}. Apply that gender correction to the RAM preview? The original save stays untouched.",
                    "Apply correction", "Cancel"))
                    return;
            }
            pk.Form = chosenForm;
            if (pk.Gender != chosenGender)
                pk.Gender = chosenGender;
            pk.HeldItem = heldItemId;
            for (int i = 0; i < markingStates.Length; i++)
                if (pk.GetMarking(i) != markingStates[i])
                    pk.SetMarking(i, markingStates[i]);
            int chosenGame = originGameIds[originGamePicker.SelectedIndex];
            if (pk.Version != chosenGame) pk.Version = chosenGame;
            if (pk.Ball != newBall) pk.Ball = newBall;
            if (pk.Met_Location != metLocationId) pk.Met_Location = metLocationId;
            if (pk.Egg_Location != eggLocationId) pk.Egg_Location = eggLocationId;
            if (pk.Met_Level != metLevel) pk.Met_Level = metLevel;
            if (pk.MetDate != newMetDate) pk.MetDate = newMetDate;
            if (pk.EggMetDate != newEggDate) pk.EggMetDate = newEggDate;
            if (pk.FatefulEncounter != fatefulEncounterBox.IsChecked)
                pk.FatefulEncounter = fatefulEncounterBox.IsChecked;
            if (pk.IsEgg != isEggBox.IsChecked)
                pk.IsEgg = isEggBox.IsChecked;
            ApplyPokerusState(pk, SelectedPokerusState, SelectedPokerusDays,
                pokerusDurationChanged && pk.PKRS_Days != SelectedPokerusDays);
            if (pk.HeightScalar != height) pk.HeightScalar = (byte)height;
            if (pk.WeightScalar != weight) pk.WeightScalar = (byte)weight;
            pk.Nature = naturePicker.SelectedIndex;
            pk.StatNature = statNaturePicker.SelectedIndex;
            int abilitySlot = abilitySlots[abilityPicker.SelectedIndex];
            if (abilitySlot >= 0 &&
                (pk.AbilityNumber != (1 << abilitySlot) ||
                 pk.Ability != pk.PersonalInfo.GetAbilityAtIndex(abilitySlot)))
                pk.RefreshAbility(abilitySlot);
            for (int i = 0; i < 4; i++)
                pk.SetMove(i, moveIds[i]);
            // Preserve PP and PP Ups when reordering moves, instead of healing
            // each changed slot and accidentally retaining the wrong PP Ups.
            pk.Move1_PP = movePPs[0]; pk.Move2_PP = movePPs[1];
            pk.Move3_PP = movePPs[2]; pk.Move4_PP = movePPs[3];
            pk.Move1_PPUps = movePPUps[0]; pk.Move2_PPUps = movePPUps[1];
            pk.Move3_PPUps = movePPUps[2]; pk.Move4_PPUps = movePPUps[3];
            for (int i = 0; i < relearnMoveIds.Length; i++)
                if (pk.GetRelearnMove(i) != relearnMoveIds[i])
                    pk.SetRelearnMove(i, relearnMoveIds[i]);

            string? compatibilityWarning = LumiCompatibility.LegacyWarning(pk.Species, pk.Form);
            if (compatibilityWarning is not null && !await DisplayAlert("⚠ Pokémon compatibility",
                compatibilityWarning + "\n\nSee https://luminescent.team/pokedex for the current game version. Proceed with a RAM preview?",
                "Preview anyway", "Cancel"))
                return;
            // Ask before correcting any sex-locked or genderless Luminescent form.
            // Only the RAM candidate changes; the original save stays untouched.
            string? formGenderWarning = LumiCompatibility.FormGenderWarning(pk.Species, pk.Form, pk.Gender);
            if (formGenderWarning is not null)
            {
                int requiredGender = LumiCompatibility.RequiredGender(pk.Species, pk.Form)
                    ?? throw new InvalidOperationException(formGenderWarning +
                        "\n\nChoose Male or Female in the Info panel before applying.");
                string requiredName = requiredGender switch
                {
                    0 => "male",
                    1 => "female",
                    _ => "genderless",
                };
                if (!await DisplayAlert("⚠ Pokémon gender / form mismatch",
                    formGenderWarning + $"\n\nSet this Pokémon to {requiredName} in the RAM-only preview? Your original save is untouched.",
                    $"Correct to {requiredName}", "Cancel"))
                    return;
                pk.Gender = (byte)requiredGender;
            }
            session.StoreDraft(location, pk);
            LoadCurrent();
            await DisplayAlert("RAM preview applied",
                "Preview applied in memory. Your original SaveData.bin remains unchanged. You can export a separately validated copy from the main screen.", "OK");
        }
        catch (Exception ex)
        {
            await DisplayAlert("Invalid preview", ex.Message, "OK");
        }
    }

    private static int ReadNumber(Entry entry, string label, int minimum, int maximum)
    {
        if (!int.TryParse(entry.Text?.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out int value) ||
            value < minimum || value > maximum)
            throw new ArgumentException($"{label} must be a whole number from {minimum} to {maximum}.");
        return value;
    }
}
