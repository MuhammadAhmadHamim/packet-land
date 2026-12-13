using PacketLand.Core.Messages;
using PacketLand.Core.Model;
using PacketLand.Server.Net;
using PacketLand.Server.Roles;
using PacketLand.Server.Sim;

namespace PacketLand.Server.Tests;

internal sealed class WorldHarness{
    private long _seq;

    public WorldHarness(GameConfig? config = null){
        Config = config ?? new GameConfig();
        Topology = TopologyTests.LoadDefault();
        World = WorldBuilder.Build(Config, Topology, new Random(Config.Seed));
    }

    public GameConfig Config { get; }
    public Topology Topology { get; }
    public World World { get; }
    public ClientRole Client => World.GetRole<ClientRole>();

    public void Run(int ticks){
        for (var i = 0; i < ticks; i++)
            World.Step();
    }

    public bool RunUntil(Func<bool> done, int maxTicks){
        for (var i = 0; i < maxTicks; i++){
            if (done()) return true;
            World.Step();
        }
        return done();
    }

    public List<ErrorMessage> Send(RoleType role, string action, object? payload = null){
        var session = new PlayerSession($"T-{role}");
        var envelope = payload is null
            ? Envelope.Empty(MessageTypes.Intent, ++_seq, action)
            : Envelope.Create(MessageTypes.Intent, ++_seq, payload, action);

        World.Dispatch(session, role, envelope, roundRunning: true);

        return session.DrainOutbound()
            .Where(e => e.Type == MessageTypes.Error)
            .Select(e => e.ReadPayload<ErrorMessage>())
            .ToList();
    }
}