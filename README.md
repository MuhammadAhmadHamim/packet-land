# PacketLand — Client Side

PacketLand is a 5-player network simulation game.

One **server** runs the game simulation. Five **players** interact with it:

- **Client** — sends requests through the network (GUI window)
- **Router** — chooses which path packets take (GUI window)
- **Firewall** — allows or blocks traffic (GUI window)
- **DNS** — resolves domain names (GUI window)
- **Attacker** — disrupts the network (terminal)

This repository contains the **client half** — every window, terminal,
view, and animation a player sees or types.

The server half (game rules, packet simulation, scoring) is being built
in parallel by the other team member.

---

## What works today

| Feature | Status |
|---|---|
| Four GUI windows, one per defender role | ✅ Working |
| Distinct color theme per role | ✅ Working |
| Topology drawing (nodes, links, packets) | ✅ Working |
| Smooth packet animation | ✅ Working (from fixtures) |
| Role-specific panels (Client/Router/Firewall/DNS) | ✅ Working |
| Attacker terminal with command parser | ✅ Working |
| Real TCP connection to the server | ✅ Working |
| Heartbeat so sessions stay alive | ✅ Working |
| Router buttons that change links live | ✅ Working |
| Round-ended panel with scores | ✅ Working |
| Offline mode using recorded data | ✅ Working |
| Error messages shown to the player | ✅ Working |
| Disconnect detection | ✅ Working |

---

## What is not ready yet

These are **server-side** features, not client work:

- **Real packet animation** — the server currently sends empty packet lists.
  When it starts sending real packets, the client will animate them with zero changes.
- **Attack processing** — the server currently ignores attack intents.
  When it processes them, the attacker terminal will show the results.
- **Real scoring** — the score is a hardcoded `0 / 0` placeholder.
  When the scoring engine exists, it will appear on all windows automatically.

**The client is ready for all of this. The UI code will not change.**

---

## How to run the full game

You need **three terminal windows** open at the repository root.

### Terminal 1 — Start the server

```bash
dotnet run --project src/PacketLand.Server
```

You should see:
```
PacketLand server on 127.0.0.1:5000
Seed 42 · 8 nodes · 8 links
Ctrl+C to stop.
```

Leave this running. Do not close it.

### Terminal 2 — Start the GUI with four windows

```bash
dotnet run --project src/PacketLand.Client -- --roles Client,Router,Firewall,Dns
```

This opens **four windows**, one per role. Each has its own color theme:

- Client — black + green
- Router — black + yellow
- Firewall — black + red
- DNS — black + blue

### Terminal 3 — Start the attacker terminal

```bash
dotnet run --project src/PacketLand.AttackerCli
```

You should see:
```
PacketLand Attacker v1
Type 'help' for commands, 'quit' to exit.

packetland-attacker>
```

### What happens next

Once all five roles have joined (four GUI windows + the terminal), the round
starts automatically:

1. All windows show **Phase: Countdown** for 5 seconds
2. Then **Phase: Running** for 2 minutes
3. Then **ROUND ENDED** panel appears

During the round you can click buttons on each window to send intents to the
server, and the server responds.

### How to stop

- Close the GUI windows normally
- Press **Ctrl+C** in the server and attacker terminals

---

## Running a single role

You can run just one window at a time:

```bash
# Client only
dotnet run --project src/PacketLand.Client -- --roles Client

# Router only
dotnet run --project src/PacketLand.Client -- --roles Router

# Firewall only
dotnet run --project src/PacketLand.Client -- --roles Firewall

# DNS only
dotnet run --project src/PacketLand.Client -- --roles Dns
```

The round **will not start** unless all 5 roles are joined.
The server requires all 5 before it auto-starts.

---

## Offline mode — no server needed

If you want to see the UI without starting the server, use **fixtures**.

A fixture is a small JSON file containing a pre-recorded server session.
It looks exactly like the real thing, but nothing is actually happening.

### Run a single window with fixtures

```bash
dotnet run --project src/PacketLand.Client -- --roles Client --use-fixtures
```

You'll see packets animating smoothly — but nothing is live.
There is no server responding to intents.

### Run all four windows with fixtures

```bash
dotnet run --project src/PacketLand.Client -- --roles Client,Router,Firewall,Dns --use-fixtures
```

### Run the attacker CLI with fixtures

```bash
dotnet run --project src/PacketLand.AttackerCli -- --use-fixtures
```

### When to use fixtures

- During UI development, when you don't want to keep the server running
- During demos, if the server isn't cooperating
- When testing specific scenarios (attack visuals, edge cases) that the
  real server can't produce yet
- As a safety net on demo day

---

## Regenerating fixtures

The fixtures are produced by a small tool. If you want to change what packets
do in the animation, edit the tool and re-run it.

```bash
dotnet run --project tools/GenerateFixtures
```

This writes five files:
```
src/PacketLand.ClientCore/fixtures/success-round/
    client.json
    router.json
    firewall.json
    dns.json
    attacker.json
```

You can edit the packet schedule inside `tools/GenerateFixtures/Program.cs`
to change which packets move when.

---

## How to verify everything still works

Run the full test suite:

```bash
dotnet test
```

You should see all test projects pass:
- `PacketLand.Core.Tests` — shared data types (parsing, framing, roundtrips)
- `PacketLand.Server.Tests` — server logic (routing, sessions, game loop)
- `PacketLand.ClientCore.Tests` — client network layer (mock + TCP connections)
- `PacketLand.AttackerCli.Tests` — attacker command parser

Individual test projects:
```bash
dotnet test tests/PacketLand.Core.Tests
dotnet test tests/PacketLand.Server.Tests
dotnet test tests/PacketLand.ClientCore.Tests
dotnet test tests/PacketLand.AttackerCli.Tests
```

