using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Threading;
using NAudio.CoreAudioApi;

namespace DuckMe
{
    public sealed class EngineConfig
    {
        public bool Enabled;
        public DuckMode Mode;
        public SelectionMode RefMode;
        public HashSet<string> RefSet;
        public SelectionMode DuckSelMode;
        public HashSet<string> DuckSet;
        public double ThreshInt, ThreshExt, ThreshMic;
        public List<string> MicIds = new();   // entrées audio de référence (id du périphérique)
        public bool ExtEnabled;
        public double Ratio;      // 0..1
        public double MaxGr;      // limite de réduction (dB), >= 40 = aucune
        public double AttackS, ReleaseS, ResumeS;
        public double AttackCurve, ReleaseCurve;   // -1..1 (0 = ligne droite)
        public Dictionary<string, string> FamilyToExe = new();

        public static EngineConfig From(Preset p, bool enabled) => new EngineConfig
        {
            Enabled = enabled,
            Mode = p.Mode,
            RefMode = p.RefMode,
            RefSet = new HashSet<string>(p.RefPrograms.Select(x => x.Exe), StringComparer.OrdinalIgnoreCase),
            DuckSelMode = p.DuckSelMode,
            DuckSet = new HashSet<string>(p.DuckPrograms.Select(x => x.Exe), StringComparer.OrdinalIgnoreCase),
            ThreshInt = p.ThreshInt,
            ThreshMic = p.ThreshMic,
            MicIds = p.RefMode == SelectionMode.Only
                ? p.RefPrograms.Where(x => ProgramCatalog.IsMic(x.Exe)).Select(x => ProgramCatalog.MicId(x.Exe)).ToList()
                : new List<string>(),
            ThreshExt = p.ThreshExt,
            ExtEnabled = p.ExtEnabled,
            Ratio = Math.Clamp(p.Ratio / 100.0, 0, 1),
            MaxGr = p.MaxGr,
            AttackS = Math.Max(0.02, p.AttackMs / 1000.0),
            ReleaseS = Math.Max(0.02, p.ReleaseMs / 1000.0),
            ResumeS = Math.Max(0.1, p.ResumeSec),
            AttackCurve = Math.Clamp(p.AttackCurve, -1, 1),
            ReleaseCurve = Math.Clamp(p.ReleaseCurve, -1, 1),
            FamilyToExe = p.RefPrograms.Concat(p.DuckPrograms)
                .Where(x => !string.IsNullOrEmpty(x.AppFamily))
                .GroupBy(x => x.AppFamily.ToLowerInvariant())
                .ToDictionary(g => g.Key, g => g.First().Exe.ToLowerInvariant()),
        };

        public bool IsRef(string exe)
        {
            if (exe == ProgramCatalog.SelfExe) return false;
            bool inList = RefSet.Contains(exe);
            return RefMode == SelectionMode.Only ? inList : !inList;
        }

        public bool IsDucked(string exe)
        {
            if (exe == ProgramCatalog.SelfExe) return false;
            if (IsRef(exe)) return false;
            bool inList = DuckSet.Contains(exe);
            return DuckSelMode == SelectionMode.Only ? inList : !inList;
        }
    }

    public sealed class Levels
    {
        public float RefL, RefR, ExtL, ExtR, OutL, OutR, Mic;
        public double GrDb;          // >= 0 ; >= Engine.MuteDb => muet
        public bool AnyDucked;       // au moins un programme ducké présent
        public bool GateClosed;      // la porte Ext empêche le ducking
        public bool RefActive;       // le son de référence dépasse le seuil
        public bool Paused;          // mode pause : des lecteurs sont en pause par Duck Me
        public Dictionary<string, float> PerExe = new();   // niveau crête de chaque programme (pour les tuiles)
    }

    public sealed class SessionInfo
    {
        public string Exe;
        public string Path;
        public bool Playing;
    }

    public sealed class Engine : IDisposable
    {
        public const double MuteDb = 60.0;

