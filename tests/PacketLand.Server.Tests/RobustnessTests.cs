using PacketLand.Core.Messages;
using PacketLand.Core.Model;
using PacketLand.Server.Sim;
using Xunit;

namespace PacketLand.Server.Tests;

public class RobustnessTests{
    private static GameConfig Fast => new(CountdownSeconds: 1, RoundSeconds: 30);

    [Fact]
    public async Task Wrong_protocol_version_is_rejected(){
        await using var server = new TestServer();
        var client = await server.ConnectAsync();

        await client.SendAsync(new Envelope(2, MessageTypes.Ping, 1, null, null));
        var error = await client.ReceiveTypeAsync(MessageTypes.Error);

        Assert.Equal(ErrorCodes.BadPayload, error.ReadPayload<ErrorMessage>().Code);
    }

    [Fact]
    public async Task Unknown_message_type_is_rejected(){
        await using var server = new TestServer();
        var client = await server.ConnectAsync();

        await client.SendAsync(Envelope.Empty("EXPLODE", 3));
        var error = await client.ReceiveTypeAsync(MessageTypes.Error);

        Assert.Equal(ErrorCodes.BadPayload, error.ReadPayload<ErrorMessage>().Code);
    }

    [Fact]
    public async Task Oversized_frame_closes_the_connection(){
        await using var server = new TestServer();
        var client = await server.ConnectAsync();

        await client.SendBytesAsync(new byte[] { 0x7F, 0xFF, 0xFF, 0xFF });

        Envelope? reply;
        try { reply = await client.ReceiveAsync(); }
        catch (IOException) { reply = null; }
        Assert.Null(reply);
    }

    [Fact]
    public async Task Server_survives_a_garbage_client(){
        await using var server = new TestServer();
        var bad = await server.ConnectAsync();
        await bad.SendRawAsync("garbage"u8.ToArray());

        var good = await server.ConnectAsync();
        var reply = await good.JoinAsync("ok", RoleType.Client);

        Assert.Equal(MessageTypes.Welcome, reply.Type);
    }

    [Fact]
    public async Task Intent_with_a_missing_payload_gets_bad_payload_and_the_game_keeps_running(){
        await using var server = new TestServer(Fast, runLoop: true);
        var clients = await server.JoinAllAsync();
        var router = clients[RoleType.Router];
        await router.WaitForRunningAsync();

        await router.SendAsync(Envelope.Empty(MessageTypes.Intent, 5, IntentActions.SetLinkCost));
        var error = await router.ReceiveTypeAsync(MessageTypes.Error);
        var snapshot = await router.ReceiveTypeAsync(MessageTypes.Snapshot);

        Assert.Equal(ErrorCodes.BadPayload, error.ReadPayload<ErrorMessage>().Code);
        Assert.NotNull(snapshot.ReadPayload<SnapshotMessage>().Router);
    }

    [Fact]
    public async Task Disconnect_mid_round_does_not_crash_and_frees_the_role(){
        await using var server = new TestServer(Fast, runLoop: true);
        var clients = await server.JoinAllAsync();
        await clients[RoleType.Router].WaitForRunningAsync();

        await clients[RoleType.Firewall].DisposeAsync();

        var stillAlive = await clients[RoleType.Client].ReceiveTypeAsync(MessageTypes.Snapshot);
        Assert.NotNull(stillAlive);

        HarnessClient? replacement = null;
        for (var i = 0; i < 50 && replacement is null; i++){
            var candidate = await server.ConnectAsync();
            var reply = await candidate.JoinAsync("again", RoleType.Firewall);
            if (reply.Type == MessageTypes.Welcome) replacement = candidate;
            else await Task.Delay(100);
        }

        Assert.NotNull(replacement);
    }
}