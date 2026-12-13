# PacketLand Client — Architecture

This document explains **how the client is built** and **why**.

It's written so that:

- The **server developer** can understand exactly what the client expects
  from the server, without reading client code.
- Future maintainers can understand the structure before diving in.
- Anyone joining the project can get a mental model in 20 minutes.

---

## The one rule

**The server is the boss.**

Every client on the network only ever does two things:

1. **Sends intents** — "I want to do this" (e.g. `START_REQUEST`, `SET_LINK_STATE`)
2. **Receives state** — the server's version of truth

**No client ever changes game state directly.**
**No client ever makes a decision that affects other players.**

This is the same rule as a real internet: your browser asks a server for
a page; the server decides what to send; your browser renders it.

This is why the game cannot be cheated. Roles are validated server-side.
Cooldowns are enforced server-side. All the truth lives in one place —
on the server.

---

## The three programs

There are three separate programs on the client side. They all talk to
the same server, but they serve different players.

```
┌─────────────────────────────────────────────┐
│                                             │
│   PacketLand.Client (Avalonia GUI)          │
│                                             │
│   Four windows open at once, one per role   │
│   ┌──────────┐  ┌──────────┐                │
│   │  Client  │  │  Router  │                │
│   └──────────┘  └──────────┘                │
│   ┌──────────┐  ┌──────────┐                │
│   │ Firewall │  │   DNS    │                │
│   └──────────┘  └──────────┘                │
│                                             │
├─────────────────────────────────────────────┤
│                                             │
│   PacketLand.AttackerCli                    │
│                                             │
│   One terminal window                       │
│   packetland-attacker> syn-flood --rate 80  │
│                                             │
├─────────────────────────────────────────────┤
│                                             │
│   PacketLand.ClientCore                     │
│                                             │
│   Shared networking library — no UI         │
│   Used by both programs above               │
│                                             │
└─────────────────────────────────────────────┘
                     │
                     │  TCP (port 5000)
                     │
                     ▼
              ┌──────────────┐
              │    Server    │
              │  (teammate)  │
              └──────────────┘
```

**Why three programs instead of one?**

- The GUI and the CLI have different UI frameworks (Avalonia vs. plain console).
- They can run in different processes (so attacker can run on a different machine, in theory).
- The shared **ClientCore** library means both programs use the *same
  networking code* — no duplication, no drift.

---

## The most important idea: one plug, two shapes

Here is the entire networking contract between the client and the server.

It is a single C# interface:

```csharp
public interface IServerConnection : IAsyncDisposable
{
    Task ConnectAsync(CancellationToken ct);
    Task SendAsync(Envelope envelope, CancellationToken ct);
    Task<Envelope?> ReceiveAsync(CancellationToken ct);
}
```

Three methods:

- **`ConnectAsync()`** — open the connection
- **`SendAsync(envelope)`** — send a message to the server
- **`ReceiveAsync()`** — wait for the next message, return `null` on disconnect

That's it. **Every client interaction goes through this interface.**

There are **two implementations**:

### `MockConnection` — plays back a recorded file

Reads a JSON file containing a list of envelopes. Each call to
`ReceiveAsync` returns the next one, 100 ms apart. Feels like a real server
but nothing is live.

**Used for:**
- Offline development
- Automated UI testing
- Demos without a server
- Simulating edge cases the real server can't yet produce

### `TcpConnection` — the real thing

Opens an actual TCP socket to the server. Every `SendAsync` writes real bytes
to the network. Every `ReceiveAsync` reads real bytes back.

**Used for:**
- Live gameplay
- Integration testing

### Why this matters

**The client apps do not know which implementation they're using.**

The `RoleViewModel` calls `_connection.SendAsync(...)` and
`_connection.ReceiveAsync(...)` — same code either way. The connection object
is created once in `RoleWindow.axaml.cs` and injected into the view model.

**Switching between mock and TCP is one line:**

```csharp
// In RoleWindow.axaml.cs:
var connection = useFixtures
    ? new MockConnection(FixtureLoader.LoadBundled($"success-round/{role}.json"))
    : new TcpConnection("127.0.0.1", 5000);
```

That's the entire difference between offline and online modes.
You can toggle it with the `--use-fixtures` command-line flag.

