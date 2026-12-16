# PacketLand: Architecture

How PacketLand is built, and why. For how to run it see [README.md](README.md). For exact message
formats see [CONTRACT.md](CONTRACT.md). For the point system see [scoring.md](scoring.md).

---

## 1. The one rule

**The server is the boss.**

A client only ever does two things:

1. **Sends intents:** "I want to do this" (`START_REQUEST`, `ADD_RULE`, `SYN_FLOOD`, ...).
2. **Receives state:** the server's version of the truth.

No client changes game state directly, and no client decides anything that affects another player.
Roles, ranges and cooldowns are validated on the server. This is how a real browser works: it asks, and
the server decides what to send back.

---

## 2. Two networks: the real one and the simulated one

PacketLand has two separate "networks", and keeping them apart is the key to understanding it.

| | Real network | Simulated network |
|---|---|---|
| What it is | TCP connections between players and the server, on one PC or across a LAN | The "Internet" inside the game: client, routers, firewall, DNS, web server, links |
| Implemented with | `TcpListener`, `TcpClient`, `NetworkStream` | Plain C# objects inside `World` |
| What travels | Control messages: `JOIN`, `INTENT`, `SNAPSHOT`, ... | Simulated packets (an object whose `Progress` grows each tick) |
| Where | `Net/TcpListenerHost.cs`, `Net/PlayerSession.cs`, `Core/Net/Framing.cs`, `ClientCore/TcpConnection.cs` | `Sim/World.cs`, `Sim/Link.cs`, `Engines/*`, `Roles/*` |

A running game with four GUI windows and the attacker terminal has **one listening socket and five
accepted connections** on port 5000. Each client also uses its own random high port. On one PC you can
check it with `netstat -ano | findstr :5000`: one `LISTENING` and ten `ESTABLISHED` lines (five
connections, each shown from both ends on loopback). When the players are on different PCs, the host
lists the other PCs' addresses instead.

The simulated routers, firewall and links have no sockets at all. A "link" is an object, and a packet
"crossing" it is a number going from 0 to 1.

---

## 3. System at a glance

```text
 GUI window (Client)    ──┐
 GUI window (Router)    ──┤
 GUI window (Firewall)  ──┼── TCP :5000 ──►  PacketLand.Server
 GUI window (DNS)       ──┤                  ┌──────────────────────────────────────┐
 Attacker terminal      ──┘                  │ Net      sessions, framing, heartbeat │
 (same PC or other PCs)                      │ Loop     100 ms tick, phases          │
 Each client sends INTENTs ──────────────►   │ World    packets, links, node devices │
 Each client receives SNAPSHOTs, EVENTs,     │ Engines  routing, firewall, security, │
 ALERTs, ERRORs, ROUND_END ◄──────────────   │          scoring                      │
                                             └──────────────────────────────────────┘
```

### Solution layout

```text
PacketLand/
├─ PacketLand.slnx
├─ Directory.Build.props              shared build settings
├─ README.md  ARCHITECTURE.md  CONTRACT.md  scoring.md  DEMO.md
├─ fixtures/intents/                  recorded scenarios for --simulate
├─ scripts/                           launch.ps1, launch.sh (one PC, LAN host, LAN guest)
├─ src/
│  ├─ PacketLand.Core/                shared by everyone (the contract)
│  │   Model/      Packet, Enums, Ipv4Cidr, NodeIds
│  │   Messages/   Envelope, Join, Intents, Snapshots, Events, FirewallRuleDto
│  │   Net/        Framing, JsonOptions
│  ├─ PacketLand.Server/
│  │   Net/        TcpListenerHost, PlayerSession, SessionManager
│  │   Sim/        GameLoop, World, WorldBuilder, Topology, Link, SimServer,
│  │               TrafficGenerator, ClientNode, AttackerNode, SnapshotBuilder,
│  │               HeadlessRunner, Scenario, RoundStats
│  │   Roles/      ClientRole, RouterRole, FirewallRole, DnsServerRole, AttackerRole
│  │   Engines/    RoutingEngine, RoutingTable, Forwarder, FirewallEngine, FirewallRule,
│  │               TokenBucketSet, RollingWindow, SecurityEngine, ScoringEngine
│  │   Dns/        DnsResolver
│  │   Tcp/        TcpConnectionManager
│  │   Trace/      EventLog, PacketTrace
│  │   Config/     topology.json
│  ├─ PacketLand.ClientCore/          IServerConnection, TcpConnection, MockConnection,
│  │                                  ConnectionOptions, fixtures
│  ├─ PacketLand.Client/              Avalonia GUI
│  └─ PacketLand.AttackerCli/         terminal attacker
├─ tests/                             Core, Server, ClientCore, AttackerCli test projects
└─ tools/GenerateFixtures/            writes the recorded client fixtures
```

