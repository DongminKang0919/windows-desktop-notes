using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Interop;

namespace WindowsMemo.Views;

public partial class NoteView : UserControl, IDisposable
{
    public const int MaxCharacters = 100_000;
    private bool _disposed;
    private bool _rollingBack;
    private int _textLength;
    private bool _saveNeedsAttention;
    private PrivateTextCover? _privateCover;
    private Button? _revealButton;
    private HwndSource? _inputSource;
    private MenuItem? _collapseItem;
    public string Paper { get; private set; } = "Butter";
    public bool IsCollapsed { get; private set; }
    public string CustomTitle { get; private set; } = "";
    private NoteTitleWindow? _titleWindow;
    public static readonly DependencyProperty NoteTitleProperty = DependencyProperty.Register(nameof(NoteTitle), typeof(string), typeof(NoteView), new PropertyMetadata("메모"));
    public string NoteTitle { get => (string)GetValue(NoteTitleProperty); private set => SetValue(NoteTitleProperty, value); }
    public event EventHandler? AppearanceChanged;
    public event EventHandler? ArchiveRequested;
    public event EventHandler? ArchiveListRequested;
    public event EventHandler? DocumentChanged;
    public event EventHandler? SaveRequested;
    public event EventHandler? CloseRequested;
    public event EventHandler? NewRequested;
    public event EventHandler? TrashRequested;
    public event EventHandler? ListRequested;
    public event EventHandler? ReconnectRequested;
    public event EventHandler? SettingsRequested;
    public event EventHandler<Vector>? MoveRequested;
    public event EventHandler<Vector>? ResizeRequested;
    public RichTextBox TextEditor => Editor;

    public NoteView()
    {
        InitializeComponent();
        DataObject.AddPastingHandler(Editor, OnPasting);
        DataObject.AddCopyingHandler(Editor, OnCopying);
        BuildMenu();
        BuildFormattingToolbar();
        Editor.SelectionChanged += OnSelectionChanged;
        _privateCover = new PrivateTextCover(Editor) { IsHitTestVisible = false };
        Grid.SetRow(_privateCover, 1);
        Body.Children.Add(_privateCover);
        Editor.LayoutUpdated += OnEditorLayoutUpdated;
        Editor.LostKeyboardFocus += (_, _) => HidePrivateText();
        CommandManager.AddPreviewExecutedHandler(Editor, OnClipboardCommand);
        Loaded += OnLoaded;
        Unloaded += OnUnloaded;
        PreviewKeyDown += OnViewKeyDown;
        RefreshTitle();
    }

    public void SetSaveStatus(string text, bool canRetry)
    {
        _saveNeedsAttention = canRetry;
        if (_collapseItem is not null)
        {
            _collapseItem.IsEnabled = !canRetry;
            _collapseItem.ToolTip = canRetry ? "저장에 성공한 뒤 메모를 접을 수 있습니다." : null;
        }
        SaveLabel.Text = text;
        SaveLabel.Visibility = canRetry ? Visibility.Visible : Visibility.Collapsed;
        SaveButton.Visibility = canRetry ? Visibility.Visible : Visibility.Collapsed;
        if (canRetry && IsCollapsed) SetCollapsed(false);
    }
    private void Save_OnClick(object sender, RoutedEventArgs e) => SaveRequested?.Invoke(this, EventArgs.Empty);

    public void SetMode(string text) { ModeLabel.Text = text; ModeLabel.Visibility = Visibility.Visible; }
    public void SetRecoveryMode(string text, bool canRetry)
    {
        SetMode(text);
        ModeLabel.Visibility = canRetry ? Visibility.Visible : Visibility.Collapsed;
        if (canRetry && IsCollapsed) SetCollapsed(false);
        ReconnectButton.Visibility = canRetry ? Visibility.Visible : Visibility.Collapsed;
    }
    public void RequestClose() => CloseRequested?.Invoke(this, EventArgs.Empty);

