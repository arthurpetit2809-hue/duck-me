using System;
using System.Linq;
using System.Threading;
using Velopack;

namespace DuckMe
{
    public static class Program
    {
        public const string ShowEventName = "DuckMe_Show_VILDO";

        [STAThread]
        public static void Main(string[] args)
        {
            VelopackApp.Build()
                .OnBeforeUninstallFastCallback(v => { try { AutoStart.Set(false); } catch { } })
                .Run();

            using var mutex = new Mutex(true, "DuckMe_SingleInstance_VILDO", out bool created);
            if (!created)
            {
                // déjà lancé : on demande à l'instance existante d'afficher sa fenêtre
                try { using var ev = EventWaitHandle.OpenExisting(ShowEventName); ev.Set(); } catch { }
                return;
            }

            var app = new App { StartInTray = args.Any(a => a.Equals("--tray", StringComparison.OrdinalIgnoreCase)) };
            app.InitializeComponent();
            app.Run();
            GC.KeepAlive(mutex);
        }
    }

    public static class AutoStart
    {
        const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        const string Name = "DuckMe";

        public static void Set(bool on)
        {
            using var k = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(RunKey, true);
            if (k == null) return;
            if (on) k.SetValue(Name, $"\"{Environment.ProcessPath}\" --tray");
            else if (k.GetValue(Name) != null) k.DeleteValue(Name);
        }
    }
}
