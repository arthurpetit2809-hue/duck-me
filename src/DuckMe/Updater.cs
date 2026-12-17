using System;
using System.Threading.Tasks;
using Velopack;
using Velopack.Sources;

namespace DuckMe
{
    /// <summary>Mises à jour depuis les Releases GitHub (Velopack).</summary>
    public sealed class Updater
    {
        public const string RepoUrl = "https://github.com/arthurpetit2809-hue/duck-me";

        readonly UpdateManager _mgr;
        public UpdateInfo Pending { get; private set; }
        public event Action Changed;
        public int Progress { get; private set; } = -1;   // -1 = pas de téléchargement en cours

        public Updater()
        {
            try { _mgr = new UpdateManager(new GithubSource(RepoUrl, null, false)); } catch { }
        }

        public bool IsInstalled => _mgr?.IsInstalled == true;

        public string CurrentVersion
        {
            get
            {
                try { if (_mgr?.CurrentVersion != null) return _mgr.CurrentVersion.ToString(); } catch { }
                var v = typeof(Updater).Assembly.GetName().Version;
                return v == null ? "dev" : $"{v.Major}.{v.Minor}.{v.Build} (dev)";
            }
        }

        public async Task CheckLoop()
        {
            await Task.Delay(TimeSpan.FromSeconds(5));
            while (true)
            {
                await Check();
                await Task.Delay(TimeSpan.FromHours(4));
            }
        }

        public async Task Check()
        {
            if (!IsInstalled || Pending != null) return;
            try
            {
                var info = await _mgr.CheckForUpdatesAsync();
                if (info != null)
                {
                    Pending = info;
                    Changed?.Invoke();
                }
            }
            catch { }
        }

        public async Task<bool> Apply()
        {
            if (Pending == null) return false;
            try
            {
                Progress = 0; Changed?.Invoke();
                await _mgr.DownloadUpdatesAsync(Pending, p => { Progress = p; Changed?.Invoke(); });
                App.Instance.Dispatcher.Invoke(() =>
                {
                    SettingsStore.Save(App.Instance.Settings);
                    App.Instance.Engine.Dispose();   // remet les volumes avant de redémarrer
                });
                _mgr.ApplyUpdatesAndRestart(Pending);
                return true;
            }
            catch
            {
                Progress = -1; Changed?.Invoke();
                return false;
            }
        }

        public string PendingVersion => Pending?.TargetFullRelease?.Version?.ToString();
    }
}
