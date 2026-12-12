using PacketLand.AttackerCli;
using PacketLand.Core.Messages;
using Xunit;

public class CommandParserTests {
    [Theory]
    [InlineData("help",   CommandKind.Help)]
    [InlineData("status", CommandKind.Status)]
    [InlineData("quit",   CommandKind.Quit)]
    [InlineData("exit",   CommandKind.Quit)]
    public void Simple_commands_parse(string input, CommandKind expected) {
        var r = CommandParser.Parse(input);
        Assert.Equal(expected, r.Kind);
        Assert.Null(r.Intent);
    }

    [Fact]
    public void Syn_flood_without_spoof() {
        var r = CommandParser.Parse("syn-flood --rate 80");
        Assert.Equal(CommandKind.Intent, r.Kind);
        Assert.Equal(IntentActions.SynFlood, r.Intent!.Action);
        var payload = r.Intent.ReadPayload<SynFloodIntent>();
        Assert.Equal(80, payload.Rate);
        Assert.False(payload.Spoof);
    }

    [Fact]
    public void Syn_flood_with_spoof() {
        var r = CommandParser.Parse("syn-flood --rate 120 --spoof");
        var payload = r.Intent!.ReadPayload<SynFloodIntent>();
        Assert.Equal(120, payload.Rate);
        Assert.True(payload.Spoof);
    }

    [Theory]
    [InlineData("syn-flood")]                    // missing --rate
    [InlineData("syn-flood --rate")]             // --rate with no value
    [InlineData("syn-flood --rate abc")]         // --rate not a number
    [InlineData("syn-flood --rate 80 --bogus")]  // unknown flag
    public void Syn_flood_rejects_bad_input(string input) {
        var r = CommandParser.Parse(input);
        Assert.Equal(CommandKind.Invalid, r.Kind);
        Assert.NotNull(r.Error);
    }

    [Fact]
    public void Poison_dns_parses_domain_and_ip() {
        var r = CommandParser.Parse("poison-dns example.com 192.0.2.66");
        var payload = r.Intent!.ReadPayload<PoisonDnsIntent>();
        Assert.Equal("example.com", payload.Domain);
        Assert.Equal("192.0.2.66", payload.FakeIp);
    }

    [Fact]
    public void Poison_dns_rejects_wrong_arg_count() {
        var r = CommandParser.Parse("poison-dns example.com");
        Assert.Equal(CommandKind.Invalid, r.Kind);
    }

    [Fact]
    public void Degrade_parses_link_id() {
        var r = CommandParser.Parse("degrade L2");
        var payload = r.Intent!.ReadPayload<DegradeLinkIntent>();
        Assert.Equal("L2", payload.LinkId);
    }

    [Fact]
    public void Degrade_also_accepts_long_name() {
        var r = CommandParser.Parse("degrade-link L4");
        Assert.Equal(IntentActions.DegradeLink, r.Intent!.Action);
    }

    [Fact]
    public void Degrade_rejects_missing_link() {
        var r = CommandParser.Parse("degrade");
        Assert.Equal(CommandKind.Invalid, r.Kind);
    }

    [Fact]
    public void Unknown_command_is_invalid() {
        var r = CommandParser.Parse("hack-the-planet");
        Assert.Equal(CommandKind.Invalid, r.Kind);
        Assert.Contains("hack-the-planet", r.Error);
    }

    [Fact]
    public void Empty_input_is_invalid() {
        var r = CommandParser.Parse("   ");
        Assert.Equal(CommandKind.Invalid, r.Kind);
    }
}