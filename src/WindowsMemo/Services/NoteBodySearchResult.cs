namespace WindowsMemo.Services;

internal sealed record NoteBodySearchResult(IReadOnlySet<Guid> Matches, int Unreadable, int Backups);
