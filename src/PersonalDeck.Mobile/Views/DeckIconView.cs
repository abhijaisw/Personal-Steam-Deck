using Microsoft.Maui.Controls.Shapes;
using PersonalDeck.Core.ValueObjects;

namespace PersonalDeck.Mobile.Views;

/// <summary>Draws a built-in button icon (see <see cref="DeckIcons"/>) as a stroked 24x24 path.</summary>
public static class DeckIconView
{
    /// <summary>A view for the named icon, or null when the name is empty or unknown.</summary>
    public static Microsoft.Maui.Controls.Shapes.Path? Create(string? name, Color color, double size = DeckIcons.ViewBoxSize)
    {
        if (DeckIcons.Find(name) is not { } data)
            return null;

        var figures = new PathFigureCollection();
        PathFigureCollectionConverter.ParseStringToPathFigureCollection(figures, data);
        return new Microsoft.Maui.Controls.Shapes.Path
        {
            Data = new PathGeometry(figures),
            Stroke = new SolidColorBrush(color),
            StrokeThickness = 2,
            StrokeLineCap = PenLineCap.Round,
            StrokeLineJoin = PenLineJoin.Round,
            WidthRequest = DeckIcons.ViewBoxSize,
            HeightRequest = DeckIcons.ViewBoxSize,
            Scale = size / DeckIcons.ViewBoxSize,
            HorizontalOptions = LayoutOptions.Center,
            VerticalOptions = LayoutOptions.Center,
            InputTransparent = true
        };
    }
}
