using PacketLand.Core.Model;
using PacketLand.Server.Roles;

namespace PacketLand.Server.Sim;

public static class WorldBuilder{
    public static World Build(GameConfig config, Topology topology, Random rng){
        var world = new World(config, topology, rng);

        var client = new ClientRole();
        world.AddRole(client);
        world.AddNode(NodeIds.Client, client);

        var dns = new DnsServerRole(config.TicksPerSecond);
        world.AddRole(dns);
        world.AddNode(NodeIds.Dns, dns);

        var firewall = new FirewallRole(config.TicksPerSecond);
        world.AddRole(firewall);
        world.AddNode(NodeIds.Firewall, firewall);

        world.AddRole(new RouterRole());

        world.AddNode(NodeIds.Web, new SimServer(config));
        world.AddNode(NodeIds.Attacker, new AttackerNode());

        return world;
    }
}