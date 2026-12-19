using Microsoft.Extensions.Logging.Abstractions;
using PersonalDeck.Application.Actions;
using PersonalDeck.Contracts.Messages;
using PersonalDeck.Core.Entities;
using PersonalDeck.Core.Enums;

namespace PersonalDeck.Application.Tests;

public sealed class IdempotencyAndDispatchTests
{
    [Fact]
    public void RingBuffer_RejectsDuplicatesAndEvictsOldest()
    {
        var buffer = new IdempotencyRingBuffer(capacity: 2);
        var id1 = Guid.NewGuid();
        var id2 = Guid.NewGuid();
        var id3 = Guid.NewGuid();

        Assert.True(buffer.TryMarkSeen(id1));
        Assert.False(buffer.TryMarkSeen(id1));
        Assert.True(buffer.TryMarkSeen(id2));
        Assert.True(buffer.TryMarkSeen(id3)); // evicts id1
        Assert.True(buffer.TryMarkSeen(id1)); // id1 can be seen again after eviction
    }

    [Fact]
    public async Task DispatchService_DuplicateCommandAndDebounce_PreventDuplicateExecution()
    {
        var clock = new FakeClock();
        var allowlist = new InMemoryAllowlistRepository();
        var actions = new InMemoryActionRepository();
        var executor = new RecordingExecutor();

        await allowlist.UpsertAsync(new AllowlistEntry("teams.mute", "Mute", ActionKind.KeyboardShortcut, "Ctrl+Shift+M"));
        await actions.UpsertAsync(new DeckAction("teams.mute", "Mute", ActionKind.KeyboardShortcut, "teams.mute", CooldownMs: 120));

        var dispatch = new ActionDispatchService(
            new IdempotencyRingBuffer(64),
            new ButtonDebounceGuard(clock),
            new AllowlistValidator(allowlist, actions),
            actions,
            [executor],
            clock,
            NullLogger<ActionDispatchService>.Instance);

        var cmdId = Guid.NewGuid();
        var req1 = new ExecuteButtonRequest(cmdId, "btn-1", "teams.mute", clock.UtcTicks);

        var ack1 = await dispatch.ValidateAndAcceptAsync(req1);
        Assert.True(ack1.Accepted);
        var res1 = await dispatch.ExecuteAcceptedAsync(req1);
        Assert.Equal((int)ExecutionStatus.Succeeded, res1.StatusCode);

        // Exact duplicate CommandId
        var ackDup = await dispatch.ValidateAndAcceptAsync(req1);
        Assert.False(ackDup.Accepted);
        Assert.Equal((int)ExecutionStatus.DuplicateIgnored, ackDup.StatusCode);

        // Rapid second press within 120ms cooldown
        clock.UtcNow = clock.UtcNow.AddMilliseconds(40);
        var reqFast = new ExecuteButtonRequest(Guid.NewGuid(), "btn-1", "teams.mute", clock.UtcTicks);
        var ackFast = await dispatch.ValidateAndAcceptAsync(reqFast);
        Assert.False(ackFast.Accepted);
        Assert.Equal((int)ExecutionStatus.Debounced, ackFast.StatusCode);

        // After cooldown elapses
        clock.UtcNow = clock.UtcNow.AddMilliseconds(150);
        var reqLater = new ExecuteButtonRequest(Guid.NewGuid(), "btn-1", "teams.mute", clock.UtcTicks);
        var ackLater = await dispatch.ValidateAndAcceptAsync(reqLater);
        Assert.True(ackLater.Accepted);
        await dispatch.ExecuteAcceptedAsync(reqLater);

        Assert.Equal(2, executor.ExecutionCount);
    }
}
