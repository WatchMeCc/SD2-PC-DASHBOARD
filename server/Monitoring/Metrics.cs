using System.Text.Json;

namespace Sd2MetricsTray;

// Keep the original field names and units, including the capital B in Bps.
internal struct Metrics
{
    public double cpu_usage { get; set; }
    public double cpu_freq_mhz { get; set; }
    public double cpu_temp { get; set; }
    public double gpu_usage { get; set; }
    public double gpu_freq_mhz { get; set; }
    public double gpu_temp { get; set; }
    public double? cpu_power_w { get; set; }
    public double? gpu_power_w { get; set; }
    public double mem_used_gb { get; set; }
    public double vram_used_gb { get; set; }
    public double net_up_Bps { get; set; }
    public double net_down_Bps { get; set; }
}

internal readonly record struct NetworkRate(string Name, double Up, double Down);

internal sealed class MetricsStore
{
    private readonly object _gate = new();
    private Dictionary<string, (NetworkRate Rate, byte[]? Json)>? _adapters;
    private Metrics _current;
    private byte[]? _withoutAdapter;
    private long _lastRead = Environment.TickCount64;
    private bool _stopping;

    public void Publish(Metrics metrics, List<NetworkRate>? rates)
    {
        lock (_gate)
        {
            _current = metrics;
            _withoutAdapter = null;
            _adapters?.Clear();
            if (rates is not { Count: > 0 }) return;
            _adapters ??= new(StringComparer.OrdinalIgnoreCase);
            foreach (var rate in rates)
                _adapters[rate.Name] = (rate, null);
        }
    }

    public byte[] Read(string? name)
    {
        lock (_gate)
        {
            long now = Environment.TickCount64;
            if (now - _lastRead >= 30_000)
                Monitor.Pulse(_gate); // Wake the sampler when a client returns.
            _lastRead = now;

            // Never insert keys supplied by clients. Unknown names share one reply.
            if (name is null || _adapters is null || !_adapters.TryGetValue(name, out var entry))
                return _withoutAdapter ??= JsonSerializer.SerializeToUtf8Bytes(_current, AppJson.Default.Metrics);

            if (entry.Json is null)
            {
                var data = _current;
                data.net_up_Bps = entry.Rate.Up;
                data.net_down_Bps = entry.Rate.Down;
                entry.Json = JsonSerializer.SerializeToUtf8Bytes(data, AppJson.Default.Metrics);
                _adapters[entry.Rate.Name] = entry;
            }
            return entry.Json;
        }
    }

    public bool WaitForNext(Settings settings)
    {
        lock (_gate)
        {
            if (!_stopping)
            {
                var idle = Environment.TickCount64 - _lastRead >= 30_000;
                Monitor.Wait(_gate, idle ? settings.IdleIntervalMs : settings.SampleIntervalMs);
            }
            return !_stopping;
        }
    }

    public void Stop()
    {
        lock (_gate)
        {
            _stopping = true;
            Monitor.PulseAll(_gate);
        }
    }
}
