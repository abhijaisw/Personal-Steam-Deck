using Microsoft.Maui.Controls.Shapes;
using PersonalDeck.Mobile.ViewModels;

namespace PersonalDeck.Mobile.Views;

public partial class DeckPage : ResponsivePage
{
    private const double Gap = 10;
    private const double MaxTile = 150;

    private readonly DeckViewModel _vm;
    private bool _initialized;
    private int _rows;
    private int _columns;

    public DeckPage(DeckViewModel vm)
    {
        InitializeComponent();
        _vm = vm;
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
            Shape(Header, "Auto,Auto", "*");
            Place(StatusStack, 1, 0);
        }
        else
        {
            Shape(Root, "Auto,*", "*");
            Place(Side, 0, 0);
            Place(DeckArea, 1, 0);
            Shape(Side, "Auto,Auto,Auto", "*");
            Shape(Header, "Auto", "*,Auto");
            Place(StatusStack, 0, 1);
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
        int rows = Math.Max(1, _vm.GridRows), columns = Math.Max(1, _vm.GridColumns);
        bool reflow = IsWide && rows > columns;
        int sourceColumns = columns;
        if (reflow)
            (rows, columns) = (columns, rows);
        _rows = rows;
        _columns = columns;

        DeckGrid.RowDefinitions = new RowDefinitionCollection(
            Enumerable.Range(0, rows).Select(_ => new RowDefinition(GridLength.Star)).ToArray());
        DeckGrid.ColumnDefinitions = new ColumnDefinitionCollection(
            Enumerable.Range(0, columns).Select(_ => new ColumnDefinition(GridLength.Star)).ToArray());

        foreach (var btnVm in _vm.VisibleButtons)
        {
            int row = btnVm.Row, column = btnVm.Column;
            if (reflow)
            {
                int index = (row * sourceColumns) + column;
                (row, column) = (index / columns, index % columns);
            }

            var tile = CreateTile(btnVm);
            Grid.SetRow(tile, Math.Clamp(row, 0, rows - 1));
            Grid.SetColumn(tile, Math.Clamp(column, 0, columns - 1));
            Grid.SetRowSpan(tile, Math.Clamp(btnVm.RowSpan, 1, rows));
            Grid.SetColumnSpan(tile, Math.Clamp(btnVm.ColumnSpan, 1, columns));
            DeckGrid.Children.Add(tile);
        }

        EmptyLabel.IsVisible = _vm.VisibleButtons.Count == 0;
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

        var content = new Grid();
        content.Add(new Label
        {
            Text = btnVm.Label,
            TextColor = btnVm.ForegroundColor,
            FontSize = Math.Clamp(btnVm.Model.Style.FontSize, 12, 18),
            FontAttributes = FontAttributes.Bold,
            HorizontalTextAlignment = TextAlignment.Center,
            VerticalTextAlignment = TextAlignment.Center,
            LineBreakMode = LineBreakMode.WordWrap,
            MaxLines = 3
        });
        if (btnVm.IsFolder)
        {
            content.Add(new Label
            {
                Text = "›",
                TextColor = btnVm.ForegroundColor.WithAlpha(0.8f),
                FontSize = 20,
                FontAttributes = FontAttributes.Bold,
                HorizontalOptions = LayoutOptions.End,
                VerticalOptions = LayoutOptions.Start,
                Margin = new Thickness(0, -6, 2, 0),
                InputTransparent = true
            });
        }
        tile.Content = content;

        var tap = new TapGestureRecognizer();
        tap.Tapped += async (_, _) =>
        {
            _vm.PressButtonCommand.Execute(btnVm);
            await tile.ScaleToAsync(0.94, 60).ConfigureAwait(true);
            await tile.ScaleToAsync(1, 90).ConfigureAwait(true);
        };
        tile.GestureRecognizers.Add(tap);
        return tile;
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
