using System.Windows;
using Interop.UIAutomationClient;

namespace Ehh;

public sealed class ElementInspector
{
    public static ElementInspector Instance { get; } = new();

    private readonly CUIAutomation8 _automation = new();
    private readonly IUIAutomationCacheRequest _cacheRequest;
    private readonly Stack<IUIAutomationElement> _history = new();
    private IUIAutomationElement? _currentElement;
    private int _lastX = int.MinValue;
    private int _lastY = int.MinValue;

    private ElementInspector()
    {
        _cacheRequest = _automation.CreateCacheRequest();
        _cacheRequest.AddProperty(30001); // BoundingRectangle
        _cacheRequest.TreeScope = TreeScope.TreeScope_Element;
    }

    public void WarmUp()
    {
        try
        {
            _ = _automation.GetRootElement();
        }
        catch { }
    }

    public void Reset()
    {
        _history.Clear();
        _currentElement = null;
        _lastX = int.MinValue;
        _lastY = int.MinValue;
    }

    public void WakeForegroundWindow(IntPtr hwnd)
    {
        if (hwnd == IntPtr.Zero) return;
        try
        {
            _ = _automation.ElementFromHandle(hwnd);
        }
        catch { }
    }

    public Rect? InspectAt(int screenX, int screenY)
    {
        if (Math.Abs(screenX - _lastX) < 2 && Math.Abs(screenY - _lastY) < 2 && _currentElement != null)
            return ExtractRect(_currentElement);

        _lastX = screenX;
        _lastY = screenY;

        try
        {
            var pt = new tagPOINT { x = screenX, y = screenY };
            var hit = _automation.ElementFromPointBuildCache(pt, _cacheRequest);
            if (hit != null)
            {
                _history.Clear();
                _currentElement = hit;
                return ExtractRect(_currentElement);
            }
        }
        catch { }

        return null;
    }

    public Rect? ExpandToParent()
    {
        if (_currentElement == null) return null;

        try
        {
            var parent = _automation.RawViewWalker.GetParentElementBuildCache(_currentElement, _cacheRequest);
            if (parent != null)
            {
                var rect = ExtractRect(parent);
                if (rect.HasValue && rect.Value.Width < 10000 && rect.Value.Height < 10000)
                {
                    _history.Push(_currentElement);
                    _currentElement = parent;
                    return rect;
                }
            }
        }
        catch { }

        return ExtractRect(_currentElement);
    }

    public Rect? ShrinkToChild()
    {
        if (_history.Count == 0) return ExtractRect(_currentElement);

        _currentElement = _history.Pop();
        return ExtractRect(_currentElement);
    }

    private static Rect? ExtractRect(IUIAutomationElement? element)
    {
        if (element == null) return null;

        var r = element.CachedBoundingRectangle;
        int width = r.right - r.left;
        int height = r.bottom - r.top;

        return (width > 0 && height > 0)
            ? new Rect(r.left, r.top, width, height)
            : null;
    }
}
