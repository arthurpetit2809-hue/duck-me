using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;

namespace DuckMe
{
    public class TileVM
    {
        public bool IsAdd { get; set; }
        public bool IsRefSide { get; set; }
        public ProgramRef Ref { get; set; }
        public ImageSource Icon { get; set; }
        public bool HasIcon => Icon != null;
        public string Initial { get; set; }
        public string Tip { get; set; }
    }

    public partial class MainWindow : Window
    {
        App A => App.Instance;
        Preset W => A.Settings.Working;
        readonly DispatcherTimer _timer;
        readonly Stopwatch _sw = Stopwatch.StartNew();
        double _last;
        bool _loading;

        public MainWindow()
        {
            InitializeComponent();

            // Réglages des boutons rotatifs
            RatioKnob.Min = 0; RatioKnob.Max = 100; RatioKnob.Default = 66;
            RatioKnob.Format = v => $"{v:0}%";
            foreach (var k in new[] { AttackKnob, ReleaseKnob })
            {
                k.Min = 20; k.Max = 10000; k.Log = true;
                k.Format = FormatMs;
            }
            AttackKnob.Default = 20; ReleaseKnob.Default = 400;
            ResumeKnob.Min = 0.5; ResumeKnob.Max = 60; ResumeKnob.Log = true; ResumeKnob.Default = 5;
            ResumeKnob.Format = v => $"{v:0.0} s";

            RatioKnob.ValueChanged += v => { W.Ratio = Math.Round(v, 1); A.ApplyAndSave(); };
            AttackKnob.ValueChanged += v => { W.AttackMs = Math.Round(v, 1); A.ApplyAndSave(); };
            ReleaseKnob.ValueChanged += v => { W.ReleaseMs = Math.Round(v, 1); A.ApplyAndSave(); };
            ResumeKnob.ValueChanged += v => { W.ResumeSec = Math.Round(v, 1); A.ApplyAndSave(); };

            IntMeter.DefaultThreshold = -40;
            ExtMeter.DefaultThreshold = -30;
            IntMeter.ThresholdChanged += v => { W.ThreshInt = v; IntValue.Text = Db(v); A.ApplyAndSave(); };
            ExtMeter.ThresholdChanged += v => { W.ThreshExt = v; ExtValue.Text = Db(v); A.ApplyAndSave(); };

            A.StateChanged += OnStateChanged;
            Loc.I.PropertyChanged += OnLangChanged;
            A.Updater.Changed += () => Dispatcher.BeginInvoke(new Action(RefreshUpdate));

            LoadAll();
            RefreshUpdate();

            _timer = new DispatcherTimer(DispatcherPriority.Render) { Interval = TimeSpan.FromMilliseconds(30) };
            _timer.Tick += OnTick;
            IsVisibleChanged += (s, e) => { if (IsVisible) _timer.Start(); else _timer.Stop(); };
            Closing += OnClosing;
        }

        static string FormatMs(double v) => v < 1000 ? $"{v:0.0} ms" : $"{v / 1000:0.00} s";
        static string Db(double v) => $"{v:0.0} dB";

        void OnClosing(object sender, CancelEventArgs e)
        {
            if (App.IsQuitting) return;
            e.Cancel = true;
            Hide();
            A.OnWindowHidden();
        }

        protected override void OnClosed(EventArgs e)
        {
            A.StateChanged -= OnStateChanged;
            Loc.I.PropertyChanged -= OnLangChanged;
            _timer.Stop();
            base.OnClosed(e);
        }

        void OnStateChanged()
        {
            if (_loading) return;
            Dispatcher.BeginInvoke(new Action(RefreshHeader));
        }

        void OnLangChanged(object s, PropertyChangedEventArgs e)
        {
            if (e.PropertyName != nameof(Loc.Lang)) return;
            LoadAll();
        }

