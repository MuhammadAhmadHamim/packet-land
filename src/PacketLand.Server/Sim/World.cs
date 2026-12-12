using System.Text.Json;
using PacketLand.Core.Messages;
using PacketLand.Core.Model;
using PacketLand.Server.Engines;
using PacketLand.Server.Net;
using PacketLand.Server.Trace;

namespace PacketLand.Server.Sim;

public sealed class World{
    public const int InitialTtl = 16;
    public const int MaxPacketViews = 200;

    private static readonly HashSet<string> RouterLinks =
        new() { LinkIds.L1, LinkIds.L2, LinkIds.L3, LinkIds.L7, LinkIds.L8 };

    private static readonly HashSet<string> FirewallLinks =
        new() { LinkIds.L4, LinkIds.L5, LinkIds.L6 };

    private readonly Dictionary<string, INodeHandler> _handlers = new();
    private readonly Dictionary<RoleType, IPlayerRole> _roles = new();
    private readonly List<ITickable> _tickables = new();
    private readonly List<SimPacket> _packets = new();
    private readonly List<PendingEvent> _events = new();
    private readonly List<PendingAlert> _alerts = new();
    private Dictionary<string, RoutingTable> _tables;
    private long _nextPacketId;
    private long _nextFlowId;

    public World(GameConfig config, Topology topology, Random rng){
        Config = config;
        Topology = topology;
        Rng = rng;
        _tables = RoutingEngine.BuildAll(topology);

        Stats = new RoundStats();
        Log = new EventLog();
        Security = new SecurityEngine(config.TicksPerSecond);

        Track(Security);
        PacketArrived += Security.OnArrive;
        PacketArrived += CountArrival;
    }

    public GameConfig Config { get; }
    public Topology Topology { get; }
    public Random Rng { get; }
    public RoundStats Stats { get; }
    public EventLog Log { get; }
    public SecurityEngine Security { get; }
    public long Tick { get; private set; }
    public RoundOutcome? Outcome { get; private set; }
    public IReadOnlyList<SimPacket> Packets => _packets;
    public IReadOnlyDictionary<string, RoutingTable> Tables => _tables;

    public event Action<PacketDrop>? PacketDropped;
    public event Action<string, SimPacket, long>? PacketArrived;

    // ---------- registration ----------

    public void AddRole(IPlayerRole role){
        _roles[role.Type] = role;
        Track(role);
    }

    public void AddNode(string nodeId, INodeHandler handler){
        _handlers[nodeId] = handler;
        Track(handler);
    }

    public void AddTickable(ITickable tickable) => Track(tickable);

    private void Track(object part){
        if (part is ITickable tickable && !_tickables.Contains(tickable))
            _tickables.Add(tickable);
    }

    public T GetRole<T>() where T : class =>
        FindRole<T>() ?? throw new InvalidOperationException($"No role of type {typeof(T).Name} is registered.");

    public T GetNode<T>() where T : class =>
        FindNode<T>() ?? throw new InvalidOperationException($"No node handler of type {typeof(T).Name} is registered.");

    public T? FindRole<T>() where T : class => _roles.Values.OfType<T>().FirstOrDefault();

    public T? FindNode<T>() where T : class => _handlers.Values.OfType<T>().FirstOrDefault();

    // ---------- packets ----------

    public long NewFlowId() => ++_nextFlowId;

    public SimPacket NewPacket(
        string origin, PacketKind kind, Protocol protocol,
        uint srcIp, uint dstIp, int srcPort, int dstPort, TcpFlags flags,
        long flowId, PacketTruth truth, bool isObjective, string? data = null){
        var header = new Packet(++_nextPacketId, flowId, protocol, srcIp, dstIp,
                                srcPort, dstPort, flags, InitialTtl, truth);
        return new SimPacket(header, kind, origin, isObjective, data);
    }

    public void Send(string fromNode, SimPacket packet) => Forward(fromNode, packet);

    public void Forward(string atNode, SimPacket packet){
        var result = Forwarder.Forward(_tables[atNode], packet.Header);
        if (result.Dropped){
            Drop(packet, result.Reason ?? DropReason.NoRoute, atNode);
            return;
        }

        var link = Topology.LinksFrom(atNode).FirstOrDefault(l => l.Other(atNode) == result.NextHop);
        if (link is null || !link.IsUp){
            Drop(packet, DropReason.LinkDown, atNode);
            return;
        }

        packet.Header = result.Packet!;
        packet.LinkId = link.Id;
        packet.From = atNode;
        packet.To = result.NextHop!;
        packet.Progress = 0;
        if (!packet.Tracked){
            packet.Tracked = true;
            _packets.Add(packet);
        }

        if (link.LossPercent > 0 && Rng.Next(100) < link.LossPercent)
            Drop(packet, DropReason.LinkLoss, atNode);
    }

    public void Consume(SimPacket packet) => packet.Consumed = true;

    public void Drop(SimPacket packet, DropReason reason, string atNode, string? detail = null){
        packet.Dropped = true;

        if (packet.IsObjective && reason is DropReason.BacklogFull or DropReason.LinkLoss)
            Stats.ObjectiveDropsByAttack++;

        Log.RecordDrop(atNode, reason, detail, packet.Truth);

        if (packet.IsObjective){
            var suffix = detail is null ? "" : $" ({detail})";
            Emit(EventSeverity.Warning,
                $"Packet {packet.Id} ({packet.Kind}) was dropped at {atNode}: {Describe(reason)}{suffix}.",
                packet.Id);
        }

        PacketDropped?.Invoke(new PacketDrop(packet, reason, atNode, detail));
    }