        [DllImport("winmm.dll")] static extern uint timeBeginPeriod(uint p);
        [DllImport("winmm.dll")] static extern uint timeEndPeriod(uint p);

        sealed class Tracked
        {
            public string Key;
            public AudioSessionControl Ctl;
            public int Pid;
            public string Exe;
            public string Path;
            public float Base = -1;     // volume de l'utilisateur
            public float LastSet = -1;  // dernier volume écrit par Duck Me (-1 = pas touché)
            public double GrDb;
            public double G1 = 1, G2 = 1, G3 = 1, G4 = 1;   // volumes de ducking appliqués aux 4 derniers tours
            public readonly GrRamp Ramp = new();
            public double EnvDb = -90;  // niveau "avant ducking" lissé (pour la porte Ext)
            public bool Seen;
            public float PeakL, PeakR;
            public float EffL, EffR;    // niveaux sans la copie éventuelle
            public string Dev;

            // Détection des sessions « loopback » (une appli qui ENREGISTRE le son du PC, ex. l'annulation
            // d'écho de Discord) : Windows les range avec les sessions de lecture, et leur vumètre recopie
            // le mélange de toutes les applis. On les repère parce que leur niveau suit exactement celui des autres.
            public bool IsLoopback;     // la session contient une copie du son des autres
            public double CopyDb;       // niveau de cette copie par rapport au son de l'autre côté (dB)
            public bool? SideRef;       // côté pour lequel la copie a été repérée
            public double Env, EnvO, MeanD, VarD = 100, MeanO, VarO, Samples, LoopTime, RealTime, IndepTime;
        }

        volatile EngineConfig _cfg;
        public volatile Levels Current = new Levels();
        public volatile List<SessionInfo> Sessions = new();
        public readonly ConcurrentDictionary<string, double> DuckedLevelsDb = new();
        public volatile bool RefActive;

        Thread _thread;
        volatile bool _stop;
        readonly Dictionary<string, Tracked> _tracked = new();
        readonly Dictionary<string, double> _loopKeys = new();   // sessions qui contiennent une copie -> écart de niveau de la copie (dB)
        readonly Dictionary<string, MicTap> _mics = new();
        readonly Dictionary<string, MMDevice> _devices = new();
        MMDeviceEnumerator _enum;
        double _globalGr;
        readonly GrRamp _globalRamp = new();
        double _heldTarget, _holdT;

        // Sauvegarde des volumes d'origine en cas de plantage
        readonly string _restorePath = Path.Combine(SettingsStore.Dir, "restore.json");
        Dictionary<string, float> _pendingRestore = new();
        bool _restoreDirty;

        public Engine(EngineConfig cfg)
        {
            _cfg = cfg;
            try
            {
                if (File.Exists(_restorePath))
                    _pendingRestore = JsonSerializer.Deserialize<Dictionary<string, float>>(File.ReadAllText(_restorePath)) ?? new();
            }
            catch { _pendingRestore = new(); }
        }

        public void SetConfig(EngineConfig cfg) => _cfg = cfg;

        public void Start()
        {
            _thread = new Thread(Run) { IsBackground = true, Name = "DuckMeEngine", Priority = ThreadPriority.AboveNormal };
            _thread.SetApartmentState(ApartmentState.MTA);
            _thread.Start();
        }

        public void Dispose()
        {
            _stop = true;
            _thread?.Join(2000);
        }

        static double ToDb(float lin) => lin <= 0.0000316f ? -90 : 20.0 * Math.Log10(lin);
        static double DbToLin(double db) => Math.Pow(10, db / 20.0);
        static double GainFromGr(double gr) => gr >= MuteDb - 0.5 ? 0.0 : DbToLin(-gr);

