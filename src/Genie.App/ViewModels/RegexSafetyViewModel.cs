using ReactiveUI;

namespace Genie.App.ViewModels;

/// <summary>
/// The Performance ▸ Safety toggles: regex match-timeout + literal pre-filter
/// per rule engine. ON by default; toggling applies live to the connected
/// engine and is remembered for the next connect (the host calls
/// <see cref="Apply"/> from its per-connect wiring). Extracted verbatim from
/// MainWindowViewModel (public #606, no behaviour change).
/// </summary>
public sealed class RegexSafetyViewModel : ReactiveObject
{
    private readonly Func<Genie.Core.GenieCore?> _core;

    private bool _triggersSafety    = true;
    private bool _highlightsSafety  = true;
    private bool _substitutesSafety = true;
    private bool _gagsSafety        = true;

    public RegexSafetyViewModel(Func<Genie.Core.GenieCore?> core) => _core = core;

    /// <summary>Regex match-timeout + literal pre-filter for user triggers.</summary>
    public bool TriggersSafety
    {
        get => _triggersSafety;
        set { this.RaiseAndSetIfChanged(ref _triggersSafety, value); if (_core() is { } c) c.Triggers.SafetyEnabled = value; }
    }
    /// <summary>Regex safety for user highlight rules (Regex match type).</summary>
    public bool HighlightsSafety
    {
        get => _highlightsSafety;
        set { this.RaiseAndSetIfChanged(ref _highlightsSafety, value); if (_core() is { } c) c.Highlights.SafetyEnabled = value; }
    }
    /// <summary>Regex safety for substitute rules.</summary>
    public bool SubstitutesSafety
    {
        get => _substitutesSafety;
        set { this.RaiseAndSetIfChanged(ref _substitutesSafety, value); if (_core() is { } c) c.Substitutes.SafetyEnabled = value; }
    }
    /// <summary>Regex safety for gag rules.</summary>
    public bool GagsSafety
    {
        get => _gagsSafety;
        set { this.RaiseAndSetIfChanged(ref _gagsSafety, value); if (_core() is { } c) c.Gags.SafetyEnabled = value; }
    }

    /// <summary>Push the remembered toggle states onto a (re)connected core's
    /// engines — called once per connect by the host.</summary>
    public void Apply(Genie.Core.GenieCore core)
    {
        core.Triggers.SafetyEnabled    = TriggersSafety;
        core.Highlights.SafetyEnabled  = HighlightsSafety;
        core.Substitutes.SafetyEnabled = SubstitutesSafety;
        core.Gags.SafetyEnabled        = GagsSafety;
    }
}
