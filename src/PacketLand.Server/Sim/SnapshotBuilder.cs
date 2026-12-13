using PacketLand.Core.Messages;
using PacketLand.Core.Model;

namespace PacketLand.Server.Sim;

public static class SnapshotBuilder{
    public static SnapshotMessage Build(long tick, RoundState round, ScoreView score, RoleType role, World world){
        var tickMs = world.Config.TickMs;

        var nodes = world.Topology.Nodes
            .Select(n => new NodeView(n.Id, world.StatusOf(n.Id)))
            .ToList();

        var links = world.Topology.Links
            .Select(l => new LinkView(l.Id, l.A, l.B, l.Cost, l.IsUp, l.LatencyTicks * tickMs, l.LossPercent))
            .ToList();

        var slot = world.PanelFor(role);

        return new SnapshotMessage(
            Tick: tick,
            Round: round,
            Score: score,
            Nodes: nodes,
            Links: links,
            Packets: world.PacketViewsFor(role),
            Client: slot.Client,
            Router: slot.Router,
            Firewall: slot.Firewall,
            Dns: slot.Dns,
            Attacker: slot.Attacker);
    }
}