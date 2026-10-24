using Pet.Engine;

namespace Pet.App.ViewModels;

/// <summary>Guidance session: what the user typed goes to the engine, and the engine's events fill the step card.</summary>
public sealed partial class ShellViewModel
{
    /// <summary>Subscribes to the engine's guidance events (raised on the UI thread).</summary>
    private void AttachGuidance()
    {
        _engine.StepReady += (_, e) => Reply = e.Step.Instruction;
        _engine.ClarificationNeeded += (_, e) => Reply = e.Options.Count == 0 ? e.Question : $"{e.Question} ({string.Join(" · ", e.Options)})";
        _engine.TaskComplete += (_, e) => Reply = e.Message;
        _engine.Confused += (_, e) => Reply = e.Message;
    }

    /// <summary>A question pending: the text answers it. Otherwise it starts a new task.</summary>
    /// <returns>True when the text was taken.</returns>
    private bool Submit(string text)
    {
        if (SessionState is SessionState.Clarifying or SessionState.Confused)
        {
            _engine.Answer(text);
            return true;
        }

        // Set the card first: the engine may answer synchronously (for example "provider not set up").
        LastAsk = text;
        Reply = "Let me have a look…";
        return _engine.Ask(text);
    }
}
