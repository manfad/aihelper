using System.Diagnostics;
using System.Windows.Automation;
using Pet.Common.Geometry;
using Pet.Common.Perception;
using Pet.Perception.Desktop;

namespace Pet.Perception.Uia;

/// <summary>Result of walking one window.</summary>
internal sealed record WindowWalk(IReadOnlyList<UiElementInfo> Elements, bool TimedOut, bool Truncated, bool Unavailable);

/// <summary>
/// Walks one top-level window's ControlView tree with a cache request (tiers 2 to 6 of plan section 4.2): depth and
/// element caps, a per-window time budget, per-node tolerance of vanished elements, label resolution and stable ids.
/// Use only on the UIA thread.
/// </summary>
internal sealed class UiaWindowWalker
{
    private static readonly TimeSpan WarmUpRetryDelay = TimeSpan.FromMilliseconds(80);

    private readonly CacheRequest _request = UiaNode.CreateCacheRequest();
    private readonly TreeWalker _walker = TreeWalker.ControlViewWalker;

    /// <summary>Elements kept since the scanner last cleared it, by id, so one can be found again without a scan.</summary>
    public Dictionary<ElementRef, AutomationElement> Seen { get; } = [];

    /// <summary>Walks <paramref name="window"/>.</summary>
    /// <param name="window">The window.</param>
    /// <param name="deep">Deep (foreground / recent) or shallow walk.</param>
    /// <param name="area">Scope rectangle.</param>
    /// <param name="limits">Caps and budget.</param>
    /// <param name="token">Cancels the whole scan (revoked permit).</param>
    public WindowWalk Walk(TopLevelWindow window, bool deep, PixelRect area, ScanLimits limits, CancellationToken token)
    {
        var walk = new Context(window, deep, area, limits, token);
        AutomationElement root;
        try
        {
            root = AutomationElement.FromHandle(window.Hwnd);

            // Warm-up: Chromium and Electron build their tree only once an accessibility client asks for something.
            _ = root.Current.Name;
        }
        catch (Exception ex) when (UiaNode.IsGone(ex) || ex is ArgumentException)
        {
            return new WindowWalk([], TimedOut: false, Truncated: false, Unavailable: true);
        }

        WalkChildren(root, 1, string.Empty, insideActionable: false, walk);
        if (walk.Visited == 0 && deep && !walk.Stopped)
        {
            // An empty first look at a fresh Chromium tree is common; give it one more chance.
            Thread.Sleep(WarmUpRetryDelay);
            WalkChildren(root, 1, string.Empty, insideActionable: false, walk);
        }

        // A normal window always exposes at least its title bar; nothing at all means UIA cannot see into it
        // (typically an elevated app seen from a non-elevated process).
        var unavailable = walk.Visited == 0 && !walk.TimedOut;
        return new WindowWalk(walk.Kept, walk.TimedOut, walk.Truncated, unavailable);
    }

    private void WalkChildren(AutomationElement parent, int depth, string path, bool insideActionable, Context walk)
    {
        AutomationElement? child;
        try
        {
            child = _walker.GetFirstChild(parent, _request);
        }
        catch (Exception ex) when (UiaNode.IsGone(ex))
        {
            return;
        }

        var typeIndexes = new Dictionary<string, int>(StringComparer.Ordinal);
        var precedingText = string.Empty;
        while (child is not null)
        {
            if (walk.ShouldStop())
            {
                return;
            }

            walk.Visited++;
            if (UiaNode.Read(child) is { } node)
            {
                var index = typeIndexes.GetValueOrDefault(node.Type);
                typeIndexes[node.Type] = index + 1;
                var segment = node.AutomationId.Length > 0 ? $"{node.Type}#{node.AutomationId}" : $"{node.Type}[{index}]";
                var childPath = $"{path}/{segment}";

                if (ElementRules.Keep(node, walk.Area, walk.Deep, insideActionable))
                {
                    var info = Describe(node, childPath, precedingText, walk.Window);
                    walk.Kept.Add(info);
                    Seen[info.Id] = node.Element;
                }

                var actionable = ElementRules.IsActionable(node.Type);
                if (node.Type == "Text" && node.Name.Length > 0)
                {
                    precedingText = node.Name;
                }
                else if (actionable)
                {
                    // A label belongs to the next control only.
                    precedingText = string.Empty;
                }

                if (depth < walk.MaxDepth && ElementRules.Descend(node, walk.Area))
                {
                    WalkChildren(child, depth + 1, childPath, actionable, walk);
                }
            }

            try
            {
                child = _walker.GetNextSibling(child, _request);
            }
            catch (Exception ex) when (UiaNode.IsGone(ex))
            {
                return;
            }
        }
    }

    private static UiElementInfo Describe(UiaNode node, string path, string precedingText, TopLevelWindow window)
    {
        var name = node.Name;
        if (name.Length == 0 && ElementRules.IsActionable(node.Type))
        {
            // Tier 5: give unnamed controls (typically edit boxes) a usable label.
            name = node.LabeledByName();
            if (name.Length == 0)
            {
                name = precedingText;
            }
        }

        if (name.Length == 0)
        {
            name = node.HelpText;
        }

        return new UiElementInfo
        {
            Id = ElementRef.Create(window.ProcessName, window.ClassName, path, name),
            Type = node.Type,
            Name = name,
            Rect = node.Rect,
            Enabled = node.Enabled,
            Offscreen = node.Offscreen,
            Focused = node.Focused,
            IsPassword = node.IsPassword,
            Patterns = node.Patterns,
            ToggleState = node.ToggleState,
            IsSelected = node.IsSelected,
            Value = node.Value,
            AutomationId = node.AutomationId.Length > 0 ? node.AutomationId : null,
            HelpText = node.HelpText.Length > 0 && node.HelpText != name ? node.HelpText : null,
        };
    }

    /// <summary>Mutable state of one window walk.</summary>
    private sealed class Context(TopLevelWindow window, bool deep, PixelRect area, ScanLimits limits, CancellationToken token)
    {
        private readonly Stopwatch _clock = Stopwatch.StartNew();
        private readonly int _cap = deep ? limits.DeepElementCap : limits.ShallowElementCap;

        public TopLevelWindow Window { get; } = window;

        public bool Deep { get; } = deep;

        public PixelRect Area { get; } = area;

        public int MaxDepth { get; } = deep ? limits.DeepDepth : limits.ShallowDepth;

        public List<UiElementInfo> Kept { get; } = [];

        public int Visited { get; set; }

        public bool TimedOut { get; private set; }

        public bool Truncated { get; private set; }

        public bool Stopped => TimedOut || Truncated;

        /// <summary>Checked before every node: cancellation throws; budget and caps end the walk.</summary>
        public bool ShouldStop()
        {
            token.ThrowIfCancellationRequested();
            if (_clock.Elapsed > limits.WindowBudget)
            {
                TimedOut = true;
            }
            else if (Kept.Count >= _cap || Visited >= _cap * limits.VisitFactor)
            {
                Truncated = true;
            }

            return Stopped;
        }
    }
}
