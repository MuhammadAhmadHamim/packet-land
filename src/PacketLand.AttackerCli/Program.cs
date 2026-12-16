using PacketLand.AttackerCli;
using PacketLand.ClientCore;
using PacketLand.Core.Messages;
using PacketLand.Core.Model;

const string Prompt = "packetland-attacker> ";

// ───── 1. Load the scripted "server" from fixture
var useFixtures = args.Contains("--use-fixtures");

IServerConnection connection = useFixtures
    ? new MockConnection(FixtureLoader.LoadBundled("success-round/attacker.json"))
    : new TcpConnection(ConnectionOptions.Current.Host, ConnectionOptions.Current.Port);

await connection.ConnectAsync(default);

// ───── 3. Console writes must be serialized — background receive loop
//         and foreground REPL both write.
var printLock = new object();

void SafePrint(string msg) {
    lock (printLock) {
        Console.WriteLine();
        Console.WriteLine(msg);
        Console.Write(Prompt);
    }
}

//  4. Background receive loop — prints EVENTs / ALERTs / ERRORs
var cts = new CancellationTokenSource();
var receiveTask = Task.Run(async () => {
    try {
        while (!cts.IsCancellationRequested) {
            var envelope = await connection.ReceiveAsync(cts.Token);
            if (envelope is null) break;
            var line = Format(envelope);
            if (line is not null) SafePrint(line);
        }
    }
    catch (OperationCanceledException) { }
});

var heartbeatTask = Task.Run(async () => {
    long seq = 1000;
    try {
        while (!cts.IsCancellationRequested) {
            await Task.Delay(TimeSpan.FromSeconds(5), cts.Token);
            await connection.SendAsync(Envelope.Empty(MessageTypes.Ping, seq++), cts.Token);
        }
    }
    catch (OperationCanceledException) { }
    catch { }
});

//  5. Welcome banner + JOIN
Console.WriteLine("PacketLand Attacker v1");
Console.WriteLine("Type 'help' for commands, 'quit' to exit.");
Console.WriteLine();

await connection.SendAsync(
    Envelope.Create(MessageTypes.Join, 1, new JoinMessage("attacker", RoleType.Attacker)),
    default);

// ───── 6. Main REPL loop
long seq = 2;
bool running = true;
while (running) {
    lock (printLock) Console.Write(Prompt);
    var input = Console.ReadLine();
    if (input is null) break;   // Ctrl+D / EOF

    var parsed = CommandParser.Parse(input);
    switch (parsed.Kind) {
        case CommandKind.Quit:
            running = false;
            break;

        case CommandKind.Help:
            PrintHelp();
            break;

        case CommandKind.Status:
            Console.WriteLine("[status] server integration in Week 3; local cooldowns will appear there.");
            break;

        case CommandKind.Invalid:
            Console.WriteLine($"[!] {parsed.Error}");
            break;

        case CommandKind.Intent:
            // Parser used Seq=0; rewrite with real counter
            var envelope = parsed.Intent! with { Seq = seq++ };
            await connection.SendAsync(envelope, default);
            Console.WriteLine($"[→] sent {envelope.Action}");
            break;
    }
}

// ───── 7. Shutdown
cts.Cancel();
try { await receiveTask; } catch { }
try { await heartbeatTask; } catch { }
Console.WriteLine();
Console.WriteLine("Bye. go sleep");
await connection.DisposeAsync();
return 0;

// Helpers (local functions)
static string? Format(Envelope env) => env.Type switch {
    MessageTypes.Welcome  => $"[+] joined as {env.ReadPayload<WelcomeMessage>().Role}",
    MessageTypes.Event    => $"[{env.ReadPayload<EventMessage>().Severity}] " +
                             $"t{env.ReadPayload<EventMessage>().Tick} " +
                             $"{env.ReadPayload<EventMessage>().Text}",
    MessageTypes.Alert    => $"[ALERT] {env.ReadPayload<AlertMessage>().Kind}: " +
                             $"{env.ReadPayload<AlertMessage>().Text}",
    MessageTypes.Error    => $"[!] {env.ReadPayload<ErrorMessage>().Code}: " +
                             $"{env.ReadPayload<ErrorMessage>().Text}",
    MessageTypes.RoundEnd => "[ROUND_END] round finished",
    _ => null   // Snapshot / Ping / Pong silent
};

static void PrintHelp() {
    Console.WriteLine();
    Console.WriteLine("Commands:");
    Console.WriteLine("  help                             show this help");
    Console.WriteLine("  status                           local status");
    Console.WriteLine("  syn-flood --rate N [--spoof]     SYN flood WEB:443");
    Console.WriteLine("  poison-dns <domain> <fake-ip>    poison DNS answer");
    Console.WriteLine("  degrade <linkId>                 degrade a link (L1..L8)");
    Console.WriteLine("  quit                             exit");
    Console.WriteLine();
}