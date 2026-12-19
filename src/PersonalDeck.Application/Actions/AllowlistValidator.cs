using PersonalDeck.Core.Entities;
using PersonalDeck.Core.Enums;
using PersonalDeck.Core.Interfaces;

namespace PersonalDeck.Application.Actions;

public sealed record AllowlistValidationResult(
    bool IsValid,
    AllowlistEntry? Entry = null,
    string? RejectReason = null);

public sealed class AllowlistValidator
{
    private static readonly string[] ForbiddenShellTokens =
    [
        "cmd.exe /c",
        "cmd /c",
        "-encodedcommand",
        "&&",
        "||",
        "|",
        ";",
        ">",
        "<",
        "`",
        "$("
    ];

    private readonly IAllowlistRepository _allowlistRepository;
    private readonly IActionRepository _actionRepository;

    public AllowlistValidator(
        IAllowlistRepository allowlistRepository,
        IActionRepository actionRepository)
    {
        _allowlistRepository = allowlistRepository;
        _actionRepository = actionRepository;
    }

    public async Task<AllowlistValidationResult> ValidateAsync(
        string actionId,
        CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(actionId))
            return new AllowlistValidationResult(false, RejectReason: "ActionId is required.");

        var entry = await _allowlistRepository.GetByActionIdAsync(actionId, ct).ConfigureAwait(false);
        if (entry is null)
            return new AllowlistValidationResult(false, RejectReason: $"Action '{actionId}' is not in the allowlist.");

        if (!entry.IsEnabled)
            return new AllowlistValidationResult(false, RejectReason: $"Action '{actionId}' is disabled.");

        if (ContainsUnsafeShellPattern(entry.ExecutableOrCommand))
            return new AllowlistValidationResult(false, RejectReason: "Allowlist entry contains forbidden shell metacharacters.");

        var action = await _actionRepository.GetByIdAsync(actionId, ct).ConfigureAwait(false);
        if (action is not null)
        {
            if (action.Kind != entry.Kind)
                return new AllowlistValidationResult(false, RejectReason: "Action kind mismatch against allowlist.");

            if (!string.IsNullOrWhiteSpace(entry.ExpectedSha256) &&
                !string.Equals(entry.ExpectedSha256, action.ScriptSha256, StringComparison.OrdinalIgnoreCase))
            {
                return new AllowlistValidationResult(false, RejectReason: "Script SHA-256 verification failed.");
            }

            if (action.Parameters is not null)
            {
                foreach (var kvp in action.Parameters)
                {
                    if (ContainsUnsafeShellPattern(kvp.Value))
                        return new AllowlistValidationResult(false, RejectReason: $"Parameter '{kvp.Key}' contains forbidden characters.");
                }
            }

            if (action.Kind == ActionKind.MultiStepMacro && action.MacroSteps is not null)
            {
                foreach (var step in action.MacroSteps)
                {
                    if (string.Equals(step.ActionId, actionId, StringComparison.Ordinal))
                        return new AllowlistValidationResult(false, RejectReason: "Macro cannot reference itself.");

                    if (step.DelayAfterMs < 0 || step.DelayAfterMs > entry.MaxMacroDelayMs)
                        return new AllowlistValidationResult(false, RejectReason: $"Macro delay {step.DelayAfterMs}ms exceeds limit {entry.MaxMacroDelayMs}ms.");

                    var stepEntry = await _allowlistRepository.GetByActionIdAsync(step.ActionId, ct).ConfigureAwait(false);
                    if (stepEntry is null || !stepEntry.IsEnabled)
                        return new AllowlistValidationResult(false, RejectReason: $"Macro step '{step.ActionId}' is not allowlisted.");
                }
            }
        }

        return new AllowlistValidationResult(true, Entry: entry);
    }

    public static bool ContainsUnsafeShellPattern(string? value)
    {
        if (string.IsNullOrEmpty(value))
            return false;

        foreach (var token in ForbiddenShellTokens)
        {
            if (value.Contains(token, StringComparison.OrdinalIgnoreCase))
                return true;
        }

        return false;
    }
}
