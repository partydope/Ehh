using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;

namespace Ehh;

public partial class OverlayWindow : Window
{
    private readonly ElementInspector _inspector = ElementInspector.Instance;
    private readonly int _virtualLeft;
    private readonly int _virtualTop;
    private readonly int _virtualWidth;
    private readonly int _virtualHeight;

    private IntPtr _mouseHook = IntPtr.Zero;
    private IntPtr _keyboardHook = IntPtr.Zero;
    private NativeMethods.LowLevelProc? _mouseProc;
    private NativeMethods.LowLevelProc? _keyboardProc;

    private Rect? _selectedPhysicalRect;
    private Matrix _toDip = Matrix.Identity;
    private bool _swallowNextMouseUp;
    private bool _completed;
    private int _latestMouseX;
    private int _latestMouseY;
    private int _inspectQueued;

    public event Action<Rect?>? CaptureFinished;

    public OverlayWindow(int virtualLeft, int virtualTop, int virtualWidth, int virtualHeight)
    {
        InitializeComponent();
        _inspector.Reset();
        _virtualLeft = virtualLeft;
        _virtualTop = virtualTop;
        _virtualWidth = virtualWidth;
        _virtualHeight = virtualHeight;
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);

        IntPtr hwnd = new WindowInteropHelper(this).Handle;
        int exStyle = NativeMethods.GetWindowLong(hwnd, NativeMethods.GWL_EXSTYLE);
        NativeMethods.SetWindowLong(hwnd, NativeMethods.GWL_EXSTYLE,
            exStyle | NativeMethods.WS_EX_LAYERED | NativeMethods.WS_EX_TRANSPARENT
                    | NativeMethods.WS_EX_TOOLWINDOW | NativeMethods.WS_EX_NOACTIVATE);

        NativeMethods.SetWindowPos(hwnd, NativeMethods.HWND_TOPMOST,
            _virtualLeft, _virtualTop, _virtualWidth, _virtualHeight,
            NativeMethods.SWP_NOACTIVATE | NativeMethods.SWP_SHOWWINDOW);

        var source = PresentationSource.FromVisual(this);
        _toDip = source?.CompositionTarget?.TransformFromDevice ?? Matrix.Identity;

        InstallHooks();

        if (NativeMethods.GetCursorPos(out var pt))
        {
            UpdateHighlight(_inspector.InspectAt(pt.x, pt.y));
        }
    }

    public void PrimeForegroundWindow(IntPtr foregroundHwnd)
    {
        _inspector.WakeForegroundWindow(foregroundHwnd);
    }

    private void InstallHooks()
    {
        using var curProcess = Process.GetCurrentProcess();
        using var curModule = curProcess.MainModule!;
        IntPtr hMod = NativeMethods.GetModuleHandle(curModule.ModuleName);

        _mouseProc = MouseHookCallback;
        _keyboardProc = KeyboardHookCallback;

        _mouseHook = NativeMethods.SetWindowsHookEx(NativeMethods.WH_MOUSE_LL, _mouseProc, hMod, 0);
        _keyboardHook = NativeMethods.SetWindowsHookEx(NativeMethods.WH_KEYBOARD_LL, _keyboardProc, hMod, 0);
    }

    private void RemoveHooks()
    {
        if (_mouseHook != IntPtr.Zero)
        {
            NativeMethods.UnhookWindowsHookEx(_mouseHook);
            _mouseHook = IntPtr.Zero;
        }
        if (_keyboardHook != IntPtr.Zero)
        {
            NativeMethods.UnhookWindowsHookEx(_keyboardHook);
            _keyboardHook = IntPtr.Zero;
        }
    }

    private IntPtr MouseHookCallback(int nCode, IntPtr wParam, IntPtr lParam)
    {
        if (nCode >= 0 && !_completed)
        {
            int msg = wParam.ToInt32();
            var info = Marshal.PtrToStructure<NativeMethods.MSLLHOOKSTRUCT>(lParam);

            switch (msg)
            {
                case NativeMethods.WM_MOUSEMOVE:
                    _latestMouseX = info.pt.x;
                    _latestMouseY = info.pt.y;
                    if (Interlocked.Exchange(ref _inspectQueued, 1) == 0)
                    {
                        Dispatcher.BeginInvoke(() =>
                        {
                            Interlocked.Exchange(ref _inspectQueued, 0);
                            if (_completed) return;
                            UpdateHighlight(_inspector.InspectAt(_latestMouseX, _latestMouseY));
                        });
                    }
                    break;

                case NativeMethods.WM_MOUSEWHEEL:
                    short delta = (short)((info.mouseData >> 16) & 0xFFFF);
                    bool expand = delta > 0;
                    Dispatcher.BeginInvoke(() =>
                    {
                        if (_completed) return;
                        UpdateHighlight(expand ? _inspector.ExpandToParent() : _inspector.ShrinkToChild());
                    });
                    return (IntPtr)1;

                case NativeMethods.WM_LBUTTONDOWN:
                    _swallowNextMouseUp = true;
                    Finish(_selectedPhysicalRect);
                    return (IntPtr)1;

                case NativeMethods.WM_LBUTTONUP:
                    if (_swallowNextMouseUp)
                    {
                        _swallowNextMouseUp = false;
                        return (IntPtr)1;
                    }
                    break;

                case NativeMethods.WM_RBUTTONDOWN:
                    Finish(null);
                    return (IntPtr)1;
            }
        }

        return NativeMethods.CallNextHookEx(_mouseHook, nCode, wParam, lParam);
    }

    private IntPtr KeyboardHookCallback(int nCode, IntPtr wParam, IntPtr lParam)
    {
        if (nCode >= 0 && !_completed && wParam.ToInt32() == NativeMethods.WM_KEYDOWN)
        {
            int vkCode = Marshal.ReadInt32(lParam);
            if (vkCode == NativeMethods.VK_ESCAPE)
            {
                Finish(null);
                return (IntPtr)1;
            }
        }

        return NativeMethods.CallNextHookEx(_keyboardHook, nCode, wParam, lParam);
    }

    private void UpdateHighlight(Rect? physicalRect)
    {
        _selectedPhysicalRect = physicalRect;

        if (!physicalRect.HasValue)
        {
            SelectionBox.Visibility = Visibility.Collapsed;
            return;
        }

        Rect r = physicalRect.Value;
        Point topLeft = _toDip.Transform(new Point(r.X - _virtualLeft, r.Y - _virtualTop));
        Point bottomRight = _toDip.Transform(new Point(r.Right - _virtualLeft, r.Bottom - _virtualTop));

        Canvas.SetLeft(SelectionBox, topLeft.X);
        Canvas.SetTop(SelectionBox, topLeft.Y);
        SelectionBox.Width = Math.Max(1, bottomRight.X - topLeft.X);
        SelectionBox.Height = Math.Max(1, bottomRight.Y - topLeft.Y);
        SelectionBox.Visibility = Visibility.Visible;
    }

    private void Finish(Rect? chosenRect)
    {
        if (_completed) return;
        _completed = true;
        RemoveHooks();

        Dispatcher.BeginInvoke(() =>
        {
            Close();
            CaptureFinished?.Invoke(chosenRect);
        });
    }

    protected override void OnClosed(EventArgs e)
    {
        RemoveHooks();
        base.OnClosed(e);
    }
}
