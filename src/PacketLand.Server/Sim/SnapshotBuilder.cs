using PacketLand.Core.Messages;
using PacketLand.Core.Model;
using PacketLand.Server.Engines;

namespace PacketLand.Server.Sim;

public static class SnapshotBuilder{
    public static SnapshotMessage Build(
        long tick,
        RoundState round,
        RoleType role,
        Topology topology,
        IReadOnlyDictionary<string, RoutingTable> tables,
        int tickMs){
        var nodes = topology.Nodes
            .Select(n => new NodeView(n.Id, NodeStatus.Ok))
            .ToList();

        var links = topology.Links
            .Select(l => new LinkView(l.Id, l.A, l.B, l.Cost, l.IsUp, l.LatencyTicks * tickMs, l.LossPercent))
            .ToList();

        return new SnapshotMessage(
            Tick: tick,
            Round: round,
            Score: new ScoreView(0, 0),
            Nodes: nodes,
            Links: links,
            Packets: [],
            Client: role == RoleType.Client ? new ClientPanel(RequestStatus.Idle, 0, null) : null,
            Router: role == RoleType.Router ? BuildRouterPanel(tables) : null,
            Firewall: role == RoleType.Firewall
                ? new FirewallPanel([], FirewallAction.Deny, new FirewallStats(0, 0, 0))
                : null,
            Dns: role == RoleType.Dns ? new DnsPanel([], false, 0) : null,
            Attacker: role == RoleType.Attacker ? new AttackerPanel(0, [], 0) : null);
    }

    private static RouterPanel BuildRouterPanel(IReadOnlyDictionary<string, RoutingTable> tables){
        var routes = tables.TryGetValue(NodeIds.R1, out var table)
            ? table.Routes
                .OrderBy(r => r.Destination.Network)
                .Select(r => new RouteView(r.Destination.ToString(), r.NextHopNodeId, r.Metric))
                .ToList()
            : new List<RouteView>();

        return new RouterPanel(routes);
    }
}