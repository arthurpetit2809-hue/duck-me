using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace DuckMe
{
    public enum SelectionMode { Only, Except }
    public enum DuckMode { Duck, Pause }

    public class ProgramRef
    {
        public string Name { get; set; } = "";
        /// <summary>Nom du fichier exe en minuscules (ex. "spotify.exe"), ou "#system" pour les sons système.</summary>
        public string Exe { get; set; } = "";
        public string Path { get; set; } = "";
        /// <summary>Icône (png) pour les applis du Microsoft Store.</summary>
        public string IconPath { get; set; }
        /// <summary>Nom de famille du paquet Store (ex. Microsoft.ZuneMusic_8wekyb3d8bbwe), pour le mode Pause.</summary>
        public string AppFamily { get; set; }

        public ProgramRef Clone() => new ProgramRef { Name = Name, Exe = Exe, Path = Path, IconPath = IconPath, AppFamily = AppFamily };
    }

    public class Preset
    {
        public string Name { get; set; } = "Default";
        public SelectionMode RefMode { get; set; } = SelectionMode.Only;
        public List<ProgramRef> RefPrograms { get; set; } = new();
        public SelectionMode DuckSelMode { get; set; } = SelectionMode.Except;
        public List<ProgramRef> DuckPrograms { get; set; } = new();
        public DuckMode Mode { get; set; } = DuckMode.Duck;
        public double ThreshInt { get; set; } = -40;
        public double ThreshExt { get; set; } = -30;
        public double ThreshMic { get; set; } = -35;
        public bool ExtEnabled { get; set; } = false;
        public double Ratio { get; set; } = 66;       // %
        public double MaxGr { get; set; } = 40;       // dB ; 40 = pas de limite
        public double AttackMs { get; set; } = 20;
        public double ReleaseMs { get; set; } = 400;
        public double AttackCurve { get; set; } = 0;    // -1..1, 0 = ligne droite
        public double ReleaseCurve { get; set; } = 0;
        public double ResumeSec { get; set; } = 5;

        public Preset Clone()
        {
            var p = (Preset)MemberwiseClone();
            p.RefPrograms = RefPrograms.Select(x => x.Clone()).ToList();
            p.DuckPrograms = DuckPrograms.Select(x => x.Clone()).ToList();
            return p;
        }

        public bool SameAs(Preset o)
        {
            if (o == null) return false;
            var a = Clone(); var b = o.Clone();
            a.Name = b.Name = "";
            return JsonSerializer.Serialize(a, SettingsStore.JsonOpts) == JsonSerializer.Serialize(b, SettingsStore.JsonOpts);
        }

        public static Preset CreateDefault(string name)
        {
            var p = new Preset { Name = name };
            p.RefPrograms.Add(new ProgramRef { Name = "Ableton Live", Exe = "ableton live 12 suite.exe" });
            p.RefPrograms.Add(new ProgramRef { Name = "DaVinci Resolve", Exe = "resolve.exe" });
            p.DuckPrograms.Add(new ProgramRef { Name = "Ableton Live", Exe = "ableton live 12 suite.exe" });
            p.DuckPrograms.Add(new ProgramRef { Name = "DaVinci Resolve", Exe = "resolve.exe" });
            return p;
        }
    }

    public class AppSettings
    {
        public string Language { get; set; } = "fr";
        public bool Enabled { get; set; } = true;
        public bool StartWithWindows { get; set; } = true;
        public bool TrayHintShown { get; set; } = false;
        public Preset Working { get; set; }
        public string CurrentPreset { get; set; }
        public List<Preset> Presets { get; set; } = new();
    }

    public static class SettingsStore
    {
        public static readonly JsonSerializerOptions JsonOpts = new()
        {
            WriteIndented = true,
            Converters = { new JsonStringEnumConverter() }
        };

        public static string Dir => System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "DuckMe");
        static string FilePath => System.IO.Path.Combine(Dir, "settings.json");

        public static AppSettings Load()
        {
            try
            {
                if (File.Exists(FilePath))
                {
                    var s = JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(FilePath), JsonOpts);
                    if (s != null) return Fix(s);
                }
            }
            catch { }
            return Fix(new AppSettings());
        }

        static AppSettings Fix(AppSettings s)
        {
            s.Presets ??= new();
            if (s.Presets.Count == 0)
            {
                var name = s.Language == "en" ? "Default" : "Par défaut";
                s.Presets.Add(Preset.CreateDefault(name));
                s.CurrentPreset = name;
            }
            s.Working ??= (s.Presets.FirstOrDefault(p => p.Name == s.CurrentPreset) ?? s.Presets[0]).Clone();
            s.Working.RefPrograms ??= new();
            s.Working.DuckPrograms ??= new();
            return s;
        }

        static readonly object _lock = new();
        public static void Save(AppSettings s)
        {
            lock (_lock)
            {
                try
                {
                    Directory.CreateDirectory(Dir);
                    var tmp = FilePath + ".tmp";
                    File.WriteAllText(tmp, JsonSerializer.Serialize(s, JsonOpts));
                    File.Move(tmp, FilePath, true);
                }
                catch { }
            }
        }
    }
}
