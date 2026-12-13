using PacketLand.Core.Messages;
using PacketLand.Core.Model;

namespace PacketLand.Server.Engines;

public readonly record struct FirewallDecision(FirewallAction Action, int? RuleId, string Reason);

public sealed class FirewallEngine{
    public const int MaxRules = 20;

    private readonly List<FirewallRule> _rules = new();
    private readonly TokenBucketSet _buckets;
    private readonly RollingWindow _allowed;
    private readonly RollingWindow _denied;
    private readonly RollingWindow _syns;
    private int _nextRuleId = 1;

    public FirewallEngine(int ticksPerSecond){
        _buckets = new TokenBucketSet(ticksPerSecond);
        _allowed = new RollingWindow(ticksPerSecond);
        _denied = new RollingWindow(ticksPerSecond);
        _syns = new RollingWindow(ticksPerSecond);
    }

    public FirewallAction DefaultAction { get; set; } = FirewallAction.Deny;

    public IReadOnlyList<FirewallRule> Rules => _rules;

    public static FirewallEngine WithBaseline(int ticksPerSecond){
        var engine = new FirewallEngine(ticksPerSecond);
        var web = Ipv4Cidr.Parse("203.0.113.0/24");

        // Rule 1: traffic going to the web server's HTTPS port.
        engine.AddRule(new FirewallRule(0, Protocol.Tcp, null, web, 443, false, FirewallAction.Allow, 0));
        // Rule 2: return traffic coming back from the web server.
        engine.AddRule(new FirewallRule(0, Protocol.Tcp, web, null, null, false, FirewallAction.Allow, 0));

        return engine;
    }

    public FirewallRule AddRule(FirewallRule rule){
        var stored = rule with { Id = _nextRuleId++ };
        _rules.Insert(0, stored);
        return stored;
    }

    public bool RemoveRule(int id){
        var index = _rules.FindIndex(r => r.Id == id);
        if (index < 0) return false;

        _rules.RemoveAt(index);
        _buckets.Remove(id);
        return true;
    }

    public FirewallDecision Evaluate(Packet packet, long nowTick){
        if (packet.Flags == TcpFlags.Syn)
            _syns.Add(nowTick);

        var decision = Decide(packet, nowTick);
        (decision.Action == FirewallAction.Allow ? _allowed : _denied).Add(nowTick);
        return decision;
    }

    public FirewallStats Stats(long nowTick) =>
        new(_allowed.Sum(nowTick), _denied.Sum(nowTick), _syns.Sum(nowTick));

    private FirewallDecision Decide(Packet packet, long nowTick){
        foreach (var rule in _rules){
            if (!rule.Matches(packet)) continue;

            if (rule.Action == FirewallAction.RateLimit){
                return _buckets.TryConsume(rule.Id, nowTick, rule.LimitPerSecond)
                    ? new FirewallDecision(FirewallAction.Allow, rule.Id, "within rate limit")
                    : new FirewallDecision(FirewallAction.RateLimit, rule.Id, "rate limit exceeded");
            }

            return new FirewallDecision(rule.Action, rule.Id, "matched rule");
        }

        return new FirewallDecision(DefaultAction, null, "default policy");
    }
}