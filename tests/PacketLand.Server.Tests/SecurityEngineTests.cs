using PacketLand.Core.Messages;
using PacketLand.Core.Model;
using PacketLand.Server.Roles;
using Xunit;

namespace PacketLand.Server.Tests;

public class SecurityEngineTests{
    private static void Flood(WorldHarness h, int rate, bool spoof = false) =>
        Assert.Empty(h.Send(RoleType.Attacker, IntentActions.SynFlood, new SynFloodIntent(rate, spoof)));

    [Fact]
    public void Flood_raises_an_alert_and_marks_flood_packets_suspicious(){
        var h = new WorldHarness();
        Flood(h, 300);

        var suspicious = false;
        for (var i = 0; i < 40; i++){
            h.World.Step();
            suspicious |= h.World.Packets.Any(p => p.Suspicious && p.Truth == PacketTruth.Attack);
        }

        Assert.True(suspicious);
        Assert.Contains(h.World.DrainAlerts(), a => a.Kind == AlertKinds.SynFlood && a.Text.Contains("SYN/s"));
    }

    [Fact]
    public void Known_legitimate_sources_are_never_flagged(){
        var h = new WorldHarness();
        h.Run(150);
        Flood(h, 300);

        var wronglyFlagged = false;
        for (var i = 0; i < 100; i++){
            h.World.Step();
            wronglyFlagged |= h.World.Packets.Any(p => p.Suspicious && p.Truth == PacketTruth.Legit);
        }

        Assert.False(wronglyFlagged);
    }

    [Fact]
    public void Spoofed_flood_is_described_as_spoofed(){
        var h = new WorldHarness();
        Flood(h, 300, spoof: true);

        h.Run(40);

        Assert.Contains(h.World.DrainAlerts(), a => a.Text.Contains("spoofed"));
    }

    [Fact]
    public void Sustained_flooding_gets_the_attacker_detected(){
        var h = new WorldHarness();
        Flood(h, 500);

        h.Run(220);

        Assert.True(h.World.Security.Detections >= 1);
        Assert.Contains(h.World.DrainEvents(), e => e.Text.Contains("Intrusion detected"));
    }

    [Fact]
    public void Rate_limit_rule_keeps_the_backlog_below_capacity(){
        var h = new WorldHarness();
        var fw = h.World.GetRole<FirewallRole>().Engine;
        fw.AddRule(new Engines.FirewallRule(0, Protocol.Tcp, null, Ipv4Cidr.Parse("203.0.113.0/24"), 443, true,
            FirewallAction.RateLimit, 20));
        Flood(h, 300);
        var web = h.World.GetNode<Sim.SimServer>();

        var max = 0;
        for (var i = 0; i < 300; i++){
            h.World.Step();
            max = Math.Max(max, web.Connections.HalfOpenCount);
        }

        Assert.True(max < h.Config.BacklogCapacity, $"backlog peaked at {max}");
    }

    [Fact]
    public void Without_a_rule_the_flood_fills_the_backlog(){
        var h = new WorldHarness();
        Flood(h, 300);
        var web = h.World.GetNode<Sim.SimServer>();

        var max = 0;
        for (var i = 0; i < 300; i++){
            h.World.Step();
            max = Math.Max(max, web.Connections.HalfOpenCount);
        }

        Assert.Equal(h.Config.BacklogCapacity, max);
    }
}