using PacketLand.ClientCore;
using PacketLand.Core.Messages;
using Xunit;

public class MockConnectionTests {
    [Fact]
    public async Task Replays_fixture_in_order() {
        var conn = new MockConnection(FixtureLoader.LoadBundled("success-round/client.json"));
        await conn.ConnectAsync(default);

        var first = await conn.ReceiveAsync(default);
        Assert.Equal(MessageTypes.Welcome, first!.Type);

        var second = await conn.ReceiveAsync(default);
        Assert.Equal(MessageTypes.Snapshot, second!.Type);
    }

    [Fact]
    public void Every_fixture_parses() {
        var fixturesRoot = Path.Combine(AppContext.BaseDirectory, "fixtures");
        foreach (var path in Directory.EnumerateFiles(fixturesRoot, "*.json", SearchOption.AllDirectories)) {
            Assert.NotEmpty(FixtureLoader.Load(path));
        }
    }

    [Fact]
    public void Fixtures_use_string_enums_not_numbers() {
        var json = File.ReadAllText(Path.Combine(
            AppContext.BaseDirectory, "fixtures", "success-round", "client.json"));

        Assert.Contains("\"role\": \"Client\"", json);
        Assert.Contains("\"phase\": \"Running\"", json);
        Assert.DoesNotContain("\"role\": 0", json);
        Assert.DoesNotContain("\"phase\": 0", json);
    }
}