using PersonalDeck.Core.Interfaces;

namespace PersonalDeck.Application.Time;

public sealed class SystemClock : IClock
{
    public DateTimeOffset UtcNow => DateTimeOffset.UtcNow;
    public long UtcTicks => DateTimeOffset.UtcNow.UtcTicks;
}
