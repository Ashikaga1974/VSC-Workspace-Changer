using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using VSCodeWorkspaceSwitcher.App.Localization;

namespace VSCodeWorkspaceSwitcher.App;

/// <summary>
/// Encapsulates the system tray icon (notification area). The icon is drawn at runtime and shows the number
/// of currently open workspaces as a badge.
/// </summary>
public sealed class TrayIcon : IDisposable
{
    // VSCode blue as the base color of the icon.
    private static readonly Color BaseColor = Color.FromArgb(0x00, 0x7A, 0xCC);
    private static readonly Color IdleColor = Color.FromArgb(0x5A, 0x5A, 0x66);

    /// <summary>From this count on, the workspace list moves into a submenu instead of flooding the menu.</summary>
    private const int SubmenuThreshold = 15;

    private readonly NotifyIcon _notifyIcon;
    private readonly ContextMenuStrip _menu;
    private readonly TrayMenuActions _actions;

    /// <summary>
    /// Creates the tray icon with a context menu (workspace list, show/refresh/settings/exit) and a double
    /// click to show. Further options live in the settings dialog.
    /// </summary>
    public TrayIcon(TrayMenuActions actions)
    {
        _actions = actions;

        _menu = new ContextMenuStrip();
        // The workspace list changes constantly -> rebuild the menu fresh only when it opens.
        _menu.Opening += (_, _) => RebuildMenu(_menu);

        _notifyIcon = new NotifyIcon
        {
            Visible = true,
            ContextMenuStrip = _menu,
            Text = Loc.T("App.Title"),
        };
        _notifyIcon.DoubleClick += (_, _) => actions.OnShow();
        // Trigger the menu on right click ourselves via the internal ShowContextMenu method: in a WPF host
        // app (without a WinForms message loop) the NotifyIcon's automatic path does not trigger reliably on
        // the first right click, so the menu only appears on the second click. ShowContextMenu internally runs
        // the required SetForegroundWindow sequence on the tray's own window.
        _notifyIcon.MouseUp += OnTrayMouseUp;

        Update(0);
    }

    // Internal method of the NotifyIcon; no public replacement exists that sets the focus correctly.
    private static readonly System.Reflection.MethodInfo? ShowContextMenuMethod =
        typeof(NotifyIcon).GetMethod("ShowContextMenu", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);

    /// <summary>Shows the context menu reliably on the first right click.</summary>
    private void OnTrayMouseUp(object? sender, MouseEventArgs e)
    {
        if (e.Button != MouseButtons.Right)
        {
            return;
        }

        ShowContextMenuMethod?.Invoke(_notifyIcon, null);
    }

    /// <summary>
    /// Rebuilds the context menu: the currently visible workspaces at the top (directly or, when there are
    /// many, in a submenu), the fixed commands below.
    /// </summary>
    private void RebuildMenu(ContextMenuStrip menu)
    {
        menu.Items.Clear();

        IReadOnlyList<TrayWorkspaceItem> workspaces = _actions.GetWorkspaces();
        if (workspaces.Count > 0)
        {
            if (workspaces.Count > SubmenuThreshold)
            {
                var submenu = new ToolStripMenuItem(Loc.T("Tray.WorkspacesSubmenu"));
                foreach (TrayWorkspaceItem workspace in workspaces)
                {
                    submenu.DropDownItems.Add(CreateWorkspaceItem(workspace));
                }

                menu.Items.Add(submenu);
            }
            else
            {
                foreach (TrayWorkspaceItem workspace in workspaces)
                {
                    menu.Items.Add(CreateWorkspaceItem(workspace));
                }
            }

            menu.Items.Add(new ToolStripSeparator());
        }

        menu.Items.Add(Loc.T("Tray.Show"), null, (_, _) => _actions.OnShow());
        menu.Items.Add(Loc.T("Tray.Refresh"), null, (_, _) => _actions.OnRefresh());
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(Loc.T("Tray.Settings"), null, (_, _) => _actions.OnShowSettings());
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(Loc.T("Tray.Exit"), null, (_, _) => _actions.OnExit());
    }

