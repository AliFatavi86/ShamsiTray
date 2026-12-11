using System.Globalization;
using System.Text;

namespace ShamsiTray.Helpers;

public static class PersianHelper
{
    public static readonly PersianCalendar Jalali = new();
    public static readonly HijriCalendar Hijri = new();

    public static readonly string[] JalaliMonths =
    [
        "فروردین", "اردیبهشت", "خرداد", "تیر", "مرداد", "شهریور",
        "مهر", "آبان", "آذر", "دی", "بهمن", "اسفند"
    ];

    public static readonly string[] HijriMonths =
    [
        "محرم", "صفر", "ربیع‌الاول", "ربیع‌الثانی", "جمادی‌الاول", "جمادی‌الثانی",
        "رجب", "شعبان", "رمضان", "شوال", "ذی‌القعده", "ذی‌الحجه"
    ];

    public static readonly string[] GregorianMonthsFa =
    [
        "ژانویه", "فوریه", "مارس", "آوریل", "مه", "ژوئن",
        "ژوئیه", "اوت", "سپتامبر", "اکتبر", "نوامبر", "دسامبر"
    ];

    public static readonly string[] WeekdayShortHeaders = ["ش", "ی", "د", "س", "چ", "پ", "ج"];

    public static string ToPersianDigits(string input)
    {
        if (string.IsNullOrEmpty(input)) return string.Empty;
        var sb = new StringBuilder(input.Length);
        foreach (char c in input)
        {
            if (c >= '0' && c <= '9')
                sb.Append((char)('۰' + (c - '0')));
            else if (c >= '٠' && c <= '٩')
                sb.Append((char)('۰' + (c - '٠')));
            else
                sb.Append(c);
        }
        return sb.ToString();
    }

    public static string ToPersianDigits(int number) => ToPersianDigits(number.ToString(CultureInfo.InvariantCulture));

    public static string ToEnglishDigits(string input)
    {
        if (string.IsNullOrEmpty(input)) return string.Empty;
        var sb = new StringBuilder(input.Length);
        foreach (char c in input)
        {
            if (c >= '۰' && c <= '۹')
                sb.Append((char)('0' + (c - '۰')));
            else if (c >= '٠' && c <= '٩')
                sb.Append((char)('0' + (c - '٠')));
            else
                sb.Append(c);
        }
        return sb.ToString();
    }

    public static (int Year, int Month, int Day) ToJalali(DateTime date)
    {
        return (Jalali.GetYear(date), Jalali.GetMonth(date), Jalali.GetDayOfMonth(date));
    }

    public static (int Year, int Month, int Day) ToHijri(DateTime date)
    {
        return (Hijri.GetYear(date), Hijri.GetMonth(date), Hijri.GetDayOfMonth(date));
    }

    public static string GetWeekdayName(DayOfWeek dayOfWeek) => dayOfWeek switch
    {
        DayOfWeek.Saturday => "شنبه",
        DayOfWeek.Sunday => "یکشنبه",
        DayOfWeek.Monday => "دوشنبه",
        DayOfWeek.Tuesday => "سه‌شنبه",
        DayOfWeek.Wednesday => "چهارشنبه",
        DayOfWeek.Thursday => "پنجشنبه",
        DayOfWeek.Friday => "جمعه",
        _ => string.Empty
    };

    /// <summary>
    /// Saturday = 0, Sunday = 1, ..., Friday = 6
    /// </summary>
    public static int GetPersianDayOfWeekIndex(DayOfWeek dayOfWeek) => dayOfWeek switch
    {
        DayOfWeek.Saturday => 0,
        DayOfWeek.Sunday => 1,
        DayOfWeek.Monday => 2,
        DayOfWeek.Tuesday => 3,
        DayOfWeek.Wednesday => 4,
        DayOfWeek.Thursday => 5,
        DayOfWeek.Friday => 6,
        _ => 0
    };

