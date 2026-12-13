using Xunit;

namespace PacketLand.Server.Tests;

public class TrafficGeneratorTests{
    [Fact]
    public void Background_flows_complete_through_the_baseline_firewall(){
        var h = new WorldHarness();

        h.Run(300);

        var stats = h.World.Stats;
        Assert.InRange(stats.LegitFlowsStarted, 58, 60);
        Assert.True(stats.LegitFlowsCompleted >= stats.LegitFlowsStarted - 8);
        Assert.Equal(0, stats.LegitFlowsExpired);
    }

    [Fact]
    public void Packets_do_not_pile_up_without_attacks(){
        var h = new WorldHarness();

        h.Run(600);

        Assert.True(h.World.Packets.Count < 30);
    }
}