using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Options;
using PersonalDeck.Desktop.Configuration;
using PersonalDeck.Desktop.Security;

namespace PersonalDeck.Desktop.Discovery;

public sealed partial class LanDiscoveryBeaconService : BackgroundService
{
    private const string ProbeMessage = "PERSONALDECK_DISCOVER_V1";

    private readonly IOptions<DesktopAgentOptions> _options;
    private readonly HostIdentityAndCertProvider _identity;
    private readonly ILogger<LanDiscoveryBeaconService> _logger;

    public LanDiscoveryBeaconService(
        IOptions<DesktopAgentOptions> options,
        HostIdentityAndCertProvider identity,
        ILogger<LanDiscoveryBeaconService> logger)
    {
        _options = options;
        _identity = identity;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!_options.Value.EnableLanDiscovery)
            return;

        UdpClient? udp = null;
        try
        {
            udp = new UdpClient(new IPEndPoint(IPAddress.Any, _options.Value.DiscoveryBeaconPort));
            LogBeaconStarted(_logger, _options.Value.DiscoveryBeaconPort);

            while (!stoppingToken.IsCancellationRequested)
            {
                try
                {
                    var result = await udp.ReceiveAsync(stoppingToken).ConfigureAwait(false);
                    var text = Encoding.UTF8.GetString(result.Buffer);
                    if (!string.Equals(text, ProbeMessage, StringComparison.Ordinal))
                        continue;

                    var responseJson = JsonSerializer.Serialize(new DiscoveryResponse(
                        _identity.HostId,
                        _options.Value.HostName,
                        _options.Value.Port,
                        _identity.CertFingerprintSha256), DiscoveryJsonContext.Default.DiscoveryResponse);

                    var bytes = Encoding.UTF8.GetBytes(responseJson);
                    await udp.SendAsync(bytes, bytes.Length, result.RemoteEndPoint).ConfigureAwait(false);
                }
                catch (SocketException ex) when (ex.SocketErrorCode == SocketError.ConnectionReset)
                {
                    // Windows surfaces ICMP "port unreachable" from an earlier reply (the phone closed its
                    // socket) as a reset on the next receive. It concerns that one client only: keep listening.
                }
            }
        }
        catch (OperationCanceledException)
        {
            // Graceful shutdown
        }
        catch (Exception ex)
        {
            LogBeaconError(_logger, ex);
        }
        finally
        {
            udp?.Dispose();
        }
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "LAN discovery beacon listening on UDP port {Port}")]
    private static partial void LogBeaconStarted(ILogger logger, int port);

    [LoggerMessage(Level = LogLevel.Warning, Message = "LAN discovery beacon stopped due to error")]
    private static partial void LogBeaconError(ILogger logger, Exception ex);
}

internal sealed record DiscoveryResponse(
    string HostId,
    string HostName,
    int Port,
    string CertFingerprintSha256);

[System.Text.Json.Serialization.JsonSerializable(typeof(DiscoveryResponse))]
internal sealed partial class DiscoveryJsonContext : System.Text.Json.Serialization.JsonSerializerContext;
