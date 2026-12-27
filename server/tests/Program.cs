using System.Net;
using System.Text.Json;
using Microsoft.Extensions.Hosting;
using Sd2MetricsTray;

static void Check(bool ok, string message)
{
    if (!ok) throw new InvalidOperationException(message);
}

static Metrics Parse(byte[] json)
{
    using var doc = JsonDocument.Parse(json);
    var root = doc.RootElement;
    string[] names = ["cpu_usage", "cpu_freq_mhz", "cpu_temp", "gpu_usage", "gpu_freq_mhz",
        "gpu_temp", "mem_used_gb", "vram_used_gb", "net_up_Bps", "net_down_Bps"];
    Check(root.EnumerateObject().Count() == names.Length + 2 &&
        new[] { "cpu_power_w", "gpu_power_w" }.All(n =>
            root.GetProperty(n).ValueKind is JsonValueKind.Null or JsonValueKind.Number) &&
        names.All(n => root.GetProperty(n).ValueKind == JsonValueKind.Number), "JSON contract");
    return JsonSerializer.Deserialize(json, AppJson.Default.Metrics);
}

var defaults = Settings.Load();
string[] expectedKeys = ["ListenAddress", "Port", "EnableHardwareSensors", "EnableNetworkMetrics",
    "DefaultInterface", "SampleIntervalMs", "IdleIntervalMs"];
var template = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "settings.json"));
using var config = JsonDocument.Parse(template);
Check(config.RootElement.EnumerateObject().Select(p => p.Name).Order().SequenceEqual(expectedKeys.Order()),
    "English configuration keys");
Check(defaults.Port == 5487 && defaults.ListenAddress == "0.0.0.0" && defaults.EnableHardwareSensors &&
    defaults.SampleIntervalMs == 1000 && defaults.IdleIntervalMs == 5000, "默认配置");
Check(Settings.Parse("""{"监听端口":6010,"启用硬件传感器":false}""").Port == 6010, "兼容中文配置");
Check(!defaults.EnableNetworkMetrics && defaults.DefaultInterface == "以太网", "默认关闭网卡采集");
Check(Settings.Parse("""{"启用网卡采集":true,"默认网卡":"本地连接"}""").EnableNetworkMetrics, "启用网卡");
Check(Settings.Parse("""{"Port":6000,"DefaultInterface":"Ethernet"}""").Port == 6000, "英文配置");
Settings.Parse("""{"启用网卡采集":false,"默认网卡":""}""");
foreach (var invalid in new[] { """{"Port":0}""", """{"Port":65536}""", """{"Port":1,"Port":2}""",
    """{"SampleIntervalMs":2000,"IdleIntervalMs":1000}""", """{"启用网卡采集":true,"默认网卡":""}""", """{"监听端口":1,"Port":2}""",
    """{"未知设置":true}""", """{"监听端口":1,"监听端口":2}""" })
{
    try { Settings.Parse(invalid); throw new Exception("错误配置未拒绝"); }
    catch (InvalidDataException) { }
}
PowerReadings power = default;
Check(power.Watts is null, "未采集不能显示为零");
power.Consider(PowerSource.Package, float.NaN);
power.Consider(PowerSource.Package, -1);
power.Consider(PowerReadings.Classify(true,"Core #1 (SMU)"), 90);
power.Consider(PowerReadings.Classify(false,"12VHPWR Connector"), 500);
Check(power.Watts is null, "异常值与分项功耗应忽略");
power.Consider(PowerReadings.Classify(false,"GPU PPT"), 201.15f);
Check(power.Watts == 201.2, "功耗四舍五入");
power.Consider(PowerReadings.Classify(false,"GPU Package"), 172.56f);
power.Consider(PowerReadings.Classify(false,"GPU Power"), 300);
Check(power.Watts == 172.6, "优先整卡功耗，避免叠加");
power = default;
power.Consider(PowerReadings.Classify(true,"Package"), 0);
Check(power.Watts == 0, "有效的零功耗");
power.Consider(PowerReadings.Classify(true,"CPU Package"), 68.35f);
Check(power.Watts == 68.4, "处理器总功耗");
Console.WriteLine("PASS 英文配置和旧版中文配置、网卡开关、功耗选择、无效值及舍入");
if (OperatingSystem.IsWindows())
    SensorHistory.Check();
else
    Console.WriteLine("SKIP Windows-only sensor library test");
try
{
    new Settings { SampleIntervalMs = 0 }.Validate();
    throw new Exception("Invalid settings accepted");
}
catch (InvalidDataException) { }

var prior = new Counters(100, 200, 1000);
Check(new Counters(300, 600, 1500).Since("n", prior) == new NetworkRate("n", 400, 800), "byte rates");
Check(new Counters(0, 0, 1500).Since("n", prior) == new NetworkRate("n", 0, 0), "counter reset");
Check(prior.Since("n", prior) == new NetworkRate("n", 0, 0), "zero interval");