This is what makes client development possible before the server is ready.
You build against fixtures. When the server is ready, one line swaps.

---

## How the client talks to the server

The basic message flow, in order:

```
 CLIENT                       SERVER                   ALL CLIENTS
 ────────                     ────────                 ────────────
 ConnectAsync() ─────────────►
                              (accepts, creates session)

 JoinMessage ────────────────►
                              (validates role)
                              (checks if role is free)
                              (assigns player ID)
                              ◄──── WelcomeMessage ──── (only this client)

                              ◄──── Snapshot (10/sec) ── (all clients)
                              ◄──── Snapshot ────────────
                              ◄──── Snapshot ────────────
                              ...

 ─── ROUND RUNNING ───

 Intent (START_REQUEST) ────►
                              (validate role permission)
                              (validate payload ranges)
                              (apply intent)
                              (rebuild state)
                              ◄──── Snapshot (updated) ─── (all clients)

 Ping ───────────────────────► (every 5 seconds — keeps session alive)
                              ◄──── Pong ──────────────────

 ─── ROUND ENDED ───

                              ◄──── RoundEndMessage ───── (all clients)

 Disconnect ◄─────────────────
```

### Every message goes in an "envelope"

An envelope is a small wrapper around the payload:

```json
{
  "v": 1,
  "type": "SNAPSHOT",
  "seq": 42,
  "payload": { ... actual data ... }
}
```

- `v` — protocol version (always 1 in v1)
- `type` — what kind of message (`JOIN`, `SNAPSHOT`, `INTENT`, `PING`, etc.)
- `seq` — client's sequence number, echoed back for correlation
- `payload` — the actual data, structure depends on `type`

On the wire, an envelope is framed with a 4-byte big-endian length prefix:

```
[4 bytes: length N] [N bytes: UTF-8 JSON]
```

TCP is a stream, so we need framing to know where one message ends and
the next begins.

**The exact wire format is in `CONTRACT.md`. Read that before implementing
any server-side message handling.**

---

## What a snapshot contains

Ten times per second, the server broadcasts a snapshot to every connected
client. A snapshot has everything a client needs to draw the current state:

```csharp
public sealed record SnapshotMessage(
    long Tick,                          // tick counter
    RoundState Round,                   // phase + seconds left
    ScoreView Score,                    // defenders vs attacker
    IReadOnlyList<NodeView> Nodes,      // 8 network nodes
    IReadOnlyList<LinkView> Links,      // 8 links with cost/state/latency
    IReadOnlyList<PacketView> Packets,  // packets currently in flight
    ClientPanel? Client,                // ONLY if the receiver is Client
    RouterPanel? Router,                // ONLY if the receiver is Router
    FirewallPanel? Firewall,            // ONLY if the receiver is Firewall
    DnsPanel? Dns,                      // ONLY if the receiver is DNS
    AttackerPanel? Attacker);           // ONLY if the receiver is Attacker
```

**Important: exactly one panel is non-null.**

When the server sends a snapshot to the Client player, `Client` is filled,
everything else is `null`. When it sends to the Router player, `Router` is
filled, everything else is `null`.

**Why?** Because each role should only see what it's allowed to see.
The attacker should not see the firewall's rule list. The client should not
see the router's route table. Filtering server-side (not client-side) keeps
players honest — the data they shouldn't see never leaves the server.

**The client uses `ActivePanel`** (a computed property) to pick whichever
panel is non-null and render it. That's the mechanism that turns a single
generic window into four visually different role windows.

---

## How packets animate smoothly

The server sends 10 snapshots per second. That's one every **100 ms**.

But the screen refreshes **60 times per second**. That's every **16 ms**.

If we only redrew when a snapshot arrived, packets would appear to
**teleport** — jump 6 frames' worth of movement at once, six times a second.
The result is choppy.

**The fix: extrapolation.**

Between snapshots, the client *guesses* where each packet should be right now,
based on:

- **The last known progress** — from the most recent snapshot
- **The time since that snapshot arrived** — measured locally
- **The link's latency** — from the snapshot's link data

The formula:

```
rendered_progress = clamp(
    last_known_progress + (elapsed_time / link_latency),
    0.0, 1.0
)
```

