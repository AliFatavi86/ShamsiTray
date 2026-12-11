using System.Windows.Input;
using CommunityToolkit.Mvvm.Input;
using Microsoft.UI;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Shapes;
using ShamsiTray.Helpers;
using ShamsiTray.Models;
using ShamsiTray.Services;
using Windows.ApplicationModel;
using Windows.ApplicationModel.DataTransfer;
using Windows.System;
using Windows.UI.ViewManagement;

namespace ShamsiTray;

public sealed partial class MainWindow : Window
{
    private const int FlyoutWidthDip = 358;
    private const int FlyoutHeightDip = 640;

    private readonly DatabaseService _db;
    private readonly TimeIrService _timeIr;
    private readonly UISettings _uiSettings = new();
    private readonly DispatcherTimer _dayWatchTimer = new();

    private int _displayYear;
    private int _displayMonth;
    private DateTime _selectedDate = DateTime.Today;
    private int _lastTrayJalaliDay = -1;
    private bool _isVisible;
    private bool _isExiting;
    private DateTime _lastHideUtc = DateTime.MinValue;

    private List<CalendarEventItem> _currentMonthEvents = new();
    private CancellationTokenSource? _eventsCts;

    public ICommand ToggleFlyoutCommand { get; }

    public MainWindow()
    {
        ToggleFlyoutCommand = new RelayCommand(ToggleFlyout);
        InitializeComponent();

        _db = new DatabaseService();
        _timeIr = new TimeIrService(_db);

        // True Windows 11 Translucent Acrylic Glass Flyout
        ExtendsContentIntoTitleBar = true;
        SystemBackdrop = new DesktopAcrylicBackdrop();

        // Native Windows 11 rounded corners + subtle theme border + no title bar
        WindowHelper.ConfigureFlyoutChrome(this);
        WindowHelper.PositionBottomRightFlyout(this, FlyoutWidthDip, FlyoutHeightDip);

        // Initialize Weekday Headers
        BuildWeekdayHeaders();

        // Initialize Current Jalali Month
        var todayJalali = PersianHelper.ToJalali(DateTime.Today);
        _displayYear = todayJalali.Year;
        _displayMonth = todayJalali.Month;

        // Wire events
        Activated += OnWindowActivated;
        Closed += OnWindowClosed;
        _uiSettings.ColorValuesChanged += OnSystemColorValuesChanged;

        // Initialize Tray Icon (large crisp dynamic Persian day number)
        UpdateTrayIcon(force: true);
        TrayIcon.ForceCreate();

        // Start 1-minute timer for midnight rollover
        _dayWatchTimer.Interval = TimeSpan.FromMinutes(1);
        _dayWatchTimer.Tick += (_, _) =>
        {
            var nowJalali = PersianHelper.ToJalali(DateTime.Today);
            if (nowJalali.Day != _lastTrayJalaliDay)
            {
                UpdateTrayIcon(force: true);
                UpdateTodayHeader();
                RenderCalendarGrid();
            }
        };
        _dayWatchTimer.Start();

        // Load initial UI state
        UpdateTodayHeader();
        PopulateConverterInputs(DateTime.Today);
        _ = LoadMonthAsync(_displayYear, _displayMonth, forceRefresh: false);
        _ = RefreshStartupToggleStateAsync();

        // Start hidden in the System Tray
        HideFlyoutInternal();
    }

    private void OnWindowActivated(object sender, WindowActivatedEventArgs args)
    {
        if (args.WindowActivationState == WindowActivationState.Deactivated && _isVisible)
        {
            HideFlyoutInternal();
        }
    }

    private void OnWindowClosed(object sender, WindowEventArgs args)
    {
        if (!_isExiting)
        {
            args.Handled = true;
            HideFlyoutInternal();
        }
        else
        {
            _dayWatchTimer.Stop();
            TrayIcon.Dispose();
        }
    }

    private void OnSystemColorValuesChanged(UISettings sender, object args)
    {
        DispatcherQueue.TryEnqueue(() =>
        {
            WindowHelper.ApplyDwmFlyoutStyling(this);
            UpdateTrayIcon(force: true);
            RenderCalendarGrid();
        });
    }

