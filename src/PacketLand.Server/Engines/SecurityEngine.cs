using PacketLand.Core.Messages;
using PacketLand.Core.Model;
using PacketLand.Server.Roles;
using PacketLand.Server.Sim;

namespace PacketLand.Server.Engines;

public sealed class SecurityEngine : ITickable{
    public const int FloodThresholdPerSecond = 30;
    public const int FloodAlertSpacingSeconds = 5;
    public const int DnsAnomalyDelaySeconds = 3;
    public const double RiskDecayPerSecond = 1.0;
    public const double FloodAlertRisk = 25;
    public const double DnsAnomalyRisk = 40;
    public const double LinkAlertRisk = 20;
    public const double DetectionThreshold = 100;
    public const double RiskAfterDetection = 40;

    private readonly int _ticksPerSecond;
    private readonly Dictionary<uint, int> _sources = new();
    private readonly HashSet<uint> _knownGood = new();
    private readonly Dictionary<string, long> _poisonFirstSeen = new();
    private readonly HashSet<string> _poisonFlagged = new();
    private readonly HashSet<string> _degradedFlagged = new();
    private int _synThisSecond;
    private int _synLastSecond;
    private long? _lastFloodAlertTick;

    public SecurityEngine(int ticksPerSecond) => _ticksPerSecond = ticksPerSecond;

    public double Risk { get; private set; }
    public int Detections { get; private set; }

    public bool FloodActive => Math.Max(_synThisSecond, _synLastSecond) >= FloodThresholdPerSecond;

    public void AddRisk(double amount) => Risk = Math.Min(150, Risk + amount);

    public bool IsFlagged(string domain, string ip) => _poisonFlagged.Contains(Key(domain, ip));

    public void OnArrive(string node, SimPacket packet, long tick){
        if (node != NodeIds.Firewall) return;

        var header = packet.Header;

        if (packet.Kind == PacketKind.HttpGet){
            _knownGood.Add(header.SrcIp);
            return;
        }

        if (packet.Kind != PacketKind.Syn) return;

        _synThisSecond++;
        _sources[header.SrcIp] = _sources.GetValueOrDefault(header.SrcIp) + 1;
        packet.Suspicious = FloodActive && !_knownGood.Contains(header.SrcIp);
    }

    public void OnTick(long tick, World world){
        Risk = Math.Max(0, Risk - RiskDecayPerSecond / _ticksPerSecond);

        if (tick % _ticksPerSecond == 0){
            CheckFlood(tick, world);
            CheckDns(tick, world);
            CheckLinks(world);

            _synLastSecond = _synThisSecond;
            _synThisSecond = 0;
            _sources.Clear();
        }

        if (Risk >= DetectionThreshold)
            RegisterDetection(world);
    }

    private void CheckFlood(long tick, World world){
        var rate = _synThisSecond;
        if (rate < FloodThresholdPerSecond) return;
        if (_lastFloodAlertTick is { } last && tick - last < FloodAlertSpacingSeconds * _ticksPerSecond) return;

        _lastFloodAlertTick = tick;

        var top = _sources.OrderByDescending(kv => kv.Value).ThenBy(kv => kv.Key).First();
        var spoofed = _sources.Count >= 15 && top.Value <= 3;

        var text = spoofed
            ? $"SYN flood: {rate} SYN/s to WEB:443 from {_sources.Count} different sources, mostly one packet each (the source addresses look spoofed)."
            : $"SYN flood: {rate} SYN/s to WEB:443, most of it from {Ipv4Cidr.FormatIp(top.Key)}.";

        world.EmitAlert(AlertKinds.SynFlood, text);
        AddRisk(FloodAlertRisk);
    }

    private void CheckDns(long tick, World world){
        var dns = world.FindRole<DnsServerRole>();
        if (dns is null) return;

        var live = new HashSet<string>();
        var delay = dns.Resolver.ValidationEnabled ? 0 : DnsAnomalyDelaySeconds * _ticksPerSecond;

        foreach (var row in dns.Resolver.CacheRows(world.Tick)){
            if (!row.Poisoned) continue;

            var key = Key(row.Domain, row.Ip);
            live.Add(key);
            _poisonFirstSeen.TryAdd(key, tick);

            if (_poisonFlagged.Contains(key) || tick - _poisonFirstSeen[key] < delay) continue;

            _poisonFlagged.Add(key);
            world.EmitAlert(AlertKinds.DnsAnomaly,
                $"DNS answer for {row.Domain} changed to {row.Ip} (expected {Addresses.WebIp}).");
            AddRisk(DnsAnomalyRisk);
        }

        foreach (var stale in _poisonFirstSeen.Keys.Where(k => !live.Contains(k)).ToList()){
            _poisonFirstSeen.Remove(stale);
            _poisonFlagged.Remove(stale);
        }
    }

    private void CheckLinks(World world){
        foreach (var link in world.Topology.Links){
            if (link.LossPercent > 0){
                if (_degradedFlagged.Add(link.Id)){
                    world.EmitAlert(AlertKinds.LinkDegraded,
                        $"Link {link.Id} is degraded: {link.LossPercent}% packet loss and {link.LatencyTicks * world.Config.TickMs} ms latency.");
                    AddRisk(LinkAlertRisk);
                }
            }
            else{
                _degradedFlagged.Remove(link.Id);
            }
        }
    }

    private void RegisterDetection(World world){
        Detections++;
        Risk = RiskAfterDetection;

        world.Emit(EventSeverity.Danger, "Intrusion detected: the attacker's activity has been traced.");
        world.EmitTo(EventAudience.Attacker, EventSeverity.Danger,
            "You were detected! The defenders traced your activity (points deducted).");
    }

    private static string Key(string domain, string ip) => $"{domain}|{ip}";
}