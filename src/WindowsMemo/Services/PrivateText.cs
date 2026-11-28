using System.Windows.Documents;
using System.Windows.Media;

namespace WindowsMemo.Services;

// The reserved inline background survives RTF, edits, and undo without storing a second copy of the secret.
internal static class PrivateText
{
    internal static readonly Brush Marker = new SolidColorBrush(Color.FromRgb(225, 223, 254));
    internal static bool IsMarked(Run run)
    {
        for (System.Windows.DependencyObject? element = run; element is Inline inline; element = inline.Parent)
            if (inline.Background is SolidColorBrush brush) return brush.Color == ((SolidColorBrush)Marker).Color;
        return false;
    }

    internal static IEnumerable<Run> Runs(FlowDocument document) => Blocks(document.Blocks);
    private static IEnumerable<Run> Blocks(BlockCollection blocks)
    {
        foreach (var block in blocks)
        {
            if (block is Paragraph paragraph)
                foreach (var run in Inlines(paragraph.Inlines)) yield return run;
            else if (block is List list)
                foreach (var item in list.ListItems)
                    foreach (var run in Blocks(item.Blocks)) yield return run;
        }
    }
    private static IEnumerable<Run> Inlines(InlineCollection inlines)
    {
        foreach (var inline in inlines)
        {
            if (inline is Run run) yield return run;
            else if (inline is Span span)
                foreach (var child in Inlines(span.Inlines)) yield return child;
        }
    }
    internal static void Redact(FlowDocument document)
    {
        foreach (var run in Runs(document).Where(IsMarked).ToArray())
            run.Text = new string('●', run.Text.Length);
    }
    internal static string DisplayText(FlowDocument document)
    {
        // Work on a separate document so previews and search never modify the editor or undo history.
        if (!Runs(document).Any(IsMarked)) return new TextRange(document.ContentStart, document.ContentEnd).Text;
        var copy = RtfDocumentCodec.Load(RtfDocumentCodec.Save(document));
        Redact(copy);
        return new TextRange(copy.ContentStart, copy.ContentEnd).Text;
    }
}
