using System.Globalization;
using System.Net;
using System.Net.Sockets;

namespace PersonalDeck.Mobile.Services.Connectivity;

/// <summary>
/// Wake-on-LAN "magic packets": 6 bytes of 0xFF, then the target's MAC address 16 times, sent as a UDP broadcast.
/// The laptop must have Wake-on-LAN turned on in its BIOS/network driver, and is usually only reachable this way over
/// a wired connection on the same network.
/// </summary>
public static class WakeOnLan
{
    private static readonly int[] Ports = [9, 7];

    public static byte[] BuildMagicPacket(string macAddress)
    {
        var mac = ParseMac(macAddress);
        var packet = new byte[6 + (16 * 6)];
        Array.Fill(packet, (byte)0xFF, 0, 6);
        for (int i = 0; i < 16; i++)
            mac.CopyTo(packet, 6 + (i * 6));
        return packet;
    }

    /// <summary>Broadcasts a packet for every MAC to the whole network and to each known laptop address's /24 subnet.</summary>
    public static async Task SendAsync(IEnumerable<string> macAddresses, IEnumerable<string> knownHostAddresses)
    {
        var targets = new List<IPAddress> { IPAddress.Broadcast };
        foreach (var address in knownHostAddresses)
        {
            if (IPAddress.TryParse(address, out var ip) && ip.AddressFamily == AddressFamily.InterNetwork && !IPAddress.IsLoopback(ip))
            {
                // shortcut: assumes a /24 network; on others (e.g. a /28 hotspot) the 255.255.255.255 broadcast above still reaches it.
                var bytes = ip.GetAddressBytes();
                bytes[3] = 255;
                targets.Add(new IPAddress(bytes));
            }
        }

        using var udp = new UdpClient { EnableBroadcast = true };
        foreach (var mac in macAddresses)
        {
            var packet = BuildMagicPacket(mac);
            foreach (var target in targets.Distinct())
            {
                foreach (var port in Ports)
                    await udp.SendAsync(packet, new IPEndPoint(target, port)).ConfigureAwait(false);
            }
        }
    }

    private static byte[] ParseMac(string macAddress)
    {
        var hex = (macAddress ?? string.Empty).Replace(":", "", StringComparison.Ordinal).Replace("-", "", StringComparison.Ordinal);
        if (hex.Length != 12)
            throw new FormatException($"'{macAddress}' is not a MAC address.");
        return [.. Enumerable.Range(0, 6).Select(i => byte.Parse(hex.AsSpan(i * 2, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture))];
    }
}