    private void ToggleFlyout()
    {
        if (!_isVisible && (DateTime.UtcNow - _lastHideUtc).TotalMilliseconds < 250)
        {
            return;
        }

        if (_isVisible)
        {
            HideFlyoutInternal();
        }
        else
        {
            ShowFlyoutInternal();
        }
    }

    private void ShowFlyoutInternal()
    {
        UpdateTodayHeader();
        WindowHelper.ApplyDwmFlyoutStyling(this);
        WindowHelper.PositionBottomRightFlyout(this, FlyoutWidthDip, FlyoutHeightDip);
        WindowHelper.ShowAndFocus(this);
        _isVisible = true;
    }

    private void HideFlyoutInternal()
    {
        WindowHelper.HideFlyout(this);
        _isVisible = false;
        _lastHideUtc = DateTime.UtcNow;
    }

    private void UpdateTrayIcon(bool force = false)
    {
        var today = DateTime.Today;
        var (_, _, d) = PersianHelper.ToJalali(today);

        if (!force && d == _lastTrayJalaliDay) return;
        _lastTrayJalaliDay = d;

        string persianDay = PersianHelper.ToPersianDigits(d);
        bool isLightTaskbar = ThemeHelper.IsSystemTaskbarLight();

        // Large bold font inside 128x128 canvas so it matches Windows 11 taskbar icon scale
        DynamicDayIcon.Size = 128;
        DynamicDayIcon.Text = persianDay;
        DynamicDayIcon.Foreground = new SolidColorBrush(isLightTaskbar ? Colors.Black : Colors.White);
        DynamicDayIcon.FontSize = persianDay.Length > 1 ? 82 : 96;
        DynamicDayIcon.FontWeight = FontWeights.Bold;

        TrayIcon.ToolTipText = $"{PersianHelper.FormatJalaliLong(today)}\n{PersianHelper.FormatGregorianIso(today)}";
    }

    private void UpdateTodayHeader()
    {
        var today = DateTime.Today;
        TodayHeaderText.Text = PersianHelper.FormatJalaliLong(today);
        TodaySubHeaderText.Text = $"{PersianHelper.FormatHijriLong(today)}  •  {PersianHelper.FormatGregorianPersian(today)}";
    }

    private void BuildWeekdayHeaders()
    {
        WeekdayHeaderGrid.Children.Clear();
        var font = (FontFamily)Application.Current.Resources["VazirBoldFont"];

        for (int i = 0; i < 7; i++)
        {
            var tb = new TextBlock
            {
                Text = PersianHelper.WeekdayShortHeaders[i],
                FontFamily = font,
                FontSize = 11.5,
                HorizontalAlignment = HorizontalAlignment.Center,
                Foreground = i == 6
                    ? (Brush)Application.Current.Resources["HolidayForegroundBrush"]
                    : (Brush)Application.Current.Resources["TextFillColorSecondaryBrush"]
            };
            Grid.SetColumn(tb, i);
            WeekdayHeaderGrid.Children.Add(tb);
        }
    }

    private async Task LoadMonthAsync(int year, int month, bool forceRefresh)
    {
        _eventsCts?.Cancel();
        _eventsCts = new CancellationTokenSource();
        var ct = _eventsCts.Token;

        _displayYear = year;
        _displayMonth = month;

        CurrentMonthTitle.Text = $"{PersianHelper.JalaliMonths[month - 1]} {PersianHelper.ToPersianDigits(year)}";
        CurrentMonthSubtitle.Text = PersianHelper.FormatMonthSubtitle(year, month);

        // 1. Immediately render from SQLite cache
        _currentMonthEvents = _timeIr.GetCachedMonth(year, month);
        EventsSyncStatusText.Text = _currentMonthEvents.Count > 0 ? "کش محلی" : "در حال دریافت...";
        RenderCalendarGrid();
        RenderSelectedDayDetails();

        // 2. Refresh online in background
        try
        {
            var (events, updated) = await _timeIr.GetOrRefreshMonthAsync(year, month, forceRefresh, ct);
            if (ct.IsCancellationRequested) return;

            _currentMonthEvents = events;
            EventsSyncStatusText.Text = updated
                ? "به‌روزرسانی شد"
                : (events.Count > 0 ? "کش محلی" : "آفلاین");

            RenderCalendarGrid();
            RenderSelectedDayDetails();
        }
        catch (OperationCanceledException)
        {
            // Switched month before request finished
        }
        catch
        {
            if (!ct.IsCancellationRequested)
            {
                EventsSyncStatusText.Text = _currentMonthEvents.Count > 0 ? "کش محلی" : "آفلاین";
            }
        }
    }