var store = new MetricsStore();
var sample = new Metrics { cpu_usage = 17, gpu_temp = 45.5, mem_used_gb = 9.125, cpu_power_w = 68.4, gpu_power_w = 172.6 };
store.Publish(sample, [new("Ethernet", 1, 2), new("以太网 2", 3, 4)]);
byte[] first = store.Read("Ethernet");
Check(ReferenceEquals(first, store.Read("ETHERNET")), "case-insensitive cache");
byte[] missing = store.Read("unknown");
for (int i = 0; i < 10000; i++)
    Check(ReferenceEquals(missing, store.Read("invalid-" + i)), "unbounded cache");
Check(Parse(missing).net_up_Bps == 0, "unknown adapter");
Console.WriteLine("PASS settings, counter deltas, cache reuse and unknown interfaces");

// Only use a dynamically allocated loopback port, never a production listener.
var settings = new Settings { ListenAddress = "127.0.0.1", Port = 0, EnableNetworkMetrics = true,
    DefaultInterface = "Ethernet" };
await using (var quiet = MetricsServer.Create(new Settings { ListenAddress = "127.0.0.1", Port = 0 }, store))
{
    await quiet.StartAsync();
    using var http = new HttpClient(new SocketsHttpHandler { UseProxy = false }) { BaseAddress = new Uri(quiet.Urls.Single()) };
    var noNet = Parse(await http.GetByteArrayAsync("/metrics?iface=Ethernet"));
    Check(noNet.net_up_Bps == 0 && noNet.net_down_Bps == 0 &&
        noNet.cpu_power_w == 68.4 && noNet.gpu_power_w == 172.6, "关闭网卡仍应返回功耗且忽略 iface");
    if (args is ["--export", var path])
    {
        store.Publish(new Metrics
        {
            cpu_temp = 40.25, gpu_temp = 39.54, cpu_freq_mhz = 5480, gpu_freq_mhz = 1912,
            cpu_power_w = 68.4, gpu_power_w = 172.6, cpu_usage = 10.6, gpu_usage = 52,
            mem_used_gb = 8.4, vram_used_gb = 2
        }, null);
        File.WriteAllBytes(path, await http.GetByteArrayAsync("/metrics"));
        store.Publish(sample, [new("Ethernet", 1, 2), new("以太网 2", 3, 4)]);
    }
    await quiet.StopAsync();
}
int port;
await using (var server = MetricsServer.Create(settings, store))
{
    await server.StartAsync();
    var uri = new Uri(server.Urls.Single());
    port = uri.Port;
    using var client = new HttpClient(new SocketsHttpHandler { UseProxy = false, MaxConnectionsPerServer = 8 })
    {
        BaseAddress = uri, Timeout = TimeSpan.FromSeconds(10)
    };
    var response = await client.GetAsync("/metrics");
    Check(response.IsSuccessStatusCode && response.Content.Headers.ContentType?.MediaType == "application/json",
        "HTTP response");
    var data = Parse(await response.Content.ReadAsByteArrayAsync());
    Check(data.cpu_usage == 17 && data.gpu_temp == 45.5 && data.mem_used_gb == 9.125
        && data.net_up_Bps == 1 && data.net_down_Bps == 2, "default metrics");
    var named = Parse(await client.GetByteArrayAsync("/metrics?iface=" + Uri.EscapeDataString("以太网 2")));
    Check(named.net_up_Bps == 3 && named.net_down_Bps == 4, "named interface");
    Check((await client.GetAsync("/unrelated")).StatusCode == HttpStatusCode.NotFound, "404");
    Check((await client.PostAsync("/metrics", null)).StatusCode == HttpStatusCode.MethodNotAllowed, "405");
    Console.WriteLine("PASS GET /metrics, twelve fields including power, Unicode iface, 404 and 405");

    store.Publish(new Metrics { cpu_usage = 1 }, [new("Ethernet", 1, 1)]);
    var writer = Task.Run(async () =>
    {
        for (int i = 0; i < 200; i++)
        {
            var value = i % 99 + 1;
            store.Publish(new Metrics { cpu_usage = value }, [new("Ethernet", value, value)]);
            await Task.Delay(1);
        }
    });
    var readers = Enumerable.Range(0, 8).Select(async _ =>
    {
        for (int i = 0; i < 200; i++)
        {
            var m = Parse(await client.GetByteArrayAsync("/metrics"));
            Check(m.cpu_usage == m.net_up_Bps && m.net_up_Bps == m.net_down_Bps, "torn snapshot");
        }
    });
    await Task.WhenAll(readers.Append(writer));
    Check(Parse(first).cpu_usage == 17, "in-flight buffer was overwritten");
    store.Publish(sample, []);
    Check(Parse(store.Read("Ethernet")).net_down_Bps == 0, "removed adapter");
    Console.WriteLine("PASS 1,600 concurrent HTTP reads, consistent snapshots and adapter removal");
    await server.StopAsync(TimeSpan.FromSeconds(3));
}
await using (var restarted = MetricsServer.Create(new Settings { ListenAddress = "127.0.0.1", Port = port }, store))
{
    await restarted.StartAsync();
    await restarted.StopAsync(TimeSpan.FromSeconds(3));
}
var wait = Task.Run(() => store.WaitForNext(new Settings { SampleIntervalMs = 60000, IdleIntervalMs = 60000 }));
store.Stop();
Check(!await wait.WaitAsync(TimeSpan.FromSeconds(2)), "sampler stop");
Console.WriteLine("PASS port reuse and stop signal");