        // ------------------------------------------------------------ chargement
        void LoadAll()
        {
            _loading = true;
            try
            {
                VersionText.Text = "v" + A.Updater.CurrentVersion;
                FillModeCombo(RefModeCombo, W.RefMode);
                FillModeCombo(DuckModeCombo, W.DuckSelMode);

                RatioKnob.Label = Loc.T("Ratio");
                AttackKnob.Label = Loc.T("Attack");
                ReleaseKnob.Label = Loc.T("Release");
                ResumeKnob.Label = Loc.T("Resume");
                RatioKnob.Value = W.Ratio;
                AttackKnob.Value = W.AttackMs;
                ReleaseKnob.Value = W.ReleaseMs;
                ResumeKnob.Value = W.ResumeSec;

                IntMeter.Threshold = W.ThreshInt; IntValue.Text = Db(W.ThreshInt);
                ExtMeter.Threshold = W.ThreshExt; ExtValue.Text = Db(W.ThreshExt);
                ExtCheck.IsChecked = W.ExtEnabled;
                ExtMeter.ThresholdEnabled = W.ExtEnabled;
                ExtValue.Opacity = W.ExtEnabled ? 1 : 0.4;

                RebuildTiles();
                RefreshHeader();
            }
            finally { _loading = false; }
        }

        void FillModeCombo(ComboBox cb, SelectionMode mode)
        {
            cb.Items.Clear();
            cb.Items.Add(new ComboBoxItem { Content = Loc.T("SelOnly"), Tag = SelectionMode.Only });
            cb.Items.Add(new ComboBoxItem { Content = Loc.T("SelExcept"), Tag = SelectionMode.Except });
            cb.SelectedIndex = mode == SelectionMode.Only ? 0 : 1;
        }

        void RefreshHeader()
        {
            bool old = _loading; _loading = true;
            try
            {
                PresetCombo.Items.Clear();
                foreach (var p in A.Settings.Presets) PresetCombo.Items.Add(new ComboBoxItem { Content = p.Name, Tag = p.Name });
                PresetCombo.SelectedIndex = A.Settings.Presets.FindIndex(p => p.Name == A.Settings.CurrentPreset);
                ModifiedDot.Visibility = A.IsModified ? Visibility.Visible : Visibility.Hidden;

                ModeDuckBtn.IsChecked = W.Mode == DuckMode.Duck;
                ModePauseBtn.IsChecked = W.Mode == DuckMode.Pause;
                bool pause = W.Mode == DuckMode.Pause;
                RatioKnob.Visibility = pause ? Visibility.Collapsed : Visibility.Visible;
                ReleaseKnob.Visibility = pause ? Visibility.Collapsed : Visibility.Visible;
                ResumeKnob.Visibility = pause ? Visibility.Visible : Visibility.Collapsed;
                AttackKnob.ToolTip = Loc.T(pause ? "TipAttackPause" : "TipAttack");

                PowerBtn.IsChecked = A.Settings.Enabled;
                LangFr.IsChecked = Loc.I.Lang == "fr";
                LangEn.IsChecked = Loc.I.Lang == "en";
                StartupCheck.IsChecked = A.Settings.StartWithWindows;
                foreach (var k in new[] { RatioKnob, AttackKnob, ReleaseKnob, ResumeKnob }) k.InvalidateVisual();
            }
            finally { _loading = old; }
        }

        void RebuildTiles()
        {
            RefTiles.ItemsSource = MakeTiles(W.RefPrograms, true);
            DuckTiles.ItemsSource = MakeTiles(W.DuckPrograms, false);
        }

        List<TileVM> MakeTiles(List<ProgramRef> list, bool refSide)
        {
            var tiles = list.Select(p => new TileVM
            {
                Ref = p,
                IsRefSide = refSide,
                Icon = ProgramCatalog.GetIcon(p.Path, p.Exe),
                Initial = string.IsNullOrEmpty(p.Name) ? "?" : p.Name.Substring(0, 1).ToUpperInvariant(),
                Tip = p.Exe == ProgramCatalog.SystemExe ? Loc.T("SystemSounds") : p.Name,
            }).ToList();
            tiles.Add(new TileVM { IsAdd = true, IsRefSide = refSide, Tip = Loc.T("TipAdd") });
            return tiles;
        }

