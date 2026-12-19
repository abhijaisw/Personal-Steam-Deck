using System.Text.Json.Serialization;
using PersonalDeck.Contracts.Profiles;
using PersonalDeck.Core.ValueObjects;

namespace PersonalDeck.Infrastructure.Persistence;

[JsonSourceGenerationOptions(
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    WriteIndented = false)]
[JsonSerializable(typeof(ButtonDto[]))]
[JsonSerializable(typeof(FolderDto[]))]
[JsonSerializable(typeof(MacroStepDto[]))]
[JsonSerializable(typeof(Dictionary<string, string>))]
[JsonSerializable(typeof(TransportEndpoint[]))]
internal sealed partial class InfrastructureJsonContext : JsonSerializerContext;
