using PersonalDeck.Core.Enums;

namespace PersonalDeck.Core.ValueObjects;

public readonly record struct GridLayout
{
    public int Rows { get; }
    public int Columns { get; }

    public GridLayout(int rows, int columns)
    {
        if (rows is < 1 or > 12)
            throw new ArgumentOutOfRangeException(nameof(rows), rows, "Grid rows must be between 1 and 12.");
        if (columns is < 1 or > 12)
            throw new ArgumentOutOfRangeException(nameof(columns), columns, "Grid columns must be between 1 and 12.");

        Rows = rows;
        Columns = columns;
    }

    public static GridLayout Default => new(4, 3);
}

public sealed record ButtonStyle(
    string BackgroundHex = "#1E293B",
    string ForegroundHex = "#F8FAFC",
    string? IconName = null,
    string? IconBase64 = null,
    int FontSize = 14);

public sealed record TransportEndpoint(
    TransportKind Kind,
    string Address,
    int Port,
    int Priority,
    string? BluetoothAddress = null,
    bool IsEnabled = true)
{
    public const int DefaultPort = 5190;

    public string ToWebSocketUri(string hubPath = "/hubs/deck")
    {
        var normalizedPath = hubPath.StartsWith('/') ? hubPath : "/" + hubPath;
        return Kind == TransportKind.Bluetooth
            ? $"bt://{BluetoothAddress ?? Address}{normalizedPath}"
            : $"wss://{Address}:{Port}{normalizedPath}";
    }
}
