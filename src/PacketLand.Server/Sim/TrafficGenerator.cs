using PacketLand.Core.Model;

namespace PacketLand.Server.Sim;

public sealed class TrafficGenerator : ITickable{
    public const int StartEveryTicks = 5;
    public const int FlowTimeoutSeconds = 10;
    private const int FirstHost = 10;
    private const int HostCount = 21;
    private const int HttpPort = 443;

    private static readonly uint WebIp = Ipv4Cidr.ParseIp(Addresses.WebIp);
    private static readonly uint ClientBase = Ipv4Cidr.ParseIp("10.0.0.0");

    private sealed record Flow(uint SrcIp, int SrcPort, long StartedTick);

    private readonly Dictionary<long, Flow> _flows = new();
    private int _counter;

    public bool Owns(long flowId) => _flows.ContainsKey(flowId);

    public void OnTick(long tick, World world){
        var timeoutTicks = FlowTimeoutSeconds * world.Config.TicksPerSecond;
        var expired = _flows.Where(f => tick - f.Value.StartedTick >= timeoutTicks).Select(f => f.Key).ToList();

        foreach (var id in expired){
            _flows.Remove(id);
            world.Stats.LegitFlowsExpired++;
        }

        if (tick % StartEveryTicks == 0)
            Start(world);
    }

    public void Receive(SimPacket packet, World world){
        world.Consume(packet);

        if (!_flows.TryGetValue(packet.FlowId, out var flow)) return;

        switch (packet.Kind){
            case PacketKind.SynAck:
                var get = world.NewPacket(
                    origin: NodeIds.Client, kind: PacketKind.HttpGet, protocol: Protocol.Tcp,
                    srcIp: flow.SrcIp, dstIp: WebIp, srcPort: flow.SrcPort, dstPort: HttpPort,
                    flags: TcpFlags.Ack, flowId: packet.FlowId, truth: PacketTruth.Legit, isObjective: false);
                world.Send(NodeIds.Client, get);
                break;

            case PacketKind.HttpResponse:
                _flows.Remove(packet.FlowId);
                world.Stats.LegitFlowsCompleted++;
                break;
        }
    }

    private void Start(World world){
        var srcIp = ClientBase + (uint)(FirstHost + _counter % HostCount);
        var srcPort = 41000 + _counter % 20000;
        _counter++;

        var flowId = world.NewFlowId();
        _flows[flowId] = new Flow(srcIp, srcPort, world.Tick);
        world.Stats.LegitFlowsStarted++;

        var syn = world.NewPacket(
            origin: NodeIds.Client, kind: PacketKind.Syn, protocol: Protocol.Tcp,
            srcIp: srcIp, dstIp: WebIp, srcPort: srcPort, dstPort: HttpPort,
            flags: TcpFlags.Syn, flowId: flowId, truth: PacketTruth.Legit, isObjective: false);

        world.Send(NodeIds.Client, syn);
    }
}