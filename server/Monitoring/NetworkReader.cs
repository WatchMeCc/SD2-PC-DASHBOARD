using System.Net.NetworkInformation;

namespace Sd2MetricsTray;

internal readonly record struct Counters(long Sent, long Received, long AtMs)
{
    public NetworkRate Since(string name, Counters previous)
    {
        long dt = AtMs - previous.AtMs;
        if (dt <= 0 || Sent < previous.Sent || Received < previous.Received)
            return new(name, 0, 0);
        return new(name, (Sent - previous.Sent) * 1000.0 / dt, (Received - previous.Received) * 1000.0 / dt);
    }
}

internal sealed class NetworkReader
{
    private readonly List<NetworkRate> _rates = new();
    private readonly Dictionary<string, Counters> _previous = new(StringComparer.OrdinalIgnoreCase);
    private NetworkInterface[] _adapters = [];
    private long _refreshAt;

    public List<NetworkRate> Read()
    {
        _rates.Clear();
        long now = Environment.TickCount64;
        if (now >= _refreshAt)
        {
            _refreshAt = now + 15_000;
            try
            {
                _adapters = NetworkInterface.GetAllNetworkInterfaces()
                    .Where(n => n.OperationalStatus == OperationalStatus.Up).ToArray();
                var live = _adapters.Select(n => n.Id).ToHashSet(StringComparer.OrdinalIgnoreCase);
                foreach (var id in _previous.Keys)
                    if (!live.Contains(id)) _previous.Remove(id);
            }
            catch (NetworkInformationException ex)
            {
                AppLog.Error("枚举网卡", ex);
            }
        }

        foreach (var nic in _adapters)
        {
            try
            {
                var statistics = nic.GetIPStatistics();
                var counters = new Counters(statistics.BytesSent, statistics.BytesReceived, now);
                if (_previous.TryGetValue(nic.Id, out var previous))
                    _rates.Add(counters.Since(nic.Name, previous));
                _previous[nic.Id] = counters;
            }
            catch (NetworkInformationException ex)
            {
                _previous.Remove(nic.Id);
                AppLog.Error("网卡统计", ex);
            }
        }
        return _rates;
    }
}
