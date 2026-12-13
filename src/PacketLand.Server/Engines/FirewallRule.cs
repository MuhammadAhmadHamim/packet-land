using PacketLand.Core.Messages;
using PacketLand.Core.Model;

namespace PacketLand.Server.Engines;

public sealed record FirewallRule(
    int Id,
    Protocol? Proto,
    Ipv4Cidr? Src,
    Ipv4Cidr? Dst,
    int? DstPort,
    bool SynOnly,
    FirewallAction Action,
    int LimitPerSecond){
    public bool Matches(Packet p) =>
        (Proto is null || p.Protocol == Proto)
        && (Src is null || Src.Value.Contains(p.SrcIp))
        && (Dst is null || Dst.Value.Contains(p.DstIp))
        && (DstPort is null || p.DstPort == DstPort)
        && (!SynOnly || p.Flags == TcpFlags.Syn);

    public static FirewallRule FromDto(FirewallRuleDto dto, int id) => new(
        id,
        dto.Protocol,
        dto.Source is null ? (Ipv4Cidr?)null : Ipv4Cidr.Parse(dto.Source),
        dto.Destination is null ? (Ipv4Cidr?)null : Ipv4Cidr.Parse(dto.Destination),
        dto.DestinationPort,
        dto.SynOnly,
        dto.Action,
        dto.LimitPerSecond);

    public FirewallRuleDto ToDto() => new(
        Id, Proto, Src?.ToString(), Dst?.ToString(), DstPort, SynOnly, Action, LimitPerSecond);
}