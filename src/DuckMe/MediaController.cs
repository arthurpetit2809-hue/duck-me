using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Windows.Media.Control;

namespace DuckMe
{
    /// <summary>Mode Pause / Play : met en pause les lecteurs (Spotify, navigateur...) via les contrôles multimédia de Windows.</summary>
    public sealed class MediaController : IDisposable
    {
        public static volatile bool HasPausedSessions;

        readonly Engine _engine;
        readonly Func<EngineConfig> _getCfg;
        readonly CancellationTokenSource _cts = new();
        readonly HashSet<string> _pausedByUs = new();
        GlobalSystemMediaTransportControlsSessionManager _mgr;

        public MediaController(Engine engine, Func<EngineConfig> getCfg)
        {
            _engine = engine;
            _getCfg = getCfg;
        }

        public void Start() => Task.Run(() => Loop(_cts.Token));

        public void Dispose()
        {
            _cts.Cancel();
            try { ResumeAll().Wait(1500); } catch { }
        }

        async Task Loop(CancellationToken ct)
        {
            double above = 0, silence = 0;
            var sw = Stopwatch.StartNew();
            double last = 0;
            while (!ct.IsCancellationRequested)
            {
                try
                {
                    double now = sw.Elapsed.TotalSeconds, dt = now - last; last = now;
                    var cfg = _getCfg();
                    bool active = cfg.Enabled && cfg.Mode == DuckMode.Pause;
                    if (!active)
                    {
                        above = 0; silence = 0;
                        if (_pausedByUs.Count > 0) await ResumeAll();
                    }
                    else
                    {
                        _mgr ??= await GlobalSystemMediaTransportControlsSessionManager.RequestAsync();
                        if (_engine.RefActive) { above += dt; silence = 0; }
                        else { above = 0; silence += dt; }

                        if (above >= cfg.AttackS)
                        {
                            foreach (var s in _mgr.GetSessions())
                            {
                                string id = s.SourceAppUserModelId ?? "";
                                if (_pausedByUs.Contains(id)) continue;
                                var exe = ResolveExe(id, cfg);
                                if (!cfg.IsDucked(exe)) continue;
                                if (cfg.ExtEnabled && (!_engine.DuckedLevelsDb.TryGetValue(exe, out var lvl) || lvl < cfg.ThreshExt)) continue;
                                var info = s.GetPlaybackInfo();
                                if (info?.PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing)
                                {
                                    if (await s.TryPauseAsync()) _pausedByUs.Add(id);
                                }
                            }
                        }
                        else if (silence >= cfg.ResumeS && _pausedByUs.Count > 0)
                        {
                            await ResumeAll();
                        }
                    }
                    HasPausedSessions = _pausedByUs.Count > 0;
                }
                catch (Exception ex) { Debug.WriteLine(ex); }
                await Task.Delay(40, ct).ContinueWith(_ => { });
            }
        }

        async Task ResumeAll()
        {
            if (_pausedByUs.Count == 0) return;
            try
            {
                _mgr ??= await GlobalSystemMediaTransportControlsSessionManager.RequestAsync();
                foreach (var s in _mgr.GetSessions())
                {
                    string id = s.SourceAppUserModelId ?? "";
                    if (!_pausedByUs.Contains(id)) continue;
                    var info = s.GetPlaybackInfo();
                    if (info?.PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Paused)
                        await s.TryPlayAsync();
                }
            }
            catch (Exception ex) { Debug.WriteLine(ex); }
            _pausedByUs.Clear();
            HasPausedSessions = false;
        }

        /// <summary>Retrouve le nom d'exe correspondant à l'identifiant d'une appli multimédia (ex. "Spotify.exe", "SpotifyAB.SpotifyMusic_...!Spotify", "Chrome").</summary>
        string ResolveExe(string aumid, EngineConfig cfg)
        {
            var a = aumid.ToLowerInvariant();
            if (a.EndsWith(".exe")) return System.IO.Path.GetFileName(a);
            var fam = a.Split('!')[0];
            if (cfg.FamilyToExe.TryGetValue(fam, out var famExe)) return famExe;
            if (fam.StartsWith("microsoft.zunemusic")) return "microsoft.media.player.exe";
            var candidates = new HashSet<string>(cfg.RefSet.Concat(cfg.DuckSet));
            foreach (var s in _engine.Sessions) candidates.Add(s.Exe);
            string best = null;
            foreach (var c in candidates)
            {
                if (string.IsNullOrEmpty(c) || c.StartsWith("#")) continue;
                var stem = System.IO.Path.GetFileNameWithoutExtension(c);
                if (stem.Length >= 3 && a.Contains(stem) && (best == null || stem.Length > best.Length - 4)) best = c;
            }
            if (best != null) return best;
            if (a.Contains("chrome")) return "chrome.exe";
            if (a.Contains("msedge")) return "msedge.exe";
            if (a.Contains("firefox") || a.Contains("308046b0af4a39cb")) return "firefox.exe";
            return a + ".exe";
        }
    }
}
