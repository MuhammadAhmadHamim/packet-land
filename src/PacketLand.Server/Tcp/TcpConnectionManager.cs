namespace PacketLand.Server.Tcp;

public enum SynResult { Accepted, BacklogFull }

public sealed class TcpConnectionManager{
    private readonly Dictionary<long, long> _halfOpen = new();
    private readonly int _capacity;
    private readonly int _timeoutTicks;

    public TcpConnectionManager(int capacity, int timeoutTicks){
        _capacity = capacity;
        _timeoutTicks = timeoutTicks;
    }

    public int Capacity => _capacity;
    public int HalfOpenCount => _halfOpen.Count;
    public double LoadPercent => 100.0 * _halfOpen.Count / _capacity;

    public SynResult OnSyn(long flowId, long nowTick){
        if (_halfOpen.ContainsKey(flowId)){
            _halfOpen[flowId] = nowTick + _timeoutTicks;
            return SynResult.Accepted;
        }

        if (_halfOpen.Count >= _capacity)
            return SynResult.BacklogFull;

        _halfOpen[flowId] = nowTick + _timeoutTicks;
        return SynResult.Accepted;
    }

    public bool OnRequest(long flowId) => _halfOpen.Remove(flowId);

    public int Expire(long nowTick){
        var expired = _halfOpen.Where(kv => kv.Value <= nowTick).Select(kv => kv.Key).ToList();
        foreach (var flowId in expired)
            _halfOpen.Remove(flowId);
        return expired.Count;
    }
}