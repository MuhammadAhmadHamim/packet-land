namespace PacketLand.Server.Sim;

public sealed class RoundStats{
    public int LegitFlowsStarted { get; set; }
    public int LegitFlowsCompleted { get; set; }
    public int LegitFlowsExpired { get; set; }
    public int AttackSynsSent { get; set; }
    public int AttackSynsServed { get; set; }
    public int ObjectiveDropsByAttack { get; set; }
}