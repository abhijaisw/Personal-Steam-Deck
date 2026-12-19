using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.Options;
using PersonalDeck.Application.Actions;
using PersonalDeck.Application.Telemetry;
using PersonalDeck.Contracts.Hubs;
using PersonalDeck.Contracts.Messages;
using PersonalDeck.Desktop.Configuration;
using PersonalDeck.Desktop.Hubs;

namespace PersonalDeck.Desktop.Pipeline;

public sealed partial class ActionExecutionWorker : BackgroundService
{
    private readonly ActionExecutionChannel _queue;
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly IHubContext<PersonalDeckHub, IPersonalDeckClient> _hubContext;
    private readonly LatencyTracker _latencyTracker;
    private readonly IOptions<DesktopAgentOptions> _options;
    private readonly ILogger<ActionExecutionWorker> _logger;

    public ActionExecutionWorker(
        ActionExecutionChannel queue,
        IServiceScopeFactory scopeFactory,
        IHubContext<PersonalDeckHub, IPersonalDeckClient> hubContext,
        LatencyTracker latencyTracker,
        IOptions<DesktopAgentOptions> options,
        ILogger<ActionExecutionWorker> logger)
    {
        _queue = queue;
        _scopeFactory = scopeFactory;
        _hubContext = hubContext;
        _latencyTracker = latencyTracker;
        _options = options;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await foreach (var item in _queue.ReadAllAsync(stoppingToken).ConfigureAwait(false))
        {
            await ProcessItemAsync(item, stoppingToken).ConfigureAwait(false);
        }
    }

    private async Task ProcessItemAsync(QueuedActionWorkItem item, CancellationToken stoppingToken)
    {
        ActionResultEvent resultEvent;
        using (var scope = _scopeFactory.CreateScope())
        {
            var dispatch = scope.ServiceProvider.GetRequiredService<ActionDispatchService>();
            resultEvent = await dispatch.ExecuteAcceptedWithTimeoutAsync(item.Request, _options.Value.ExecutionTimeoutMs, stoppingToken).ConfigureAwait(false);
        }

        var completionMs = TimeSpan.FromTicks(Math.Max(0, resultEvent.ServerCompletedUtcTicks - item.Request.ClientSentUtcTicks)).TotalMilliseconds;
        _latencyTracker.Record(new LatencySampleDto(
            item.Request.CommandId,
            item.AckDurationMs,
            completionMs,
            resultEvent.ExecutionDurationMs));

        try
        {
            await _hubContext.Clients.Client(item.ConnectionId).OnActionCompleted(resultEvent).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            LogClientNotificationFailed(_logger, item.ConnectionId, ex);
        }
    }

    [LoggerMessage(Level = LogLevel.Debug, Message = "Failed to notify disconnected client {ConnectionId}")]
    private static partial void LogClientNotificationFailed(ILogger logger, string connectionId, Exception ex);
}
