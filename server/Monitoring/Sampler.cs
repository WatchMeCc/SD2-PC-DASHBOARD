namespace Sd2MetricsTray;

internal sealed class Sampler(Settings settings, MetricsStore store) : IDisposable
{
    private Thread? _worker;

    public void Start()
    {
        var thread = new Thread(Sample) { IsBackground = true, Name = "SD2 硬件采集" };
        thread.Start();
        _worker = thread;
    }

    private void Sample()
    {
        var windows = new WindowsMetrics();
        var network = settings.EnableNetworkMetrics ? new NetworkReader() : null;
        HardwareReader? sensors = null;

        void Publish()
        {
            Metrics metrics = default;
            try { metrics = windows.Read(); }
            catch (Exception ex) { AppLog.Error("系统指标", ex); }

            try { sensors?.Read(ref metrics); }
            catch (Exception ex) { AppLog.Error("读取传感器", ex); }

            List<NetworkRate>? rates = null;
            try { rates = network?.Read(); }
            catch (Exception ex) { AppLog.Error("读取网卡", ex); }
            store.Publish(metrics, rates);
        }

        try
        {
            // Publish a baseline before the vendor drivers finish initializing.
            Publish();
            if (settings.EnableHardwareSensors)
            {
                try
                {
                    sensors = new HardwareReader();
                    sensors.Open();
                }
                catch (Exception ex)
                {
                    AppLog.Error("初始化硬件", ex);
                    Close(sensors);
                    sensors = null;
                }
            }

            do
            {
                Publish();
            } while (store.WaitForNext(settings));
        }
        catch (Exception ex)
        {
            AppLog.Error("采集循环", ex);
        }
        finally
        {
            Close(sensors);
        }
    }

    private static void Close(HardwareReader? reader)
    {
        try { reader?.Dispose(); }
        catch (Exception ex) { AppLog.Error("关闭硬件", ex); }
    }

    public void Dispose()
    {
        store.Stop();
        if (_worker is not null && !_worker.Join(TimeSpan.FromSeconds(5)))
            AppLog.Error("退出程序", new TimeoutException("硬件驱动在 5 秒内未返回。"));
    }
}
