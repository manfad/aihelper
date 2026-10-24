using Pet.App.ViewModels;
using Pet.App.Views;
using Pet.Common.Reasoning;
using Pet.Common.Settings;
using Pet.Privacy;

namespace Pet.App.Shell;

/// <summary>
/// Shows the consent window for the provider in use and stores the answer (plan section 7): accepting records consent for
/// that destination; declining leaves no provider chosen, so nothing is captured until the user picks one. One window at a
/// time: a second request while it is open waits for the same answer.
/// </summary>
/// <param name="settings">Where the answer is stored.</param>
/// <param name="model">The provider in use (described by the notice).</param>
internal sealed class ConsentPrompt(SettingsStore settings, Func<IVisionModel> model) : IConsentPrompt
{
    private ConsentWindow? _open;

    /// <inheritdoc />
    public bool IsNeeded => !ConsentPolicy.HasConsent(settings.Current, model());

    /// <inheritdoc />
    public async Task<bool> AskAsync()
    {
        if (_open is { } open)
        {
            open.Activate();
            return await open.Answer;
        }

        var provider = model();
        var window = new ConsentWindow(
            ConsentNotice.Title(provider),
            ConsentNotice.Describe(provider, settings.Current),
            provider.SendsDataOffDevice ? $"Allow {provider.Name}" : "OK",
            provider.SendsDataOffDevice ? "Not now" : "Cancel");
        _open = window;
        try
        {
            window.Show();
            window.Activate();
            var accepted = await window.Answer;
            settings.Update(s => accepted ? ConsentPolicy.Grant(s, provider) : provider.SendsDataOffDevice ? ConsentPolicy.Decline(s) : s with { FirstRunDone = true });
            return accepted;
        }
        finally
        {
            _open = null;
        }
    }
}
