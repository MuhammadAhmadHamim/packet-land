using PacketLand.Core.Messages;

namespace PacketLand.ClientCore;

public interface IServerConnection : IAsyncDisposable {
    Task ConnectAsync(CancellationToken ct);
    Task SendAsync(Envelope envelope, CancellationToken ct);
    Task<Envelope?> ReceiveAsync(CancellationToken ct);
}