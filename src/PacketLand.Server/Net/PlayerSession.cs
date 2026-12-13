using System.Net.Sockets;
using System.Text.Json;
using System.Threading.Channels;
using PacketLand.Core.Messages;
using PacketLand.Core.Model;
using PacketLand.Core.Net;

namespace PacketLand.Server.Net;

public sealed class PlayerSession{
    private static readonly TimeSpan IdleTimeout = TimeSpan.FromSeconds(15);

    private readonly TcpClient? _client;
    private readonly NetworkStream? _stream;
    private readonly Channel<Envelope> _outbound = Channel.CreateBounded<Envelope>(
        new BoundedChannelOptions(256){
            FullMode = BoundedChannelFullMode.DropOldest,
            SingleReader = true,
        });

    public PlayerSession(string playerId, TcpClient client){
        PlayerId = playerId;
        _client = client;
        _stream = client.GetStream();
    }

    public PlayerSession(string playerId) => PlayerId = playerId;

    public string PlayerId { get; }
    public string Name { get; set; } = "";
    public RoleType? Role { get; set; }

    public bool Send(Envelope envelope) => _outbound.Writer.TryWrite(envelope);

    public void SendError(string code, string text, long? refSeq = null) =>
        Send(Envelope.Create(MessageTypes.Error, 0, new ErrorMessage(code, text, refSeq)));

    public List<Envelope> DrainOutbound(){
        var list = new List<Envelope>();
        while (_outbound.Reader.TryRead(out var envelope))
            list.Add(envelope);
        return list;
    }

    public async Task RunAsync(ISessionHandler handler, CancellationToken ct){
        var stream = _stream ?? throw new InvalidOperationException("This session has no socket.");

        using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        var writer = WriteLoopAsync(stream, cts.Token);
        try{
            await ReadLoopAsync(stream, handler, cts.Token);
        }
        catch (Exception ex) when (ex is IOException or SocketException or InvalidDataException
                                       or JsonException or OperationCanceledException
                                       or ObjectDisposedException){
            // The peer vanished or broke the protocol: fall through to cleanup.
        }
        finally{
            _outbound.Writer.TryComplete();
            await Task.WhenAny(writer, Task.Delay(500, CancellationToken.None));
            cts.Cancel();
            _client?.Dispose();
            handler.OnDisconnected(this);
        }
    }

    private async Task ReadLoopAsync(NetworkStream stream, ISessionHandler handler, CancellationToken ct){
        while (!ct.IsCancellationRequested){
            using var idle = CancellationTokenSource.CreateLinkedTokenSource(ct);
            idle.CancelAfter(IdleTimeout);

            byte[]? bytes;
            try{
                bytes = await Framing.ReadAsync(stream, idle.Token);
            }
            catch (OperationCanceledException) when (!ct.IsCancellationRequested){
                return; // nothing at all (not even a PING) for 15 seconds
            }

            if (bytes is null) return;

            var envelope = Envelope.FromBytes(bytes);
            if (envelope.V != Envelope.CurrentVersion){
                SendError(ErrorCodes.BadPayload, "Unsupported protocol version.", envelope.Seq);
                return;
            }

            handler.OnEnvelope(this, envelope);
        }
    }

    private async Task WriteLoopAsync(NetworkStream stream, CancellationToken ct){
        try{
            await foreach (var envelope in _outbound.Reader.ReadAllAsync(ct))
                await Framing.WriteAsync(stream, envelope.ToBytes(), ct);
        }
        catch (Exception ex) when (ex is IOException or SocketException
                                       or OperationCanceledException or ObjectDisposedException){
        }
    }
}