using PacketLand.Core.Messages;
using PacketLand.Core.Model;
using PacketLand.Server.Roles;
using PacketLand.Server.Sim;
using Xunit;

namespace PacketLand.Server.Tests;

public class DnsFlowTests{
    [Fact]
    public void Dns_query_is_answered_and_client_moves_to_handshaking(){
        var h = new WorldHarness();

        Assert.Null(h.Client.TryStart(Addresses.Domain, h.World));
        Assert.Equal(RequestStatus.ResolvingDns, h.Client.Status);

        h.Run(9);

        Assert.Equal(RequestStatus.Handshaking, h.Client.Status);
        Assert.Equal(1, h.World.GetRole<DnsServerRole>().Resolver.QueriesServed);
    }

    [Fact]
    public void Validation_delays_the_dns_answer(){
        var h = new WorldHarness();
        h.World.GetRole<DnsServerRole>().Resolver.ValidationEnabled = true;
        h.Client.TryStart(Addresses.Domain, h.World);

        h.Run(9);
        Assert.Equal(RequestStatus.ResolvingDns, h.Client.Status);

        h.Run(5);
        Assert.Equal(RequestStatus.Handshaking, h.Client.Status);
    }

    [Fact]
    public async Task Validation_toggle_shows_up_in_the_dns_panel(){
        await using var server = new TestServer(new GameConfig(CountdownSeconds: 1, RoundSeconds: 30), runLoop: true);
        var clients = await server.JoinAllAsync();
        var dns = clients[RoleType.Dns];
        await dns.WaitForRunningAsync();

        await dns.SendIntentAsync(IntentActions.SetValidation, new SetValidationIntent(true));

        var envelope = await dns.ReceiveUntilAsync(e =>
            e.Type == MessageTypes.Snapshot && e.ReadPayload<SnapshotMessage>().Dns!.ValidationEnabled);

        Assert.True(envelope.ReadPayload<SnapshotMessage>().Dns!.ValidationEnabled);
    }
}