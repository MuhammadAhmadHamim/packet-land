using PacketLand.Core.Messages;
using PacketLand.Core.Model;
using PacketLand.Server.Roles;
using PacketLand.Server.Sim;
using Xunit;

namespace PacketLand.Server.Tests;

public class SnapshotPanelTests{
    private static SnapshotMessage Snapshot(WorldHarness h, RoleType role) =>
        SnapshotBuilder.Build(h.World.Tick, new RoundState(RoundPhase.Running, 100), new ScoreView(0, 0), role, h.World);

    [Fact]
    public void Each_role_gets_exactly_its_own_panel(){
        var h = new WorldHarness();
        h.Run(5);

        foreach (var role in Enum.GetValues<RoleType>()){
            var s = Snapshot(h, role);
            var panels = new object?[] { s.Client, s.Router, s.Firewall, s.Dns, s.Attacker };

            Assert.Equal(1, panels.Count(p => p is not null));
            Assert.NotNull(role switch{
                RoleType.Client => s.Client,
                RoleType.Router => s.Router,
                RoleType.Firewall => s.Firewall,
                RoleType.Dns => s.Dns,
                _ => (object?)s.Attacker,
            });
        }
    }

    [Fact]
    public void Firewall_panel_shows_live_counts_and_the_baseline_rules(){
        var h = new WorldHarness();
        h.Run(100);

        var panel = Snapshot(h, RoleType.Firewall).Firewall!;

        Assert.Equal(2, panel.Rules.Count);
        Assert.True(panel.Stats.Allowed > 0);
        Assert.Equal(0, panel.Stats.Denied);
    }

    [Fact]
    public void Poisoned_dns_entry_turns_suspicious_after_the_monitor_notices(){
        var h = new WorldHarness();
        h.World.GetRole<DnsServerRole>().Resolver.ForcePoison(Addresses.Domain, Addresses.AttackerIp, 0);

        h.Run(60);

        Assert.Contains(h.World.DrainAlerts(), a => a.Kind == AlertKinds.DnsAnomaly && a.Text.Contains(Addresses.AttackerIp));
        Assert.True(Snapshot(h, RoleType.Dns).Dns!.Cache.Single().Suspicious);
    }

    [Fact]
    public void Dns_validation_makes_the_anomaly_visible_immediately(){
        var h = new WorldHarness();
        var dns = h.World.GetRole<DnsServerRole>();
        dns.Resolver.ValidationEnabled = true;
        dns.Resolver.ForcePoison(Addresses.Domain, Addresses.AttackerIp, 0);

        h.Run(15);

        Assert.Contains(h.World.DrainAlerts(), a => a.Kind == AlertKinds.DnsAnomaly);
    }

    [Fact]
    public void Attack_risk_decays_over_time(){
        var h = new WorldHarness();
        h.World.Security.AddRisk(50);

        h.Run(100);

        Assert.InRange(h.World.Security.Risk, 38, 42);
    }
}