        void Run()
        {
            timeBeginPeriod(1);
            try
            {
                _enum = new MMDeviceEnumerator();
                var sw = Stopwatch.StartNew();
                double last = 0, lastRefresh = -10, lastDevices = -10;
                bool wasEnabledDuck = false;
                while (!_stop)
                {
                    double now = sw.Elapsed.TotalSeconds;
                    double dt = Math.Clamp(now - last, 0.001, 0.1);
                    last = now;
                    try
                    {
                        if (now - lastDevices > 3) { RefreshDevices(); lastDevices = now; }
                        if (now - lastRefresh > 0.5) { RefreshSessions(); SyncMics(_cfg); lastRefresh = now; WriteDiag(); }
                        var cfg = _cfg;
                        bool duckActive = cfg.Enabled && cfg.Mode == DuckMode.Duck;
                        if (wasEnabledDuck && !duckActive) RestoreAll();
                        wasEnabledDuck = duckActive;
                        Tick(cfg, dt, duckActive);
                        if (_restoreDirty) SaveRestore();
                    }
                    catch (Exception ex)
                    {
                        Debug.WriteLine(ex);
                        // une session a pu disparaître : on reconstruit tout au prochain tour
                        lastRefresh = -10;
                        lastDevices = -10;
                        Thread.Sleep(50);
                    }
                    Thread.Sleep(10);
                }
                RestoreAll();
                SaveRestore();
                foreach (var m in _mics.Values) m.Dispose();
                _mics.Clear();
            }
            finally { timeEndPeriod(1); }
        }

        void RefreshDevices()
        {
            var ids = new HashSet<string>();
            foreach (var d in _enum.EnumerateAudioEndPoints(DataFlow.Render, DeviceState.Active))
            {
                ids.Add(d.ID);
                if (!_devices.ContainsKey(d.ID)) _devices[d.ID] = d;
            }
            foreach (var id in _devices.Keys.Where(k => !ids.Contains(k)).ToList()) _devices.Remove(id);
        }

        void RefreshSessions()
        {
            foreach (var t in _tracked.Values) t.Seen = false;
            foreach (var dev in _devices.Values)
            {
                AudioSessionManager mgr;
                try { mgr = dev.AudioSessionManager; mgr.RefreshSessions(); } catch { continue; }
                var col = mgr.Sessions;
                for (int i = 0; i < col.Count; i++)
                {
                    var s = col[i];
                    try
                    {
                        if (s.State == NAudio.CoreAudioApi.Interfaces.AudioSessionState.AudioSessionStateExpired) continue;
                        string key = s.GetSessionInstanceIdentifier;
                        if (!_tracked.TryGetValue(key, out var t))
                        {
                            int pid = (int)s.GetProcessID;
                            string path, exe;
                            if (s.IsSystemSoundsSession) { path = ""; exe = ProgramCatalog.SystemExe; }
                            else { path = ProcessUtil.GetPath(pid); exe = ProcessUtil.ExeKey(path); }
                            t = new Tracked { Key = key, Pid = pid, Exe = exe, Path = path, IsLoopback = _loopKeys.ContainsKey(key), CopyDb = _loopKeys.TryGetValue(key, out var cdb) ? cdb : 0 };
                            _tracked[key] = t;
                            // volume laissé bas par un plantage précédent ?
                            if (_pendingRestore.TryGetValue(exe, out var vol))
                            {
                                try { s.SimpleAudioVolume.Volume = vol; } catch { }
                                _pendingRestore.Remove(exe);
                                _restoreDirty = true;
                            }
                        }
                        t.Ctl = s;
                        t.Dev = dev.ID;
                        t.Seen = true;
                    }
                    catch { }
                }
            }
            foreach (var k in _tracked.Where(kv => !kv.Value.Seen).Select(kv => kv.Key).ToList()) _tracked.Remove(k);

            Sessions = _tracked.Values
                .GroupBy(t => t.Exe)
                .Select(g => new SessionInfo { Exe = g.Key, Path = g.First().Path, Playing = g.Any(x => SafePeak(x) > 0.0001f) })
                .ToList();
        }

