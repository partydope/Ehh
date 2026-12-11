using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.Win32;
using SkiaSharp;
using SkiaSharp.Views.Desktop;

namespace Ehh;

public partial class EditorWindow : Window
{
    private static readonly Geometry MaximizeGeo = Geometry.Parse("M 0.5,0.5 L 9.5,0.5 L 9.5,9.5 L 0.5,9.5 Z");
    private static readonly Geometry RestoreGeo = Geometry.Parse("M 2.5,0.5 L 9.5,0.5 L 9.5,7.5 M 0.5,2.5 L 7.5,2.5 L 7.5,9.5 L 0.5,9.5 Z");

    private readonly SKBitmap _croppedBitmap;
    private readonly SKImage _croppedImage;
    private readonly SKShader _checkerShader;

    private SKColor _bgColor = SKColor.Parse("#2B2B2B");
    private bool _lightBackdrop;
    private bool _transparentBg;
    private float _outputScale = 1.0f;

    private bool _autoFit = true;
    private float _zoom = 1.0f;
    private float _panX;
    private float _panY;
    private bool _isPanning;
    private Point _lastPanDip;
    private int _lastViewportW = 1;
    private int _lastViewportH = 1;

    public EditorWindow(SKBitmap croppedBitmap)
    {
        _croppedBitmap = croppedBitmap;
        _croppedImage = SKImage.FromBitmap(_croppedBitmap);
        _checkerShader = CreateCheckerShader();

        InitializeComponent();
        UpdateReadouts();
    }

    private static SKShader CreateCheckerShader()
    {
        const int tile = 10;
        using var bmp = new SKBitmap(tile * 2, tile * 2);
        using var c = new SKCanvas(bmp);
        c.Clear(SKColor.Parse("#171717"));
        using var light = new SKPaint { Color = SKColor.Parse("#1D1D1D") };
        c.DrawRect(0, 0, tile, tile, light);
        c.DrawRect(tile, tile, tile, tile, light);
        return SKShader.CreateBitmap(bmp, SKShaderTileMode.Repeat, SKShaderTileMode.Repeat);
    }

