using PacketLand.Core.Messages;
using PacketLand.Core.Model;
using PacketLand.Server.Sim;
using Xunit;

namespace PacketLand.Server.Tests;

public class EndToEndTests{
    [Fact]
    public async Task Client_request_succeeds_through_the_real_server(){
        await using var server = new TestServer(new GameConfig(CountdownSeconds: 1, RoundSeconds: 30), runLoop: true);
        var clients = await server.JoinAllAsync();
        var client = clients[RoleType.Client];
        await client.WaitForRunningAsync();

        await client.SendIntentAsync(IntentActions.StartRequest, new StartRequestIntent(Addresses.Domain));
        var end = await client.ReceiveTypeAsync(MessageTypes.RoundEnd, TimeSpan.FromSeconds(15));

        var result = end.ReadPayload<RoundEndMessage>();
        Assert.True(result.Delivered);
    }
}