        // Diagnostic (développement) : si "diag.on" existe à côté de l'exe, écrit l'état dans diag.txt
        static readonly string[] DiagDirs =
        {
            AppContext.BaseDirectory,
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "_Claude", "DuckMe", ".atelier"),
        };
        void WriteDiag()
        {
            try
            {
                var dir = DiagDirs.FirstOrDefault(d => File.Exists(Path.Combine(d, "diag.on")));
                if (dir == null) return;
                var DiagFile = Path.Combine(dir, "diag.txt");
                var cfg = _cfg;
                var lv = Current;
                var sb = new System.Text.StringBuilder();
                sb.AppendLine($"mics={string.Join(",", _mics.Select(kv => kv.Value.CurrentPeak().ToString("0.000")))} out={Math.Max(lv.OutL, lv.OutR):0.000} ext={Math.Max(lv.ExtL, lv.ExtR):0.000}");
                sb.AppendLine($"{DateTime.Now:HH:mm:ss.fff} enabled={cfg.Enabled} mode={cfg.Mode} thrInt={cfg.ThreshInt} ratio={cfg.Ratio:0.00} refActive={RefActive} gr={lv.GrDb:0.0} gateClosed={lv.GateClosed}");
                foreach (var t in _tracked.Values)
                {
                    float vol = -1; try { vol = t.Ctl.SimpleAudioVolume.Volume; } catch { }
                    sb.AppendLine($"  {t.Exe,-34} ref={cfg.IsRef(t.Exe),-5} duck={cfg.IsDucked(t.Exe),-5} loop={t.IsLoopback,-5} copy={t.CopyDb:0.0} peak={SafePeak(t):0.000} vol={vol:0.000} gr={t.GrDb:0.0} meanD={t.MeanD:0.0} varD={t.VarD:0.0} varO={t.VarO:0.0} key={t.Key}");
                }
                File.WriteAllText(DiagFile, sb.ToString());
            }
            catch { }
        }

        void SyncMics(EngineConfig cfg)
        {
            var want = new HashSet<string>(cfg.Enabled ? cfg.MicIds : new List<string>(), StringComparer.OrdinalIgnoreCase);
            foreach (var id in _mics.Keys.Where(k => !want.Contains(k) || _mics[k].Failed).ToList())
            {
                _mics[id].Dispose();
                _mics.Remove(id);
            }
            foreach (var id in want)
            {
                if (_mics.ContainsKey(id)) continue;
                try
                {
                    var dev = _enum.GetDevice(id);
                    if (dev.State != DeviceState.Active) continue;
                    _mics[id] = new MicTap(dev);
                }
                catch { }
            }
        }

        static float SafePeak(Tracked t)
        {
            try { return t.Ctl.AudioMeterInformation.MasterPeakValue; } catch { return 0; }
        }

        static void ChannelPeaks(Tracked t, out float l, out float r)
        {
            l = r = 0;
            try
            {
                var m = t.Ctl.AudioMeterInformation;
                var pv = m.PeakValues;
                int n = pv.Count;
                if (n <= 0) { l = r = m.MasterPeakValue; return; }
                l = pv[0];
                r = n > 1 ? pv[1] : l;
            }
            catch { }
        }

