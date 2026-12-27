using LibreHardwareMonitor.Hardware;
using Sd2MetricsTray;

internal static class SensorHistory
{
    // Exercise the actual 0.9.6 history buffer with deterministic values and no drivers.
    // The writable Sensor type is internal. Reflection is confined to this test.
    public static void Check()
    {
        var settings = new FakeSettings();
        var cpu = new FakeCpu(settings);
        var type = typeof(ISensor).Assembly.GetType("LibreHardwareMonitor.Hardware.Sensor", throwOnError: true)!;
        ISensor Make(string name, int index, SensorType kind) =>
            (ISensor)Activator.CreateInstance(type, name, index, kind, cpu, settings)!;
        Action<float?> Setter(ISensor sensor) =>
            type.GetProperty("Value")!.SetMethod!.CreateDelegate<Action<float?>>(sensor);

        var control = Make("Control", 0, SensorType.Temperature);
        var active = Make("CPU Package", 1, SensorType.Temperature);
        var unused = Make("Unused", 2, SensorType.Voltage);
        var added = Make("CPU Total", 3, SensorType.Load);
        cpu.Attach(active);
        cpu.Attach(unused);
        using var reader = new HardwareReader();
        reader.Register(cpu, cpu: true);
        cpu.Attach(added);

        var baseline = Setter(control);
        var temperature = Setter(active);
        var voltage = Setter(unused);
        var load = Setter(added);
        for (int i = 0; i < 172_800; i++)
        {
            float value = 30 + i % 48;
            baseline(value);
            temperature(value);
            voltage(value);
            load(value);
            Metrics data = default;
            reader.Read(ref data);
            if (data.cpu_usage != value || data.cpu_temp != value)
                throw new Exception("Current sensor values were lost");
        }
        if (control.Values.Count() != 43_200 || active.Values.Any() || unused.Values.Any() || added.Values.Any())
            throw new Exception("Sensor history regression");

        cpu.Detach(added);
        Metrics after = default;
        reader.Read(ref after);
        if (after.cpu_usage != 0) throw new Exception("Removed sensor is still active");
        Console.WriteLine("PASS 172,800 readings: 43,200 history entries in control, 0 in monitored sensors");
    }

    private sealed class FakeCpu(ISettings settings) : Hardware("Simulated CPU", new Identifier("test"), settings)
    {
        public override HardwareType HardwareType => HardwareType.Cpu;
        public override void Update() { }
        public void Attach(ISensor sensor) => ActivateSensor(sensor);
        public void Detach(ISensor sensor) => DeactivateSensor(sensor);
    }

    private sealed class FakeSettings : ISettings
    {
        public bool Contains(string name) => false;
        public string GetValue(string name, string fallback) => fallback;
        public void SetValue(string name, string value) { }
        public void Remove(string name) { }
    }
}
