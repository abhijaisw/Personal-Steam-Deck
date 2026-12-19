using Microsoft.Maui.Controls.Shapes;
using PersonalDeck.Mobile.ViewModels;

namespace PersonalDeck.Mobile.Views;

public partial class DeckPage : ResponsivePage
{
    private const double Gap = 10;
    private const double MaxTile = 150;

    private readonly DeckViewModel _vm;
    private readonly Services.Connectivity.CompanionClient _client;
    private bool _initialized;
    private int _rows;
    private int _columns;

    public DeckPage(DeckViewModel vm, Services.Connectivity.CompanionClient client)
    {
        InitializeComponent();
        _vm = vm;
        _client = client;
        BindingContext = _vm;
        _vm.GridRebuilt += OnGridRebuilt;
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        if (!_initialized)
        {
            _initialized = true;
            await _vm.InitializeAsync().ConfigureAwait(true);
        }
    }

    protected override void ApplyLayout(bool wide)
    {
        if (wide)
        {
            Shape(Root, "*", "230,*");
            Place(Side, 0, 0);
            Place(DeckArea, 0, 1);
            Shape(Side, "Auto,*,Auto", "*");
            Shape(Header, "Auto,Auto,Auto", "*");
            Place(StatusStack, 1, 0);
            Place(EditButton, 2, 0);
            EditButton.HorizontalOptions = LayoutOptions.Start;
        }
        else
        {
            Shape(Root, "Auto,*", "*");
            Place(Side, 0, 0);
            Place(DeckArea, 1, 0);
            Shape(Side, "Auto,Auto,Auto", "*");
            Shape(Header, "Auto", "*,Auto,Auto");
            Place(StatusStack, 0, 1);
            Place(EditButton, 0, 2);
        }

        Place(HostPicker, 0, 0);
        Place(ProfileRow, 1, 0);
        Place(ProfileColumn, 1, 0);
        ProfileRow.IsVisible = !wide;
        ProfileColumn.IsVisible = wide;
        Place(Breadcrumb, 2, 0);
        DeckGrid.VerticalOptions = wide ? LayoutOptions.Center : LayoutOptions.Start;
        OnGridRebuilt();
    }

    private void OnGridRebuilt()
    {
        DeckGrid.Children.Clear();

        // A tall deck turned sideways reflows in reading order into a wide grid, so tiles stay big.
        int sourceRows = Math.Max(1, _vm.GridRows), sourceColumns = Math.Max(1, _vm.GridColumns);
        bool reflow = IsWide && sourceRows > sourceColumns;
        (_rows, _columns) = reflow ? (sourceColumns, sourceRows) : (sourceRows, sourceColumns);

        DeckGrid.RowDefinitions = new RowDefinitionCollection(
            Enumerable.Range(0, _rows).Select(_ => new RowDefinition(GridLength.Star)).ToArray());
        DeckGrid.ColumnDefinitions = new ColumnDefinitionCollection(
            Enumerable.Range(0, _columns).Select(_ => new ColumnDefinition(GridLength.Star)).ToArray());

        void Add(View tile, int row, int column, int rowSpan = 1, int columnSpan = 1)
        {
            if (reflow)
            {
                int index = (row * sourceColumns) + column;
                (row, column) = (index / _columns, index % _columns);
            }
            Grid.SetRow(tile, Math.Clamp(row, 0, _rows - 1));
            Grid.SetColumn(tile, Math.Clamp(column, 0, _columns - 1));
            Grid.SetRowSpan(tile, Math.Clamp(rowSpan, 1, _rows));
            Grid.SetColumnSpan(tile, Math.Clamp(columnSpan, 1, _columns));
            DeckGrid.Children.Add(tile);
        }

        var taken = new HashSet<(int, int)>();
        foreach (var btnVm in _vm.VisibleButtons)
        {
            Add(CreateTile(btnVm), btnVm.Row, btnVm.Column, btnVm.RowSpan, btnVm.ColumnSpan);
            for (int r = 0; r < Math.Max(1, btnVm.RowSpan); r++)
                for (int c = 0; c < Math.Max(1, btnVm.ColumnSpan); c++)
                    taken.Add((btnVm.Row + r, btnVm.Column + c));
        }

        // In edit mode every free spot offers to add a button.
        bool editing = _vm.IsEditing && _vm.ActiveProfile is not null;
        if (editing)
        {
            for (int r = 0; r < sourceRows; r++)
                for (int c = 0; c < sourceColumns; c++)
                    if (!taken.Contains((r, c)))
                        Add(CreateAddTile(r, c), r, c);
        }

        EmptyLabel.IsVisible = _vm.VisibleButtons.Count == 0 && !editing;
        SizeTiles();
    }