        void Tick(EngineConfig cfg, double dt, bool duckActive)
        {
            float rl = 0, rr = 0, el = 0, er = 0, ol = 0, orr = 0;
            var ducked = new List<Tracked>();
            var perExe = new Dictionary<string, float>();

            // 1) niveaux de toutes les sessions, puis repérage des sessions loopback
            // Une session de référence qui ne fait que recopier le son des programmes duckés (ex. la copie
            // que Discord prend pour son annulation d'écho) ne doit jamais déclencher le ducking.
            // Pareil de l'autre côté : un programme ducké qui recopie le son de référence ou ta voix
            // (ex. une appli qui enregistre le son du PC) ne doit pas faire monter Ext / Out.
            // On ne compare jamais un côté qu'à l'AUTRE côté : Spotify ne peut donc pas être pris pour une copie.

            // micros / entrées audio de référence
            float micPk = 0;
            foreach (var kv in _mics)
            {
                float pk = kv.Value.CurrentPeak();
                perExe[ProgramCatalog.MicPrefix + kv.Key] = pk;
                micPk = Math.Max(micPk, pk);
            }

            var duckSum = new Dictionary<string, float>();
            var refSum = new Dictionary<string, float>();
            foreach (var t in _tracked.Values)
            {
                ChannelPeaks(t, out var l, out var r);
                t.PeakL = l; t.PeakR = r;
                if (t.Dev == null) continue;
                if (cfg.IsRef(t.Exe)) { if (!t.IsLoopback) refSum[t.Dev] = (refSum.TryGetValue(t.Dev, out var a) ? a : 0) + Math.Max(l, r); }
                else if (cfg.IsDucked(t.Exe)) duckSum[t.Dev] = (duckSum.TryGetValue(t.Dev, out var b) ? b : 0) + Math.Max(l, r);
            }
            foreach (var t in _tracked.Values)
            {
                bool isRef = cfg.IsRef(t.Exe);
                if (!isRef && !cfg.IsDucked(t.Exe)) continue;
                if (t.SideRef != isRef)
                {
                    // le programme a changé de côté : on oublie ce qu'on savait
                    t.SideRef = isRef; t.IsLoopback = false; t.CopyDb = 0; t.VarD = 100; t.Samples = 0; t.LoopTime = 0;
                    _loopKeys.Remove(t.Key);
                }
                float own = Math.Max(t.PeakL, t.PeakR);
                float src = t.Dev == null ? 0
                    : isRef ? (duckSum.TryGetValue(t.Dev, out var a) ? a : 0)
                            : (refSum.TryGetValue(t.Dev, out var b) ? b : 0) + micPk;
                DetectLoopback(t, own, src, dt);
            }
            foreach (var t in _tracked.Values) if (t.IsLoopback) _loopKeys[t.Key] = t.CopyDb;

            foreach (var t in _tracked.Values)
            {
                float l = t.PeakL, r = t.PeakR;
                if (t.IsLoopback)
                {
                    // Cette session contient une copie du son des programmes duckés (ex. Discord), mais peut AUSSI
                    // jouer du vrai son (les voix d'un appel). On ne garde que ce qui dépasse nettement la copie attendue.
                    double expected = ToDb((float)t.EnvO) + t.CopyDb;
                    if (ToDb(Math.Max(l, r)) < expected + 6) { l = 0; r = 0; }
                }
                t.EffL = l; t.EffR = r;
                float m = Math.Max(l, r);
                perExe[t.Exe] = perExe.TryGetValue(t.Exe, out var prev) ? Math.Max(prev, m) : m;
                if (cfg.IsRef(t.Exe))
                {
                    rl = Math.Max(rl, l); rr = Math.Max(rr, r);
                }
                else if (cfg.IsDucked(t.Exe)) ducked.Add(t);
            }

            double refDb = ToDb(Math.Max(rl, rr));
            double over = refDb - cfg.ThreshInt;
            if (_mics.Count > 0) over = Math.Max(over, ToDb(micPk) - cfg.ThreshMic);   // programmes ET/OU micro
            bool refActive = over > 0;
            RefActive = cfg.Enabled && refActive;

            // Réduction cible : progressive, 100 % = muet
            double target = 0;
            if (refActive)
            {
                if (cfg.Ratio >= 0.999) target = MuteDb;
                else target = Math.Min(MuteDb, over * cfg.Ratio / (1.0 - cfg.Ratio));
            }
            if (cfg.MaxGr < GrMeter.RangeDb - 0.01) target = Math.Min(target, cfg.MaxGr);   // limite de GR
            if (!duckActive) target = 0;

            // petit maintien (60 ms) pour ne pas relâcher entre deux crêtes
            if (target >= _heldTarget) { _heldTarget = target; _holdT = 0.06; }
            else { _holdT -= dt; if (_holdT <= 0) _heldTarget = target; }
            target = _heldTarget;

            _globalGr = _globalRamp.Step(target, dt, cfg);

            double maxGr = 0;
            bool anyGateClosed = false, anyGateOpen = false;
            foreach (var t in ducked)
            {
                float l = t.EffL, r = t.EffR;
                ol = Math.Max(ol, l); orr = Math.Max(orr, r);

                double g = GainFromGr(t.GrDb);
                // Niveau AVANT ducking : le vumètre de Windows mesure après le volume de l'appli, avec ~10-40 ms
                // de retard. On divise donc par le plus fort des volumes appliqués récemment : sinon, au moment où
                // le ducking démarre, le son mesuré (encore au volume d'avant) est divisé par le nouveau volume
                // et Ext fait un faux pic, comme si le son de référence passait dedans.
                double gRef = Math.Max(g, Math.Max(Math.Max(t.G1, t.G2), Math.Max(t.G3, t.G4)));
                t.G4 = t.G3; t.G3 = t.G2; t.G2 = t.G1; t.G1 = g;
                float pl = l, pr = r;
                if (gRef > 0.02) { pl = (float)Math.Min(1, l / gRef); pr = (float)Math.Min(1, r / gRef); }
                else { pl = pr = (float)DbToLin(t.EnvDb); }
                el = Math.Max(el, pl); er = Math.Max(er, pr);

                double preDb = ToDb(Math.Max(pl, pr));
                if (gRef > 0.02)
                    t.EnvDb = preDb > t.EnvDb ? preDb : Math.Max(preDb, t.EnvDb - 20.0 * dt);
                DuckedLevelsDb[t.Exe] = t.EnvDb;

                bool gateOpen = !cfg.ExtEnabled || t.EnvDb >= cfg.ThreshExt;
                if (t.EnvDb > -80) { if (gateOpen) anyGateOpen = true; else anyGateClosed = true; }

                double tt = gateOpen ? target : 0;
                t.GrDb = t.Ramp.Step(tt, dt, cfg);
                if (t.GrDb < 0.01 && tt == 0) t.GrDb = 0;
                maxGr = Math.Max(maxGr, t.GrDb);

                if (duckActive) ApplyVolume(t);
            }

            Current = new Levels
            {
                RefL = rl, RefR = rr,
                Mic = micPk,
                ExtL = el, ExtR = er,
                OutL = ol, OutR = orr,
                GrDb = ducked.Count > 0 ? maxGr : _globalGr,
                AnyDucked = ducked.Count > 0,
                PerExe = perExe,
                GateClosed = cfg.ExtEnabled && refActive && anyGateClosed && !anyGateOpen,
                RefActive = refActive,
                Paused = MediaController.HasPausedSessions,
            };
        }

