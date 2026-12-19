using System.Threading.Channels;
using Microsoft.Extensions.Options;
using PersonalDeck.Contracts.Messages;
using PersonalDeck.Desktop.Configuration;

namespace PersonalDeck.Desktop.Pipeline;

public sealed record QueuedActionWorkItem(
    ExecuteButtonRequest Request,
    string ConnectionId,
    string DeviceId,
    long EnqueuedUtcTicks,
    double AckDurationMs);

public sealed class ActionExecutionChannel
{
    private readonly Channel<QueuedActionWorkItem> _channel;

    public ActionExecutionChannel(IOptions<DesktopAgentOptions> options)
    {
        var capacity = options.Value.QueueCapacity;
        _channel = Channel.CreateBounded<QueuedActionWorkItem>(new BoundedChannelOptions(capacity)
        {
            FullMode = BoundedChannelFullMode.Wait,
            SingleReader = true,
            SingleWriter = false
        });
    }

    public bool TryEnqueue(QueuedActionWorkItem item) => _channel.Writer.TryWrite(item);

    public IAsyncEnumerable<QueuedActionWorkItem> ReadAllAsync(CancellationToken ct)
        => _channel.Reader.ReadAllAsync(ct);

    public void Complete() => _channel.Writer.TryComplete();
}
