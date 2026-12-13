using PKHeX.Core;
using System.Globalization;
using Microsoft.Maui.ApplicationModel;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Controls.Foldable;

namespace PKHeX.Mobile.Reborn;

/// <summary>
/// Build 11.1: party and PC box coexist as drag/drop targets, with a hinge-aware
/// quick editor in Pane2. Every operation delegates to the proven RAM-only session.
/// </summary>
public sealed class PokemonManagementPage : ContentPage
{
    private const string DragKey = "org.pkhex.mobile.reborn.source-slot";
    private readonly PokemonPreviewSession session;
    private readonly Label instruction = new() { FontSize = 13, TextColor = PokemonTheme.Cream };
    private readonly Label selectedInfo = new() { FontSize = 12, TextColor = PokemonTheme.Yellow };
    private readonly VerticalStackLayout partyCards = new() { Spacing = 8 };
    private readonly VerticalStackLayout boxCards = new() { Spacing = 8 };
    private readonly Picker boxPicker = new() { Title = "Choose PC box" };
    private readonly Button undoButton = PokemonTheme.SecondaryButton("↶ Undo last management action");
    private readonly Button moveButton = PokemonTheme.PrimaryButton("↔ Move / swap selected");
    private readonly Button cloneButton = PokemonTheme.SecondaryButton("▣ Copy to empty PC slot");
    private readonly Button deleteButton = PokemonTheme.SecondaryButton("✕ Delete with confirmation");
    private readonly Button clearButton = PokemonTheme.SecondaryButton("Clear selection");
    private readonly Button prevBox = PokemonTheme.SecondaryButton("‹ Box");
    private readonly Button nextBox = PokemonTheme.SecondaryButton("Box ›");
    private readonly Image editorSprite = new() { WidthRequest = 104, HeightRequest = 104, Aspect = Aspect.AspectFit };
    private readonly PokeBallIcon editorSpriteFallback = new(95);
    private readonly Label editorSpriteCaption = PokemonTheme.Hint("Form preview");
    private readonly Label editorTitle = PokemonTheme.Heading("Choose a Pokémon", 18);
    private readonly Label editorHint = PokemonTheme.Hint("Tap a Pokémon to inspect, or use ⋯ for actions.");
    private readonly Entry nicknameEntry = new() { Placeholder = "Nickname", MaxLength = 12 };
    private readonly Entry levelEntry = new() { Placeholder = "1 to 100", Keyboard = Keyboard.Numeric };
    private readonly Switch shinySwitch = new();
    private readonly Picker naturePicker = new() { Title = "Nature" };
    private readonly Button applyQuick = PokemonTheme.PrimaryButton("Apply quick preview (RAM)");
    private readonly Button openFull = PokemonTheme.SecondaryButton("✎ Open full Pokémon editor");
    private PokemonSlot? source;
    private PokemonSlot? destination;
    private PokemonSlot? editorSlot;
    private bool pendingCopy;
    private bool pendingMove;
    private bool loadingEditor;
    private bool? lastWide;

