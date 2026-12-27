using System.Net;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;

namespace Sd2MetricsTray;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
internal sealed class Settings
{
    public string ListenAddress { get; set; } = "0.0.0.0";
    public int Port { get; set; } = 5487;
    public bool EnableHardwareSensors { get; set; } = true;
    public bool EnableNetworkMetrics { get; set; }
    public string DefaultInterface { get; set; } = "以太网";
    public int SampleIntervalMs { get; set; } = 1000;
    public int IdleIntervalMs { get; set; } = 5000;

    public static Settings Load() =>
        Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "settings.json")));

    internal static Settings Parse(string text)
    {
        try
        {
            var obj = JsonNode.Parse(text, documentOptions: new JsonDocumentOptions
                { AllowDuplicateProperties = false }) as JsonObject
                ?? throw new InvalidDataException("配置文件必须是一个 JSON 对象。");
            // 兼容旧版配置。只在内存中映射键名，不写回用户文件。
            void Rename(string key, string name)
            {
                if (!obj.Remove(key, out var value)) return;
                if (obj.ContainsKey(name)) throw new InvalidDataException($"重复配置了“{name}”。");
                obj[name] = value;
            }
            Rename("监听地址", nameof(ListenAddress));
            Rename("监听端口", nameof(Port));
            Rename("启用硬件传感器", nameof(EnableHardwareSensors));
            Rename("启用网卡采集", nameof(EnableNetworkMetrics));
            Rename("默认网卡", nameof(DefaultInterface));
            Rename("采样间隔毫秒", nameof(SampleIntervalMs));
            Rename("空闲采样间隔毫秒", nameof(IdleIntervalMs));
            var settings = obj.Deserialize(AppJson.Default.Settings)
                ?? throw new InvalidDataException("配置文件不能为空。");
            settings.Validate();
            return settings;
        }
        catch (JsonException ex)
        {
            throw new InvalidDataException("配置文件格式有误，请检查设置名称、数据类型、引号和逗号。", ex);
        }
    }

    public void Validate()
    {
        if (!IPAddress.TryParse(ListenAddress, out _))
            throw new InvalidDataException("请填写有效的监听地址。");
        if (Port is < 1 or > 65535)
            throw new InvalidDataException("监听端口的范围为 1 到 65535。");
        if (EnableNetworkMetrics && string.IsNullOrWhiteSpace(DefaultInterface))
            throw new InvalidDataException("启用网卡采集后，请填写默认网卡名称。");
        if (SampleIntervalMs is < 250 or > 60000 ||
            IdleIntervalMs < SampleIntervalMs || IdleIntervalMs > 60000)
            throw new InvalidDataException("采样间隔应在 250 至 60000 毫秒之间，空闲间隔不得小于正常间隔。");
    }
}

[JsonSerializable(typeof(Settings))]
[JsonSerializable(typeof(Metrics))]
internal partial class AppJson : JsonSerializerContext;
