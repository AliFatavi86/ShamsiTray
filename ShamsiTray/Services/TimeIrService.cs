using System.Net;
using System.Text.Json;
using System.Text.RegularExpressions;
using HtmlAgilityPack;
using ShamsiTray.Helpers;
using ShamsiTray.Models;

namespace ShamsiTray.Services;

public sealed partial class TimeIrService
{
    private readonly DatabaseService _db;
    private readonly HttpClient _http;

    // Regex to detect Gregorian/international-only dates inside parentheses like [ 25 December ]
    [GeneratedRegex(@"\[\s*\d+\s+[A-Za-z]+\s*\]", RegexOptions.Compiled)]
    private static partial Regex GregorianTagRegex();

    [GeneratedRegex(@"^\s*([۰-۹0-9]{1,2})\s+(\S+)\s+(.+)$", RegexOptions.Compiled)]
    private static partial Regex EventLineRegex();

    public TimeIrService(DatabaseService db)
    {
        _db = db;
        _http = new HttpClient
        {
            Timeout = TimeSpan.FromSeconds(8)
        };
        _http.DefaultRequestHeaders.UserAgent.ParseAdd(
            "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/131.0.0.0 Safari/537.36");
        _http.DefaultRequestHeaders.AcceptLanguage.ParseAdd("fa-IR,fa;q=0.9,en;q=0.5");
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

        // Try direct time.ir first
        var fetched = await TryFetchDirectTimeIrAsync(year, month, ct);

        // Fallback to pipe2time.ir JSON mirror (sourced from time.ir)
        if (fetched is null || fetched.Count == 0)
        {
            fetched = await TryFetchPipe2TimeIrFallbackAsync(year, month, ct);
        }

        if (fetched is not null && fetched.Count > 0)
        {
            _db.SaveMonthEvents(year, month, fetched);
            return (fetched, true);
        }

        // Offline or network error: return whatever is in SQLite cache
        return (cached, false);
    }

    private async Task<List<CalendarEventItem>?> TryFetchDirectTimeIrAsync(int year, int month, CancellationToken ct)
    {
        try
        {
            string url = $"https://www.time.ir/fa/event/list/0/{year}/{month}";
            using var response = await _http.GetAsync(url, ct);
            if (!response.IsSuccessStatusCode) return null;

            string html = await response.Content.ReadAsStringAsync(ct);
            if (string.IsNullOrWhiteSpace(html)) return null;

            var doc = new HtmlDocument();
            doc.LoadHtml(html);

            var nodes = doc.DocumentNode.SelectNodes("//ul[contains(@class,'list-unstyled')]//li");
            if (nodes is null || nodes.Count == 0) return null;

            var results = new List<CalendarEventItem>();
            string expectedMonthName = PersianHelper.JalaliMonths[month - 1];

            foreach (var li in nodes)
            {
                string rawText = WebUtility.HtmlDecode(li.InnerText ?? string.Empty);
                rawText = Regex.Replace(rawText, @"\s+", " ").Trim();
                if (string.IsNullOrWhiteSpace(rawText)) continue;

                bool isHoliday = li.GetAttributeValue("class", string.Empty)
                    .Contains("eventHoliday", StringComparison.OrdinalIgnoreCase);

                // Skip purely Gregorian/international events unless they are official holidays
                if (!isHoliday && GregorianTagRegex().IsMatch(rawText))
                {
                    continue;
                }

                var match = EventLineRegex().Match(rawText);
                if (!match.Success) continue;

                string dayStr = PersianHelper.ToEnglishDigits(match.Groups[1].Value);
                string monthWord = match.Groups[2].Value.Trim();
                string title = match.Groups[3].Value.Trim();

                if (!int.TryParse(dayStr, out int day) || day < 1 || day > 31) continue;

                // Ensure the line belongs to the requested Persian month
                if (!monthWord.Contains(expectedMonthName, StringComparison.Ordinal)) continue;

                bool isQamari = title.Contains('[') && title.Contains(']');
                results.Add(new CalendarEventItem
                {
                    Year = year,
                    Month = month,
                    Day = day,
                    Title = PersianHelper.ToPersianDigits(title),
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

    private async Task<List<CalendarEventItem>?> TryFetchPipe2TimeIrFallbackAsync(int year, int month, CancellationToken ct)
    {
        try
        {
            string url = $"https://hmarzban.github.io/pipe2time.ir/api/{year}/index.json";
            using var response = await _http.GetAsync(url, ct);
            if (!response.IsSuccessStatusCode) return null;

            string json = await response.Content.ReadAsStringAsync(ct);
            using var doc = JsonDocument.Parse(json);

            if (doc.RootElement.ValueKind != JsonValueKind.Array) return null;
            if (month < 1 || month > doc.RootElement.GetArrayLength()) return null;

            var monthElement = doc.RootElement[month - 1];
            if (!monthElement.TryGetProperty("events", out var eventsEl) ||
                eventsEl.ValueKind != JsonValueKind.Array)
            {
                return null;
            }

            var results = new List<CalendarEventItem>();
            foreach (var item in eventsEl.EnumerateArray())
            {
                string title = item.TryGetProperty("title", out var t) ? (t.GetString() ?? string.Empty).Trim() :
                               item.TryGetProperty("description", out var d) ? (d.GetString() ?? string.Empty).Trim() :
                               string.Empty;

                if (string.IsNullOrWhiteSpace(title)) continue;

                bool isHoliday =
                    (item.TryGetProperty("isHoliday", out var h1) && h1.ValueKind == JsonValueKind.True) ||
                    (item.TryGetProperty("holiday", out var h2) && h2.ValueKind == JsonValueKind.True);

                // Filter out purely Gregorian events unless official holiday
                if (!isHoliday && GregorianTagRegex().IsMatch(title))
                {
                    continue;
                }

                int day = 0;
                if (item.TryGetProperty("day", out var dayEl))
                {
                    if (dayEl.ValueKind == JsonValueKind.Number)
                        day = dayEl.GetInt32();
                    else if (dayEl.ValueKind == JsonValueKind.String)
                        int.TryParse(PersianHelper.ToEnglishDigits(dayEl.GetString() ?? ""), out day);
                }

                if (day < 1 || day > 31) continue;

                bool isQamari = title.Contains('[') && title.Contains(']');
                results.Add(new CalendarEventItem
                {
                    Year = year,
                    Month = month,
                    Day = day,
                    Title = PersianHelper.ToPersianDigits(title),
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
}
