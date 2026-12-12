using System.Text.Json;
using PacketLand.Core.Messages;
using PacketLand.Core.Model;
using PacketLand.Server.Engines;
using PacketLand.Server.Net;

namespace PacketLand.Server.Sim;

public sealed class GameLoop{
    private readonly GameConfig _config;
    private readonly Topology _topology;
    private readonly SessionManager _sessions;
    private readonly SnapshotDumper? _dumper;

    private Dictionary<string, RoutingTable> _tables;
    private RoundPhase _phase = RoundPhase.Waiting;
    private int _ticksLeft;
    private long _tick;
    private volatile bool _startRequested;

    public GameLoop(GameConfig config, Topology topology, SessionManager sessions, SnapshotDumper? dumper = null){
        _config = config;
        _topology = topology;
        _sessions = sessions;
        _dumper = dumper;
        Rng = new Random(config.Seed);
        _tables = RoutingEngine.BuildAll(topology);
    }

    public Random Rng { get; }
    public RoundPhase Phase => _phase;
    public long Tick => _tick;

    public void RequestStart() => _startRequested = true;

    public async Task RunAsync(CancellationToken ct){
        using var timer = new PeriodicTimer(TimeSpan.FromMilliseconds(_config.TickMs));
        try{
            while (await timer.WaitForNextTickAsync(ct))
                Step();
        }
        catch (OperationCanceledException){
        }
    }

    public void Step(){
        _tick++;
        DrainIntents();
        AdvancePhase();
        Broadcast();
    }

    private void DrainIntents(){
        while (_sessions.Intents.TryRead(out var pending))
            Apply(pending);
    }

    private void Apply(PendingIntent pending){
        var (session, role, envelope) = pending;
        var action = envelope.Action;

        if (action is null || !IsKnownAction(action)){
            session.SendError(ErrorCodes.UnknownAction, $"Unknown action {action}.", envelope.Seq);
            return;
        }
        if (!IntentPermissions.IsAllowed(role, action)){
            session.SendError(ErrorCodes.NotYourAction, $"{role} cannot {action}.", envelope.Seq);
            return;
        }
        if (_phase != RoundPhase.Running){
            session.SendError(ErrorCodes.RoundNotRunning, "No round is running.", envelope.Seq);
            return;
        }

        try{
            Execute(session, action, envelope);
        }
        catch (Exception ex) when (ex is JsonException or InvalidDataException){
            session.SendError(ErrorCodes.BadPayload, $"Bad payload for {action}.", envelope.Seq);
        }
    }

    private static bool IsKnownAction(string action) =>
        Enum.GetValues<RoleType>().Any(r => IntentPermissions.IsAllowed(r, action));

    private void Execute(PlayerSession session, string action, Envelope envelope){
        switch (action){
            case IntentActions.SetLinkCost:{
                var intent = envelope.ReadPayload<SetLinkCostIntent>();
                if (!_topology.TryGetLink(intent.LinkId, out var link) || intent.Cost is < 1 or > 20){
                    session.SendError(ErrorCodes.OutOfRange, "Unknown link or cost outside 1..20.", envelope.Seq);
                    return;
                }
                link.Cost = intent.Cost;
                RebuildRoutes();
                break;
            }
            case IntentActions.SetLinkState:{
                var intent = envelope.ReadPayload<SetLinkStateIntent>();
                if (!_topology.TryGetLink(intent.LinkId, out var link)){
                    session.SendError(ErrorCodes.OutOfRange, "Unknown link.", envelope.Seq);
                    return;
                }
                link.IsUp = intent.Up;
                RebuildRoutes();
                break;
            }
            default:
                break;
        }
    }

    private void RebuildRoutes() => _tables = RoutingEngine.BuildAll(_topology);

    private void AdvancePhase(){
        switch (_phase){
            case RoundPhase.Waiting:
                if (_sessions.AllRolesJoined && (_config.AutoStart || _startRequested)){
                    _phase = RoundPhase.Countdown;
                    _ticksLeft = _config.CountdownSeconds * _config.TicksPerSecond;
                }
                break;

            case RoundPhase.Countdown:
                if (!_sessions.AllRolesJoined){
                    _phase = RoundPhase.Waiting;
                }
                else if (--_ticksLeft <= 0){
                    _phase = RoundPhase.Running;
                    _ticksLeft = _config.RoundSeconds * _config.TicksPerSecond;
                }
                break;

            case RoundPhase.Running:
                if (--_ticksLeft <= 0) {
                    _phase = RoundPhase.Ended;
                    BroadcastRoundEnd();
                }
                break;
        }
    }

    private int SecondsLeft() =>
        _phase is RoundPhase.Countdown or RoundPhase.Running
            ? (_ticksLeft + _config.TicksPerSecond - 1) / _config.TicksPerSecond
            : 0;

    private void Broadcast(){
        var round = new RoundState(_phase, SecondsLeft());

        foreach (var session in _sessions.JoinedSessions()){
            if (session.Role is not { } role) continue;

            var snapshot = SnapshotBuilder.Build(_tick, round, role, _topology, _tables, _config.TickMs);
            session.Send(Envelope.Create(MessageTypes.Snapshot, _tick, snapshot));
        }

        if (_dumper is not null && _tick % _config.TicksPerSecond == 0){
            foreach (var role in Enum.GetValues<RoleType>())
                _dumper.Write(_tick, role,
                    SnapshotBuilder.Build(_tick, round, role, _topology, _tables, _config.TickMs));
        }
    }
    private void BroadcastRoundEnd() {
        var final = new RoundEndMessage(
            Delivered: true,
            Reason: "round complete",
            Final: new ScoreView(0, 0),
            Trace: new[] {
                "CLIENT sent START_REQUEST for example.com",
                "DNS resolved example.com to 203.0.113.10",
                "TCP handshake with WEB succeeded",
                "HTTP 200 received"
            });

        foreach (var session in _sessions.JoinedSessions()) {
            session.Send(Envelope.Create(MessageTypes.RoundEnd, _tick, final));
        }
    }
}