<div align="center">

<img width="100%" src="https://capsule-render.vercel.app/api?type=cylinder&color=0:06182c,50:161230,100:3a0e22&height=230&section=header&text=PacketLand&fontSize=58&fontColor=f4f6ff&fontAlignY=40&desc=You%20Are%20Not%20Using%20the%20Internet.%20You%20Are%20the%20Internet.&descSize=18&descAlignY=64&descColor=c9d5f2&animation=fadeIn&fontFamily=Georgia" alt="PacketLand banner"/>

<br/>

![Platform](https://img.shields.io/badge/Platform-.NET_11_%C2%B7_Avalonia-4da3ff?style=for-the-badge&logo=dotnet&logoColor=white&labelColor=06182c)
![Players](https://img.shields.io/badge/Players-5_Roles-c9d5f2?style=for-the-badge&labelColor=06182c)
![Network](https://img.shields.io/badge/Network-Real_TCP_Sockets-2ecc8f?style=for-the-badge&labelColor=06182c)
![Mode](https://img.shields.io/badge/Mode-4_Defenders_vs_1_Attacker-ff4d5e?style=for-the-badge&labelColor=06182c)
![Course](https://img.shields.io/badge/CN_Semester_Project-Fall_2026-9b7bff?style=for-the-badge&labelColor=06182c)
![Status](https://img.shields.io/badge/Status-v1_Playable-ffb020?style=for-the-badge&labelColor=06182c)

<br/><br/>

**Four defenders. One attacker. One request.**

<br/>

</div>

---

## ◈ The Premise

PacketLand is a **5-player, real-time network-strategy game** built for a Computer Networks semester project. A client wants to load `example.com`. Four defenders each run one part of a simulated Internet (the client, the router, the firewall, the DNS server) while an attacker tries to break the request with **SYN floods**, **DNS poisoning** and **degraded links**.

Routing, DNS caching and poisoning, the TCP handshake and SYN backlog, stateless firewall rules, rate limiting, TTL, and attack detection are all implemented and playable.

Players connect to one **authoritative server** over **real TCP sockets**. The Internet itself is simulated inside the server.

---

## ◈ The Cast

| | Role | Plays as | Interface | Main decision |
|:-:|---|---|---|---|
| 🔵 | **Client** | The user's computer | GUI window | Start the request, retry after a failure |
| 🟢 | **Router** | Router R1 | GUI window | Take links up or down, change link costs, so traffic avoids trouble |
| 🟠 | **Firewall** | The firewall in front of the web server | GUI window | Allow, deny or rate-limit traffic without blocking real users |
| 🟣 | **DNS** | The DNS server | GUI window | Flush a poisoned cache, trade speed for safety with validation |
| 🔴 | **Attacker** | A hostile host | Terminal | SYN flood, poison DNS, degrade a link, without being detected |

A round ends the moment the client's request is **delivered**, or when it **fails** (see *How a Round Works* below).

---

## ◈ One Request, in Packets

```
 CLIENT ──(1) DNS query: example.com ───────────────────▶ DNS
 CLIENT ◀─(2) answer ──────────────────────────────────── DNS
 CLIENT ──(3) SYN ──▶ router ──▶ firewall ──────────────▶ WEB SERVER
 CLIENT ◀─(4) SYN-ACK ─────────────────────────────────── WEB SERVER
 CLIENT ──(5) request ──────────────────────────────────▶ WEB SERVER
 CLIENT ◀─(6) response ────────────────────────────────── WEB SERVER   ✔ DELIVERED

 ATTACKER ──▶ SYN flood      fills the 100-slot backlog         client SYN dropped
 ATTACKER ──▶ DNS poisoning  plants a fake answer in the cache  client sent to the attacker
 ATTACKER ──▶ degrade link   +latency, 40% packet loss, 8 s     route around it
```

Simplified view: the intermediate links are omitted. The attacker only has to break step 1, 3 or the path between them. The defenders have to keep all six alive.

---

## ◈ What Works

| Feature | Status |
|---|:-:|
| Authoritative server, 10 snapshots per second, 5 roles | ✅ Working |
| Four Avalonia role windows with per-role themes | ✅ Working |
| Attacker terminal | ✅ Working |
| Live topology map with moving packets | ✅ Working |
| DNS resolution, caching, poisoning, flush, validation | ✅ Working |
| TCP handshake and SYN backlog (the flood target) | ✅ Working |
| Firewall rules (allow, deny, rate-limit), default policy | ✅ Working |
| Attack detection, alerts, attacker risk meter | ✅ Working |
| Background legitimate traffic | ✅ Working |
| Live score and a final score with a packet trace | ✅ Working |
| Heartbeat, error display, disconnect handling | ✅ Working |
| Headless deterministic simulation (`--simulate`) | ✅ Working |
| Offline mode with recorded data (`--use-fixtures`) | ✅ Working |
| Several rounds per server run | ⏳ Not in v1: restart the server |
| Playing across several PCs | 🚧 Server side ready; clients need `--host` and `--port` flags (see *LAN Play*) |

---

## ◈ How a Round Works

1. All five roles join. The server counts down 5 seconds, then the round runs for up to **120 seconds**.
2. The **client** asks DNS for `example.com`, opens a TCP connection to the web server (SYN, SYN-ACK, request), and gets a response. That moment ends the round as **delivered**.
3. The **attacker** tries to stop that:
   - **SYN flood:** fills the web server's half-open connection queue (100 slots). The client's SYN gets dropped. After 3 timed-out attempts the round is lost.
   - **DNS poisoning:** plants a fake answer in the DNS cache. The client then sends its traffic to the attacker's machine and the round is lost.
   - **Degrade link:** adds latency and 40% packet loss to one link for 8 seconds.
4. The **defenders** respond with their own controls: the router changes paths, the firewall filters the flood, DNS flushes the cache and turns validation on.
5. The round ends with a score for each side and a text trace of what happened.

The firewall only filters packets. The attacker is "caught" by a separate detection system that raises alerts and fills the attacker's risk meter. Full rules are in [scoring.md](scoring.md).

---

## ◈ Prerequisites

- **.NET 11 SDK** (or newer): check with `dotnet --version`
- Windows, macOS or Linux (Avalonia is cross-platform)
- Any editor: Visual Studio, VS Code or Rider

The first build needs internet access to restore NuGet packages. After one successful restore it works offline.

---

## ◈ Quick Start

```bash
git clone https://github.com/MuhammadAhmadHamim/packet-land.git
cd packet-land

dotnet build PacketLand.slnx
dotnet test PacketLand.slnx
```

### Option A: one command (Windows)

```powershell
scripts\launch.ps1
```

This builds the solution, then opens the server, the four GUI windows and the attacker terminal. On Linux or macOS use `scripts/launch.sh`.

### Option B: three terminals (easier to debug)

```bash
# Terminal 1: the server
dotnet run --project src/PacketLand.Server

# Terminal 2: four GUI windows (Client, Router, Firewall, DNS)
dotnet run --project src/PacketLand.Client -- --roles Client,Router,Firewall,Dns

# Terminal 3: the attacker terminal
dotnet run --project src/PacketLand.AttackerCli
```

The server prints `PacketLand server listening on 127.0.0.1:5000 ...`.

**Nothing starts until all five roles have joined** (four windows plus the attacker terminal). Then: Countdown (5 s), Running (up to 120 s), Ended.

**One round per server run.** Press Ctrl+C in the server terminal and start it again to play another round, then reopen the clients.

---

## ◈ Playing It: A Five-Minute Tour

Set the scene before the client starts its request, because the round ends as soon as the request is delivered.

| # | Do this | You should see |
|:-:|---|---|
| 1 | Client window: **Send START_REQUEST** | Packets travel DNS, SYN, SYN-ACK, request, response. The round ends as delivered with a score near 1000. |
| 2 | Attacker terminal: `syn-flood --rate 300` | Firewall window: an `ALERT SYN_FLOOD` line in its log, SYN/s jumps. |
| 3 | Firewall window: **Allowlist defence** | Two new rules at the top of the list. The flood stops hurting, and real clients still get through. |
| 4 | Attacker: `poison-dns example.com 192.0.2.66` | DNS window: a cache row appears and turns **SUSPICIOUS** after a few seconds. If the client requests now, it is redirected to the attacker and the round fails. |
| 5 | DNS window: **Flush cache**, then **Toggle validation** | The poisoned row disappears. With validation on, poisoning mostly fails. |
| 6 | Router window: **Toggle L2 Up/Down** or **Toggle L2 Cost 1↔10** | The route to the web server switches from R2 to R3. Requests still succeed. |
| 7 | Attacker: `degrade L2` | Router window: an alert and a degraded link. Reroute around it. |

> **The trade-off is the game.** Against a spoofed flood (`--spoof`), the allowlist alone is not enough, because some fake sources look like real clients. Add **Rate-limit SYN 20/s** too. It slightly throttles real users, and that is the point.

### Buttons

- 🔵 **Client:** Send START_REQUEST, Retry (after a failed attempt).
- 🟢 **Router:** Toggle L2 Up/Down, Toggle L2 Cost 1↔10.
- 🟠 **Firewall:** Allowlist defence, Rate-limit SYN 20/s, Default Deny, Default Allow, Remove top rule, Remove rule by number. New rules always go on top of the list and are checked first.
- 🟣 **DNS:** Flush cache, Toggle validation (on: poisoning is much harder, but answers take 0.5 s longer).

Buttons are only enabled while the phase is **Running**.

### 🔴 Attacker terminal commands

```text
help                                show available commands
status                              show local status
syn-flood --rate 80                 SYN flood at 80 packets per second (1 to 500, lasts 20 s, 30 s cooldown)
syn-flood --rate 120 --spoof        same, with spoofed source addresses
poison-dns example.com 192.0.2.66  try to poison DNS (15 s cooldown)
degrade L2                          degrade a link, L1 to L8 (8 s, 20 s cooldown)
quit                                exit
```

The attacker only receives its own private feedback ("flood started", "you were detected", errors). It never sees the defenders' alerts or the firewall rules.

---

## ◈ Reference

<details>
<summary><b>⌨️ Command-line reference</b></summary>
<br/>

**Server**

```text
--port 5000            TCP port
--bind 127.0.0.1       address to listen on (0.0.0.0 = all network interfaces)
--seed 42              seed for all randomness (same seed + same inputs = same game)
--no-autostart         wait for Enter before starting the countdown
--dump-snapshots DIR   write one real snapshot per role per second into DIR
--simulate FILE        run a recorded scenario headlessly (no sockets) and print the result
```

**GUI client**

```text
--roles Client,Router,Firewall,Dns    which windows to open
--use-fixtures                        replay recorded data instead of using TCP
```

**Attacker terminal**

```text
--use-fixtures                        replay recorded data instead of using TCP
```

The GUI and the attacker terminal currently connect to `127.0.0.1:5000`. The contract specifies `--host` and `--port` for both, and they are not implemented yet (see *LAN Play*).

</details>

<details>
<summary><b>🧪 Headless simulation (no GUI, no network)</b></summary>
<br/>

The server can play a whole round from a recorded intent script and print the result. It is how the balance and determinism tests work.

```bash
dotnet run --project src/PacketLand.Server -- --simulate fixtures/intents/clean-round.json
dotnet run --project src/PacketLand.Server -- --simulate fixtures/intents/flood-defended.json
dotnet run --project src/PacketLand.Server -- --simulate fixtures/intents/flood-undefended.json
dotnet run --project src/PacketLand.Server -- --simulate fixtures/intents/block-everything.json
```

| Scenario | Expected result |
|---|---|
| `clean-round` | Delivered, defenders about 950 to 1000 |
| `flood-defended` | Delivered, no flood packet reaches the web server |
| `flood-undefended` | The SYN backlog overflows. Clearly lower score than the defended run. |
| `block-everything` | Failed, defenders 200 |

The output also includes a **fingerprint**: a hash of the whole event log. The same scenario with the same `--seed` always produces the same fingerprint.

</details>

<details>
<summary><b>📼 Offline mode (no server)</b></summary>
<br/>

Fixtures are recorded server sessions replayed by the client. Use them for UI work or as a demo safety net.

```bash
dotnet run --project src/PacketLand.Client -- --roles Client,Router,Firewall,Dns --use-fixtures
dotnet run --project src/PacketLand.AttackerCli -- --use-fixtures
dotnet run --project tools/GenerateFixtures        # regenerate the recorded files
```

Nothing is live in this mode: no server answers your button clicks.

</details>

<details>
<summary><b>✅ Tests</b></summary>
<br/>

```bash
dotnet test PacketLand.slnx
```

| Project | Covers |
|---|---|
| `PacketLand.Core.Tests` | Message round-trips, framing, CIDR matching |
| `PacketLand.Server.Tests` | Routing, firewall, DNS, TCP backlog, security, scoring, determinism, robustness, balance, full games over real sockets |
| `PacketLand.ClientCore.Tests` | Mock and TCP connections |
| `PacketLand.AttackerCli.Tests` | Command parser |

</details>

<details>
<summary><b>🌐 LAN play (several PCs)</b></summary>
<br/>

The server side is ready: start it with `--bind 0.0.0.0`, allow inbound TCP 5000 in the Windows firewall, and find its address with `ipconfig`. Every PC must run the same commit. The remaining work is client side: add `--host` and `--port` to the GUI client and to the attacker terminal, which are currently hardcoded. After that, each PC runs its own roles, for example `--host 192.168.1.20 --roles Firewall,Dns`.

Many campus and dorm Wi-Fi networks block device-to-device traffic. If the connection test times out, use a phone hotspot or a small router. There is no login or encryption, so use trusted networks only.

</details>

<details>
<summary><b>🛠️ Troubleshooting</b></summary>
<br/>

| Problem | Fix |
|---|---|
| Windows show `Connecting…` forever | The server is not running. Start it first. |
| Windows show `Disconnected` immediately | Wrong port, or the server stopped. |
| The round never starts | A role is missing. You need four GUI windows plus the attacker terminal. |
| Buttons are greyed out | The phase is not `Running` yet (or the round already ended). |
| `ROUND_NOT_RUNNING` error | You acted during the countdown or after the round ended. |
| You want another round | Restart the server and reopen the clients. |
| `ON_COOLDOWN` | The attack is still cooling down. The attacker panel shows the seconds left. |
| `NU1301` / "No such host is known" on build | No internet during NuGet restore. Switch networks or DNS and run `dotnet restore` once. |
| `dotnet` not found | Install the .NET 11 SDK. |

</details>

---

## ◈ Repository Layout

```
PacketLand/
├── src/
│   ├── PacketLand.Core/          shared contract: packet model, messages, framing (no game logic)
│   ├── PacketLand.Server/        the authoritative server: simulation, rules, scoring
│   ├── PacketLand.ClientCore/    client networking (IServerConnection, TCP and mock)
│   ├── PacketLand.Client/        the Avalonia GUI
│   └── PacketLand.AttackerCli/   the attacker terminal
|
├── fixtures/intents/             recorded intent scripts for --simulate
├── tools/GenerateFixtures/       writes the recorded client fixtures
├── scripts/                      launchers
├── tests/                        all test projects
├── PacketLand.slnx
├── ARCHITECTURE.md
├── CONTRACT.md
└── scoring.md
```

---

## ◈ Documentation

- [ARCHITECTURE.md](ARCHITECTURE.md): how server and clients are built, and why.
- [CONTRACT.md](CONTRACT.md): the exact wire format, intents, errors and game constants.
- [scoring.md](scoring.md): every formula and constant behind the scores.

---

## ◈ Known Limitations

- One round per server run, one topology, one domain (`example.com`).
- No reconnect: a disconnected window must be reopened, and its role is freed after 15 s of silence.
- No authentication or encryption.
- Client `--host` / `--port` are not implemented yet.

---

## ◈ Team

Built by two students: one for the clients (GUI, terminal, connection layer) and one for the server (simulation, rules, scoring).

---

<div align="center">

<img width="100%" src="https://capsule-render.vercel.app/api?type=cylinder&color=0:3a0e22,50:161230,100:06182c&height=110&section=footer&animation=fadeIn" alt="footer"/>

*Defend the packet. Or break it.*

</div>