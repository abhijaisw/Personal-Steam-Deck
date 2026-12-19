using System.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using PersonalDeck.Application.Actions;
using PersonalDeck.Core.Entities;
using PersonalDeck.Core.Enums;
using PersonalDeck.Core.Interfaces;

namespace PersonalDeck.Desktop.Executors;

public sealed class MacroExecutor : IActionExecutor
{
    public const int MaxMacroSteps = 20;

    private readonly IServiceScopeFactory _scopeFactory;

    public MacroExecutor(IServiceScopeFactory scopeFactory)
    {
        _scopeFactory = scopeFactory;
    }

    public bool CanExecute(ActionKind kind) => kind == ActionKind.MultiStepMacro;

    public async Task<ActionExecutionResult> ExecuteAsync(
        AllowlistEntry allowlistEntry,
        DeckAction? action,
        CancellationToken ct = default)
    {
        var sw = Stopwatch.StartNew();

        if (action?.MacroSteps is null || action.MacroSteps.Count == 0)
            return new ActionExecutionResult(ExecutionStatus.Failed, sw.Elapsed.TotalMilliseconds, "Macro has no steps.");

        if (action.MacroSteps.Count > MaxMacroSteps)
            return new ActionExecutionResult(ExecutionStatus.Failed, sw.Elapsed.TotalMilliseconds, $"Macro exceeds maximum {MaxMacroSteps} steps.");

        using var scope = _scopeFactory.CreateScope();
        var validator = scope.ServiceProvider.GetRequiredService<AllowlistValidator>();
        var actionRepo = scope.ServiceProvider.GetRequiredService<IActionRepository>();
        var executors = scope.ServiceProvider.GetServices<IActionExecutor>()
            .Where(e => e is not MacroExecutor)
            .ToArray();

        foreach (var step in action.MacroSteps)
        {
            ct.ThrowIfCancellationRequested();

            if (step.DelayAfterMs < 0 || step.DelayAfterMs > allowlistEntry.MaxMacroDelayMs)
            {
                return new ActionExecutionResult(
                    ExecutionStatus.Failed,
                    sw.Elapsed.TotalMilliseconds,
                    $"Macro step delay {step.DelayAfterMs}ms exceeds limit {allowlistEntry.MaxMacroDelayMs}ms.");
            }

            var stepValidation = await validator.ValidateAsync(step.ActionId, ct).ConfigureAwait(false);
            if (!stepValidation.IsValid || stepValidation.Entry is null)
            {
                return new ActionExecutionResult(
                    ExecutionStatus.RejectedNotAllowlisted,
                    sw.Elapsed.TotalMilliseconds,
                    stepValidation.RejectReason ?? $"Step '{step.ActionId}' is not allowlisted.");
            }

            if (stepValidation.Entry.Kind == ActionKind.MultiStepMacro)
            {
                return new ActionExecutionResult(
                    ExecutionStatus.Failed,
                    sw.Elapsed.TotalMilliseconds,
                    "Nested macros are forbidden.");
            }

            var executor = executors.FirstOrDefault(e => e.CanExecute(stepValidation.Entry.Kind));
            if (executor is null)
            {
                return new ActionExecutionResult(
                    ExecutionStatus.Failed,
                    sw.Elapsed.TotalMilliseconds,
                    $"No executor for macro step '{step.ActionId}' ({stepValidation.Entry.Kind}).");
            }

            var stepAction = await actionRepo.GetByIdAsync(step.ActionId, ct).ConfigureAwait(false);
            var stepResult = await executor.ExecuteAsync(stepValidation.Entry, stepAction, ct).ConfigureAwait(false);
            if (stepResult.Status != ExecutionStatus.Succeeded)
            {
                return new ActionExecutionResult(
                    stepResult.Status,
                    sw.Elapsed.TotalMilliseconds,
                    $"Macro aborted at '{step.ActionId}': {stepResult.Message}");
            }

            if (step.DelayAfterMs > 0)
                await Task.Delay(step.DelayAfterMs, ct).ConfigureAwait(false);
        }

        sw.Stop();
        return new ActionExecutionResult(ExecutionStatus.Succeeded, sw.Elapsed.TotalMilliseconds, "Macro completed.");
    }
}
