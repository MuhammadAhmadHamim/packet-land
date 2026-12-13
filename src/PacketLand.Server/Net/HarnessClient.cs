using System.Net;
using System.Net.Sockets;
using PacketLand.Core.Messages;
using PacketLand.Core.Model;
using PacketLand.Core.Net;

namespace PacketLand.Server.Tests;

public sealed class HarnessClient : IAsyncDisposable{
    private static readonly TimeSpan DefaultTimeout = TimeSpan.FromSeconds(5);

    private readonly TcpClient _client;
    private readonly NetworkStream _stream;
    private long _seq;

    private HarnessClient(TcpClient client){
        _client = client;
        _stream = client.GetStream();
    }

    public static async Task<HarnessClient> ConnectAsync(int port){
        var client = new TcpClient();
        await client.ConnectAsync(IPAddress.Loopback, port);
        client.NoDelay = true;
        return new HarnessClient(client);
    }

    public Task SendAsync(Envelope envelope) => Framing.WriteAsync(_stream, envelope.ToBytes());

    public Task SendRawAsync(byte[] payload) => Framing.WriteAsync(_stream, payload);

    public async Task<Envelope?> ReceiveAsync(TimeSpan? timeout = null){
        using var cts = new CancellationTokenSource(timeout ?? DefaultTimeout);
        var bytes = await Framing.ReadAsync(_stream, cts.Token);
        return bytes is null ? null : Envelope.FromBytes(bytes);
    }

    public async Task<Envelope> ReceiveUntilAsync(Func<Envelope, bool> match, TimeSpan? timeout = null){
        using var cts = new CancellationTokenSource(timeout ?? DefaultTimeout);
        while (true){
            var bytes = await Framing.ReadAsync(_stream, cts.Token)
                        ?? throw new IOException("Server closed the connection.");
            var envelope = Envelope.FromBytes(bytes);
            if (match(envelope)) return envelope;
        }
    }

    public Task<Envelope> ReceiveTypeAsync(string type, TimeSpan? timeout = null) =>
        ReceiveUntilAsync(e => e.Type == type, timeout);

    public async Task<Envelope> JoinAsync(string name, RoleType role){
        await SendAsync(Envelope.Create(MessageTypes.Join, NextSeq(), new JoinMessage(name, role)));
        return await ReceiveUntilAsync(e => e.Type is MessageTypes.Welcome or MessageTypes.Error);
    }

    public Task SendIntentAsync<T>(string action, T payload) =>
        SendAsync(Envelope.Create(MessageTypes.Intent, NextSeq(), payload, action));

    public Task SendIntentAsync(string action) =>
        SendAsync(Envelope.Empty(MessageTypes.Intent, NextSeq(), action));

    public ValueTask DisposeAsync(){
        _client.Dispose();
        return ValueTask.CompletedTask;
    }

    private long NextSeq() => Interlocked.Increment(ref _seq);

    public async Task SendBytesAsync(byte[] bytes){
        await _stream.WriteAsync(bytes);
        await _stream.FlushAsync();
    }
}