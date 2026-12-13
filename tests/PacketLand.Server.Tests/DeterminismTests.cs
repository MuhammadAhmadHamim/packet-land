using System.Text.Json;
using PacketLand.Core.Messages;
using PacketLand.Core.Model;
using PacketLand.Core.Net;
using PacketLand.Server.Sim;
using Xunit;

namespace PacketLand.Server.Tests;

public class DeterminismTests{
    [Theory]
    [InlineData("clean-round.json")]
    [InlineData("flood-defended.json")]
    [InlineData("flood-undefended.json")]
    public void Same_seed_gives_the_same_log(string fixture){
        var first = HeadlessTests.Run(fixture, seed: 7);
        var second = HeadlessTests.Run(fixture, seed: 7);

        Assert.Equal(first.Fingerprint, second.Fingerprint);
        Assert.Equal(first.Score, second.Score);
    }

    [Fact]
    public void Spoofed_flood_is_reproducible_for_a_seed(){
        var scenario = new Scenario(400, new List<ScenarioStep>{
            new(0, RoleType.Attacker, IntentActions.SynFlood,
                JsonSerializer.SerializeToElement(new SynFloodIntent(200, true), JsonOptions.Default)),
            new(20, RoleType.Client, IntentActions.StartRequest,
                JsonSerializer.SerializeToElement(new StartRequestIntent(Addresses.Domain), JsonOptions.Default)),
        });

        HeadlessResult Run() => HeadlessRunner.Run(scenario, new GameConfig(Seed: 99), TopologyTests.LoadDefault());

        Assert.Equal(Run().Fingerprint, Run().Fingerprint);
    }
}