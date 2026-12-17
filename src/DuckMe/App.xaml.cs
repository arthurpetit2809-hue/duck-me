using System;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Threading;

namespace DuckMe
{
    public partial class App : Application
    {
        public bool StartInTray { get; set; }
        public static bool IsQuitting { get; private set; }

        public static App Instance => (App)Current;
        public AppSettings Settings { get; private set; }
        public Engine Engine { get; private set; }
        public Updater Updater { get; private set; }
        public EngineConfig Config => _cfg;

        MediaController _media;
        TrayIcon _tray;
        MainWindow _window;
        volatile EngineConfig _cfg;
        DispatcherTimer _saveTimer;
        EventWaitHandle _showEvent;

        public event Action StateChanged;   // préset / activation changés (pour la fenêtre et le menu)

        protected override void OnStartup(StartupEventArgs e)
        {
            base.OnStartup(e);
            DispatcherUnhandledException += (s, ex) => { ex.Handled = true; };

            Settings = SettingsStore.Load();
            Loc.I.SetLang(Settings.Language);

            _cfg = EngineConfig.From(Settings.Working, Settings.Enabled);
            Engine = new Engine(_cfg);
            Engine.Start();
            _media = new MediaController(Engine, () => _cfg);
            _media.Start();

            try { AutoStart.Set(Settings.StartWithWindows); } catch { }

            _saveTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(600) };
            _saveTimer.Tick += (s, a) => { _saveTimer.Stop(); SettingsStore.Save(Settings); };

            _tray = new TrayIcon(this);
            Updater = new Updater();
            bool balloonShown = false;
            Updater.Changed += () => Dispatcher.BeginInvoke(new Action(() =>
            {
                if (Updater.Pending != null && !balloonShown)
                {
                    balloonShown = true;
                    _tray.Balloon(string.Format(Loc.T("UpdateAvailable"), Updater.PendingVersion));
                }
            }));

            _showEvent = new EventWaitHandle(false, EventResetMode.AutoReset, Program.ShowEventName);
            var t = new Thread(() =>
            {
                while (true)
                {
                    _showEvent.WaitOne();
                    Dispatcher.BeginInvoke(new Action(ShowWindow));
                }
            }) { IsBackground = true };
            t.Start();

            if (!StartInTray) ShowWindow();

            _ = Updater.CheckLoop();
        }

        public void ShowWindow()
        {
            if (_window == null)
            {
                _window = new MainWindow();
                _window.Closed += (s, e) => _window = null;
            }
            _window.Show();
            if (_window.WindowState == WindowState.Minimized) _window.WindowState = WindowState.Normal;
            _window.Activate();
            _ = Updater?.Check();
        }

        public void OnWindowHidden()
        {
            if (!Settings.TrayHintShown)
            {
                Settings.TrayHintShown = true;
                SaveSoon();
                _tray.Balloon(Loc.T("TrayHint"));
            }
        }

        /// <summary>À appeler après chaque modification des réglages.</summary>
        public void ApplyAndSave()
        {
            _cfg = EngineConfig.From(Settings.Working, Settings.Enabled);
            Engine.SetConfig(_cfg);
            SaveSoon();
            _tray?.Refresh();
            StateChanged?.Invoke();
        }

        public void SaveSoon()
        {
            _saveTimer.Stop();
            _saveTimer.Start();
        }

        public void SetEnabled(bool on)
        {
            Settings.Enabled = on;
            ApplyAndSave();
        }

        public void SetLanguage(string lang)
        {
            Settings.Language = lang;
            Loc.I.SetLang(lang);
            ApplyAndSave();
        }

        public void LoadPreset(string name)
        {
            var p = Settings.Presets.FirstOrDefault(x => x.Name == name);
            if (p == null) return;
            Settings.CurrentPreset = p.Name;
            Settings.Working = p.Clone();
            ApplyAndSave();
        }

        public Preset CurrentPresetObj => Settings.Presets.FirstOrDefault(x => x.Name == Settings.CurrentPreset);

        public bool IsModified => CurrentPresetObj == null || !CurrentPresetObj.SameAs(Settings.Working);

        public void Quit()
        {
            IsQuitting = true;
            SettingsStore.Save(Settings);
            _media?.Dispose();
            Engine?.Dispose();     // remet les volumes d'origine
            _tray?.Dispose();
            Shutdown();
        }

        protected override void OnSessionEnding(SessionEndingCancelEventArgs e)
        {
            IsQuitting = true;
            try { SettingsStore.Save(Settings); Engine?.Dispose(); } catch { }
            base.OnSessionEnding(e);
        }

        protected override void OnExit(ExitEventArgs e)
        {
            try { Engine?.Dispose(); } catch { }
            base.OnExit(e);
        }
    }
}
