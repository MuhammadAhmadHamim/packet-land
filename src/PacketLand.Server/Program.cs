using System.Net;
using PacketLand.Server.Net;
using PacketLand.Server.Sim;

int port = 5000;
int seed = 42;
string? dumpDir = null;

for (int i = 0; i < args.Length; i++) {
    switch (args[i]) {
        case "--port":
            port = int.Parse(args[++i]);
            break;
        case "--seed":
            seed = int.Parse(args[++i]);
            break;
        case "--dump-snapshots":
            dumpDir = args[++i];
            break;
        case "--autostart":
            break;
        default:
            Console.Error.WriteLine($"Unknown argument: {args[i]}");
            return 1;
    }
}

// var config = new GameConfig(Seed: seed);
var config = new GameConfig(Seed: seed);

var topologyPath = Path.Combine(AppContext.BaseDirectory, "Config", "topology.json");
if (!File.Exists(topologyPath)) {
    Console.Error.WriteLine($"Topology file not found: {topologyPath}");
    return 1;
}

var topology = Topology.Load(topologyPath);
var sessions = new SessionManager(config);
var dumper   = dumpDir is null ? null : new SnapshotDumper(dumpDir);
var loop     = new GameLoop(config, topology, sessions, dumper);
var listener = new TcpListenerHost(IPAddress.Loopback, port, sessions);

using var cts = new CancellationTokenSource();
Console.CancelKeyPress += (_, e) => { e.Cancel = true; cts.Cancel(); };

listener.Start();
Console.WriteLine($"PacketLand server on 127.0.0.1:{listener.Port}");
Console.WriteLine($"Seed {seed} · {topology.Nodes.Count} nodes · {topology.Links.Count()} links");
if (dumper is not null) Console.WriteLine($"Dumping snapshots to {dumpDir}");
Console.WriteLine("Ctrl+C to stop.");

await Task.WhenAll(listener.RunAsync(cts.Token), loop.RunAsync(cts.Token));
return 0;