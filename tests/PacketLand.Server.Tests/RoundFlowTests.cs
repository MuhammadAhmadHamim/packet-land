using PacketLand.Core.Messages;
using PacketLand.Core.Model;
using PacketLand.Server.Roles;
using PacketLand.Server.Sim;
using Xunit;

namespace PacketLand.Server.Tests;

public class RoundFlowTests{
    [Fact]
    public void Clean_round_delivers_the_request(){
        var h = new WorldHarness();
        Assert.Null(h.Client.TryStart(Addresses.Domain, h.World));

        Assert.True(h.RunUntil(() => h.World.Outcome is not null, 200));

        Assert.True(h.World.Outcome!.Delivered);
        Assert.Equal(RequestStatus.Succeeded, h.Client.Status);
        Assert.InRange(h.Client.LatencyMs!.Value, 3000, 5000);   // about 40 ticks of 100 ms
    }

    [Fact]
    public void Round_still_succeeds_when_the_primary_path_is_down(){
        var h = new WorldHarness();
        Assert.True(h.Topology.TryGetLink(LinkIds.L2, out var l2));
        l2.IsUp = false;
        h.World.RebuildRoutes();
        h.Client.TryStart(Addresses.Domain, h.World);

        Assert.True(h.RunUntil(() => h.World.Outcome is not null, 200));

        Assert.True(h.World.Outcome!.Delivered);
    }

    [Fact]
    public void Poisoned_dns_redirects_the_client_and_fails_the_round(){
        var h = new WorldHarness();
        h.World.GetRole<DnsServerRole>().Resolver.ForcePoison(Addresses.Domain, Addresses.AttackerIp, 0);
        h.Client.TryStart(Addresses.Domain, h.World);

        Assert.True(h.RunUntil(() => h.World.Outcome is not null, 200));

        Assert.False(h.World.Outcome!.Delivered);
        Assert.Contains("attacker", h.World.Outcome.Reason);
    }

    [Fact]
    public void Full_backlog_drops_the_syn_and_marks_the_server_down(){
        var h = new WorldHarness();
        var web = h.World.GetNode<SimServer>();
        for (var i = 0; i < h.Config.BacklogCapacity; i++)
            web.Connections.OnSyn(1000 + i, 0);
        h.Client.TryStart(Addresses.Domain, h.World);

        h.Run(20);

        Assert.Equal(NodeStatus.Down, h.World.StatusOf(NodeIds.Web));
        Assert.Equal(RequestStatus.Handshaking, h.Client.Status);
        Assert.Contains(h.World.DrainEvents(), e => e.Text.Contains("backlog"));
    }

    [Fact]
    public void Running_out_of_attempts_ends_the_round(){
        var h = new WorldHarness();
        Assert.True(h.Topology.TryGetLink(LinkIds.L1, out var l1));
        l1.IsUp = false;
        h.World.RebuildRoutes();
        h.Client.TryStart(Addresses.Domain, h.World);

        for (var attempt = 1; attempt <= ClientRole.MaxAttempts; attempt++){
            h.Run(ClientRole.AttemptTimeoutSeconds * h.Config.TicksPerSecond);
            Assert.Equal(RequestStatus.Failed, h.Client.Status);

            if (attempt < ClientRole.MaxAttempts)
                Assert.Null(h.Client.TryRetry(h.World));
        }

        Assert.False(h.World.Outcome!.Delivered);
        Assert.Contains("attempts", h.World.Outcome.Reason);
    }
}