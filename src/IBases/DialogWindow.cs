using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;

namespace IBases;

/// <summary>
/// Reliable startup flash suppression for WPF windows.
/// Cause: from ShowWindow until WPF presents the first frame, DWM composes an unpainted
/// surface (often at 0,0 or as a white/blank flash). Fix: DWMWA_CLOAK until ContentRendered
/// (+ MediaContext.CompleteRender when available), then center and uncloak.
/// </summary>
internal static class DialogWindow
{
    private const int WmActivate = 0x0006;
    private const int WmNcActivate = 0x0086;
    private const int DwmwaCloak = 13;
    private const int Offscreen = -32000;

    private static readonly Action<Dispatcher>? CompleteRender = FindCompleteRender();

    private static readonly DependencyProperty AttachedProperty =
        DependencyProperty.RegisterAttached(
            "FlashGuardAttached",
            typeof(bool),
            typeof(DialogWindow),
            new PropertyMetadata(false));

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);

    [DllImport("user32.dll")]
    private static extern bool IsWindowVisible(IntPtr hwnd);

    public static void SuppressStartupFlash(Window window)
    {
        if (window.GetValue(AttachedProperty) is true)
            return;

        window.SetValue(AttachedProperty, true);
        window.WindowStartupLocation = WindowStartupLocation.Manual;
        // Keep HWND off-screen until we know size and can center (while cloaked).
        window.Left = Offscreen;
        window.Top = Offscreen;

        _ = new FlashGuard(window);
    }

    public static void CenterOnOwner(Window window)
    {
        var width = window.ActualWidth > 0 ? window.ActualWidth : window.Width;
        var height = window.ActualHeight > 0 ? window.ActualHeight : window.Height;
        if (double.IsNaN(width) || width <= 0 || double.IsNaN(height) || height <= 0)
            return;

        if (window.Owner is { } owner && owner.WindowState != WindowState.Minimized)
        {
            window.Left = owner.Left + (owner.ActualWidth - width) / 2;
            window.Top = owner.Top + (owner.ActualHeight - height) / 2;
            ClampToWorkArea(window, width, height);
            return;
        }

        var work = SystemParameters.WorkArea;
        window.Left = work.Left + (work.Width - width) / 2;
        window.Top = work.Top + (work.Height - height) / 2;
    }

    private static void ClampToWorkArea(Window window, double width, double height)
    {
        var work = SystemParameters.WorkArea;
        if (window.Left < work.Left) window.Left = work.Left;
        if (window.Top < work.Top) window.Top = work.Top;
        if (window.Left + width > work.Right) window.Left = Math.Max(work.Left, work.Right - width);
        if (window.Top + height > work.Bottom) window.Top = Math.Max(work.Top, work.Bottom - height);
    }

    private static void SetCloaked(IntPtr hwnd, bool cloaked)
    {
        if (hwnd == IntPtr.Zero) return;
        var value = cloaked ? 1 : 0;
        _ = DwmSetWindowAttribute(hwnd, DwmwaCloak, ref value, sizeof(int));
    }

    private static Action<Dispatcher>? FindCompleteRender()
    {
        try
        {
            var type = typeof(Visual).Assembly.GetType("System.Windows.Media.MediaContext");
            var from = type?.GetMethod("From", BindingFlags.Static | BindingFlags.NonPublic, [typeof(Dispatcher)]);
            var complete = type?.GetMethod("CompleteRender", BindingFlags.Instance | BindingFlags.NonPublic, Type.EmptyTypes);
            if (from is null || complete is null)
                return null;

            return dispatcher =>
            {
                var ctx = from.Invoke(null, [dispatcher]);
                if (ctx != null)
                    complete.Invoke(ctx, null);
            };
        }
        catch
        {
            return null;
        }
    }

    private sealed class FlashGuard
    {
        private readonly Window _window;
        private readonly HwndSourceHook _hook;
        private HwndSource? _source;
        private bool _cloaked;
        private bool _finished;

        public FlashGuard(Window window)
        {
            _window = window;
            _hook = OnMessage;
            window.SourceInitialized += OnSourceInitialized;
            window.ContentRendered += OnContentRendered;
        }

        private void OnSourceInitialized(object? sender, EventArgs e)
        {
            _window.SourceInitialized -= OnSourceInitialized;
            var hwnd = new WindowInteropHelper(_window).Handle;
            _source = HwndSource.FromHwnd(hwnd);
            _source?.AddHook(_hook);

            // Cloak early: modal ShowDialog activates inside ShowWindow before first frame.
            if (hwnd != IntPtr.Zero && IsWindowVisible(hwnd))
            {
                _cloaked = true;
                SetCloaked(hwnd, true);
            }
        }

        private IntPtr OnMessage(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
        {
            if (_finished || _cloaked)
                return IntPtr.Zero;

            if (msg is WmNcActivate or WmActivate
                && wParam != IntPtr.Zero
                && IsWindowVisible(hwnd))
            {
                _cloaked = true;
                SetCloaked(hwnd, true);
            }

            return IntPtr.Zero;
        }

        private void OnContentRendered(object? sender, EventArgs e)
        {
            _window.ContentRendered -= OnContentRendered;
            // Defer so SizeToContent / dialog Loaded centering can finish first.
            _window.Dispatcher.BeginInvoke(Finish, DispatcherPriority.Loaded);
        }

        private void Finish()
        {
            if (_finished)
                return;
            _finished = true;

            _source?.RemoveHook(_hook);
            CenterOnOwner(_window);

            // If size was still zero, retry once after another layout pass.
            if (_window.Left <= Offscreen + 1000 || _window.Top <= Offscreen + 1000)
            {
                _window.UpdateLayout();
                CenterOnOwner(_window);
            }

            try
            {
                CompleteRender?.Invoke(_window.Dispatcher);
            }
            catch (TargetInvocationException)
            {
                // Fall back to uncloak after ContentRendered alone.
            }

            var hwnd = new WindowInteropHelper(_window).Handle;
            if (_cloaked)
                SetCloaked(hwnd, false);

            if (_window.IsVisible)
                _window.Activate();
        }
    }
}
