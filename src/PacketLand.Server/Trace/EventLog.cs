using System.Security.Cryptography;
using System.Text;
using PacketLand.Core.Messages;
using PacketLand.Core.Model;

namespace PacketLand.Server.Trace;

public sealed record TimelineEntry(long Tick, EventSeverity Severity, string Text);

public sealed class DropTally{
    public int Legit { get; set; }
    public int Attack { get; set; }
    public int Total => Legit + Attack;
}

public sealed class EventLog{
    public const int MaxTimeline = 2000;

    private readonly List<TimelineEntry> _timeline = new();
    private readonly Dictionary<(string Node, DropReason Reason, string Detail), DropTally> _drops = new();

    public IReadOnlyList<TimelineEntry> Timeline => _timeline;
    public IReadOnlyDictionary<(string Node, DropReason Reason, string Detail), DropTally> Drops => _drops;

    public void RecordEvent(long tick, EventSeverity severity, string text){
        if (_timeline.Count < MaxTimeline)
            _timeline.Add(new TimelineEntry(tick, severity, text));
    }

    public void RecordDrop(string node, DropReason reason, string? detail, PacketTruth truth){
        var key = (node, reason, detail ?? "");
        if (!_drops.TryGetValue(key, out var tally))
            _drops[key] = tally = new DropTally();

        if (truth == PacketTruth.Legit) tally.Legit++;
        else tally.Attack++;
    }

    public string Fingerprint(){
        var sb = new StringBuilder();

        foreach (var e in _timeline)
            sb.Append(e.Tick).Append('|').Append(e.Severity).Append('|').Append(e.Text).Append('\n');

        foreach (var kv in _drops
                     .OrderBy(k => k.Key.Node, StringComparer.Ordinal)
                     .ThenBy(k => k.Key.Reason)
                     .ThenBy(k => k.Key.Detail, StringComparer.Ordinal)){
            sb.Append(kv.Key.Node).Append('|').Append(kv.Key.Reason).Append('|').Append(kv.Key.Detail)
              .Append('|').Append(kv.Value.Legit).Append('|').Append(kv.Value.Attack).Append('\n');
        }

        return Sha256(sb.ToString());
    }

    public static string Sha256(string text) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text)));
}