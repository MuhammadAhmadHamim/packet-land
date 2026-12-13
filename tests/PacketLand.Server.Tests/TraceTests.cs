using PacketLand.Core.Messages;
using PacketLand.Core.Model;
using PacketLand.Server.Engines;
using PacketLand.Server.Roles;
using PacketLand.Server.Trace;
using Xunit;

namespace PacketLand.Server.Tests;

public class TraceTests{
    [Fact]
    public void Trace_names_the_hop_and_the_reason_when_the_firewall_blocks_the_request(){
        var h = new WorldHarness();
        var fw = h.World.GetRole<FirewallRole>().Engine;
        fw.RemoveRule(1);
        fw.RemoveRule(2);
        h.Client.TryStart(Addresses.Domain, h.World);
        h.Run(50);
        h.World.EndRound(false, "test");

        var trace = PacketTrace.Build(h.World, h.World.Outcome!, ScoringEngine.Compute(h.World));

        Assert.Contains(trace, l => l.StartsWith("RESULT: The request failed."));
        Assert.Contains(trace, l => l.Contains("dropped at FW") && l.Contains("firewall denied"));
        Assert.Contains(trace, l => l.Contains("FW: the firewall denied it") && l.Contains("legitimate"));
    }

    [Fact]
    public void Long_timelines_are_shortened(){
        var h = new WorldHarness();
        for (var i = 0; i < 100; i++)
            h.World.Emit(EventSeverity.Info, $"event {i}");
        h.World.EndRound(true, "ok");

        var trace = PacketTrace.Build(h.World, h.World.Outcome!, ScoringEngine.Compute(h.World));

        Assert.Contains(trace, l => l.Contains("61 events omitted"));
        Assert.True(trace.Count < 80);
    }

    [Fact]
    public void Defended_flood_shows_only_attack_packets_dropped_at_the_firewall(){
        var result = HeadlessTests.Run("flood-defended.json");

        Assert.Contains(result.Trace, l => l.Contains("FW: the firewall denied it") && l.Contains(" attack, 0 legitimate)"));
    }

    [Fact]
    public void Attacker_feedback_never_reaches_the_trace(){
        var h = new WorldHarness();
        h.Send(RoleType.Attacker, IntentActions.SynFlood, new SynFloodIntent(50, false));

        var events = h.World.DrainEvents();

        Assert.Contains(events, e => e.Audience == Sim.EventAudience.Attacker && e.Text.StartsWith("SYN flood started"));
        Assert.DoesNotContain(h.World.Log.Timeline, t => t.Text.Contains("SYN flood started"));
    }
}