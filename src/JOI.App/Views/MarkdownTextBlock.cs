using System.Windows;
using System.Windows.Controls;

namespace JOI.App.Views;

/// <summary>FlowDocument host that re-renders when the markdown text changes.</summary>
public sealed class MarkdownTextBlock : FlowDocumentScrollViewer
{
    public static readonly DependencyProperty MarkdownProperty = DependencyProperty.Register(
        nameof(Markdown), typeof(string), typeof(MarkdownTextBlock),
        new PropertyMetadata(null, OnMarkdownChanged));

    public MarkdownTextBlock()
    {
        VerticalScrollBarVisibility = ScrollBarVisibility.Hidden;
        HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled;
        Background = System.Windows.Media.Brushes.Transparent;
        BorderThickness = new Thickness(0);
        Padding = new Thickness(0);
    }

    public string? Markdown
    {
        get => (string?)GetValue(MarkdownProperty);
        set => SetValue(MarkdownProperty, value);
    }

    private static void OnMarkdownChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        var control = (MarkdownTextBlock)d;
        control.Document = MarkdownRenderer.Render(e.NewValue as string);
    }
}
