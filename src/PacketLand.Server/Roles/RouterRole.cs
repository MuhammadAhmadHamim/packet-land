using PacketLand.Core.Messages;
using PacketLand.Core.Model;
using PacketLand.Server.Net;
using PacketLand.Server.Sim;

namespace PacketLand.Server.Roles;

public sealed class RouterRole : IPlayerRole{
    public RoleType Type => RoleType.Router;

    public void Handle(PlayerSession session, string action, Envelope envelope, World world){
        switch (action){
            case IntentActions.SetLinkCost:{
                var intent = envelope.ReadPayload<SetLinkCostIntent>();
                if (!world.Topology.TryGetLink(intent.LinkId, out var link) || intent.Cost is < 1 or > 20){
                    session.SendError(ErrorCodes.OutOfRange, "Unknown link or cost outside 1..20.", envelope.Seq);
                    return;
                }

                link.Cost = intent.Cost;
                world.RebuildRoutes();
                world.Emit(EventSeverity.Info, $"Router set {link.Id} cost to {link.Cost}.");
                break;
            }

            case IntentActions.SetLinkState:{
                var intent = envelope.ReadPayload<SetLinkStateIntent>();
                if (!world.Topology.TryGetLink(intent.LinkId, out var link)){
                    session.SendError(ErrorCodes.OutOfRange, "Unknown link.", envelope.Seq);
                    return;
                }

                link.IsUp = intent.Up;
                world.RebuildRoutes();
                world.Emit(EventSeverity.Info, $"Router set {link.Id} {(intent.Up ? "up" : "down")}.");
                break;
            }
        }
    }

    public void ContributePanel(PanelSlot slot, World world){
        var routes = world.Tables.TryGetValue(NodeIds.R1, out var table)
            ? table.Routes
                .OrderBy(r => r.Destination.Network)
                .Select(r => new RouteView(r.Destination.ToString(), r.NextHopNodeId, r.Metric))
                .ToList()
            : new List<RouteView>();

        slot.Router = new RouterPanel(routes);
    }
}