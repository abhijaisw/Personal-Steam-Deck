using PersonalDeck.Application.Actions;

namespace PersonalDeck.Application.Tests;

public sealed class UrlListTests
{
    [Fact]
    public void TryParse_SplitsOnSpacesAndNewLines()
    {
        Assert.True(UrlList.TryParse(" https://github.com\nhttp://localhost:3000/a?b=1&c=2  https://mail.google.com ", out var urls, out _));
        Assert.Equal(["https://github.com", "http://localhost:3000/a?b=1&c=2", "https://mail.google.com"], urls);
    }

    [Theory]
    [InlineData("")]
    [InlineData("github.com")]
    [InlineData("file:///C:/Windows/System32/calc.exe")]
    [InlineData("javascript:alert(1)")]
    [InlineData("https://a.com\" --disable-web-security \"https://b.com")]
    [InlineData("--incognito")]
    public void TryParse_RejectsAnythingButPlainHttpUrls(string text)
        => Assert.False(UrlList.TryParse(text, out _, out _));

    [Fact]
    public void TryParse_CapsTheNumberOfUrls()
    {
        Assert.True(UrlList.TryParse(string.Join(' ', Enumerable.Repeat("https://a.com", UrlList.MaxUrls)), out _, out _));
        Assert.False(UrlList.TryParse(string.Join(' ', Enumerable.Repeat("https://a.com", UrlList.MaxUrls + 1)), out _, out _));
    }
}
