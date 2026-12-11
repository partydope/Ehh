using System.ComponentModel;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using SkiaSharp;
using Drawing = System.Drawing;
using WinForms = System.Windows.Forms;

namespace Ehh;

public partial class MainWindow : Window
{
    private const int HOTKEY_ID = 9001;
    private static readonly string ConfigDir = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Ehh");
    private static readonly string ConfigPath = Path.Combine(ConfigDir, "keybind.cfg");

    private HwndSource? _hwndSource;
    private WinForms.NotifyIcon? _trayIcon;
    private Drawing.Icon? _trayDrawingIcon;
    private WinForms.ToolStripMenuItem? _captureMenuItem;

    private uint _modifiers = NativeMethods.MOD_CONTROL | NativeMethods.MOD_SHIFT;
    private uint _vk = NativeMethods.VK_2;
    private bool _isRecordingHotkey;
    private bool _isCapturing;
    private bool _allowExit;

    [DllImport("user32.dll", CharSet = CharSet.Auto)]
    private static extern bool DestroyIcon(IntPtr handle);

    public MainWindow()
    {
        InitializeComponent();
        LoadSavedHotkey();
        SetupTrayIcon();
    }

    private void LoadSavedHotkey()
    {
        try
        {
            if (File.Exists(ConfigPath))
            {
                var parts = File.ReadAllText(ConfigPath).Trim().Split(',');
                if (parts.Length == 2
                    && uint.TryParse(parts[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out uint mod)
                    && uint.TryParse(parts[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out uint vk)
                    && vk != 0)
                {
                    _modifiers = mod;
                    _vk = vk;
                }
            }
        }
        catch { }

        ShortcutButton.Content = FormatHotkey(_modifiers, _vk);
    }

    private void SaveHotkey()
    {
        try
        {
            Directory.CreateDirectory(ConfigDir);
            File.WriteAllText(ConfigPath, $"{_modifiers},{_vk}");
        }
        catch { }
    }

    private static string FormatHotkey(uint modifiers, uint vk)
    {
        var parts = new List<string>(4);
        if ((modifiers & NativeMethods.MOD_CONTROL) != 0) parts.Add("Ctrl");
        if ((modifiers & NativeMethods.MOD_ALT) != 0) parts.Add("Alt");
        if ((modifiers & NativeMethods.MOD_SHIFT) != 0) parts.Add("Shift");
        if ((modifiers & NativeMethods.MOD_WIN) != 0) parts.Add("Win");

        Key key = KeyInterop.KeyFromVirtualKey((int)vk);
        string keyName = key switch
        {
            >= Key.D0 and <= Key.D9 => ((char)('0' + (key - Key.D0))).ToString(),
            >= Key.NumPad0 and <= Key.NumPad9 => $"Num{key - Key.NumPad0}",
            Key.OemPlus => "+",
            Key.OemMinus => "-",
            Key.OemComma => ",",
            Key.OemPeriod => ".",
            _ => key.ToString()
        };
        parts.Add(keyName);
        return string.Join(" + ", parts);
    }

    private void SetupTrayIcon()
    {
        _trayDrawingIcon = LoadTrayIcon();

        var menu = new WinForms.ContextMenuStrip();
        _captureMenuItem = new WinForms.ToolStripMenuItem($"Capture ({FormatHotkey(_modifiers, _vk)})", null, (_, _) => StartCaptureSession());
        menu.Items.Add(_captureMenuItem);
        menu.Items.Add("Open", null, (_, _) => RestoreFromTray());
        menu.Items.Add(new WinForms.ToolStripSeparator());
        menu.Items.Add("Exit", null, (_, _) => ExitApplication());

        _trayIcon = new WinForms.NotifyIcon
        {
            Icon = _trayDrawingIcon,
            Text = "Ehh",
            ContextMenuStrip = menu,
            Visible = true
        };

        _trayIcon.MouseClick += (_, e) =>
        {
            if (e.Button == WinForms.MouseButtons.Left)
                RestoreFromTray();
        };
    }

    private static Drawing.Icon LoadTrayIcon()
    {
        var streamInfo = Application.GetResourceStream(new Uri("pack://application:,,,/icon.png"));
        using var src = new Drawing.Bitmap(streamInfo!.Stream);
        using var resized = new Drawing.Bitmap(src, new Drawing.Size(32, 32));

        IntPtr hIcon = resized.GetHicon();
        try
        {
            return (Drawing.Icon)Drawing.Icon.FromHandle(hIcon).Clone();
        }
        finally
        {
            DestroyIcon(hIcon);
        }
    }

    private void RestoreFromTray()
    {
        Show();
        WindowState = WindowState.Normal;
        Activate();
    }

    private void HideToTray_Click(object sender, RoutedEventArgs e)
    {
        CancelHotkeyRecording();
        Hide();
    }

    protected override void OnClosing(CancelEventArgs e)
    {
        if (!_allowExit)
        {
            CancelHotkeyRecording();
            e.Cancel = true;
            Hide();
            return;
        }
        base.OnClosing(e);
    }

    private void ExitApplication()
    {
        _allowExit = true;
        if (_trayIcon != null)
        {
            _trayIcon.Visible = false;
            _trayIcon.Dispose();
        }
        _trayDrawingIcon?.Dispose();
        Application.Current.Shutdown();
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);

        IntPtr hwnd = new WindowInteropHelper(this).Handle;
        _hwndSource = HwndSource.FromHwnd(hwnd);
        _hwndSource?.AddHook(WndProc);

        RegisterCurrentHotkey(showWarningOnFail: true);
    }

    private bool RegisterCurrentHotkey(bool showWarningOnFail)
    {
        if (_hwndSource == null) return false;
        NativeMethods.UnregisterHotKey(_hwndSource.Handle, HOTKEY_ID);

        bool ok = NativeMethods.RegisterHotKey(
            _hwndSource.Handle,
            HOTKEY_ID,
            _modifiers | NativeMethods.MOD_NOREPEAT,
            _vk);

        string label = FormatHotkey(_modifiers, _vk);
        ShortcutButton.Content = label;
        if (_captureMenuItem != null)
            _captureMenuItem.Text = $"Capture ({label})";

        if (!ok && showWarningOnFail)
        {
            MessageBox.Show($"Shortcut {label} is already in use by another application.",
                "Ehh", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
        return ok;
    }

    private void ShortcutButton_Click(object sender, RoutedEventArgs e)
    {
        if (_isRecordingHotkey)
        {
            CancelHotkeyRecording();
            return;
        }

        _isRecordingHotkey = true;
        if (_hwndSource != null)
            NativeMethods.UnregisterHotKey(_hwndSource.Handle, HOTKEY_ID);

        ShortcutButton.Content = "Press keys...";
    }

    private void CancelHotkeyRecording()
    {
        if (!_isRecordingHotkey) return;
        _isRecordingHotkey = false;
        RegisterCurrentHotkey(showWarningOnFail: false);
    }

    private void Window_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (!_isRecordingHotkey) return;

        e.Handled = true;
        Key key = e.Key == Key.System ? e.SystemKey : e.Key;

        if (key is Key.LeftCtrl or Key.RightCtrl or Key.LeftShift or Key.RightShift
            or Key.LeftAlt or Key.RightAlt or Key.LWin or Key.RWin)
        {
            return;
        }

        if (key == Key.Escape && Keyboard.Modifiers == ModifierKeys.None)
        {
            CancelHotkeyRecording();
            return;
        }

        uint newMods = 0;
        if ((Keyboard.Modifiers & ModifierKeys.Control) != 0) newMods |= NativeMethods.MOD_CONTROL;
        if ((Keyboard.Modifiers & ModifierKeys.Alt) != 0) newMods |= NativeMethods.MOD_ALT;
        if ((Keyboard.Modifiers & ModifierKeys.Shift) != 0) newMods |= NativeMethods.MOD_SHIFT;
        if ((Keyboard.Modifiers & ModifierKeys.Windows) != 0) newMods |= NativeMethods.MOD_WIN;

        uint newVk = (uint)KeyInterop.VirtualKeyFromKey(key);
        if (newVk == 0) return;

        uint prevMods = _modifiers;
        uint prevVk = _vk;

        _modifiers = newMods;
        _vk = newVk;
        _isRecordingHotkey = false;

        if (RegisterCurrentHotkey(showWarningOnFail: false))
        {
            SaveHotkey();
        }
        else
        {
            _modifiers = prevMods;
            _vk = prevVk;
            RegisterCurrentHotkey(showWarningOnFail: false);
            ShortcutButton.Content = "In use";
        }
    }

    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == NativeMethods.WM_HOTKEY && wParam.ToInt32() == HOTKEY_ID && !_isRecordingHotkey)
        {
            StartCaptureSession();
            handled = true;
        }
        return IntPtr.Zero;
    }

