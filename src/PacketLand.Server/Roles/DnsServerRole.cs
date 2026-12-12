using PacketLand.Core.Messages;
using PacketLand.Core.Model;
using PacketLand.Server.Dns;
using PacketLand.Server.Net;
using PacketLand.Server.Sim;

namespace PacketLand.Server.Roles;

public sealed class DnsServerRole : IPlayerRole, INodeHandler, ITickable{
    public const int ValidationDelayTicks = 5;

    private static readonly uint DnsIp = Ipv4Cidr.ParseIp(Addresses.DnsIp);

    private readonly record struct PendingReply(long ReadyTick, SimPacket Query, string Ip);

    private readonly List<PendingReply> _pending = new();

    public DnsServerRole(int ticksPerSecond) => Resolver = new DnsResolver(ticksPerSecond);

    public DnsResolver Resolver { get; }

    public RoleType Type => RoleType.Dns;

    public void Receive(SimPacket packet, World world){
        world.Consume(packet);
        if (packet.Kind != PacketKind.DnsQuery || packet.Data is null) return;

        var ip = Resolver.Resolve(packet.Data, world.Tick);
        if (ip is null) return;

        if (Resolver.ValidationEnabled)
            _pending.Add(new PendingReply(world.Tick + ValidationDelayTicks, packet, ip));
        else
            Reply(packet, ip, world);
    }

    public void OnTick(long tick, World world){
        if (_pending.Count == 0) return;

        var ready = _pending.Where(p => p.ReadyTick <= tick).ToList();
        _pending.RemoveAll(p => p.ReadyTick <= tick);

        foreach (var reply in ready)
            Reply(reply.Query, reply.Ip, world);
    }

    public void Handle(PlayerSession session, string action, Envelope envelope, World world){
        switch (action){
            case IntentActions.FlushCache:
                Resolver.Flush();
                world.Emit(EventSeverity.Info, "DNS cache flushed.");
                break;

            case IntentActions.SetValidation:{
                var intent = envelope.ReadPayload<SetValidationIntent>();
                Resolver.ValidationEnabled = intent.Enabled;
                world.Emit(EventSeverity.Info, intent.Enabled
                    ? "DNS validation enabled (answers are slower, poisoning is harder)."
                    : "DNS validation disabled.");
                break;
            }
        }
    }

    public void ContributePanel(PanelSlot slot, World world){
        var cache = Resolver.CacheRows(world.Tick)
        .Select(row => new DnsCacheEntry(
            row.Domain, row.Ip, row.TtlSeconds, world.Security.IsFlagged(row.Domain, row.Ip)))
        .ToList();

        slot.Dns = new DnsPanel(cache, Resolver.ValidationEnabled, Resolver.QueriesServed);
    }

    private static void Reply(SimPacket query, string ip, World world){
        var q = query.Header;
        var response = world.NewPacket(
            origin: NodeIds.Dns, kind: PacketKind.DnsResponse, protocol: Protocol.Udp,
            srcIp: DnsIp, dstIp: q.SrcIp, srcPort: 53, dstPort: q.SrcPort,
            flags: TcpFlags.None, flowId: q.FlowId, truth: q.Truth,
            isObjective: query.IsObjective, data: ip);

        world.Send(NodeIds.Dns, response);
    }
}