---

# Part 1: The server

## 4. Threads, channels and the tick

```text
 socket ─► PlayerSession.ReadLoop ─► SessionManager.OnEnvelope
                                        ├─ PING   → PONG immediately
                                        ├─ JOIN   → role assignment (under a lock)
                                        └─ INTENT → Channel<PendingIntent>  (unbounded)
                                                         │
                          GameLoop, every 100 ms         ▼
                            1. DrainIntents  → World.Dispatch (validate, then the role acts)
                            2. AdvancePhase  → World.Step() while the phase is Running
                            3. Broadcast     → events, alerts, one snapshot per role
                                                         │
 socket ◄─ PlayerSession.WriteLoop ◄─ Channel<Envelope>  ▼  (bounded 256, drop oldest)
```

- **One sequential loop owns all game state.** Socket tasks never touch the world: they only queue
  intents. So there are no locks inside the simulation, and no data races.
- **One writer task per connection** is the only code that writes to that socket, so frames can never
  interleave. A slow client loses its oldest queued snapshots instead of stalling the server.
- A **15 s idle timeout** drops silent connections. Clients keep alive with `PING` every 5 s.
- A tick that throws is logged and skipped, so one bug cannot kill the server.
- The listener binds to `--bind`: `127.0.0.1` accepts this PC only, `0.0.0.0` accepts every PC that can reach it.

### Phases

| Phase | Lasts | What happens |
|---|---|---|
| Waiting | until all 5 roles joined | Snapshots flow, intents are rejected with `ROUND_NOT_RUNNING` |
| Countdown | 5 s | If a player leaves, back to Waiting |
| Running | up to 120 s | `World.Step()` runs each tick. The round ends on the first outcome. |
| Ended | for the rest of the run | `ROUND_END` sent once, snapshots keep flowing |

The world only advances during **Running**, so nothing happens in the lobby or the countdown.

---

## 5. The world and its parts

`World` owns every packet, the routing tables, the event log and the round outcome. It knows no game
rules itself. Game rules live in parts that plug in through three small interfaces:

| Interface | Meaning | Implemented by |
|---|---|---|
| `INodeHandler` | "I am the device at this node": `Receive(packet)` | `ClientNode`, `DnsServerRole`, `FirewallRole`, `SimServer`, `AttackerNode` |
| `IPlayerRole` | "I am a player's role": handles intents, fills that player's panel | `ClientRole`, `RouterRole`, `FirewallRole`, `DnsServerRole`, `AttackerRole` |
| `ITickable` | "Do something every tick" | `ClientRole`, `DnsServerRole`, `SimServer`, `TrafficGenerator`, `AttackerRole`, `SecurityEngine` |

`WorldBuilder` is the single place that lists the cast. R1, R2 and R3 have no handler: they simply forward
packets by their routing table, which is why a router player can influence R1 only through link settings.

### Life of a packet

1. A role or device creates it with `World.NewPacket(...)` and sends it with `World.Send(node, packet)`.
2. `Forward` looks up the next hop (longest-prefix match), decrements TTL, checks the link is up, and rolls
   the seeded dice for link loss. Any failure becomes a **drop** with a reason.
