using System.Windows;
using System.Windows.Documents;
using System.Windows.Media;
using FontFamily = System.Windows.Media.FontFamily;

namespace JOI.App.Views;

/// <summary>
/// Lightweight markdown → FlowDocument renderer (bold, italic, inline code,
/// code blocks, headings, bullet/numbered lists, links, blockquotes, hr).
/// Monochrome only — no colors beyond the fixed palette.
/// </summary>
public static class MarkdownRenderer
{
    private static readonly FontWeight HeaderWeight = FontWeights.SemiBold;
    private static readonly FontFamily Mono = new("Cascadia Mono, Consolas, monospace");

    public static FlowDocument Render(string? markdown)
    {
        var doc = new FlowDocument
        {
            Background = Brushes.Transparent,
            FontFamily = new FontFamily("Segoe UI"),
            FontSize = 13,
            Foreground = new SolidColorBrush(Color.FromRgb(0xDA, 0xDA, 0xDA)),
            LineHeight = 19,
            PagePadding = new Thickness(0)
        };

        if (string.IsNullOrWhiteSpace(markdown))
        {
            doc.Blocks.Add(new Paragraph(new Run(" ")));
            return doc;
        }

        var lines = markdown.Replace("\r\n", "\n").Split('\n');
        var i = 0;
        while (i < lines.Length)
        {
            var line = lines[i];

            // Fenced code block
            if (line.TrimStart().StartsWith("```", StringComparison.Ordinal))
            {
                var sb = new System.Text.StringBuilder();
                i++;
                while (i < lines.Length && !lines[i].TrimStart().StartsWith("```", StringComparison.Ordinal))
                {
                    sb.AppendLine(lines[i]);
                    i++;
                }
                i++; // closing fence
                doc.Blocks.Add(new Paragraph(new Run(sb.ToString().TrimEnd('\n')))
                {
                    FontFamily = Mono,
                    FontSize = 12,
                    Background = new SolidColorBrush(Color.FromRgb(0x17, 0x17, 0x17)),
                    BorderBrush = new SolidColorBrush(Color.FromRgb(0x29, 0x29, 0x29)),
                    BorderThickness = new Thickness(1),
                    Padding = new Thickness(10, 8, 10, 8),
                    Margin = new Thickness(0, 6, 0, 6)
                });
                continue;
            }

            if (string.IsNullOrWhiteSpace(line)) { i++; continue; }

            // Heading
            var hashes = 0;
            while (hashes < line.Length && line[hashes] == '#') hashes++;
            if (hashes > 0 && hashes <= 6 && line.Length > hashes && line[hashes] == ' ')
            {
                var level = Math.Min(hashes, 4);
                var heading = new Paragraph
                {
                    FontSize = level switch { 1 => 20, 2 => 17, 3 => 15, _ => 14 },
                    FontWeight = HeaderWeight,
                    Foreground = new SolidColorBrush(Color.FromRgb(0xF2, 0xF2, 0xF2)),
                    Margin = new Thickness(0, level == 1 ? 4 : 10, 0, 4)
                };
                heading.Inlines.AddRange(ParseInlines(line[(hashes + 1)..]));
                doc.Blocks.Add(heading);
                i++;
                continue;
            }

            // Horizontal rule
            if (System.Text.RegularExpressions.Regex.IsMatch(line.Trim(), @"^(-{3,}|\*{3,}|_{3,})$"))
            {
                doc.Blocks.Add(new Paragraph
                {
                    BorderBrush = new SolidColorBrush(Color.FromRgb(0x29, 0x29, 0x29)),
                    BorderThickness = new Thickness(0, 0, 0, 1),
                    Margin = new Thickness(0, 8, 0, 8)
                });
                i++;
                continue;
            }

            // Blockquote
            if (line.StartsWith('>') )
            {
                var quoted = new System.Text.StringBuilder();
                while (i < lines.Length && lines[i].StartsWith('>'))
                {
                    quoted.AppendLine(lines[i].TrimStart('>').TrimStart());
                    i++;
                }
                var quote = new Paragraph
                {
                    BorderBrush = new SolidColorBrush(Color.FromRgb(0x3A, 0x3A, 0x3A)),
                    BorderThickness = new Thickness(3, 0, 0, 0),
                    Padding = new Thickness(10, 2, 0, 2),
                    Margin = new Thickness(0, 4, 0, 4),
                    FontStyle = FontStyles.Italic
                };
                quote.Inlines.AddRange(ParseInlines(quoted.ToString().TrimEnd('\n')));
                doc.Blocks.Add(quote);
                continue;
            }

            // Bullet list
            if (IsBullet(line))
            {
                var list = new List { MarkerStyle = TextMarkerStyle.Disc, Margin = new Thickness(0, 2, 0, 2) };
                while (i < lines.Length && IsBullet(lines[i]))
                {
                    var itemText = System.Text.RegularExpressions.Regex.Replace(lines[i], @"^\s*([-*+]|\d+\.)\s+", "");
                    var itemPara = new Paragraph { Margin = new Thickness(0) };
                    itemPara.Inlines.AddRange(ParseInlines(itemText));
                    list.ListItems.Add(new ListItem(itemPara));
                    i++;
                }
                doc.Blocks.Add(list);
                continue;
            }

            // Paragraph (merge consecutive plain lines)
            var para = new System.Text.StringBuilder(line);
            i++;
            while (i < lines.Length &&
                   !string.IsNullOrWhiteSpace(lines[i]) &&
                   !IsBullet(lines[i]) &&
                   !lines[i].TrimStart().StartsWith("```") &&
                   !(lines[i].Length > 0 && lines[i][0] == '#') &&
                   !lines[i].StartsWith('>'))
            {
                para.Append(' ').Append(lines[i].Trim());
                i++;
            }
            var plain = new Paragraph { Margin = new Thickness(0, 2, 0, 2) };
            plain.Inlines.AddRange(ParseInlines(para.ToString()));
            doc.Blocks.Add(plain);
        }

        return doc;
    }