    /// <summary>
    /// Creates a menu entry for a workspace. Open workspaces are marked with a checkmark.
    /// </summary>
    private static ToolStripMenuItem CreateWorkspaceItem(TrayWorkspaceItem workspace)
    {
        var item = new ToolStripMenuItem(workspace.Label)
        {
            Checked = workspace.IsRunning,
        };
        item.Click += (_, _) => workspace.Open();
        return item;
    }

    /// <summary>
    /// Updates the icon badge and tooltip based on the number of open workspaces.
    /// </summary>
    public void Update(int runningCount)
    {
        Icon? previous = _notifyIcon.Icon;
        _notifyIcon.Icon = RenderIcon(runningCount);
        previous?.Dispose();

        _notifyIcon.Text = runningCount switch
        {
            <= 0 => Loc.T("Tray.Running.Zero"),
            1 => Loc.T("Tray.Running.One"),
            _ => Loc.T("Tray.Running.Many", runningCount),
        };
    }

    /// <summary>
    /// Draws a rounded icon in VSCode blue (gray when no workspace is open) with the number of open
    /// workspaces as a digit.
    /// </summary>
    private static Icon RenderIcon(int count)
    {
        using var bitmap = new Bitmap(32, 32, PixelFormat.Format32bppArgb);
        using (var graphics = Graphics.FromImage(bitmap))
        {
            graphics.SmoothingMode = SmoothingMode.AntiAlias;
            graphics.Clear(Color.Transparent);

            Color fill = count > 0 ? BaseColor : IdleColor;
            using var brush = new SolidBrush(fill);
            using var path = RoundedRect(new Rectangle(1, 1, 30, 30), 7);
            graphics.FillPath(brush, path);

            if (count > 0)
            {
                string text = count > 9 ? "9+" : count.ToString();
                float fontSize = count > 9 ? 13f : 17f;
                using var font = new Font("Segoe UI", fontSize, FontStyle.Bold, GraphicsUnit.Pixel);
                using var textBrush = new SolidBrush(Color.White);
                using var format = new StringFormat
                {
                    Alignment = StringAlignment.Center,
                    LineAlignment = StringAlignment.Center,
                };
                graphics.DrawString(text, font, textBrush, new RectangleF(0, 0, 32, 32), format);
            }
        }

        // Icon.FromHandle does not take ownership of the handle; create a copy and release the GDI handle.
        IntPtr hicon = bitmap.GetHicon();
        try
        {
            using Icon temporary = Icon.FromHandle(hicon);
            return (Icon)temporary.Clone();
        }
        finally
        {
            DestroyIcon(hicon);
        }
    }

    /// <summary>Creates a rounded rectangle path.</summary>
    private static GraphicsPath RoundedRect(Rectangle bounds, int radius)
    {
        int diameter = radius * 2;
        var path = new GraphicsPath();
        path.AddArc(bounds.X, bounds.Y, diameter, diameter, 180, 90);
        path.AddArc(bounds.Right - diameter, bounds.Y, diameter, diameter, 270, 90);
        path.AddArc(bounds.Right - diameter, bounds.Bottom - diameter, diameter, diameter, 0, 90);
        path.AddArc(bounds.X, bounds.Bottom - diameter, diameter, diameter, 90, 90);
        path.CloseFigure();
        return path;
    }

    /// <summary>Removes the tray icon and releases the resources.</summary>
    public void Dispose()
    {
        _notifyIcon.Visible = false;
        _notifyIcon.Icon?.Dispose();
        _menu.Dispose();
        _notifyIcon.Dispose();
    }

    [DllImport("user32.dll", CharSet = CharSet.Auto)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool DestroyIcon(IntPtr handle);
}
