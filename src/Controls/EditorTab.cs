using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using ForkCode.Models;
using ForkCode.Services;

namespace ForkCode.Controls;

/// <summary>
/// Bir dosya sekmesi. İçerik EditorHost'taki (WebView2) HTML editörde yaşar; burada başlık, kirli durumu ve disk işleri var.
/// </summary>
public sealed class EditorTab
{
    private readonly Ellipse _dot;
    private readonly Button _close;
    private readonly TextBlock _title;
    private bool _dirty;
    private bool _bom;

    public string Id { get; } = Guid.NewGuid().ToString("N");
    public string FilePath { get; private set; }
    public EditorHost Host { get; }
    public TabItem Tab { get; }
    public CursorInfo? Cursor { get; set; }
    public event Action<EditorTab>? CloseRequested;

    public EditorTab(string path, EditorHost host)
    {
        FilePath = path;
        Host = host;
        var bytes = File.ReadAllBytes(path);
        _bom = bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF;
        Host.Open(Id, path, Decode(bytes));

        var glyph = FileIcons.For(path);
        _title = new TextBlock { Text = System.IO.Path.GetFileName(path), VerticalAlignment = VerticalAlignment.Center, FontSize = 12.5 };
        _dot = new Ellipse { Width = 8, Height = 8, VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center, Visibility = Visibility.Collapsed };
        _dot.SetResourceReference(Shape.FillProperty, "Text");
        _close = new Button
        {
            Width = 20, Height = 20, Padding = new Thickness(0), ToolTip = "Kapat (Ctrl+W)",
            Content = new IconView { Data = (Geometry)Application.Current.FindResource("I.X"), Size = 12 },
        };
        _close.SetResourceReference(FrameworkElement.StyleProperty, "Btn.Icon");
        _close.Click += (_, _) => CloseRequested?.Invoke(this);

        var slot = new Grid { Width = 20, Margin = new Thickness(6, 0, -4, 0) };
        slot.Children.Add(_dot);
        slot.Children.Add(_close);

        var header = new StackPanel { Orientation = Orientation.Horizontal, ToolTip = path, Background = Brushes.Transparent };
        header.Children.Add(new IconView { Data = glyph.Icon, Foreground = glyph.Color, Size = 14, Margin = new Thickness(0, 0, 7, 0), VerticalAlignment = VerticalAlignment.Center });
        header.Children.Add(_title);
        header.Children.Add(slot);
        header.MouseDown += (_, e) => { if (e.ChangedButton == MouseButton.Middle) { CloseRequested?.Invoke(this); e.Handled = true; } };

        Tab = new TabItem { Header = header, Tag = this };
        Tab.MouseEnter += (_, _) => UpdateSlot();
        Tab.MouseLeave += (_, _) => UpdateSlot();
        UpdateSlot();
    }

    private static string Decode(byte[] bytes)
    {
        // UTF-8 (BOM'lu/BOM'suz) varsay; geçersizse sistem ANSI kod sayfasına düş.
        try { return new UTF8Encoding(false, true).GetString(bytes).TrimStart('﻿'); }
        catch (DecoderFallbackException)
        {
            Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
            return Encoding.GetEncoding(System.Globalization.CultureInfo.CurrentCulture.TextInfo.ANSICodePage).GetString(bytes);
        }
    }

    private void UpdateSlot()
    {
        bool hover = Tab?.IsMouseOver == true;
        bool showDot = _dirty && !hover;
        _dot.Visibility = showDot ? Visibility.Visible : Visibility.Collapsed;
        _close.Visibility = showDot ? Visibility.Collapsed : Visibility.Visible;
        _close.Opacity = hover || Tab?.IsSelected == true ? 1 : 0;
    }

    public bool IsDirty
    {
        get => _dirty;
        set { _dirty = value; UpdateSlot(); }
    }

    public void OnSelectionChanged() => UpdateSlot();

    public async Task SaveAsync()
    {
        var text = await Host.PrepareSaveAsync(Id);
        if (text is null) return;
        await File.WriteAllTextAsync(FilePath, text, new UTF8Encoding(_bom));
        Host.MarkSaved(Id);
        IsDirty = false;
    }

    /// <summary>Dosya diskte (agent tarafından) değiştiyse yeniden yükle. Değişiklik editörde Ctrl+Z ile geri alınabilir.</summary>
    public void ReloadFromDisk()
    {
        if (!File.Exists(FilePath)) return;
        var bytes = File.ReadAllBytes(FilePath);
        _bom = bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF;
        Host.SetText(Id, Decode(bytes), markSaved: true);
        IsDirty = false;
    }

    public void Rename(string newPath)
    {
        FilePath = newPath;
        _title.Text = System.IO.Path.GetFileName(newPath);
        Host.Rename(Id, newPath);
    }

    public void Dispose() => Host.Close(Id);
}