    private static bool IsBullet(string line) =>
        System.Text.RegularExpressions.Regex.IsMatch(line, @"^\s*([-*+]|\d+\.)\s+");

    /// <summary>Parses **bold**, *italic*, `code`, [text](url) into inlines.</summary>
    private static IEnumerable<Inline> ParseInlines(string text)
    {
        var pattern = @"(\*\*\*(.+?)\*\*\*|\*\*(.+?)\*\*|\*(.+?)\*|`([^`]+)`|\[([^\]]+)\]\(([^)\s]+)\))";
        var last = 0;
        foreach (System.Text.RegularExpressions.Match m in
                 System.Text.RegularExpressions.Regex.Matches(text, pattern))
        {
            if (m.Index > last) yield return new Run(text[last..m.Index]);

            if (m.Groups[2].Success)
            {
                yield return new Bold(new Run(m.Groups[2].Value));
            }
            else if (m.Groups[3].Success)
            {
                yield return new Bold(new Run(m.Groups[3].Value));
            }
            else if (m.Groups[4].Success)
            {
                yield return new Italic(new Run(m.Groups[4].Value));
            }
            else if (m.Groups[5].Success)
            {
                yield return new Run(m.Groups[5].Value)
                {
                    FontFamily = Mono,
                    FontSize = 12,
                    Background = new SolidColorBrush(Color.FromRgb(0x17, 0x17, 0x17))
                };
            }
            else if (m.Groups[6].Success)
            {
                var link = new Hyperlink(new Run(m.Groups[6].Value))
                {
                    Foreground = new SolidColorBrush(Color.FromRgb(0xF2, 0xF2, 0xF2)),
                    TextDecorations = TextDecorations.Underline
                };
                if (Uri.TryCreate(m.Groups[7].Value, UriKind.Absolute, out var uri) &&
                    (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps))
                {
                    link.Click += (_, _) =>
                    {
                        try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(uri.AbsoluteUri) { UseShellExecute = true }); }
                        catch { /* ignore */ }
                    };
                }
                yield return link;
            }
            last = m.Index + m.Length;
        }
        if (last < text.Length) yield return new Run(text[last..]);
    }
}