    private void Minimize_Click(object sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;

    private void Maximize_Click(object sender, RoutedEventArgs e)
        => WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;

    private void Close_Click(object sender, RoutedEventArgs e) => Close();

    private void Window_StateChanged(object? sender, EventArgs e)
    {
        if (WindowState == WindowState.Maximized)
        {
            OuterFrame.BorderThickness = new Thickness(7);
            MaxIcon.Data = RestoreGeo;
        }
        else
        {
            OuterFrame.BorderThickness = new Thickness(1);
            MaxIcon.Data = MaximizeGeo;
        }
    }

    private void GetLogicalDimensions(out float pad, out float totalW, out float totalH)
    {
        pad = _transparentBg ? 24f : (float)PaddingSlider.Value;
        totalW = _croppedBitmap.Width + pad * 2f;
        totalH = _croppedBitmap.Height + pad * 2f;
    }

    private float ComputeFitZoom(int viewportW, int viewportH, float totalW, float totalH)
    {
        float availW = Math.Max(32f, viewportW - 48f);
        float availH = Math.Max(32f, viewportH - 48f);
        return Math.Min(1.0f, Math.Min(availW / totalW, availH / totalH));
    }

    private void OnPaintSurface(object? sender, SKPaintSurfaceEventArgs e)
    {
        _lastViewportW = Math.Max(1, e.Info.Width);
        _lastViewportH = Math.Max(1, e.Info.Height);

        var canvas = e.Surface.Canvas;
        using (var checkerPaint = new SKPaint { Shader = _checkerShader })
        {
            canvas.DrawRect(0, 0, _lastViewportW, _lastViewportH, checkerPaint);
        }

        GetLogicalDimensions(out float pad, out float totalW, out float totalH);
        float radius = (float)RadiusSlider.Value;
        float shadowStrength = (float)ShadowSlider.Value / 100f;

        if (_autoFit)
        {
            _zoom = ComputeFitZoom(_lastViewportW, _lastViewportH, totalW, totalH);
            _panX = 0f;
            _panY = 0f;
            ZoomButton.Content = _zoom < 0.995f ? $"Fit ({_zoom * 100f:0}%)" : "100%";
        }

        float drawW = totalW * _zoom;
        float drawH = totalH * _zoom;
        float originX = (_lastViewportW - drawW) / 2f + _panX;
        float originY = (_lastViewportH - drawH) / 2f + _panY;

        if (!_transparentBg)
        {
            using var bgPaint = new SKPaint { Color = _bgColor };
            canvas.DrawRect(originX, originY, drawW, drawH, bgPaint);
        }

        float cardX = originX + pad * _zoom;
        float cardY = originY + pad * _zoom;
        float cardW = _croppedBitmap.Width * _zoom;
        float cardH = _croppedBitmap.Height * _zoom;
        float scaledRadius = radius * _zoom;

        var cardRect = new SKRect(cardX, cardY, cardX + cardW, cardY + cardH);
        var rrect = new SKRoundRect(cardRect, scaledRadius, scaledRadius);

        if (shadowStrength > 0.01f)
        {
            byte alpha = (byte)(170 * shadowStrength);
            float blur = Math.Min(40f, 18f * _zoom * (0.4f + 0.6f * shadowStrength));
            float dy = 10f * _zoom * (0.4f + 0.6f * shadowStrength);

            using var shadowPaint = new SKPaint
            {
                IsAntialias = true,
                Color = SKColors.Black,
                ImageFilter = SKImageFilter.CreateDropShadowOnly(0, dy, blur, blur, new SKColor(0, 0, 0, alpha))
            };
            canvas.DrawRoundRect(rrect, shadowPaint);
        }

        canvas.Save();
        canvas.ClipRoundRect(rrect, SKClipOperation.Intersect, true);

        var sampling = _zoom < 0.999f
            ? new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.Linear)
            : SKSamplingOptions.Default;
        canvas.DrawImage(_croppedImage, cardRect, sampling);
        canvas.Restore();

        using (var borderPaint = new SKPaint
        {
            IsAntialias = true,
            IsStroke = true,
            StrokeWidth = Math.Max(1f, _zoom),
            Color = _lightBackdrop ? new SKColor(0, 0, 0, 32) : new SKColor(255, 255, 255, 36)
        })
        {
            canvas.DrawRoundRect(rrect, borderPaint);
        }
    }

    private SKImage? RenderFinalImage()
    {
        float s = _outputScale;
        float basePadding = _transparentBg ? 24f : (float)PaddingSlider.Value;
        float padding = basePadding * s;
        float radius = (float)RadiusSlider.Value * s;
        float shadowStrength = (float)ShadowSlider.Value / 100f;

        float elemW = _croppedBitmap.Width * s;
        float elemH = _croppedBitmap.Height * s;

        int outW = Math.Max(1, (int)Math.Round(elemW + padding * 2));
        int outH = Math.Max(1, (int)Math.Round(elemH + padding * 2));

        var info = new SKImageInfo(outW, outH, SKColorType.Bgra8888, SKAlphaType.Premul);
        using var surface = SKSurface.Create(info);
        if (surface == null) return null;

        var canvas = surface.Canvas;
        canvas.Clear(_transparentBg ? SKColors.Transparent : _bgColor);

        var cardRect = new SKRect(padding, padding, padding + elemW, padding + elemH);
        var rrect = new SKRoundRect(cardRect, radius, radius);

        if (shadowStrength > 0.01f)
        {
            byte alpha = (byte)(170 * shadowStrength);
            float blur = 20f * s * (0.4f + 0.6f * shadowStrength);
            float dy = 10f * s * (0.4f + 0.6f * shadowStrength);

            using var shadowPaint = new SKPaint
            {
                IsAntialias = true,
                Color = SKColors.Black,
                ImageFilter = SKImageFilter.CreateDropShadowOnly(0, dy, blur, blur, new SKColor(0, 0, 0, alpha))
            };
            canvas.DrawRoundRect(rrect, shadowPaint);
        }

        canvas.Save();
        canvas.ClipRoundRect(rrect, SKClipOperation.Intersect, true);

        var sampling = s > 1.01f
            ? new SKSamplingOptions(SKCubicResampler.CatmullRom)
            : SKSamplingOptions.Default;
        canvas.DrawImage(_croppedImage, cardRect, sampling);
        canvas.Restore();

        using (var borderPaint = new SKPaint
        {
            IsAntialias = true,
            IsStroke = true,
            StrokeWidth = 1f * s,
            Color = _lightBackdrop ? new SKColor(0, 0, 0, 32) : new SKColor(255, 255, 255, 36)
        })
        {
            canvas.DrawRoundRect(rrect, borderPaint);
        }

        return surface.Snapshot();
    }

