using System.Text.Json;
using PacketLand.Core.Messages;
using PacketLand.Core.Model;
using PacketLand.Core.Net;
using PacketLand.Server.Engines;
using PacketLand.Server.Net;
using PacketLand.Server.Trace;

namespace PacketLand.Server.Sim;

public sealed record HeadlessResult(
    RoundOutcome Outcome,
    ScoreBreakdown Score,
    IReadOnlyList<string> Trace,
    string Fingerprint,
    IReadOnlyList<string> Errors,
    World World);

public static class HeadlessRunner{
    public static Scenario LoadScenario(string path) =>
        JsonSerializer.Deserialize<Scenario>(File.ReadAllText(path), JsonOptions.Default)
        ?? throw new InvalidDataException("Empty scenario file.");

    public static HeadlessResult Run(Scenario scenario, GameConfig config, Topology topology){
        var world = WorldBuilder.Build(config, topology, new Random(config.Seed));
        var sessions = Enum.GetValues<RoleType>().ToDictionary(r => r, r => new PlayerSession($"H-{r}"));
        var steps = scenario.Steps.OrderBy(s => s.Tick).ToList();
        var errors = new List<string>();
        var limit = Math.Min(scenario.MaxTicks, config.RoundSeconds * config.TicksPerSecond);
        var next = 0;
        long seq = 0;

        while (world.Tick < limit && world.Outcome is null){
            while (next < steps.Count && steps[next].Tick <= world.Tick){
                var step = steps[next++];
                var session = sessions[step.Role];
                var envelope = step.Payload is { } payload
                    ? Envelope.Create(MessageTypes.Intent, ++seq, payload, step.Action)
                    : Envelope.Empty(MessageTypes.Intent, ++seq, step.Action);

                world.Dispatch(session, step.Role, envelope, roundRunning: true);

                foreach (var reply in session.DrainOutbound().Where(e => e.Type == MessageTypes.Error)){
                    var error = reply.ReadPayload<ErrorMessage>();
                    errors.Add($"tick {world.Tick}: {step.Role} {step.Action} -> {error.Code}: {error.Text}");
                }
            }

            world.Step();
            world.DrainEvents();
            world.DrainAlerts();
        }

        if (world.Outcome is null)
            world.EndRound(false, "The round timed out before the request completed.");

        var outcome = world.Outcome!;
        var score = ScoringEngine.Compute(world);
        var trace = PacketTrace.Build(world, outcome, score);
        var fingerprint = EventLog.Sha256(
            $"{world.Log.Fingerprint()}|{outcome.Delivered}|{outcome.Reason}|{score.Defenders}|{score.Attacker}|{world.Tick}");

        return new HeadlessResult(outcome, score, trace, fingerprint, errors, world);
    }
}