using ForkCode.Services;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace ForkCode;

/// <summary>Tek satırlık giriş isteyen küçük modal (yeni dosya adı, satıra git vb.).</summary>
public static class Prompt
{
    public static string? Ask(Window owner, string title, string initial = "", string? hint = null)
    {
        var res = Application.Current.Resources;
        var box = new TextBox { Text = initial, Margin = new Thickness(0, 10, 0, hint is null ? 16 : 6), FontFamily = (FontFamily)res["MonoFont"], FontSize = 12.5 };
        var ok = new Button { Content = L.T("Tamam"), Style = (Style)res["Btn.Primary"], Padding = new Thickness(14, 6, 14, 6), IsDefault = true };
        var cancel = new Button { Content = L.T("Vazgeç"), Style = (Style)res["Btn.Outline"], Padding = new Thickness(14, 6, 14, 6), Margin = new Thickness(0, 0, 8, 0), IsCancel = true };
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        buttons.Children.Add(cancel);
        buttons.Children.Add(ok);
        var panel = new StackPanel();
        panel.Children.Add(new TextBlock { Text = title, FontSize = 13.5, FontWeight = FontWeights.SemiBold });
        panel.Children.Add(box);
        if (hint != null) panel.Children.Add(new TextBlock { Text = hint, FontSize = 11.5, Foreground = (Brush)res["Muted"], Margin = new Thickness(0, 0, 0, 14) });
        panel.Children.Add(buttons);

        var win = new Window
        {
            Owner = owner, Width = 420, SizeToContent = SizeToContent.Height, WindowStyle = WindowStyle.None, ResizeMode = ResizeMode.NoResize,
            WindowStartupLocation = WindowStartupLocation.CenterOwner, AllowsTransparency = true, Background = Brushes.Transparent,
            Foreground = (Brush)res["Text"], FontFamily = (FontFamily)res["UiFont"], ShowInTaskbar = false,
            Content = new Controls.GlassBorder
            {
                Background = (Brush)res["Float"], BorderBrush = (Brush)res["BorderStrong"], BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(20), Padding = new Thickness(20), Margin = new Thickness(16),
                Effect = new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 24, ShadowDepth = 6, Opacity = 0.4 },
                Child = panel,
            }
        };
        ok.Click += (_, _) => win.DialogResult = true;
        win.Loaded += (_, _) => { box.Focus(); box.SelectAll(); Controls.Anim.FadeIn((UIElement)win.Content, -10, 160, 0.92); };
        return win.ShowDialog() == true ? box.Text.Trim() : null;
    }
}
