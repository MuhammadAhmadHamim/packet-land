# PacketLand: Scoring

Two scores are tracked: **defenders** (Client, Router, Firewall and DNS share one score) and the
**attacker**. Both are computed by `Engines/ScoringEngine.cs` from counters the world keeps, so they are
reproducible: the same seed and the same actions always give the same score.

The score appears live in every snapshot while the round runs and is final in `ROUND_END`, together with
the breakdown in the trace.

---

## 1. Defender score (0 to 1000)

```text
Defenders = 400 · delivered
          + 200 · latencyFactor
          + 200 · legitRatio
          + 200 · (1 − leakRatio)
```

| Component | Max | Meaning |
|---|---|---|
| Delivery | 400 | The client's request got its response. Zero if the round failed. |
| Speed | 200 | How fast the response arrived (only counted when delivered) |
| Legitimate traffic | 200 | Share of background users who were served, not blocked or starved |
| Attack leakage | 200 | Share of flood SYNs that were stopped before the web server |

### How the three ratios are measured

**`latencyFactor`** is based on the client's time from `START_REQUEST` to the response:

```text
latencyFactor = clamp(1 − (latencyMs − 4000) / (40000 − 4000), 0, 1)
```

4 seconds is the fastest possible round trip with no interference, so it scores a full 200. At 40 seconds or
more it scores 0. Being forced to retry or to detour through a slower path costs points.

**`legitRatio`** looks at the background users the server simulates (two new connections per second):

```text
legitRatio = completed / (completed + expired)        (1.0 if none has finished yet)
```

A connection that is still in progress counts for neither side. A connection expires after 10 seconds without a response.

**`leakRatio`** counts flood SYNs that **reached the web server**, even if the server then refused them:

```text
leakRatio = min(1, floodSynsServed / floodSynsSent)   (0 if there was no flood)
```

### Live score

During the round the same formula is evaluated every tick. Before delivery the "delivery" and "speed"
parts are 0, so the defenders' live score starts below 400 and jumps when the response arrives.

---

## 2. Attacker score

```text
Attacker = max(0,  5 · min(floodSynsServed, 60)
                 + 300 · failedByAttack
                 − 50 · detections)
```

| Component | Meaning |
|---|---|
| Packet points | 5 points per flood SYN that reached the web server, capped at 60 packets (300 points) |
| Failure bonus | +300 if the round failed **because of the attacker** |
| Detection penalty | −50 each time the attacker is detected |

**`failedByAttack`** is true when the round was not delivered and either:

- the client's traffic was redirected to the attacker (DNS poisoning worked), or
- one of the client's own packets was dropped because the SYN backlog was full or a degraded link lost it.

A round that simply times out with no attacker involvement gives the attacker nothing.

---

## 3. Detection and the risk meter

The attacker has a hidden-from-defenders **risk meter** (0 to 100, capped at 150 internally). It rises
when the attacker acts or when the defenders' monitoring notices something, and it decays by 1 point
per second.

| Source of risk | Amount |
|---|---|
| Launching a SYN flood | `rate / 10` (a rate of 300 adds 30) |
| Poisoning attempt | +10 |
| Degrading a link | +5 |
| A flood alert (flood of 30+ SYN/s, repeated every 5 s) | +25 |
| A DNS anomaly alert (3 s after the poisoned answer appears, or at the next one-second check with validation on) | +40 |
| A degraded-link alert | +20 |

When the meter reaches **100** the attacker is **detected**: −50 points, the defenders get an
"Intrusion detected" event, the attacker is told, and the meter drops to 40. A long, loud flood therefore
loses points, while short and rare attacks stay safe. This is the attacker's own trade-off.

The firewall does **not** detect the attacker. It only filters packets. Detection is the separate
monitoring (`SecurityEngine`) that raises alerts and feeds this meter.

---

## 4. Why there is no safe extreme

