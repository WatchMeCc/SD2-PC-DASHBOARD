namespace Sd2MetricsTray;

internal sealed class TrayContext : ApplicationContext
{
    private readonly ContextMenuStrip _menu = new() { ShowImageMargin = false };
    private readonly NotifyIcon _tray;
    private readonly Icon _icon;
    private bool _closing;
    public bool RestartRequested { get; private set; }

    public TrayContext(int port)
    {
        using var stream = typeof(TrayContext).Assembly.GetManifestResourceStream("tray.ico")
            ?? throw new InvalidOperationException("缺少托盘图标。");
        _icon = new Icon(stream, SystemInformation.SmallIconSize);
        _menu.Items.Add("重启", null, (_, _) => Finish(restart: true));
        _menu.Items.Add("关闭", null, (_, _) => Finish(restart: false));
        _tray = new NotifyIcon
        {
            Icon = _icon,
            Text = $"SD2 硬件监控 · 端口 {port}",
            ContextMenuStrip = _menu,
            Visible = true
        };
    }

    private void Finish(bool restart)
    {
        if (_closing) return;
        _closing = true;
        RestartRequested = restart;
        _tray.Visible = false;
        ExitThread();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _tray.Dispose();
            _menu.Dispose();
            _icon.Dispose();
        }
        base.Dispose(disposing);
    }
}
