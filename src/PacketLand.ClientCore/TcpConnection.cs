using System.Net.Sockets;
using PacketLand.Core.Messages;
using PacketLand.Core.Net;

namespace PacketLand.ClientCore;

public sealed class TcpConnection : IServerConnection {
    private readonly string _host;
    private readonly int _port;
    private TcpClient? _client;
    private NetworkStream? _stream;

    public TcpConnection(string host, int port) {
        _host = host;
        _port = port;
    }

    public async Task ConnectAsync(CancellationToken ct) {
        _client = new TcpClient { NoDelay = true };
        await _client.ConnectAsync(_host, _port, ct);
        _stream = _client.GetStream();
    }

    public async Task SendAsync(Envelope envelope, CancellationToken ct) {
        if (_stream is null) throw new InvalidOperationException("Not connected.");
        await Framing.WriteAsync(_stream, envelope.ToBytes(), ct);
    }

    public async Task<Envelope?> ReceiveAsync(CancellationToken ct) {
        if (_stream is null) throw new InvalidOperationException("Not connected.");
        var bytes = await Framing.ReadAsync(_stream, ct);
        return bytes is null ? null : Envelope.FromBytes(bytes);
    }

    public ValueTask DisposeAsync() {
        _stream?.Dispose();
        _client?.Dispose();
        return ValueTask.CompletedTask;
    }
}