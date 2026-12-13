using PacketLand.Server.Roles;
using PacketLand.Server.Sim;

namespace PacketLand.Server.Engines;

public sealed record ScoreBreakdown(
    int Delivered, int Latency, int Legit, int Leak, int Defenders,
    int PacketPoints, int FailureBonus, int DetectionPenalty, int Attacker,
    double LegitRatio, double LeakRatio, double LatencyFactor);

public static class ScoringEngine{
    public const int DeliveredPoints = 400;
    public const int LatencyPoints = 200;
    public const int LegitPoints = 200;
    public const int LeakPoints = 200;
    public const int LatencyBaselineMs = 4000;
    public const int LatencyBudgetMs = 40000;

    public const int AttackPacketPoints = 5;
    public const int AttackPacketCap = 60;
    public const int FailureBonusPoints = 300;
    public const int DetectionPenaltyPoints = 50;

    public static ScoreBreakdown Compute(World world){
        var stats = world.Stats;
        var outcome = world.Outcome;
        var delivered = outcome?.Delivered == true;

        var latencyFactor = 0.0;
        if (delivered && world.FindRole<ClientRole>()?.LatencyMs is { } ms){
            latencyFactor = Math.Clamp(
                1.0 - (ms - LatencyBaselineMs) / (double)(LatencyBudgetMs - LatencyBaselineMs), 0.0, 1.0);
        }

        var resolved = stats.LegitFlowsCompleted + stats.LegitFlowsExpired;
        var legitRatio = resolved == 0 ? 1.0 : (double)stats.LegitFlowsCompleted / resolved;

        var leakRatio = stats.AttackSynsSent == 0
            ? 0.0
            : Math.Min(1.0, (double)stats.AttackSynsServed / stats.AttackSynsSent);

        var deliveredPoints = delivered ? DeliveredPoints : 0;
        var latencyPoints = (int)Math.Round(LatencyPoints * latencyFactor);
        var legitPoints = (int)Math.Round(LegitPoints * legitRatio);
        var leakPoints = (int)Math.Round(LeakPoints * (1.0 - leakRatio));
        var defenders = deliveredPoints + latencyPoints + legitPoints + leakPoints;

        var failedByAttack = outcome is { Delivered: false }
                             && (outcome.CausedByAttack || stats.ObjectiveDropsByAttack > 0);

        var packetPoints = AttackPacketPoints * Math.Min(stats.AttackSynsServed, AttackPacketCap);
        var failureBonus = failedByAttack ? FailureBonusPoints : 0;
        var detectionPenalty = DetectionPenaltyPoints * world.Security.Detections;
        var attacker = Math.Max(0, packetPoints + failureBonus - detectionPenalty);

        return new ScoreBreakdown(
            deliveredPoints, latencyPoints, legitPoints, leakPoints, defenders,
            packetPoints, failureBonus, detectionPenalty, attacker,
            legitRatio, leakRatio, latencyFactor);
    }
}