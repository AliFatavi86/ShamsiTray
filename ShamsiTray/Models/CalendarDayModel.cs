namespace ShamsiTray.Models;

public sealed class CalendarDayModel
{
    public DateTime GregorianDate { get; set; }
    public int JalaliYear { get; set; }
    public int JalaliMonth { get; set; }
    public int JalaliDay { get; set; }
    public bool IsCurrentMonth { get; set; }
    public bool IsToday { get; set; }
    public bool IsFriday { get; set; }
    public bool IsHoliday { get; set; }
    public bool HasNote { get; set; }
    public List<CalendarEventItem> Events { get; set; } = new();
}