    private static Brush GetThemeBrush(string key, Windows.UI.Color fallback)
    {
        if (Application.Current.Resources.TryGetValue(key, out var val) && val is Brush brush)
        {
            return brush;
        }
        return new SolidColorBrush(fallback);
    }

    private void RenderCalendarGrid()
    {
        CalendarDaysGrid.Children.Clear();

        var firstOfMonth = PersianHelper.Jalali.ToDateTime(_displayYear, _displayMonth, 1, 12, 0, 0, 0);
        int startOffset = PersianHelper.GetPersianDayOfWeekIndex(firstOfMonth.DayOfWeek);

        var noteKeys = _db.GetNoteDateKeysForMonth(_displayYear, _displayMonth);
        var eventsByDay = _currentMonthEvents
            .GroupBy(e => e.Day)
            .ToDictionary(g => g.Key, g => g.ToList());

        var fontRegular = (FontFamily)Application.Current.Resources["VazirFont"];
        var fontBold = (FontFamily)Application.Current.Resources["VazirBoldFont"];
        var accentBrush = GetThemeBrush("AccentFillColorDefaultBrush", Colors.DodgerBlue);
        var textOnAccentBrush = GetThemeBrush("TextOnAccentFillColorPrimaryBrush", Colors.Black);
        var holidayBrush = GetThemeBrush("HolidayForegroundBrush", Colors.IndianRed);
        var primaryTextBrush = GetThemeBrush("TextFillColorPrimaryBrush", Colors.White);
        var subtleFillBrush = GetThemeBrush("SubtleFillColorSecondaryBrush", Colors.Transparent);
        var noteDotBrush = GetThemeBrush("NoteDotBrush", Colors.DeepSkyBlue);

        DateTime gridStart = firstOfMonth.AddDays(-startOffset);

        for (int index = 0; index < 42; index++)
        {
            DateTime cellDate = gridStart.AddDays(index);
            var (jy, jm, jd) = PersianHelper.ToJalali(cellDate);
            bool isCurrentMonth = jy == _displayYear && jm == _displayMonth;
            bool isToday = cellDate.Date == DateTime.Today;
            bool isSelected = cellDate.Date == _selectedDate.Date;
            bool isFriday = cellDate.DayOfWeek == DayOfWeek.Friday;

            List<CalendarEventItem> dayEvents = (isCurrentMonth && eventsByDay.TryGetValue(jd, out var list))
                ? list
                : new List<CalendarEventItem>();

            bool isHoliday = isFriday || dayEvents.Any(e => e.IsHoliday);
            string dateKey = PersianHelper.GetJalaliDateKey(cellDate);
            bool hasNote = isCurrentMonth && noteKeys.Contains(dateKey);

            // Perfect 36x36 circular Fluent day button (matches Windows 11 native Calendar)
            var cellButton = new Button
            {
                Width = 36,
                Height = 36,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                Padding = new Thickness(0),
                CornerRadius = new CornerRadius(18),
                BorderThickness = isSelected && !isToday ? new Thickness(1.5) : new Thickness(0),
                BorderBrush = isSelected && !isToday ? accentBrush : new SolidColorBrush(Colors.Transparent),
                Background = isToday
                    ? accentBrush
                    : (isSelected ? subtleFillBrush : new SolidColorBrush(Colors.Transparent)),
                Opacity = isCurrentMonth ? 1.0 : 0.34,
                Tag = cellDate
            };

            var stack = new StackPanel
            {
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                Spacing = 1
            };

            var dayText = new TextBlock
            {
                Text = PersianHelper.ToPersianDigits(jd),
                FontFamily = isToday || isSelected ? fontBold : fontRegular,
                FontSize = 13,
                HorizontalAlignment = HorizontalAlignment.Center,
                Foreground = isToday
                    ? textOnAccentBrush
                    : (isHoliday ? holidayBrush : primaryTextBrush)
            };
            stack.Children.Add(dayText);

            if (hasNote)
            {
                var dot = new Ellipse
                {
                    Width = 4,
                    Height = 4,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    Fill = isToday ? textOnAccentBrush : noteDotBrush
                };
                stack.Children.Add(dot);
            }

            cellButton.Content = stack;
            cellButton.Click += OnDayCellClick;

            int row = index / 7;
            int col = index % 7;
            Grid.SetRow(cellButton, row);
            Grid.SetColumn(cellButton, col);
            CalendarDaysGrid.Children.Add(cellButton);
        }
    }

