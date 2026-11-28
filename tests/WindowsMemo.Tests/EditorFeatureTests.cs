using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using WindowsMemo.Models;
using WindowsMemo.Services;
using WindowsMemo.Views;

namespace WindowsMemo.Tests;

internal static class EditorFeatureTests
{
    internal static void Run(Action<string, Action> check)
    {
        check("빠른 서식: 부분 선택 유지·밑줄/취소선 공존·도구 상태·RTF 왕복", () =>
        {
            using var view = new NoteView();
            using var source = new HwndSource(new HwndSourceParameters("editor tests", 420, 480) { WindowStyle = unchecked((int)0x80000000), TreatAsInputRoot = true });
            source.RootVisual = view;
            view.InsertPlainText("before selected after");
            Select(view, "selected");
            var toolbar = (WrapPanel)view.FindName("FormattingToolbar");
            var underline = toolbar.Children.OfType<ToggleButton>().Single(b => b.ToolTip.ToString()!.StartsWith("밑줄"));
            underline.Focus(); underline.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
            Assert(view.TextEditor.Selection.Text == "selected" && underline.IsChecked == true);
            view.ToggleStrikethrough();
            var decorations = (TextDecorationCollection)view.TextEditor.Selection.GetPropertyValue(Inline.TextDecorationsProperty);
            Assert(decorations.Any(d => d.Location == TextDecorationLocation.Underline));
            Assert(decorations.Any(d => d.Location == TextDecorationLocation.Strikethrough));
            view.ToggleStrikethrough();
            Assert(((TextDecorationCollection)view.TextEditor.Selection.GetPropertyValue(Inline.TextDecorationsProperty)).Count == 1);
            view.ApplyColor(Brushes.Firebrick);
            var copy = RtfDocumentCodec.Load(RtfDocumentCodec.Save(view.TextEditor.Document));
            Assert(PrivateText.Runs(copy).Any(r => r.Text.Contains("selected") && r.Foreground is SolidColorBrush b && b.Color == Colors.Firebrick));
            Assert(PrivateText.Runs(copy).Any(r => r.Text.Contains("before") && !Equals(r.Foreground, Brushes.Firebrick)));
            source.RootVisual = null;
        });
        check("코드 블록: 여러 줄·들여쓰기·WSL 명령 보존·복사 범위·RTF 왕복", () =>
        {
            using var view = new NoteView();
            const string code = "cd ~/project\r\n  printf '%s\\n' \"$HOME\"\r\n\twsl.exe -l -v";
            view.InsertPlainText(code); view.TextEditor.SelectAll(); view.ToggleCodeBlock();
            Assert(view.CurrentCodeBlockText() == code, "Code text: " + System.Text.Json.JsonSerializer.Serialize(view.CurrentCodeBlockText()));
            var copy = RtfDocumentCodec.Load(RtfDocumentCodec.Save(view.TextEditor.Document));
            Assert(PrivateText.Runs(copy).All(r => r.FontFamily.Source == "Consolas"));
            view.TextEditor.Document = copy;
            view.TextEditor.CaretPosition = copy.ContentStart;
            Assert(view.CurrentCodeBlockText() == code);
            view.TextEditor.SelectAll(); view.ToggleCodeBlock();
            Assert(view.CurrentCodeBlockText() is null);
        });
        check("부분 가림: 제목/미리보기 마스킹·원문과 RTF 보존·다시 열면 가림", () =>
        {
            using var view = new NoteView();
            view.InsertPlainText("user secret-123 suffix"); Select(view, "secret-123"); view.TogglePrivateSelection();
            Assert(!view.NoteTitle.Contains("secret-123") && view.NoteTitle.Contains("●"), view.NoteTitle + " / " + string.Join(";", PrivateText.Runs(view.TextEditor.Document).Select(r => $"{r.Text}:{r.Background}:{r.Parent.GetType().Name}")));
            Assert(PrivateText.DisplayText(view.TextEditor.Document).Contains("user ●●●●●●●●●● suffix"));
            byte[] saved = RtfDocumentCodec.Save(view.TextEditor.Document);
            var cover = ((Grid)view.FindName("Body")).Children.OfType<PrivateTextCover>().Single();
            Assert(!cover.Revealed); view.RevealPrivateText(); Assert(cover.Revealed);
            Assert(saved.SequenceEqual(RtfDocumentCodec.Save(view.TextEditor.Document)));
            view.HidePrivateText(); Assert(!cover.Revealed);
            using var reopened = new NoteView(); reopened.TextEditor.Document = RtfDocumentCodec.Load(saved); reopened.RefreshTitle();
            Assert(!reopened.NoteTitle.Contains("secret-123"));
            Assert(new TextRange(reopened.TextEditor.Document.ContentStart, reopened.TextEditor.Document.ContentEnd).Text.Contains("secret-123"));
            Select(reopened, "secret-123"); reopened.TogglePrivateSelection();
            Assert(reopened.NoteTitle.Contains("secret-123"));
        });
        check("누르고 보기: 키 해제·포커스 이탈·원문 복사 차단·가림 실행 취소", () =>
        {
            using var view = new NoteView();
            var toolbar = (WrapPanel)view.FindName("FormattingToolbar");
            var reveal = toolbar.Children.OfType<Button>().Single(b => Equals(b.Content, "눌러 보기"));
            using var source = new HwndSource(new HwndSourceParameters("privacy tests", 420, 480) { WindowStyle = unchecked((int)0x80000000), TreatAsInputRoot = true });
            source.RootVisual = view;
            view.InsertPlainText("hidden"); view.TextEditor.SelectAll(); view.TogglePrivateSelection();
            var cover = ((Grid)view.FindName("Body")).Children.OfType<PrivateTextCover>().Single();
            reveal.Focus();
            reveal.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice, source, 0, Key.Space) { RoutedEvent = Keyboard.PreviewKeyDownEvent });
            Assert(cover.Revealed);
            reveal.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice, source, 0, Key.Space) { RoutedEvent = Keyboard.PreviewKeyUpEvent });
            Assert(!cover.Revealed);
            view.RevealPrivateText(); view.TextEditor.Focus(); Assert(!cover.Revealed);
            ApplicationCommands.Copy.Execute(null, view.TextEditor);
            Assert(((TextBlock)view.FindName("NoticeLabel")).Text.Contains("가림을 해제"));
            view.TextEditor.Undo(); Assert(!PrivateText.Runs(view.TextEditor.Document).Any(PrivateText.IsMarked));
            source.RootVisual = null;
        });
        check("코드 블록 안 비밀: 복사 차단·코드 제거 후 가림 유지", () =>
        {
            using var view = new NoteView(); view.InsertPlainText("export TOKEN=secret");
            view.TextEditor.SelectAll(); view.ToggleCodeBlock(); Select(view, "secret"); view.TogglePrivateSelection();
            Assert(view.CurrentCodeBlockText() is null);
            view.ToggleCodeBlock(); Assert(PrivateText.Runs(view.TextEditor.Document).Any(PrivateText.IsMarked));
        });
    }
    private static void Select(NoteView view, string text)
    {
        var run = PrivateText.Runs(view.TextEditor.Document).First(r => r.Text.Contains(text, StringComparison.Ordinal));
        int offset = run.Text.IndexOf(text, StringComparison.Ordinal);
        var start = run.ContentStart.GetPositionAtOffset(offset)!;
        view.TextEditor.Selection.Select(start, start.GetPositionAtOffset(text.Length)!);
    }
    internal static void Render()
    {
        string directory = Path.Combine(AppContext.BaseDirectory, "editor-renders"); Directory.CreateDirectory(directory);
        using var view = new NoteView(); view.SetDefaultFont("Consolas");
        view.InsertPlainText("TOKEN=demo-secret\ncd ~/project\n  npm run dev");
        view.TextEditor.SelectAll(); view.ToggleCodeBlock(); Select(view, "demo-secret"); view.TogglePrivateSelection();
        foreach (var (width, height) in new[] { (320, 300), (260, 200), (480, 360) })
        {
            view.Measure(new Size(width, height)); view.Arrange(new Rect(0, 0, width, height)); view.UpdateLayout();
            NoteDesignTests.Save(view, width, height, 1.5, Path.Combine(directory, $"private-{width}.png"));
            Assert(view.TextEditor.ActualHeight >= 32, $"Editor too small at {width}: {view.TextEditor.ActualHeight}");
        }
        Console.WriteLine(directory);
    }
    private static void Assert(bool value, string? message = null) { if (!value) throw new InvalidOperationException(message ?? "Editor feature assertion failed."); }
}
