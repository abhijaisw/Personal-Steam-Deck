using PersonalDeck.Core.Enums;
using PersonalDeck.Core.ValueObjects;

namespace PersonalDeck.Core.Tests;

public sealed class DomainValueObjectTests
{
    [Theory]
    [InlineData(0, 3)]
    [InlineData(13, 3)]
    [InlineData(3, 0)]
    [InlineData(3, 13)]
    public void GridLayout_InvalidDimensions_Throws(int rows, int cols)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new GridLayout(rows, cols));
    }

    [Fact]
    public void TransportEndpoint_DefaultPortIs5190_AndBuildsExpectedUris()
    {
        Assert.Equal(5190, TransportEndpoint.DefaultPort);

        var lan = new TransportEndpoint(TransportKind.LanWifi, "192.168.1.50", 5190, 1);
        var bt = new TransportEndpoint(TransportKind.Bluetooth, "laptop", 5190, 2, BluetoothAddress: "AA:BB:CC:DD:EE:FF");

        Assert.Equal("wss://192.168.1.50:5190/hubs/deck", lan.ToWebSocketUri());
        Assert.Equal("bt://AA:BB:CC:DD:EE:FF/hubs/deck", bt.ToWebSocketUri());
    }
}
