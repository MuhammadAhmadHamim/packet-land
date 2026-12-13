using PacketLand.Core.Messages;

namespace PacketLand.Server.Sim;

public sealed class AttackerNode : INodeHandler{
    public void Receive(SimPacket packet, World world){
        world.Consume(packet);

        if (!packet.IsObjective) return;

        world.Emit(EventSeverity.Danger, "The client's traffic arrived at the attacker's machine.");
        world.EndRound(false,
            "Traffic for example.com was redirected to the attacker (DNS poisoned).",
            causedByAttack: true);
    }
}