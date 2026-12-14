using System.Net;

namespace SiBMic.Core.Networking;

public readonly record struct ReceiverStatistics(
    long PacketsReceived,
    long BytesReceived,
    long MalformedPackets,
    long ForeignPackets,
    DateTime LastPacketUtc,
    string? LastEndpoint)
{
    public static ReceiverStatistics Empty => new(0, 0, 0, 0, default, null);
}
