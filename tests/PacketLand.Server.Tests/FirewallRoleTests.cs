using PacketLand.Core.Messages;
using PacketLand.Core.Model;
using PacketLand.Server.Sim;
using Xunit;

namespace PacketLand.Server.Tests;

public class FirewallRoleTests{
    private static GameConfig Fast => new(CountdownSeconds: 1, RoundSeconds: 30);

    private static async Task<HarnessClient> RunningFirewallAsync(TestServer server){
        var clients = await server.JoinAllAsync();
        var firewall = clients[RoleType.Firewall];
        await firewall.WaitForRunningAsync();
        return firewall;
    }

    [Fact]
    public async Task Added_rule_appears_at_the_top_of_the_firewall_panel(){
        await using var server = new TestServer(Fast, runLoop: true);
        var fw = await RunningFirewallAsync(server);
        var rule = new FirewallRuleDto(0, Protocol.Tcp, null, "203.0.113.0/24", 443, true, FirewallAction.RateLimit, 20);

        await fw.SendIntentAsync(IntentActions.AddRule, new AddRuleIntent(rule));
        var envelope = await fw.ReceiveUntilAsync(e =>
            e.Type == MessageTypes.Snapshot
            && e.ReadPayload<SnapshotMessage>().Firewall!.Rules.Any(r => r.Action == FirewallAction.RateLimit));
        var panel = envelope.ReadPayload<SnapshotMessage>().Firewall!;

        Assert.Equal(3, panel.Rules.Count);
        Assert.Equal(3, panel.Rules[0].Id);
    }

    [Fact]
    public async Task Rate_limit_of_zero_is_rejected(){
        await using var server = new TestServer(Fast, runLoop: true);
        var fw = await RunningFirewallAsync(server);
        var rule = new FirewallRuleDto(0, Protocol.Tcp, null, null, 443, false, FirewallAction.RateLimit, 0);

        await fw.SendIntentAsync(IntentActions.AddRule, new AddRuleIntent(rule));
        var error = await fw.ReceiveTypeAsync(MessageTypes.Error);

        Assert.Equal(ErrorCodes.OutOfRange, error.ReadPayload<ErrorMessage>().Code);
    }

    [Fact]
    public async Task Malformed_address_is_rejected(){
        await using var server = new TestServer(Fast, runLoop: true);
        var fw = await RunningFirewallAsync(server);
        var rule = new FirewallRuleDto(0, Protocol.Tcp, "not-an-ip", null, 443, false, FirewallAction.Deny, 0);

        await fw.SendIntentAsync(IntentActions.AddRule, new AddRuleIntent(rule));
        var error = await fw.ReceiveTypeAsync(MessageTypes.Error);

        Assert.Equal(ErrorCodes.BadPayload, error.ReadPayload<ErrorMessage>().Code);
    }

    [Fact]
    public async Task Removing_an_unknown_rule_is_rejected(){
        await using var server = new TestServer(Fast, runLoop: true);
        var fw = await RunningFirewallAsync(server);

        await fw.SendIntentAsync(IntentActions.RemoveRule, new RemoveRuleIntent(99));
        var error = await fw.ReceiveTypeAsync(MessageTypes.Error);

        Assert.Equal(ErrorCodes.OutOfRange, error.ReadPayload<ErrorMessage>().Code);
    }

    [Fact]
    public async Task Default_policy_cannot_be_rate_limit(){
        await using var server = new TestServer(Fast, runLoop: true);
        var fw = await RunningFirewallAsync(server);

        await fw.SendIntentAsync(IntentActions.SetDefault, new SetDefaultIntent(FirewallAction.RateLimit));
        var error = await fw.ReceiveTypeAsync(MessageTypes.Error);

        Assert.Equal(ErrorCodes.OutOfRange, error.ReadPayload<ErrorMessage>().Code);
    }
}