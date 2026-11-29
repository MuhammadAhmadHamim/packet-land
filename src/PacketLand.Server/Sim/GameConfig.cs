namespace PacketLand.Server.Sim;

public sealed record GameConfig(
    int TickMs = 100,
    int CountdownSeconds = 5,
    int RoundSeconds = 120,
    bool AutoStart = true,
    int Seed = 42){
    public int TicksPerSecond => 1000 / TickMs;
}