using System.Text.Json;
using PacketLand.Core.Model;

namespace PacketLand.Server.Sim;

public sealed record ScenarioStep(long Tick, RoleType Role, string Action, JsonElement? Payload = null);

public sealed record Scenario(int MaxTicks, List<ScenarioStep> Steps);