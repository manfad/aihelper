using System.Diagnostics;
using System.Windows.Automation;
using Pet.Common.Perception;
using Pet.Common.Reasoning;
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
    private static readonly TimeSpan OperateTimeout = TimeSpan.FromSeconds(5);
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

    /// <summary>
    /// Operates one element of the last scan for an approved invoke action (M7): finds it by its stable id (the same
    /// single-element lookup as <see cref="LocateAsync"/>) and calls InvokePattern.Invoke, TogglePattern.Toggle or
    /// ValuePattern.SetValue on it. Never synthetic mouse or keyboard input. It runs on the UI Automation thread without a
    /// capture permit: nothing is captured and nothing read here goes to a model. Fails cleanly (a result with a problem,
    /// no exception) when the element is gone, disabled, read-only, a password field (for SetValue), or lacks the pattern.
    /// </summary>
    /// <param name="element">The element's stable id.</param>
    /// <param name="window">The top-level window it lives in (walked once when the element is not remembered).</param>
    /// <param name="kind">Which pattern to use.</param>
    /// <param name="value">The text for <see cref="InvokeKind.SetValue"/>; ignored otherwise.</param>
    /// <param name="cancellationToken">Stops waiting (the call itself cannot be taken back once made).</param>
    /// <exception cref="TimeoutException">The app did not answer in time.</exception>
    public async Task<UiOperationResult> OperateAsync(ElementRef element, nint window, InvokeKind kind, string? value, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var operation = _thread.Run(() => Operate(element, window, kind, value, cancellationToken));
        return await operation.WaitAsync(OperateTimeout, cancellationToken).ConfigureAwait(false);
    }

    private UiElementLocation? Locate(ElementRef element, nint window, CancellationToken token) =>
        Find(element, window, token) is { } found ? UiaNode.CurrentLocation(found) : null;

    /// <summary>The live element for <paramref name="element"/>: remembered from the last scan, else found by walking its window.</summary>
    private AutomationElement? Find(ElementRef element, nint window, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        _walker ??= new UiaWindowWalker();
        if (_walker.Seen.TryGetValue(element, out var remembered) && UiaNode.CurrentLocation(remembered) is not null)
        {
            return remembered;
        }

        // Not remembered (or its provider dropped it): walk that one window deeply and look for the id.
        var target = TopLevelWindows.Enumerate().FirstOrDefault(w => w.Hwnd == window);
        if (target is null)
        {
            return null;
        }

        _walker.Walk(target, deep: true, target.Rect, Limits, token);
        return _walker.Seen.TryGetValue(element, out var found) && UiaNode.CurrentLocation(found) is not null ? found : null;
    }

    private UiOperationResult Operate(ElementRef id, nint window, InvokeKind kind, string? value, CancellationToken token)
    {
        if (Find(id, window, token) is not { } element)
        {
            return UiOperationResult.Failed("The control is no longer on screen.");
        }

        try
        {
            var current = element.Current;
            if (current.ProcessId == Environment.ProcessId)
            {
                return UiOperationResult.Failed("That control belongs to the pet itself.");
            }

            if (!current.IsEnabled)
            {
                return UiOperationResult.Failed("The control is disabled right now.");
            }

            token.ThrowIfCancellationRequested();
            switch (kind)
            {
                case InvokeKind.Toggle:
                    if (!element.TryGetCurrentPattern(TogglePattern.Pattern, out var togglePattern) || togglePattern is not TogglePattern toggle)
                    {
                        return UiOperationResult.Failed("The control cannot be switched on or off.");
                    }

                    toggle.Toggle();
                    return UiOperationResult.Done($"Toggled; it is now {Describe(toggle.Current.ToggleState)}.");
                case InvokeKind.SetValue:
                    if (current.IsPassword)
                    {
                        return UiOperationResult.Failed("The pet never types into password fields.");
                    }

                    if (!element.TryGetCurrentPattern(ValuePattern.Pattern, out var valuePattern) || valuePattern is not ValuePattern edit)
                    {
                        return UiOperationResult.Failed("The control does not take text.");
                    }

                    if (edit.Current.IsReadOnly)
                    {
                        return UiOperationResult.Failed("The control is read-only.");
                    }

                    edit.SetValue(value ?? string.Empty);
                    return UiOperationResult.Done("The text was entered.");
                default:
                    if (!element.TryGetCurrentPattern(InvokePattern.Pattern, out var invokePattern) || invokePattern is not InvokePattern invoke)
                    {
                        return UiOperationResult.Failed("The control cannot be clicked through UI Automation.");
                    }

                    invoke.Invoke();
                    return UiOperationResult.Done("Clicked.");
            }
        }
        catch (ElementNotEnabledException)
        {
            return UiOperationResult.Failed("The control is disabled right now.");
        }
        catch (Exception ex) when (UiaNode.IsGone(ex))
        {
            return UiOperationResult.Failed("The control went away before it could be operated.");
        }
    }

    private static string Describe(ToggleState state) => state switch
    {
        ToggleState.On => "on",
        ToggleState.Off => "off",
        _ => "in between",
    };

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
