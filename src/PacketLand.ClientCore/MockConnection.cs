using PacketLand.Core.Messages;

namespace PacketLand.ClientCore;

public sealed class MockConnection : IServerConnection {
    private readonly Queue<Envelope> _inbox;

    public List<Envelope> Sent { get; } = new();

    public MockConnection(IEnumerable<Envelope> scripted) {
        _inbox = new Queue<Envelope>(scripted);
    }

    public Task ConnectAsync(CancellationToken ct) => Task.CompletedTask;

    public Task SendAsync(Envelope envelope, CancellationToken ct) {
        Sent.Add(envelope);
        return Task.CompletedTask;
    }

    public async Task<Envelope?> ReceiveAsync(CancellationToken ct) {
        await Task.Delay(100, ct);
        return _inbox.Count > 0 ? _inbox.Dequeue() : null;
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;
}