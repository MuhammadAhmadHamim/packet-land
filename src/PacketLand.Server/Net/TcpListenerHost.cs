using System.Net;
using System.Net.Sockets;

namespace PacketLand.Server.Net;

public sealed class TcpListenerHost{
    private readonly TcpListener _listener;
    private readonly SessionManager _sessions;

    public TcpListenerHost(IPAddress address, int port, SessionManager sessions){
        _listener = new TcpListener(address, port);
        _sessions = sessions;
    }

    public int Port => ((IPEndPoint)_listener.LocalEndpoint).Port;

    public void Start() => _listener.Start();

    public async Task RunAsync(CancellationToken ct){
        try{
            while (!ct.IsCancellationRequested){
                var client = await _listener.AcceptTcpClientAsync(ct);
                client.NoDelay = true;
                _ = _sessions.CreateSession(client).RunAsync(_sessions, ct);
            }
        }
        catch (OperationCanceledException){
        }
        finally{
            _listener.Stop();
        }
    }
}