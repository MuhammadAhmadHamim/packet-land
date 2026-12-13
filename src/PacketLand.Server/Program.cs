using System.Net;
using PacketLand.Server.Net;
using PacketLand.Server.Sim;

static string? Arg(string[] args, string name){
    var i = Array.IndexOf(args, name);
    return i >= 0 && i + 1 < args.Length ? args[i + 1] : null;
}

static bool Flag(string[] args, string name) => Array.IndexOf(args, name) >= 0;

var port = int.Parse(Arg(args, "--port") ?? "5000");
var seed = int.Parse(Arg(args, "--seed") ?? "42");
var bind = IPAddress.Parse(Arg(args, "--bind") ?? "127.0.0.1");
var autostart = !Flag(args, "--no-autostart");
var dumpDir = Arg(args, "--dump-snapshots");
var simulatePath = Arg(args, "--simulate");

var topology = Topology.Load(Path.Combine(AppContext.BaseDirectory, "Config", "topology.json"));
var config = new GameConfig(AutoStart: autostart, Seed: seed);

if (simulatePath is not null){
    var result = HeadlessRunner.Run(HeadlessRunner.LoadScenario(simulatePath), config, topology);

    Console.WriteLine($"RESULT: {(result.Outcome.Delivered ? "DELIVERED" : "FAILED")} - {result.Outcome.Reason}");
    Console.WriteLine($"SCORE: defenders {result.Score.Defenders}, attacker {result.Score.Attacker}");
    Console.WriteLine($"FINGERPRINT: {result.Fingerprint}");
    Console.WriteLine();
    foreach (var line in result.Trace) Console.WriteLine(line);
    foreach (var error in result.Errors) Console.WriteLine($"REJECTED: {error}");
    return;
}

var sessions = new SessionManager(config);
var host = new TcpListenerHost(bind, port, sessions);
var loop = new GameLoop(config, topology, sessions, dumpDir is null ? null : new SnapshotDumper(dumpDir));

using var cts = new CancellationTokenSource();
Console.CancelKeyPress += (_, e) =>{
    e.Cancel = true;
    cts.Cancel();
};

host.Start();
Console.WriteLine($"PacketLand server listening on {bind}:{host.Port} (seed {seed}, autostart {autostart}).");

if (!autostart){
    Console.WriteLine("Press Enter to start the round once all five roles have joined.");
    _ = Task.Run(() =>{
        Console.ReadLine();
        loop.RequestStart();
    });
}

await Task.WhenAll(host.RunAsync(cts.Token), loop.RunAsync(cts.Token));
Console.WriteLine("Server stopped.");