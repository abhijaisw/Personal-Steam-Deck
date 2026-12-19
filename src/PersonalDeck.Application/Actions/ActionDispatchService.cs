using Microsoft.Extensions.Logging;
using PersonalDeck.Contracts.Messages;
using PersonalDeck.Core.Enums;
using PersonalDeck.Core.Interfaces;

namespace PersonalDeck.Application.Actions;

public sealed partial class ActionDispatchService
{
    private readonly IdempotencyRingBuffer _idempotency;
    private readonly ButtonDebounceGuard _debounce;
    private readonly AllowlistValidator _allowlistValidator;
    private readonly IActionRepository _actionRepository;
    private readonly IReadOnlyList<IActionExecutor> _executors;
    private readonly IClock _clock;
    private readonly ILogger<ActionDispatchService> _logger;

    public ActionDispatchService(
        IdempotencyRingBuffer idempotency,
        ButtonDebounceGuard debounce,
        AllowlistValidator allowlistValidator,
        IActionRepository actionRepository,
        IEnumerable<IActionExecutor> executors,
        IClock clock,
        ILogger<ActionDispatchService> logger)
    {
        _idempotency = idempotency;
        _debounce = debounce;
        _allowlistValidator = allowlistValidator;
        _actionRepository = actionRepository;
        _executors = executors.ToArray();
        _clock = clock;
        _logger = logger;
    }

    public async Task<ExecuteButtonAck> ValidateAndAcceptAsync(
        ExecuteButtonRequest request,
        CancellationToken ct = default)
    {
        var receivedTicks = _clock.UtcTicks;

        if (request.CommandId == Guid.Empty)
        {
            return new ExecuteButtonAck(
                request.CommandId,
                false,
                (int)ExecutionStatus.DuplicateIgnored,
                "CommandId cannot be empty.",
                receivedTicks);
        }

        if (!_idempotency.TryMarkSeen(request.CommandId))
        {
            LogDuplicateIgnored(_logger, request.CommandId);
            return new ExecuteButtonAck(
                request.CommandId,
                false,
                (int)ExecutionStatus.DuplicateIgnored,
                "Duplicate command ignored.",
                receivedTicks);
        }

        var action = await _actionRepository.GetByIdAsync(request.ActionId, ct).ConfigureAwait(false);
        var cooldownMs = action?.CooldownMs ?? 120;

        if (!_debounce.ShouldAllow(request.ButtonId, cooldownMs))
        {
            return new ExecuteButtonAck(
                request.CommandId,
                false,
                (int)ExecutionStatus.Debounced,
                "Button press debounced.",
                receivedTicks);
        }

        var validation = await _allowlistValidator.ValidateAsync(request.ActionId, ct).ConfigureAwait(false);
        if (!validation.IsValid)
        {
            LogRejectedAction(_logger, request.ActionId, validation.RejectReason ?? "Unknown");
            return new ExecuteButtonAck(
                request.CommandId,
                false,
                (int)ExecutionStatus.RejectedNotAllowlisted,
                validation.RejectReason,
                receivedTicks);
        }

        return new ExecuteButtonAck(
            request.CommandId,
            true,
            (int)ExecutionStatus.Accepted,
            null,
            receivedTicks);
    }

    public async Task<ActionResultEvent> ExecuteAcceptedAsync(
        ExecuteButtonRequest request,
        CancellationToken ct = default)
    {
        var validation = await _allowlistValidator.ValidateAsync(request.ActionId, ct).ConfigureAwait(false);
        if (!validation.IsValid || validation.Entry is null)
        {
            return new ActionResultEvent(
                request.CommandId,
                (int)ExecutionStatus.RejectedNotAllowlisted,
                0,
                _clock.UtcTicks,
                validation.RejectReason);
        }

        var executor = _executors.FirstOrDefault(e => e.CanExecute(validation.Entry.Kind));
        if (executor is null)
        {
            return new ActionResultEvent(
                request.CommandId,
                (int)ExecutionStatus.Failed,
                0,
                _clock.UtcTicks,
                $"No executor registered for {validation.Entry.Kind}.");
        }

        var action = await _actionRepository.GetByIdAsync(request.ActionId, ct).ConfigureAwait(false);
        var result = await executor.ExecuteAsync(validation.Entry, action, ct).ConfigureAwait(false);

        return new ActionResultEvent(
            request.CommandId,
            (int)result.Status,
            result.DurationMs,
            _clock.UtcTicks,
            result.Message);
    }

    /// <summary>
    /// Runs an accepted command with a time limit. A timeout or executor crash becomes a Failed result
    /// instead of an exception, so one bad action never tears down the caller's connection or worker.
    /// </summary>
    public async Task<ActionResultEvent> ExecuteAcceptedWithTimeoutAsync(
        ExecuteButtonRequest request,
        int timeoutMs,
        CancellationToken ct = default)
    {
        using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeoutCts.CancelAfter(timeoutMs);
        try
        {
            return await ExecuteAcceptedAsync(request, timeoutCts.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            return new ActionResultEvent(request.CommandId, (int)ExecutionStatus.Failed, timeoutMs, _clock.UtcTicks, "Action execution timed out.");
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            LogExecutionError(_logger, request.ActionId, ex);
            return new ActionResultEvent(request.CommandId, (int)ExecutionStatus.Failed, 0, _clock.UtcTicks, "Action execution failed.");
        }
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "Unhandled error executing action {ActionId}")]
    private static partial void LogExecutionError(ILogger logger, string actionId, Exception ex);

    [LoggerMessage(Level = LogLevel.Debug, Message = "Ignored duplicate command {CommandId}")]
    private static partial void LogDuplicateIgnored(ILogger logger, Guid commandId);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Rejected non-allowlisted action {ActionId}: {Reason}")]
    private static partial void LogRejectedAction(ILogger logger, string actionId, string reason);
}