        static readonly List<string> _loopKeysAdd = new(), _loopKeysRemove = new();

        static void DetectLoopback(Tracked t, float own, float others, double dt)
        {
            double att = 1 - Math.Exp(-dt / 0.03), rel = Math.Exp(-dt / 0.4);
            t.Env = own > t.Env ? t.Env + (own - t.Env) * att : Math.Max(own, t.Env * rel);
            t.EnvO = others > t.EnvO ? t.EnvO + (others - t.EnvO) * att : Math.Max(others, t.EnvO * rel);
            double sDb = ToDb((float)t.Env), oDb = ToDb((float)t.EnvO);

            if (sDb > -65 && oDb > -55)
            {
                double a = 1 - Math.Exp(-dt / 1.5);
                double d = sDb - oDb;
                t.MeanD += a * (d - t.MeanD);
                t.VarD += a * ((d - t.MeanD) * (d - t.MeanD) - t.VarD);
                t.MeanO += a * (oDb - t.MeanO);
                t.VarO += a * ((oDb - t.MeanO) * (oDb - t.MeanO) - t.VarO);
                t.Samples += dt;

                bool follows = t.Samples > 0.8 && t.VarO > 2 && t.VarD < 6 && t.VarD < 0.3 * t.VarO;
                if (follows)
                {
                    t.LoopTime += dt;
                    if (t.LoopTime > 0.5 && !t.IsLoopback) { t.IsLoopback = true; t.CopyDb = t.MeanD; }
                    else if (t.IsLoopback) t.CopyDb += (t.MeanD - t.CopyDb) * Math.Min(1, dt * 0.5);   // suit doucement l'écart
                }
                else t.LoopTime = 0;
            }
        }