A packet at 50% of a link, 100 ms after the snapshot, gets rendered at
roughly 75%. When the next snapshot arrives, we reset the baseline to whatever
the server says, and continue extrapolating from there.

**Why this works smoothly:**

When a packet "completes" a link (reaches progress 1.0), it appears at
the start of the next link on the next snapshot (progress 0.0). Both positions
are the same *physical point* — the node where the two links meet. So the
packet appears to glide across the node without a jump.

This is a standard technique used in real-time games and network
visualizers. It's what makes 10 Hz data feel like 60 Hz motion.

**Where this is implemented:** `src/PacketLand.Client/Controls/TopologyCanvas.cs`,
in the packet-rendering `foreach` loop, and the `DispatcherTimer` that fires
every 16 ms to trigger `InvalidateVisual()`.

---

## What fixtures are (and why they exist)

A **fixture** is a JSON file that looks exactly like a recorded server session.

```
src/PacketLand.ClientCore/fixtures/success-round/
    client.json
    router.json
    firewall.json
    dns.json
    attacker.json
```

Each file contains:
- 1 `WELCOME` message
- ~60 `SNAPSHOT` messages, one per simulated tick

The `client.json` has packets and a filled `Client` panel. The `router.json`
has packets and a filled `Router` panel (route table). Same topology and packet
motion, different panel content per role.

### Why they exist

**Three reasons:**

1. **The server wasn't ready.** The client side needed *something* to display.
   If we waited for the server to send real packets, we couldn't build the UI
   at all. Fixtures let us build and test the entire client offline.

2. **Fast iteration.** Changing a UI element is instant when you can see
   the same data replay over and over. You don't wait for a round to complete
   or a server to start. You click "run" and see the changes.

3. **Testability.** Fixtures make edge cases reproducible. Want to see what
   happens during a SYN flood? Add those packets to the fixture. Want to
   see a DNS-poisoned response? Add those packets. The UI handles them all
   *before* the real server can produce them.

### How they're generated

The `tools/GenerateFixtures` project is a small console app that writes them.

It defines:
- The topology (nodes, links)
- A **packet schedule** — each packet has an id, a path (list of nodes),
  a protocol, and a start tick
- A simple rule: 2 ticks per link, progress 0.5 each tick

Then it loops tick 0 → 59, computes which packets are where, and writes
five JSON files.

### How to regenerate

```bash
dotnet run --project tools/GenerateFixtures
```

Overwrites the five files. Commit the new versions.

### When to touch them

- **When adding a new scenario** — e.g. a SYN flood scene where many packets
  appear at once. Add it to the schedule, regenerate.
- **When the message format changes** — update `Envelope.cs` or `SnapshotMessage.cs`,
  regenerate to stay in sync.
- **When you want to test a specific visual edge case** — e.g. a link down
  (dashed line), a suspicious packet (red dot).

---

## The view model pattern

Each window has one **view model** — a `RoleViewModel` instance. This is the
"brain" of the window.

**Responsibilities:**

- Hold the current state (snapshot, phase, tick, score)
- Run the receive loop (get messages from the connection)
- Run the heartbeat (send PING every 5 seconds)
- Send intents (when the player clicks a button)
- Handle incoming errors (display `ErrorMessage` briefly)
- Handle RoundEnd (display the summary panel)

**What it does NOT do:**

- Know whether the connection is mock or TCP
- Know about UI controls, colors, or layout
- Talk directly to the network or the file system

**The separation:** The `RoleViewModel` holds state. The XAML views bind to
that state. The `RoleWindow.axaml.cs` wires them together:

```csharp
var connection = CreateConnectionFor(role);      // either MockConnection or TcpConnection
_viewModel = new RoleViewModel(role, connection); // inject dependency
DataContext = _viewModel;                        // bind XAML to view model
_ = _viewModel.RunAsync();                       // start background loop
```

This pattern is called **MVVM** (Model-View-ViewModel). It's a standard way
of organizing UI code so that logic and presentation are separate.

**Benefits:**
- View models are testable without opening windows
- Views can be redone without touching logic
- Multiple views can share one view model (or vice versa)

---

## The DataTemplate trick

The window needs to display a different panel for each role. The Client sees
`ClientPanel`, the Router sees `RouterPanel`, etc.

**The naive approach** would be:

