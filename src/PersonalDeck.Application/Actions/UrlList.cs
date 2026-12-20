namespace PersonalDeck.Application.Actions;

/// <summary>The target of an OpenUrls action: http(s) URLs separated by spaces or new lines.</summary>
public static class UrlList
{
    public const int MaxUrls = 20;

    public static bool TryParse(string? text, out IReadOnlyList<string> urls, out string? error)
    {
        urls = [];
        var parts = (text ?? string.Empty).Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length == 0) { error = "Add at least one URL."; return false; }
        if (parts.Length > MaxUrls) { error = $"At most {MaxUrls} URLs."; return false; }
        foreach (var p in parts)
        {
            // No quotes: each URL is quoted on the browser's command line.
            if (p.Contains('"') || AllowlistValidator.ContainsUnsafeShellPattern(p) || !Uri.TryCreate(p, UriKind.Absolute, out var uri) || uri.Scheme is not ("http" or "https"))
            {
                error = $"Not an http(s) URL, or it has a character that isn't allowed (; | < > `): {p}";
                return false;
            }
        }
        urls = parts;
        error = null;
        return true;
    }
}