        // ------------------------------------------------------------ vumètres
        void OnTick(object sender, EventArgs e)
        {
            double now = _sw.Elapsed.TotalSeconds, dt = Math.Clamp(now - _last, 0.001, 0.2); _last = now;
            var lv = A.Engine.Current;
            bool on = A.Settings.Enabled;
            IntMeter.Push(lv.RefL, lv.RefR, dt);
            ExtMeter.Push(lv.ExtL, lv.ExtR, dt);
            OutMeter.Push(lv.OutL, lv.OutR, dt);

            if (W.Mode == DuckMode.Pause)
            {
                GrMeter.Dimmed = false;
                GrMeter.Push(lv.Paused ? Engine.MuteDb : 0);
                GrValue.Text = lv.Paused ? "❚❚" : "—";
            }
            else
            {
                double gr = on ? lv.GrDb : 0;
                GrMeter.Dimmed = lv.GateClosed;
                GrMeter.Push(gr);
                GrValue.Text = gr >= Engine.MuteDb - 0.5 ? Loc.T("Mute") : gr < 0.05 ? "0.0" : $"-{gr:0.0}";
            }
        }

        // ------------------------------------------------------------ actions
        void RefMode_Changed(object s, SelectionChangedEventArgs e)
        {
            if (_loading || RefModeCombo.SelectedItem is not ComboBoxItem it) return;
            W.RefMode = (SelectionMode)it.Tag; A.ApplyAndSave();
        }

        void DuckMode_Changed(object s, SelectionChangedEventArgs e)
        {
            if (_loading || DuckModeCombo.SelectedItem is not ComboBoxItem it) return;
            W.DuckSelMode = (SelectionMode)it.Tag; A.ApplyAndSave();
        }

        void ExtCheck_Click(object s, RoutedEventArgs e)
        {
            W.ExtEnabled = ExtCheck.IsChecked == true;
            ExtMeter.ThresholdEnabled = W.ExtEnabled;
            ExtValue.Opacity = W.ExtEnabled ? 1 : 0.4;
            ExtMeter.InvalidateVisual();
            A.ApplyAndSave();
        }

        void ModeDuck_Click(object s, RoutedEventArgs e) { W.Mode = DuckMode.Duck; A.ApplyAndSave(); }
        void ModePause_Click(object s, RoutedEventArgs e) { W.Mode = DuckMode.Pause; A.ApplyAndSave(); }
        void Power_Click(object s, RoutedEventArgs e) => A.SetEnabled(PowerBtn.IsChecked == true);
        void LangFr_Click(object s, RoutedEventArgs e) => A.SetLanguage("fr");
        void LangEn_Click(object s, RoutedEventArgs e) => A.SetLanguage("en");

        void Startup_Click(object s, RoutedEventArgs e)
        {
            A.Settings.StartWithWindows = StartupCheck.IsChecked == true;
            try { AutoStart.Set(A.Settings.StartWithWindows); } catch { }
            A.SaveSoon();
        }

        void Tile_Click(object sender, RoutedEventArgs e)
        {
            if ((sender as FrameworkElement)?.Tag is not TileVM t || !t.IsAdd) return;
            var list = t.IsRefSide ? W.RefPrograms : W.DuckPrograms;
            var picker = new ProgramPicker(list.Select(x => x.Exe)) { Owner = this };
            if (picker.ShowDialog() == true && picker.Selected != null)
            {
                foreach (var sel in picker.Selected)
                    if (!list.Any(x => x.Exe == sel.Exe)) list.Add(sel.ToRef());
                RebuildTiles();
                A.ApplyAndSave();
            }
        }