    private void OnDayCellClick(object sender, RoutedEventArgs e)
    {
        if (sender is Button btn && btn.Tag is DateTime clickedDate)
        {
            _selectedDate = clickedDate.Date;
            var (jy, jm, _) = PersianHelper.ToJalali(_selectedDate);
            if (jy != _displayYear || jm != _displayMonth)
            {
                _ = LoadMonthAsync(jy, jm, forceRefresh: false);
            }
            else
            {
                RenderCalendarGrid();
                RenderSelectedDayDetails();
            }
        }
    }

    private void RenderSelectedDayDetails()
    {
        SelectedDayTitle.Text = PersianHelper.FormatJalaliLong(_selectedDate);
        SelectedDayEquivalents.Text =
            $"میلادی: {PersianHelper.FormatGregorianIso(_selectedDate)} ({PersianHelper.FormatGregorianPersian(_selectedDate)})\n" +
            $"قمری: {PersianHelper.FormatHijriLong(_selectedDate)}";

        // Render Events
        SelectedDayEventsPanel.Children.Clear();
        var (jy, jm, jd) = PersianHelper.ToJalali(_selectedDate);

        var dayEvents = (jy == _displayYear && jm == _displayMonth)
            ? _currentMonthEvents.Where(ev => ev.Day == jd).ToList()
            : _timeIr.GetCachedMonth(jy, jm).Where(ev => ev.Day == jd).ToList();

        var fontRegular = (FontFamily)Application.Current.Resources["VazirFont"];
        var fontMedium = (FontFamily)Application.Current.Resources["VazirMediumFont"];
        var holidayBrush = GetThemeBrush("HolidayForegroundBrush", Colors.IndianRed);
        var holidayBg = GetThemeBrush("HolidayBadgeBackgroundBrush", Colors.Transparent);
        var secondaryBrush = GetThemeBrush("TextFillColorSecondaryBrush", Colors.Gray);
        var primaryBrush = GetThemeBrush("TextFillColorPrimaryBrush", Colors.White);

        if (dayEvents.Count == 0)
        {
            SelectedDayEventsPanel.Children.Add(new TextBlock
            {
                Text = "مناسبتی برای این روز ثبت نشده است.",
                FontFamily = fontRegular,
                FontSize = 11.5,
                Foreground = secondaryBrush
            });
        }
        else
        {
            foreach (var ev in dayEvents)
            {
                var row = new Grid { ColumnSpacing = 6 };
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

                var titleTb = new TextBlock
                {
                    Text = $"• {ev.Title}",
                    FontFamily = ev.IsHoliday ? fontMedium : fontRegular,
                    FontSize = 12,
                    TextWrapping = TextWrapping.Wrap,
                    Foreground = ev.IsHoliday ? holidayBrush : primaryBrush
                };
                Grid.SetColumn(titleTb, 0);
                row.Children.Add(titleTb);

                if (ev.IsHoliday)
                {
                    var badge = new Border
                    {
                        CornerRadius = new CornerRadius(4),
                        Padding = new Thickness(6, 1, 6, 2),
                        Background = holidayBg,
                        VerticalAlignment = VerticalAlignment.Top,
                        Child = new TextBlock
                        {
                            Text = "تعطیل",
                            FontFamily = fontMedium,
                            FontSize = 10,
                            Foreground = holidayBrush
                        }
                    };
                    Grid.SetColumn(badge, 1);
                    row.Children.Add(badge);
                }

                SelectedDayEventsPanel.Children.Add(row);
            }
        }

        RenderNotesForSelectedDay();
    }

