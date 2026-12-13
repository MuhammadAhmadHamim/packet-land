using PacketLand.Core.Messages;
using PacketLand.Core.Model;
using PacketLand.Server.Engines;
using PacketLand.Server.Net;
using PacketLand.Server.Sim;

namespace PacketLand.Server.Roles;

public sealed class FirewallRole : IPlayerRole, INodeHandler{
    public FirewallRole(int ticksPerSecond) => Engine = FirewallEngine.WithBaseline(ticksPerSecond);

    public FirewallEngine Engine { get; }

    public RoleType Type => RoleType.Firewall;

    public void Receive(SimPacket packet, World world){
        var decision = Engine.Evaluate(packet.Header, world.Tick);
        var detail = decision.RuleId is { } id
            ? $"rule {id}: {decision.Reason}"
            : decision.Reason;

        switch (decision.Action){
            case FirewallAction.Allow:
                world.Forward(NodeIds.Firewall, packet);
                break;
            case FirewallAction.RateLimit:
                world.Drop(packet, DropReason.RateLimited, NodeIds.Firewall, detail);
                break;
            default:
                world.Drop(packet, DropReason.FirewallDenied, NodeIds.Firewall, detail);
                break;
        }
    }

    public void Handle(PlayerSession session, string action, Envelope envelope, World world){
        switch (action){
            case IntentActions.AddRule:
                AddRule(session, envelope, world);
                break;
            case IntentActions.RemoveRule:
                RemoveRule(session, envelope, world);
                break;
            case IntentActions.SetDefault:
                SetDefault(session, envelope, world);
                break;
        }
    }

    public void ContributePanel(PanelSlot slot, World world) =>
        slot.Firewall = new FirewallPanel(
            Engine.Rules.Select(r => r.ToDto()).ToList(),
            Engine.DefaultAction,
            Engine.Stats(world.Tick));

    private void AddRule(PlayerSession session, Envelope envelope, World world){
        var dto = envelope.ReadPayload<AddRuleIntent>().Rule;

        if (Engine.Rules.Count >= FirewallEngine.MaxRules){
            session.SendError(ErrorCodes.OutOfRange, $"At most {FirewallEngine.MaxRules} rules are allowed.", envelope.Seq);
            return;
        }
        if (dto.DestinationPort is < 1 or > 65535){
            session.SendError(ErrorCodes.OutOfRange, "Port must be 1..65535.", envelope.Seq);
            return;
        }
        if (dto.Action == FirewallAction.RateLimit && dto.LimitPerSecond is < 1 or > 1000){
            session.SendError(ErrorCodes.OutOfRange, "Rate limit must be 1..1000 per second.", envelope.Seq);
            return;
        }

        FirewallRule rule;
        try{
            rule = FirewallRule.FromDto(dto, 0);
        }
        catch (Exception ex) when (ex is FormatException or OverflowException){
            session.SendError(ErrorCodes.BadPayload, "Bad address or prefix in rule.", envelope.Seq);
            return;
        }

        var stored = Engine.AddRule(rule);
        world.Emit(EventSeverity.Info, $"Firewall added rule {stored.Id}: {Describe(stored)}.");
    }

    private void RemoveRule(PlayerSession session, Envelope envelope, World world){
        var intent = envelope.ReadPayload<RemoveRuleIntent>();

        if (!Engine.RemoveRule(intent.RuleId)){
            session.SendError(ErrorCodes.OutOfRange, $"There is no rule {intent.RuleId}.", envelope.Seq);
            return;
        }

        world.Emit(EventSeverity.Info, $"Firewall removed rule {intent.RuleId}.");
    }

    private void SetDefault(PlayerSession session, Envelope envelope, World world){
        var intent = envelope.ReadPayload<SetDefaultIntent>();

        if (intent.Action is not (FirewallAction.Allow or FirewallAction.Deny)){
            session.SendError(ErrorCodes.OutOfRange, "The default policy must be Allow or Deny.", envelope.Seq);
            return;
        }

        Engine.DefaultAction = intent.Action;
        world.Emit(EventSeverity.Info, $"Firewall default policy is now {intent.Action}.");
    }

    private static string Describe(FirewallRule r){
        var parts = new List<string>();
        if (r.Proto is { } proto) parts.Add(proto.ToString().ToUpperInvariant());
        if (r.SynOnly) parts.Add("SYN only");
        if (r.Src is { } src) parts.Add($"from {src}");
        if (r.Dst is { } dst) parts.Add($"to {dst}");
        if (r.DstPort is { } port) parts.Add($"port {port}");

        var match = parts.Count == 0 ? "all traffic" : string.Join(" ", parts);

        return r.Action == FirewallAction.RateLimit
            ? $"rate-limit {match} to {r.LimitPerSecond}/s"
            : $"{r.Action.ToString().ToLowerInvariant()} {match}";
    }
}