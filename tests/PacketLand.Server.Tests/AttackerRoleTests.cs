using PacketLand.Core.Messages;
using PacketLand.Core.Model;
using Xunit;

namespace PacketLand.Server.Tests;

public class AttackerRoleTests{
    [Fact]
    public void Flood_sends_rate_times_time_syn_packets(){
        var h = new WorldHarness();
        Assert.Empty(h.Send(RoleType.Attacker, IntentActions.SynFlood, new SynFloodIntent(100, false)));

        h.Run(50);

        Assert.InRange(h.World.Stats.AttackSynsSent, 490, 510);
    }

    [Fact]
    public void Flood_cooldown_is_enforced_by_the_server(){
        var h = new WorldHarness();
        Assert.Empty(h.Send(RoleType.Attacker, IntentActions.SynFlood, new SynFloodIntent(50, false)));

        var again = h.Send(RoleType.Attacker, IntentActions.SynFlood, new SynFloodIntent(50, false));

        Assert.Equal(ErrorCodes.OnCooldown, Assert.Single(again).Code);
    }

    [Fact]
    public void Invalid_command_does_not_start_a_cooldown(){
        var h = new WorldHarness();

        var bad = h.Send(RoleType.Attacker, IntentActions.SynFlood, new SynFloodIntent(501, false));
        var good = h.Send(RoleType.Attacker, IntentActions.SynFlood, new SynFloodIntent(50, false));

        Assert.Equal(ErrorCodes.OutOfRange, Assert.Single(bad).Code);
        Assert.Empty(good);
    }

    [Fact]
    public void Other_roles_cannot_attack(){
        var h = new WorldHarness();

        var errors = h.Send(RoleType.Router, IntentActions.SynFlood, new SynFloodIntent(10, false));

        Assert.Equal(ErrorCodes.NotYourAction, Assert.Single(errors).Code);
    }

    [Fact]
    public void Poison_rejects_other_domains_and_bad_addresses(){
        var h = new WorldHarness();

        var domain = h.Send(RoleType.Attacker, IntentActions.PoisonDns, new PoisonDnsIntent("bank.example", Addresses.AttackerIp));
        var ip = h.Send(RoleType.Attacker, IntentActions.PoisonDns, new PoisonDnsIntent(Addresses.Domain, "not-an-ip"));

        Assert.Equal(ErrorCodes.OutOfRange, Assert.Single(domain).Code);
        Assert.Equal(ErrorCodes.BadPayload, Assert.Single(ip).Code);
    }

    [Fact]
    public void Degraded_link_loses_packets_alerts_the_defenders_and_recovers(){
        var h = new WorldHarness();
        Assert.Empty(h.Send(RoleType.Attacker, IntentActions.DegradeLink, new DegradeLinkIntent(LinkIds.L2)));
        Assert.True(h.Topology.TryGetLink(LinkIds.L2, out var l2));

        Assert.Equal(40, l2.LossPercent);
        Assert.Equal(8, l2.LatencyTicks);

        h.Run(15);
        Assert.Contains(h.World.DrainAlerts(), a => a.Kind == AlertKinds.LinkDegraded && a.Text.Contains("L2"));

        h.Run(75);
        Assert.Equal(0, l2.LossPercent);
        Assert.Equal(2, l2.LatencyTicks);
    }

    [Fact]
    public void Attacker_panel_shows_cooldowns_and_server_load(){
        var h = new WorldHarness();
        h.Send(RoleType.Attacker, IntentActions.SynFlood, new SynFloodIntent(300, false));
        h.Run(30);

        var panel = h.World.PanelFor(RoleType.Attacker).Attacker!;

        Assert.True(panel.Cooldowns.Single(c => c.Action == IntentActions.SynFlood).SecondsLeft >= 25);
        Assert.Equal(0, panel.Cooldowns.Single(c => c.Action == IntentActions.PoisonDns).SecondsLeft);
        Assert.True(panel.ServerLoadPercent > 50);
    }
}