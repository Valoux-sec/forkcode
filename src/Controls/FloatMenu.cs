using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;

namespace ForkCode.Controls;

/// <summary>Yumuşak açılan, gölgeli açılır kart (model seçici, mod seçici, geçmiş). Popup olduğu için WebView2'nin üstünde de görünür.</summary>
public static class FloatMenu
{
    private static Brush Res(string k) => (Brush)Application.Current.Resources[k];
    private static Geometry Icon(string k) => (Geometry)Application.Current.Resources[k];

    public static Popup Show(FrameworkElement target, FrameworkElement content, PlacementMode placement, double width, double hOffset = 0, double vOffset = 0)
    {
        var card = new GlassBorder
        {
            Width = width, CornerRadius = new CornerRadius(18), BorderThickness = new Thickness(1), Padding = new Thickness(6),
            Margin = new Thickness(10), Child = content,
            Effect = new DropShadowEffect { BlurRadius = 28, ShadowDepth = 8, Opacity = 0.42, Color = Colors.Black },
        };
        card.SetResourceReference(Border.BackgroundProperty, "Float");
        card.SetResourceReference(Border.BorderBrushProperty, "BorderStrong");
        card.SetResourceReference(TextElement.ForegroundProperty, "Text");
        card.SetResourceReference(Control.FontFamilyProperty, "UiFont");
        Themes.UiText.ApplyRendering(card, Services.AppSettings.Instance);

        var popup = new Popup
        {
            PlacementTarget = target, Placement = placement, AllowsTransparency = true, StaysOpen = false, Child = card,
            HorizontalOffset = hOffset - 10, VerticalOffset = placement == PlacementMode.Top ? vOffset + 6 : vOffset - 6,
            PopupAnimation = PopupAnimation.None,
        };
        popup.Opened += (_, _) => Anim.FadeIn(card, placement == PlacementMode.Top ? 12 : -12, 170, 0.92);
        popup.IsOpen = true;
        return popup;
    }

    /// <summary>Kart başlığı: küçük büyük harfli etiket.</summary>
    public static TextBlock Header(string text, Thickness? margin = null)
    {
        var t = new TextBlock { Text = text, FontSize = 10.5, FontWeight = FontWeights.SemiBold, Margin = margin ?? new Thickness(8, 6, 8, 4) };
        t.SetResourceReference(TextBlock.ForegroundProperty, "Subtle");
        return t;
    }

    public static Border Divider() => new() { Height = 1, Margin = new Thickness(2, 5, 2, 5), Background = Res("Border") };

