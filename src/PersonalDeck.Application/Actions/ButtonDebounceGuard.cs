using System.Collections.Concurrent;
using PersonalDeck.Core.Interfaces;

namespace PersonalDeck.Application.Actions;

public sealed class ButtonDebounceGuard
{
    private readonly ConcurrentDictionary<string, long> _lastPressedTicks = new(StringComparer.Ordinal);
    private readonly IClock _clock;

    public ButtonDebounceGuard(IClock clock)
    {
        _clock = clock;
    }

    public bool ShouldAllow(string buttonId, int cooldownMs)
    {
        if (string.IsNullOrWhiteSpace(buttonId))
            return false;

        if (cooldownMs <= 0)
            return true;

        var nowTicks = _clock.UtcTicks;
        var minDeltaTicks = TimeSpan.FromMilliseconds(cooldownMs).Ticks;

        while (true)
        {
            if (_lastPressedTicks.TryGetValue(buttonId, out var prevTicks))
            {
                if (nowTicks - prevTicks < minDeltaTicks)
                    return false;

                if (_lastPressedTicks.TryUpdate(buttonId, nowTicks, prevTicks))
                    return true;
            }
            else if (_lastPressedTicks.TryAdd(buttonId, nowTicks))
            {
                return true;
            }
        }
    }
}
