using Microsoft.Maui.Controls.Shapes;
using PersonalDeck.Application.Profiles;
using PersonalDeck.Contracts.Profiles;
using PersonalDeck.Core.Entities;
using PersonalDeck.Core.Enums;
using PersonalDeck.Core.ValueObjects;
using PersonalDeck.Mobile.Services.Connectivity;
using PersonalDeck.Mobile.ViewModels;

namespace PersonalDeck.Mobile.Views;

/// <summary>Edit or add one deck button from the phone: label, action, icon and colour. Saved on the laptop.</summary>
public sealed class ButtonEditorPage : ContentPage
{
    private static readonly string[] Colours =
        ["#4F46E5", "#7C3AED", "#DB2777", "#DC2626", "#C2410C", "#15803D", "#0F766E", "#0369A1", "#0284C7", "#1E293B"];

    private readonly DeckViewModel _deck;
    private readonly CompanionClient _client;
    private readonly DeckProfile _profile;
    private readonly string? _folderId;
    private readonly DeckButton? _existing;
    private readonly DeckButton _draft;
    private readonly IReadOnlyList<DeckAction> _actions;

    private readonly Entry _label;
    private readonly Picker _actionPicker;
    private readonly Editor _urls;
    private readonly VerticalStackLayout _websites;
    private readonly Label _status;
    private readonly Border _preview;
    private readonly FlexLayout _iconGrid = new() { Wrap = Microsoft.Maui.Layouts.FlexWrap.Wrap };
    private readonly FlexLayout _colourGrid = new() { Wrap = Microsoft.Maui.Layouts.FlexWrap.Wrap };
    private string? _icon;
    private string _background;
    private bool _busy;