    /// <summary>Tıklanabilir satır: sol görsel + başlık (+ alt yazı) + sağ yazı + seçili işareti.</summary>
    public static Button Row(FrameworkElement? left, string title, string? sub, string? right, bool selected, Action click, double height = 0)
    {
        var dock = new DockPanel { LastChildFill = true };
        if (selected)
        {
            var chk = new IconView { Data = Icon("I.Check"), Size = 13, Margin = new Thickness(8, 0, 0, 0) };
            chk.SetResourceReference(IconView.ForegroundProperty, "Accent");
            DockPanel.SetDock(chk, Dock.Right);
            dock.Children.Add(chk);
        }
        if (!string.IsNullOrEmpty(right))
        {
            var rt = new TextBlock { Text = right, FontSize = 11, Margin = new Thickness(10, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis, MaxWidth = 170 };
            rt.SetResourceReference(TextBlock.ForegroundProperty, "Subtle");
            DockPanel.SetDock(rt, Dock.Right);
            dock.Children.Add(rt);
        }
        if (left != null)
        {
            left.Margin = new Thickness(0, 0, 10, 0);
            left.VerticalAlignment = sub == null ? VerticalAlignment.Center : VerticalAlignment.Top;
            DockPanel.SetDock(left, Dock.Left);
            dock.Children.Add(left);
        }
        var texts = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        texts.Children.Add(new TextBlock { Text = title, FontSize = 12.5, TextTrimming = TextTrimming.CharacterEllipsis });
        if (!string.IsNullOrEmpty(sub))
        {
            var st = new TextBlock { Text = sub, FontSize = 11, TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(0, 1, 0, 0) };
            st.SetResourceReference(TextBlock.ForegroundProperty, "Muted");
            texts.Children.Add(st);
        }
        dock.Children.Add(texts);

        var b = new Button
        {
            Content = dock, HorizontalContentAlignment = HorizontalAlignment.Stretch, Padding = new Thickness(8, 6, 8, 6),
            BorderThickness = new Thickness(0), Cursor = Cursors.Hand,
        };
        if (height > 0) b.MinHeight = height;
        b.SetResourceReference(FrameworkElement.StyleProperty, "Btn.Row");
        if (selected) b.SetResourceReference(Control.BackgroundProperty, "Hover");
        b.Click += (_, _) => click();
        return b;
    }

    /// <summary>Katlanır grup başlığı; içerik ilk açılışta üretilir (yüzlerce model için hızlı kalsın).</summary>
    public static StackPanel Group(FrameworkElement? left, string title, string? badge, bool expanded, Func<FrameworkElement> build, double indent = 0, Action<bool>? onToggle = null)
    {
        var root = new StackPanel();
        var chev = new IconView { Data = Icon("I.ChevronRight"), Size = 12, Margin = new Thickness(0, 0, 6, 0), RenderTransformOrigin = new Point(0.5, 0.5) };
        var rot = new RotateTransform(expanded ? 90 : 0);
        chev.RenderTransform = rot;
        chev.SetResourceReference(IconView.ForegroundProperty, "Subtle");

        var dock = new DockPanel();
        if (badge != null)
        {
            var bd = new Border { CornerRadius = new CornerRadius(8), Padding = new Thickness(6, 0, 6, 1), VerticalAlignment = VerticalAlignment.Center };
            bd.SetResourceReference(Border.BackgroundProperty, "Surface");
            var bt = new TextBlock { Text = badge, FontSize = 10.5 };
            bt.SetResourceReference(TextBlock.ForegroundProperty, "Muted");
            bd.Child = bt;
            DockPanel.SetDock(bd, Dock.Right);
            dock.Children.Add(bd);
        }
        dock.Children.Add(chev);
        if (left != null) { left.Margin = new Thickness(0, 0, 9, 0); dock.Children.Add(left); }
        dock.Children.Add(new TextBlock { Text = title, FontSize = 12.5, FontWeight = FontWeights.Medium, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis });

        var head = new Button { Content = dock, HorizontalContentAlignment = HorizontalAlignment.Stretch, Padding = new Thickness(6 + indent, 6, 8, 6), BorderThickness = new Thickness(0) };
        head.SetResourceReference(FrameworkElement.StyleProperty, "Btn.Row");
        var body = new ContentControl { Visibility = Visibility.Collapsed, Focusable = false };
        root.Children.Add(head);
        root.Children.Add(body);

        void SetOpen(bool open, bool animate)
        {
            if (open && body.Content is null) body.Content = build();
            if (animate && Anim.Enabled)
                rot.BeginAnimation(RotateTransform.AngleProperty, new DoubleAnimation(open ? 90 : 0, TimeSpan.FromMilliseconds(150)) { EasingFunction = new CubicEase() });
            else rot.Angle = open ? 90 : 0;
            if (open) { if (animate) Anim.FadeIn(body, -4, 150); else body.Visibility = Visibility.Visible; }
            else body.Visibility = Visibility.Collapsed;
        }
        bool isOpen = expanded;
        SetOpen(expanded, false);
        head.Click += (_, _) => { isOpen = !isOpen; SetOpen(isOpen, true); onToggle?.Invoke(isOpen); };
        return root;
    }
}