    public static string Describe(DropReason reason) => reason switch{
        DropReason.TtlExpired => "its TTL ran out",
        DropReason.NoRoute => "there was no route",
        DropReason.FirewallDenied => "the firewall denied it",
        DropReason.RateLimited => "it exceeded a rate limit",
        DropReason.LinkDown => "the link was down",
        DropReason.LinkLoss => "it was lost on a degraded link",
        DropReason.BacklogFull => "the server's SYN backlog was full",
        _ => reason.ToString(),
    };

    // ---------- events, alerts and outcome ----------

    public void Emit(EventSeverity severity, string text, long? packetId = null) =>
        EmitTo(EventAudience.Defenders, severity, text, packetId);

    public void EmitTo(EventAudience audience, EventSeverity severity, string text, long? packetId = null){
        _events.Add(new PendingEvent(severity, text, packetId, audience));

        if (audience != EventAudience.Attacker)
            Log.RecordEvent(Tick, severity, text);
    }

    public void EmitAlert(string kind, string text){
        _alerts.Add(new PendingAlert(kind, text));
        Log.RecordEvent(Tick, EventSeverity.Warning, $"ALERT {kind}: {text}");
    }

    public IReadOnlyList<PendingEvent> DrainEvents(){
        var copy = _events.ToList();
        _events.Clear();
        return copy;
    }

    public IReadOnlyList<PendingAlert> DrainAlerts(){
        var copy = _alerts.ToList();
        _alerts.Clear();
        return copy;
    }

    public void EndRound(bool delivered, string reason, bool causedByAttack = false){
        if (Outcome is not null) return;
        Outcome = new RoundOutcome(delivered, reason, causedByAttack);
    }

    // ---------- time ----------

    public void Step(){
        _packets.RemoveAll(p => p.Dropped);

        Tick++;
        MovePackets();

        foreach (var tickable in _tickables.ToList())
            tickable.OnTick(Tick, this);

        _packets.RemoveAll(p => p.Consumed);
    }

    private void MovePackets(){
        foreach (var packet in _packets.ToList()){
            if (packet.Dropped || packet.Consumed) continue;
            if (packet.LinkId is null || !Topology.TryGetLink(packet.LinkId, out var link)) continue;

            packet.Progress += link.ProgressPerTick;
            if (packet.Progress < 1.0 - 1e-9) continue;

            packet.Progress = 1.0;
            Arrive(packet.To, packet);
        }
    }

    private void Arrive(string node, SimPacket packet){
        PacketArrived?.Invoke(node, packet, Tick);

        if (_handlers.TryGetValue(node, out var handler))
            handler.Receive(packet, this);
        else
            Forward(node, packet);
    }

    private void CountArrival(string node, SimPacket packet, long tick){
        if (node == NodeIds.Web && packet.Truth == PacketTruth.Attack && packet.Kind == PacketKind.Syn)
            Stats.AttackSynsServed++;
    }

    public void RebuildRoutes() => _tables = RoutingEngine.BuildAll(Topology);

    // ---------- players and snapshots ----------

    public void Dispatch(PlayerSession session, RoleType role, Envelope envelope, bool roundRunning){
        var action = envelope.Action;

        if (action is null || !IsKnownAction(action)){
            session.SendError(ErrorCodes.UnknownAction, $"Unknown action {action}.", envelope.Seq);
            return;
        }
        if (!IntentPermissions.IsAllowed(role, action)){
            session.SendError(ErrorCodes.NotYourAction, $"{role} cannot {action}.", envelope.Seq);
            return;
        }
        if (!roundRunning){
            session.SendError(ErrorCodes.RoundNotRunning, "No round is running.", envelope.Seq);
            return;
        }

        try{
            ApplyIntent(session, role, action, envelope);
        }
        catch (Exception ex) when (ex is JsonException or InvalidDataException or FormatException){
            session.SendError(ErrorCodes.BadPayload, $"Bad payload for {action}.", envelope.Seq);
        }
    }

    private static bool IsKnownAction(string action) =>
        Enum.GetValues<RoleType>().Any(r => IntentPermissions.IsAllowed(r, action));

    public void ApplyIntent(PlayerSession session, RoleType role, string action, Envelope envelope){
        if (_roles.TryGetValue(role, out var handler))
            handler.Handle(session, action, envelope, this);
    }

    public PanelSlot PanelFor(RoleType role){
        var slot = new PanelSlot();
        if (_roles.TryGetValue(role, out var handler))
            handler.ContributePanel(slot, this);
        return slot;
    }

    public NodeStatus StatusOf(string nodeId){
        if (_handlers.TryGetValue(nodeId, out var handler) && handler.Status != NodeStatus.Ok)
            return handler.Status;

        var links = Topology.LinksFrom(nodeId).ToList();
        return links.Count > 0 && links.All(l => !l.IsUp) ? NodeStatus.Down : NodeStatus.Ok;
    }

    public List<PacketView> PacketViewsFor(RoleType role){
        IEnumerable<SimPacket> visible = _packets.Where(p => p.LinkId is not null);

        visible = role switch{
            RoleType.Client => visible.Where(p => p.IsObjective),
            RoleType.Router => visible.Where(p => RouterLinks.Contains(p.LinkId!)),
            RoleType.Firewall => visible.Where(p => FirewallLinks.Contains(p.LinkId!)),
            RoleType.Dns => visible.Where(p => p.LinkId == LinkIds.L7),
            RoleType.Attacker => visible.Where(p => p.Origin == NodeIds.Attacker),
            _ => Enumerable.Empty<SimPacket>(),
        };

        return visible
            .OrderByDescending(p => p.IsObjective)
            .ThenBy(p => p.Id)
            .Take(MaxPacketViews)
            .Select(p => new PacketView(p.Id, p.LinkId!, p.From, p.To, p.Progress,
                                        p.Header.Protocol, p.Suspicious, p.Dropped))
            .ToList();
    }
}