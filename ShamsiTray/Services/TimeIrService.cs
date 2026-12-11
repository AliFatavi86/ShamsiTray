using System.Text.Json;
using System.Text.RegularExpressions;
using ShamsiTray.Helpers;
using ShamsiTray.Models;

namespace ShamsiTray.Services;

public sealed partial class TimeIrService
{
    private readonly DatabaseService _db;
    private readonly HttpClient _http;

    // Detects purely Gregorian/international events like "[ 25 December ]"
    [GeneratedRegex(@"\[\s*\d+\s+[A-Za-z]+\s*\]", RegexOptions.Compiled)]
    private static partial Regex GregorianTagRegex();

    // Strips leading "1 فروردین " prefix from pipe2time.ir text field
    [GeneratedRegex(@"^\s*[۰-۹0-9]{1,2}\s+\S+\s+", RegexOptions.Compiled)]
    private static partial Regex LeadingDatePrefixRegex();

    public TimeIrService(DatabaseService db)
    {
        _db = db;
        _http = new HttpClient
        {
            Timeout = TimeSpan.FromSeconds(10)
        };
        _http.DefaultRequestHeaders.UserAgent.ParseAdd("ShamsiTray/1.0 (Windows 11 WinUI3)");
        _http.DefaultRequestHeaders.Accept.ParseAdd("application/json");
    }

    public List<CalendarEventItem> GetCachedMonth(int year, int month)
    {
        return _db.GetCachedEventsForMonth(year, month);
    }

    public async Task<(List<CalendarEventItem> Events, bool UpdatedFromNetwork)> GetOrRefreshMonthAsync(
        int year,
        int month,
        bool forceRefresh = false,
        CancellationToken ct = default)
    {
        var cached = _db.GetCachedEventsForMonth(year, month);
        var lastUpdated = _db.GetCacheLastUpdatedUtc(year, month);

        bool isFresh = !forceRefresh &&
                       cached.Count > 0 &&
                       lastUpdated.HasValue &&
                       (DateTime.UtcNow - lastUpdated.Value) < TimeSpan.FromHours(24);

        if (isFresh)
        {
            return (cached, false);
        }

        // Source 1: pipe2time.ir JSON mirror (sourced directly from time.ir, covers 1390-1410)
        var fetched = await TryFetchPipe2TimeIrAsync(year, month, ct);

        // Source 2: pnldev.com live Iranian Jalali Calendar API
        if (fetched is null || fetched.Count == 0)
        {
            fetched = await TryFetchPnlDevAsync(year, month, ct);
        }

        if (fetched is not null && fetched.Count > 0)
        {
            _db.SaveMonthEvents(year, month, fetched);
            return (fetched, true);
        }

        return (cached, false);
    }

