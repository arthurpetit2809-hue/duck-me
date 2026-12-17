using System;
using System.IO;
using WF = System.Windows.Forms;

namespace DuckMe
{
    public sealed class TrayIcon : IDisposable
    {
        readonly App _app;
        readonly WF.NotifyIcon _icon;
        readonly System.Drawing.Icon _on, _off;

        public TrayIcon(App app)
        {
            _app = app;
            var dir = Path.Combine(AppContext.BaseDirectory, "Assets");
            try { _on = new System.Drawing.Icon(Path.Combine(dir, "duckme.ico"), 32, 32); } catch { _on = System.Drawing.SystemIcons.Application; }
            try { _off = new System.Drawing.Icon(Path.Combine(dir, "duckme-off.ico"), 32, 32); } catch { _off = _on; }

            _icon = new WF.NotifyIcon { Visible = true, Text = "Duck Me" };
            _icon.MouseClick += (s, e) => { if (e.Button == WF.MouseButtons.Left) _app.ShowWindow(); };
            _icon.ContextMenuStrip = new WF.ContextMenuStrip();
            _icon.ContextMenuStrip.Opening += (s, e) => BuildMenu();
            BuildMenu();
            Refresh();
        }

        void BuildMenu()
        {
            var m = _icon.ContextMenuStrip;
            m.Items.Clear();
            var open = new WF.ToolStripMenuItem(Loc.T("TrayOpen"), null, (s, e) => _app.ShowWindow());
            open.Font = new System.Drawing.Font(open.Font, System.Drawing.FontStyle.Bold);
            m.Items.Add(open);
            var en = new WF.ToolStripMenuItem(Loc.T("TrayEnabled")) { Checked = _app.Settings.Enabled };
            en.Click += (s, e) => _app.SetEnabled(!_app.Settings.Enabled);
            m.Items.Add(en);
            var presets = new WF.ToolStripMenuItem(Loc.T("TrayPresets"));
            foreach (var p in _app.Settings.Presets)
            {
                var name = p.Name;
                var it = new WF.ToolStripMenuItem(name) { Checked = name == _app.Settings.CurrentPreset };
                it.Click += (s, e) => _app.LoadPreset(name);
                presets.DropDownItems.Add(it);
            }
            m.Items.Add(presets);
            m.Items.Add(new WF.ToolStripSeparator());
            m.Items.Add(new WF.ToolStripMenuItem(Loc.T("TrayQuit"), null, (s, e) => _app.Quit()));
        }

        public void Refresh()
        {
            _icon.Icon = _app.Settings.Enabled ? _on : _off;
            var t = $"Duck Me — {_app.Settings.CurrentPreset}" + (_app.Settings.Enabled ? "" : $" ({Loc.T("Off")})");
            _icon.Text = t.Length > 63 ? t.Substring(0, 63) : t;
        }

        public void Balloon(string text)
        {
            _icon.BalloonTipTitle = "Duck Me";
            _icon.BalloonTipText = text;
            _icon.ShowBalloonTip(5000);
        }

        public event Action BalloonClicked
        {
            add => _icon.BalloonTipClicked += (s, e) => value();
            remove { }
        }

        public void Dispose()
        {
            _icon.Visible = false;
            _icon.Dispose();
        }
    }
}
