using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using WindowsMemo.Services;

namespace WindowsMemo.Views;

// Paint over the editor, including selection highlighting. Revealing never changes the saved document.
internal sealed class PrivateTextCover(RichTextBox editor) : FrameworkElement
{
    internal bool Revealed { get; set; }
    protected override void OnRender(DrawingContext drawing)
    {
        if (Revealed || editor.Document is null) return;
        drawing.PushClip(new RectangleGeometry(new Rect(RenderSize)));
        foreach (var run in PrivateText.Runs(editor.Document).Where(PrivateText.IsMarked))
        {
            for (var position = run.ContentStart; position.CompareTo(run.ContentEnd) < 0;)
            {
                var next = position.GetNextInsertionPosition(LogicalDirection.Forward);
                if (next is null) break;
                Rect first = position.GetCharacterRect(LogicalDirection.Forward);
                Rect last = next.GetCharacterRect(LogicalDirection.Backward);
                if (!first.IsEmpty && !last.IsEmpty && first.Bottom >= 0 && first.Top <= ActualHeight)
                {
                    var rect = new Rect(Math.Min(first.Left, last.Left), first.Top,
                        Math.Max(4, Math.Abs(last.Left - first.Left)), first.Height);
                    drawing.DrawRectangle(NoteTheme.Ink, null, rect);
                }
                position = next;
            }
        }
        drawing.Pop();
    }
}