    private async Task<List<CalendarEventItem>?> TryFetchPipe2TimeIrAsync(int year, int month, CancellationToken ct)
    {
        try
        {
            string url = $"https://hmarzban.github.io/pipe2time.ir/api/{year}/index.json";
            using var response = await _http.GetAsync(url, ct);
            if (!response.IsSuccessStatusCode) return null;

            string json = await response.Content.ReadAsStringAsync(ct);
            using var doc = JsonDocument.Parse(json);

            JsonElement monthsArray;
            if (doc.RootElement.ValueKind == JsonValueKind.Array)
            {
                monthsArray = doc.RootElement;
            }
            else if (doc.RootElement.ValueKind == JsonValueKind.Object &&
                     doc.RootElement.TryGetProperty(year.ToString(), out var yearProp) &&
                     yearProp.ValueKind == JsonValueKind.Array)
            {
                monthsArray = yearProp;
            }
            else
            {
                return null;
            }

            if (month < 1 || month > monthsArray.GetArrayLength()) return null;

            var monthElement = monthsArray[month - 1];
            if (!monthElement.TryGetProperty("events", out var eventsEl) ||
                eventsEl.ValueKind != JsonValueKind.Array)
            {
                return null;
            }

            var results = new List<CalendarEventItem>();
            foreach (var item in eventsEl.EnumerateArray())
            {
                string rawText = string.Empty;
                if (item.TryGetProperty("text", out var txtEl))
                    rawText = (txtEl.GetString() ?? string.Empty).Trim();
                else if (item.TryGetProperty("title", out var tEl))
                    rawText = (tEl.GetString() ?? string.Empty).Trim();
                else if (item.TryGetProperty("description", out var dEl))
                    rawText = (dEl.GetString() ?? string.Empty).Trim();

                if (string.IsNullOrWhiteSpace(rawText)) continue;

                bool isHoliday =
                    (item.TryGetProperty("isHoliday", out var h1) && h1.ValueKind == JsonValueKind.True) ||
                    (item.TryGetProperty("holiday", out var h2) && h2.ValueKind == JsonValueKind.True);

                // Keep only Shamsi & Qamari events (skip purely Gregorian international events unless official holiday)
                if (!isHoliday && GregorianTagRegex().IsMatch(rawText))
                {
                    continue;
                }

                int day = 0;
                if (item.TryGetProperty("jDay", out var jDayEl))
                {
                    if (jDayEl.ValueKind == JsonValueKind.Number)
                        day = jDayEl.GetInt32();
                    else if (jDayEl.ValueKind == JsonValueKind.String)
                        int.TryParse(PersianHelper.ToEnglishDigits(jDayEl.GetString() ?? ""), out day);
                }
                else if (item.TryGetProperty("day", out var dayEl))
                {
                    if (dayEl.ValueKind == JsonValueKind.Number)
                        day = dayEl.GetInt32();
                    else if (dayEl.ValueKind == JsonValueKind.String)
                        int.TryParse(PersianHelper.ToEnglishDigits(dayEl.GetString() ?? ""), out day);
                }

                if (day < 1 || day > 31) continue;

                string cleanTitle = LeadingDatePrefixRegex().Replace(rawText, string.Empty).Trim();
                if (string.IsNullOrWhiteSpace(cleanTitle)) cleanTitle = rawText;

                bool isQamari = cleanTitle.Contains('[') && cleanTitle.Contains(']');
                results.Add(new CalendarEventItem
                {
                    Year = year,
                    Month = month,
                    Day = day,
                    Title = PersianHelper.ToPersianDigits(cleanTitle),
                    IsHoliday = isHoliday,
                    CalendarType = isQamari ? "Qamari" : "Shamsi"
                });
            }

            return results;
        }
        catch
        {
            return null;
        }
    }

    private async Task<List<CalendarEventItem>?> TryFetchPnlDevAsync(int year, int month, CancellationToken ct)
    {
        try
        {
            string url = $"https://pnldev.com/api/calender?year={year}&month={month}";
            using var response = await _http.GetAsync(url, ct);
            if (!response.IsSuccessStatusCode) return null;

            string json = await response.Content.ReadAsStringAsync(ct);
            using var doc = JsonDocument.Parse(json);

            if (!doc.RootElement.TryGetProperty("result", out var resultEl) ||
                resultEl.ValueKind != JsonValueKind.Object)
            {
                return null;
            }

            var results = new List<CalendarEventItem>();

            foreach (var dayProp in resultEl.EnumerateObject())
            {
                if (!int.TryParse(PersianHelper.ToEnglishDigits(dayProp.Name), out int day) ||
                    day < 1 || day > 31)
                {
                    continue;
                }

                var dayObj = dayProp.Value;
                if (dayObj.ValueKind != JsonValueKind.Object) continue;

                bool isHoliday = dayObj.TryGetProperty("holiday", out var holEl) &&
                                 holEl.ValueKind == JsonValueKind.True;

                if (dayObj.TryGetProperty("event", out var evArr) && evArr.ValueKind == JsonValueKind.Array)
                {
                    foreach (var evItem in evArr.EnumerateArray())
                    {
                        string title = evItem.ValueKind == JsonValueKind.String
                            ? (evItem.GetString() ?? string.Empty).Trim()
                            : (evItem.TryGetProperty("title", out var t) ? (t.GetString() ?? string.Empty).Trim() : string.Empty);

                        if (string.IsNullOrWhiteSpace(title)) continue;
                        if (!isHoliday && GregorianTagRegex().IsMatch(title)) continue;

                        results.Add(new CalendarEventItem
                        {
                            Year = year,
                            Month = month,
                            Day = day,
                            Title = PersianHelper.ToPersianDigits(title),
                            IsHoliday = isHoliday,
                            CalendarType = "Shamsi"
                        });
                    }
                }
            }

            return results;
        }
        catch
        {
            return null;
        }
    }
}
