namespace WindowsMemo.Models;

public sealed record AppSettings(int Version = 1, string DefaultPaper = "Butter", double NoteWidth = 320,
    double NoteHeight = 300, bool ShowListOnLaunch = true, string DefaultFontFamily = "맑은 고딕", NewNoteShortcut? NewNoteHotkey = null)
{
    internal static void Validate(AppSettings settings)
    {
        if (string.IsNullOrWhiteSpace(settings.DefaultFontFamily) || settings.DefaultFontFamily.Length > 200
            || settings.DefaultFontFamily.Any(char.IsControl)
            || settings.Version != 1 || !Views.NoteTheme.IsPaper(settings.DefaultPaper)
            || !double.IsFinite(settings.NoteWidth) || settings.NoteWidth is < 260 or > 1200
            || !double.IsFinite(settings.NoteHeight) || settings.NoteHeight is < 200 or > 1200
            || (settings.NewNoteHotkey is { } shortcut && !shortcut.IsValid))
            throw new System.IO.InvalidDataException("설정 값이 올바르지 않습니다.");
    }
}

public sealed record NewNoteShortcut(bool UseShift, int Letter)
{
    internal bool IsValid => Letter is >= 'A' and <= 'Z';
    internal string Label => $"Ctrl + {(UseShift ? "Shift" : "Alt")} + {(char)Letter}";
}
