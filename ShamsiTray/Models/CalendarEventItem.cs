namespace ShamsiTray.Models;

public sealed class CalendarEventItem
{
    public int Year { get; set; }
    public int Month { get; set; }
    public int Day { get; set; }
    public string Title { get; set; } = string.Empty;
    public bool IsHoliday { get; set; }
    public string CalendarType { get; set; } = "Shamsi"; // "Shamsi" or "Qamari"
}