    public bool InsertPlainText(string text)
    {
        if (_disposed) throw new ObjectDisposedException(nameof(NoteView));
        if (!CanInsert(text.Length))
        {
            NoticeLabel.Text = "메모는 최대 100,000자까지 입력할 수 있습니다.";
            return false;
        }
        Editor.Selection.Text = text;
        Editor.CaretPosition = Editor.Selection.End;
        return true;
    }

    private bool CanInsert(int length) => length <= MaxCharacters &&
        _textLength
        - Editor.Selection.Text.Length + length <= MaxCharacters;

    private void OnPasting(object sender, DataObjectPastingEventArgs e)
    {
        e.CancelCommand();
        if (!e.SourceDataObject.GetDataPresent(DataFormats.UnicodeText, false))
        {
            NoticeLabel.Text = "텍스트만 붙여넣을 수 있습니다.";
            return;
        }
        if (e.SourceDataObject.GetData(DataFormats.UnicodeText, false) is string text)
            InsertPlainText(text);
    }

    private void Editor_OnPreviewTextInput(object sender, TextCompositionEventArgs e)
    {
        if (!CanInsert(e.Text.Length))
        {
            e.Handled = true;
            NoticeLabel.Text = "입력 한도를 초과했습니다.";
        }
    }

    private void Editor_OnTextChanged(object sender, TextChangedEventArgs e)
    {
        if (_rollingBack || Editor is null || NoticeLabel is null) return;
        string text = new TextRange(Editor.Document.ContentStart, Editor.Document.ContentEnd).Text;
        if (text.Length > MaxCharacters && Editor.CanUndo)
        {
            _rollingBack = true;
            try { Editor.Undo(); }
            finally { _rollingBack = false; }
            text = new TextRange(Editor.Document.ContentStart, Editor.Document.ContentEnd).Text;
            NoticeLabel.Text = "입력 한도를 초과하여 마지막 변경을 취소했습니다.";
        }
        else NoticeLabel.Text = "";
        RefreshTitle(text);
        DocumentChanged?.Invoke(this, EventArgs.Empty);
    }

    private readonly Dictionary<ToggleButton, (DependencyProperty Property, object Value)> _formatToggles = new();

