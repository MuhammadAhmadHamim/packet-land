using PacketLand.Core.Model;
using PacketLand.Server.Engines;
using PacketLand.Server.Roles;
using Xunit;

namespace PacketLand.Server.Tests;

public class ScoringTests{
    [Fact]
    public void Formula_matches_the_blueprint(){
        var h = new WorldHarness();
        var stats = h.World.Stats;
        stats.LegitFlowsCompleted = 3;
        stats.LegitFlowsExpired = 1;
        stats.AttackSynsSent = 100;
        stats.AttackSynsServed = 50;

        var score = ScoringEngine.Compute(h.World);

        Assert.Equal(150, score.Legit);       // 200 * 0.75
        Assert.Equal(100, score.Leak);        // 200 * (1 - 0.5)
        Assert.Equal(250, score.Defenders);   // not delivered yet
        Assert.Equal(250, score.PacketPoints);
        Assert.Equal(250, score.Attacker);
    }

    [Fact]
    public void Attacker_packet_points_are_capped(){
        var h = new WorldHarness();
        h.World.Stats.AttackSynsSent = 1000;
        h.World.Stats.AttackSynsServed = 1000;

        Assert.Equal(300, ScoringEngine.Compute(h.World).PacketPoints);
    }

    [Fact]
    public void Detections_cost_the_attacker_points(){
        var h = new WorldHarness();
        h.World.Stats.AttackSynsSent = 100;
        h.World.Stats.AttackSynsServed = 100;
        h.World.Security.AddRisk(150);
        h.Run(1);

        var score = ScoringEngine.Compute(h.World);

        Assert.Equal(1, h.World.Security.Detections);
        Assert.Equal(50, score.DetectionPenalty);
        Assert.Equal(250, score.Attacker);
    }

    [Fact]
    public void Clean_round_scores_almost_the_maximum(){
        var h = new WorldHarness();
        h.Client.TryStart(Addresses.Domain, h.World);
        Assert.True(h.RunUntil(() => h.World.Outcome is not null, 200));

        var score = ScoringEngine.Compute(h.World);

        Assert.Equal(400, score.Delivered);
        Assert.InRange(score.Defenders, 950, 1000);
        Assert.Equal(0, score.Attacker);
    }

    [Fact]
    public void Redirect_by_poisoned_dns_earns_the_attacker_the_failure_bonus(){
        var h = new WorldHarness();
        h.World.GetRole<DnsServerRole>().Resolver.ForcePoison(Addresses.Domain, Addresses.AttackerIp, 0);
        h.Client.TryStart(Addresses.Domain, h.World);
        Assert.True(h.RunUntil(() => h.World.Outcome is not null, 200));

        var score = ScoringEngine.Compute(h.World);

        Assert.Equal(0, score.Delivered);
        Assert.Equal(300, score.FailureBonus);
        Assert.True(score.Defenders < 500);
    }

    [Fact]
    public void A_timeout_without_any_attack_gives_no_failure_bonus(){
        var h = new WorldHarness();
        h.World.EndRound(false, "timed out");

        Assert.Equal(0, ScoringEngine.Compute(h.World).FailureBonus);
    }
}