    public ButtonEditorPage(DeckViewModel deck, CompanionClient client, DeckProfile profile, string? folderId, DeckButton? existing, int row, int column)
    {
        _deck = deck;
        _client = client;
        _profile = profile;
        _folderId = folderId;
        _existing = existing;
        _actions = deck.AvailableActions;
        _draft = existing ?? new DeckButton(Guid.NewGuid().ToString("N")[..8], row, column, string.Empty, new ButtonStyle("#4F46E5", "#FFFFFF"));
        _icon = _draft.Style.IconName;
        _background = _draft.Style.BackgroundHex;
        Title = existing is null ? "New button" : "Edit button";

        _label = new Entry { Text = _draft.Label, Placeholder = "Button label", MaxLength = ProfileEditor.MaxLabelLength };
        _label.TextChanged += (_, _) => UpdatePreview();
        SemanticProperties.SetDescription(_label, "Button label");

        _actionPicker = new Picker { Title = "What it does" };
        _actionPicker.Items.Add("Nothing (label only)");
        _actionPicker.Items.Add("Open websites (new list)");
        foreach (var action in _actions)
            _actionPicker.Items.Add(action.DisplayName);
        _actionPicker.SelectedIndex = IndexOfAction(_draft.ActionId) is var at and >= 0 ? at + FirstActionItem : 0;

        _urls = new Editor { Placeholder = "One website per line, e.g. https://github.com", AutoSize = EditorAutoSizeOption.TextChanges, Keyboard = Keyboard.Url, MinimumHeightRequest = 96 };
        SemanticProperties.SetDescription(_urls, "Websites to open, one per line");
        _websites = new VerticalStackLayout
        {
            Spacing = 6,
            Children =
            {
                _urls,
                new Label { Text = "They open as tabs in a new Chrome window. Changing a list changes every button that uses it.", Style = Themed("Muted") }
            }
        };

        _actionPicker.SelectedIndexChanged += async (_, _) =>
        {
            await ShowWebsitesAsync().ConfigureAwait(true);
            // A new, unlabelled button takes the action's name as a starting label.
            if (string.IsNullOrWhiteSpace(_label.Text) && SelectedAction is { } picked)
                _label.Text = picked.DisplayName.Length <= ProfileEditor.MaxLabelLength ? picked.DisplayName : picked.DisplayName[..ProfileEditor.MaxLabelLength];
        };
        SemanticProperties.SetDescription(_actionPicker, "Action the button runs on the laptop");

        _status = new Label { Style = Themed("Notice"), IsVisible = false };
        _preview = new Border
        {
            StrokeThickness = 0,
            StrokeShape = new RoundRectangle { CornerRadius = 18 },
            WidthRequest = 112,
            HeightRequest = 112,
            HorizontalOptions = LayoutOptions.Center,
            Padding = 8
        };
        SemanticProperties.SetDescription(_preview, "Preview");

        BuildIconGrid();
        BuildColourGrid();
        UpdatePreview();
        _ = ShowWebsitesAsync(); // after _status exists: a failed load is reported there

        var save = new Button { Text = "Save", Command = new Command(async () => await SaveAsync().ConfigureAwait(true)) };
        var cancel = new Button { Text = "Cancel", Style = Themed("SecondaryButton"), Command = new Command(async () => await CloseAsync().ConfigureAwait(true)) };

        var actions = new VerticalStackLayout { Spacing = 10 };
        if (_draft.TargetFolderId is null && _draft.TargetProfileId is null)
        {
            actions.Add(Section("ACTION"));
            actions.Add(_actionPicker);
            actions.Add(_websites);
            if (_actions.Count == 0)
                actions.Add(new Label { Text = "This laptop has no actions yet. Add some on the laptop's dashboard (Actions page).", Style = Themed("Muted") });
        }
        else
        {
            actions.Add(new Label { Text = _draft.TargetFolderId is not null ? "This button opens a folder." : "This button switches profile.", Style = Themed("Muted") });
        }

        var footer = new VerticalStackLayout { Spacing = 10, Margin = new Thickness(0, 8, 0, 0) };
        if (_existing is not null)
        {
#if ANDROID
            if (_existing.ActionId is not null)
            {
                footer.Add(new Button
                {
                    Text = "Add to home screen",
                    Style = Themed("SecondaryButton"),
                    Command = new Command(PinToHomeScreen)
                });
            }
#endif
            footer.Add(new Button { Text = "Delete button", Style = Themed("DangerButton"), Command = new Command(async () => await DeleteAsync().ConfigureAwait(true)) });
        }

        Content = new ScrollView
        {
            Content = new VerticalStackLayout
            {
                Padding = 16,
                Spacing = 14,
                Children =
                {
                    new Grid
                    {
                        ColumnDefinitions = { new ColumnDefinition(GridLength.Auto), new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Auto) },
                        ColumnSpacing = 8,
                        Children = { cancel, Place(new Label { Text = Title, Style = Themed("Title"), VerticalOptions = LayoutOptions.Center, HorizontalOptions = LayoutOptions.Center }, 1), Place(save, 2) }
                    },
                    _preview,
                    _status,
                    Section("LABEL"),
                    _label,
                    actions,
                    Section("ICON"),
                    _iconGrid,
                    Section("COLOUR"),
                    _colourGrid,
                    footer
                }
            }
        };
    }

    // Picker items: "Nothing", "Open websites (new list)", then the laptop's actions.
    private const int NewWebsitesItem = 1;
    private const int FirstActionItem = 2;

    private DeckAction? SelectedAction => _actionPicker.SelectedIndex >= FirstActionItem ? _actions[_actionPicker.SelectedIndex - FirstActionItem] : null;

    private bool EditsWebsites => _actionPicker.SelectedIndex == NewWebsitesItem || SelectedAction?.Kind == ActionKind.OpenUrls;

    // Shows the URL box for a website list, filled with that list's sites from the laptop.
    private async Task ShowWebsitesAsync()
    {
        _websites.IsVisible = EditsWebsites;
        _urls.Text = string.Empty;
        if (SelectedAction is not { Kind: ActionKind.OpenUrls } list)
            return;
        try
        {
            var urls = await _client.GetWebsitesAsync(list.ActionId).ConfigureAwait(true);
            if (SelectedAction?.ActionId == list.ActionId)
                _urls.Text = string.Join('\n', urls.Split(' ', StringSplitOptions.RemoveEmptyEntries));
        }
        catch (Exception ex)
        {
            ShowStatus(CompanionClient.Describe(ex));
        }
    }

    private int IndexOfAction(string? actionId)
    {
        for (int i = 0; i < _actions.Count; i++)
        {
            if (_actions[i].ActionId == actionId)
                return i;
        }
        return -1;
    }

    private void BuildIconGrid()
    {
        _iconGrid.Children.Clear();
        AddIconChoice(null);
        foreach (var name in DeckIcons.All.Keys)
            AddIconChoice(name);
    }

    private void AddIconChoice(string? name)
    {
        bool selected = name == _icon;
        var cell = Choice(selected, name ?? "No icon");
        cell.Content = (View?)DeckIconView.Create(name, ThemeText()) ?? new Label { Text = "–", HorizontalOptions = LayoutOptions.Center, VerticalOptions = LayoutOptions.Center };
        cell.GestureRecognizers.Add(new TapGestureRecognizer { Command = new Command(() => { _icon = name; BuildIconGrid(); UpdatePreview(); }) });
        _iconGrid.Children.Add(cell);
    }

    private void BuildColourGrid()
    {
        _colourGrid.Children.Clear();
        foreach (var hex in Colours)
        {
            var colour = hex;
            var cell = Choice(string.Equals(colour, _background, StringComparison.OrdinalIgnoreCase), $"Colour {colour}");
            // A Border, not a BoxView: BoxView's CornerRadius leaves black corners on some Android phones.
            cell.Content = new Border
            {
                BackgroundColor = Color.FromArgb(colour),
                StrokeThickness = 0,
                StrokeShape = new RoundRectangle { CornerRadius = 10 },
                WidthRequest = 30,
                HeightRequest = 30,
                InputTransparent = true
            };
            cell.GestureRecognizers.Add(new TapGestureRecognizer { Command = new Command(() => { _background = colour; BuildColourGrid(); UpdatePreview(); }) });
            _colourGrid.Children.Add(cell);
        }
    }

    // A 48dp touch target with a ring when selected.
    private static Border Choice(bool selected, string description)
    {
        var resources = Microsoft.Maui.Controls.Application.Current!.Resources;
        var cell = new Border
        {
            WidthRequest = 48,
            HeightRequest = 48,
            Margin = new Thickness(0, 0, 6, 6),
            StrokeShape = new RoundRectangle { CornerRadius = 12 },
            StrokeThickness = selected ? 3 : 1
        };
        cell.SetAppTheme(Border.StrokeProperty,
            new SolidColorBrush((Color)resources[selected ? "PrimaryLight" : "BorderLight"]),
            new SolidColorBrush((Color)resources[selected ? "PrimaryDarkTheme" : "BorderDark"]));
        cell.SetAppTheme(BackgroundColorProperty, (Color)resources["SurfaceLight"], (Color)resources["SurfaceDark"]);
        SemanticProperties.SetDescription(cell, selected ? $"{description}, selected" : description);
        return cell;
    }

    private void UpdatePreview()
    {
        var foreground = Color.FromArgb(_draft.Style.ForegroundHex);
        var stack = new VerticalStackLayout { Spacing = 4, VerticalOptions = LayoutOptions.Center };
        if (DeckIconView.Create(_icon, foreground, 28) is { } icon)
            stack.Add(icon);
        stack.Add(new Label
        {
            Text = string.IsNullOrWhiteSpace(_label?.Text) ? "Label" : _label.Text,
            TextColor = foreground,
            FontAttributes = FontAttributes.Bold,
            HorizontalTextAlignment = TextAlignment.Center,
            MaxLines = 2
        });
        _preview.BackgroundColor = Color.FromArgb(_background);
        _preview.Content = stack;
    }

    private async Task SaveAsync()
    {
        var label = _label.Text?.Trim();
        if (string.IsNullOrEmpty(label))
        {
            ShowStatus("Give the button a label.");
            return;
        }

        var plainButton = _draft.TargetFolderId is null && _draft.TargetProfileId is null;
        var websites = plainButton && EditsWebsites;
        if (websites && string.IsNullOrWhiteSpace(_urls.Text))
        {
            ShowStatus("Add at least one website.");
            return;
        }

        var existingList = SelectedAction;
        await RunAsync(async () =>
        {
            // A website list is saved first, so the button can point at it; a new list takes the button's label as its name.
            var actionId = websites
                ? await _client.SaveWebsitesAsync(existingList?.ActionId, existingList?.DisplayName ?? label, _urls.Text!).ConfigureAwait(true)
                : plainButton ? existingList?.ActionId : _draft.ActionId;
            await _client.SaveButtonAsync(_profile.ProfileId, _folderId, ProfileMapper.ToDto(Current(label) with { ActionId = actionId })).ConfigureAwait(true);
        }).ConfigureAwait(true);
    }

    // The button as it looks in the editor right now.
    private DeckButton Current(string label)
        => _draft with { Label = label, Style = _draft.Style with { BackgroundHex = _background, IconName = _icon } };

    private async Task DeleteAsync()
    {
        if (!await DisplayAlertAsync("Delete button?", $"Remove '{_draft.Label}' from {_profile.Name}?", "Delete", "Keep").ConfigureAwait(true))
            return;
        await RunAsync(() => _client.DeleteButtonAsync(_profile.ProfileId, _folderId, _draft.ButtonId)).ConfigureAwait(true);
    }

    private async Task RunAsync(Func<Task> change)
    {
        if (_busy)
            return;
        _busy = true;
        try
        {
            await change().ConfigureAwait(true);
            await _deck.RefreshFromLaptopAsync().ConfigureAwait(true);
            await CloseAsync().ConfigureAwait(true);
        }
        catch (Exception ex)
        {
            ShowStatus(CompanionClient.Describe(ex));
        }
        finally
        {
            _busy = false;
        }
    }

