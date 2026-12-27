using LibreHardwareMonitor.Hardware;

namespace Sd2MetricsTray;

internal sealed class HardwareReader : IDisposable
{
    // Windows supplies physical memory and network counters separately.
    private readonly Computer _computer = new() { IsCpuEnabled = true, IsGpuEnabled = true };
    private readonly List<Device> _devices = new();

    public void Open()
    {
        _computer.Open();
        foreach (var hw in _computer.Hardware)
            Register(hw, hw.HardwareType == HardwareType.Cpu);
    }

    internal void Register(IHardware hw, bool cpu)
    {
        _devices.Add(new Device(hw, cpu));
        foreach (var child in hw.SubHardware)
            Register(child, cpu);
    }

    public void Read(ref Metrics metrics)
    {
        ClockAverage clocks = default;
        PowerReadings cpuPower = default, gpuPower = default;
        foreach (var device in _devices)
        {
            try
            {
                device.Read(ref metrics, ref clocks, ref cpuPower, ref gpuPower);
            }
            catch (Exception ex)
            {
                AppLog.Error("更新硬件传感器", ex);
            }
        }
        metrics.cpu_freq_mhz = clocks.Average;
        metrics.cpu_power_w = cpuPower.Watts;
        metrics.gpu_power_w = gpuPower.Watts;
    }

    public void Dispose()
    {
        foreach (var device in _devices)
            device.Dispose();
        _devices.Clear();
        _computer.Close();
    }

    private struct ClockAverage
    {
        public double Reported, Total;
        public int Count;
        public readonly double Average => Reported > 0 ? Reported : Count > 0 ? Total / Count : 0;
    }

    private enum Channel { Ignore, CpuLoad, CpuTemp, CpuAverage, CpuCore, GpuLoad, GpuTemp, GpuCore, Vram, PackagePower, BackupPower }

    private sealed class Device : IDisposable
    {
        private readonly IHardware _hw;
        private readonly bool _cpu;
        private readonly List<(ISensor Sensor, Channel Channel)> _channels = new();

        public Device(IHardware hardware, bool cpu)
        {
            _hw = hardware;
            _cpu = cpu;
            foreach (var sensor in _hw.Sensors)
                Add(sensor);
            _hw.SensorAdded += Add;
            _hw.SensorRemoved += Remove;
        }

        private void Add(ISensor sensor)
        {
            // LHM 0.9.6 otherwise keeps up to a day of samples, even on unused sensors.
            sensor.ValuesTimeWindow = TimeSpan.Zero;
            var channel = Classify(sensor.SensorType, sensor.Name, _cpu);
            if (channel != Channel.Ignore)
                _channels.Add((sensor, channel));
        }

        private void Remove(ISensor sensor)
        {
            for (int i = _channels.Count - 1; i >= 0; i--)
                if (ReferenceEquals(_channels[i].Sensor, sensor)) _channels.RemoveAt(i);
        }

        private static Channel Classify(SensorType type, string name, bool cpu)
        {
            bool Has(string value) => name.Contains(value, StringComparison.OrdinalIgnoreCase);
            if (type == SensorType.Power)
                return PowerReadings.Classify(cpu, name) switch
                {
                    PowerSource.Package => Channel.PackagePower,
                    PowerSource.Fallback => Channel.BackupPower,
                    _ => Channel.Ignore
                };
            if (cpu)
            {
                return type switch
                {
                    SensorType.Load when Has("CPU Total") => Channel.CpuLoad,
                    SensorType.Temperature when Has("Tctl") || Has("Tdie") || Has("Package") || Has("Core")
                        => Channel.CpuTemp,
                    SensorType.Clock when Has("Cores (Average)") => Channel.CpuAverage,
                    SensorType.Clock when Has("Core #") && !Has("Effective") => Channel.CpuCore,
                    _ => Channel.Ignore
                };
            }
            return type switch
            {
                SensorType.Temperature when Has("Core") => Channel.GpuTemp,
                SensorType.Clock when Has("Core") => Channel.GpuCore,
                SensorType.Load when Has("Core") => Channel.GpuLoad,
                SensorType.SmallData when Has("Memory Used") && !Has("Shared") => Channel.Vram,
                _ => Channel.Ignore
            };
        }

        public void Read(ref Metrics m, ref ClockAverage clocks, ref PowerReadings cpuPower, ref PowerReadings gpuPower)
        {
            _hw.Update();
            foreach (var (sensor, channel) in _channels)
            {
                if (sensor.Value is not float v || !float.IsFinite(v) || v < 0) continue;
                switch (channel)
                {
                    case Channel.PackagePower:
                    case Channel.BackupPower:
                        var source = channel == Channel.PackagePower ? PowerSource.Package : PowerSource.Fallback;
                        if (_cpu) cpuPower.Consider(source, v);
                        else gpuPower.Consider(source, v);
                        break;
                    case Channel.CpuLoad: m.cpu_usage = Math.Min(100, v); break;
                    case Channel.CpuTemp: m.cpu_temp = Math.Max(m.cpu_temp, v); break;
                    case Channel.CpuAverage: clocks.Reported = v; break;
                    case Channel.CpuCore when v > 0: clocks.Total += v; clocks.Count++; break;
                    case Channel.GpuLoad: m.gpu_usage = Math.Max(m.gpu_usage, Math.Min(100, v)); break;
                    case Channel.GpuTemp: m.gpu_temp = Math.Max(m.gpu_temp, v); break;
                    case Channel.GpuCore: m.gpu_freq_mhz = Math.Max(m.gpu_freq_mhz, v); break;
                    case Channel.Vram: m.vram_used_gb = Math.Max(m.vram_used_gb, v / 1024.0); break;
                }
            }
        }

        public void Dispose()
        {
            _hw.SensorAdded -= Add;
            _hw.SensorRemoved -= Remove;
        }
    }
}