    private void RenderNotesForSelectedDay()
    {
        SelectedDayNotesPanel.Children.Clear();
        string dateKey = PersianHelper.GetJalaliDateKey(_selectedDate);
        var notes = _db.GetNotesForDate(dateKey);

        var fontRegular = (FontFamily)Application.Current.Resources["VazirFont"];
        var secondaryBrush = GetThemeBrush("TextFillColorSecondaryBrush", Colors.Gray);

        if (notes.Count == 0)
        {
            SelectedDayNotesPanel.Children.Add(new TextBlock
            {
                Text = "یادداشتی برای این روز ندارید.",
                FontFamily = fontRegular,
                FontSize = 11.5,
                Foreground = secondaryBrush
            });
            return;
        }

        foreach (var note in notes)
        {
            var row = new Grid { ColumnSpacing = 6 };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var tb = new TextBlock
            {
                Text = $"• {PersianHelper.ToPersianDigits(note.Text)}",
                FontFamily = fontRegular,
                FontSize = 12,
                TextWrapping = TextWrapping.Wrap,
                VerticalAlignment = VerticalAlignment.Center
            };
            Grid.SetColumn(tb, 0);
            row.Children.Add(tb);

            var delBtn = new Button
            {
                Width = 26,
                Height = 26,
                Padding = new Thickness(0),
                Background = new SolidColorBrush(Colors.Transparent),
                BorderThickness = new Thickness(0),
                Tag = note.Id,
                Content = new FontIcon { Glyph = "\uE74D", FontSize = 11 }
            };
            delBtn.Click += OnDeleteNoteClick;
            Grid.SetColumn(delBtn, 1);
            row.Children.Add(delBtn);

            SelectedDayNotesPanel.Children.Add(row);
        }
    }

    private void OnAddNoteClick(object sender, RoutedEventArgs e) => AddNoteFromInput();