    private async void CaptureImmediate_Click(object sender, RoutedEventArgs e)
    {
        CancelHotkeyRecording();
        Hide();
        await Task.Delay(70);
        StartCaptureSession();
    }

    private void StartCaptureSession()
    {
        if (_isCapturing) return;
        _isCapturing = true;

        IntPtr targetHwnd = NativeMethods.GetForegroundWindow();
        var (fullBitmap, virtualLeft, virtualTop) = NativeMethods.CaptureVirtualScreen();

        var overlay = new OverlayWindow(virtualLeft, virtualTop, fullBitmap.Width, fullBitmap.Height);
        overlay.PrimeForegroundWindow(targetHwnd);

        overlay.CaptureFinished += selectedRect =>
        {
            _isCapturing = false;

            if (!selectedRect.HasValue)
            {
                fullBitmap.Dispose();
                return;
            }

            Rect r = selectedRect.Value;
            int x = Math.Clamp((int)r.X - virtualLeft, 0, fullBitmap.Width - 1);
            int y = Math.Clamp((int)r.Y - virtualTop, 0, fullBitmap.Height - 1);
            int w = Math.Clamp((int)r.Width, 1, fullBitmap.Width - x);
            int h = Math.Clamp((int)r.Height, 1, fullBitmap.Height - y);

            var cropped = new SKBitmap(w, h, SKColorType.Bgra8888, SKAlphaType.Premul);
            using (var cropCanvas = new SKCanvas(cropped))
            {
                using var fullImage = SKImage.FromBitmap(fullBitmap);
                cropCanvas.DrawImage(fullImage, SKRect.Create(x, y, w, h), SKRect.Create(0, 0, w, h), SKSamplingOptions.Default);
            }
            fullBitmap.Dispose();

            if (cropped.Width > 0)
            {
                var editor = new EditorWindow(cropped);
                editor.Show();
                editor.Activate();
            }
        };

        overlay.Show();
    }

    protected override void OnClosed(EventArgs e)
    {
        if (_hwndSource != null)
        {
            NativeMethods.UnregisterHotKey(_hwndSource.Handle, HOTKEY_ID);
            _hwndSource.RemoveHook(WndProc);
        }
        base.OnClosed(e);
    }
}