```csharp
if (role == "Client") Show(new ClientView());
else if (role == "Router") Show(new RouterView());
else if (role == "Firewall") Show(new FirewallView());
else if (role == "DNS") Show(new DnsView());
```

That's fine, but it hardcodes every role. Add a new role, you edit this code.

**Avalonia's `DataTemplate` approach** does it declaratively:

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

Avalonia reads `ActivePanel` (whichever one is non-null). It looks at the
**runtime type** of that object. It matches against the `DataType` of each
`DataTemplate`. The matching template renders.

**Why this is better:**

- **No `if/else`** — pattern matching is done by the framework
- **Extensible** — add a new panel type, add a new `DataTemplate`, done
- **Type-safe** — `x:DataType` on each template ensures bindings are checked
  at compile time

The `ActivePanel` property in the view model is what drives this:

```csharp
public object? ActivePanel =>
    Snapshot?.Client is not null   ? Snapshot.Client :
    Snapshot?.Router is not null   ? Snapshot.Router :
    Snapshot?.Firewall is not null ? Snapshot.Firewall :
    Snapshot?.Dns is not null      ? Snapshot.Dns :
    null;
```

This returns the **one panel that's non-null** in the current snapshot.
The `ContentControl` renders the matching view.

---

## The heartbeat

The server has an idle timeout — 15 seconds of silence means "this client
is dead, close the connection." This is standard network hygiene.

But the client wants to stay connected even when it has nothing to say.
The user might be thinking. The round might be slow. There's no reason to
send a message every 15 seconds unless we're forced to.

**The solution: a heartbeat.**

The client sends a `PING` message every **5 seconds**. The server replies with
`PONG`. This keeps the session "active" from the server's point of view, even
when the client is doing nothing.

**Why 5 seconds and not 14?**

If we set the interval to 14 seconds, one lost ping (network blip, GC pause,
process scheduling delay) would kill the connection. **5 seconds gives a 3x
margin.** Two more pings arrive before the 15-second timeout would fire.

**Where it's implemented:** `RoleViewModel.HeartbeatAsync()` and the
equivalent in `AttackerCli/Program.cs`. Both start a background task that
loops forever (until cancelled) doing `Task.Delay(5000)` then `SendAsync(PING)`.

