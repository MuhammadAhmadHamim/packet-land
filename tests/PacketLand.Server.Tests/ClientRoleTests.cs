using PacketLand.Core.Messages;
using PacketLand.Core.Model;
using PacketLand.Server.Sim;
using Xunit;

namespace PacketLand.Server.Tests;

public class ClientRoleTests{
    private static GameConfig Fast => new(CountdownSeconds: 1, RoundSeconds: 30);

    [Fact]
    public async Task Wrong_domain_is_rejected(){
        await using var server = new TestServer(Fast, runLoop: true);
        var clients = await server.JoinAllAsync();
        var client = clients[RoleType.Client];
        await client.WaitForRunningAsync();

        await client.SendIntentAsync(IntentActions.StartRequest, new StartRequestIntent("evil.example"));
        var error = await client.ReceiveTypeAsync(MessageTypes.Error);

        Assert.Equal(ErrorCodes.OutOfRange, error.ReadPayload<ErrorMessage>().Code);
    }

    [Fact]
    public async Task Retry_without_a_failed_attempt_is_rejected(){
        await using var server = new TestServer(Fast, runLoop: true);
        var clients = await server.JoinAllAsync();
        var client = clients[RoleType.Client];
        await client.WaitForRunningAsync();

        await client.SendIntentAsync(IntentActions.Retry);
        var error = await client.ReceiveTypeAsync(MessageTypes.Error);

        Assert.Equal(ErrorCodes.OutOfRange, error.ReadPayload<ErrorMessage>().Code);
    }
}