using System.Net.Sockets;
using System.Text.Json;
using System.Threading.Channels;
using PacketLand.Core.Messages;
using PacketLand.Core.Model;
using PacketLand.Server.Sim;

namespace PacketLand.Server.Net;

public sealed class SessionManager : ISessionHandler{
    private readonly GameConfig _config;
    private readonly object _lock = new();
    private readonly List<PlayerSession> _sessions = new();
    private readonly Dictionary<RoleType, PlayerSession> _byRole = new();
    private readonly Channel<PendingIntent> _intents =
        Channel.CreateUnbounded<PendingIntent>(new UnboundedChannelOptions { SingleReader = true });
    private int _nextId;

    public SessionManager(GameConfig config) => _config = config;

    public ChannelReader<PendingIntent> Intents => _intents.Reader;

    public bool AllRolesJoined{
        get { lock (_lock) return _byRole.Count == Enum.GetValues<RoleType>().Length; }
    }

    public IReadOnlyList<PlayerSession> JoinedSessions(){
        lock (_lock) return _byRole.Values.ToList();
    }

    public PlayerSession CreateSession(TcpClient client){
        var session = new PlayerSession($"P{Interlocked.Increment(ref _nextId)}", client);
        lock (_lock) _sessions.Add(session);
        return session;
    }

    public void OnEnvelope(PlayerSession session, Envelope envelope){
        switch (envelope.Type){
            case MessageTypes.Ping:
                session.Send(Envelope.Empty(MessageTypes.Pong, envelope.Seq));
                break;
            case MessageTypes.Join:
                HandleJoin(session, envelope);
                break;
            case MessageTypes.Intent:
                HandleIntent(session, envelope);
                break;
            default:
                session.SendError(ErrorCodes.BadPayload,
                    $"Unexpected message type {envelope.Type}.", envelope.Seq);
                break;
        }
    }

    public void OnDisconnected(PlayerSession session){
        lock (_lock){
            _sessions.Remove(session);
            if (session.Role is { } role
                && _byRole.TryGetValue(role, out var holder)
                && ReferenceEquals(holder, session)){
                _byRole.Remove(role);
            }
        }
    }

    private void HandleJoin(PlayerSession session, Envelope envelope){
        JoinMessage join;
        try{
            join = envelope.ReadPayload<JoinMessage>();
        }
        catch (Exception ex) when (ex is JsonException or InvalidDataException){
            session.SendError(ErrorCodes.BadPayload, "Malformed JOIN.", envelope.Seq);
            return;
        }

        if (!Enum.IsDefined(join.Role)){
            session.SendError(ErrorCodes.BadPayload, "Unknown role.", envelope.Seq);
            return;
        }

        lock (_lock){
            if (session.Role is not null){
                session.SendError(ErrorCodes.BadPayload, "Already joined.", envelope.Seq);
                return;
            }
            if (_byRole.ContainsKey(join.Role)){
                session.SendError(ErrorCodes.RoleTaken, $"{join.Role} is already taken.", envelope.Seq);
                return;
            }

            session.Role = join.Role;
            session.Name = string.IsNullOrWhiteSpace(join.Name) ? session.PlayerId : join.Name;
            _byRole[join.Role] = session;
        }

        session.Send(Envelope.Create(MessageTypes.Welcome, envelope.Seq,
            new WelcomeMessage(session.PlayerId, join.Role, _config.TickMs, _config.RoundSeconds)));
    }

    private void HandleIntent(PlayerSession session, Envelope envelope){
        if (session.Role is not { } role){
            session.SendError(ErrorCodes.NotJoined, "Send JOIN first.", envelope.Seq);
            return;
        }

        _intents.Writer.TryWrite(new PendingIntent(session, role, envelope));
    }
}