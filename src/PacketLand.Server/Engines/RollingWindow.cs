namespace PacketLand.Server.Engines;

public sealed class RollingWindow{
    private readonly int[] _counts;
    private readonly long[] _ticks;

    public RollingWindow(int windowTicks){
        _counts = new int[windowTicks];
        _ticks = new long[windowTicks];
        Array.Fill(_ticks, -1L);
    }

    public void Add(long tick, int amount = 1){
        var slot = (int)(tick % _counts.Length);
        if (_ticks[slot] != tick){
            _ticks[slot] = tick;
            _counts[slot] = 0;
        }
        _counts[slot] += amount;
    }

    public int Sum(long nowTick){
        var total = 0;
        for (var i = 0; i < _counts.Length; i++){
            var age = nowTick - _ticks[i];
            if (_ticks[i] >= 0 && age >= 0 && age < _counts.Length)
                total += _counts[i];
        }
        return total;
    }
}