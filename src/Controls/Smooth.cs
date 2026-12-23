using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using ForkCode.Services;

namespace ForkCode.Controls;

/// <summary>Uygulamadaki tüm ScrollViewer'larda tekerleği akıcı yapar (Ayarlar > Editör > Yumuşak kaydırma).</summary>
public static class SmoothScroll
{
    private sealed class State { public double Target, Last; public TimeSpan Time; public EventHandler? Tick; }

    private static readonly DependencyProperty StateProperty =
        DependencyProperty.RegisterAttached("State", typeof(State), typeof(SmoothScroll));

    public static void Register() =>
        EventManager.RegisterClassHandler(typeof(ScrollViewer), UIElement.MouseWheelEvent, new MouseWheelEventHandler(OnWheel));

    private static void OnWheel(object sender, MouseWheelEventArgs e)
    {
        var sv = (ScrollViewer)sender;
        // Öğe bazlı (sanallaştırılmış) listeler piksel piksel kaydırılamaz, onlar varsayılan davranışta kalır
        if (e.Handled || !Anim.Enabled || !AppSettings.Instance.SmoothScrolling || sv.CanContentScroll || sv.ScrollableHeight <= 0) return;
        e.Handled = true;

        var st = (State?)sv.GetValue(StateProperty);
        if (st is null) sv.SetValue(StateProperty, st = new State());
        double from = st.Tick != null ? st.Target : sv.VerticalOffset;
        st.Target = Math.Clamp(from - e.Delta * 0.8, 0, sv.ScrollableHeight);
        if (st.Tick != null) return;

        st.Last = sv.VerticalOffset;
        st.Time = TimeSpan.Zero;
        st.Tick = (_, a) =>
        {
            var now = ((RenderingEventArgs)a).RenderingTime;
            if (st.Time == now) return;
            double dt = st.Time == TimeSpan.Zero ? 16 : Math.Min(50, (now - st.Time).TotalMilliseconds);
            st.Time = now;
            double target = Math.Min(st.Target, sv.ScrollableHeight);
            // Başka biri kaydırdıysa (çubuk sürükleme, sohbetin sona yapışması) animasyonu bırak
            bool moved = Math.Abs(sv.VerticalOffset - st.Last) > 1.5;
            double next = sv.VerticalOffset + (target - sv.VerticalOffset) * (1 - Math.Exp(-dt / 75));
            bool done = Math.Abs(target - next) < 0.4;
            if (moved || !sv.IsVisible || done)
            {
                if (done && !moved) sv.ScrollToVerticalOffset(target);
                CompositionTarget.Rendering -= st.Tick;
                st.Tick = null;
                return;
            }
            st.Last = next;
            sv.ScrollToVerticalOffset(next);
        };
        CompositionTarget.Rendering += st.Tick;
    }
}

/// <summary>Görünür olunca yumuşakça belirir. Görünürlüğü kendisi değiştirmez, şablonlardaki trigger ve binding'lerle çalışır.</summary>
public static class Reveal
{
    public static readonly DependencyProperty OnProperty =
        DependencyProperty.RegisterAttached("On", typeof(bool), typeof(Reveal), new PropertyMetadata(false, OnChanged));

    public static bool GetOn(DependencyObject d) => (bool)d.GetValue(OnProperty);
    public static void SetOn(DependencyObject d, bool v) => d.SetValue(OnProperty, v);

    private static void OnChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is FrameworkElement el && (bool)e.NewValue)
            el.IsVisibleChanged += (_, a) => { if ((bool)a.NewValue && el.IsLoaded) Anim.Play(el, -8, 220, 1); };
    }
}
