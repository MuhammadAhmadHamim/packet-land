using PacketLand.Core.Model;

namespace PacketLand.Server.Dns;

public sealed record DnsCacheRow(string Domain, string Ip, int TtlSeconds, bool Poisoned);

public sealed class DnsResolver{
    public const int CacheTtlSeconds = 30;
    public const int PoisonChanceValidationOff = 70;
    public const int PoisonChanceValidationOn = 10;

    private sealed record Entry(string Ip, long ExpiresTick, bool Poisoned);

    private readonly Dictionary<string, string> _zone = new(StringComparer.OrdinalIgnoreCase){
        [Addresses.Domain] = Addresses.WebIp,
    };

    private readonly Dictionary<string, Entry> _cache = new(StringComparer.OrdinalIgnoreCase);
    private readonly int _ticksPerSecond;

    public DnsResolver(int ticksPerSecond) => _ticksPerSecond = ticksPerSecond;

    public bool ValidationEnabled { get; set; }
    public int QueriesServed { get; private set; }

    public string? Resolve(string domain, long nowTick){
        QueriesServed++;

        if (_cache.TryGetValue(domain, out var cached)){
            if (cached.ExpiresTick > nowTick) return cached.Ip;
            _cache.Remove(domain);
        }

        if (!_zone.TryGetValue(domain, out var ip)) return null;

        _cache[domain] = new Entry(ip, nowTick + CacheTtlSeconds * _ticksPerSecond, false);
        return ip;
    }

    public void Flush() => _cache.Clear();

    public bool TryPoison(string domain, string fakeIp, Random rng, long nowTick){
        var chance = ValidationEnabled ? PoisonChanceValidationOn : PoisonChanceValidationOff;
        if (rng.Next(100) >= chance) return false;

        ForcePoison(domain, fakeIp, nowTick);
        return true;
    }

    public void ForcePoison(string domain, string fakeIp, long nowTick) =>
        _cache[domain] = new Entry(fakeIp, nowTick + CacheTtlSeconds * _ticksPerSecond, true);

    public IReadOnlyList<DnsCacheRow> CacheRows(long nowTick) =>
        _cache.Where(kv => kv.Value.ExpiresTick > nowTick)
              .OrderBy(kv => kv.Key, StringComparer.Ordinal)
              .Select(kv => new DnsCacheRow(
                  kv.Key,
                  kv.Value.Ip,
                  (int)((kv.Value.ExpiresTick - nowTick + _ticksPerSecond - 1) / _ticksPerSecond),
                  kv.Value.Poisoned))
              .ToList();
}