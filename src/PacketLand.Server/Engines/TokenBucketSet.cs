namespace PacketLand.Server.Engines;

public sealed class TokenBucketSet{
    private sealed class Bucket{
        public double Tokens;
        public long LastTick;
    }

    private readonly Dictionary<int, Bucket> _buckets = new();
    private readonly int _ticksPerSecond;

    public TokenBucketSet(int ticksPerSecond) => _ticksPerSecond = ticksPerSecond;

    public bool TryConsume(int ruleId, long nowTick, int limitPerSecond){
        if (!_buckets.TryGetValue(ruleId, out var bucket)){
            bucket = new Bucket { Tokens = limitPerSecond, LastTick = nowTick };
            _buckets[ruleId] = bucket;
        }

        var refill = (nowTick - bucket.LastTick) * (double)limitPerSecond / _ticksPerSecond;
        bucket.Tokens = Math.Min(limitPerSecond, bucket.Tokens + refill);
        bucket.LastTick = nowTick;

        if (bucket.Tokens < 1) return false;

        bucket.Tokens -= 1;
        return true;
    }

    public void Remove(int ruleId) => _buckets.Remove(ruleId);
}