using System.Diagnostics;
using PacketLand.Core.Messages;
using PacketLand.Core.Model;
using PacketLand.Server.Net;
using PacketLand.Server.Sim;
using Xunit;

namespace PacketLand.Server.Tests;

public class GameLoopTests{
    private static GameConfig Fast => new(CountdownSeconds: 1, RoundSeconds: 30);

    [Fact]
    public void Loop_stays_waiting_until_all_roles_join(){
        var loop = new GameLoop(Fast, TopologyTests.LoadDefault(), new SessionManager(Fast));

        for (var i = 0; i < 50; i++) loop.Step();

        Assert.Equal(RoundPhase.Waiting, loop.Phase);
        Assert.Equal(50, loop.Tick);
    }

    [Fact]
    public async Task Clients_receive_snapshots_at_about_10hz_and_round_starts(){
        await using var server = new TestServer(Fast, runLoop: true);
        var clients = await server.JoinAllAsync();
        var client = clients[RoleType.Client];

        var count = 0;
        SnapshotMessage? last = null;
        var clock = Stopwatch.StartNew();
        while (clock.Elapsed < TimeSpan.FromSeconds(2)){
            var envelope = await client.ReceiveTypeAsync(MessageTypes.Snapshot);
            last = envelope.ReadPayload<SnapshotMessage>();
            count++;
        }

        Assert.InRange(count, 12, 30);
        Assert.Equal(RoundPhase.Running, last!.Round.Phase);
        Assert.NotNull(last.Client);
        Assert.Null(last.Router);
        Assert.Null(last.Firewall);
        Assert.Null(last.Dns);
        Assert.Null(last.Attacker);
    }

    [Fact]
    public async Task Intent_for_another_role_is_rejected(){
        await using var server = new TestServer(Fast, runLoop: true);
        var clients = await server.JoinAllAsync();
        var rule = new FirewallRuleDto(0, null, null, null, 443, false, FirewallAction.Deny, 0);

        await clients[RoleType.Client].SendIntentAsync(IntentActions.AddRule, new AddRuleIntent(rule));
        var error = await clients[RoleType.Client].ReceiveTypeAsync(MessageTypes.Error);

        Assert.Equal(ErrorCodes.NotYourAction, error.ReadPayload<ErrorMessage>().Code);
    }

    [Fact]
    public async Task Unknown_action_is_rejected(){
        await using var server = new TestServer(Fast, runLoop: true);
        var clients = await server.JoinAllAsync();

        await clients[RoleType.Router].SendIntentAsync("HACK_THE_PLANET");
        var error = await clients[RoleType.Router].ReceiveTypeAsync(MessageTypes.Error);

        Assert.Equal(ErrorCodes.UnknownAction, error.ReadPayload<ErrorMessage>().Code);
    }

    [Fact]
    public async Task Intent_before_round_is_running_is_rejected(){
        await using var server = new TestServer(new GameConfig(CountdownSeconds: 60), runLoop: true);
        var clients = await server.JoinAllAsync();

        await clients[RoleType.Firewall].SendIntentAsync(IntentActions.RemoveRule, new RemoveRuleIntent(1));
        var error = await clients[RoleType.Firewall].ReceiveTypeAsync(MessageTypes.Error);

        Assert.Equal(ErrorCodes.RoundNotRunning, error.ReadPayload<ErrorMessage>().Code);
    }

    [Fact]
    public async Task Router_taking_a_link_down_reroutes_R1_via_R3(){
        await using var server = new TestServer(Fast, runLoop: true);
        var clients = await server.JoinAllAsync();
        var router = clients[RoleType.Router];

        await router.ReceiveUntilAsync(e =>
            e.Type == MessageTypes.Snapshot
            && e.ReadPayload<SnapshotMessage>().Round.Phase == RoundPhase.Running);

        await router.SendIntentAsync(IntentActions.SetLinkState, new SetLinkStateIntent(LinkIds.L2, false));

        var envelope = await router.ReceiveUntilAsync(e =>
            e.Type == MessageTypes.Snapshot && WebRouteVia(e.ReadPayload<SnapshotMessage>(), NodeIds.R3));
        var snapshot = envelope.ReadPayload<SnapshotMessage>();

        Assert.False(snapshot.Links.Single(l => l.Id == LinkIds.L2).Up);
    }

    private static bool WebRouteVia(SnapshotMessage snapshot, string nextHop) =>
        snapshot.Router!.Routes.Any(r => r.Destination == "203.0.113.0/24" && r.NextHop == nextHop);
}