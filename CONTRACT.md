# PacketLand Contract v3

The exact agreement between the server and every client. Frozen on Day 1. After that: additive changes
only (add fields, never rename or remove), through a pull request the other member approves.

## 1. Transport

- TCP. The server's address and port are chosen by the server's `--bind` and `--port` arguments
  (default `127.0.0.1` and `5000`), and by the clients' `--host` and `--port` arguments (same defaults).
  Clients and server may run on the same PC or on different PCs of one network.
- Frame = 4-byte big-endian length + UTF-8 JSON. Length 1..65536. Any other length is a violation and the connection is closed.
- One writer per socket at a time.
- Heartbeat: the client sends `PING` every 5 s and the server replies `PONG` with the same `seq`.
  15 s of silence = the server closes the connection and frees the role.
- A wrong protocol version gets `ERROR BAD_PAYLOAD`, then the connection is closed.
- The server accepts connections from other PCs only when started with `--bind 0.0.0.0` (or a specific
  LAN address). The host's firewall must allow inbound TCP on the chosen port.

## 2. Envelope

```json
{ "v":1, "type":"INTENT", "seq":12, "action":"ADD_RULE", "payload":{ } }
```

- `v`: protocol version, must be 1.
- `type`: one of the message types below.
- `seq`: sender's counter, echoed as `refSeq` in `ERROR`.
- `action`: only on `INTENT`.
- `payload`: JSON object. Absent for `PING`, `PONG`, `RETRY` and `FLUSH_CACHE`.
- JSON conventions: property names are camelCase, enums are strings (`"Tcp"`, `"Running"`, `"Allow"`),
  null fields are omitted.

## 3. Message types

| Type | Direction | Payload |
|---|---|---|
| `JOIN` | client to server | `{ name, role }` |
| `WELCOME` | server to client | `{ playerId, role, tickMs, roundSeconds }` |
| `INTENT` | client to server | per action, see section 5 |
| `SNAPSHOT` | server to client | `SnapshotMessage`, every 100 ms |
| `EVENT` | server to client | `{ tick, severity, text, packetId? }` |
| `ALERT` | server to client | `{ tick, kind, text }` |
| `ERROR` | server to client | `{ code, text, refSeq? }` |
| `ROUND_END` | server to client | `{ delivered, reason, final, trace }` |
| `PING` / `PONG` | both | none |

`severity` is `Info`, `Warning` or `Danger`. `role` is `Client`, `Router`, `Firewall`, `Dns` or `Attacker`.

## 4. Session flow

1. Connect and send `JOIN` with a name and a role.
2. The server replies `WELCOME`, or `ERROR ROLE_TAKEN`. A second `JOIN` on the same connection gets `ERROR BAD_PAYLOAD`.
3. `SNAPSHOT`s start immediately (phase `Waiting`).
4. When all 5 roles have joined (from any PCs): phase `Countdown` (5 s), then `Running` (up to 120 s).
5. The round ends on the first outcome: the request is delivered, the client runs out of attempts, the
   client's traffic is redirected to the attacker, or the 120 s timer runs out.
6. `ROUND_END` is sent once and the phase becomes `Ended`. Snapshots keep arriving. One round per server run.
7. If a player leaves during the countdown, the phase returns to `Waiting`. A closed connection frees its role.

## 5. Roles and intents

The server checks, in order: known action (`UNKNOWN_ACTION`), allowed for the sender's role
(`NOT_YOUR_ACTION`), round is `Running` (`ROUND_NOT_RUNNING`), then the rules below.
There is no success reply: success is visible in the next `SNAPSHOT` and the event log.

