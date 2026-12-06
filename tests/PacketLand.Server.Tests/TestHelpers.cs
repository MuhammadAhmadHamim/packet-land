using PacketLand.Core.Messages;

namespace PacketLand.Server.Tests;

internal static class TestHelpers{
    public static Task<Envelope> WaitForRunningAsync(this HarnessClient client) =>
        client.ReceiveUntilAsync(e =>
            e.Type == MessageTypes.Snapshot
            && e.ReadPayload<SnapshotMessage>().Round.Phase == RoundPhase.Running);
}