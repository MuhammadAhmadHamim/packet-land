using PacketLand.Server.Engines;
using Xunit;

namespace PacketLand.Server.Tests;

public class FirewallPartsTests{
    [Fact]
    public void Token_bucket_allows_a_burst_then_refills(){
        var buckets = new TokenBucketSet(ticksPerSecond: 10);

        for (var i = 0; i < 10; i++)
            Assert.True(buckets.TryConsume(1, nowTick: 0, limitPerSecond: 10));
        Assert.False(buckets.TryConsume(1, 0, 10));

        for (var i = 0; i < 10; i++)
            Assert.True(buckets.TryConsume(1, nowTick: 10, limitPerSecond: 10));
        Assert.False(buckets.TryConsume(1, 10, 10));
    }

    [Fact]
    public void Token_bucket_refills_proportionally(){
        var buckets = new TokenBucketSet(10);
        for (var i = 0; i < 10; i++) buckets.TryConsume(1, 0, 10);

        Assert.True(buckets.TryConsume(1, nowTick: 1, limitPerSecond: 10));
        Assert.False(buckets.TryConsume(1, 1, 10));
    }

    [Fact]
    public void Rolling_window_forgets_old_events(){
        var window = new RollingWindow(10);
        window.Add(0);
        window.Add(0);
        window.Add(0);

        Assert.Equal(3, window.Sum(0));
        Assert.Equal(3, window.Sum(9));
        Assert.Equal(0, window.Sum(10));
    }
}