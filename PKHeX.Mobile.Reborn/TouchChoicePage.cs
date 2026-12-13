using Microsoft.Maui.Controls;

namespace PKHeX.Mobile.Reborn;

/// <summary>Large, scrollable, finger-friendly replacement for native action sheets.</summary>
internal sealed class TouchChoicePage : ContentPage
{
    private sealed record Option(int Index, string Label);
    private readonly TaskCompletionSource<int?> completion = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly CollectionView choices;
    private readonly Option[] all;
    private bool closing;

    private TouchChoicePage(string title, IReadOnlyList<string> labels)
    {
        Title = title;
        BackgroundColor = PokemonTheme.Background;
        NavigationPage.SetHasNavigationBar(this, false);
        all = labels.Select((label, index) => new Option(index, label)).ToArray();
        var header = PokemonTheme.Heading(title, 21);
        var cancel = PokemonTheme.SecondaryButton("✕  Cancel");
        cancel.MinimumHeightRequest = 62;
        cancel.Clicked += async (_, _) => await Finish(null);
        choices = new CollectionView
        {
            SelectionMode = SelectionMode.None,
            ItemsSource = all,
            ItemSizingStrategy = ItemSizingStrategy.MeasureFirstItem,
            ItemTemplate = new DataTemplate(() =>
            {
                var optionButton = PokemonTheme.SecondaryButton("");
                optionButton.FontSize = 17;
                optionButton.MinimumHeightRequest = 68;
                optionButton.HorizontalOptions = LayoutOptions.Fill;
                optionButton.SetBinding(Button.TextProperty, nameof(Option.Label));
                optionButton.Clicked += async (sender, _) =>
                {
                    if (sender is Button button && button.BindingContext is Option item)
                        await Finish(item.Index);
                };
                return new ContentView { Padding = new Thickness(0, 5), Content = optionButton };
            }),
        };
        var search = new SearchBar { Placeholder = "Filter choices", MinimumHeightRequest = 56 };
        search.TextChanged += (_, _) =>
        {
            var term = search.Text?.Trim() ?? "";
            choices.ItemsSource = term.Length == 0 ? all : all.Where(o => o.Label.Contains(term, StringComparison.OrdinalIgnoreCase)).ToArray();
        };
        var root = new Grid { Padding = new Thickness(18, 22, 18, 18), RowSpacing = 12 };
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Star });
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        Grid.SetRow(search, 1); Grid.SetRow(choices, 2); Grid.SetRow(cancel, 3);
        root.Children.Add(header); root.Children.Add(search); root.Children.Add(choices); root.Children.Add(cancel);
        Content = root;
    }

    private async Task Finish(int? index)
    {
        if (closing) return;
        closing = true;
        await Navigation.PopModalAsync();
        completion.TrySetResult(index);
    }

    protected override void OnDisappearing()
    {
        if (!closing) completion.TrySetResult(null);
        base.OnDisappearing();
    }

    public static async Task<int?> ChooseAsync(Page owner, string title, IReadOnlyList<string> options)
    {
        if (options.Count == 0) return null;
        var dialog = new TouchChoicePage(title, options);
        await owner.Navigation.PushModalAsync(new NavigationPage(dialog));
        return await dialog.completion.Task;
    }
}

internal sealed class TouchConfirmPage : ContentPage
{
    private readonly TaskCompletionSource<bool> completion = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private bool closing;
    private TouchConfirmPage(string title, string message, string approve)
    {
        Title = title;
        BackgroundColor = PokemonTheme.Background;
        NavigationPage.SetHasNavigationBar(this, false);
        var yes = PokemonTheme.PrimaryButton(approve);
        var no = PokemonTheme.SecondaryButton("Cancel · make no changes");
        foreach (var button in new[] { yes, no }) { button.MinimumHeightRequest = 64; button.FontSize = 16; }
        yes.Clicked += async (_, _) => await Finish(true);
        no.Clicked += async (_, _) => await Finish(false);
        var info = new VerticalStackLayout
        {
            Spacing = 14,
            Padding = new Thickness(18, 24),
            Children = { PokemonTheme.Heading(title, 23), new Label { Text = message, FontSize = 16, TextColor = PokemonTheme.Cream, LineBreakMode = LineBreakMode.WordWrap }, yes, no },
        };
        var scroller = new ScrollView { Content = info };
        Content = new Grid { Children = { scroller } };
    }
    private async Task Finish(bool value)
    {
        if (closing) return;
        closing = true;
        await Navigation.PopModalAsync();
        completion.TrySetResult(value);
    }
    protected override void OnDisappearing()
    {
        if (!closing) completion.TrySetResult(false);
        base.OnDisappearing();
    }
    public static async Task<bool> ConfirmAsync(Page owner, string title, string explanation, string action)
    {
        var dialog = new TouchConfirmPage(title, explanation, action);
        await owner.Navigation.PushModalAsync(new NavigationPage(dialog));
        return await dialog.completion.Task;
    }
}
