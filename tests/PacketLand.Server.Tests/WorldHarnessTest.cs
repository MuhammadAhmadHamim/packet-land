using PacketLand.Server.Roles;
using PacketLand.Server.Sim;

namespace PacketLand.Server.Tests;

internal sealed class WorldHarness{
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
}