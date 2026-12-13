using PacketLand.Core.Model;

namespace PacketLand.Server.Sim;

public enum PacketKind { DnsQuery, DnsResponse, Syn, SynAck, HttpGet, HttpResponse }

public sealed class SimPacket{
    public SimPacket(Packet header, PacketKind kind, string origin, bool isObjective, string? data){
        Header = header;
        Kind = kind;
        Origin = origin;
        IsObjective = isObjective;
        Data = data;
    }

    public Packet Header { get; set; }
    public PacketKind Kind { get; }
    public string Origin { get; }
    public bool IsObjective { get; }
    public string? Data { get; }

    public long Id => Header.Id;
    public long FlowId => Header.FlowId;
    public PacketTruth Truth => Header.Truth;

    public bool Suspicious { get; set; }

    public string? LinkId { get; set; }
    public string From { get; set; } = "";
    public string To { get; set; } = "";
    public double Progress { get; set; }

    public bool Tracked { get; set; }
    public bool Dropped { get; set; }
    public bool Consumed { get; set; }
}