3. Each tick, `MovePackets` advances every packet along its link (`1 / latencyTicks`).
4. At progress 1 the packet **arrives**: the `PacketArrived` hook fires (the security engine watches it), then
   the node's handler receives it, or, for a plain router, `Forward` is called again.
5. A handler can consume the packet, reply with a new one, or forward it.
6. A dropped packet stays in the list for exactly one more snapshot (so clients can fade it), then disappears.

### Subsystems

| Subsystem | File | What it does |
|---|---|---|
| Topology | `Sim/Topology.cs`, `Link.cs`, `Config/topology.json` | The map: 8 nodes, 8 links with cost, latency, up/down, loss |
| Routing | `Engines/RoutingEngine.cs`, `RoutingTable.cs`, `Forwarder.cs` | Dijkstra with deterministic tie-breaks; longest-prefix-match lookup on numeric CIDR; TTL |
| DNS | `Dns/DnsResolver.cs`, `Roles/DnsServerRole.cs` | Zone, 30 s cache, poisoning (70% off / 10% with validation), validation delay |
| TCP | `Tcp/TcpConnectionManager.cs`, `Sim/SimServer.cs` | Half-open connection table (100 slots, 3 s timeout); a full table drops new SYNs |
| Firewall | `Engines/FirewallEngine.cs`, `FirewallRule.cs`, `TokenBucketSet.cs` | Stateless, ordered, first match wins, default deny, newest rule on top, token-bucket rate limits |
| Security | `Engines/SecurityEngine.cs` | Flood, DNS-anomaly and link alerts; the packet `suspicious` flag; the attacker's risk meter |
| Traffic | `Sim/TrafficGenerator.cs` | Two legitimate connections per second, so the firewall has real users to protect or harm |
| Attacks | `Roles/AttackerRole.cs` | SYN flood, DNS poisoning, link degrade, with cooldowns |
| Scoring | `Engines/ScoringEngine.cs` | See [scoring.md](scoring.md) |
| Trace | `Trace/EventLog.cs`, `PacketTrace.cs` | Timeline plus drop counts grouped by place, reason and detail |

**The firewall is stateless.** It judges each packet alone. So the baseline rules allow web traffic in
both directions (rule 1: TCP to the web server on port 443, rule 2: TCP coming from the web server).
Deleting rule 2 breaks the handshake, which is a deliberate lesson.

**Every flood SYN takes a backlog slot** because each has its own flow id. An unfiltered flood fills all
100 slots in about 3 s at 300 SYN/s, and the client's SYN is dropped with `BacklogFull`.

---

## 6. The intent pipeline

Every intent passes the same checks, in the same order, in `World.Dispatch`. The real game loop and the
headless runner both call it, so they can never disagree.

1. Known action? (`UNKNOWN_ACTION`)
2. Allowed for the sender's role? (`NOT_YOUR_ACTION`)
3. Is the round running? (`ROUND_NOT_RUNNING`)
4. The role validates ranges and state (`OUT_OF_RANGE`, `ON_COOLDOWN`)
5. A malformed payload becomes `BAD_PAYLOAD`

Successful intents get **no reply**. Their effect shows up in the next snapshot, and in the event log.

---

## 7. Information hiding

The server enforces who may see what, so data a player must not see never leaves the server.

| Mechanism | Effect |
|---|---|
| One panel per snapshot | Only the receiver's own role panel is filled. The attacker never receives firewall rules. |
| Packet filtering per role | Each role sees only the packets on its own links (see CONTRACT.md). |
| `Truth` label | `Packet.Truth` (`Legit` or `Attack`) is `[JsonIgnore]` and is used for scoring and the final trace only. The simulation never behaves differently for attack and legitimate packets. |
| Event audiences | Defenders never see "SYN flood started". The attacker never sees defender events or alerts. |
| `suspicious` flag | Derived from a heuristic ("unknown sender during a flood"), never from ground truth |

---

## 8. Determinism and headless runs

