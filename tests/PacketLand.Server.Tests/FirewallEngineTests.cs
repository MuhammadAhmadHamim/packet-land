using PacketLand.Core.Messages;
using PacketLand.Core.Model;
using PacketLand.Server.Engines;
using Xunit;

namespace PacketLand.Server.Tests;

public class FirewallEngineTests{
    private const int Tps = 10;

    private static Packet Syn(string src, string dst = Addresses.WebIp, int dstPort = 443) =>
        new(1, 1, Protocol.Tcp, Ipv4Cidr.ParseIp(src), Ipv4Cidr.ParseIp(dst), 1000, dstPort,
            TcpFlags.Syn, 16, PacketTruth.Legit);

    private static FirewallRule Rule(
        FirewallAction action, int? port = null, string? src = null, bool synOnly = false, int limit = 0) =>
        new(0, Protocol.Tcp, src is null ? (Ipv4Cidr?)null : Ipv4Cidr.Parse(src), null, port, synOnly, action, limit);

    [Fact]
    public void Default_deny_applies_when_no_rule_matches(){
        var fw = new FirewallEngine(Tps);

        var decision = fw.Evaluate(Syn(Addresses.ClientIp), 0);

        Assert.Equal(FirewallAction.Deny, decision.Action);
        Assert.Null(decision.RuleId);
    }

    [Fact]
    public void New_rules_go_on_top_and_first_match_wins(){
        var fw = new FirewallEngine(Tps);
        fw.AddRule(Rule(FirewallAction.Allow, port: 443));
        Assert.Equal(FirewallAction.Allow, fw.Evaluate(Syn(Addresses.ClientIp), 0).Action);

        var deny = fw.AddRule(Rule(FirewallAction.Deny, port: 443));
        var decision = fw.Evaluate(Syn(Addresses.ClientIp), 0);

        Assert.Equal(FirewallAction.Deny, decision.Action);
        Assert.Equal(deny.Id, decision.RuleId);

        fw.RemoveRule(deny.Id);

        Assert.Equal(FirewallAction.Allow, fw.Evaluate(Syn(Addresses.ClientIp), 0).Action);
    }

    [Fact]
    public void Rate_limit_allows_n_then_drops(){
        var fw = new FirewallEngine(Tps) { DefaultAction = FirewallAction.Allow };
        fw.AddRule(Rule(FirewallAction.RateLimit, port: 443, limit: 5));

        for (var i = 0; i < 5; i++)
            Assert.Equal(FirewallAction.Allow, fw.Evaluate(Syn(Addresses.ClientIp), 0).Action);

        Assert.Equal(FirewallAction.RateLimit, fw.Evaluate(Syn(Addresses.ClientIp), 0).Action);
    }

    [Fact]
    public void Syn_only_rule_ignores_other_packets(){
        var fw = new FirewallEngine(Tps) { DefaultAction = FirewallAction.Allow };
        fw.AddRule(Rule(FirewallAction.Deny, synOnly: true));
        var ack = Syn(Addresses.ClientIp) with { Flags = TcpFlags.Ack };

        Assert.Equal(FirewallAction.Allow, fw.Evaluate(ack, 0).Action);
        Assert.Equal(FirewallAction.Deny, fw.Evaluate(Syn(Addresses.ClientIp), 0).Action);
    }

    [Fact]
    public void Baseline_allows_web_traffic_in_both_directions_and_nothing_else(){
        var fw = FirewallEngine.WithBaseline(Tps);
        var synAck = new Packet(2, 1, Protocol.Tcp, Ipv4Cidr.ParseIp(Addresses.WebIp),
            Ipv4Cidr.ParseIp(Addresses.ClientIp), 443, 40001, TcpFlags.Syn | TcpFlags.Ack, 16, PacketTruth.Legit);

        Assert.Equal(FirewallAction.Allow, fw.Evaluate(Syn(Addresses.ClientIp), 0).Action);
        Assert.Equal(FirewallAction.Allow, fw.Evaluate(synAck, 0).Action);
        Assert.Equal(FirewallAction.Deny, fw.Evaluate(Syn(Addresses.ClientIp, "8.8.8.8", 80), 0).Action);
    }

    [Fact]
    public void Source_specific_rule_is_bypassed_by_spoofed_sources(){
        var fw = new FirewallEngine(Tps) { DefaultAction = FirewallAction.Allow };
        fw.AddRule(Rule(FirewallAction.RateLimit, port: 443, src: "192.0.2.0/24", limit: 1));

        Assert.Equal(FirewallAction.Allow, fw.Evaluate(Syn(Addresses.AttackerIp), 0).Action);
        Assert.Equal(FirewallAction.RateLimit, fw.Evaluate(Syn(Addresses.AttackerIp), 0).Action);

        for (var i = 0; i < 50; i++)
            Assert.Equal(FirewallAction.Allow, fw.Evaluate(Syn("8.8.8.8"), 0).Action);
    }

    [Fact]
    public void Stats_count_recent_packets_only(){
        var fw = new FirewallEngine(Tps);
        fw.AddRule(Rule(FirewallAction.Allow, port: 443));

        for (var i = 0; i < 3; i++) fw.Evaluate(Syn(Addresses.ClientIp), 5);
        for (var i = 0; i < 2; i++) fw.Evaluate(Syn(Addresses.ClientIp, dstPort: 22), 5);

        var now = fw.Stats(5);
        Assert.Equal(3, now.Allowed);
        Assert.Equal(2, now.Denied);
        Assert.Equal(5, now.SynPerSecond);

        var later = fw.Stats(5 + Tps);
        Assert.Equal(0, later.Allowed + later.Denied + later.SynPerSecond);
    }
}