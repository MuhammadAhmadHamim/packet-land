using PacketLand.Core.Messages;
using PacketLand.Core.Model;
using PacketLand.Server.Sim;
using Xunit;

namespace PacketLand.Server.Tests;

public class FullGameTests{
    [Fact]
    public async Task Allowlist_defence_wins_a_flooded_round_over_real_sockets(){
        await using var server = new TestServer(new GameConfig(CountdownSeconds: 1, RoundSeconds: 40), runLoop: true);
        var clients = await server.JoinAllAsync();
        var firewall = clients[RoleType.Firewall];
        await firewall.WaitForRunningAsync();

        await firewall.SendIntentAsync(IntentActions.AddRule, new AddRuleIntent(
            new FirewallRuleDto(0, Protocol.Tcp, null, "203.0.113.0/24", 443, true, FirewallAction.Deny, 0)));
        await firewall.SendIntentAsync(IntentActions.AddRule, new AddRuleIntent(
            new FirewallRuleDto(0, Protocol.Tcp, "10.0.0.0/24", "203.0.113.0/24", 443, true, FirewallAction.Allow, 0)));
        await firewall.ReceiveUntilAsync(e =>
            e.Type == MessageTypes.Snapshot && e.ReadPayload<SnapshotMessage>().Firewall!.Rules.Count == 4);

        await clients[RoleType.Attacker].SendIntentAsync(IntentActions.SynFlood, new SynFloodIntent(300, false));
        await clients[RoleType.Client].SendIntentAsync(IntentActions.StartRequest, new StartRequestIntent(Addresses.Domain));

        var end = await clients[RoleType.Client].ReceiveTypeAsync(MessageTypes.RoundEnd, TimeSpan.FromSeconds(20));
        var result = end.ReadPayload<RoundEndMessage>();

        Assert.True(result.Delivered);
        Assert.True(result.Final.Defenders >= 800, $"defenders scored {result.Final.Defenders}");
        Assert.Contains(result.Trace, l => l.StartsWith("RESULT:"));
    }

    [Fact]
    public async Task Alerts_reach_the_defenders_during_a_flood(){
        await using var server = new TestServer(new GameConfig(CountdownSeconds: 1, RoundSeconds: 40), runLoop: true);
        var clients = await server.JoinAllAsync();
        await clients[RoleType.Firewall].WaitForRunningAsync();

        await clients[RoleType.Attacker].SendIntentAsync(IntentActions.SynFlood, new SynFloodIntent(300, false));
        var alert = await clients[RoleType.Firewall].ReceiveTypeAsync(MessageTypes.Alert, TimeSpan.FromSeconds(10));

        Assert.Equal(AlertKinds.SynFlood, alert.ReadPayload<AlertMessage>().Kind);
    }
}