| Role | Action | Payload | Rules and errors |
|---|---|---|---|
| Client | `START_REQUEST` | `{ domain }` | Domain must be `example.com`, and only one request can be started (`OUT_OF_RANGE`) |
| Client | `RETRY` | none | Only after a failed or timed-out attempt, and only while attempts remain (`OUT_OF_RANGE`). Max 3 attempts of 10 s each. |
| Router | `SET_LINK_COST` | `{ linkId, cost }` | Cost 1 to 20, link L1 to L8 (`OUT_OF_RANGE`) |
| Router | `SET_LINK_STATE` | `{ linkId, up }` | Link L1 to L8 (`OUT_OF_RANGE`) |
| Firewall | `ADD_RULE` | `{ rule }` | The rule's `id` is ignored; the server assigns the next id. A new rule goes to the top. Max 20 rules, port 1 to 65535, `limitPerSecond` 1 to 1000 for `RateLimit` (`OUT_OF_RANGE`). Bad CIDR text gives `BAD_PAYLOAD`. |
| Firewall | `REMOVE_RULE` | `{ ruleId }` | Rule must exist (`OUT_OF_RANGE`) |
| Firewall | `SET_DEFAULT` | `{ action }` | `Allow` or `Deny` only (`OUT_OF_RANGE`) |
| DNS | `FLUSH_CACHE` | none | |
| DNS | `SET_VALIDATION` | `{ enabled }` | |
| Attacker | `SYN_FLOOD` | `{ rate, spoof }` | Rate 1 to 500 packets per second (`OUT_OF_RANGE`). Lasts 20 s, cooldown 30 s. |
| Attacker | `POISON_DNS` | `{ domain, fakeIp }` | Domain must be `example.com` (`OUT_OF_RANGE`), `fakeIp` a valid IPv4 address (`BAD_PAYLOAD`). Cooldown 15 s. |
| Attacker | `DEGRADE_LINK` | `{ linkId }` | Link L1 to L8 (`OUT_OF_RANGE`). Lasts 8 s, cooldown 20 s. |

A command that fails validation does not start a cooldown.

**Firewall rule shape** (`FirewallRuleDto`): `{ id, protocol?, source?, destination?, destinationPort?, synOnly, action, limitPerSecond }`.
`source` and `destination` are CIDR text such as `"203.0.113.0/24"`. A missing field means "any".
`action` is `Allow`, `Deny` or `RateLimit`.

## 6. Errors

| Code | When |
|---|---|
| `NOT_JOINED` | An intent was sent before a successful `JOIN` |
| `ROLE_TAKEN` | The requested role already has a player (on any PC) |
| `NOT_YOUR_ACTION` | The action belongs to another role |
| `UNKNOWN_ACTION` | The action name does not exist |
| `BAD_PAYLOAD` | Malformed JSON body, bad version, unexpected message type, bad address text |
| `OUT_OF_RANGE` | A value or state is not allowed (see section 5) |
| `ON_COOLDOWN` | The attack is still cooling down (the text says how many seconds) |
| `ROUND_NOT_RUNNING` | The round is not in the `Running` phase |

Each error carries `refSeq` when it answers an intent.

## 7. Snapshots

```text
SnapshotMessage { tick, round{phase, secondsLeft}, score{defenders, attacker},
                  nodes[], links[], packets[],
                  client?, router?, firewall?, dns?, attacker? }
```

- **Exactly one panel is non-null:** the receiver's own role. The others are omitted.
- `nodes` and `links` are the same for every role. `NodeView.status` is `Ok`, `Stressed` or `Down`.
  The web server is `Stressed` at 70% SYN-backlog use and `Down` when full. Any node with all links down is `Down`.
- `LinkView`: `{ id, a, b, cost, up, latencyMs, lossPercent }`.
- `score` is live while the round runs and final after it ends.
- **Packets visible to each role:**

  | Role | Sees |
  |---|---|
  | Client | only its own request's packets |
  | Router | packets on links L1, L2, L3, L7, L8 |
  | Firewall | packets on links L4, L5, L6 |
  | DNS | packets on link L7 |
  | Attacker | packets it sent |

- `PacketView`: `{ id, linkId, from, to, progress, protocol, suspicious, dropped }`. At most 200 packets are
  listed, the player's own request first.
- `progress` is 0 to 1 along the link at that tick. Clients extrapolate using `latencyMs` and `tickMs`.
- `suspicious` comes from the server's detection heuristic ("unknown sender during a flood"), never from ground truth.
- A dropped packet appears in exactly one snapshot with `dropped: true`, then disappears.
- The hidden truth label never leaves the server.

**Panels**

| Panel | Fields |
|---|---|
| Client | `status` (`Idle`, `ResolvingDns`, `Handshaking`, `AwaitingResponse`, `Succeeded`, `Failed`), `attempts`, `latencyMs?` |
| Router | `routes[]` of `{ destination, nextHop, metric }`: R1's routing table |
| Firewall | `rules[]` (top is checked first), `defaultAction`, `stats{ allowed, denied, synPerSecond }` (the last second) |
| Dns | `cache[]` of `{ domain, ip, ttlSeconds, suspicious }`, `validationEnabled`, `queriesServed` |
| Attacker | `detectionRisk` (0 to 100), `cooldowns[]` of `{ action, secondsLeft }`, `serverLoadPercent` |

