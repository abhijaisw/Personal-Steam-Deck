using System.Text.Json.Serialization;
using PersonalDeck.Contracts.Messages;
using PersonalDeck.Contracts.Pairing;
using PersonalDeck.Contracts.Profiles;

namespace PersonalDeck.Contracts.Serialization;

[JsonSourceGenerationOptions(
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    WriteIndented = false)]
[JsonSerializable(typeof(ExecuteButtonRequest))]
[JsonSerializable(typeof(ExecuteButtonAck))]
[JsonSerializable(typeof(ActionResultEvent))]
[JsonSerializable(typeof(HostStatusSnapshot))]
[JsonSerializable(typeof(LatencySampleDto))]
[JsonSerializable(typeof(PairingQrPayload))]
[JsonSerializable(typeof(PairingHandshakeRequest))]
[JsonSerializable(typeof(PairingHandshakeResponse))]
[JsonSerializable(typeof(ConfigBundleDto))]
[JsonSerializable(typeof(SyncProfilesRequest))]
[JsonSerializable(typeof(SyncProfilesResponse))]
public sealed partial class ContractsJsonContext : JsonSerializerContext;
