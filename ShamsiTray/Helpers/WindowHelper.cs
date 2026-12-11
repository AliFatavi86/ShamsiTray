using System.Runtime.InteropServices;
using Microsoft.UI;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Windows.Graphics;
using WinRT.Interop;

namespace ShamsiTray.Helpers;

public static class WindowHelper
{
    private const int SW_HIDE = 0;
    private const int SW_SHOW = 5;
    private const int DWMWA_WINDOW_CORNER_PREFERENCE = 33;
    private const int DWMWA_BORDER_COLOR = 34;
    private const int DWMWCP_ROUND = 2;

    [DllImport("user32.dll")]
    private static extern bool ShowWindow(nint hWnd, int nCmdShow);

    [DllImport("user32.dll")]
    private static extern bool SetForegroundWindow(nint hWnd);

    [DllImport("user32.dll")]
    private static extern uint GetDpiForWindow(nint hWnd);

    [DllImport("dwmapi.dll", PreserveSig = true)]
    private static extern int DwmSetWindowAttribute(nint hwnd, int attr, ref int attrValue, int attrSize);

    public static nint GetHwnd(Window window) => WindowNative.GetWindowHandle(window);

    public static AppWindow GetAppWindow(Window window)
    {
        nint hwnd = GetHwnd(window);
        WindowId windowId = Win32Interop.GetWindowIdFromWindow(hwnd);
        return AppWindow.GetFromWindowId(windowId);
    }

    public static void ConfigureFlyoutChrome(Window window)
    {
        nint hwnd = GetHwnd(window);
        AppWindow appWindow = GetAppWindow(window);

        appWindow.IsShownInSwitchers = false;

        if (appWindow.Presenter is OverlappedPresenter presenter)
        {
            presenter.IsResizable = false;
            presenter.IsMaximizable = false;
            presenter.IsMinimizable = false;
            presenter.IsAlwaysOnTop = true;
            // hasBorder: true keeps Windows 11 native 8px rounded corners & Fluent shadow,
            // while hasTitleBar: false removes the title bar completely.
            presenter.SetBorderAndTitleBar(true, false);
        }

        ApplyDwmFlyoutStyling(window);
    }

    public static void ApplyDwmFlyoutStyling(Window window)
    {
        nint hwnd = GetHwnd(window);

        // Enforce Windows 11 native rounded corners
        int preference = DWMWCP_ROUND;
        _ = DwmSetWindowAttribute(hwnd, DWMWA_WINDOW_CORNER_PREFERENCE, ref preference, sizeof(int));

        // Subtle Windows 11 Flyout hairline border (COLORREF is 0x00BBGGRR)
        // Dark mode: #383838 | Light mode: #CFCFCF (never harsh white)
        bool isLight = ThemeHelper.IsSystemTaskbarLight();
        int borderColor = isLight ? 0x00CFCFCF : 0x00383838;
        _ = DwmSetWindowAttribute(hwnd, DWMWA_BORDER_COLOR, ref borderColor, sizeof(int));
    }

    public static void PositionBottomRightFlyout(Window window, int widthDip, int heightDip, int marginDip = 12)
    {
        nint hwnd = GetHwnd(window);
        AppWindow appWindow = GetAppWindow(window);

        uint dpi = GetDpiForWindow(hwnd);
        double scale = dpi > 0 ? dpi / 96.0 : 1.0;

        int widthPx = (int)Math.Round(widthDip * scale);
        int heightPx = (int)Math.Round(heightDip * scale);
        int marginPx = (int)Math.Round(marginDip * scale);

        DisplayArea displayArea = DisplayArea.GetFromWindowId(appWindow.Id, DisplayAreaFallback.Primary);
        RectInt32 workArea = displayArea.WorkArea;

        int x = workArea.X + workArea.Width - widthPx - marginPx;
        int y = workArea.Y + workArea.Height - heightPx - marginPx;

        if (x < workArea.X + marginPx) x = workArea.X + marginPx;
        if (y < workArea.Y + marginPx) y = workArea.Y + marginPx;

        appWindow.MoveAndResize(new RectInt32(x, y, widthPx, heightPx));
    }

    public static void ShowAndFocus(Window window)
    {
        nint hwnd = GetHwnd(window);
        ShowWindow(hwnd, SW_SHOW);
        SetForegroundWindow(hwnd);
    }

    public static void HideFlyout(Window window)
    {
        nint hwnd = GetHwnd(window);
        ShowWindow(hwnd, SW_HIDE);
    }
}