    private Border CreateTile(DeckButtonViewModel btnVm)
    {
        var resources = Microsoft.Maui.Controls.Application.Current!.Resources;
        var tile = new Border
        {
            BindingContext = btnVm,
            StrokeThickness = 1,
            StrokeShape = new RoundRectangle { CornerRadius = 18 },
            Padding = new Thickness(8),
            Shadow = new Shadow { Opacity = 0.18f, Radius = 6, Offset = new Point(0, 2) }
        };
        tile.SetAppTheme(Border.StrokeProperty,
            new SolidColorBrush(((Color)resources["BorderLight"]).WithAlpha(0.6f)),
            new SolidColorBrush(((Color)resources["BorderDark"]).WithAlpha(0.6f)));
        tile.SetBinding(BackgroundColorProperty, nameof(DeckButtonViewModel.CurrentBackground));
        SemanticProperties.SetDescription(tile, btnVm.IsFolder ? $"{btnVm.Label}, folder" : btnVm.Label);

        var stack = new VerticalStackLayout { Spacing = 6, VerticalOptions = LayoutOptions.Center, InputTransparent = true };
        if (DeckIconView.Create(btnVm.Model.Style.IconName, btnVm.ForegroundColor, 28) is { } icon)
            stack.Add(icon);
        stack.Add(new Label
        {
            Text = btnVm.Label,
            TextColor = btnVm.ForegroundColor,
            FontSize = Math.Clamp(btnVm.Model.Style.FontSize, 12, 18),
            FontAttributes = FontAttributes.Bold,
            HorizontalTextAlignment = TextAlignment.Center,
            LineBreakMode = LineBreakMode.WordWrap,
            MaxLines = 3
        });

        var content = new Grid { stack };
        if (_vm.IsEditing && DeckIconView.Create("edit", btnVm.ForegroundColor, 14) is { } pencil)
        {
            pencil.Margin = new Thickness(0, -4, -4, 0); // into the tile padding, clear of a centred icon
            content.Add(Corner(pencil));
        }
        else if (btnVm.IsFolder)
            content.Add(Corner(new Label { Text = "›", TextColor = btnVm.ForegroundColor.WithAlpha(0.8f), FontSize = 20, FontAttributes = FontAttributes.Bold, Margin = new Thickness(0, -6, 2, 0) }));
        tile.Content = content;

        var tap = new TapGestureRecognizer();
        tap.Tapped += async (_, _) =>
        {
            if (_vm.IsEditing)
            {
                await OpenEditorAsync(btnVm.Model, btnVm.Row, btnVm.Column).ConfigureAwait(true);
                return;
            }
            _vm.PressButtonCommand.Execute(btnVm);
            await tile.ScaleToAsync(0.94, 60).ConfigureAwait(true);
            await tile.ScaleToAsync(1, 90).ConfigureAwait(true);
        };
        tile.GestureRecognizers.Add(tap);
        return tile;
    }

    private Border CreateAddTile(int row, int column)
    {
        var resources = Microsoft.Maui.Controls.Application.Current!.Resources;
        var tile = new Border
        {
            StrokeThickness = 2,
            StrokeDashArray = [4, 3],
            StrokeShape = new RoundRectangle { CornerRadius = 18 },
            BackgroundColor = Colors.Transparent,
            Content = new Label { Text = "+", FontSize = 30, HorizontalOptions = LayoutOptions.Center, VerticalOptions = LayoutOptions.Center, Style = (Style)resources["Muted"] }
        };
        tile.SetAppTheme(Border.StrokeProperty,
            new SolidColorBrush((Color)resources["BorderLight"]),
            new SolidColorBrush((Color)resources["BorderDark"]));
        SemanticProperties.SetDescription(tile, $"Add a button in row {row + 1}, column {column + 1}");
        tile.GestureRecognizers.Add(new TapGestureRecognizer { Command = new Command(async () => await OpenEditorAsync(null, row, column).ConfigureAwait(true)) });
        return tile;
    }

    private async Task OpenEditorAsync(Core.Entities.DeckButton? button, int row, int column)
    {
        if (_vm.ActiveProfile is not { } profile)
            return;
        await Navigation.PushModalAsync(new ButtonEditorPage(_vm, _client, profile, _vm.ActiveFolderId, button, row, column)).ConfigureAwait(true);
    }

    private static View Corner(View view)
    {
        view.HorizontalOptions = LayoutOptions.End;
        view.VerticalOptions = LayoutOptions.Start;
        view.InputTransparent = true;
        return view;
    }

    private void OnDeckAreaSizeChanged(object? sender, EventArgs e) => SizeTiles();

    // Tiles fill the space but stay close to square: never wider than 1.3x, never taller than 1.15x the short side.
    private void SizeTiles()
    {
        double width = DeckArea.Width, height = DeckArea.Height;
        if (width <= 0 || height <= 0 || _rows == 0 || _columns == 0)
            return;

        double cellW = (width - ((_columns - 1) * Gap)) / _columns;
        double cellH = (height - ((_rows - 1) * Gap)) / _rows;
        double side = Math.Min(Math.Min(cellW, cellH), MaxTile);
        double tileW = Math.Min(cellW, side * 1.3);
        double tileH = Math.Min(cellH, side * 1.15);

        DeckGrid.WidthRequest = (_columns * tileW) + ((_columns - 1) * Gap);
        DeckGrid.HeightRequest = (_rows * tileH) + ((_rows - 1) * Gap);
    }
}
