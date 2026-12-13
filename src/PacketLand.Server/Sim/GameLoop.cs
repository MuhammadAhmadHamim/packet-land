using PacketLand.Core.Messages;
using PacketLand.Core.Model;
using PacketLand.Server.Engines;
using PacketLand.Server.Net;
using PacketLand.Server.Trace;

namespace PacketLand.Server.Sim;

public sealed class GameLoop{
    private readonly GameConfig _config;
    private readonly SessionManager _sessions;
    private readonly SnapshotDumper? _dumper;

    private RoundPhase _phase = RoundPhase.Waiting;
    private int _ticksLeft;
    private long _tick;
    private volatile bool _startRequested;

    public GameLoop(GameConfig config, Topology topology, SessionManager sessions, SnapshotDumper? dumper = null){
        _config = config;
        _sessions = sessions;
        _dumper = dumper;
        Rng = new Random(config.Seed);
        World = WorldBuilder.Build(config, topology, Rng);
    }

    public Random Rng { get; }
    public World World { get; }
    public RoundPhase Phase => _phase;
    public long Tick => _tick;

    public void RequestStart() => _startRequested = true;

    public async Task RunAsync(CancellationToken ct){
        using var timer = new PeriodicTimer(TimeSpan.FromMilliseconds(_config.TickMs));
        try{
            while (await timer.WaitForNextTickAsync(ct)){
                try{
                    Step();
                }
                catch (Exception ex) when (ex is not OperationCanceledException){
                    Console.Error.WriteLine($"[tick {_tick}] {ex}");
                }
            }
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
            World.Dispatch(pending.Session, pending.Role, pending.Envelope, _phase == RoundPhase.Running);
    }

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
                World.Step();

                if (World.Outcome is null && --_ticksLeft <= 0)
                    World.EndRound(false, "The round timed out before the request completed.");

                if (World.Outcome is { } outcome){
                    _phase = RoundPhase.Ended;
                    SendRoundEnd(outcome);
                }
                break;
        }
    }

    private void SendRoundEnd(RoundOutcome outcome){
        var score = ScoringEngine.Compute(World);
        var trace = PacketTrace.Build(World, outcome, score);
        var message = new RoundEndMessage(outcome.Delivered, outcome.Reason,
                                          new ScoreView(score.Defenders, score.Attacker), trace);

        foreach (var session in _sessions.JoinedSessions())
            session.Send(Envelope.Create(MessageTypes.RoundEnd, _tick, message));
    }

    private int SecondsLeft() =>
        _phase is RoundPhase.Countdown or RoundPhase.Running
            ? (_ticksLeft + _config.TicksPerSecond - 1) / _config.TicksPerSecond
            : 0;

    private static bool Receives(EventAudience audience, RoleType? role) => audience switch{
        EventAudience.Everyone => true,
        EventAudience.Attacker => role == RoleType.Attacker,
        _ => role != RoleType.Attacker,
    };

    private void Broadcast(){
        var round = new RoundState(_phase, SecondsLeft());
        var sessions = _sessions.JoinedSessions();

        foreach (var pending in World.DrainEvents()){
            var message = new EventMessage(_tick, pending.Severity, pending.Text, pending.PacketId);
            foreach (var session in sessions.Where(s => Receives(pending.Audience, s.Role)))
                session.Send(Envelope.Create(MessageTypes.Event, _tick, message));
        }

        foreach (var alert in World.DrainAlerts()){
            var message = new AlertMessage(_tick, alert.Kind, alert.Text);
            foreach (var session in sessions.Where(s => s.Role != RoleType.Attacker))
                session.Send(Envelope.Create(MessageTypes.Alert, _tick, message));
        }

        var scoreView = new ScoreView(0, 0);
        if (_phase is RoundPhase.Running or RoundPhase.Ended){
            var score = ScoringEngine.Compute(World);
            scoreView = new ScoreView(score.Defenders, score.Attacker);
        }

        foreach (var session in sessions){
            if (session.Role is not { } role) continue;

            var snapshot = SnapshotBuilder.Build(_tick, round, scoreView, role, World);
            session.Send(Envelope.Create(MessageTypes.Snapshot, _tick, snapshot));
        }

        if (_dumper is not null && _tick % _config.TicksPerSecond == 0){
            foreach (var role in Enum.GetValues<RoleType>())
                _dumper.Write(_tick, role, SnapshotBuilder.Build(_tick, round, scoreView, role, World));
        }
    }
}