namespace Pet.Perception.Uia;

/// <summary>Caps and budgets of the tiered UI Automation scan (plan sections 4.2 and 5.5). One place to tune.</summary>
public sealed record ScanLimits
{
    /// <summary>Tree depth for the foreground window and recently appeared windows.</summary>
    public int DeepDepth { get; init; } = 12;

    /// <summary>Kept-element cap for a deep walk.</summary>
    public int DeepElementCap { get; init; } = 400;

    /// <summary>Tree depth for every other window.</summary>
    public int ShallowDepth { get; init; } = 3;

    /// <summary>Kept-element cap for a shallow walk.</summary>
    public int ShallowElementCap { get; init; } = 80;

    /// <summary>Nodes visited per window may be at most this many times its element cap.</summary>
    public int VisitFactor { get; init; } = 4;

    /// <summary>A window whose walk takes longer is cut off and marked <c>timedOut</c> in the model.</summary>
    public TimeSpan WindowBudget { get; init; } = TimeSpan.FromMilliseconds(300);

    /// <summary>Hard limit for a whole scan, which also covers a UIA call stuck in a hung app.</summary>
    public TimeSpan ScanTimeout { get; init; } = TimeSpan.FromSeconds(6);

    /// <summary>A window that appeared this recently is walked deeply (menus, dialogs).</summary>
    public TimeSpan RecentWindowAge { get; init; } = TimeSpan.FromSeconds(5);
}
