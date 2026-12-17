using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Xml.Linq;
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
        public bool IsInput { get; set; }
        public string IconPath { get; set; }
        public string AppFamily { get; set; }
        public ImageSource Icon { get; set; }
        public string Initial => string.IsNullOrEmpty(Name) ? "?" : Name.Substring(0, 1).ToUpperInvariant();
        public ProgramRef ToRef() => new ProgramRef { Name = Name, Exe = Exe, Path = Path, IconPath = IconPath, AppFamily = AppFamily };
    }

    public static class ProgramCatalog
    {
        public const string SystemExe = "#system";
        public const string MicPrefix = "#mic:";
        public static bool IsMic(string exe) => exe != null && exe.StartsWith(MicPrefix, StringComparison.OrdinalIgnoreCase);
        public static string MicId(string exe) => exe.Substring(MicPrefix.Length);

        /// <summary>Entrées audio actives (micros, entrées de carte son).</summary>
        public static List<CatalogEntry> Inputs()
        {
            var list = new List<CatalogEntry>();
            try
            {
                var en = new NAudio.CoreAudioApi.MMDeviceEnumerator();
                foreach (var d in en.EnumerateAudioEndPoints(NAudio.CoreAudioApi.DataFlow.Capture, NAudio.CoreAudioApi.DeviceState.Active))
                {
                    string name;
                    try { name = d.FriendlyName; } catch { name = "Micro"; }
                    list.Add(new CatalogEntry { Name = name, Exe = MicPrefix + d.ID, Path = "", IsInput = true });
                }
            }
            catch { }
            return list;
        }
        public static readonly string SelfExe = "duckme.exe";

        static readonly string[] Skip = { "uninstall", "unins0", "setup", "update", "crashreport", "helper", "readme", "license", "désinstaller", "desinstaller" };

        public static List<CatalogEntry> Build(IEnumerable<SessionInfo> sessions)
        {
            var map = new Dictionary<string, CatalogEntry>(StringComparer.OrdinalIgnoreCase);

            void Add(string name, string path, bool running = false, bool playing = false, string iconPath = null, string family = null)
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
                e.IconPath ??= iconPath;
                e.AppFamily ??= family;
                if (family != null && !string.IsNullOrEmpty(name)) e.Name = name;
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

            // 3) applis du Microsoft Store (Lecteur multimédia, Spotify version Store…)
            try { AddStoreApps(Add); } catch { }

            // 4) programmes ouverts (avec une fenêtre)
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

        static void AddStoreApps(Action<string, string, bool, bool, string, string> add)
        {
            var pm = new Windows.Management.Deployment.PackageManager();
            foreach (var pkg in pm.FindPackagesForUser(string.Empty))
            {
                try
                {
                    if (pkg.IsFramework || pkg.IsResourcePackage || pkg.IsBundle) continue;
                    var loc = pkg.InstalledLocation?.Path;
                    if (string.IsNullOrEmpty(loc)) continue;
                    var manifest = System.IO.Path.Combine(loc, "AppxManifest.xml");
                    if (!File.Exists(manifest)) continue;
                    var doc = XDocument.Load(manifest);
                    foreach (var app in doc.Descendants().Where(e => e.Name.LocalName == "Application"))
                    {
                        var exeRel = (string)app.Attribute("Executable");
                        if (string.IsNullOrEmpty(exeRel) || !exeRel.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) continue;
                        var ve = app.Descendants().FirstOrDefault(e => e.Name.LocalName == "VisualElements");
                        if (ve != null && string.Equals((string)ve.Attribute("AppListEntry"), "none", StringComparison.OrdinalIgnoreCase)) continue;
                        string name = null;
                        try { name = pkg.DisplayName; } catch { }
                        if (string.IsNullOrWhiteSpace(name) || name.StartsWith("ms-resource", StringComparison.OrdinalIgnoreCase)) continue;
                        var logoRel = (string)ve?.Attribute("Square150x150Logo") ?? (string)ve?.Attribute("Square44x44Logo");
                        var logo = FindLogo(loc, logoRel);
                        if (logo == null) { try { logo = pkg.Logo?.LocalPath; } catch { } }
                        add(name, System.IO.Path.Combine(loc, exeRel), false, false, logo, pkg.Id.FamilyName);
                    }
                }
                catch { }
            }
        }

        /// <summary>Les logos Store existent en plusieurs tailles (Logo.scale-200.png…) : on prend le plus gros.</summary>
        static string FindLogo(string root, string rel)
        {
            if (string.IsNullOrEmpty(rel)) return null;
            var full = System.IO.Path.Combine(root, rel);
            var dir = System.IO.Path.GetDirectoryName(full);
            var stem = System.IO.Path.GetFileNameWithoutExtension(full);
            if (!Directory.Exists(dir)) return null;
            return Directory.GetFiles(dir, stem + "*.png")
                .Where(f => !f.Contains("contrast-", StringComparison.OrdinalIgnoreCase))
                .OrderByDescending(f => new FileInfo(f).Length)
                .FirstOrDefault();
        }

        public static CatalogEntry FromFile(string path) => new CatalogEntry
        {
            Name = ProcessUtil.FriendlyName(path),
            Exe = ProcessUtil.ExeKey(path),
            Path = path
        };

        // ------------------------------------------------------------ icônes
        static readonly ConcurrentDictionary<string, ImageSource> _icons = new(StringComparer.OrdinalIgnoreCase);

        static ImageSource _mic;
        /// <summary>Icône de micro (dessinée en vectoriel).</summary>
        public static ImageSource MicIcon()
        {
            if (_mic != null) return _mic;
            var g = new DrawingGroup();
            var bg = new GeometryDrawing(new SolidColorBrush(Color.FromRgb(0x2F, 0x6F, 0xB0)), null, new RectangleGeometry(new Rect(0, 0, 24, 24), 5, 5));
            var mic = new GeometryDrawing(Brushes.White, null, Geometry.Parse(
                "M12,3.5 A2.6,2.6 0 0 0 9.4,6.1 L9.4,11.4 A2.6,2.6 0 0 0 14.6,11.4 L14.6,6.1 A2.6,2.6 0 0 0 12,3.5 Z " +
                "M6.6,10.6 L7.9,10.6 A4.1,4.1 0 0 0 16.1,10.6 L17.4,10.6 A5.4,5.4 0 0 1 12.65,16.35 L12.65,18.6 L15.2,18.6 L15.2,20 L8.8,20 L8.8,18.6 L11.35,18.6 L11.35,16.35 A5.4,5.4 0 0 1 6.6,10.6 Z"));
            g.Children.Add(bg); g.Children.Add(mic);
            g.Freeze();
            var img = new DrawingImage(g); img.Freeze();
            _mic = img;
            return img;
        }

        public static ImageSource GetIcon(string path, string exe = null, string iconPath = null)
        {
            if (exe == SystemExe) return SystemIcon();
            if (IsMic(exe)) return MicIcon();
            if (!string.IsNullOrEmpty(iconPath) && File.Exists(iconPath))
            {
                if (_icons.TryGetValue(iconPath, out var png)) return png;
                try
                {
                    var bi = new BitmapImage();
                    bi.BeginInit();
                    bi.UriSource = new Uri(iconPath);
                    bi.CacheOption = BitmapCacheOption.OnLoad;
                    bi.DecodePixelWidth = 128;
                    bi.EndInit();
                    bi.Freeze();
                    _icons[iconPath] = bi;
                    return bi;
                }
                catch { }
            }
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
