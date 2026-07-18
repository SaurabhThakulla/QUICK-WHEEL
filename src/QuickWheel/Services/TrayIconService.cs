using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Windows;
using System.Windows.Media.Imaging;
using System.Windows.Forms;

namespace QuickWheel.Services;

public sealed class TrayIconService : IDisposable
{
    private readonly NotifyIcon _notifyIcon;
    private readonly Icon _logoIcon;

    public event EventHandler? OpenSettingsRequested;
    public event EventHandler? ExitRequested;

    public TrayIconService()
    {
        using var stream = System.Windows.Application.GetResourceStream(new System.Uri("pack://application:,,,/QuickWheel;component/Assets/quickwheel-logo.png")).Stream;
        using var bitmap = new Bitmap(stream);
        _logoIcon = Icon.FromHandle(bitmap.GetHicon());
        var menu = new ContextMenuStrip();
        menu.Items.Add("Open settings", null, (_, _) =>
            OpenSettingsRequested?.Invoke(this, EventArgs.Empty));
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("Exit QuickWheel", null, (_, _) =>
            ExitRequested?.Invoke(this, EventArgs.Empty));

        _notifyIcon = new NotifyIcon
        {
            Text = "QuickWheel",
            Icon = _logoIcon,
            ContextMenuStrip = menu,
            Visible = true
        };

        _notifyIcon.DoubleClick += (_, _) =>
            OpenSettingsRequested?.Invoke(this, EventArgs.Empty);
    }

    public void ShowBalloon(string title, string message)
    {
        _notifyIcon.BalloonTipTitle = title;
        _notifyIcon.BalloonTipText = message;
        _notifyIcon.ShowBalloonTip(2500);
    }

    public void Dispose()
    {
        _notifyIcon.Visible = false;
        _notifyIcon.Dispose();
        _logoIcon.Dispose();
    }
}
