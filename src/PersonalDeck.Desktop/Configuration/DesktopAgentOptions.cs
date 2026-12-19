using System.ComponentModel.DataAnnotations;
using PersonalDeck.Contracts.Hubs;

namespace PersonalDeck.Desktop.Configuration;

/// <summary>
/// Configuration options for the PersonalDeck Windows Desktop Agent.
/// Validated at startup via <see cref="OptionsBuilder{TOptions}.ValidateOnStart"/>.
/// </summary>
public sealed class DesktopAgentOptions
{
    public const string SectionName = "PersonalDeck";

    [Range(1024, 65535)]
    public int Port { get; set; } = DeckProtocolConstants.DefaultPort;

    public string HostId { get; set; } = string.Empty;

    [Required]
    [MinLength(1)]
    public string HostName { get; set; } = Environment.MachineName;

    public string DataDirectory { get; set; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "PersonalDeck");

    [Range(8, 4096)]
    public int QueueCapacity { get; set; } = 128;

    [Range(500, 120_000)]
    public int ExecutionTimeoutMs { get; set; } = 15_000;

    [Range(1, 256)]
    public int MaxConcurrentConnections { get; set; } = 32;

    public bool BindAllInterfaces { get; set; } = true;
    public bool EnableTrayUi { get; set; } = true;
    public bool EnableLanDiscovery { get; set; } = true;
    public int DiscoveryBeaconPort { get; set; } = 5191;
    public bool EnableStartupRegistration { get; set; }
}
