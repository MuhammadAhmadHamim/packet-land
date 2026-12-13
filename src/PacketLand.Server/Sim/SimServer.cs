using PacketLand.Core.Messages;
using PacketLand.Core.Model;
using PacketLand.Server.Tcp;

namespace PacketLand.Server.Sim;

public sealed class SimServer : INodeHandler, ITickable{
    public const int HttpPort = 443;

    private static readonly uint WebIp = Ipv4Cidr.ParseIp(Addresses.WebIp);

    public SimServer(GameConfig config) =>
        Connections = new TcpConnectionManager(config.BacklogCapacity, config.HalfOpenTimeoutTicks);

    public TcpConnectionManager Connections { get; }

    public NodeStatus Status => Connections.LoadPercent switch{
        >= 100.0 => NodeStatus.Down,
        >= 70.0 => NodeStatus.Stressed,
        _ => NodeStatus.Ok,
    };

    public void Receive(SimPacket packet, World world){
        var header = packet.Header;
        if (header.DstIp != WebIp || header.DstPort != HttpPort){
            world.Consume(packet);
            return;
        }

        switch (packet.Kind){
            case PacketKind.Syn:
                OnSyn(packet, world);
                break;
            case PacketKind.HttpGet:
                OnGet(packet, world);
                break;
            default:
                world.Consume(packet);
                break;
        }
    }

    public void OnTick(long tick, World world) => Connections.Expire(tick);

    private void OnSyn(SimPacket syn, World world){
        if (Connections.OnSyn(syn.FlowId, world.Tick) == SynResult.BacklogFull){
            world.Drop(syn, DropReason.BacklogFull, NodeIds.Web);
            return;
        }

        world.Consume(syn);
        Reply(syn, PacketKind.SynAck, TcpFlags.Syn | TcpFlags.Ack, world);
    }

    private void OnGet(SimPacket get, World world){
        world.Consume(get);

        if (!Connections.OnRequest(get.FlowId)) return;

        Reply(get, PacketKind.HttpResponse, TcpFlags.Ack, world);
    }

    private static void Reply(SimPacket request, PacketKind kind, TcpFlags flags, World world){
        var r = request.Header;
        var reply = world.NewPacket(
            origin: NodeIds.Web, kind: kind, protocol: Protocol.Tcp,
            srcIp: WebIp, dstIp: r.SrcIp, srcPort: HttpPort, dstPort: r.SrcPort,
            flags: flags, flowId: r.FlowId, truth: r.Truth, isObjective: request.IsObjective);

        world.Send(NodeIds.Web, reply);
    }
}