    private void SetZoomAtPoint(float newZoom, Point cursorDip)
    {
        newZoom = Math.Clamp(newZoom, 0.15f, 8.0f);

        var source = PresentationSource.FromVisual(this);
        Matrix toDevice = source?.CompositionTarget?.TransformToDevice ?? Matrix.Identity;
        Point cursorPx = toDevice.Transform(cursorDip);

        float cx = _lastViewportW / 2f;
        float cy = _lastViewportH / 2f;
        float ratio = newZoom / _zoom;

        _panX = ((float)cursorPx.X - cx) * (1f - ratio) + _panX * ratio;
        _panY = ((float)cursorPx.Y - cy) * (1f - ratio) + _panY * ratio;
        _zoom = newZoom;
        _autoFit = false;

        ZoomButton.Content = $"{_zoom * 100f:0}%";
        CanvasView.InvalidateVisual();
    }

    private void CanvasView_MouseWheel(object sender, MouseWheelEventArgs e)
    {
        float factor = e.Delta > 0 ? 1.18f : (1f / 1.18f);
        SetZoomAtPoint(_zoom * factor, e.GetPosition(CanvasView));
        e.Handled = true;
    }

    private void CanvasView_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ClickCount == 2)
        {
            ToggleFitOrHundred();
            return;
        }

        _isPanning = true;
        _lastPanDip = e.GetPosition(CanvasView);
        CanvasView.CaptureMouse();
    }

    private void CanvasView_MouseMove(object sender, MouseEventArgs e)
    {
        if (!_isPanning) return;

        Point currentDip = e.GetPosition(CanvasView);
        var source = PresentationSource.FromVisual(this);
        Matrix toDevice = source?.CompositionTarget?.TransformToDevice ?? Matrix.Identity;

        Vector deltaPx = toDevice.Transform(currentDip - _lastPanDip);
        _lastPanDip = currentDip;

        _autoFit = false;
        _panX += (float)deltaPx.X;
        _panY += (float)deltaPx.Y;
        ZoomButton.Content = $"{_zoom * 100f:0}%";
        CanvasView.InvalidateVisual();
    }

    private void CanvasView_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (_isPanning)
        {
            _isPanning = false;
            CanvasView.ReleaseMouseCapture();
        }
    }

    private void ToggleFitOrHundred()
    {
        GetLogicalDimensions(out _, out float totalW, out float totalH);
        float fitZoom = ComputeFitZoom(_lastViewportW, _lastViewportH, totalW, totalH);

        if (_autoFit && fitZoom < 0.99f)
        {
            _autoFit = false;
            _zoom = 1.0f;
            _panX = 0f;
            _panY = 0f;
            ZoomButton.Content = "100%";
        }
        else
        {
            _autoFit = true;
            _panX = 0f;
            _panY = 0f;
        }
        CanvasView.InvalidateVisual();
    }

    private void ZoomButton_Click(object sender, RoutedEventArgs e) => ToggleFitOrHundred();

    private void RefreshPreview()
    {
        UpdateReadouts();
        CanvasView?.InvalidateVisual();
    }

    private void UpdateReadouts()
    {
        if (_croppedBitmap == null || PaddingValText == null || RadiusValText == null || ShadowValText == null || ResolutionLabel == null)
            return;

        int pad = _transparentBg ? 24 : (int)PaddingSlider.Value;
        PaddingValText.Text = $"{pad}";
        RadiusValText.Text = $"{(int)RadiusSlider.Value}";
        ShadowValText.Text = $"{(int)ShadowSlider.Value}%";

        int outW = (int)Math.Round((_croppedBitmap.Width + pad * 2) * _outputScale);
        int outH = (int)Math.Round((_croppedBitmap.Height + pad * 2) * _outputScale);
        ResolutionLabel.Text = $"{outW} × {outH} px";
    }

    private void Slider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
        => RefreshPreview();

    private void ScalePill_Checked(object sender, RoutedEventArgs e)
    {
        if (sender is RadioButton rb && rb.Tag is string tag
            && float.TryParse(tag, NumberStyles.Float, CultureInfo.InvariantCulture, out float parsed))
        {
            _outputScale = parsed;
            RefreshPreview();
        }
    }

    private void SetSolid(string hex, bool light = false)
    {
        _transparentBg = false;
        _lightBackdrop = light;
        _bgColor = SKColor.Parse(hex);
        RefreshPreview();
    }

    private void PresetCharcoal_Click(object sender, RoutedEventArgs e) => SetSolid("#2B2B2B");
    private void PresetObsidian_Click(object sender, RoutedEventArgs e) => SetSolid("#141414");
    private void PresetLight_Click(object sender, RoutedEventArgs e) => SetSolid("#E6E6E6", light: true);
    private void PresetSlate_Click(object sender, RoutedEventArgs e) => SetSolid("#26303D");
    private void PresetCobalt_Click(object sender, RoutedEventArgs e) => SetSolid("#1B3B6F");

    private void PresetTransparent_Click(object sender, RoutedEventArgs e)
    {
        _transparentBg = true;
        _lightBackdrop = false;
        RefreshPreview();
    }

    private void Window_KeyDown(object sender, KeyEventArgs e)
    {
        bool ctrl = (Keyboard.Modifiers & ModifierKeys.Control) == ModifierKeys.Control;
        if (ctrl && e.Key == Key.C)
        {
            CopyClipboard_Click(sender, e);
        }
        else if (ctrl && (e.Key == Key.OemPlus || e.Key == Key.Add))
        {
            SetZoomAtPoint(_zoom * 1.25f, new Point(CanvasView.ActualWidth / 2.0, CanvasView.ActualHeight / 2.0));
        }
        else if (ctrl && (e.Key == Key.OemMinus || e.Key == Key.Subtract))
        {
            SetZoomAtPoint(_zoom / 1.25f, new Point(CanvasView.ActualWidth / 2.0, CanvasView.ActualHeight / 2.0));
        }
        else if (ctrl && (e.Key == Key.D0 || e.Key == Key.NumPad0))
        {
            _autoFit = true;
            CanvasView.InvalidateVisual();
        }
        else if (e.Key == Key.Escape)
        {
            Close();
        }
    }

    private async void CopyClipboard_Click(object sender, RoutedEventArgs e)
    {
        using var image = RenderFinalImage();
        if (image == null) return;

        using var data = image.Encode(SKEncodedImageFormat.Png, 100);
        byte[] pngBytes = data.ToArray();

        var dataObject = new DataObject();
        dataObject.SetData("PNG", new MemoryStream(pngBytes), false);

        var decoder = BitmapFrame.Create(new MemoryStream(pngBytes), BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
        dataObject.SetImage(decoder);

        Clipboard.SetDataObject(dataObject, true);

        CopyButton.Content = "Copied";
        await Task.Delay(900);
        if (IsLoaded)
            CopyButton.Content = "Copy";
    }

    private void SavePng_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new SaveFileDialog
        {
            Filter = "PNG Image (*.png)|*.png",
            FileName = $"ehh-{_outputScale:0.#}x-{DateTime.Now:yyyyMMdd-HHmmss}.png"
        };

        if (dialog.ShowDialog() == true)
        {
            using var image = RenderFinalImage();
            using var data = image?.Encode(SKEncodedImageFormat.Png, 100);
            if (data != null)
            {
                File.WriteAllBytes(dialog.FileName, data.ToArray());
            }
        }
    }

    protected override void OnClosed(EventArgs e)
    {
        _checkerShader?.Dispose();
        _croppedImage?.Dispose();
        _croppedBitmap?.Dispose();
        base.OnClosed(e);
    }
}