    public PokemonManagementPage(PokemonPreviewSession session)
    {
        this.session = session;
        Title = "Pokémon management";
        BackgroundColor = PokemonTheme.Background;
        moveButton.BackgroundColor = SpearowGameTheme.Banner(SaveExportNaming.GameProfile.LuminescentPlatinum);
        applyQuick.BackgroundColor = SpearowGameTheme.Banner(SaveExportNaming.GameProfile.LuminescentPlatinum);
        instruction.Text = "Drag a Pokémon onto a party/box slot to move or swap. Long press or tap ⋯ for actions. Tap to choose source/target.";

        for (int i = 0; i < session.Save.BoxCount; i++)
            boxPicker.Items.Add($"Box {i + 1}: {session.GetBoxName(i)}");
        boxPicker.SelectedIndex = 0;
        boxPicker.SelectedIndexChanged += (_, _) => Refresh();
        prevBox.Clicked += (_, _) => { if (boxPicker.SelectedIndex > 0) boxPicker.SelectedIndex--; };
        nextBox.Clicked += (_, _) => { if (boxPicker.SelectedIndex < boxPicker.Items.Count - 1) boxPicker.SelectedIndex++; };
        moveButton.Clicked += async (_, _) => await Move();
        cloneButton.Clicked += async (_, _) => await Clone();
        deleteButton.Clicked += async (_, _) => await Delete();
        clearButton.Clicked += (_, _) => { ResetSelection(); Refresh(); };
        undoButton.Clicked += async (_, _) =>
        {
            session.UndoManagement(); ResetSelection(); Refresh();
            await DisplayAlert("Undone", "Previous management action was restored in RAM. Your original file is unchanged.", "OK");
        };
        applyQuick.Clicked += async (_, _) => await ApplyQuick();
        shinySwitch.Toggled += (_, _) =>
        {
            if (!loadingEditor && editorSlot is { } slot)
            {
                var pk = session.GetCurrent(slot);
                if (pk.Species != 0) UpdateQuickArtwork(pk.Species, pk.Form, shinySwitch.IsToggled);
            }
        };
        openFull.Clicked += async (_, _) => await OpenEditor();
        for (int i = 0; i < 25; i++) naturePicker.Items.Add(PokemonText.Nature(i));

        var nav = new Grid { ColumnSpacing = 8 };
        nav.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Star });
        nav.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(3, GridUnitType.Star) });
        nav.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Star });
        Grid.SetColumn(boxPicker, 1);
        Grid.SetColumn(nextBox, 2);
        nav.Children.Add(prevBox); nav.Children.Add(boxPicker); nav.Children.Add(nextBox);
        var actions = new Grid { ColumnSpacing = 8, RowSpacing = 8 };
        actions.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Star });
        actions.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Star });
        actions.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        actions.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        Grid.SetColumn(cloneButton, 1);
        Grid.SetRow(deleteButton, 1);
        Grid.SetColumn(clearButton, 1); Grid.SetRow(clearButton, 1);
        // Delete is kept as a separate full-width control to avoid accidental taps.
        actions.Children.Add(moveButton); actions.Children.Add(cloneButton);
        actions.Children.Add(clearButton);
        var left = new VerticalStackLayout
        {
            Padding = PokelabPreferences.CompactCards ? new Thickness(9) : new Thickness(12),
            Spacing = PokelabPreferences.CompactCards ? 8 : 12,
            Children =
            {
                PokemonTheme.Eyebrow("POKÉLAB • PC STORAGE"),
                PokemonTheme.Panel(new VerticalStackLayout { Spacing = 5, Children = { instruction, selectedInfo } }, SpearowGameTheme.Banner(SaveExportNaming.GameProfile.LuminescentPlatinum), SpearowGameTheme.Banner(SaveExportNaming.GameProfile.LuminescentPlatinum)),
                PokemonTheme.Eyebrow("YOUR PARTY • 6 SLOTS"), partyCards,
                PokemonTheme.Eyebrow("PC BOXES • DRAG BETWEEN PARTY & BOX"), nav, boxCards,
                actions, deleteButton, undoButton,
                PokemonTheme.Hint("Empty party positions must be the next slot. Your last party Pokémon cannot be moved or deleted. All changes are RAM-only until separate-copy export.")
            }
        };
        var quickControls = new VerticalStackLayout
        {
            Spacing = PokelabPreferences.CompactCards ? 8 : 11,
            Children =
            {
                PokemonTheme.Eyebrow("POKÉMON EDITOR"),
                editorSprite, editorSpriteFallback, editorSpriteCaption, editorTitle, editorHint,
                PokemonTheme.Hint("Nickname"), nicknameEntry,
                PokemonTheme.Hint("Level"), levelEntry,
                PokemonTheme.Hint("Nature"), naturePicker,
                PokemonTheme.Panel(new Grid
                {
                    ColumnDefinitions = { new ColumnDefinition { Width = GridLength.Star }, new ColumnDefinition { Width = GridLength.Auto } },
                    Children =
                    {
                        PokemonTheme.Heading("✨ Shiny", 15),
                        shinySwitch,
                    }
                }, PokemonTheme.Inset),
                applyQuick, openFull,
                PokemonTheme.Hint("Quick previews can be discarded before export. For IVs, EVs, moves, abilities and forms, open the full editor.")
            }
        };
        Grid.SetColumn(shinySwitch, 1);
        var right = new VerticalStackLayout { Padding = new Thickness(12), Children = { PokemonTheme.Panel(quickControls) } };

        // Foldable TwoPaneView follows the reported hinge position on supported
        // Jetpack WindowManager devices; otherwise it is a responsive split view.
        var panes = new TwoPaneView
        {
            MinWideModeWidth = 670,
            MinTallModeHeight = 1100,
            Pane1 = new ScrollView { Content = left },
            Pane2 = new ScrollView { Content = right },
        };
        Content = panes;
        SizeChanged += (_, _) =>
        {
            bool wide = Width >= 670;
            if (wide != lastWide) { lastWide = wide; Refresh(); }
        };
        Refresh();
    }

    protected override void OnAppearing()
    {
        base.OnAppearing();
        Refresh();
    }

    private void Refresh()
    {
        partyCards.Children.Clear();
        boxCards.Children.Clear();
        partyCards.Spacing = boxCards.Spacing = PokelabPreferences.CompactCards ? 6 : 8;
        prevBox.IsEnabled = boxPicker.SelectedIndex > 0;
        nextBox.IsEnabled = boxPicker.SelectedIndex < boxPicker.Items.Count - 1;
        selectedInfo.Text = $"Source: {source?.Description ?? "None"}   •   Target: {destination?.Description ?? "None"}";
        undoButton.IsEnabled = session.CanUndoManagement;
        moveButton.IsEnabled = cloneButton.IsEnabled = source is not null && destination is not null;
        deleteButton.IsEnabled = source is not null;
        CreateCards(partyCards, Enumerable.Range(0, 6).Select(i => new PokemonSlot(true, 0, i)), 3);
        int box = Math.Max(0, boxPicker.SelectedIndex);
        CreateCards(boxCards, Enumerable.Range(0, session.Save.BoxSlotCount).Select(i => new PokemonSlot(false, box, i)), Width >= 800 ? 6 : 5);
        RefreshQuickEditor();
    }

    private void CreateCards(VerticalStackLayout target, IEnumerable<PokemonSlot> slots, int columns)
    {
        var grid = new Grid
        {
            ColumnSpacing = PokelabPreferences.CompactCards ? 4 : 5,
            RowSpacing = PokelabPreferences.CompactCards ? 4 : 5,
        };
        for (int i = 0; i < columns; i++) grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Star });
        int iSlot = 0;
        foreach (var slot in slots)
        {
            var pk = session.GetCurrent(slot);
            bool occupied = pk.Species != 0;
            View sprite = occupied
                ? PokemonSprite.CreateView(pk, 46, 46)
                : new PokeBallIcon(40) { Opacity = 0.35 };
            var label = new Label
            {
                Text = occupied ? PokemonText.Name(pk) : "Empty",
                FontSize = 10, TextColor = PokemonTheme.Cream,
                HorizontalTextAlignment = TextAlignment.Center, MaxLines = 1, LineBreakMode = LineBreakMode.TailTruncation
            };
            var menu = new Button
            {
                Text = "⋯", FontSize = 20, HeightRequest = 32, WidthRequest = 40,
                MinimumHeightRequest = 32, Padding = new Thickness(0),
                BackgroundColor = PokemonTheme.Inset, HorizontalOptions = LayoutOptions.End,
                IsVisible = occupied,
            };
            menu.Clicked += async (_, _) => await ShowActions(slot);
            var body = new VerticalStackLayout
            {
                Spacing = 2, HorizontalOptions = LayoutOptions.Fill,
                Children = { menu, sprite, label, PokemonTheme.Hint($"#{slot.Slot + 1}") }
            };
            if (occupied && pk.Form != 0)
                body.Children.Add(new Label
                {
                    Text = LumiCompatibility.FormLabel(pk.Species, pk.Form),
                    FontSize = 9, TextColor = PokemonTheme.Yellow,
                    HorizontalTextAlignment = TextAlignment.Center, MaxLines = 2,
                });
            var card = PokemonTheme.Panel(body,
                slot == source ? SpearowGameTheme.Banner(SaveExportNaming.GameProfile.LuminescentPlatinum) : PokemonTheme.PanelColor,
                slot == destination ? PokemonTheme.Yellow : PokemonTheme.BorderColor, 5);
            card.MinimumHeightRequest = 105;
            var tap = new TapGestureRecognizer();
            tap.Tapped += async (_, _) => await SelectSlot(slot);
            card.GestureRecognizers.Add(tap);
            if (occupied)
            {
                var drag = new DragGestureRecognizer();
                drag.DragStarting += (_, e) =>
                {
                    e.Data.Properties[DragKey] = slot;
                    e.Data.Text = slot.Description;
                };
                card.GestureRecognizers.Add(drag);
                AttachLongPress(card, slot);
            }
            var drop = new DropGestureRecognizer();
            drop.Drop += async (_, e) =>
            {
                e.Handled = true;
                if (e.Data.Properties.TryGetValue(DragKey, out var value) && value is PokemonSlot dragged && dragged != slot)
                {
                    source = dragged; destination = slot;
                    editorSlot = dragged;
                    pendingCopy = pendingMove = false;
                    await Move();
                }
            };
            card.GestureRecognizers.Add(drop);
            if (iSlot % columns == 0) grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            Grid.SetColumn(card, iSlot % columns);
            Grid.SetRow(card, iSlot / columns);
            grid.Children.Add(card);
            iSlot++;
        }
        target.Children.Add(grid);
    }

    private void AttachLongPress(Border card, PokemonSlot slot)
    {
#if ANDROID
        // .NET 10 MAUI has no built-in LongPressGestureRecognizer. The native
        // Android LongClick event provides the context menu on supported cards.
        card.HandlerChanged += (_, _) =>
        {
            if (card.Handler?.PlatformView is Android.Views.View native)
            {
                native.LongClickable = true;
                native.LongClick += (_, e) =>
                {
                    e.Handled = true;
                    MainThread.BeginInvokeOnMainThread(async () => await ShowActions(slot));
                };
            }
        };
#endif
    }

    private async Task ShowActions(PokemonSlot slot)
    {
        if (session.GetCurrent(slot).Species == 0) return;
        editorSlot = slot; source = slot; destination = null;
        var choice = await DisplayActionSheet($"{PokemonText.Name(session.GetCurrent(slot))} • {slot.Description}",
            "Cancel", null, "✎ Edit", "↔ Move", "▣ Copy", "✕ Delete");
        switch (choice)
        {
            case "✎ Edit": await OpenEditor(); break;
            case "↔ Move": pendingMove = true; pendingCopy = false;
                instruction.Text = "Choose a target slot for Move (or drag directly)."; Refresh(); break;
            case "▣ Copy": pendingCopy = true; pendingMove = false;
                instruction.Text = "Choose an EMPTY PC box slot to copy into."; Refresh(); break;
            case "✕ Delete": pendingCopy = pendingMove = false; await Delete(); break;
            default: Refresh(); break;
        }
    }

    private async Task SelectSlot(PokemonSlot slot)
    {
        bool occupied = session.GetCurrent(slot).Species != 0;
        if (source is null)
        {
            if (!occupied) { instruction.Text = "Select an occupied Pokémon first."; return; }
            source = editorSlot = slot;
            destination = null;
            instruction.Text = "Tap a target slot, or drag the Pokémon to move it.";
        }
        else if (source == slot && !pendingCopy && !pendingMove)
        {
            editorSlot = slot;
            destination = null;
        }
        else
        {
            destination = slot;
            if (pendingCopy) { await Clone(); return; }
            if (pendingMove) { await Move(); return; }
            instruction.Text = occupied ? "Occupied target: Move swaps Pokémon." : "Empty target: Move transfers; Copy requires an empty PC slot.";
        }
        Refresh();
    }

    private void RefreshQuickEditor()
    {
        loadingEditor = true;
        if (editorSlot is { } slot && session.GetCurrent(slot) is { Species: not 0 } pk)
        {
            UpdateQuickArtwork(pk.Species, pk.Form, pk.IsShiny);
            editorTitle.Text = PokemonText.Summary(pk);
            editorHint.Text = slot.Description;
            nicknameEntry.Text = pk.IsNicknamed ? pk.Nickname : "";
            levelEntry.Text = pk.CurrentLevel.ToString(CultureInfo.InvariantCulture);
            shinySwitch.IsToggled = pk.IsShiny;
            naturePicker.SelectedIndex = Math.Clamp(pk.Nature, 0, 24);
            applyQuick.IsEnabled = openFull.IsEnabled = true;
        }
        else
        {
            editorSprite.IsVisible = false;
            editorSpriteFallback.IsVisible = false;
            editorSpriteCaption.IsVisible = false;
            editorTitle.Text = "Choose a Pokémon";
            editorHint.Text = "Tap a party or box Pokémon to edit. Full editor is always available via ⋯.";
            nicknameEntry.Text = levelEntry.Text = "";
            shinySwitch.IsToggled = false;
            naturePicker.SelectedIndex = -1;
            applyQuick.IsEnabled = openFull.IsEnabled = false;
        }
        loadingEditor = false;
    }

    private void UpdateQuickArtwork(ushort species, byte form, bool shiny)
    {
        var art = PokemonSprite.Resolve(species, form, shiny);
        editorSprite.Source = art.Source;
        editorSprite.IsVisible = art.HasArtwork;
        editorSpriteFallback.IsVisible = !art.HasArtwork;
        editorSpriteCaption.IsVisible = true;
        editorSpriteCaption.Text = art.Caption;
    }

    private async Task ApplyQuick()
    {
        if (loadingEditor || editorSlot is not { } location) return;
        try
        {
            if (!int.TryParse(levelEntry.Text, out var level) || level is < 1 or > 100)
                throw new ArgumentException("Level must be between 1 and 100.");
            if (naturePicker.SelectedIndex is < 0 or > 24)
                throw new ArgumentException("Choose a valid nature.");
            var pk = session.GetCurrent(location);
            if (pk.Species == 0) throw new InvalidOperationException("This slot is empty.");
            string name = nicknameEntry.Text?.Trim() ?? "";
            if (name.Length > 12 || name.Any(char.IsControl))
                throw new ArgumentException("Nickname must have at most 12 valid characters.");
            if (name.Length == 0)
            {
                if (pk.IsNicknamed) pk.Nickname = PokemonText.Species(pk.Species);
                pk.IsNicknamed = false;
            }
            else { pk.Nickname = name; pk.IsNicknamed = true; }
            if (pk.CurrentLevel != level) pk.CurrentLevel = level;
            if (pk.IsShiny != shinySwitch.IsToggled) pk.SetIsShiny(shinySwitch.IsToggled);
            pk.Nature = naturePicker.SelectedIndex;
            var warning = LumiCompatibility.LegacyWarning(pk.Species, pk.Form);
            if (warning is not null && !await DisplayAlert("⚠ Compatibility warning",
                warning + "\nOlder PKLumiHex data is not guaranteed to match 2.2F. Continue RAM preview?",
                "Preview anyway", "Cancel")) return;
            session.StoreDraft(location, pk);
            Refresh();
            await DisplayAlert("Preview applied", "Saved to RAM only. Export a separate copy from the main page when ready.", "OK");
        }
        catch (Exception ex) { await DisplayAlert("Preview cancelled", ex.Message, "OK"); }
    }

    private async Task OpenEditor()
    {
        if (editorSlot is not { } slot || session.GetCurrent(slot).Species == 0) return;
        await Navigation.PushAsync(new PokemonDetailPage(session, slot));
    }

    private void ResetSelection()
    {
        source = destination = editorSlot = null;
        pendingCopy = pendingMove = false;
    }

    private async Task Move()
    {
        if (source is not { } from || destination is not { } to) return;
        if (from == to) return;
        bool swap = session.GetCurrent(to).Species != 0;
        if (!await DisplayAlert(swap ? "Swap Pokémon?" : "Move Pokémon?",
            $"{from.Description} → {to.Description}. " +
            (swap ? "The destination Pokémon swaps with the source." :
                "The source becomes empty; party Pokémon compact when required.") +
            " Changes remain in RAM until separate-copy export.", "Apply preview", "Cancel")) return;
        try
        {
            session.MovePokemon(from, to);
            ResetSelection(); Refresh();
        }
        catch (Exception ex) { await DisplayAlert("Move cancelled", ex.Message, "OK"); }
    }

    private async Task Clone()
    {
        if (source is not { } from || destination is not { } to) return;
        if (!await DisplayAlert("Copy Pokémon?",
            $"Copy {from.Description} into {to.Description}? The copy retains PID and encounter information. Keep a backup.",
            "Clone in RAM", "Cancel")) return;
        try { session.ClonePokemon(from, to); ResetSelection(); Refresh(); }
        catch (Exception ex) { await DisplayAlert("Copy cancelled", ex.Message, "OK"); }
    }

    private async Task Delete()
    {
        if (source is not { } from) return;
        if (!await DisplayAlert("Delete Pokémon from RAM preview?",
            $"Remove the Pokémon at {from.Description}? Undo is available before export. Original save stays untouched.",
            "Delete in RAM", "Cancel")) return;
        try { session.DeletePokemon(from); ResetSelection(); Refresh(); }
        catch (Exception ex) { await DisplayAlert("Delete cancelled", ex.Message, "OK"); }
    }
}