---

## Where things live

| Folder | What it holds |
|---|---|
| `src/PacketLand.Core` | Shared data types (Packet, Envelope, message types). No networking code. |
| `src/PacketLand.ClientCore` | The network layer — the "plug" that connects to the server. Used by both GUI and CLI. |
| `src/PacketLand.Client` | The Avalonia GUI. Windows, views, view models, animation. |
| `src/PacketLand.AttackerCli` | The attacker terminal application. |
| `src/PacketLand.Server` | The server side. Run by the teammate's terminal. |
| `tools/GenerateFixtures` | Small console app that writes the pre-recorded fixture files. |
| `tests/` | All the test projects. |

### Inside `src/PacketLand.Client`

| Subfolder | Purpose |
|---|---|
| `Controls/TopologyCanvas.cs` | The custom drawing control. Renders nodes, links, packets. |
| `ViewModels/RoleViewModel.cs` | The "brain" of each window. Holds data, sends intents, handles server messages. |
| `ViewModels/ViewModelBase.cs` | Base class with `INotifyPropertyChanged` support for binding. |
| `Views/` | The four role-specific panel views (`ClientView`, `RouterView`, `FirewallView`, `DnsView`). |
| `Themes/RoleTheme.cs` | Color palettes per role. |
| `RoleWindow.axaml` | The main window that hosts everything. |
| `RoleWindow.axaml.cs` | The window's code-behind. Creates the connection. |
| `RelayCommand.cs` | A simple `ICommand` implementation for button bindings. |

---

## Common command-line flags

### Server

```bash
# Default (port 5000, seed 42, autostart)
dotnet run --project src/PacketLand.Server

# Custom port
dotnet run --project src/PacketLand.Server -- --port 5001

# Custom seed for deterministic runs
dotnet run --project src/PacketLand.Server -- --seed 7

# Dump a snapshot file per second into a folder
dotnet run --project src/PacketLand.Server -- --dump-snapshots fixtures/dump
```

### Client

```bash
--roles Client,Router,Firewall,Dns    # which windows to open
--use-fixtures                        # use recorded data instead of TCP
```

### Attacker CLI

```bash
--use-fixtures                        # use recorded data instead of TCP
```

---

## Attacker terminal commands

Once the attacker terminal is running, type these:

```
help                                show available commands
status                              show local status
syn-flood --rate 80                 send SYN flood at 80 packets/sec
syn-flood --rate 120 --spoof        spoof source IPs during SYN flood
poison-dns example.com 192.0.2.66   poison DNS for example.com
degrade L2                          degrade link L2 (L1 to L8)
quit                                exit the terminal
```

Every command prints `[→] sent ...` to confirm it was sent.
Server responses (like `[ALERT] SYN_FLOOD detected`) will appear once the
server handles those intents.

---

## Documentation files

- **`README.md`** — this file. What to run, how to run it, what works.
- **`ARCHITECTURE.md`** — how the client is built and why. Written for the
  server developer to understand the client's expectations.
- **`CONTRACT.md`** — the exact message format between client and server.
  Wire format, message types, permissions.
- **`DEMO.md`** — a script for demonstrating the project.

---

## Where to start reading code

If you're new to the codebase, read in this order:

1. **`CONTRACT.md`** — understand the messages first
2. **`src/PacketLand.Core/Messages/`** — the data types used in messages
3. **`src/PacketLand.ClientCore/IServerConnection.cs`** — the connection interface
4. **`src/PacketLand.ClientCore/MockConnection.cs`** — how fixtures replay
5. **`src/PacketLand.ClientCore/TcpConnection.cs`** — how real TCP works
6. **`src/PacketLand.Client/ViewModels/RoleViewModel.cs`** — how the UI updates
7. **`src/PacketLand.Client/Controls/TopologyCanvas.cs`** — how drawing works

Then the rest of the files will make sense.

---

## Prerequisites

- **.NET 11 SDK** (or newer)
- **Windows, macOS, or Linux** — Avalonia is cross-platform
- **Any code editor** — Visual Studio, VS Code, or Rider

Check your SDK:
```bash
dotnet --version
```
Should print `11.x.x` or higher.

---

## Troubleshooting

| Problem | Fix |
|---|---|
| GUI windows show `Connecting…` forever | Server isn't running. Start it in another terminal. |
| GUI windows show `Disconnected` immediately | Wrong port or firewall. Check server printed `port 5000`. |
| Round never starts | Not all 5 roles joined. Need 4 GUI + 1 terminal. |
| Buttons don't click | Round isn't in `Running` phase. Buttons only enable during running. |
| No packets animate | Server isn't sending packets yet (expected). Use `--use-fixtures`. |
| `SocketException: Connection refused` | No server on that port. Start the server first. |
| `dotnet` command not found | Install the .NET 11 SDK. |

---

## What's done and what's not

**Done — the whole client is functional.**

- Four role windows work
- Attacker terminal works
- Real TCP connection works
- Heartbeat prevents timeouts
- Intent sending works
- Error display works
- RoundEnd panel works
- Fixtures work
- Tests pass

**Not done — but blocked on server work.**

- Real packet animation (needs server to emit packets)
- Real attack visuals (needs server to process attacks)
- Real scoring (needs scoring engine)

**The client code will not need changes for any of this.**
When the server is ready, everything lights up automatically.

---

## Contributing

When adding to the client:

- **Write tests** for any non-UI logic
- **Use fixtures** to develop against
- **Don't couple** UI code to networking — always go through `IServerConnection`
- **Check `CONTRACT.md`** before changing any message format
- **Run `dotnet test`** before committing

---

## Team

Built by two bachey(lol): one for the client (GUI, terminal, connection layer), one for the server (simulation, rules, scoring).