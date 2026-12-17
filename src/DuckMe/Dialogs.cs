using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace DuckMe
{
    /// <summary>Petites fenêtres sombres : saisie de texte, confirmation, message.</summary>
    public static class Dialogs
    {
        static Window Make(Window owner, string title, out StackPanel body, out StackPanel buttons)
        {
            var w = new Window
            {
                Title = title,
                Owner = owner,
                Width = 380,
                SizeToContent = SizeToContent.Height,
                WindowStartupLocation = owner != null ? WindowStartupLocation.CenterOwner : WindowStartupLocation.CenterScreen,
                ResizeMode = ResizeMode.NoResize,
                ShowInTaskbar = false,
                Background = (Brush)Application.Current.Resources["Bg2Brush"],
                Foreground = (Brush)Application.Current.Resources["TextBrush"],
                FontFamily = new FontFamily("Segoe UI"),
                WindowStyle = WindowStyle.ToolWindow,
            };
            var root = new StackPanel { Margin = new Thickness(20) };
            body = new StackPanel();
            buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 18, 0, 0) };
            root.Children.Add(body);
            root.Children.Add(buttons);
            w.Content = root;
            return w;
        }

        static Button Btn(string text, bool accent, bool isDefault, bool isCancel)
        {
            var b = new Button { Content = text, MinWidth = 90, Margin = new Thickness(8, 0, 0, 0), IsDefault = isDefault, IsCancel = isCancel, Padding = new Thickness(12, 5, 12, 5) };
            if (accent) b.Style = (Style)Application.Current.Resources["AccentButton"];
            return b;
        }

        public static string Prompt(Window owner, string title, string label, string initial)
        {
            var w = Make(owner, title, out var body, out var buttons);
            body.Children.Add(new TextBlock { Text = label, Margin = new Thickness(0, 0, 0, 8), FontSize = 13 });
            var tb = new TextBox { Text = initial ?? "" };
            body.Children.Add(tb);
            var ok = Btn(Loc.T("Ok"), true, true, false);
            var cancel = Btn(Loc.T("Cancel"), false, false, true);
            ok.Click += (s, e) => w.DialogResult = true;
            buttons.Children.Add(cancel);
            buttons.Children.Add(ok);
            w.Loaded += (s, e) => { tb.Focus(); tb.SelectAll(); };
            return w.ShowDialog() == true ? tb.Text : null;
        }

        public static bool Confirm(Window owner, string text)
        {
            var w = Make(owner, "Duck Me", out var body, out var buttons);
            body.Children.Add(new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap, FontSize = 13 });
            var yes = Btn(Loc.T("Yes"), true, true, false);
            var no = Btn(Loc.T("No"), false, false, true);
            yes.Click += (s, e) => w.DialogResult = true;
            buttons.Children.Add(no);
            buttons.Children.Add(yes);
            return w.ShowDialog() == true;
        }

        public static void Message(Window owner, string text)
        {
            var w = Make(owner, "Duck Me", out var body, out var buttons);
            body.Children.Add(new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap, FontSize = 13 });
            var ok = Btn(Loc.T("Ok"), true, true, true);
            ok.Click += (s, e) => w.DialogResult = true;
            buttons.Children.Add(ok);
            w.ShowDialog();
        }
    }
}
