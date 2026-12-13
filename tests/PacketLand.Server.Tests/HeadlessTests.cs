using PacketLand.Core.Model;
using PacketLand.Server.Sim;
using Xunit;

namespace PacketLand.Server.Tests;

public class HeadlessTests{
    internal static string Fixture(string name) => Path.Combine(AppContext.BaseDirectory, "fixtures", name);

    internal static HeadlessResult Run(string name, int seed = 42) =>
        HeadlessRunner.Run(HeadlessRunner.LoadScenario(Fixture(name)), new GameConfig(Seed: seed), TopologyTests.LoadDefault());

    [Fact]
    public void Clean_round_is_delivered(){
        var result = Run("clean-round.json");

        Assert.True(result.Outcome.Delivered);
        Assert.Empty(result.Errors);
    }

    [Fact]
    public void Allowlist_defence_delivers_the_round_and_lets_no_attack_through(){
        var result = Run("flood-defended.json");

        Assert.True(result.Outcome.Delivered);
        Assert.Empty(result.Errors);
        Assert.Equal(0, result.World.Stats.AttackSynsServed);
        Assert.True(result.World.Stats.AttackSynsSent > 100);
    }

    [Fact]
    public void Undefended_flood_overflows_the_backlog(){
        var result = Run("flood-undefended.json");

        Assert.Contains(result.World.Log.Drops.Keys, k => k.Reason == DropReason.BacklogFull);
        Assert.True(result.World.Stats.AttackSynsServed > 100);
    }

    [Fact]
    public void Blocking_everything_fails_the_round(){
        var result = Run("block-everything.json");

        Assert.False(result.Outcome.Delivered);
    }
}