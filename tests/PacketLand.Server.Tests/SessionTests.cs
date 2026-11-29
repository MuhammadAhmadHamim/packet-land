using PacketLand.Core.Messages;
using PacketLand.Core.Model;
using Xunit;

namespace PacketLand.Server.Tests;

public class SessionTests{
    [Fact]
    public async Task Join_then_welcome(){
        await using var server = new TestServer();
        var client = await server.ConnectAsync();

        var reply = await client.JoinAsync("alice", RoleType.Router);

        Assert.Equal(MessageTypes.Welcome, reply.Type);
        var welcome = reply.ReadPayload<WelcomeMessage>();
        Assert.Equal(RoleType.Router, welcome.Role);
        Assert.Equal(100, welcome.TickMs);
        Assert.Equal(120, welcome.RoundSeconds);
    }

    [Fact]
    public async Task Role_taken_is_rejected(){
        await using var server = new TestServer();
        var first = await server.ConnectAsync();
        var second = await server.ConnectAsync();
        await first.JoinAsync("alice", RoleType.Firewall);

        var reply = await second.JoinAsync("bob", RoleType.Firewall);

        Assert.Equal(MessageTypes.Error, reply.Type);
        Assert.Equal(ErrorCodes.RoleTaken, reply.ReadPayload<ErrorMessage>().Code);
    }

    [Fact]
    public async Task Intent_before_join_is_rejected(){
        await using var server = new TestServer();
        var client = await server.ConnectAsync();

        await client.SendIntentAsync(IntentActions.Retry);
        var error = await client.ReceiveTypeAsync(MessageTypes.Error);

        Assert.Equal(ErrorCodes.NotJoined, error.ReadPayload<ErrorMessage>().Code);
    }

    [Fact]
    public async Task Ping_gets_pong_with_same_seq(){
        await using var server = new TestServer();
        var client = await server.ConnectAsync();

        await client.SendAsync(Envelope.Empty(MessageTypes.Ping, 9));
        var pong = await client.ReceiveTypeAsync(MessageTypes.Pong);

        Assert.Equal(9, pong.Seq);
    }

    [Fact]
    public async Task Malformed_json_closes_the_connection(){
        await using var server = new TestServer();
        var client = await server.ConnectAsync();

        await client.SendRawAsync("not json"u8.ToArray());

        Envelope? reply;
        try { reply = await client.ReceiveAsync(); }
        catch (IOException) { reply = null; }
        Assert.Null(reply);
    }
}