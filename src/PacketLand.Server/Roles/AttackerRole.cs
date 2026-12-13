using PacketLand.Core.Messages;
using PacketLand.Core.Model;
using PacketLand.Server.Dns;
using PacketLand.Server.Net;
using PacketLand.Server.Sim;

namespace PacketLand.Server.Roles;

public sealed class AttackerRole : IPlayerRole, ITickable{
    public const int FloodSeconds = 20;
    public const int FloodCooldownSeconds = 30;
    public const int PoisonCooldownSeconds = 15;
    public const int DegradeSeconds = 8;
    public const int DegradeCooldownSeconds = 20;
    public const int DegradeExtraLatencyTicks = 6;
    public const int DegradeLossPercent = 40;
    public const int SpoofInsideSubnetPercent = 30;
    private const int HttpPort = 443;

    private static readonly uint WebIp = Ipv4Cidr.ParseIp(Addresses.WebIp);
    private static readonly uint AttackerIp = Ipv4Cidr.ParseIp(Addresses.AttackerIp);
    private static readonly uint ClientBase = Ipv4Cidr.ParseIp("10.0.0.0");

    private readonly Dictionary<string, long> _readyAtTick = new();
    private readonly Dictionary<string, long> _degradeEnds = new();
    private long _floodEndsTick;
    private int _floodRate;
    private bool _floodSpoof;
    private double _carry;

    public RoleType Type => RoleType.Attacker;

    public void Handle(PlayerSession session, string action, Envelope envelope, World world){
        var left = CooldownLeftTicks(action, world.Tick);
        if (left > 0){
            var seconds = (left + world.Config.TicksPerSecond - 1) / world.Config.TicksPerSecond;
            session.SendError(ErrorCodes.OnCooldown, $"{action} is on cooldown for {seconds} more seconds.", envelope.Seq);
            return;
        }

        switch (action){
            case IntentActions.SynFlood:
                Flood(session, envelope, world);
                break;
            case IntentActions.PoisonDns:
                Poison(session, envelope, world);
                break;
            case IntentActions.DegradeLink:
                Degrade(session, envelope, world);
                break;
        }
    }

    public void OnTick(long tick, World world){
        RestoreExpiredLinks(tick, world);

        if (_floodRate == 0) return;

        if (tick >= _floodEndsTick){
            _floodRate = 0;
            world.EmitTo(EventAudience.Attacker, EventSeverity.Info, "SYN flood ended.");
            return;
        }

        _carry += _floodRate / (double)world.Config.TicksPerSecond;
        var count = (int)_carry;
        _carry -= count;

        for (var i = 0; i < count; i++)
            SendSyn(world);
    }

    public void ContributePanel(PanelSlot slot, World world){
        var tps = world.Config.TicksPerSecond;

        var cooldowns = new[] { IntentActions.SynFlood, IntentActions.PoisonDns, IntentActions.DegradeLink }
            .Select(a => new CooldownView(a, (int)((CooldownLeftTicks(a, world.Tick) + tps - 1) / tps)))
            .ToList();

        var web = world.FindNode<SimServer>();
        var load = web is null ? 0 : (int)Math.Clamp(web.Connections.LoadPercent, 0, 100);

        slot.Attacker = new AttackerPanel((int)Math.Clamp(world.Security.Risk, 0, 100), cooldowns, load);
    }

    private void Flood(PlayerSession session, Envelope envelope, World world){
        var intent = envelope.ReadPayload<SynFloodIntent>();
        if (intent.Rate is < 1 or > 500){
            session.SendError(ErrorCodes.OutOfRange, "Rate must be 1..500 packets per second.", envelope.Seq);
            return;
        }

        _floodRate = intent.Rate;
        _floodSpoof = intent.Spoof;
        _carry = 0;
        _floodEndsTick = world.Tick + FloodSeconds * world.Config.TicksPerSecond;

        StartCooldown(IntentActions.SynFlood, FloodCooldownSeconds, world);
        world.Security.AddRisk(intent.Rate / 10.0);
        world.EmitTo(EventAudience.Attacker, EventSeverity.Info,
            $"SYN flood started: {intent.Rate}/s for {FloodSeconds} s{(intent.Spoof ? " with spoofed sources" : "")}.");
    }

