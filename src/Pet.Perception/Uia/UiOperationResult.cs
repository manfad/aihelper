namespace Pet.Perception.Uia;

/// <summary>What became of one UI Automation operation (<see cref="UiaScanner.OperateAsync"/>).</summary>
/// <param name="Succeeded">True when the pattern call was made.</param>
/// <param name="Message">What happened ("Clicked.", "Toggled; it is now on.") or why it could not be done.</param>
public sealed record UiOperationResult(bool Succeeded, string Message)
{
    /// <summary>The call was made.</summary>
    public static UiOperationResult Done(string message) => new(true, message);

    /// <summary>The call could not be made; <paramref name="problem"/> says why, for the person and the model.</summary>
    public static UiOperationResult Failed(string problem) => new(false, problem);
}
