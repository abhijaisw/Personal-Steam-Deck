namespace PersonalDeck.Core.ValueObjects;

/// <summary>
/// Built-in button icons, shared by the phone and the dashboard. Each is SVG path data on a 24x24 grid, drawn as a
/// 2-unit round-capped stroke with no fill. A button stores only the name, so phones and laptops agree on the shape.
/// </summary>
public static class DeckIcons
{
    public const int ViewBoxSize = 24;

    public static IReadOnlyDictionary<string, string> All { get; } = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["mic"] = "M9 5a3 3 0 0 1 6 0v6a3 3 0 0 1-6 0z M5 10v1a7 7 0 0 0 14 0v-1 M12 18v3 M8 21h8",
        ["mic-off"] = "M9 5a3 3 0 0 1 6 0v6a3 3 0 0 1-6 0z M5 10v1a7 7 0 0 0 14 0v-1 M12 18v3 M8 21h8 M3 3l18 18",
        ["video"] = "M3 7h12v10H3z M15 10l6-3v10l-6-3",
        ["video-off"] = "M3 7h12v10H3z M15 10l6-3v10l-6-3 M2 3l19 18",
        ["hand"] = "M8 13V5a1.5 1.5 0 0 1 3 0v6 M11 11V4a1.5 1.5 0 0 1 3 0v7 M14 11V5.5a1.5 1.5 0 0 1 3 0V14a7 7 0 0 1-7 7h-1a6 6 0 0 1-5-3l-2.5-4a1.5 1.5 0 0 1 2.5-1.5L8 15",
        ["share"] = "M3 4h18v12H3z M8 21h8 M12 16v5 M12 13V7 M9 10l3-3 3 3",
        ["hang-up"] = "M6 15l-2-2a2 2 0 0 1 0-3c4.5-4 11.5-4 16 0a2 2 0 0 1 0 3l-2 2-3-2v-2.5a10 10 0 0 0-6 0V13z",
        ["play"] = "M7 4l13 8-13 8z",
        ["pause"] = "M7 4v16 M17 4v16",
        ["next"] = "M5 4l10 8-10 8z M19 5v14",
        ["previous"] = "M19 20L9 12l10-8z M5 19V5",
        ["volume"] = "M11 5L6 9H3v6h3l5 4z M15.5 8.5a5 5 0 0 1 0 7 M18.5 5.5a9 9 0 0 1 0 13",
        ["mute"] = "M11 5L6 9H3v6h3l5 4z M16 9l5 6 M21 9l-5 6",
        ["lock"] = "M5 11h14v10H5z M8 11V7a4 4 0 0 1 8 0v4",
        ["camera"] = "M3 8h4l2-3h6l2 3h4v12H3z M9 13.5a3 3 0 1 0 6 0a3 3 0 1 0-6 0",
        ["terminal"] = "M4 17l6-5-6-5 M12 19h8",
        ["code"] = "M8 6l-6 6 6 6 M16 6l6 6-6 6",
        ["branch"] = "M6 3v12 M18 9a9 9 0 0 1-9 9 M3 18a3 3 0 1 0 6 0a3 3 0 1 0-6 0 M15 6a3 3 0 1 0 6 0a3 3 0 1 0-6 0",
        ["upload"] = "M12 15V3 M7 8l5-5 5 5 M4 15v5h16v-5",
        ["download"] = "M12 3v12 M7 10l5 5 5-5 M4 15v5h16v-5",
        ["refresh"] = "M20 11a8 8 0 1 0-2 6 M20 4v7h-7",
        ["folder"] = "M3 6h6l2 2h10v11H3z",
        ["globe"] = "M3 12a9 9 0 1 0 18 0a9 9 0 1 0-18 0 M3 12h18 M12 3a14 14 0 0 1 0 18a14 14 0 0 1 0-18",
        ["box"] = "M12 3l8 4.5v9L12 21l-8-4.5v-9z M4 7.5l8 4.5 8-4.5 M12 12v9",
        ["stop"] = "M6 6h12v12H6z",
        ["logs"] = "M6 3h9l4 4v14H6z M14 3v5h5 M9 13h6 M9 17h6",
        ["sliders"] = "M4 6h9 M17 6h3 M4 12h3 M11 12h9 M4 18h11 M19 18h1 M15 4v4 M9 10v4 M17 16v4",
        ["power"] = "M12 3v9 M6.3 6.3a8 8 0 1 0 11.4 0",
        ["star"] = "M12 3l2.8 5.7 6.2.9-4.5 4.4 1.1 6.2L12 17.3l-5.6 2.9 1.1-6.2L3 9.6l6.2-.9z",
        ["bolt"] = "M13 2L4 14h7l-1 8 9-12h-7z",
        ["monitor"] = "M3 4h18v12H3z M8 20h8 M12 16v4",
        ["launch"] = "M14 4h6v6 M20 4l-9 9 M18 14v6H4V6h6",
        ["check"] = "M3 12a9 9 0 1 0 18 0a9 9 0 1 0-18 0 M8 12l3 3 5-6",
        ["edit"] = "M4 20h4L19 9l-4-4L4 16z M13.5 6.5l4 4",
        ["build"] = "M14.5 6.5l3 3 M4 20l9.5-9.5 M12 5l3-2 6 6-2 3-3-1-3-3z",
    };

    /// <summary>The path data for a known icon name, or null for an unknown or empty name.</summary>
    public static string? Find(string? name) =>
        name is not null && All.TryGetValue(name, out var path) ? path : null;
}
