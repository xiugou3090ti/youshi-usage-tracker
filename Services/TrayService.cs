using System;
using System.Drawing;
using System.Windows.Forms;

namespace YouShi.Services;

/// <summary>System tray icon + context menu. Kept alive while the main window is hidden.</summary>
public sealed class TrayService : IDisposable
{
    private readonly NotifyIcon _notifyIcon;
    private readonly ToolStripMenuItem _openItem;
    private readonly ToolStripMenuItem _pauseItem;
    private readonly ToolStripMenuItem _autoStartItem;
    private readonly ToolStripMenuItem _exitItem;
    private readonly Icon _icon;
    private bool _disposed;
    private bool _paused;
    private bool _locked;
    private bool _autoStart;

    public event Action? ShowRequested;
    public event Action? TogglePauseRequested;
    public event Action? ToggleAutoStartRequested;
    public event Action? ExitRequested;

    public TrayService()
    {
        Icon? extracted = null;
        try { extracted = Icon.ExtractAssociatedIcon(Environment.ProcessPath ?? ""); } catch { }
        _icon = extracted ?? (Icon)SystemIcons.Application.Clone();

        var menu = new ContextMenuStrip
        {
            ShowImageMargin = false,
            ShowCheckMargin = true,
            Font = new Font("Microsoft YaHei UI", 9.5f, FontStyle.Regular, GraphicsUnit.Point),
            BackColor = Color.FromArgb(20, 26, 36),
            ForeColor = Color.FromArgb(236, 241, 248),
            Renderer = new ToolStripProfessionalRenderer(new DarkColorTable()) { RoundedEdges = false },
            Padding = new Padding(4, 5, 4, 5),
        };

        _openItem = new ToolStripMenuItem(Loc.T("打开游时")) { Font = new Font(menu.Font, FontStyle.Bold), Padding = new Padding(4, 5, 4, 5) };
        _openItem.Click += (_, _) => ShowRequested?.Invoke();

        _pauseItem = new ToolStripMenuItem(Loc.T("暂停记录")) { Padding = new Padding(4, 5, 4, 5) };
        _pauseItem.Click += (_, _) => TogglePauseRequested?.Invoke();

        _autoStartItem = new ToolStripMenuItem(Loc.T("开机自动启动")) { Padding = new Padding(4, 5, 4, 5) };
        _autoStartItem.Click += (_, _) => ToggleAutoStartRequested?.Invoke();

        _exitItem = new ToolStripMenuItem(Loc.T("退出游时")) { Padding = new Padding(4, 5, 4, 5) };
        _exitItem.Click += (_, _) => ExitRequested?.Invoke();

        menu.Items.Add(_openItem);
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(_pauseItem);
        menu.Items.Add(_autoStartItem);
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(_exitItem);

        _notifyIcon = new NotifyIcon
        {
            Icon = _icon,
            Text = Loc.T("游时 · 正在记录"),
            ContextMenuStrip = menu,
            Visible = true,
        };
        _notifyIcon.MouseClick += (_, e) =>
        {
            if (e.Button == MouseButtons.Left) ShowRequested?.Invoke();
        };
    }

    public void UpdateState(bool paused, bool locked, bool autoStart)
    {
        if (_disposed) return;
        _paused = paused;
        _locked = locked;
        _autoStart = autoStart;
        ApplyLanguage();
    }

    /// <summary>Refresh every tray string in the active language, preserving current state.</summary>
    public void ApplyLanguage()
    {
        if (_disposed) return;
        _openItem.Text = Loc.T("打开游时");
        _pauseItem.Text = _paused ? Loc.T("继续记录") : Loc.T("暂停记录");
        _autoStartItem.Text = Loc.T("开机自动启动");
        _autoStartItem.Checked = _autoStart;
        _exitItem.Text = Loc.T("退出游时");
        _notifyIcon.Text = _paused ? Loc.T("游时 · 已暂停记录") : _locked ? Loc.T("游时 · 锁屏暂停") : Loc.T("游时 · 正在记录");
    }

    public void ShowBalloon(string title, string text)
    {
        if (_disposed) return;
        try { _notifyIcon.ShowBalloonTip(2600, title, text, ToolTipIcon.None); } catch { }
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _notifyIcon.Visible = false;
        _notifyIcon.Dispose();
        _icon.Dispose();
    }

    private sealed class DarkColorTable : ProfessionalColorTable
    {
        private static readonly Color Back = Color.FromArgb(20, 26, 36);
        private static readonly Color Hover = Color.FromArgb(37, 50, 68);
        private static readonly Color Border = Color.FromArgb(52, 67, 88);
        private static readonly Color Pressed = Color.FromArgb(29, 40, 55);

        public override Color ToolStripDropDownBackground => Back;
        public override Color ImageMarginGradientBegin => Back;
        public override Color ImageMarginGradientMiddle => Back;
        public override Color ImageMarginGradientEnd => Back;
        public override Color MenuBorder => Border;
        public override Color MenuItemBorder => Hover;
        public override Color MenuItemSelected => Hover;
        public override Color MenuItemSelectedGradientBegin => Hover;
        public override Color MenuItemSelectedGradientEnd => Hover;
        public override Color MenuItemPressedGradientBegin => Pressed;
        public override Color MenuItemPressedGradientEnd => Pressed;
        public override Color SeparatorDark => Border;
        public override Color SeparatorLight => Back;
        public override Color CheckBackground => Color.FromArgb(42, 58, 37);
        public override Color CheckSelectedBackground => Color.FromArgb(55, 76, 45);
        public override Color CheckPressedBackground => Color.FromArgb(55, 76, 45);
        public override Color ToolStripBorder => Border;
    }
}
