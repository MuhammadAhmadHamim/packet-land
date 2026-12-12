using PacketLand.Server.Roles;

namespace PacketLand.Server.Sim;

public sealed class ClientNode : INodeHandler{
    private readonly ClientRole _client;
    private readonly TrafficGenerator _traffic;

    public ClientNode(ClientRole client, TrafficGenerator traffic){
        _client = client;
        _traffic = traffic;
    }

    public void Receive(SimPacket packet, World world){
        if (_traffic.Owns(packet.FlowId))
            _traffic.Receive(packet, world);
        else
            _client.Receive(packet, world);
    }
}