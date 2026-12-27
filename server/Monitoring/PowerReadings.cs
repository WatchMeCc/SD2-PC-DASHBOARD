namespace Sd2MetricsTray;

// 只选设备级功耗。GPU 核心、显存和各供电针脚不能与总功耗相加。
internal enum PowerSource { None, Fallback, Package }

internal struct PowerReadings
{
    private PowerSource _source;
    private double? _watts;
    public readonly double? Watts => _watts;

    internal static PowerSource Classify(bool cpu, string name)
    {
        bool Is(string label) => string.Equals(name, label, StringComparison.OrdinalIgnoreCase);
        if (cpu)
        {
            if (Is("Package") || Is("CPU Package") || Is("CPU Package Power")) return PowerSource.Package;
            if (Is("CPU PPT") || Is("CPU PPT (SMU)")) return PowerSource.Fallback;
        }
        else
        {
            if (Is("GPU Package") || Is("GPU Board Power") || Is("GPU Total Board Power"))
                return PowerSource.Package;
            if (Is("GPU PPT") || Is("GPU Power")) return PowerSource.Fallback;
        }
        return PowerSource.None;
    }

    public void Consider(PowerSource source, float value)
    {
        if (source == PowerSource.None || source < _source || !float.IsFinite(value) || value < 0 || value > 100000)
            return;
        double watts = (double)Math.Round((decimal)value, 1, MidpointRounding.AwayFromZero);
        if (_source == source && _watts >= watts) return;
        _source = source;
        _watts = watts;
    }
}
