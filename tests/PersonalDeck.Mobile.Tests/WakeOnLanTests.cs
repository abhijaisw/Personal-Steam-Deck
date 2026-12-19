using PersonalDeck.Mobile.Services.Connectivity;

namespace PersonalDeck.Mobile.Tests;

public sealed class WakeOnLanTests
{
    [Theory]
    [InlineData("5C:80:B6:48:B7:05")]
    [InlineData("5c-80-b6-48-b7-05")]
    public void MagicPacket_IsSixFFsThenTheMacSixteenTimes(string mac)
    {
        var packet = WakeOnLan.BuildMagicPacket(mac);

        Assert.Equal(102, packet.Length);
        Assert.All(packet[..6], b => Assert.Equal(0xFF, b));
        byte[] expected = [0x5C, 0x80, 0xB6, 0x48, 0xB7, 0x05];
        for (int i = 0; i < 16; i++)
            Assert.Equal(expected, packet[(6 + (i * 6))..(12 + (i * 6))]);
    }

    [Theory]
    [InlineData("")]
    [InlineData("5C:80:B6:48:B7")]
    [InlineData("ZZ:80:B6:48:B7:05")]
    public void MagicPacket_RejectsAnythingThatIsNotAMac(string mac)
    {
        Assert.ThrowsAny<FormatException>(() => WakeOnLan.BuildMagicPacket(mac));
    }
}
