using System.Text.Json;
using PersonalDeck.Contracts.Profiles;
using PersonalDeck.Contracts.Serialization;

namespace PersonalDeck.Infrastructure.Portability;

public static class JsonConfigSerializer
{
    private static readonly JsonSerializerOptions IndentedOptions = new(ContractsJsonContext.Default.Options)
    {
        WriteIndented = true
    };

    public static string Serialize(ConfigBundleDto bundle, bool indented = true)
    {
        return indented
            ? JsonSerializer.Serialize(bundle, IndentedOptions)
            : JsonSerializer.Serialize(bundle, ContractsJsonContext.Default.ConfigBundleDto);
    }

    public static ConfigBundleDto? Deserialize(string json)
    {
        if (string.IsNullOrWhiteSpace(json))
            return null;

        return JsonSerializer.Deserialize(json, ContractsJsonContext.Default.ConfigBundleDto);
    }
}
