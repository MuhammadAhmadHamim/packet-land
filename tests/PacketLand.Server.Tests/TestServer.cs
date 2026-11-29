using System.Net;
using PacketLand.Core.Messages;
using PacketLand.Core.Model;
using PacketLand.Server.Net;
using PacketLand.Server.Sim;
using Xunit;

namespace PacketLand.Server.Tests;

public sealed class TestServer : IAsyncDisposable{
    private readonly CancellationTokenSource _cts = new();
    private readonly List<HarnessClient> _clients = new();
    private readonly Task _hostTask;
    private readonly Task _loopTask = Task.CompletedTask;

    public TestServer(GameConfig? config = null, bool runLoop = false){
        config ??= new GameConfig();
        Sessions = new SessionManager(config);
        Host = new TcpListenerHost(IPAddress.Loopback, 0, Sessions);
        Host.Start();
        _hostTask = Host.RunAsync(_cts.Token);

        if (runLoop){
            Loop = new GameLoop(config, TopologyTests.LoadDefault(), Sessions);
            _loopTask = Loop.RunAsync(_cts.Token);
        }
    }

    public SessionManager Sessions { get; }
    public TcpListenerHost Host { get; }
    public GameLoop? Loop { get; }
    public int Port => Host.Port;

    public async Task<HarnessClient> ConnectAsync(){
        var client = await HarnessClient.ConnectAsync(Port);
        _clients.Add(client);
        return client;
    }

    public async Task<Dictionary<RoleType, HarnessClient>> JoinAllAsync(){
        var joined = new Dictionary<RoleType, HarnessClient>();
        foreach (var role in Enum.GetValues<RoleType>()){
            var client = await ConnectAsync();
            var reply = await client.JoinAsync(role.ToString(), role);
            Assert.Equal(MessageTypes.Welcome, reply.Type);
            joined[role] = client;
        }
        return joined;
    }

    public async ValueTask DisposeAsync(){
        foreach (var client in _clients) await client.DisposeAsync();
        _cts.Cancel();
        await Task.WhenAll(_hostTask, _loopTask);
        _cts.Dispose();
    }
}