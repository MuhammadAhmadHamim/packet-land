using System.Text.Json;
using PacketLand.Core.Messages;
using PacketLand.Core.Model;
using PacketLand.Core.Net;

namespace PacketLand.Server.Sim;

public sealed class SnapshotDumper{
    private static readonly JsonSerializerOptions Pretty = new(JsonOptions.Default) { WriteIndented = true };

    private readonly string _directory;

    public SnapshotDumper(string directory){
        _directory = directory;
        Directory.CreateDirectory(directory);
    }

    public void Write(long tick, RoleType role, SnapshotMessage snapshot){
        var path = Path.Combine(_directory, $"tick-{tick:D6}-{role}.json");
        File.WriteAllText(path, JsonSerializer.Serialize(snapshot, Pretty));
    }
}