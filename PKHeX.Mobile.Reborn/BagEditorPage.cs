using Microsoft.Maui.Controls;
using PKHeX.Core;

namespace PKHeX.Mobile.Reborn;

/// <summary>PKLumiHex item table, RAM-only bag previews. No automatic inventory cleanup.</summary>
public sealed class BagEditorPage : ContentPage
{
    private static readonly InventoryType[] Pockets =
    [
        InventoryType.Items, InventoryType.Medicine, InventoryType.Balls, InventoryType.Berries,
        InventoryType.TMHMs, InventoryType.BattleItems, InventoryType.Treasure, InventoryType.KeyItems,
    ];

    private readonly PokemonPreviewSession session;
    private readonly Picker pocket = new() { Title = "Choose bag pocket" };
    private readonly SearchBar search = new() { Placeholder = "Find an item by name or number" };
    private readonly Switch ownedOnly = new() { IsToggled = true };
    private readonly Label summary = PokemonTheme.Hint("");
    private readonly CollectionView entries = new()
    {
        SelectionMode = SelectionMode.Single,
        ItemsLayout = new LinearItemsLayout(ItemsLayoutOrientation.Vertical) { ItemSpacing = 7 },
    };

    private sealed record BagLine(ushort Id, string Label);

    public BagEditorPage(PokemonPreviewSession session)
    {
        this.session = session;
        Title = "PokéLab • Bag";
        BackgroundColor = PokemonTheme.Background;
        foreach (var type in Pockets) pocket.Items.Add(type.ToString());
        pocket.SelectedIndex = 0;

        entries.ItemTemplate = new DataTemplate(() =>
        {
            var label = new Label { FontSize = 15, TextColor = PokemonTheme.Cream, LineBreakMode = LineBreakMode.TailTruncation };
            label.SetBinding(Label.TextProperty, nameof(BagLine.Label));
            return PokemonTheme.Panel(label, PokemonTheme.Inset, PokemonTheme.BorderColor, padding: 14);
        });
        entries.SelectionChanged += async (_, e) =>
        {
            if (e.CurrentSelection.FirstOrDefault() is not BagLine picked) return;
            entries.SelectedItem = null;
            await EditQuantity(picked.Id);
        };
        pocket.SelectedIndexChanged += (_, _) => Refresh();
        search.TextChanged += (_, _) => Refresh();
        ownedOnly.Toggled += (_, _) => Refresh();

        var owned = new HorizontalStackLayout
        {
            Spacing = 12,
            Children = { PokemonTheme.Hint("Show owned items only"), ownedOnly },
        };
        var layout = new Grid
        {
            Padding = 14, RowSpacing = 10,
            RowDefinitions =
            {
                new RowDefinition { Height = GridLength.Auto },
                new RowDefinition { Height = GridLength.Auto },
                new RowDefinition { Height = GridLength.Auto },
                new RowDefinition { Height = GridLength.Auto },
                new RowDefinition { Height = GridLength.Star },
            },
        };
        View[] components =
        [
            PokemonTheme.Panel(new VerticalStackLayout
            {
                Spacing = 5,
                Children =
                {
                    PokemonTheme.Eyebrow("Bag Editor"),
                    PokemonTheme.Hint("Uses PKLumiHex's Luminescent item IDs, including mod-specific items. Enter 0 to remove an item. Changes are previews until separately exported."),
                },
            }, SpearowGameTheme.Banner(SaveExportNaming.GameProfile.LuminescentPlatinum), SpearowGameTheme.Banner(SaveExportNaming.GameProfile.LuminescentPlatinum)),
            pocket, search,
            PokemonTheme.Panel(new VerticalStackLayout { Spacing = 7, Children = { owned, summary } }),
            entries,
        ];
        for (int i = 0; i < components.Length; i++)
        {
            Grid.SetRow(components[i], i);
            layout.Children.Add(components[i]);
        }
        Content = layout;
        Refresh();
    }

    private void Refresh()
    {
        if (pocket.SelectedIndex < 0) return;
        var type = Pockets[pocket.SelectedIndex];
        var query = search.Text?.Trim() ?? "";
        var lines = new List<BagLine>();
        foreach (ushort id in ItemStorage8BDSPLumi.GetLegal(type))
        {
            int qty = session.GetItemQuantity(id);
            if (ownedOnly.IsToggled && qty == 0) continue;
            string name = PokemonText.LumiItem(id);
            if (query.Length > 0 && !name.Contains(query, StringComparison.OrdinalIgnoreCase) &&
                !id.ToString().Contains(query, StringComparison.OrdinalIgnoreCase)) continue;
            string draft = session.ItemDrafts.ContainsKey(id) ? " ✎" : "";
            lines.Add(new BagLine(id, $"{name}   #{id}   × {qty}{draft}"));
        }
        summary.Text = $"{lines.Count} matching item(s). Tap to edit quantity. " +
                       $"Maximum in this pocket: {ItemStorage8BDSPLumi.Instance.GetMax(type)}.";
        entries.ItemsSource = lines;
    }

    private async Task EditQuantity(ushort id)
    {
        int original = session.GetItemQuantity(id);
        var type = ItemStorage8BDSPLumi.GetInventoryPouch(id);
        int max = ItemStorage8BDSPLumi.Instance.GetMax(type);
        string? answer = await DisplayPromptAsync(PokemonText.LumiItem(id),
            $"Quantity (0 to {max}). Applies a RAM preview, not an immediate save write.",
            accept: "Preview", cancel: "Cancel", placeholder: original.ToString(),
            maxLength: 4, keyboard: Keyboard.Numeric, initialValue: original.ToString());
        if (answer is null) return;
        if (!int.TryParse(answer, out int qty) || qty < 0 || qty > max)
        {
            await DisplayAlert("Invalid quantity", $"Enter a whole number from 0 to {max}.", "OK");
            return;
        }
        try
        {
            session.SetItemQuantity(id, qty);
            Refresh();
        }
        catch (Exception ex) { await DisplayAlert("Item edit blocked", ex.Message, "OK"); }
    }
}
