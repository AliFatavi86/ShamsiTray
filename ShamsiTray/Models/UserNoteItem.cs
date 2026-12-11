namespace ShamsiTray.Models;

public sealed class UserNoteItem
{
    public long Id { get; set; }
    public string DateKey { get; set; } = string.Empty; // Format: yyyy-MM-dd in Jalali ASCII e.g. 1405-09-20
    public string Text { get; set; } = string.Empty;
    public string CreatedAtUtc { get; set; } = string.Empty;
}