    public static string GetJalaliDateKey(DateTime date)
    {
        var (y, m, d) = ToJalali(date);
        return $"{y:0000}-{m:00}-{d:00}";
    }

    public static string FormatJalaliNumeric(DateTime date, bool persianDigits = true)
    {
        var (y, m, d) = ToJalali(date);
        string raw = $"{y:0000}/{m:00}/{d:00}";
        return persianDigits ? ToPersianDigits(raw) : raw;
    }

    public static string FormatJalaliLong(DateTime date)
    {
        var (y, m, d) = ToJalali(date);
        string weekday = GetWeekdayName(date.DayOfWeek);
        return ToPersianDigits($"{weekday}، {d} {JalaliMonths[m - 1]} {y}");
    }

    public static string FormatGregorianIso(DateTime date)
    {
        return date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
    }

    public static string FormatGregorianPersian(DateTime date)
    {
        return ToPersianDigits($"{date.Day} {GregorianMonthsFa[date.Month - 1]} {date.Year}");
    }

    public static string FormatHijriLong(DateTime date)
    {
        var (y, m, d) = ToHijri(date);
        return ToPersianDigits($"{d} {HijriMonths[m - 1]} {y}");
    }

    public static string FormatMonthSubtitle(int jalaliYear, int jalaliMonth)
    {
        var firstDay = Jalali.ToDateTime(jalaliYear, jalaliMonth, 1, 12, 0, 0, 0);
        int daysInMonth = Jalali.GetDaysInMonth(jalaliYear, jalaliMonth);
        var lastDay = Jalali.ToDateTime(jalaliYear, jalaliMonth, daysInMonth, 12, 0, 0, 0);

        string gPart = firstDay.Month == lastDay.Month
            ? $"{firstDay.ToString("MMMM yyyy", CultureInfo.InvariantCulture)}"
            : (firstDay.Year == lastDay.Year
                ? $"{firstDay.ToString("MMM", CultureInfo.InvariantCulture)} - {lastDay.ToString("MMM yyyy", CultureInfo.InvariantCulture)}"
                : $"{firstDay.ToString("MMM yyyy", CultureInfo.InvariantCulture)} - {lastDay.ToString("MMM yyyy", CultureInfo.InvariantCulture)}");

        var h1 = ToHijri(firstDay);
        var h2 = ToHijri(lastDay);
        string hPart = h1.Month == h2.Month
            ? $"{HijriMonths[h1.Month - 1]} {ToPersianDigits(h1.Year)}"
            : $"{HijriMonths[h1.Month - 1]} - {HijriMonths[h2.Month - 1]} {ToPersianDigits(h2.Year)}";

        return $"{hPart}  •  {gPart}";
    }

    public static DateTime? TryFromJalali(int year, int month, int day)
    {
        try
        {
            if (year < 1 || year > 9378 || month < 1 || month > 12) return null;
            int maxDay = Jalali.GetDaysInMonth(year, month);
            if (day < 1 || day > maxDay) return null;
            return Jalali.ToDateTime(year, month, day, 12, 0, 0, 0);
        }
        catch
        {
            return null;
        }
    }

    public static DateTime? TryFromGregorian(int year, int month, int day)
    {
        try
        {
            if (year < 622 || year > 9999 || month < 1 || month > 12) return null;
            int maxDay = DateTime.DaysInMonth(year, month);
            if (day < 1 || day > maxDay) return null;
            return new DateTime(year, month, day, 12, 0, 0);
        }
        catch
        {
            return null;
        }
    }

    public static DateTime? TryFromHijri(int year, int month, int day)
    {
        try
        {
            if (year < 1 || year > 9666 || month < 1 || month > 12) return null;
            int maxDay = Hijri.GetDaysInMonth(year, month);
            if (day < 1 || day > maxDay) return null;
            return Hijri.ToDateTime(year, month, day, 12, 0, 0, 0);
        }
        catch
        {
            return null;
        }
    }
}
