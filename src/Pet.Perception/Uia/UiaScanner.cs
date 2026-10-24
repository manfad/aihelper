using System.Diagnostics;
using System.Windows.Automation;
using Pet.Common.Perception;
using Pet.Perception.Desktop;
using Pet.Perception.Interop;
using Pet.Privacy;

namespace Pet.Perception.Uia;

/// <summary>
/// The tiered UI Automation scan of plan section 4.2 on top of managed <c>System.Windows.Automation</c>:
/// (1) Win32 enumeration of visible top-level windows in z-order, (2) deep walk of the foreground window and of
/// recently appeared windows, (3) shallow walk of the rest, (4) filtering, (5) label resolution, (6) stable ids.
/// Every UIA call runs on one dedicated MTA thread. Windows on the exclusion list are listed but never walked.
/// </summary>
public sealed class UiaScanner : IUiTreeScanner, IDisposable
{
    private static readonly TimeSpan LocateTimeout = TimeSpan.FromSeconds(1.5);
    private const int MaxScrollAncestors = 20;

    private static readonly Condition VerticalScrollBar = new AndCondition(
        new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.ScrollBar),
        new PropertyCondition(AutomationElement.OrientationProperty, OrientationType.Vertical));

    private readonly UiaThread _thread = new();
    private UiaWindowWalker? _walker;

    /// <summary>Creates a scanner with the given (or default) limits.</summary>
    public UiaScanner(ScanLimits? limits = null) => Limits = limits ?? new ScanLimits();

    /// <summary>Caps and budgets in use. Replaceable between sessions (the next scan uses the new value).</summary>
    public ScanLimits Limits { get; set; }

    /// <summary>
    /// True when the element with keyboard focus is a password field (plan section 7, auto-pause). One UI Automation
    /// read of the focused element (its value is never read); false when nothing is focused or it vanished.
    /// </summary>
    /// <param name="permit">Capture permission (UI Automation reads go through the gate).</param>
    public async Task<bool> IsFocusedPasswordAsync(CapturePermit permit)
    {
        permit.ThrowIfRevoked();
        var lookup = _thread.Run(() =>
        {
            permit.ThrowIfRevoked();
            try
            {
                var focused = AutomationElement.FocusedElement;
                return focused is not null && focused.Current.ProcessId != Environment.ProcessId && focused.Current.IsPassword;
            }
            catch (Exception ex) when (ex is ElementNotAvailableException or InvalidOperationException or System.Runtime.InteropServices.COMException)
            {
                return false;
            }
        });
        return await lookup.WaitAsync(LocateTimeout, permit.Token).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task<UiScanResult> ScanAsync(UiScanRequest request, CapturePermit permit)
    {
        permit.ThrowIfRevoked();
        var scan = _thread.Run(() => Scan(request, permit));
        return await scan.WaitAsync(Limits.ScanTimeout, permit.Token).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task<UiElementLocation?> LocateAsync(ElementRef element, nint window, CapturePermit permit)
    {
        permit.ThrowIfRevoked();
        var lookup = _thread.Run(() => Locate(element, window, permit.Token));
        return await lookup.WaitAsync(LocateTimeout, permit.Token).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task<UiScrollTarget?> FindScrollTargetAsync(ElementRef element, CapturePermit permit)
    {
        permit.ThrowIfRevoked();
        var lookup = _thread.Run(() => FindScrollTarget(element, permit.Token));
        return await lookup.WaitAsync(LocateTimeout, permit.Token).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public void Dispose() => _thread.Dispose();

    private UiElementLocation? Locate(ElementRef element, nint window, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        _walker ??= new UiaWindowWalker();
        if (_walker.Seen.TryGetValue(element, out var remembered) && UiaNode.CurrentLocation(remembered) is { } location)
        {
            return location;
        }

        // Not remembered (or its provider dropped it): walk that one window deeply and look for the id.
        var target = TopLevelWindows.Enumerate().FirstOrDefault(w => w.Hwnd == window);
        if (target is null)
        {
            return null;
        }

        var walk = _walker.Walk(target, deep: true, target.Rect, Limits, token);
        return walk.Elements.FirstOrDefault(e => e.Id == element) is { } found ? new UiElementLocation(found.Rect, found.Offscreen) : null;
    }

    /// <summary>Walks up from the remembered element to the first scrollable ancestor and looks for its vertical scroll bar.</summary>
    private UiScrollTarget? FindScrollTarget(ElementRef element, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (_walker?.Seen.TryGetValue(element, out var remembered) != true || remembered is null)
        {
            return null;
        }

        try
        {
            var target = UiaNode.ToPixels(remembered.Current.BoundingRectangle);
            var walker = TreeWalker.ControlViewWalker;
            var node = walker.GetParent(remembered);
            for (var depth = 0; node is not null && depth < MaxScrollAncestors; depth++)
            {
                token.ThrowIfCancellationRequested();
                if (node.GetCurrentPropertyValue(AutomationElement.IsScrollPatternAvailableProperty) is true)
                {
                    var container = UiaNode.ToPixels(node.Current.BoundingRectangle);
                    var direction = target.IsEmpty ? 0 : target.Top >= container.Bottom ? 1 : target.Bottom <= container.Top ? -1 : 0;
                    var bar = node.FindFirst(TreeScope.Children, VerticalScrollBar);
                    if (bar is not null && !bar.Current.IsOffscreen && UiaNode.ToPixels(bar.Current.BoundingRectangle) is { IsEmpty: false } barRect)
                    {
                        return new UiScrollTarget(barRect, IsScrollBar: true, direction);
                    }

                    if (!container.IsEmpty)
                    {
                        return new UiScrollTarget(container, IsScrollBar: false, direction);
                    }
                }

                node = walker.GetParent(node);
            }
        }
        catch (Exception ex) when (UiaNode.IsGone(ex))
        {
            return null;
        }

        return null;
    }

    private UiScanResult Scan(UiScanRequest request, CapturePermit permit)
    {
        var clock = Stopwatch.StartNew();
        _walker ??= new UiaWindowWalker();
        _walker.Seen.Clear();
        var token = permit.Token;

        var scoped = request.Scope is Scope.Window picked ? picked.Hwnd : 0;
        var scopedPid = scoped != 0 ? Win32.GetProcessId(scoped) : 0;
        var windows = TopLevelWindows.Enumerate(request.Area);
        var scopedZ = scoped != 0 ? windows.Select(w => w.Hwnd).ToList().IndexOf(scoped) : -1;
        var result = new List<WindowInfo>(windows.Count);
        for (var z = 0; z < windows.Count; z++)
        {
            token.ThrowIfCancellationRequested();
            var window = windows[z];
            var excluded = request.SkipWalk?.Invoke(window.ProcessName, window.Title) == true;
            // Window scope: the picked window plus what its app opened on top of it (same rule as ScopeFilter).
            var inScope = scoped == 0 || window.Hwnd == scoped || (window.ProcessId == scopedPid && z < scopedZ);
            var deep = window.Hwnd == request.Foreground || window.Hwnd == scoped || request.RecentWindows.Contains(window.Hwnd);
            var hung = Win32.IsHung(window.Hwnd);

            // An elevated window is invisible to this (non-elevated) UIA client: do not even try; it has pixels only.
            var walk = !excluded && inScope && !hung && !window.Elevated
                ? _walker.Walk(window, deep, request.Area, Limits, token)
                : new WindowWalk([], TimedOut: hung, Truncated: false, Unavailable: window.Elevated && !excluded);

            result.Add(new WindowInfo
            {
                Id = $"w{z + 1}",
                Hwnd = window.Hwnd,
                Title = window.Title,
                Process = window.ProcessName,
                ProcessId = window.ProcessId,
                ClassName = window.ClassName,
                Rect = window.Rect,
                Z = z,
                IsForeground = window.Hwnd == request.Foreground,
                Deep = deep && !excluded && inScope && !hung && !window.Elevated,
                TimedOut = walk.TimedOut,
                Truncated = walk.Truncated,
                UiaUnavailable = walk.Unavailable,
                UiaUnavailableReason = walk.Unavailable && window.Elevated ? WindowInfo.ElevatedReason : null,
                Elements = walk.Elements,
            });
        }

        return new UiScanResult(result, clock.Elapsed);
    }
}