All randomness comes from one `Random` seeded by `--seed`, and every iteration order is explicit (sorted
ids, ordinal string comparisons). So the same seed and the same intents at the same ticks always give the
same game. `EventLog.Fingerprint()` hashes the whole timeline, which turns "it behaves the same" into a test.

`--simulate FILE` plays a recorded scenario (`fixtures/intents/*.json`) through the real world and
dispatcher with no sockets or timers. A full 120 s round runs in a few seconds. The recorded scenario is a
test fixture: it replays typed commands and is not a player.

---

# Part 2: The clients

## 9. Three programs

```text
┌────────────────────────────────────────────┐
│ PacketLand.Client (Avalonia GUI)           │
│ Four windows at once, one per defender     │
│   ┌────────┐ ┌────────┐ ┌────────┐ ┌─────┐ │
│   │ Client │ │ Router │ │Firewall│ │ DNS │ │
│   └────────┘ └────────┘ └────────┘ └─────┘ │
├────────────────────────────────────────────┤
│ PacketLand.AttackerCli                     │
│ One terminal:  packetland-attacker>        │
├────────────────────────────────────────────┤
│ PacketLand.ClientCore                      │
│ Shared networking, no UI. Used by both.    │
└────────────────────────────────────────────┘
                     │  TCP :5000
                     ▼
               PacketLand.Server
```

The GUI and the terminal use different UI frameworks, can run on different machines, and still share the
same networking code through `ClientCore`.

## 10. One plug, two shapes

The whole client-to-server contract is one interface:

```csharp
public interface IServerConnection : IAsyncDisposable
{
    Task ConnectAsync(CancellationToken ct);
    Task SendAsync(Envelope envelope, CancellationToken ct);
    Task<Envelope?> ReceiveAsync(CancellationToken ct);   // null = disconnected
}
```

| Implementation | What it does | Used for |
|---|---|---|
| `TcpConnection` | A real TCP socket to the server | Live play, integration tests |
| `MockConnection` | Replays a recorded JSON file, one message per 100 ms | Offline development, UI tests, demos |

`RoleViewModel` never knows which one it has. That is what made it possible to build the whole UI before
the server existed. Switching is one line in `RoleWindow.axaml.cs`, driven by `--use-fixtures`.

### Where the server address comes from

`ConnectionOptions` (in `ClientCore`) reads `--host` and `--port` from the process's own command line, once,
and both clients use it:

```csharp
new TcpConnection(ConnectionOptions.Current.Host, ConnectionOptions.Current.Port)
```

- Defaults are `127.0.0.1` and `5000`, so the one-PC setup needs no flags.
- Flag names are not case sensitive, and `--host=value` works too. Other flags are ignored by this parser,
  because each program reads its own (`--roles`, `--use-fixtures`).
- A bad value prints an error and exits with code 2, instead of crashing later with a socket error.
- It lives in `ClientCore` so the GUI and the terminal read the address the same way, and it is unit-tested
  without any UI (`ConnectionOptionsTests`).

## 11. Message flow

```text
 CLIENT                          SERVER
 ConnectAsync() ───────────────►
 JOIN {name, role} ────────────►  validate role, check it is free
                  ◄──────────────  WELCOME {playerId, tickMs, roundSeconds}
                  ◄──────────────  SNAPSHOT x10 per second (all roles, role-filtered)
 ── Countdown, then Running ──
 INTENT (button click) ────────►  validate, apply
                  ◄──────────────  SNAPSHOT (new state) / EVENT / ALERT / ERROR
 PING every 5 s ───────────────►
                  ◄──────────────  PONG
 ── round over ──
                  ◄──────────────  ROUND_END {delivered, reason, scores, trace}
```

Every message is an envelope `{ "v":1, "type":..., "seq":..., "action":..., "payload":... }`, framed on the
wire as a 4-byte big-endian length followed by UTF-8 JSON. TCP is a byte stream, so framing is what tells the
receiver where one message ends. The exact format is in [CONTRACT.md](CONTRACT.md).