#if ANDROID
    private void PinToHomeScreen()
    {
        if (_deck.ActiveHost is not { } host || _existing is null)
            return;
        // The shortcut presses the saved button by id; it just looks like what the editor shows.
        var label = string.IsNullOrWhiteSpace(_label.Text) ? _existing.Label : _label.Text.Trim();
        ShowStatus(Platforms.Android.HomeScreenShortcuts.TryPin(host.HostId, _profile.ProfileId, Current(label))
            ? "Your launcher will ask where to put it."
            : "This launcher can't add shortcuts to the home screen.");
    }
#endif

    private void ShowStatus(string message)
    {
        _status.Text = message;
        _status.IsVisible = true;
    }

    private async Task CloseAsync() => await Navigation.PopModalAsync().ConfigureAwait(true);

    private static Label Section(string text) => new() { Text = text, Style = Themed("SectionTitle") };

    private static Style Themed(string key) => (Style)Microsoft.Maui.Controls.Application.Current!.Resources[key];

    private static Color ThemeText()
    {
        var resources = Microsoft.Maui.Controls.Application.Current!.Resources;
        return (Color)resources[Microsoft.Maui.Controls.Application.Current.RequestedTheme == AppTheme.Dark ? "TextDark" : "TextLight"];
    }

    private static View Place(View view, int column)
    {
        Grid.SetColumn(view, column);
        return view;
    }
}