        void TileRemove_Click(object sender, RoutedEventArgs e)
        {
            if ((sender as FrameworkElement)?.Tag is not TileVM t || t.Ref == null) return;
            (t.IsRefSide ? W.RefPrograms : W.DuckPrograms).Remove(t.Ref);
            RebuildTiles();
            A.ApplyAndSave();
        }

        // ------------------------------------------------------------ presets
        void PresetCombo_SelectionChanged(object s, SelectionChangedEventArgs e)
        {
            if (_loading || PresetCombo.SelectedItem is not ComboBoxItem it) return;
            var name = (string)it.Tag;
            if (name == A.Settings.CurrentPreset) return;
            A.LoadPreset(name);
            LoadAll();
        }

        void SavePreset_Click(object s, RoutedEventArgs e)
        {
            var cur = A.CurrentPresetObj;
            if (cur == null) { NewPreset_Click(s, e); return; }
            var copy = W.Clone(); copy.Name = cur.Name;
            A.Settings.Presets[A.Settings.Presets.IndexOf(cur)] = copy;
            A.ApplyAndSave();
        }

        void NewPreset_Click(object s, RoutedEventArgs e)
        {
            var name = Dialogs.Prompt(this, Loc.T("New"), Loc.T("PresetNamePrompt"), "");
            if (string.IsNullOrWhiteSpace(name)) return;
            name = name.Trim();
            if (A.Settings.Presets.Any(p => p.Name.Equals(name, StringComparison.CurrentCultureIgnoreCase)))
            { Dialogs.Message(this, Loc.T("NameTaken")); return; }
            var p = W.Clone(); p.Name = name;
            A.Settings.Presets.Add(p);
            A.Settings.CurrentPreset = name;
            W.Name = name;
            A.ApplyAndSave();
        }

        void RenamePreset_Click(object s, RoutedEventArgs e)
        {
            var cur = A.CurrentPresetObj;
            if (cur == null) return;
            var name = Dialogs.Prompt(this, Loc.T("Rename"), Loc.T("PresetNamePrompt"), cur.Name);
            if (string.IsNullOrWhiteSpace(name)) return;
            name = name.Trim();
            if (name == cur.Name) return;
            if (A.Settings.Presets.Any(p => p != cur && p.Name.Equals(name, StringComparison.CurrentCultureIgnoreCase)))
            { Dialogs.Message(this, Loc.T("NameTaken")); return; }
            cur.Name = name;
            W.Name = name;
            A.Settings.CurrentPreset = name;
            A.ApplyAndSave();
        }

        void DeletePreset_Click(object s, RoutedEventArgs e)
        {
            var cur = A.CurrentPresetObj;
            if (cur == null) return;
            if (A.Settings.Presets.Count <= 1) { Dialogs.Message(this, Loc.T("LastPreset")); return; }
            if (!Dialogs.Confirm(this, string.Format(Loc.T("ConfirmDelete"), cur.Name))) return;
            A.Settings.Presets.Remove(cur);
            A.LoadPreset(A.Settings.Presets[0].Name);
            LoadAll();
        }

        // ------------------------------------------------------------ mises à jour
        void RefreshUpdate()
        {
            var u = A.Updater;
            if (u.Pending == null) { UpdateBanner.Visibility = Visibility.Collapsed; return; }
            UpdateBanner.Visibility = Visibility.Visible;
            if (u.Progress >= 0)
            {
                UpdateText.Text = string.Format(Loc.T("Updating"), u.Progress);
                UpdateBtn.IsEnabled = false;
            }
            else
            {
                UpdateText.Text = string.Format(Loc.T("UpdateAvailable"), u.PendingVersion);
                UpdateBtn.IsEnabled = true;
            }
        }

        async void Update_Click(object s, RoutedEventArgs e)
        {
            UpdateBtn.IsEnabled = false;
            if (!await A.Updater.Apply())
            {
                UpdateText.Text = Loc.T("UpdateFailed");
                UpdateBtn.IsEnabled = true;
            }
        }
    }
}
