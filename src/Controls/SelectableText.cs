using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;

namespace ForkCode.Controls;

/// <summary>
/// TextBlock gibi davranan ama fareyle seçilip kopyalanabilen metin (salt okunur RichTextBox).
/// Inlines/LineHeight TextBlock'la aynı kullanılır; fare tekerleği sohbet listesine geçer.
/// </summary>
public sealed class SelectableText : RichTextBox
{
    private readonly Paragraph _para = new() { Margin = new Thickness(0) };

    public SelectableText()
    {
        IsReadOnly = true;
        IsReadOnlyCaretVisible = false;
        IsDocumentEnabled = true;
        Background = Brushes.Transparent;
        BorderThickness = new Thickness(0);
        Padding = new Thickness(0);
        FocusVisualStyle = null;
        Cursor = Cursors.IBeam;
        SetResourceReference(SelectionBrushProperty, "Accent");
        SetResourceReference(FontFamilyProperty, "UiFont");
        Document = new FlowDocument(_para) { PagePadding = new Thickness(0) };
        // Şablon: sadece içerik; kaydırma çubuğu yok
        Template = (ControlTemplate)System.Windows.Markup.XamlReader.Parse(
            "<ControlTemplate TargetType=\"RichTextBox\" xmlns=\"http://schemas.microsoft.com/winfx/2006/xaml/presentation\" xmlns:x=\"http://schemas.microsoft.com/winfx/2006/xaml\">" +
            "<ScrollViewer x:Name=\"PART_ContentHost\" Focusable=\"False\" VerticalScrollBarVisibility=\"Disabled\" HorizontalScrollBarVisibility=\"Disabled\"/></ControlTemplate>");
        ContextMenu = new ContextMenu { Items = { new MenuItem { Command = ApplicationCommands.Copy, Header = "Kopyala" } } };
    }

    public InlineCollection Inlines => _para.Inlines;
    public BlockCollection Blocks => Document.Blocks;

    public double LineHeight { get => Document.LineHeight; set => Document.LineHeight = value; }

    // Tekerlek: kendi kaydırması yok, üstteki sohbet listesine ilet
    protected override void OnPreviewMouseWheel(MouseWheelEventArgs e)
    {
        if (e.Handled) return;
        e.Handled = true;
        if (VisualTreeHelper.GetParent(this) is UIElement parent)
            parent.RaiseEvent(new MouseWheelEventArgs(e.MouseDevice, e.Timestamp, e.Delta) { RoutedEvent = MouseWheelEvent, Source = this });
    }
}
