using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace ForkCode.Controls;

/// <summary>Yumuşak geçiş yardımcıları. Ayarlardan animasyon kapatılırsa hepsi anında uygulanır.</summary>
public static class Anim
{
    public static bool Enabled { get; set; } = true;

    private static readonly IEasingFunction Ease = new QuinticEase { EasingMode = EasingMode.EaseOut };
    /// <summary>Hedefi hafifçe aşıp geri oturan yay.</summary>
    private static readonly IEasingFunction Spring = new BackEase { EasingMode = EasingMode.EaseOut, Amplitude = 0.3 };

    /// <summary>Opaklık 0→1; kayma ve ölçek hafif yaylanarak oturur.</summary>
    public static void FadeIn(UIElement el, double fromY = 6, int ms = 180, double fromScale = 1)
    {
        el.Visibility = Visibility.Visible;
        Play(el, fromY, ms, fromScale);
    }

    /// <summary>FadeIn'in görünürlüğe dokunmayan hali.</summary>
    public static void Play(UIElement el, double fromY, int ms, double fromScale)
    {
        if (!Enabled) { el.BeginAnimation(UIElement.OpacityProperty, null); el.Opacity = 1; return; }
        var tg = new TransformGroup();
        var scale = new ScaleTransform(fromScale, fromScale);
        var tt = new TranslateTransform(0, fromY);
        tg.Children.Add(scale);
        tg.Children.Add(tt);
        el.RenderTransform = tg;
        el.RenderTransformOrigin = new Point(0.5, 0);
        var d = TimeSpan.FromMilliseconds(ms * 1.5);
        var ds = TimeSpan.FromMilliseconds(ms * 2.4); // yay opaklıktan daha uzun sürer
        el.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0, 1, d) { EasingFunction = Ease });
        tt.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(fromY, 0, ds) { EasingFunction = Spring });
        if (fromScale != 1)
        {
            scale.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(fromScale, 1, ds) { EasingFunction = Spring });
            scale.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(fromScale, 1, ds) { EasingFunction = Spring });
        }
    }

    /// <summary>Elemanı ortasından ölçekle (buton basma / bırakma).</summary>
    public static void Scale(FrameworkElement el, double to, int ms, bool spring)
    {
        if (el.RenderTransform is not ScaleTransform st || st.IsFrozen)
        {
            if (!Enabled) return;
            el.RenderTransformOrigin = new Point(0.5, 0.5);
            el.RenderTransform = st = new ScaleTransform(1, 1);
        }
        if (!Enabled)
        {
            st.BeginAnimation(ScaleTransform.ScaleXProperty, null);
            st.BeginAnimation(ScaleTransform.ScaleYProperty, null);
            return;
        }
        var a = new DoubleAnimation(to, TimeSpan.FromMilliseconds(ms))
        {
            EasingFunction = spring ? new BackEase { EasingMode = EasingMode.EaseOut, Amplitude = 0.9 } : Ease,
        };
        st.BeginAnimation(ScaleTransform.ScaleXProperty, a);
        st.BeginAnimation(ScaleTransform.ScaleYProperty, a);
    }

    public static void FadeOut(UIElement el, int ms = 120, Action? done = null)
    {
        if (!Enabled) { el.Visibility = Visibility.Collapsed; done?.Invoke(); return; }
        var a = new DoubleAnimation(el.Opacity, 0, TimeSpan.FromMilliseconds(ms)) { EasingFunction = Ease };
        a.Completed += (_, _) =>
        {
            el.BeginAnimation(UIElement.OpacityProperty, null);
            el.Opacity = 1;
            el.Visibility = Visibility.Collapsed;
            done?.Invoke();
        };
        el.BeginAnimation(UIElement.OpacityProperty, a);
    }

    private static readonly Dictionary<DependencyObject, (EventHandler Tick, double To)> Running = new();

    /// <summary>Boyutun oturacağı değer: animasyon sürüyorsa hedefi, yoksa şu anki değeri.</summary>
    public static double Settled(DependencyObject def) => Running.TryGetValue(def, out var r)
        ? r.To
        : ((GridLength)def.GetValue(def is ColumnDefinition ? ColumnDefinition.WidthProperty : RowDefinition.HeightProperty)).Value;

    /// <summary>Grid sütun/satır boyutunu değiştir (panel aç/kapa): açılırken hafif yaylanır, kapanırken düz kayar.</summary>
    public static void Length(DependencyObject def, double to, int ms = 460)
    {
        var prop = def is ColumnDefinition ? ColumnDefinition.WidthProperty : RowDefinition.HeightProperty;
        if (Running.Remove(def, out var old)) CompositionTarget.Rendering -= old.Tick;
        double from = ((GridLength)def.GetValue(prop)).Value;
        if (!Enabled || Math.Abs(from - to) < 0.5) { def.SetValue(prop, new GridLength(to)); return; }

        double s = to > from ? 0.5 : 0; // aşma miktarı
        var start = DateTime.Now;
        EventHandler? tick = null;
        tick = (_, _) =>
        {
            double t = Math.Min(1, (DateTime.Now - start).TotalMilliseconds / ms), u = t - 1;
            double e = 1 + (s + 1) * u * u * u + s * u * u;
            def.SetValue(prop, new GridLength(t >= 1 ? to : Math.Max(0, from + (to - from) * e)));
            if (t >= 1) { CompositionTarget.Rendering -= tick; Running.Remove(def); }
        };
        Running[def] = (tick, to);
        CompositionTarget.Rendering += tick;
    }
}
