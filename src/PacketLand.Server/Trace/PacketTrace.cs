using System.Globalization;
using PacketLand.Server.Engines;
using PacketLand.Server.Sim;

namespace PacketLand.Server.Trace;

public static class PacketTrace{
    private const int MaxLineLength = 220;
    private const int HeadLines = 15;
    private const int TailLines = 24;
    private const int MaxDropGroups = 12;

    public static List<string> Build(World world, RoundOutcome outcome, ScoreBreakdown score){
        var tps = world.Config.TicksPerSecond;

        var lines = new List<string>{
            $"RESULT: {(outcome.Delivered ? "The request was delivered." : "The request failed.")} {outcome.Reason}",
            $"SCORE: defenders {score.Defenders} (delivery {score.Delivered}, latency {score.Latency}, " +
            $"legitimate traffic {score.Legit}, attack leakage {score.Leak}); attacker {score.Attacker} " +
            $"(packets {score.PacketPoints}, failure bonus {score.FailureBonus}, detections -{score.DetectionPenalty}).",
            "",
            "TIMELINE:",
        };

        var timeline = world.Log.Timeline;
        if (timeline.Count <= HeadLines + TailLines){
            lines.AddRange(timeline.Select(e => Format(e, tps)));
        }
        else{
            lines.AddRange(timeline.Take(HeadLines).Select(e => Format(e, tps)));
            lines.Add($"  ... {timeline.Count - HeadLines - TailLines} events omitted ...");
            lines.AddRange(timeline.Skip(timeline.Count - TailLines).Select(e => Format(e, tps)));
        }

        lines.Add("");
        lines.Add("DROPPED PACKETS (labels are revealed now that the round is over):");

        var groups = world.Log.Drops
            .OrderByDescending(kv => kv.Value.Total)
            .ThenBy(kv => kv.Key.Node, StringComparer.Ordinal)
            .ThenBy(kv => kv.Key.Reason)
            .ThenBy(kv => kv.Key.Detail, StringComparer.Ordinal)
            .Take(MaxDropGroups)
            .ToList();

        if (groups.Count == 0)
            lines.Add("  none");

        foreach (var (key, tally) in groups){
            var detail = key.Detail.Length > 0 ? $" ({key.Detail})" : "";
            lines.Add($"  {key.Node}: {World.Describe(key.Reason)}{detail} - " +
                      $"{tally.Total} packets ({tally.Attack} attack, {tally.Legit} legitimate)");
        }

        return lines.Select(l => l.Length > MaxLineLength ? l[..MaxLineLength] : l).ToList();
    }

    private static string Format(TimelineEntry entry, int ticksPerSecond){
        var seconds = (double)entry.Tick / ticksPerSecond;
        var minutes = (int)(seconds / 60);
        var rest = seconds - minutes * 60;
        return $"  [{minutes:D2}:{rest.ToString("00.0", CultureInfo.InvariantCulture)}] {entry.Text}";
    }
}