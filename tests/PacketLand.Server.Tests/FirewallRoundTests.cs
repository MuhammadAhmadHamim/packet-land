using PacketLand.Core.Messages;
using PacketLand.Core.Model;
using PacketLand.Server.Roles;
using Xunit;

namespace PacketLand.Server.Tests;

public class FirewallRoundTests{
    private static readonly int AttemptTicks = ClientRole.AttemptTimeoutSeconds * 10;

    [Fact]
    public void Baseline_firewall_lets_the_round_succeed(){
        var h = new WorldHarness();
        h.Client.TryStart(Addresses.Domain, h.World);

        Assert.True(h.RunUntil(() => h.World.Outcome is not null, 200));

        Assert.True(h.World.Outcome!.Delivered);
    }

    [Fact]
    public void Default_deny_without_the_baseline_rules_breaks_the_request(){
        var h = new WorldHarness();
        var fw = h.World.GetRole<FirewallRole>().Engine;
        fw.RemoveRule(1);
        fw.RemoveRule(2);
        h.Client.TryStart(Addresses.Domain, h.World);

        h.Run(AttemptTicks);

        Assert.Equal(RequestStatus.Failed, h.Client.Status);
        Assert.Contains(h.World.DrainEvents(), e => e.Text.Contains("denied"));
    }

    [Fact]
    public void Removing_only_the_return_rule_breaks_the_handshake(){
        var h = new WorldHarness();
        h.World.GetRole<FirewallRole>().Engine.RemoveRule(2);
        h.Client.TryStart(Addresses.Domain, h.World);

        h.Run(AttemptTicks);

        Assert.Equal(RequestStatus.Failed, h.Client.Status);
        Assert.Contains(h.World.DrainEvents(), e => e.Text.Contains("SynAck"));
    }

    [Fact]
    public void Default_allow_lets_traffic_through_even_with_no_rules(){
        var h = new WorldHarness();
        var fw = h.World.GetRole<FirewallRole>().Engine;
        fw.RemoveRule(1);
        fw.RemoveRule(2);
        fw.DefaultAction = FirewallAction.Allow;
        h.Client.TryStart(Addresses.Domain, h.World);

        Assert.True(h.RunUntil(() => h.World.Outcome is not null, 200));

        Assert.True(h.World.Outcome!.Delivered);
    }
}