    private void BuildFormattingToolbar()
    {
        void Add(string glyph, string label, Action action, DependencyProperty? property = null, object? value = null,
            Brush? color = null, TextDecorationCollection? decoration = null)
        {
            ButtonBase button = property is null ? new Button() : new ToggleButton();
            button.Content = new TextBlock { Text = glyph, FontWeight = glyph == "B" ? FontWeights.Bold : FontWeights.Normal,
                FontStyle = glyph == "I" ? FontStyles.Italic : FontStyles.Normal, TextDecorations = decoration,
                Foreground = color ?? NoteTheme.Ink, HorizontalAlignment = HorizontalAlignment.Center };
            button.Width = 28; button.Height = 28; button.MinHeight = 28; button.Padding = new Thickness(0);
            button.Margin = new Thickness(0, 0, 0, 2);
            button.ToolTip = label;
            System.Windows.Automation.AutomationProperties.SetName(button, label);
            button.Click += (_, _) => { action(); RefreshFormattingState(); };
            if (button is ToggleButton toggle)
            {
                toggle.Style = (Style)FindResource("FormattingToggle");
                _formatToggles.Add(toggle, (property!, value!));
            }
            FormattingToolbar.Children.Add(button);
        }
        Add("B", "굵게 (Ctrl+B)", ToggleBold, TextElement.FontWeightProperty, FontWeights.Bold);
        Add("I", "기울임 (Ctrl+I)", ToggleItalic, TextElement.FontStyleProperty, FontStyles.Italic);
        Add("U", "밑줄 (Ctrl+U)", ToggleUnderline, Inline.TextDecorationsProperty, TextDecorationLocation.Underline,
            decoration: TextDecorations.Underline);
        Add("S", "취소선", ToggleStrikethrough, Inline.TextDecorationsProperty, TextDecorationLocation.Strikethrough,
            decoration: TextDecorations.Strikethrough);
        Add("A", "기본 글자색", () => ApplyColor(NoteTheme.Ink));
        Add("A", "빨강", () => ApplyColor(Brushes.Firebrick), color: Brushes.Firebrick);
        Add("A", "파랑", () => ApplyColor(Brushes.RoyalBlue), color: Brushes.RoyalBlue);
        Add("•", "글머리 목록", ToggleBullets);
        Add("1.", "번호 목록", ToggleNumbering);
        Add("</>", "코드 블록 추가 / 제거", ToggleCodeBlock);
        Add("복사", "현재 코드 블록 복사", CopyCodeBlock);
        Add("가림", "선택한 부분 가리기 / 해제", TogglePrivateSelection);
        _revealButton = new Button { Content = "눌러 보기", Padding = new Thickness(0), Width = 70, Height = 28, MinHeight = 28,
            ToolTip = "누르고 있는 동안 가린 내용 보기 (키보드: Space 누르기)", Margin = new Thickness(0, 0, 0, 2) };
        System.Windows.Automation.AutomationProperties.SetName(_revealButton, "누르고 있는 동안 가린 내용 보기");
        _revealButton.PreviewMouseLeftButtonDown += (_, e) =>
        {
            _revealButton.Focus();
            if (_revealButton.CaptureMouse()) RevealPrivateText();
            e.Handled = true;
        };
        _revealButton.PreviewMouseLeftButtonUp += (_, e) => { HidePrivateText(); _revealButton.ReleaseMouseCapture(); e.Handled = true; };
        _revealButton.LostMouseCapture += (_, _) => HidePrivateText();
        _revealButton.MouseLeave += (_, _) => { HidePrivateText(); _revealButton.ReleaseMouseCapture(); };
        _revealButton.PreviewKeyDown += (_, e) => { if (e.Key == Key.Space && !e.IsRepeat) { RevealPrivateText(); e.Handled = true; } };
        _revealButton.PreviewKeyUp += (_, e) => { if (e.Key == Key.Space) { HidePrivateText(); e.Handled = true; } };
        _revealButton.LostKeyboardFocus += (_, _) => HidePrivateText();
        _revealButton.IsEnabledChanged += (_, _) => { if (!_revealButton.IsEnabled) HidePrivateText(); };
        FormattingToolbar.Children.Add(_revealButton);
    }
    private void OnSelectionChanged(object sender, RoutedEventArgs e)
    {
        HidePrivateText();
        RefreshFormattingState();
    }
    private void OnEditorLayoutUpdated(object? sender, EventArgs e) => _privateCover?.InvalidateVisual();
    internal void RevealPrivateText()
    {
        if (_privateCover is null || !IsEnabled) return;
        _privateCover.Revealed = true; _privateCover.InvalidateVisual();
    }
    internal void HidePrivateText()
    {
        if (_privateCover is null) return;
        _privateCover.Revealed = false; _privateCover.InvalidateVisual();
    }
    public void TogglePrivateSelection()
    {
        if (Editor.Selection.IsEmpty) { NoticeLabel.Text = "가릴 부분을 먼저 드래그해 선택하세요."; return; }
        var selected = Services.PrivateText.Runs(Editor.Document).Where(r => r.ContentStart.CompareTo(Editor.Selection.End) < 0
            && r.ContentEnd.CompareTo(Editor.Selection.Start) > 0).ToArray();
        bool marked = selected.Length > 0 && selected.All(Services.PrivateText.IsMarked);
        Editor.Selection.ApplyPropertyValue(TextElement.BackgroundProperty, marked ? Brushes.Transparent : Services.PrivateText.Marker);
        HidePrivateText(); RefreshTitle(); Editor.Focus();
    }
    private static readonly Brush CodeBackground = new SolidColorBrush(Color.FromRgb(235, 238, 241));
    public void ToggleCodeBlock()
    {
        var paragraphs = new List<Paragraph>();
        var seen = new HashSet<Paragraph>();
        var end = Editor.Selection.IsEmpty ? Editor.CaretPosition : Editor.Selection.End.GetInsertionPosition(LogicalDirection.Backward);
        for (var pointer = Editor.Selection.Start; pointer is not null && pointer.CompareTo(end) <= 0;
            pointer = pointer.GetNextContextPosition(LogicalDirection.Forward))
            if (pointer.Paragraph is { } paragraph && seen.Add(paragraph)) paragraphs.Add(paragraph);
        if (paragraphs.Count == 0 && Editor.CaretPosition.GetInsertionPosition(LogicalDirection.Forward)?.Paragraph is { } current)
            paragraphs.Add(current);
        bool remove = paragraphs.Count > 0 && paragraphs.All(p => p.Background is SolidColorBrush b && b.Color == ((SolidColorBrush)CodeBackground).Color);
        Editor.BeginChange();
        try
        {
            foreach (var paragraph in paragraphs)
            {
                paragraph.Background = remove ? Brushes.Transparent : CodeBackground;
                paragraph.FontFamily = remove ? Editor.Document.FontFamily : new FontFamily("Consolas");
                paragraph.Padding = remove ? new Thickness(0) : new Thickness(8, 2, 8, 2);
                paragraph.Margin = remove ? new Thickness(0, 0, 0, 8) : new Thickness(0);
                paragraph.BorderThickness = new Thickness(0);
            }
        }
        finally { Editor.EndChange(); }
        Editor.Focus();
    }
    public void CopyCodeBlock()
    {
        string? text = CurrentCodeBlockText();
        if (text is null) return;
        try { Clipboard.SetText(text); }
        catch (System.Runtime.InteropServices.COMException) { NoticeLabel.Text = "클립보드를 사용 중입니다. 다시 복사하세요."; }
    }
    internal string? CurrentCodeBlockText()
    {
        var paragraph = Editor.Selection.Start.GetInsertionPosition(LogicalDirection.Forward)?.Paragraph
            ?? Editor.CaretPosition.GetInsertionPosition(LogicalDirection.Backward)?.Paragraph;
        static bool Code(Block? block) => block is Paragraph p && p.Background is SolidColorBrush b && b.Color == ((SolidColorBrush)CodeBackground).Color;
        if (!Code(paragraph)) { NoticeLabel.Text = "복사할 코드 블록 안을 먼저 클릭하세요."; return null; }
        var first = paragraph!;
        var last = paragraph!;
        while (Code(first.PreviousBlock)) first = (Paragraph)first.PreviousBlock;
        while (Code(last.NextBlock)) last = (Paragraph)last.NextBlock;
        if (HasPrivateText(first.ContentStart, last.ContentEnd))
        { NoticeLabel.Text = "가린 내용이 포함된 코드는 가림을 해제한 후 복사하세요."; return null; }
        string text = new TextRange(first.ContentStart, last.ContentEnd).Text;
        return text.EndsWith("\r\n", StringComparison.Ordinal) ? text[..^2] : text;
    }
    private bool HasPrivateText(TextPointer start, TextPointer end) => Services.PrivateText.Runs(Editor.Document).Any(r =>
        Services.PrivateText.IsMarked(r) && r.ContentStart.CompareTo(end) < 0 && r.ContentEnd.CompareTo(start) > 0);
    private void OnClipboardCommand(object sender, ExecutedRoutedEventArgs e)
    {
        if ((e.Command == ApplicationCommands.Copy || e.Command == ApplicationCommands.Cut)
            && HasPrivateText(Editor.Selection.Start, Editor.Selection.End))
        { e.Handled = true; NoticeLabel.Text = "가린 내용은 가림을 해제한 후 복사하거나 잘라내세요."; }
    }
    private void OnCopying(object sender, DataObjectCopyingEventArgs e)
    {
        if (!HasPrivateText(Editor.Selection.Start, Editor.Selection.End)) return;
        e.CancelCommand();
        NoticeLabel.Text = "가린 내용은 가림을 해제한 후 복사하세요.";
    }
    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        if (_inputSource is not null) return;
        _inputSource = PresentationSource.FromVisual(this) as HwndSource;
        _inputSource?.AddHook(OnWindowMessage);
    }
    private void OnUnloaded(object sender, RoutedEventArgs e)
    {
        HidePrivateText();
        _inputSource?.RemoveHook(OnWindowMessage); _inputSource = null;
    }
    private IntPtr OnWindowMessage(IntPtr hwnd, int message, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (message == 0x0008 || (message == 0x001C && wParam == IntPtr.Zero)
            || (message == 0x0006 && (wParam.ToInt64() & 0xffff) == 0)) HidePrivateText();
        return IntPtr.Zero;
    }
    private void RefreshFormattingState()
    {
        foreach (var (toggle, format) in _formatToggles)
        {
            object current = Editor.Selection.GetPropertyValue(format.Property);
            toggle.IsChecked = format.Value is TextDecorationLocation location
                ? current is TextDecorationCollection decorations && decorations.Any(d => d.Location == location)
                : Equals(current, format.Value);
        }
    }
    public void SetDefaultFont(string family)
    {
        var font = new FontFamily(family);
        Editor.FontFamily = font;
        Editor.Document.FontFamily = font;
    }
    public void ToggleItalic() => Execute(EditingCommands.ToggleItalic);
    public void ToggleUnderline() => Execute(EditingCommands.ToggleUnderline);
    public void ToggleStrikethrough()
    {
        var decorations = (Editor.Selection.GetPropertyValue(Inline.TextDecorationsProperty) as TextDecorationCollection)?.Clone()
            ?? new TextDecorationCollection();
        var strikes = decorations.Where(d => d.Location == TextDecorationLocation.Strikethrough).ToArray();
        if (strikes.Length > 0) foreach (var strike in strikes) decorations.Remove(strike);
        else decorations.Add(TextDecorations.Strikethrough[0]);
        Editor.Selection.ApplyPropertyValue(Inline.TextDecorationsProperty, decorations);
        Editor.Focus();
    }
    public void ToggleBold() => Execute(EditingCommands.ToggleBold);
    public void ToggleBullets() => Execute(EditingCommands.ToggleBullets);
    public void ToggleNumbering() => Execute(EditingCommands.ToggleNumbering);
    public void ApplyColor(Brush color)
    {
        Editor.Selection.ApplyPropertyValue(TextElement.ForegroundProperty, color);
        Editor.Focus();
    }
    private void Execute(RoutedUICommand command)
    {
        Editor.Focus();
        if (command.CanExecute(null, Editor)) command.Execute(null, Editor);
    }
    private void Bold_OnClick(object sender, RoutedEventArgs e) => ToggleBold();
    private void Black_OnClick(object sender, RoutedEventArgs e) => ApplyColor(Brushes.Black);
    private void Red_OnClick(object sender, RoutedEventArgs e) => ApplyColor(Brushes.Firebrick);
    private void Blue_OnClick(object sender, RoutedEventArgs e) => ApplyColor(Brushes.RoyalBlue);
    private void Bullets_OnClick(object sender, RoutedEventArgs e) => ToggleBullets();
    private void Numbering_OnClick(object sender, RoutedEventArgs e) => ToggleNumbering();
    private void Trash_OnClick(object sender, RoutedEventArgs e) => TrashRequested?.Invoke(this, EventArgs.Empty);
    private void New_OnClick(object sender, RoutedEventArgs e) => NewRequested?.Invoke(this, EventArgs.Empty);
    private void List_OnClick(object sender, RoutedEventArgs e) => ListRequested?.Invoke(this, EventArgs.Empty);
    private void Close_OnClick(object sender, RoutedEventArgs e) => RequestClose();
    private void Reconnect_OnClick(object sender, RoutedEventArgs e) => ReconnectRequested?.Invoke(this, EventArgs.Empty);
    private void MoveGrip_OnDragDelta(object sender, DragDeltaEventArgs e) => MoveRequested?.Invoke(this, new Vector(e.HorizontalChange, e.VerticalChange));
    private void ResizeGrip_OnDragDelta(object sender, DragDeltaEventArgs e) => ResizeRequested?.Invoke(this, new Vector(e.HorizontalChange, e.VerticalChange));

    public void SetPaper(string paper)
    {
        if (!NoteTheme.IsPaper(paper)) throw new ArgumentException("지원하지 않는 종이색입니다.", nameof(paper));
        if (Paper == paper) return;
        Paper = paper; PaperBorder.Background = NoteTheme.Paper(paper);
        AppearanceChanged?.Invoke(this, EventArgs.Empty);
    }
    public void SetCollapsed(bool collapsed)
    {
        // Keep the failure message and retry action reachable until a successful save.
        if (collapsed && _saveNeedsAttention) return;
        if (IsCollapsed == collapsed) return;
        IsCollapsed = collapsed;
        Body.Visibility = Footer.Visibility = collapsed ? Visibility.Collapsed : Visibility.Visible;
        AppearanceChanged?.Invoke(this, EventArgs.Empty);
    }
    public void RefreshTitle() => RefreshTitle(new TextRange(Editor.Document.ContentStart, Editor.Document.ContentEnd).Text);
    public void SetCustomTitle(string title)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ArgumentNullException.ThrowIfNull(title);
        string value = title.Trim();
        if (!Services.NoteTitleSummary.IsValidCustomTitle(value)) throw new ArgumentException("제목은 줄바꿈 없이 80자 이내로 입력하세요.", nameof(title));
        if (CustomTitle == value) return;
        CustomTitle = value;
        RefreshTitle();
        AppearanceChanged?.Invoke(this, EventArgs.Empty);
    }
    private void Title_OnClick(object sender, RoutedEventArgs e) => EditTitle();
    private void EditTitle()
    {
        if (_disposed) return;
        if (_titleWindow is not null) { _titleWindow.Activate(); return; }
        var dialog = new NoteTitleWindow(CustomTitle);
        var owner = Window.GetWindow(this);
        if (owner is not null) dialog.Owner = owner;
        _titleWindow = dialog;
        try { if (dialog.ShowDialog() == true && !_disposed) SetCustomTitle(dialog.Value); }
        finally { _titleWindow = null; }
    }
    private void RefreshTitle(string text)
    {
        _textLength = text.Length;
        NoteTitle = CustomTitle.Length > 0 ? CustomTitle : Services.NoteTitleSummary.FromDocument(Editor.Document);
        Placeholder.Visibility = text.AsSpan().Trim().IsEmpty ? Visibility.Visible : Visibility.Collapsed;
    }
    private void Header_OnMouseDown(object sender, MouseButtonEventArgs e)
    { if (e.ClickCount == 2) { SetCollapsed(!IsCollapsed); e.Handled = true; } }
    private void More_OnClick(object sender, RoutedEventArgs e) => OpenMenu();
    private void OpenMenu()
    {
        if (MoreButton.ContextMenu is not { } menu) return;
        menu.PlacementTarget = MoreButton; menu.Placement = PlacementMode.Bottom; menu.IsOpen = true;
    }
    private void OnViewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.F2) { EditTitle(); e.Handled = true; }
        if (e.SystemKey == Key.M && Keyboard.Modifiers.HasFlag(ModifierKeys.Alt)) { OpenMenu(); e.Handled = true; }
    }
    private void BuildMenu()
    {
        var menu = new ContextMenu { FontFamily = NoteTheme.Font, FontSize = NoteTheme.BodySize };
        MenuItem Item(string text, Action action, string? glyph = null)
        {
            var item = new MenuItem { Header = text, MinHeight = NoteTheme.ToolSize };
            if (glyph is not null) item.Icon = new TextBlock { Text = glyph, FontSize = 16 };
            item.Click += (_, _) => action(); return item;
        }
        menu.Items.Add(Item("새 메모", () => NewRequested?.Invoke(this, EventArgs.Empty), "+"));
        menu.Items.Add(Item("제목 변경… (F2)", EditTitle, "✎"));
        menu.Items.Add(Item("설정…", () => SettingsRequested?.Invoke(this, EventArgs.Empty), "⚙"));
        menu.Items.Add(Item("체크리스트 추가 / 제거", ToggleChecklist, "☐"));
        menu.Items.Add(Item("완료 체크 / 해제 (Ctrl+Enter)", ToggleChecklistDone, "☑"));
        menu.Items.Add(Item("현재 시각 삽입", () =>
        {
            SetCollapsed(false);
            InsertPlainText(DateTime.Now.ToString("HH:mm", System.Globalization.CultureInfo.InvariantCulture));
            Editor.Focus();
        }));
        var colors = new MenuItem { Header = "종이색", MinHeight = NoteTheme.ToolSize };
        foreach (var (name, value) in new[] { ("버터", "Butter"), ("세이지", "Sage"), ("피치", "Peach") })
        {
            var item = Item(name, () => SetPaper(value));
            item.Icon = new Border { Width = 16, Height = 16, Background = NoteTheme.Paper(value), CornerRadius = new CornerRadius(3) };
            colors.Items.Add(item);
        }
        menu.Items.Add(colors);
        _collapseItem = Item("접기 / 펼치기 (상단 더블클릭)", () => SetCollapsed(!IsCollapsed), "−");
        ToolTipService.SetShowOnDisabled(_collapseItem, true);
        menu.Items.Add(_collapseItem);
        var archive = Item("보관하기", () => ArchiveRequested?.Invoke(this, EventArgs.Empty));
        archive.Icon = new System.Windows.Shapes.Path { Data = Geometry.Parse("M1,3 L15,3 15,6 1,6 Z M3,6 L3,14 13,14 13,6 M6,9 L10,9"), Stroke = NoteTheme.Ink, StrokeThickness = 1.3, Width = 17, Height = 17 };
        menu.Items.Add(archive);
        menu.Items.Add(new Separator());
        var formatting = new MenuItem { Header = "글자 서식", MinHeight = NoteTheme.ToolSize };
        formatting.Items.Add(Item("굵게 (Ctrl+B)", ToggleBold));
        formatting.Items.Add(Item("기울임 (Ctrl+I)", ToggleItalic));
        formatting.Items.Add(Item("밑줄 (Ctrl+U)", ToggleUnderline));
        formatting.Items.Add(Item("취소선", ToggleStrikethrough));
        formatting.Items.Add(Item("기본 글자색", () => ApplyColor(NoteTheme.Ink)));
        formatting.Items.Add(Item("빨강", () => ApplyColor(Brushes.Firebrick)));
        formatting.Items.Add(Item("파랑", () => ApplyColor(Brushes.RoyalBlue)));
        formatting.Items.Add(Item("글머리 목록", ToggleBullets));
        formatting.Items.Add(Item("번호 목록", ToggleNumbering));
        menu.Items.Add(formatting);
        menu.Items.Add(Item("메모 목록", () => ListRequested?.Invoke(this, EventArgs.Empty)));
        menu.Items.Add(Item("보관함", () => ArchiveListRequested?.Invoke(this, EventArgs.Empty)));
        menu.Items.Add(Item("숨기기", RequestClose));
        menu.Items.Add(Item("휴지통으로 이동", () => TrashRequested?.Invoke(this, EventArgs.Empty)));
        MoreButton.ContextMenu = menu;
    }
    private static bool Checklist(Paragraph paragraph)
    {
        string prefix = MarkerRange(paragraph, 2).Text;
        return prefix is "☐ " or "☑ ";
    }
    private static TextRange MarkerRange(Paragraph paragraph, int characters)
    {
        var start = paragraph.ContentStart.GetInsertionPosition(LogicalDirection.Forward);
        var end = start;
        for (int i = 0; i < characters; i++) end = end.GetNextInsertionPosition(LogicalDirection.Forward) ?? paragraph.ContentEnd;
        return new TextRange(start, end);
    }
    public void ToggleChecklist()
    {
        var paragraph = Editor.CaretPosition.Paragraph;
        if (paragraph is null) return;
        Editor.BeginChange();
        try
        {
            if (Checklist(paragraph))
            {
                if (paragraph.Inlines.FirstInline is Run run && (run.Text.StartsWith("☐ ", StringComparison.Ordinal) || run.Text.StartsWith("☑ ", StringComparison.Ordinal)))
                    run.Text = run.Text[2..];
                else MarkerRange(paragraph, 2).Text = "";
            }
            else if (CanInsert(2))
            {
                if (paragraph.Inlines.FirstInline is { } first) paragraph.Inlines.InsertBefore(first, new Run("☐ "));
                else paragraph.Inlines.Add(new Run("☐ "));
            }
        }
        finally { Editor.EndChange(); }
        Editor.Focus();
    }
    public void ToggleChecklistDone()
    {
        var paragraph = Editor.CaretPosition.Paragraph;
        if (paragraph is null || !Checklist(paragraph)) return;
        if (paragraph.Inlines.FirstInline is Run run && run.Text.Length > 0)
            run.Text = (run.Text[0] == '☑' ? "☐" : "☑") + run.Text[1..];
        else
        {
            var marker = MarkerRange(paragraph, 1);
            marker.Text = marker.Text == "☑" ? "☐" : "☑";
        }
        Editor.Focus();
    }
    private void Editor_OnPreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter && Keyboard.Modifiers == ModifierKeys.Control) { ToggleChecklistDone(); e.Handled = true; }
        else if (e.Key == Key.Enter && Keyboard.Modifiers == ModifierKeys.None && Editor.Selection.IsEmpty
            && Editor.CaretPosition.Paragraph is { } paragraph && Checklist(paragraph))
        {
            if (!CanInsert(4)) { e.Handled = true; return; }
            Editor.BeginChange();
            try { EditingCommands.EnterParagraphBreak.Execute(null, Editor); ToggleChecklist(); }
            finally { Editor.EndChange(); }
            e.Handled = true;
        }
    }
    private void Editor_OnMouseDown(object sender, MouseButtonEventArgs e)
    {
        var point = e.GetPosition(Editor);
        var pointer = Editor.GetPositionFromPoint(point, false);
        if (pointer?.Paragraph is not { } paragraph || !Checklist(paragraph)) return;
        var start = paragraph.ContentStart.GetInsertionPosition(LogicalDirection.Forward);
        var rect = start.GetCharacterRect(LogicalDirection.Forward);
        double right = MarkerRange(paragraph, 1).End.GetCharacterRect(LogicalDirection.Backward).Right + 2;
        if (point.X >= rect.Left && point.X <= right && point.Y >= rect.Top && point.Y <= rect.Bottom)
        { Editor.CaretPosition = start; ToggleChecklistDone(); e.Handled = true; }
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _titleWindow?.Close(); _titleWindow = null;
        DataObject.RemovePastingHandler(Editor, OnPasting);
        DataObject.RemoveCopyingHandler(Editor, OnCopying);
        PreviewKeyDown -= OnViewKeyDown;
        Editor.SelectionChanged -= OnSelectionChanged;
        Editor.LayoutUpdated -= OnEditorLayoutUpdated;
        CommandManager.RemovePreviewExecutedHandler(Editor, OnClipboardCommand);
        Loaded -= OnLoaded; Unloaded -= OnUnloaded;
        OnUnloaded(this, new RoutedEventArgs());
        HidePrivateText();
        _revealButton?.ReleaseMouseCapture();
        _formatToggles.Clear();
        if (MoreButton.ContextMenu is { } menu) { menu.IsOpen = false; menu.Items.Clear(); MoreButton.ContextMenu = null; }
        _collapseItem = null;
        AppearanceChanged = null;
        ArchiveRequested = null;
        ArchiveListRequested = null;
        DocumentChanged = null;
        SaveRequested = null;
        CloseRequested = null;
        NewRequested = null;
        TrashRequested = null;
        ListRequested = null;
        ReconnectRequested = null;
        SettingsRequested = null;
        MoveRequested = null;
        ResizeRequested = null;
    }
}
