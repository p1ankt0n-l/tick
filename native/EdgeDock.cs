using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;

// Requires an undecorated, transparent WPF window with a single fixed content root.
// The HWND stays in its own work area, even when the edge borders a second display.
// Only the content slides. Transparent pixels of the layered window pass clicks through.
public sealed class EdgeDock : IDisposable
{
    const double SnapDistance = 16;
    const double HandleWidth = 5;
    const int HideDelay = 600;
    const int WM_ENTERSIZEMOVE = 0x0231, WM_EXITSIZEMOVE = 0x0232;
    const int WM_SETTINGCHANGE = 0x001a, WM_DISPLAYCHANGE = 0x007e, WM_DPICHANGED = 0x02e0;
    const uint SWP_NOSIZE = 1, SWP_NOZORDER = 4, SWP_NOACTIVATE = 0x10;

    [StructLayout(LayoutKind.Sequential)]
    struct Box { public int Left, Top, Right, Bottom; }
    [StructLayout(LayoutKind.Sequential)]
    struct CursorPoint { public int X, Y; }
    [StructLayout(LayoutKind.Sequential)]
    struct MonitorInfo { public int Size; public Box Screen, Work; public int Flags; }

    [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr hwnd, out Box box);
    [DllImport("user32.dll")] static extern bool GetCursorPos(out CursorPoint pt);
    [DllImport("user32.dll")] static extern IntPtr MonitorFromWindow(IntPtr hwnd, uint flags);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    static extern bool GetMonitorInfo(IntPtr monitor, ref MonitorInfo info);
    [DllImport("user32.dll")]
    static extern bool SetWindowPos(IntPtr hwnd, IntPtr after, int x, int y, int w, int h, uint flags);

    readonly Window window;
    readonly IntPtr hwnd;
    readonly HwndSource source;
    readonly DispatcherTimer timer;
    readonly Stopwatch outside = new Stopwatch();
    readonly TranslateTransform slide = new TranslateTransform();
    UIElement root;
    Transform original;
    bool enabled, suspended, moving, hidden, disposed, queued;
    string side = "";

    public EdgeDock(Window window)
    {
        if (window == null) throw new ArgumentNullException("window");
        this.window = window;
        hwnd = new WindowInteropHelper(window).Handle;
        source = HwndSource.FromHwnd(hwnd);
        if (source == null) throw new InvalidOperationException("请在窗口的 SourceInitialized 之后创建 EdgeDock。");
        timer = new DispatcherTimer(DispatcherPriority.Background, window.Dispatcher);
        timer.Interval = TimeSpan.FromMilliseconds(100);
        timer.Tick += Tick;
        source.AddHook(Hook);
        window.Loaded += Loaded;
        window.IsVisibleChanged += VisibilityChanged;
        window.StateChanged += StateChanged;
        window.SizeChanged += SizeChanged;
        window.Activated += Activated;
        window.MouseEnter += Enter;
        window.PreviewGotKeyboardFocus += GotKeyboardFocus;
        window.Closed += Closed;
        if (window.IsLoaded) Attach();
    }

    void Attach()
    {
        if (root != null || disposed) return;
        root = window.Content as UIElement;
        if (root == null) return;
        original = root.RenderTransform;
        var group = new TransformGroup();
        if (original != null) group.Children.Add(original);
        group.Children.Add(slide);
        root.SetCurrentValue(UIElement.RenderTransformProperty, group);
    }

    public string Side { get { return side; } }
    public bool IsHidden { get { return hidden; } }
    public bool Enabled
    {
        get { return enabled; }
        set
        {
            if (disposed || enabled == value) return;
            enabled = value;
            if (!value) side = "";
            DragEnded();
        }
    }
    public bool Suspended
    {
        get { return suspended; }
        set
        {
            if (disposed || suspended == value) return;
            suspended = value;
            Reveal();
        }
    }
    public Rect NormalBounds
    {
        get
        {
            if (window.WindowState != WindowState.Normal && !window.RestoreBounds.IsEmpty)
                return window.RestoreBounds;
            return new Rect(window.Left, window.Top, window.ActualWidth, window.ActualHeight);
        }
    }

    public void DockTo(string edge)
    {
        if (disposed) return;
        if (edge != "left" && edge != "right") throw new ArgumentOutOfRangeException("edge");
        enabled = true;
        side = edge;
        Align(false);
    }

    public void DragEnded()
    {
        if (disposed) return;
        moving = false;
        Align(true);
    }

    public void Reveal()
    {
        if (disposed) return;
        outside.Reset();
        Slide(false, true);
        timer.IsEnabled = enabled && !suspended && !moving && side != "" &&
                          root != null && window.IsVisible && window.WindowState == WindowState.Normal;
    }

    // All monitor and pointer comparisons use the same Win32 coordinates.
    double Scale
    {
        get { return source.CompositionTarget == null ? 1.0 : source.CompositionTarget.TransformToDevice.M11; }
    }

