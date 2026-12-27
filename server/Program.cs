using System.Diagnostics;
using System.Globalization;
using Microsoft.Extensions.Hosting;

namespace Sd2MetricsTray;

internal static class Program
{
    private const string Title = "SD2 硬件监控";

    [STAThread]
    private static void Main()
    {
        CultureInfo.DefaultThreadCurrentCulture = CultureInfo.GetCultureInfo("zh-CN");
        CultureInfo.DefaultThreadCurrentUICulture = CultureInfo.GetCultureInfo("zh-CN");
        ApplicationConfiguration.Initialize();
        try
        {
            bool restart;
            using (var instance = new Mutex(true, @"Local\Sd2MetricsTray", out bool first))
            {
                if (!first)
                {
                    MessageBox.Show("程序已在运行，请查看任务栏通知区域。", Title,
                        MessageBoxButtons.OK, MessageBoxIcon.Information);
                    return;
                }

                try { restart = Run(Settings.Load()); }
                finally { instance.ReleaseMutex(); }
            }

            // The old listener, sensors and single-instance handle have all been released.
            if (restart)
            {
                var exe = Environment.ProcessPath ?? throw new InvalidOperationException("找不到程序路径。");
                using var next = Process.Start(new ProcessStartInfo(exe)
                {
                    UseShellExecute = false,
                    WorkingDirectory = AppContext.BaseDirectory
                });
            }
        }
        catch (Exception ex)
        {
            AppLog.Error("启动程序", ex);
            var message = ex switch
            {
                InvalidDataException => ex.Message,
                FileNotFoundException => "找不到配置文件，请将 settings.json 和程序放在同一个文件夹。",
                UnauthorizedAccessException => "没有权限读取程序文件，请检查文件夹权限。",
                _ => "程序启动失败，请检查监听地址和端口是否可用。"
            };
            MessageBox.Show($"{message}\n\n请检查 settings.json 和端口占用情况。" +
                $"\n如果旧版服务仍在运行，请先停止它。\n\n日志位置：{AppLog.FilePath}",
                Title, MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    private static bool Run(Settings settings)
    {
        var store = new MetricsStore();
        var server = MetricsServer.Create(settings, store);
        bool started = false;
        try
        {
            server.StartAsync().GetAwaiter().GetResult();
            started = true;
            using var sampler = new Sampler(settings, store);
            using var tray = new TrayContext(settings.Port);
            sampler.Start();
            Application.Run(tray);
            return tray.RestartRequested;
        }
        finally
        {
            // Do not run asynchronous host shutdown on the stopped WinForms message loop.
            Task.Run(async () =>
            {
                try
                {
                    if (started) await server.StopAsync(TimeSpan.FromSeconds(3));
                }
                finally { await server.DisposeAsync(); }
            }).GetAwaiter().GetResult();
        }
    }
}