## 12. Snapshots and `ActivePanel`

Ten times per second every client receives a snapshot of everything it may see: tick, round state, live
score, nodes, links, packets, and **exactly one role panel** (the receiver's own). The view model exposes
that panel as `ActivePanel`, and Avalonia's `DataTemplate` matching chooses the right view automatically:

```xml
<ContentControl Content="{Binding ActivePanel}">
  <ContentControl.DataTemplates>
    <DataTemplate DataType="msg:ClientPanel"><views:ClientView /></DataTemplate>
    <DataTemplate DataType="msg:RouterPanel"><views:RouterView /></DataTemplate>
    <DataTemplate DataType="msg:FirewallPanel"><views:FirewallView /></DataTemplate>
    <DataTemplate DataType="msg:DnsPanel"><views:DnsView /></DataTemplate>
  </ContentControl.DataTemplates>
</ContentControl>
```

One generic window therefore becomes four different role windows with no `if/else` on the role.

Snapshots are stateless: each one is the complete current state. If one is lost, the next one, 100 ms later,
fixes everything. This is the same approach as real-time multiplayer games.

## 13. Smooth animation by extrapolation

The server sends 10 snapshots per second, but the screen redraws about 60 times per second. Redrawing only
on arrival would make packets jump. Between snapshots the canvas estimates each packet's position:

```text
rendered_progress = clamp(last_progress + elapsed_since_snapshot / link_latency, 0, 1)
```

When a new snapshot arrives, the baseline resets to the server's value. A packet finishing one link appears
at the start of the next link, which is the same node, so it appears to glide through. The code is the packet loop in
`Controls/TopologyCanvas.cs` plus a 16 ms `DispatcherTimer` that triggers redraws. Extrapolation is used
(not interpolation) because the next position is not known until 100 ms later, which is too late to render.

## 14. The view model and where the buttons live

Each window has one `RoleViewModel`, the "brain" of the window:

- connects through the injected `IServerConnection`, sends `JOIN`, runs the receive loop;
- turns each message type into properties (snapshot, phase, score), log lines, error text or the round-end panel;
- exposes one **command per button**, each of which sends an intent;
- runs the 5-second heartbeat;
- serializes every send behind a lock, so a heartbeat and a click can never interleave bytes on the socket;
- knows the server address only to display it (`ServerAddress`, shown as `Server: host:port`) and to
  explain connection failures ("Could not stay connected to 192.168.1.20:5000 ...").

It does not know whether the connection is mock or TCP, and it knows nothing about layout or colours.
`RoleWindow.axaml.cs` creates the connection, creates the view model, sets it as the `DataContext` and
starts its loop. This is the MVVM pattern: logic and presentation are separate, so view models are testable
without opening a window.

**All buttons sit in `RoleWindow`'s side column, not inside the per-role views.** The panel views are rebuilt
whenever `ActivePanel` changes, which is ten times per second, so a button placed inside one could be
recreated in the middle of a click. The side column is never rebuilt. The per-role views are display-only.

## 15. Heartbeat

The server closes any connection silent for 15 s. Clients send `PING` every 5 s, which leaves a 3x margin so
a single lost or delayed ping cannot kill the session. The server replies `PONG` with the same `seq`.
If this breaks, sessions die after 15 s, the most common cause of "my client keeps disconnecting". Over
Wi-Fi the same margin absorbs short network hiccups.

## 16. Fixtures

A fixture is a JSON file that looks like a recorded server session (`WELCOME` plus about 60 snapshots) for
each role, in `src/PacketLand.ClientCore/fixtures/success-round/`. They exist for three reasons: the UI
could be built before the server was ready, iteration is instant, and edge cases are reproducible. They are
written by `tools/GenerateFixtures` (`dotnet run --project tools/GenerateFixtures`). They are a
development tool, not game state: real server snapshots (use `--dump-snapshots`) are the reference for
alerts, events and live scores.

---

# Part 3: Together

## 17. Running on several PCs

Nothing in the game logic knows how many PCs are involved. The only differences are addresses:

| Piece | One PC | Several PCs |
|---|---|---|
| Server listens on | `127.0.0.1` (loopback only) | `0.0.0.0` (`--bind` or the launcher's `-Lan`) |
| Clients connect to | `127.0.0.1:5000` (the default) | The host's LAN address: `--host 192.168.1.20 --port 5000` |
| Who starts the round | Automatically, when five roles have joined | The same: roles may come from any PC |

Why this works without further changes:

- **The server owns the only clock.** Players send intents and receive snapshots, so there is nothing to
  synchronise between PCs and no player can run ahead of another.
- **Messages are small.** A snapshot is a few KB at 10 per second, which any LAN handles easily.
- **The protocol is self-contained.** Version, framing and role validation are all in the messages, so a
  client on another machine behaves exactly like one on the same machine. The only requirement is that every PC
  runs the same commit, so the message types match.

What the operator must handle (all environmental, none of it code): the host's firewall must allow the port,
the network must allow PC-to-PC traffic, and each role may be held by only one connection (`ROLE_TAKEN`
otherwise). The launcher scripts have `-Lan` and `-Join` modes for this, and the server prints the addresses
other PCs should use when it is started with `--bind 0.0.0.0`.

## 18. Testing

| Layer | Examples |
|---|---|
| Unit | CIDR matching (the `10.1.10.5` bug is a permanent test), longest-prefix match, Dijkstra, TTL loops, token bucket, rolling window, DNS cache and poisoning, SYN backlog, scoring formulas, `--host` / `--port` parsing |
| Component | World flows without sockets (`WorldHarness`): clean round, reroute, poisoned DNS, firewall breakage, flood defence |
| Integration | Real sockets (`TestServer` and `HarnessClient`): join, role isolation, bad input, disconnects, a complete flooded round |
| Scenario | `--simulate` fixtures: determinism (same seed, same fingerprint), balance (three defences, three clearly different scores), frame-size limit under a spoofed flood |

## 19. Key design decisions

| Decision | Reason |
|---|---|
| Authoritative server, intents only | Cheating is impossible, and there is one source of truth |
| One sequential game loop | No locks inside the simulation, and it is deterministic |
| Snapshots instead of per-packet events | Stateless clients, self-healing after a lost message |
| Filter on the server, not the client | Hidden data never reaches a player who must not see it |
| Stateless firewall with an explicit return rule | Simple, and a real-world lesson |
| Humans for every role, no bots | The project is about networking, not AI. Timing and balance come from rules. |
| `IServerConnection` abstraction | Mock and TCP are interchangeable, so the UI was built before the server |
| One shared `ConnectionOptions` | Both clients read the server address the same way, and it is testable without a UI |
| Fixed topology with two routes to the server | The router always has a real choice when a link is degraded |
| Seeded randomness | Reproducible games, bugs and balance checks |

## 20. Known limitations

- One round per server run. Restart the server for another round.
- No reconnect: a disconnected role is freed and the window must be reopened.
- No authentication or encryption: use trusted networks only.
- One topology, one domain, one request per round.
- A snapshot lists at most 200 packets, with the player's own request first.

## 21. Where to read the code

1. `CONTRACT.md`, then `Core/Messages/` and `Core/Model/`
2. `Server/Net/` (sockets), then `Server/Sim/GameLoop.cs` and `World.cs`
3. `Server/Sim/WorldBuilder.cs` (the cast), then a role such as `Roles/FirewallRole.cs`
4. `Server/Engines/` (routing, firewall, security, scoring)
5. `ClientCore/IServerConnection.cs`, `ConnectionOptions.cs`, `TcpConnection.cs`, `MockConnection.cs`
6. `Client/ViewModels/RoleViewModel.cs`, `RoleWindow.axaml`, `Controls/TopologyCanvas.cs`
7. `AttackerCli/Program.cs` and `CommandParser.cs`