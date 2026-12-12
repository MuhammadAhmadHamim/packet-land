using System.Text.Json;
using PacketLand.Core.Messages;
using PacketLand.Core.Model;
using PacketLand.Core.Net;

const int TotalTicks = 60;
const string OutputDir = "src/PacketLand.ClientCore/fixtures/success-round";

var nodes = new[] {
    new NodeView("CLIENT", NodeStatus.Ok),
    new NodeView("R1", NodeStatus.Ok),
    new NodeView("R2", NodeStatus.Ok),
    new NodeView("R3", NodeStatus.Ok),
    new NodeView("FW", NodeStatus.Ok),
    new NodeView("WEB", NodeStatus.Ok),
    new NodeView("DNS", NodeStatus.Ok),
    new NodeView("ATK", NodeStatus.Ok),
};

var links = new[] {
    new LinkView("L1", "CLIENT", "R1", 1, true, 200, 0),
    new LinkView("L2", "R1", "R2", 1, true, 200, 0),
    new LinkView("L3", "R1", "R3", 2, true, 200, 0),
    new LinkView("L4", "R2", "FW", 1, true, 200, 0),
    new LinkView("L5", "R3", "FW", 2, true, 200, 0),
    new LinkView("L6", "FW", "WEB", 1, true, 200, 0),
    new LinkView("L7", "R1", "DNS", 1, true, 200, 0),
    new LinkView("L8", "R1", "ATK", 1, true, 200, 0),
};


var schedule = new[] {
    new Schedule(1, Protocol.Tcp, false, new[]{"CLIENT","R1","R2","FW","WEB"}, 10),  // SYN
    new Schedule(2, Protocol.Tcp, false, new[]{"WEB","FW","R2","R1","CLIENT"}, 20),  // SYN-ACK
    new Schedule(3, Protocol.Tcp, false, new[]{"CLIENT","R1","R2","FW","WEB"}, 30),  // ACK
    new Schedule(4, Protocol.Tcp, false, new[]{"CLIENT","R1","R2","FW","WEB"}, 40),  // GET
    new Schedule(5, Protocol.Tcp, false, new[]{"WEB","FW","R2","R1","CLIENT"}, 50),  // 200 OK
};

// ───── Helper: find the link id between two nodes
string? FindLink(string a, string b) {
    foreach (var l in links)
        if ((l.A == a && l.B == b) || (l.A == b && l.B == a)) return l.Id;
    return null;
}

// ───── Compute a packet's state at a given tick (or null if not on any link)
PacketView? PacketAt(Schedule p, int tick) {
    int pos = tick - p.StartTick;
    if (pos < 0) return null;

    int linkCount = p.Path.Length - 1;
    int totalPositions = linkCount * 2;
    if (pos >= totalPositions) return null;  // arrived

    int linkIndex = pos / 2;
    double progress = (pos % 2) * 0.5;

    string from = p.Path[linkIndex];
    string to   = p.Path[linkIndex + 1];
    string? linkId = FindLink(from, to);
    if (linkId is null) return null;

    return new PacketView(p.Id, linkId, from, to, progress, p.Proto, p.Suspicious, false);
}

// ───── Build the timeline of snapshots
var snapshots = new List<SnapshotMessage>();
for (int t = 0; t < TotalTicks; t++) {
    RoundState round =
        t < 5  ? new RoundState(RoundPhase.Waiting, 0)
      : t < 10 ? new RoundState(RoundPhase.Countdown, 10 - t)
      : t < 55 ? new RoundState(RoundPhase.Running, 120)
      : new RoundState(RoundPhase.Ended, 0);

    var packets = schedule
        .Select(p => PacketAt(p, t))
        .Where(p => p is not null)
        .Select(p => p!)
        .ToList();

    var status =
        t < 10 ? RequestStatus.Idle
      : t < 20 ? RequestStatus.ResolvingDns
      : t < 30 ? RequestStatus.Handshaking
      : t < 50 ? RequestStatus.AwaitingResponse
      : RequestStatus.Succeeded;

    var clientPanel = new ClientPanel(status, 1, t >= 50 ? 800 : null);

    var routerPanel = new RouterPanel(new[] {
        new RouteView("203.0.113.0/24", "R2", 3),
        new RouteView("198.51.100.0/24", "DNS", 1),
        new RouteView("192.0.2.0/24", "ATK", 1),
    });

    var fwRules = new[] {
        new FirewallRuleDto(1, Protocol.Tcp, null, "203.0.113.0/24", 443, false, FirewallAction.Allow, 0),
        new FirewallRuleDto(2, Protocol.Udp, null, "198.51.100.0/24", 53, false, FirewallAction.Allow, 0),
    };
    var firewallPanel = new FirewallPanel(fwRules, FirewallAction.Deny, new FirewallStats(t + 1, 0, 0));

    var dnsCache = t >= 15
        ? new[] { new DnsCacheEntry("example.com", "203.0.113.10", Math.Max(0, 60 - (t - 15)), false) }
        : Array.Empty<DnsCacheEntry>();
    var dnsPanel = new DnsPanel(dnsCache, true, t);

    var attackerPanel = new AttackerPanel(0, Array.Empty<CooldownView>(), 0);

    snapshots.Add(new SnapshotMessage(
        Tick: t,
        Round: round,
        Score: new ScoreView(0, 0),
        Nodes: nodes,
        Links: links,
        Packets: packets,
        Client: clientPanel,
        Router: routerPanel,
        Firewall: firewallPanel,
        Dns: dnsPanel,
        Attacker: attackerPanel));
}

Directory.CreateDirectory(OutputDir);

void WriteRoleFile(RoleType role, string filename) {
    var envelopes = new List<Envelope> {
        Envelope.Create(MessageTypes.Welcome, 1, new WelcomeMessage("P1", role, 100, 120))
    };

    for (int i = 0; i < snapshots.Count; i++) {
        var s = snapshots[i];
        var filtered = s with {
            Client   = role == RoleType.Client   ? s.Client   : null,
            Router   = role == RoleType.Router   ? s.Router   : null,
            Firewall = role == RoleType.Firewall ? s.Firewall : null,
            Dns      = role == RoleType.Dns      ? s.Dns      : null,
            Attacker = role == RoleType.Attacker ? s.Attacker : null,
        };
        envelopes.Add(Envelope.Create(MessageTypes.Snapshot, i + 2, filtered));
    }

    var opts = new JsonSerializerOptions(JsonOptions.Default) { WriteIndented = true };
    File.WriteAllBytes(Path.Combine(OutputDir, filename), JsonSerializer.SerializeToUtf8Bytes(envelopes, opts));
    Console.WriteLine($"Wrote {filename} ({envelopes.Count} envelopes)");
}

WriteRoleFile(RoleType.Client,   "client.json");
WriteRoleFile(RoleType.Router,   "router.json");
WriteRoleFile(RoleType.Firewall, "firewall.json");
WriteRoleFile(RoleType.Dns,      "dns.json");
WriteRoleFile(RoleType.Attacker, "attacker.json");

Console.WriteLine("Done.");

// ───── Packet schedule: each packet travels a path of nodes, 2 ticks per link
record Schedule(long Id, Protocol Proto, bool Suspicious, string[] Path, int StartTick);