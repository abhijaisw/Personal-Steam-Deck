using System.Globalization;

namespace PersonalDeck.Mobile.Views;

/// <summary>A page that re-arranges itself when the phone turns: wide (landscape) or tall (portrait).</summary>
public abstract class ResponsivePage : ContentPage
{
    private bool? _wide;

    protected bool IsWide => _wide == true;

    protected override void OnSizeAllocated(double width, double height)
    {
        base.OnSizeAllocated(width, height);
        if (width <= 0 || height <= 0)
            return;

        bool wide = width > height;
        if (_wide == wide)
            return;

        _wide = wide;
        ApplyLayout(wide);
    }

    protected abstract void ApplyLayout(bool wide);

    /// <summary>Sets a grid's rows and columns from the short "Auto,*,1.4*,230" form used in XAML.</summary>
    protected static void Shape(Grid grid, string rows, string columns)
    {
        grid.RowDefinitions = new RowDefinitionCollection(rows.Split(',').Select(r => new RowDefinition(Length(r))).ToArray());
        grid.ColumnDefinitions = new ColumnDefinitionCollection(columns.Split(',').Select(c => new ColumnDefinition(Length(c))).ToArray());
    }

    private static GridLength Length(string text) => text switch
    {
        "Auto" => GridLength.Auto,
        _ when text.EndsWith('*') => new GridLength(text.Length == 1 ? 1 : double.Parse(text[..^1], CultureInfo.InvariantCulture), GridUnitType.Star),
        _ => new GridLength(double.Parse(text, CultureInfo.InvariantCulture))
    };

    protected static void Place(BindableObject view, int row, int column, int rowSpan = 1, int columnSpan = 1)
    {
        Grid.SetRow(view, row);
        Grid.SetColumn(view, column);
        Grid.SetRowSpan(view, rowSpan);
        Grid.SetColumnSpan(view, columnSpan);
    }
}
