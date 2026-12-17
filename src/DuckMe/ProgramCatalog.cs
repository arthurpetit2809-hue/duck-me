using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace DuckMe
{
    public sealed class CatalogEntry
    {
        public string Name { get; set; }
        public string Exe { get; set; }
        public string Path { get; set; }
        public bool Playing { get; set; }
        public bool Running { get; set; }
        public ImageSource Icon { get; set; }
        public string Initial => string.IsNullOrEmpty(Name) ? "?" : Name.Substring(0, 1).ToUpperInvariant();
        public ProgramRef ToRef() => new ProgramRef { Name = Name, Exe = Exe, Path = Path };
    }

    public static class ProgramCatalog
    {
        public const string SystemExe = "#system";
        public static readonly string SelfExe = "duckme.exe";

        static readonly string[] Skip = { "uninstall", "unins0", "setup", "update", "crashreport", "helper", "readme", "license", "désinstaller", "desinstaller" };

        public static List<CatalogEntry> Build(IEnumerable<SessionInfo> sessions)
        {
            var map = new Dictionary<string, CatalogEntry>(StringComparer.OrdinalIgnoreCase);

            void Add(string name, string path, bool running = false, bool playing = false)
            {
                var exe = ProcessUtil.ExeKey(path);
                if (string.IsNullOrEmpty(exe) || exe == SelfExe) return;
                if (!map.TryGetValue(exe, out var e))
                {
                    e = new CatalogEntry { Name = name, Exe = exe, Path = path };
                    map[exe] = e;
                }
                e.Running |= running;
                e.Playing |= playing;
                if (string.IsNullOrEmpty(e.Path) || !File.Exists(e.Path)) e.Path = path;
            }

            // 1) programmes qui ont une session audio en ce moment
            foreach (var s in sessions ?? Enumerable.Empty<SessionInfo>())
            {
                if (s.Exe == SystemExe) continue;
                Add(ProcessUtil.FriendlyName(s.Path), s.Path, true, s.Playing);
            }

            // 2) raccourcis du menu Démarrer
            try
            {
                var shellType = Type.GetTypeFromProgID("WScript.Shell");
                dynamic shell = Activator.CreateInstance(shellType);
                var dirs = new[]
                {
                    Environment.GetFolderPath(Environment.SpecialFolder.CommonStartMenu),
                    Environment.GetFolderPath(Environment.SpecialFolder.StartMenu),
                    Environment.GetFolderPath(Environment.SpecialFolder.CommonDesktopDirectory),
                    Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),
                };
                foreach (var d in dirs.Where(Directory.Exists))
                {
                    IEnumerable<string> files;
                    try { files = Directory.EnumerateFiles(d, "*.lnk", SearchOption.AllDirectories).ToList(); } catch { continue; }
                    foreach (var lnk in files)
                    {
                        try
                        {
                            var name = System.IO.Path.GetFileNameWithoutExtension(lnk);
                            var low = name.ToLowerInvariant();
                            if (Skip.Any(low.Contains)) continue;
                            dynamic sc = shell.CreateShortcut(lnk);
                            string target = sc.TargetPath;
                            if (string.IsNullOrEmpty(target) || !target.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) continue;
                            var tlow = System.IO.Path.GetFileName(target).ToLowerInvariant();
                            if (Skip.Any(tlow.Contains)) continue;
                            Add(name, target);
                        }
                        catch { }
                    }
                }
            }
            catch { }

            // 3) programmes ouverts (avec une fenêtre)
            foreach (var p in Process.GetProcesses())
            {
                try
                {
                    if (p.MainWindowHandle == IntPtr.Zero) continue;
                    var path = ProcessUtil.GetPath(p.Id);
                    if (string.IsNullOrEmpty(path) || path.StartsWith(Environment.GetFolderPath(Environment.SpecialFolder.Windows), StringComparison.OrdinalIgnoreCase)) continue;
                    var title = ProcessUtil.FriendlyName(path);
                    Add(title, path, true);
                }
                catch { }
                finally { p.Dispose(); }
            }

            var list = map.Values
                .OrderByDescending(e => e.Playing)
                .ThenByDescending(e => e.Running)
                .ThenBy(e => e.Name, StringComparer.CurrentCultureIgnoreCase)
                .ToList();
            list.Insert(0, new CatalogEntry { Name = Loc.T("SystemSounds"), Exe = SystemExe, Path = "" });
            return list;
        }

        public static CatalogEntry FromFile(string path) => new CatalogEntry
        {
            Name = ProcessUtil.FriendlyName(path),
            Exe = ProcessUtil.ExeKey(path),
            Path = path
        };

        // ------------------------------------------------------------ icônes
        static readonly ConcurrentDictionary<string, ImageSource> _icons = new(StringComparer.OrdinalIgnoreCase);

        public static ImageSource GetIcon(string path, string exe = null)
        {
            if (exe == SystemExe) return SystemIcon();
            if (string.IsNullOrEmpty(path) || !File.Exists(path))
            {
                path = GuessPath(exe);
                if (path == null) return null;
            }
            if (_icons.TryGetValue(path, out var img)) return img;
            img = null;
            try
            {
                System.Drawing.Icon ic = null;
                try { ic = System.Drawing.Icon.ExtractIcon(path, 0, 128); } catch { }
                ic ??= System.Drawing.Icon.ExtractAssociatedIcon(path);
                if (ic != null)
                {
                    using (ic)
                    {
                        var bs = Imaging.CreateBitmapSourceFromHIcon(ic.Handle, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
                        bs.Freeze();
                        img = bs;
                    }
                }
            }
            catch { }
            _icons[path] = img;
            return img;
        }

        static ImageSource _sys;
        static ImageSource SystemIcon()
        {
            if (_sys != null) return _sys;
            try
            {
                var p = System.IO.Path.Combine(Environment.SystemDirectory, "SndVol.exe");
                _sys = GetIcon(p);
            }
            catch { }
            return _sys;
        }

        /// <summary>Retrouve le chemin d'un exe à partir de son nom si on ne l'a pas (ex. preset par défaut).</summary>
        static readonly ConcurrentDictionary<string, string> _guess = new(StringComparer.OrdinalIgnoreCase);
        static string GuessPath(string exe)
        {
            if (string.IsNullOrEmpty(exe)) return null;
            if (_guess.TryGetValue(exe, out var g)) return g;
            string found = null;
            try
            {
                var stem = System.IO.Path.GetFileNameWithoutExtension(exe);
                foreach (var p in Process.GetProcessesByName(stem))
                {
                    found ??= ProcessUtil.GetPath(p.Id);
                    p.Dispose();
                }
                if (found == null)
                {
                    var candidates = new List<string>();
                    if (exe == "resolve.exe") candidates.Add(@"C:\Program Files\Blackmagic Design\DaVinci Resolve\Resolve.exe");
                    if (exe.StartsWith("ableton live"))
                    {
                        var root = System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "Ableton");
                        if (Directory.Exists(root))
                            foreach (var d in Directory.GetDirectories(root, "Live*"))
                                candidates.Add(System.IO.Path.Combine(d, "Program", System.IO.Path.GetFileName(exe)));
                    }
                    found = candidates.FirstOrDefault(File.Exists);
                }
            }
            catch { }
            if (found != null) _guess[exe] = found;
            return found;
        }
    }
}