## 8. Events and alerts

| Message | Who receives it |
|---|---|
| `EVENT` (default) | Every role **except** the Attacker: actions by players, dropped packets of the client's request, round milestones |
| `EVENT` (attacker-only) | The Attacker only: "flood started", "poisoning worked or failed", "you were detected" |
| `ALERT` | Every role except the Attacker. Kinds: `SYN_FLOOD`, `DNS_ANOMALY`, `LINK_DEGRADED` |

## 9. Round end

`ROUND_END { delivered, reason, final{defenders, attacker}, trace[] }` goes to every connected player.
`trace` is at most about 60 lines of plain text (each at most 220 characters): result, score breakdown, a
timeline of events, and drops grouped by place and reason, with the attack-versus-legitimate split revealed.

## 10. Topology

| Node | Address | Played by |
|---|---|---|
| CLIENT | 10.0.0.2 (network 10.0.0.0/24, background users 10.0.0.10 to 10.0.0.30) | Client |
| R1 | gateway | Router |
| R2, R3 | transit | automatic |
| FW | in front of WEB | Firewall |
| WEB | 203.0.113.10 | simulation |
| DNS | 198.51.100.53 | DNS |
| ATK | 192.0.2.66 | Attacker (terminal) |

| Link | Between | Base cost | Latency |
|---|---|---|---|
| L1 | CLIENT, R1 | 1 | 200 ms |
| L2 | R1, R2 | 1 | 200 ms |
| L3 | R1, R3 | 2 | 200 ms |
| L4 | R2, FW | 1 | 200 ms |
| L5 | R3, FW | 2 | 200 ms |
| L6 | FW, WEB | 1 | 200 ms |
| L7 | R1, DNS | 1 | 200 ms |
| L8 | R1, ATK | 1 | 200 ms |

The primary path is R1, R2, FW (cost 2). The backup is R1, R3, FW (cost 4).

These are addresses **inside the simulation**. They have nothing to do with the real addresses of the PCs
that run the game.

## 11. Game constants clients can rely on

| Rule | Value |
|---|---|
| Tick, snapshot interval | 100 ms |
| Countdown, round length | 5 s, 120 s |
| Packet TTL | 16 hops |
| Request attempts | 3, each timing out after 10 s |
| Web server SYN backlog | 100 half-open connections, each expiring after 3 s |
| Firewall at start | Default `Deny`, plus baseline rule #1 (TCP to 203.0.113.0/24 port 443, `Allow`) and rule #2 (TCP from 203.0.113.0/24, `Allow`). The firewall is stateless. |
| DNS | Cache TTL 30 s; validation adds 0.5 s to every answer; poisoning succeeds 70% of the time, 10% with validation on |
| Background traffic | Two new legitimate connections per second, each expiring after 10 s |
| Flood alert | 30 or more SYN/s at the firewall, repeated at most every 5 s |
| Attacker detection | Risk meter reaching 100 (see scoring.md) |

## 12. Command-line arguments

| Program | Arguments |
|---|---|
| Server | `--port 5000` `--bind 127.0.0.1` `--seed 42` `--no-autostart` `--dump-snapshots DIR` `--simulate FILE` |
| Client (Avalonia) | `--host 127.0.0.1` `--port 5000` `--roles Client,Router,Firewall,Dns` `--use-fixtures` |
| AttackerCli | `--host 127.0.0.1` `--port 5000` `--use-fixtures` |

Details:

- **`--bind`** (server): `127.0.0.1` accepts this PC only (the default). `0.0.0.0` accepts every PC that can
  reach it, and the server then prints this PC's IPv4 addresses. A value that is not an IPv4 address prints an
  error and the server does not start.
- **`--host`** (clients): the server's address, normally an IPv4 address such as `192.168.1.20`. Default `127.0.0.1`.
- **`--port`** (server and clients): 1 to 65535. Default `5000`.
- Client flag names are not case sensitive, and `--host=value` is accepted as well as `--host value`.
  A missing or invalid value prints an error and the client exits with code 2.
- `--host` and `--port` are read by the shared `ConnectionOptions` class (`ClientCore`), so the GUI and the
  attacker terminal behave identically.
- The server starts the countdown automatically once all roles have joined. A leftover `--autostart` flag is ignored.

## 13. Change rules

- `Core/` and this file change only through a pull request approved by the other member.
- Never rename or remove a field, only add. Bump `"v"` only for a breaking change both members agree on.
- Every new message type needs a round-trip test in `Core.Tests`.