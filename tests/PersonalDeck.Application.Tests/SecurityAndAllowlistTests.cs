using PersonalDeck.Application.Actions;
using PersonalDeck.Core.Entities;
using PersonalDeck.Core.Enums;

namespace PersonalDeck.Application.Tests;

public sealed class SecurityAndAllowlistTests
{
    [Fact]
    public async Task ValidateAsync_UnknownAction_IsRejected()
    {
        var validator = new AllowlistValidator(new InMemoryAllowlistRepository(), new InMemoryActionRepository());
        var result = await validator.ValidateAsync("arbitrary.shell.rm_rf");

        Assert.False(result.IsValid);
        Assert.Contains("not in the allowlist", result.RejectReason);
    }

    [Theory]
    [InlineData("cmd.exe /c dir")]
    [InlineData("powershell -EncodedCommand ZQBjAGgAbwA=")]
    [InlineData("code.exe && calc.exe")]
    [InlineData("git status | findstr M")]
    [InlineData("echo hi; whoami")]
    public async Task ValidateAsync_ShellInjectionPattern_IsRejected(string command)
    {
        var allowlist = new InMemoryAllowlistRepository();
        await allowlist.UpsertAsync(new AllowlistEntry("bad.cmd", "Bad", ActionKind.LaunchApp, command));
        var validator = new AllowlistValidator(allowlist, new InMemoryActionRepository());

        var result = await validator.ValidateAsync("bad.cmd");

        Assert.False(result.IsValid);
        Assert.Contains("forbidden", result.RejectReason, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task ValidateAsync_ScriptSha256Mismatch_IsRejected()
    {
        var allowlist = new InMemoryAllowlistRepository();
        var actions = new InMemoryActionRepository();

        await allowlist.UpsertAsync(new AllowlistEntry(
            "git.pull", "Git Pull", ActionKind.RunAllowlistedScript, @"C:\scripts\git-pull.ps1",
            ExpectedSha256: "aaaa1111"));
        await actions.UpsertAsync(new DeckAction(
            "git.pull", "Git Pull", ActionKind.RunAllowlistedScript, "git.pull",
            ScriptSha256: "tampered9999"));

        var validator = new AllowlistValidator(allowlist, actions);
        var result = await validator.ValidateAsync("git.pull");

        Assert.False(result.IsValid);
        Assert.Contains("SHA-256", result.RejectReason);
    }

    [Fact]
    public async Task ValidateAsync_SelfReferencingMacro_IsRejected()
    {
        var allowlist = new InMemoryAllowlistRepository();
        var actions = new InMemoryActionRepository();

        await allowlist.UpsertAsync(new AllowlistEntry("macro.loop", "Loop", ActionKind.MultiStepMacro, "macro"));
        await actions.UpsertAsync(new DeckAction(
            "macro.loop", "Loop", ActionKind.MultiStepMacro, "macro.loop",
            MacroSteps: [new MacroStep("macro.loop", 10)]));

        var validator = new AllowlistValidator(allowlist, actions);
        var result = await validator.ValidateAsync("macro.loop");

        Assert.False(result.IsValid);
        Assert.Contains("cannot reference itself", result.RejectReason);
    }
}
