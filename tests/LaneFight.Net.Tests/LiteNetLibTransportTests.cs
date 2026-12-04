using System;
using System.Threading;
using LaneFight.Net.Messages;
using LaneFight.Net.Transport;

namespace LaneFight.Net.Tests;

public class LiteNetLibTransportTests
{
    [Fact]
    public void ClientAndServerConnectAndExchangePacketsOverUdp()
    {
        using LiteNetLibTransport server = new LiteNetLibTransport();
        server.StartServer(0);
        int port = server.LocalPort;
        Assert.InRange(port, 1, 65535);

        bool serverSawClient = false;
        bool clientSawServer = false;
        PeerId serverSideClient = default;
        PeerId clientSideServer = default;
        server.PeerConnected += peer =>
        {
            serverSideClient = peer;
            serverSawClient = true;
        };
        server.PeerDisconnected += _ => serverSawClient = false;

        using LiteNetLibTransport client = new LiteNetLibTransport();
        client.PeerConnected += peer =>
        {
            clientSideServer = peer;
            clientSawServer = true;
        };
        client.Connect("127.0.0.1", port);

        DateTime deadline = DateTime.UtcNow.AddSeconds(5);
        while (DateTime.UtcNow < deadline && !(serverSawClient && clientSawServer))
        {
            server.Poll();
            client.Poll();
            Thread.Sleep(5);
        }

        Assert.True(clientSawServer, "client did not complete the handshake");
        Assert.True(serverSawClient, "server did not see the client");

        byte[] buffer = new byte[MessageCodec.HelloSize];
        int length = MessageCodec.WriteHello(buffer);
        client.Send(clientSideServer, buffer, 0, length, DeliveryMode.Reliable);

        PeerId from = default;
        byte[]? payload = null;
        int payloadLength = 0;
        deadline = DateTime.UtcNow.AddSeconds(5);
        while (DateTime.UtcNow < deadline && payload == null)
        {
            server.Poll();
            client.Poll();
            if (server.TryReceive(out PeerId peer, out byte[] received, out int receivedLength))
            {
                from = peer;
                payload = received;
                payloadLength = receivedLength;
            }

            Thread.Sleep(5);
        }

        Assert.NotNull(payload);
        Assert.Equal(serverSideClient, from);
        Assert.True(MessageCodec.TryReadHello(payload!, 0, payloadLength, out HelloMessage hello));
        Assert.Equal(Protocol.Version, hello.ProtocolVersion);
    }
}