| Strategy | What happens to the score |
|---|---|
| **Block everything** (default deny, no allow rules) | No request gets through: 0 delivery, 0 speed, 0 legitimate traffic. Only the 200 "no leakage" points remain, so the defenders score about **200**. |
| **Allow everything** (default allow, no rules) | A flood fills the backlog. Leakage approaches 100%, the client's attempts fail, and legitimate traffic starves. |
| **Do nothing** against a flood | Same as above: clearly below a working defence. |
| **Allowlist defence** (deny SYNs to the web server, allow SYNs from the client network) | Delivered, nothing leaks, real users unaffected: close to **1000**. |
| **Rate limit only** | Stops a spoofed flood too, but throttles real users, so it costs some legitimate-traffic points. |

The balance tests in `BalanceTests` assert exactly this ordering: the allowlist defence scores at least
900, doing nothing against a flood scores at least 100 less, and blocking everything scores at most 300.

---

## 5. Worked examples

**A clean round.** Delivered after 4.4 s, no attack, all background connections served:

```text
400 + 200·(1 − (4400−4000)/36000) + 200·1.0 + 200·(1 − 0)
= 400 + 198 + 200 + 200 = 998
Attacker: 0
```

**Everything blocked.** Both baseline rules removed, no attack. Nothing is delivered, every background
connection expires:

```text
0 + 0 + 200·0 + 200·(1 − 0) = 200
```

**A successful flood.** 80 flood SYNs reach the web server out of 600 sent, the client's SYN is dropped
with "backlog full", the round fails, and the attacker was detected once:

```text
Attacker = 5·60 (capped) + 300 − 50 = 550
Defenders = 0 + 0 + 200·legitRatio + 200·(1 − 80/600) = 200·legitRatio + 173
```

---

## 6. Where the numbers live

| What | Constant | File | Value |
|---|---|---|---|
| Delivery, speed, legitimate, leakage points | `DeliveredPoints`, `LatencyPoints`, `LegitPoints`, `LeakPoints` | `ScoringEngine.cs` | 400 / 200 / 200 / 200 |
| Best and worst latency | `LatencyBaselineMs`, `LatencyBudgetMs` | `ScoringEngine.cs` | 4000 / 40000 |
| Attacker packet points and cap | `AttackPacketPoints`, `AttackPacketCap` | `ScoringEngine.cs` | 5 / 60 |
| Failure bonus, detection penalty | `FailureBonusPoints`, `DetectionPenaltyPoints` | `ScoringEngine.cs` | 300 / 50 |
| Flood duration and cooldown | `FloodSeconds`, `FloodCooldownSeconds` | `AttackerRole.cs` | 20 s / 30 s |
| Fake sources that look like real clients | `SpoofInsideSubnetPercent` | `AttackerRole.cs` | 30% |
| Link degrade strength | `DegradeLossPercent`, `DegradeExtraLatencyTicks` | `AttackerRole.cs` | 40% / +6 ticks |
| What counts as a flood | `FloodThresholdPerSecond` | `SecurityEngine.cs` | 30 SYN/s |
| How quickly the attacker is caught | `FloodAlertRisk`, `RiskDecayPerSecond`, `DetectionThreshold` | `SecurityEngine.cs` | 25 / 1 per s / 100 |
| Poisoning odds | `PoisonChanceValidationOff/On` | `DnsResolver.cs` | 70% / 10% |
| Server SYN capacity and timeout | `BacklogCapacity`, `HalfOpenTimeoutSeconds` | `GameConfig.cs` | 100 / 3 s |
| Amount of background traffic | `StartEveryTicks` | `TrafficGenerator.cs` | every 5 ticks |

To tune: change one value, then run a scenario and read the result and the trace:

```bash
dotnet run --project src/PacketLand.Server -- --simulate fixtures/intents/flood-undefended.json
```

Re-run `dotnet test` afterwards. The balance and security tests will tell you if a change broke the
intended ordering.

---

## 7. What scoring never uses

The `Truth` label on packets (legitimate or attack) is used **only** to count outcomes for scoring and for the
final trace. The simulation itself never behaves differently for attack and legitimate packets, and the
`suspicious` flag shown to players comes from a heuristic ("unknown sender during a flood"), never from the label.