    private void Poison(PlayerSession session, Envelope envelope, World world){
        var intent = envelope.ReadPayload<PoisonDnsIntent>();

        if (!string.Equals(intent.Domain, Addresses.Domain, StringComparison.OrdinalIgnoreCase)){
            session.SendError(ErrorCodes.OutOfRange, $"Only {Addresses.Domain} can be poisoned.", envelope.Seq);
            return;
        }

        try{
            Ipv4Cidr.ParseIp(intent.FakeIp);
        }
        catch (FormatException){
            session.SendError(ErrorCodes.BadPayload, "FakeIp is not a valid IPv4 address.", envelope.Seq);
            return;
        }

        StartCooldown(IntentActions.PoisonDns, PoisonCooldownSeconds, world);
        world.Security.AddRisk(10);

        var resolver = world.GetRole<DnsServerRole>().Resolver;
        if (resolver.TryPoison(Addresses.Domain, intent.FakeIp, world.Rng, world.Tick)){
            world.EmitTo(EventAudience.Attacker, EventSeverity.Info,
                $"DNS poisoning worked: {Addresses.Domain} now resolves to {intent.FakeIp} for {DnsResolver.CacheTtlSeconds} s.");
        }
        else{
            world.EmitTo(EventAudience.Attacker, EventSeverity.Warning,
                "DNS poisoning failed (the resolver's validation, or bad luck).");
        }
    }

    private void Degrade(PlayerSession session, Envelope envelope, World world){
        var intent = envelope.ReadPayload<DegradeLinkIntent>();
        if (!world.Topology.TryGetLink(intent.LinkId, out var link)){
            session.SendError(ErrorCodes.OutOfRange, "Unknown link.", envelope.Seq);
            return;
        }

        link.Degrade(DegradeExtraLatencyTicks, DegradeLossPercent);
        _degradeEnds[link.Id] = world.Tick + DegradeSeconds * world.Config.TicksPerSecond;

        StartCooldown(IntentActions.DegradeLink, DegradeCooldownSeconds, world);
        world.Security.AddRisk(5);
        world.EmitTo(EventAudience.Attacker, EventSeverity.Info,
            $"Link {link.Id} degraded for {DegradeSeconds} s.");
    }

    private void SendSyn(World world){
        uint source;
        if (!_floodSpoof){
            source = AttackerIp;
        }
        else if (world.Rng.Next(100) < SpoofInsideSubnetPercent){
            source = ClientBase + (uint)world.Rng.Next(100, 250);
        }
        else{
            source = (uint)world.Rng.NextInt64(0x01000000L, 0xDF000000L);
        }

        var syn = world.NewPacket(
            origin: NodeIds.Attacker, kind: PacketKind.Syn, protocol: Protocol.Tcp,
            srcIp: source, dstIp: WebIp, srcPort: 1024 + world.Rng.Next(64000), dstPort: HttpPort,
            flags: TcpFlags.Syn, flowId: world.NewFlowId(), truth: PacketTruth.Attack, isObjective: false);

        world.Stats.AttackSynsSent++;
        world.Send(NodeIds.Attacker, syn);
    }

    private void RestoreExpiredLinks(long tick, World world){
        foreach (var (id, end) in _degradeEnds.ToList()){
            if (tick < end) continue;

            if (world.Topology.TryGetLink(id, out var link))
                link.ResetImpairment();
            _degradeEnds.Remove(id);
        }
    }

    private long CooldownLeftTicks(string action, long nowTick) =>
        _readyAtTick.TryGetValue(action, out var ready) ? Math.Max(0, ready - nowTick) : 0;

    private void StartCooldown(string action, int seconds, World world) =>
        _readyAtTick[action] = world.Tick + seconds * world.Config.TicksPerSecond;
}