    void Align(bool decideSide)
    {
        if (disposed) return;
        Reveal();
        if (!enabled || moving || !window.IsLoaded || !window.IsVisible ||
            window.WindowState != WindowState.Normal) return;
        Box b;
        var info = new MonitorInfo { Size = Marshal.SizeOf(typeof(MonitorInfo)) };
        if (!GetWindowRect(hwnd, out b) || !GetMonitorInfo(MonitorFromWindow(hwnd, 2), ref info)) return;
        Box area = info.Work;
        if (decideSide)
        {
            int left = b.Left - area.Left, right = area.Right - b.Right;
            side = Math.Min(left, right) > SnapDistance * Scale ? "" : (left <= right ? "left" : "right");
        }
        if (side != "")
        {
            int x = side == "left" ? area.Left : area.Right - (b.Right - b.Left);
            int y = Math.Max(area.Top, Math.Min(b.Top, area.Bottom - (b.Bottom - b.Top)));
            if (x != b.Left || y != b.Top)
                SetWindowPos(hwnd, IntPtr.Zero, x, y, 0, 0, SWP_NOSIZE | SWP_NOZORDER | SWP_NOACTIVATE);
        }
        Reveal();
    }

    void Slide(bool hide, bool immediate)
    {
        double from = slide.X;
        double amount = Math.Max(0, window.ActualWidth - HandleWidth);
        double to = hide ? (side == "left" ? -amount : amount) : 0;
        hidden = hide;
        slide.BeginAnimation(TranslateTransform.XProperty, null);
        slide.X = to;
        if (immediate || Math.Abs(to - from) < 0.5 || !SystemParameters.ClientAreaAnimation) return;
        var motion = new DoubleAnimation(from, to, TimeSpan.FromMilliseconds(hide ? 160 : 125));
        motion.EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut };
        motion.FillBehavior = FillBehavior.Stop;
        slide.BeginAnimation(TranslateTransform.XProperty, motion);
    }

    bool Editing()
    {
        if (!window.IsActive) return false;
        var focus = Keyboard.FocusedElement;
        return focus is TextBoxBase || focus is PasswordBox || focus is ComboBox || focus is DatePicker;
    }

    void Tick(object sender, EventArgs e)
    {
        Box b;
        CursorPoint pt;
        if (!GetWindowRect(hwnd, out b) || !GetCursorPos(out pt)) return;
        bool inside = pt.Y >= b.Top && pt.Y < b.Bottom && pt.X >= b.Left && pt.X < b.Right;
        bool held = Mouse.Captured != null || Mouse.LeftButton == MouseButtonState.Pressed;
        if (hidden)
        {
            double gap = side == "left" ? pt.X - b.Left : b.Right - 1 - pt.X;
            if (inside && gap < (HandleWidth + 2) * Scale && !held) Slide(false, false);
            return;
        }
        if (inside || held || Editing())
        {
            outside.Reset();
            return;
        }
        if (!outside.IsRunning) outside.Start();
        if (outside.ElapsedMilliseconds >= HideDelay)
        {
            outside.Reset();
            Slide(true, false);
        }
    }

    void QueueAlign()
    {
        if (disposed || queued || !enabled || moving) return;
        queued = true;
        window.Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(delegate {
            queued = false;
            if (!disposed && !moving) Align(side == "");
        }));
    }

    IntPtr Hook(IntPtr h, int msg, IntPtr w, IntPtr l, ref bool handled)
    {
        if (msg == WM_ENTERSIZEMOVE) { moving = true; Reveal(); }
        else if (msg == WM_EXITSIZEMOVE) DragEnded();
        else if (msg == WM_DISPLAYCHANGE || msg == WM_SETTINGCHANGE || msg == WM_DPICHANGED)
            QueueAlign();
        return IntPtr.Zero;
    }

    void Enter(object sender, MouseEventArgs e)
    {
        outside.Reset();
        if (hidden && Mouse.LeftButton != MouseButtonState.Pressed) Slide(false, false);
    }
    void Loaded(object sender, RoutedEventArgs e) { Attach(); QueueAlign(); }
    void Activated(object sender, EventArgs e) { Reveal(); }
    void GotKeyboardFocus(object sender, KeyboardFocusChangedEventArgs e) { if (hidden) Reveal(); }
    void SizeChanged(object sender, SizeChangedEventArgs e)
    {
        if (Mouse.LeftButton != MouseButtonState.Pressed) QueueAlign();
    }
    void StateChanged(object sender, EventArgs e) { Reveal(); QueueAlign(); }
    void VisibilityChanged(object sender, DependencyPropertyChangedEventArgs e) { Reveal(); QueueAlign(); }
    void Closed(object sender, EventArgs e) { Dispose(); }

    public void Dispose()
    {
        if (disposed) return;
        disposed = true;
        timer.Stop();
        timer.Tick -= Tick;
        if (!source.IsDisposed) source.RemoveHook(Hook);
        window.Loaded -= Loaded;
        window.IsVisibleChanged -= VisibilityChanged;
        window.StateChanged -= StateChanged;
        window.SizeChanged -= SizeChanged;
        window.Activated -= Activated;
        window.MouseEnter -= Enter;
        window.PreviewGotKeyboardFocus -= GotKeyboardFocus;
        window.Closed -= Closed;
        if (root != null) root.SetCurrentValue(UIElement.RenderTransformProperty, original);
    }
}
