namespace Pet.Engine;

/// <summary>
/// Coarse session state. M0 only knows Idle / Active / Paused; the full machine in plan section 5.1
/// (Planning, Locating, Moving, Waiting, Verifying, ...) refines <see cref="Active"/> in later milestones.
/// </summary>
public enum SessionState
{
    /// <summary>No session. Nothing is observed.</summary>
    Idle,

    /// <summary>A session is running; capture is allowed (from M1).</summary>
    Active,

    /// <summary>The user paused the session; capture is torn down.</summary>
    Paused,
}
