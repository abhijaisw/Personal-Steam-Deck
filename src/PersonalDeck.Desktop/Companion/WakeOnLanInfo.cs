using System.Net.NetworkInformation;

namespace PersonalDeck.Desktop.Companion;

/// <summary>Hardware addresses a Wake-on-LAN packet can target: real Ethernet and Wi-Fi cards, not VPN or virtual ones.</summary>
public static class WakeOnLanInfo
{
    public static string[] GetMacAddresses() =>
        NetworkInterface.GetAllNetworkInterfaces()
            .Where(n => n.NetworkInterfaceType is NetworkInterfaceType.Ethernet or NetworkInterfaceType.Wireless80211 or NetworkInterfaceType.GigabitEthernet)
            .Where(n => !LooksVirtual(n.Description))
            .OrderBy(n => n.NetworkInterfaceType == NetworkInterfaceType.Wireless80211) // wired first: it is far more likely to wake
            .Select(n => n.GetPhysicalAddress().GetAddressBytes())
            .Where(bytes => bytes.Length == 6 && bytes.Any(b => b != 0))
            .Select(bytes => string.Join(':', bytes.Select(b => b.ToString("X2", System.Globalization.CultureInfo.InvariantCulture))))
            .Distinct()
            .ToArray();

    private static readonly string[] VirtualWords =
        ["virtual", "hyper-v", "vmware", "virtualbox", "tap-", "wireguard", "tailscale", "bluetooth", "loopback", "wan miniport"];

    private static bool LooksVirtual(string description) =>
        VirtualWords.Any(word => description.Contains(word, StringComparison.OrdinalIgnoreCase));
}