    private void OnNewNoteKeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (e.Key == VirtualKey.Enter)
        {
            AddNoteFromInput();
        }
    }

    private void AddNoteFromInput()
    {
        string text = NewNoteTextBox.Text.Trim();
        if (string.IsNullOrWhiteSpace(text)) return;

        string dateKey = PersianHelper.GetJalaliDateKey(_selectedDate);
        _db.AddNote(dateKey, text);
        NewNoteTextBox.Text = string.Empty;

        RenderNotesForSelectedDay();
        RenderCalendarGrid();
    }

    private void OnDeleteNoteClick(object sender, RoutedEventArgs e)
    {
        if (sender is Button btn && btn.Tag is long id)
        {
            _db.DeleteNote(id);
            RenderNotesForSelectedDay();
            RenderCalendarGrid();
        }
    }

    // Navigation & Mode Handlers
    private void OnPrevMonthClick(object sender, RoutedEventArgs e)
    {
        int y = _displayYear;
        int m = _displayMonth - 1;
        if (m < 1) { m = 12; y--; }
        _ = LoadMonthAsync(y, m, forceRefresh: false);
    }

    private void OnNextMonthClick(object sender, RoutedEventArgs e)
    {
        int y = _displayYear;
        int m = _displayMonth + 1;
        if (m > 12) { m = 1; y++; }
        _ = LoadMonthAsync(y, m, forceRefresh: false);
    }

    private void OnTodayClick(object sender, RoutedEventArgs e)
    {
        _selectedDate = DateTime.Today;
        var (y, m, _) = PersianHelper.ToJalali(_selectedDate);

        if (CalendarViewPanel.Visibility != Visibility.Visible)
        {
            SwitchToCalendarMode();
        }

        _ = LoadMonthAsync(y, m, forceRefresh: false);
    }

    private void OnRefreshEventsClick(object sender, RoutedEventArgs e)
    {
        _ = LoadMonthAsync(_displayYear, _displayMonth, forceRefresh: true);
    }

    private void OnToggleModeClick(object sender, RoutedEventArgs e)
    {
        if (CalendarViewPanel.Visibility == Visibility.Visible)
        {
            CalendarViewPanel.Visibility = Visibility.Collapsed;
            ConverterViewPanel.Visibility = Visibility.Visible;
            ConverterToggleButton.Content = "تقویم";
            PopulateConverterInputs(_selectedDate);
            ConvertCurrentInputs();
        }
        else
        {
            SwitchToCalendarMode();
        }
    }

    private void SwitchToCalendarMode()
    {
        ConverterViewPanel.Visibility = Visibility.Collapsed;
        CalendarViewPanel.Visibility = Visibility.Visible;
        ConverterToggleButton.Content = "تبدیل تاریخ";
    }

    // Clipboard Helpers
    private async void CopyTextWithFeedback(string text)
    {
        CopySimple(text);
        CopyFeedbackText.Visibility = Visibility.Visible;
        await Task.Delay(1500);
        CopyFeedbackText.Visibility = Visibility.Collapsed;
    }

    private async void CopyConverterWithFeedback(string text)
    {
        CopySimple(text);
        ConverterCopyFeedbackText.Visibility = Visibility.Visible;
        await Task.Delay(1500);
        ConverterCopyFeedbackText.Visibility = Visibility.Collapsed;
    }

    private void OnCopySelectedNumericClick(object sender, RoutedEventArgs e)
        => CopyTextWithFeedback(PersianHelper.FormatJalaliNumeric(_selectedDate, persianDigits: true));

    private void OnCopySelectedLongClick(object sender, RoutedEventArgs e)
        => CopyTextWithFeedback(PersianHelper.FormatJalaliLong(_selectedDate));

    private void OnCopySelectedGregorianClick(object sender, RoutedEventArgs e)
        => CopyTextWithFeedback(PersianHelper.FormatGregorianIso(_selectedDate));

    private void OnCopySelectedHijriClick(object sender, RoutedEventArgs e)
        => CopyTextWithFeedback(PersianHelper.FormatHijriLong(_selectedDate));

    // Tray Menu Handlers
    private void OnTrayOpenClick(object sender, RoutedEventArgs e) => ShowFlyoutInternal();

    private void OnTrayCopyNumericClick(object sender, RoutedEventArgs e)
        => CopySimple(PersianHelper.FormatJalaliNumeric(DateTime.Today, persianDigits: true));

    private void OnTrayCopyLongClick(object sender, RoutedEventArgs e)
        => CopySimple(PersianHelper.FormatJalaliLong(DateTime.Today));

    private async Task RefreshStartupToggleStateAsync()
    {
        try
        {
            var startupTask = await StartupTask.GetAsync("ShamsiTrayStartupTask");
            StartupToggleItem.IsChecked = startupTask.State == StartupTaskState.Enabled;
        }
        catch
        {
            StartupToggleItem.IsEnabled = false;
        }
    }

    private async void OnStartupToggleClick(object sender, RoutedEventArgs e)
    {
        try
        {
            var startupTask = await StartupTask.GetAsync("ShamsiTrayStartupTask");
            if (startupTask.State == StartupTaskState.Enabled)
            {
                startupTask.Disable();
                StartupToggleItem.IsChecked = false;
            }
            else
            {
                var state = await startupTask.RequestEnableAsync();
                StartupToggleItem.IsChecked = state == StartupTaskState.Enabled;
            }
        }
        catch
        {
            StartupToggleItem.IsChecked = false;
        }
    }

    private void OnExitClick(object sender, RoutedEventArgs e)
    {
        _isExiting = true;
        Close();
    }

    // Date Converter Logic
    private void PopulateConverterInputs(DateTime date)
    {
        int mode = ConverterSourceCombo?.SelectedIndex ?? 0;
        if (mode == 0)
        {
            var (y, m, d) = PersianHelper.ToJalali(date);
            ConvYearBox.Text = PersianHelper.ToPersianDigits(y);
            ConvMonthBox.Text = PersianHelper.ToPersianDigits(m);
            ConvDayBox.Text = PersianHelper.ToPersianDigits(d);
        }
        else if (mode == 1)
        {
            ConvYearBox.Text = date.Year.ToString();
            ConvMonthBox.Text = date.Month.ToString();
            ConvDayBox.Text = date.Day.ToString();
        }
        else
        {
            var (y, m, d) = PersianHelper.ToHijri(date);
            ConvYearBox.Text = PersianHelper.ToPersianDigits(y);
            ConvMonthBox.Text = PersianHelper.ToPersianDigits(m);
            ConvDayBox.Text = PersianHelper.ToPersianDigits(d);
        }
    }

    private void OnConverterSourceChanged(object sender, SelectionChangedEventArgs e)
    {
        if (ConvYearBox is null) return;
        PopulateConverterInputs(_selectedDate);
        ConvertCurrentInputs();
    }

    private void OnConverterResetTodayClick(object sender, RoutedEventArgs e)
    {
        PopulateConverterInputs(DateTime.Today);
        ConvertCurrentInputs();
    }

    private void OnConvertDateClick(object sender, RoutedEventArgs e) => ConvertCurrentInputs();

    private void ConvertCurrentInputs()
    {
        ConverterErrorText.Visibility = Visibility.Collapsed;

        bool okY = int.TryParse(PersianHelper.ToEnglishDigits(ConvYearBox.Text.Trim()), out int y);
        bool okM = int.TryParse(PersianHelper.ToEnglishDigits(ConvMonthBox.Text.Trim()), out int m);
        bool okD = int.TryParse(PersianHelper.ToEnglishDigits(ConvDayBox.Text.Trim()), out int d);

        if (!okY || !okM || !okD)
        {
            ConverterErrorText.Text = "لطفاً سال، ماه و روز را به صورت عدد معتبر وارد کنید.";
            ConverterErrorText.Visibility = Visibility.Visible;
            ConverterResultCard.Visibility = Visibility.Collapsed;
            return;
        }

        DateTime? converted = ConverterSourceCombo.SelectedIndex switch
        {
            0 => PersianHelper.TryFromJalali(y, m, d),
            1 => PersianHelper.TryFromGregorian(y, m, d),
            2 => PersianHelper.TryFromHijri(y, m, d),
            _ => null
        };

        if (converted is null)
        {
            ConverterErrorText.Text = "تاریخ واردشده معتبر نیست.";
            ConverterErrorText.Visibility = Visibility.Visible;
            ConverterResultCard.Visibility = Visibility.Collapsed;
            return;
        }

        DateTime dt = converted.Value;
        ConvWeekdayResult.Text = PersianHelper.GetWeekdayName(dt.DayOfWeek);
        ConvJalaliResult.Text = $"{PersianHelper.FormatJalaliNumeric(dt)}  ({PersianHelper.FormatJalaliLong(dt)})";
        ConvGregorianResult.Text = $"{PersianHelper.FormatGregorianIso(dt)}  ({PersianHelper.FormatGregorianPersian(dt)})";
        ConvHijriResult.Text = PersianHelper.FormatHijriLong(dt);
        ConverterResultCard.Visibility = Visibility.Visible;
    }

    private void OnCopyConvJalaliClick(object sender, RoutedEventArgs e) => CopyConverterWithFeedback(ConvJalaliResult.Text);
    private void OnCopyConvGregorianClick(object sender, RoutedEventArgs e) => CopyConverterWithFeedback(ConvGregorianResult.Text);
    private void OnCopyConvHijriClick(object sender, RoutedEventArgs e) => CopyConverterWithFeedback(ConvHijriResult.Text);

    private static void CopySimple(string text)
    {
        var dp = new DataPackage();
        dp.SetText(text);
        Clipboard.SetContent(dp);
        Clipboard.Flush();
    }
}