        static double Smooth(double cur, double target, double aCoef, double rCoef)
        {
            double c = target > cur ? aCoef : rCoef;
            return target + (cur - target) * c;
        }

        void ApplyVolume(Tracked t)
        {
            var vol = t.Ctl.SimpleAudioVolume;
            float v = vol.Volume;
            double g = GainFromGr(t.GrDb);

            if (t.LastSet < 0)
            {
                if (t.GrDb <= 0.01) return;          // rien à faire, on ne touche pas
                t.Base = v;
                MarkTouched(t.Exe, v);
            }
            else if (Math.Abs(v - t.LastSet) > 0.004)
            {
                // l'utilisateur a bougé le volume de l'appli pendant le ducking
                double gPrev = GainFromGr(t.GrDb);
                if (gPrev > 0.05) { t.Base = (float)Math.Clamp(v / gPrev, 0, 1); MarkTouched(t.Exe, t.Base); }
            }

            if (t.GrDb <= 0.01)
            {
                // retour à la normale
                if (Math.Abs(v - t.Base) > 0.0005) vol.Volume = t.Base;
                t.LastSet = -1;
                MarkUntouched(t.Exe);
                return;
            }

            float nv = (float)Math.Clamp(t.Base * g, 0, 1);
            if (Math.Abs(nv - v) > 0.0005) vol.Volume = nv;
            t.LastSet = nv;
        }

        void RestoreAll()
        {
            foreach (var t in _tracked.Values)
            {
                if (t.LastSet >= 0 && t.Base >= 0)
                {
                    try { t.Ctl.SimpleAudioVolume.Volume = t.Base; } catch { }
                    MarkUntouched(t.Exe);
                }
                t.LastSet = -1;
                t.GrDb = 0;
                t.Ramp.Reset();
            }
            _globalGr = 0;
            _globalRamp.Reset();
        }

        readonly Dictionary<string, float> _touched = new();
        void MarkTouched(string exe, float baseVol)
        {
            if (!_touched.TryGetValue(exe, out var b) || Math.Abs(b - baseVol) > 0.001) { _touched[exe] = baseVol; _restoreDirty = true; }
        }
        void MarkUntouched(string exe)
        {
            if (_touched.Remove(exe)) _restoreDirty = true;
        }

        void SaveRestore()
        {
            _restoreDirty = false;
            try
            {
                var all = new Dictionary<string, float>(_pendingRestore);
                foreach (var kv in _touched) all[kv.Key] = kv.Value;
                Directory.CreateDirectory(SettingsStore.Dir);
                if (all.Count == 0) { if (File.Exists(_restorePath)) File.Delete(_restorePath); }
                else File.WriteAllText(_restorePath, JsonSerializer.Serialize(all));
            }
            catch { }
        }
    }
}

namespace DuckMe
{
    /// <summary>Écoute une entrée audio (micro) pour en mesurer le niveau. Windows affiche alors l'icône « micro utilisé ».</summary>
    public sealed class MicTap : IDisposable
    {
        readonly NAudio.CoreAudioApi.WasapiCapture _cap;
        volatile float _peak;
        long _ticks;
        public volatile bool Failed;

        public MicTap(MMDevice dev)
        {
            _cap = new NAudio.CoreAudioApi.WasapiCapture(dev, false, 20);
            _cap.DataAvailable += OnData;
            _cap.RecordingStopped += (s, e) => { if (e.Exception != null) Failed = true; };
            _cap.StartRecording();
        }

