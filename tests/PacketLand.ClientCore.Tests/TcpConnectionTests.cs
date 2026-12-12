using System.Net;
using System.Net.Sockets;
using PacketLand.ClientCore;
using PacketLand.Core.Messages;
using PacketLand.Core.Net;
using Xunit;

public class TcpConnectionTests {
    [Fact]
    public async Task Sends_and_receives_over_loopback() {
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        int port = ((IPEndPoint)listener.LocalEndpoint).Port;

        var serverTask = Task.Run(async () => {
            var serverClient = await listener.AcceptTcpClientAsync();
            var stream = serverClient.GetStream();
            var bytes = await Framing.ReadAsync(stream);
            await Framing.WriteAsync(stream, bytes!);
            serverClient.Close();
        });

        await using var conn = new TcpConnection("127.0.0.1", port);
        await conn.ConnectAsync(default);

        await conn.SendAsync(Envelope.Empty(MessageTypes.Ping, 7), default);
        var received = await conn.ReceiveAsync(default);

        Assert.NotNull(received);
        Assert.Equal(MessageTypes.Ping, received!.Type);
        Assert.Equal(7, received.Seq);

        listener.Stop();
        await serverTask;
    }

    [Fact]
    public async Task Receive_returns_null_when_server_closes() {
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        int port = ((IPEndPoint)listener.LocalEndpoint).Port;

        var serverTask = Task.Run(async () => {
            var serverClient = await listener.AcceptTcpClientAsync();
            serverClient.Close();
        });

        await using var conn = new TcpConnection("127.0.0.1", port);
        await conn.ConnectAsync(default);

        var received = await conn.ReceiveAsync(default);

        Assert.Null(received);

        listener.Stop();
        await serverTask;
    }

    [Fact]
    public async Task Connect_fails_when_nothing_listening() {
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        int port = ((IPEndPoint)listener.LocalEndpoint).Port;
        listener.Stop();

        await using var conn = new TcpConnection("127.0.0.1", port);

        await Assert.ThrowsAnyAsync<SocketException>(() => conn.ConnectAsync(default));
    }
}