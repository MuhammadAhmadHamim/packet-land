using System.Text.Json;
using PacketLand.Core.Messages;
using PacketLand.Core.Net;

namespace PacketLand.ClientCore;

public static class FixtureLoader {
    public static IReadOnlyList<Envelope> Load(string path) {
        var json = File.ReadAllText(path);
        var envelopes = JsonSerializer.Deserialize<Envelope[]>(json, JsonOptions.Default);
        return envelopes ?? throw new InvalidDataException($"Empty fixture: {path}");
    }

    public static IReadOnlyList<Envelope> LoadBundled(string relativePath) =>
        Load(Path.Combine(AppContext.BaseDirectory, "fixtures", relativePath));
}