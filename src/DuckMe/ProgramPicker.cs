using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace DuckMe
{
    /// <summary>Fenêtre « Ajouter un programme » : liste des programmes de l'ordinateur.</summary>
    public class ProgramPicker : Window
    {
        public List<CatalogEntry> Selected { get; private set; }

        readonly HashSet<string> _exclude;
        readonly ListBox _list;
        readonly TextBox _search;
        readonly TextBlock _status;
        List<CatalogEntry> _all = new();

        readonly bool _inputs;

        public ProgramPicker(IEnumerable<string> alreadyAdded, bool includeInputs = false)
        {
            _inputs = includeInputs;
            _exclude = new HashSet<string>(alreadyAdded ?? Enumerable.Empty<string>(), StringComparer.OrdinalIgnoreCase);
            Title = Loc.T("PickTitle");
            Width = 520; Height = 620;
            WindowStartupLocation = WindowStartupLocation.CenterOwner;
            ShowInTaskbar = false;
            ResizeMode = ResizeMode.CanResizeWithGrip;
            Background = (Brush)Application.Current.Resources["Bg2Brush"];
            Foreground = (Brush)Application.Current.Resources["TextBrush"];
            FontFamily = new FontFamily("Segoe UI");

            var root = new DockPanel { Margin = new Thickness(16) };

            _search = new TextBox { Margin = new Thickness(0, 0, 0, 10) };
            var searchWrap = new Grid();
            var ph = new TextBlock { Text = Loc.T("Search"), Foreground = Brushes.Gray, Margin = new Thickness(9, 5, 0, 0), IsHitTestVisible = false };
            searchWrap.Children.Add(_search);
            searchWrap.Children.Add(ph);
            _search.TextChanged += (s, e) => { ph.Visibility = _search.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed; Filter(); };
            DockPanel.SetDock(searchWrap, Dock.Top);
            root.Children.Add(searchWrap);

            var buttons = new DockPanel { Margin = new Thickness(0, 12, 0, 0) };
            var browse = new Button { Content = Loc.T("Browse"), Padding = new Thickness(12, 5, 12, 5) };
            browse.Click += Browse_Click;
            DockPanel.SetDock(browse, Dock.Left);
            buttons.Children.Add(browse);
            var right = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
            var cancel = new Button { Content = Loc.T("Cancel"), IsCancel = true, MinWidth = 90, Padding = new Thickness(12, 5, 12, 5) };
            var add = new Button { Content = Loc.T("Add"), IsDefault = true, MinWidth = 90, Margin = new Thickness(8, 0, 0, 0), Padding = new Thickness(12, 5, 12, 5), Style = (Style)Application.Current.Resources["AccentButton"] };
            add.Click += (s, e) => Accept();
            right.Children.Add(cancel); right.Children.Add(add);
            buttons.Children.Add(right);
            DockPanel.SetDock(buttons, Dock.Bottom);
            root.Children.Add(buttons);

            _status = new TextBlock { Text = Loc.T("Loading"), Foreground = Brushes.Gray, Margin = new Thickness(2, 0, 0, 6) };
            DockPanel.SetDock(_status, Dock.Top);
            root.Children.Add(_status);

            _list = new ListBox { SelectionMode = System.Windows.Controls.SelectionMode.Extended };
            ScrollViewer.SetHorizontalScrollBarVisibility(_list, ScrollBarVisibility.Disabled);
            _list.ItemTemplate = BuildTemplate();
            _list.MouseDoubleClick += (s, e) => { if (_list.SelectedItem != null) Accept(); };
            root.Children.Add(_list);

            Content = root;
            Loaded += async (s, e) => { _search.Focus(); await Load(); };
        }

        static DataTemplate BuildTemplate()
        {
            var t = new DataTemplate(typeof(CatalogEntry));
            var sp = new FrameworkElementFactory(typeof(StackPanel));
            sp.SetValue(StackPanel.OrientationProperty, Orientation.Horizontal);

            var grid = new FrameworkElementFactory(typeof(Grid));
            grid.SetValue(WidthProperty, 30.0); grid.SetValue(HeightProperty, 30.0);
            grid.SetValue(MarginProperty, new Thickness(0, 0, 10, 0));
            var letterBg = new FrameworkElementFactory(typeof(Border));
            letterBg.SetValue(Border.BackgroundProperty, new SolidColorBrush(Color.FromRgb(0x4A, 0x4A, 0x4A)));
            letterBg.SetValue(Border.CornerRadiusProperty, new CornerRadius(5));
            var letter = new FrameworkElementFactory(typeof(TextBlock));
            letter.SetBinding(TextBlock.TextProperty, new System.Windows.Data.Binding("Initial"));
            letter.SetValue(HorizontalAlignmentProperty, HorizontalAlignment.Center);
            letter.SetValue(VerticalAlignmentProperty, VerticalAlignment.Center);
            letter.SetValue(TextBlock.FontWeightProperty, FontWeights.SemiBold);
            letterBg.AppendChild(letter);
            grid.AppendChild(letterBg);
            var img = new FrameworkElementFactory(typeof(Image));
            img.SetBinding(Image.SourceProperty, new System.Windows.Data.Binding("Icon"));
            img.SetValue(RenderOptions.BitmapScalingModeProperty, BitmapScalingMode.HighQuality);
            grid.AppendChild(img);
            sp.AppendChild(grid);

            var texts = new FrameworkElementFactory(typeof(StackPanel));
            texts.SetValue(VerticalAlignmentProperty, VerticalAlignment.Center);
            var name = new FrameworkElementFactory(typeof(TextBlock));
            name.SetBinding(TextBlock.TextProperty, new System.Windows.Data.Binding("Name"));
            name.SetValue(TextBlock.FontSizeProperty, 13.5);
            texts.AppendChild(name);
            var sub = new FrameworkElementFactory(typeof(TextBlock));
            sub.SetBinding(TextBlock.TextProperty, new System.Windows.Data.Binding("Sub"));
            sub.SetValue(TextBlock.FontSizeProperty, 11.0);
            sub.SetValue(TextBlock.ForegroundProperty, Brushes.Gray);
            texts.AppendChild(sub);
            sp.AppendChild(texts);

            t.VisualTree = sp;
            return t;
        }

        sealed class Row
        {
            public CatalogEntry E { get; init; }
            public string Name => E.Name;
            public string Initial => E.Initial;
            public ImageSource Icon { get; init; }
            public string Sub { get; init; }
        }

        async Task Load()
        {
            var sessions = App.Instance.Engine.Sessions;
            _all = await Task.Run(() =>
            {
                var l = ProgramCatalog.Build(sessions).Where(e => !_exclude.Contains(e.Exe)).ToList();
                if (_inputs) l.InsertRange(0, ProgramCatalog.Inputs().Where(e => !_exclude.Contains(e.Exe)));
                foreach (var e in l) e.Icon = ProgramCatalog.GetIcon(e.Path, e.Exe, e.IconPath);
                return l;
            });
            _status.Text = "";
            _status.Visibility = Visibility.Collapsed;
            Filter();
        }

        void Filter()
        {
            var q = _search.Text.Trim();
            var rows = _all
                .Where(e => q.Length == 0 || e.Name.Contains(q, StringComparison.CurrentCultureIgnoreCase) || e.Exe.Contains(q, StringComparison.OrdinalIgnoreCase))
                .Select(e => new Row
                {
                    E = e,
                    Icon = e.Icon,
                    Sub = e.IsInput ? Loc.T("AudioInput")
                        : (e.Playing ? Loc.T("Playing") + "  ·  " : e.Running ? Loc.T("Running") + "  ·  " : "") + (e.Exe.StartsWith("#") ? "" : e.Exe),
                })
                .ToList();
            _list.ItemsSource = rows;
        }

        void Browse_Click(object s, RoutedEventArgs e)
        {
            var dlg = new Microsoft.Win32.OpenFileDialog { Filter = "Programme (*.exe)|*.exe", Title = Loc.T("PickTitle") };
            if (dlg.ShowDialog(this) == true)
            {
                Selected = new List<CatalogEntry> { ProgramCatalog.FromFile(dlg.FileName) };
                DialogResult = true;
            }
        }

        void Accept()
        {
            var sel = _list.SelectedItems.Cast<Row>().Select(r => r.E).ToList();
            if (sel.Count == 0) return;
            Selected = sel;
            DialogResult = true;
        }
    }
}
