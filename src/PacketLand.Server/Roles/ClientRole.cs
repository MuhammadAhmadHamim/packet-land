using PacketLand.Core.Messages;
using PacketLand.Core.Model;
using PacketLand.Server.Net;
using PacketLand.Server.Sim;

namespace PacketLand.Server.Roles;

public sealed class ClientRole : IPlayerRole, INodeHandler, ITickable{
    public const int MaxAttempts = 3;
    public const int AttemptTimeoutSeconds = 10;
    private const int HttpPort = 443;

    private static readonly uint ClientIp = Ipv4Cidr.ParseIp(Addresses.ClientIp);
    private static readonly uint DnsIp = Ipv4Cidr.ParseIp(Addresses.DnsIp);

    private long _flowId;
    private long _requestStartTick;
    private long _deadlineTick;
    private uint _serverIp;

    public RoleType Type => RoleType.Client;
    public RequestStatus Status { get; private set; } = RequestStatus.Idle;
    public int Attempts { get; private set; }
    public int? LatencyMs { get; private set; }

    private int SourcePort => 40000 + Attempts;

    private bool InFlight =>
        Status is RequestStatus.ResolvingDns or RequestStatus.Handshaking or RequestStatus.AwaitingResponse;

    public IntentError? TryStart(string domain, World world){
        if (!string.Equals(domain, Addresses.Domain, StringComparison.OrdinalIgnoreCase))
            return new IntentError(ErrorCodes.OutOfRange, $"Only {Addresses.Domain} can be requested.");

        if (Status != RequestStatus.Idle)
            return new IntentError(ErrorCodes.OutOfRange, "A request has already been started.");

        _requestStartTick = world.Tick;
        BeginAttempt(world);
        return null;
    }

    public IntentError? TryRetry(World world){
        if (Status != RequestStatus.Failed)
            return new IntentError(ErrorCodes.OutOfRange, "RETRY is only possible after an attempt has failed.");

        if (Attempts >= MaxAttempts)
            return new IntentError(ErrorCodes.OutOfRange, "No attempts are left.");

        BeginAttempt(world);
        return null;
    }

    public void Handle(PlayerSession session, string action, Envelope envelope, World world){
        IntentError? error = action switch{
            IntentActions.StartRequest => TryStart(envelope.ReadPayload<StartRequestIntent>().Domain, world),
            IntentActions.Retry => TryRetry(world),
            _ => null,
        };

        if (error is { } e)
            session.SendError(e.Code, e.Text, envelope.Seq);
    }

    public void Receive(SimPacket packet, World world){
        world.Consume(packet);
        if (packet.FlowId != _flowId) return;

        switch (packet.Kind){
            case PacketKind.DnsResponse when Status == RequestStatus.ResolvingDns:
                OnDnsResponse(packet, world);
                break;
            case PacketKind.SynAck when Status == RequestStatus.Handshaking:
                OnSynAck(world);
                break;
            case PacketKind.HttpResponse when Status == RequestStatus.AwaitingResponse:
                OnHttpResponse(world);
                break;
        }
    }

    public void OnTick(long tick, World world){
        if (!InFlight || tick < _deadlineTick) return;

        Status = RequestStatus.Failed;
        world.Emit(EventSeverity.Warning, $"Attempt {Attempts} timed out.");

        if (Attempts >= MaxAttempts)
            world.EndRound(false, "The client ran out of attempts.");
    }

    public void ContributePanel(PanelSlot slot, World world) =>
        slot.Client = new ClientPanel(Status, Attempts, LatencyMs);

    private void BeginAttempt(World world){
        Attempts++;
        _flowId = world.NewFlowId();
        Status = RequestStatus.ResolvingDns;
        _deadlineTick = world.Tick + AttemptTimeoutSeconds * world.Config.TicksPerSecond;

        var query = world.NewPacket(
            origin: NodeIds.Client, kind: PacketKind.DnsQuery, protocol: Protocol.Udp,
            srcIp: ClientIp, dstIp: DnsIp, srcPort: SourcePort, dstPort: 53,
            flags: TcpFlags.None, flowId: _flowId, truth: PacketTruth.Legit,
            isObjective: true, data: Addresses.Domain);

        world.Send(NodeIds.Client, query);
        world.Emit(EventSeverity.Info, $"Attempt {Attempts}: asking DNS for {Addresses.Domain}.", query.Id);
    }

    private void OnDnsResponse(SimPacket packet, World world){
        if (packet.Data is null) return;

        uint ip;
        try{
            ip = Ipv4Cidr.ParseIp(packet.Data);
        }
        catch (FormatException){
            return;
        }

        _serverIp = ip;
        Status = RequestStatus.Handshaking;

        var syn = world.NewPacket(
            origin: NodeIds.Client, kind: PacketKind.Syn, protocol: Protocol.Tcp,
            srcIp: ClientIp, dstIp: ip, srcPort: SourcePort, dstPort: HttpPort,
            flags: TcpFlags.Syn, flowId: _flowId, truth: PacketTruth.Legit, isObjective: true);

        world.Send(NodeIds.Client, syn);
        world.Emit(EventSeverity.Info, $"DNS answered {Ipv4Cidr.FormatIp(ip)}. Sending SYN.", syn.Id);
    }

    private void OnSynAck(World world){
        Status = RequestStatus.AwaitingResponse;

        var get = world.NewPacket(
            origin: NodeIds.Client, kind: PacketKind.HttpGet, protocol: Protocol.Tcp,
            srcIp: ClientIp, dstIp: _serverIp, srcPort: SourcePort, dstPort: HttpPort,
            flags: TcpFlags.Ack, flowId: _flowId, truth: PacketTruth.Legit, isObjective: true);

        world.Send(NodeIds.Client, get);
        world.Emit(EventSeverity.Info, "SYN-ACK received. Sending the HTTP request.", get.Id);
    }

    private void OnHttpResponse(World world){
        Status = RequestStatus.Succeeded;
        LatencyMs = (int)((world.Tick - _requestStartTick) * world.Config.TickMs);

        world.Emit(EventSeverity.Info, $"Response received in {LatencyMs} ms.");
        world.EndRound(true, "The request completed successfully.");
    }
}