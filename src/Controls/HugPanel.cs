using System.Windows;
using System.Windows.Controls;

namespace ForkCode.Controls;

/// <summary>
/// Yatay dizer ama ilk çocuk kısalabilir: önce diğerlerinin genişliği ayrılır, kalan yer ilk çocuğa verilir.
/// "dosya/yolu/uzun.cs +30 −12 ›" gibi satırlarda sayılar yolun hemen yanında durur, yer yetmezse yol "…" ile kısalır.
/// </summary>
public sealed class HugPanel : Panel
{
    protected override Size MeasureOverride(Size available)
    {
        double rest = 0, h = 0;
        for (int i = 1; i < InternalChildren.Count; i++)
        {
            var c = InternalChildren[i];
            c.Measure(new Size(double.PositiveInfinity, available.Height));
            rest += c.DesiredSize.Width;
            h = Math.Max(h, c.DesiredSize.Height);
        }
        if (InternalChildren.Count > 0)
        {
            var first = InternalChildren[0];
            first.Measure(new Size(Math.Max(0, available.Width - rest), available.Height));
            h = Math.Max(h, first.DesiredSize.Height);
            return new Size(Math.Min(available.Width, first.DesiredSize.Width + rest), h);
        }
        return new Size(0, h);
    }

    protected override Size ArrangeOverride(Size final)
    {
        double rest = 0;
        for (int i = 1; i < InternalChildren.Count; i++) rest += InternalChildren[i].DesiredSize.Width;
        double x = 0;
        for (int i = 0; i < InternalChildren.Count; i++)
        {
            var c = InternalChildren[i];
            double w = i == 0 ? Math.Min(c.DesiredSize.Width, Math.Max(0, final.Width - rest)) : c.DesiredSize.Width;
            c.Arrange(new Rect(x, 0, w, final.Height));
            x += w;
        }
        return final;
    }
}
