using System.Text.Json;
using Microsoft.Data.Sqlite;
using PersonalDeck.Application.Profiles;
using PersonalDeck.Contracts.Profiles;
using PersonalDeck.Core.Entities;
using PersonalDeck.Core.Enums;
using PersonalDeck.Core.Interfaces;

namespace PersonalDeck.Infrastructure.Persistence;

public sealed class SqliteActionRepository : IActionRepository
{
    private readonly SqliteConnectionFactory _factory;

    public SqliteActionRepository(SqliteConnectionFactory factory)
    {
        _factory = factory;
    }

    public Task<IReadOnlyList<DeckAction>> GetAllAsync(CancellationToken ct = default)
    {
        using var conn = _factory.CreateConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            SELECT action_id, display_name, kind, allowlist_template_id, parameters_json,
                   script_sha256, cooldown_ms, macro_steps_json
            FROM actions
            ORDER BY action_id ASC;
            """;

        var list = new List<DeckAction>();
        using var reader = cmd.ExecuteReader();
        while (reader.Read())
        {
            list.Add(ReadAction(reader));
        }

        return Task.FromResult<IReadOnlyList<DeckAction>>(list);
    }

    public Task<DeckAction?> GetByIdAsync(string actionId, CancellationToken ct = default)
    {
        using var conn = _factory.CreateConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            SELECT action_id, display_name, kind, allowlist_template_id, parameters_json,
                   script_sha256, cooldown_ms, macro_steps_json
            FROM actions
            WHERE action_id = $id;
            """;
        cmd.Parameters.AddWithValue("$id", actionId);

        using var reader = cmd.ExecuteReader();
        return Task.FromResult(reader.Read() ? ReadAction(reader) : null);
    }

    public Task UpsertAsync(DeckAction action, CancellationToken ct = default)
    {
        using var conn = _factory.CreateConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            INSERT INTO actions (
                action_id, display_name, kind, allowlist_template_id, parameters_json,
                script_sha256, cooldown_ms, macro_steps_json)
            VALUES (
                $id, $name, $kind, $tpl, $params, $sha, $cooldown, $steps)
            ON CONFLICT(action_id) DO UPDATE SET
                display_name = excluded.display_name,
                kind = excluded.kind,
                allowlist_template_id = excluded.allowlist_template_id,
                parameters_json = excluded.parameters_json,
                script_sha256 = excluded.script_sha256,
                cooldown_ms = excluded.cooldown_ms,
                macro_steps_json = excluded.macro_steps_json;
            """;

        cmd.Parameters.AddWithValue("$id", action.ActionId);
        cmd.Parameters.AddWithValue("$name", action.DisplayName);
        cmd.Parameters.AddWithValue("$kind", (int)action.Kind);
        cmd.Parameters.AddWithValue("$tpl", action.AllowlistTemplateId);
        cmd.Parameters.AddWithValue("$params", action.Parameters is null
            ? DBNull.Value
            : JsonSerializer.Serialize(new Dictionary<string, string>(action.Parameters), InfrastructureJsonContext.Default.DictionaryStringString));
        cmd.Parameters.AddWithValue("$sha", (object?)action.ScriptSha256 ?? DBNull.Value);
        cmd.Parameters.AddWithValue("$cooldown", action.CooldownMs);
        cmd.Parameters.AddWithValue("$steps", action.MacroSteps is null
            ? DBNull.Value
            : JsonSerializer.Serialize(action.MacroSteps.Select(s => new MacroStepDto(s.ActionId, s.DelayAfterMs)).ToArray(), InfrastructureJsonContext.Default.MacroStepDtoArray));
        cmd.ExecuteNonQuery();

        return Task.CompletedTask;
    }

    public Task DeleteAsync(string actionId, CancellationToken ct = default)
    {
        using var conn = _factory.CreateConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "DELETE FROM actions WHERE action_id = $id;";
        cmd.Parameters.AddWithValue("$id", actionId);
        cmd.ExecuteNonQuery();
        return Task.CompletedTask;
    }

    private static DeckAction ReadAction(SqliteDataReader reader)
    {
        var parameters = reader.IsDBNull(4)
            ? null
            : JsonSerializer.Deserialize(reader.GetString(4), InfrastructureJsonContext.Default.DictionaryStringString);

        var stepDtos = reader.IsDBNull(7)
            ? null
            : JsonSerializer.Deserialize(reader.GetString(7), InfrastructureJsonContext.Default.MacroStepDtoArray);

        return new DeckAction(
            reader.GetString(0),
            reader.GetString(1),
            (ActionKind)reader.GetInt32(2),
            reader.GetString(3),
            parameters,
            reader.IsDBNull(5) ? null : reader.GetString(5),
            reader.GetInt32(6),
            stepDtos?.Select(s => new MacroStep(s.ActionId, s.DelayAfterMs)).ToArray());
    }
}