**What happens on disconnect:** The receive loop sees `null` from
`ReceiveAsync`. The loop exits. The `finally` block sets `StatusLine = "Disconnected"`.
The heartbeat task also cancels (it's on the same `CancellationTokenSource`).
Clean shutdown.

---

## What the server developer needs to know

If you're building the server, here is everything the client expects from you.

### 1. Message format

Follow `CONTRACT.md` exactly. Specifically:

- **Framing:** 4-byte big-endian length prefix, then UTF-8 JSON.
  Reject frames over 64 KB.
- **Property names:** camelCase (`"linkId"`, `"roundSeconds"`, `"refSeq"`).
- **Enums:** serialized as **strings**, not numbers.
  `"Tcp"` not `0`. `"Running"` not `2`. `"Allow"` not `0`.
- **Nulls omitted:** Do not send `"action": null` or `"payload": null`.
  Absent fields are the convention.

### 2. Snapshot cadence

**10 snapshots per second** (every 100 ms tick). The client's animation
extrapolation assumes ~100 ms between snapshots. Slower is fine (client will
extrapolate further), but it starts looking choppy past ~200 ms.

### 3. Panel filtering

**Exactly one panel per snapshot must be non-null.** The receiver's own role.
All other panels must be `null`.

**Why this matters:** The client's `ActivePanel` picks the first non-null panel.
If you leave two panels filled (or zero), the client shows nothing, or shows
the wrong view.

### 4. Truth is server-only

The `Packet` record has a `Truth` field (`Legit` or `Attack`). **This never
goes on the wire.**

The wire message is `PacketView`, which has only `Suspicious` (a boolean
derived from detection heuristics). Suspicious can be `true` or `false` — the
client uses it to color the packet red vs. its protocol color.

If you accidentally serialize `Truth`, the client can't do anything with it
(it's `[JsonIgnore]` on the record). But it also creates a security leak —
clients shouldn't be able to tell truth from suspicion.

### 5. Intents to implement

The client already sends these. The server just needs to handle them.

**Client role:**
- `START_REQUEST` — begin the round's request for a domain
- `RETRY` — retry a failed request

**Router role:**
- `SET_LINK_COST` — change a link's routing cost (already wired in `GameLoop.Execute`)
- `SET_LINK_STATE` — bring a link up or down (already wired)

**Firewall role:**
- `ADD_RULE` — add a firewall rule
- `REMOVE_RULE` — remove a rule by ID
- `SET_DEFAULT` — change default policy (Allow / Deny)

**DNS role:**
- `FLUSH_CACHE` — clear the DNS cache
- `SET_VALIDATION` — enable or disable validation

**Attacker role:**
- `SYN_FLOOD` — flood a target with SYN packets
- `POISON_DNS` — poison a DNS entry
- `DEGRADE_LINK` — degrade a link's latency and loss

### 6. Errors

The client expects `ErrorMessage` payloads for rejected intents. Fields:

- `Code` — one of the standard codes (`ROUND_NOT_RUNNING`, `OUT_OF_RANGE`, etc.)
- `Text` — human-readable message
- `RefSeq` — the sequence number of the intent that failed

The client displays them for 3 seconds, then clears. No correlation beyond
that — the client can't tell which intent failed if two are sent in quick
succession. That's fine; errors are rare.

### 7. Heartbeat

The client sends `PING` every 5 seconds. **Reply `PONG` with the same `seq`.**
The server already does this in `SessionManager.OnEnvelope`.

If you break `PONG`, sessions die at 15 seconds. This is by far the most
common cause of "why does my client keep disconnecting" bugs.

### 8. Round end

When the round timer expires, send `ROUND_END` to all connected clients.
Fields:

- `Delivered` — did the client succeed?
- `Reason` — why (e.g. "round complete", "SYN backlog full", "DNS poisoned")
- `Final` — `ScoreView(Defenders, Attacker)`
- `Trace` — list of strings, one per significant packet journey

The client renders this in a panel that appears at the bottom of every window.

### 9. One round per server process

The current design is **one round per server process**. Once `Phase = Ended`,
no more rounds start. If you want multiple rounds, that's a v2 feature.

The client currently assumes this — after `Ended`, the round-end panel is
shown forever. No "play again" button yet.

---

## What's next

### Client side

**The client is functionally complete for this phase.** Optional polish:

- **Hover / click on packets** — show tooltips or detail panels
- **Pause / resume animation** — useful for inspecting state
- **Speed control** — 0.5x, 1x, 2x — useful for demos
- **`--host` / `--port` flags** — for LAN demos (currently hardcoded to `127.0.0.1:5000`)
- **More interactivity** — Firewall's "Add rule" button, DNS's "Flush cache" button

None of this is required for the project to work. It's all polish.

### Server side (blocked on teammate)

**Everything visual depends on the server:**

- **Real packet emission** — the server needs to actually create packets
  and put them in `SnapshotMessage.Packets`. Right now it always sends `[]`.
  The client will animate whatever packets it receives — but none arrive.
- **Attack processing** — the server needs to handle attacker intents.
  Right now it silently ignores them (only Router intents are handled).
  The attacker CLI sends commands but nothing happens.
- **Scoring engine** — the server needs to compute `ScoreView` (Defenders vs
  Attacker scores). Right now it always sends `(0, 0)`.

**When the server is ready, the client does not need any changes.**
Every visual element is already wired up to display whatever the server sends.

---

## Key design decisions (and why)

### Why `IServerConnection` and not direct socket calls?

**Direct socket calls in the UI would couple the UI to networking.**
Tests would need a running server. Development would block on the server
being ready. Fixtures wouldn't be possible.

**With `IServerConnection`:**

- UI code is decoupled from transport
- Tests can use `MockConnection` with any data they want
- Real TCP is just another implementation
- Swapping is one line
- Demos can run offline

This is a very common pattern in real applications. It's the same idea as
dependency injection in web apps — you inject a database interface, not a
concrete database, so you can swap in a fake for tests.

### Why fixtures and not a real server for everything?

**Because fixtures are more flexible, faster, and don't require coordination.**

Real server: needs to be running, needs to be emitting the right data, needs
all 5 roles joined to start. Slow iteration cycle.

Fixtures: static JSON, instant load, no coordination needed. Perfect for
UI work.

**When the server is ready, we'll still use fixtures** for edge cases,
offline demos, and CI testing.

### Why 10 Hz snapshots and not packet-by-packet events?

**Simpler protocol, simpler client.**

If the server sent an event for every packet arrival, the client would need
to track packet state itself, handle duplicates, reorder events, and maintain
consistency across multiple clients. That's a distributed systems problem
in disguise.

**Snapshots are stateless.** Every snapshot contains the complete current state.
The client doesn't accumulate — it just renders the latest snapshot. If a
snapshot is lost, the next one arrives 100 ms later with everything you need.

This is the same design as modern multiplayer games (Quake, Overwatch, etc.) —
they send periodic state snapshots, not events.

### Why extrapolation and not interpolation?

**Interpolation** would be: show the packet at a position between two
known points. But we don't know the *next* position until the *next* snapshot
arrives — 100 ms later. That's too late for rendering at 60 fps.

**Extrapolation** is: guess where the packet *will* be based on its velocity
and elapsed time. It's a forward projection. Perfect for real-time display.

The trade-off: extrapolation can overshoot. If the server says "packet is at
progress 0.5" and we extrapolate it to 0.9, and the next snapshot says
"actually it's at 0.6" — we jump back. **This is corrected on the next
snapshot.** You'll see a brief "snap back" if the extrapolation overshoots.

But in practice, this rarely happens because:
- Link latency is constant (200 ms in v1)
- The server only updates progress at tick boundaries
- The extrapolation formula matches the server's math exactly

So extrapolated positions are accurate to within one tick's worth of drift.
Visually smooth, cheap to compute.

### Why role panels filtered server-side?

**Security and simplicity.**

If the server sent every panel to every client, and the client *chose* to hide
the ones it shouldn't show, a cheater could inspect the wire traffic and see
everything. The server would have zero enforcement.

By filtering on the server, the data the attacker shouldn't see **never
leaves the server**. A malicious client couldn't intercept it because it
doesn't arrive.

This is standard security practice: **enforce on the trusted side**, not the
client.

---

## Where to look in the code

If you want to understand the code by reading it, here's the order:

### 1. Understand the data types

`src/PacketLand.Core/`
- **`Messages/Envelope.cs`** — the wrapper for every message
- **`Messages/Snapshots.cs`** — the state a snapshot contains
- **`Messages/Intents.cs`** — the actions a client can send
- **`Model/Packet.cs`** — a packet (server-only truth field)
- **`Model/Ipv4Cidr.cs`** — IP addresses and subnets

### 2. Understand the network layer

`src/PacketLand.ClientCore/`
- **`IServerConnection.cs`** — the three-method interface
- **`MockConnection.cs`** — how fixtures replay
- **`TcpConnection.cs`** — how real TCP works
- **`FixtureLoader.cs`** — how fixtures are loaded

### 3. Understand the view model

`src/PacketLand.Client/ViewModels/`
- **`ViewModelBase.cs`** — `INotifyPropertyChanged` plumbing
- **`RoleViewModel.cs`** — the "brain" of each window. Read this carefully.
  It's ~150 lines and explains the whole flow.

### 4. Understand the canvas

`src/PacketLand.Client/Controls/`
- **`TopologyCanvas.cs`** — drawing nodes, links, packets + animation

### 5. Understand the wiring

`src/PacketLand.Client/`
- **`RoleWindow.axaml`** — the layout
- **`RoleWindow.axaml.cs`** — creates the connection, binds to view model
- **`Themes/RoleTheme.cs`** — colors per role
- **`RelayCommand.cs`** — for button bindings

### 6. Understand the attacker CLI

`src/PacketLand.AttackerCli/`
- **`Program.cs`** — REPL loop + background receive
- **`CommandParser.cs`** — parses typed commands into intents

---

## Summary

**The client is built around one abstraction:** `IServerConnection`.

**Everything else** — views, view models, canvas, CLI — depends only on
that interface, not on the underlying transport.

**Fixtures** are the mechanism that let us build and test the client
without the server. They're not game state — they're development tools.

**The server developer** should read `CONTRACT.md` for the wire format and
this document for what the client needs. When the server is ready, the
client lights up automatically.

**The client is ready.** The server side is next.