using PacketLand.Core.Messages;
using PacketLand.Core.Model;
using PacketLand.Server.Net;

namespace PacketLand.Server.Sim;

public readonly record struct IntentError(string Code, string Text);

public enum EventAudience { Defenders, Attacker, Everyone }

public sealed record PendingEvent(
    EventSeverity Severity, string Text, long? PacketId, EventAudience Audience = EventAudience.Defenders);

public sealed record PendingAlert(string Kind, string Text);

public sealed record RoundOutcome(bool Delivered, string Reason, bool CausedByAttack = false);

public sealed record PacketDrop(SimPacket Packet, DropReason Reason, string Node, string? Detail);

public interface ITickable{
    void OnTick(long tick, World world);
}

public interface INodeHandler{
    NodeStatus Status => NodeStatus.Ok;

    void Receive(SimPacket packet, World world);
}

public interface IPlayerRole{
    RoleType Type { get; }

    void Handle(PlayerSession session, string action, Envelope envelope, World world);

    void ContributePanel(PanelSlot slot, World world);
}

public sealed class PanelSlot{
    public ClientPanel? Client { get; set; }
    public RouterPanel? Router { get; set; }
    public FirewallPanel? Firewall { get; set; }
    public DnsPanel? Dns { get; set; }
    public AttackerPanel? Attacker { get; set; }
}