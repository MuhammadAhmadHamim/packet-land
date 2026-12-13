using System.Diagnostics;
using PacketLand.Core.Messages;
using PacketLand.Core.Model;
using PacketLand.Core.Net;
using PacketLand.Server.Sim;
using Xunit;

namespace PacketLand.Server.Tests;

public class BalanceTests{
    [Fact]
    public void Three_defensive_strategies_score_clearly_differently(){
        var allowlist = HeadlessTests.Run("flood-defended.json").Score.Defenders;
        var undefended = HeadlessTests.Run("flood-undefended.json").Score.Defenders;
        var blockAll = HeadlessTests.Run("block-everything.json").Score.Defenders;

        Assert.True(allowlist >= 900, $"allowlist scored {allowlist}");
        Assert.True(undefended <= allowlist - 100, $"undefended {undefended} vs allowlist {allowlist}");
        Assert.True(blockAll <= 300, $"block-everything scored {blockAll}");
    }

    [Fact]
    public void Snapshots_stay_under_the_frame_limit_during_a_spoofed_flood(){
        var h = new WorldHarness();
        h.Send(RoleType.Attacker, IntentActions.SynFlood, new SynFloodIntent(500, true));
        h.Run(60);
        var round = new RoundState(RoundPhase.Running, 100);

        foreach (var role in Enum.GetValues<RoleType>()){
            var snapshot = SnapshotBuilder.Build(h.World.Tick, round, new ScoreView(0, 0), role, h.World);
            var size = Envelope.Create(MessageTypes.Snapshot, 1, snapshot).ToBytes().Length;

            Assert.True(size < Framing.MaxFrameBytes, $"{role} snapshot is {size} bytes");
        }
    }

    [Fact]
    public void Packets_do_not_accumulate_after_a_flood(){
        var h = new WorldHarness();
        h.Send(RoleType.Attacker, IntentActions.SynFlood, new SynFloodIntent(300, false));

        h.Run(400);

        Assert.True(h.World.Packets.Count < 50, $"{h.World.Packets.Count} packets are still alive");
    }

    [Fact]
    public void A_flooded_round_simulates_in_a_few_seconds(){
        var watch = Stopwatch.StartNew();

        HeadlessTests.Run("flood-undefended.json");

        Assert.True(watch.Elapsed < TimeSpan.FromSeconds(30), $"took {watch.Elapsed}");
    }
}