        void OnData(object sender, NAudio.Wave.WaveInEventArgs e)
        {
            var wf = _cap.WaveFormat;
            float p = 0;
            int n = e.BytesRecorded;
            var b = e.Buffer;
            if (wf.BitsPerSample == 32)
            {
                bool isFloat = wf.Encoding == NAudio.Wave.WaveFormatEncoding.IeeeFloat || wf.Encoding == NAudio.Wave.WaveFormatEncoding.Extensible;
                for (int i = 0; i + 3 < n; i += 4)
                {
                    float v = isFloat ? BitConverter.ToSingle(b, i) : BitConverter.ToInt32(b, i) / 2147483648f;
                    v = Math.Abs(v); if (v > p) p = v;
                }
            }
            else if (wf.BitsPerSample == 16)
            {
                for (int i = 0; i + 1 < n; i += 2) { float v = Math.Abs(BitConverter.ToInt16(b, i) / 32768f); if (v > p) p = v; }
            }
            else if (wf.BitsPerSample == 24)
            {
                for (int i = 0; i + 2 < n; i += 3)
                {
                    int x = (b[i] << 8 | b[i + 1] << 16 | b[i + 2] << 24) >> 8;
                    float v = Math.Abs(x / 8388608f); if (v > p) p = v;
                }
            }
            _peak = Math.Min(1f, p);
            System.Threading.Interlocked.Exchange(ref _ticks, DateTime.UtcNow.Ticks);
        }

        /// <summary>Crête du dernier bloc reçu (0 si plus rien depuis 80 ms).</summary>
        public float CurrentPeak()
        {
            long t = System.Threading.Interlocked.Read(ref _ticks);
            return (DateTime.UtcNow.Ticks - t) < TimeSpan.TicksPerMillisecond * 80 ? _peak : 0f;
        }

        public void Dispose()
        {
            try { _cap.StopRecording(); } catch { }
            try { _cap.Dispose(); } catch { }
        }
    }
}

namespace DuckMe
{
    /// <summary>
    /// Fait évoluer la réduction de gain (en dB) par rampes de durée fixe : l'Attack quand ça baisse,
    /// le Release quand ça remonte. La rampe est une ligne droite (en dB) ou une courbe exponentielle
    /// réglée par AttackCurve / ReleaseCurve (comme les courbes d'automation d'Ableton).
    /// </summary>
    public sealed class GrRamp
    {
        public double Value;
        double _from, _to, _t, _dur;
        bool _active, _up;
        const double K = 7;   // force max des courbes

        public void Reset() { Value = 0; _active = false; }

        /// <summary>Progression 0..1 de la rampe selon la courbe (bend : -1..1, + = courbe vers le haut sur le graphe du niveau).</summary>
        public static double Shape(double x, double bend, bool attack)
        {
            x = Math.Clamp(x, 0, 1);
            double a = (attack ? 1 : -1) * bend * K;
            if (Math.Abs(a) < 1e-3) return x;
            return (Math.Exp(a * x) - 1) / (Math.Exp(a) - 1);
        }

        public double Step(double target, double dt, EngineConfig cfg)
        {
            if (!_active)
            {
                if (Math.Abs(target - Value) < 0.05) { Value = target; return Value; }
                Start(target, cfg);
            }
            else
            {
                bool up = target > Value;
                if (up != _up && Math.Abs(target - Value) > 0.3) Start(target, cfg);       // changement de sens
                else if (Math.Abs(target - _to) > 0.01) Retarget(target, cfg);              // même sens, nouvelle cible
            }
            _t += dt;
            double x = _dur <= 0 ? 1 : _t / _dur;
            if (x >= 1) { Value = _to; _active = false; return Value; }
            Value = _from + (_to - _from) * Shape(x, _up ? cfg.AttackCurve : cfg.ReleaseCurve, _up);
            return Value;
        }

        void Start(double target, EngineConfig cfg)
        {
            _from = Value; _to = target; _t = 0;
            _up = target > Value;
            _dur = _up ? cfg.AttackS : cfg.ReleaseS;
            _active = true;
        }

        // garde la même fin de rampe et reste continu
        void Retarget(double target, EngineConfig cfg)
        {
            double x = _dur <= 0 ? 1 : _t / _dur;
            double g = Shape(x, _up ? cfg.AttackCurve : cfg.ReleaseCurve, _up);
            if (g >= 0.999) { Start(target, cfg); return; }
            _from = (Value - target * g) / (1 - g);
            _to = target;
        }
    }
}
