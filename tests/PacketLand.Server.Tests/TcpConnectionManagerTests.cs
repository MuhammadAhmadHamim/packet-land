using PacketLand.Server.Tcp;
using Xunit;

namespace PacketLand.Server.Tests;

public class TcpConnectionManagerTests{
    [Fact]
    public void Syn_is_accepted_until_capacity_is_reached(){
        var tcp = new TcpConnectionManager(capacity: 3, timeoutTicks: 30);

        Assert.Equal(SynResult.Accepted, tcp.OnSyn(1, 0));
        Assert.Equal(SynResult.Accepted, tcp.OnSyn(2, 0));
        Assert.Equal(SynResult.Accepted, tcp.OnSyn(3, 0));
        Assert.Equal(SynResult.BacklogFull, tcp.OnSyn(4, 0));
        Assert.Equal(100.0, tcp.LoadPercent);
    }

    [Fact]
    public void Duplicate_syn_does_not_use_a_second_slot(){
        var tcp = new TcpConnectionManager(3, 30);

        tcp.OnSyn(1, 0);
        tcp.OnSyn(1, 5);

        Assert.Equal(1, tcp.HalfOpenCount);
    }

    [Fact]
    public void Request_completes_the_handshake_and_frees_the_slot(){
        var tcp = new TcpConnectionManager(3, 30);
        tcp.OnSyn(1, 0);

        Assert.True(tcp.OnRequest(1));
        Assert.Equal(0, tcp.HalfOpenCount);
        Assert.False(tcp.OnRequest(1));
    }

    [Fact]
    public void Half_open_entries_expire(){
        var tcp = new TcpConnectionManager(3, 30);
        tcp.OnSyn(1, 0);

        Assert.Equal(0, tcp.Expire(29));
        Assert.Equal(1, tcp.HalfOpenCount);
        Assert.Equal(1, tcp.Expire(30));
        Assert.Equal(0, tcp.HalfOpenCount);
    }

    [Fact]
    public void Expiry_makes_room_for_new_connections(){
        var tcp = new TcpConnectionManager(1, 30);
        tcp.OnSyn(1, 0);
        Assert.Equal(SynResult.BacklogFull, tcp.OnSyn(2, 10));

        tcp.Expire(30);

        Assert.Equal(SynResult.Accepted, tcp.OnSyn(2, 30));
    }
}