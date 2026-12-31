using System;
using System.Collections.ObjectModel;
using System.Linq;
using Genie.Core;
using Genie.Core.Insights;
using ReactiveUI;
using ReactiveUI.Fody.Helpers;

namespace Genie.App.ViewModels;

/// <summary>
/// Backs the Insights dock panel (Session Insights): the
/// full-detail surface for the deterministic advisor findings. The engine
/// lives in Core (<see cref="InsightsEngine"/>); this VM only renders its
/// snapshot and forwards dismissals. Advisory only — nothing in this panel
/// sends a game command.
/// </summary>
public class InsightsViewModel : ReactiveObject
{
    private GenieCore? _core;

    /// <summary>Current findings, newest first (engine order).</summary>
    public ObservableCollection<FindingRow> Findings { get; } = new();

    [Reactive] public string StatusText { get; private set; } =
        "(Session Insights is off — tick Enabled or #config insights on)";

    /// <summary>Last raised finding title — the dock tab's unread-flash hook.</summary>
    [Reactive] public string LatestTitle { get; private set; } = "";

    public ReactiveCommand<FindingRow, System.Reactive.Unit> DismissCommand { get; }

    // Inline settings toggle — writes #config quietly (the Analytics idiom) so
    // panel, command line, and settings.cfg stay in sync.
    private bool _insightsEnabled;
    public bool InsightsEnabled
    {
        get => _insightsEnabled;
        set
        {
            if (_insightsEnabled == value) return;
            this.RaiseAndSetIfChanged(ref _insightsEnabled, value);
            if (_core is { } c)
            {
                c.Config.SetSetting("insights", value.ToString(), showException: false);
                c.Config.Save();
            }
        }
    }

    public InsightsViewModel()
    {
        DismissCommand = ReactiveCommand.Create<FindingRow>(row =>
        {
            _core?.Insights.Dismiss(row.Key);   // FindingsChanged refreshes the list
        });
    }

    /// <summary>One-time wiring to the persistent core (engine survives
    /// reconnects, so a single subscription is enough).</summary>
    public void Attach(GenieCore core)
    {
        _core = core;
        core.Insights.FindingsChanged += () =>
            Avalonia.Threading.Dispatcher.UIThread.Post(Refresh);
        core.Insights.FindingRaised += finding =>
            Avalonia.Threading.Dispatcher.UIThread.Post(() => LatestTitle = finding.Title);

        _insightsEnabled = core.Config.Insights;
        this.RaisePropertyChanged(nameof(InsightsEnabled));
        Refresh();
    }

    private void Refresh()
    {
        if (_core is not { } core) return;
        var snapshot = core.Insights.Snapshot();

        // Preserve expansion across rebuilds — a refresh must not fold the
        // finding the player is reading.
        var expanded = Findings.Where(r => r.Expanded).Select(r => r.Key)
                               .ToHashSet(StringComparer.OrdinalIgnoreCase);
        Findings.Clear();
        foreach (var finding in snapshot)
            Findings.Add(new FindingRow(finding, DismissCommand) { Expanded = expanded.Contains(finding.Key) });

        StatusText = snapshot.Count == 0
            ? (InsightsEnabled
                ? "(no findings yet — Session Insights watches as you play)"
                : "(Session Insights is off — tick Enabled or #config insights on)")
            : $"{snapshot.Count} finding{(snapshot.Count == 1 ? "" : "s")}";
    }

    /// <summary>One finding, shaped for the panel. Carries the owning VM's
    /// dismiss command so the item template binds its own DataContext — an
    /// ancestor-cast binding (<c>$parent[...].((vm:...)DataContext)</c>) is
    /// parsed by the runtime binding engine, which cannot resolve the
    /// namespace prefix: the template throws and the card never renders
    /// (a real regression, pinned by a headless test).</summary>
    public sealed class FindingRow : ReactiveObject
    {
        public FindingRow(InsightFinding finding, System.Windows.Input.ICommand? dismiss = null)
        {
            DismissCommand = dismiss;
            Key = finding.Key;
            Severity = finding.Severity;
            Title = finding.Title;
            Detail = finding.Detail;
            Evidence = finding.Evidence.Count == 0 ? "" : "• " + string.Join("\n• ", finding.Evidence);
            Actions  = finding.SuggestedActions.Count == 0 ? "" : "• " + string.Join("\n• ", finding.SuggestedActions);
            TimeText = finding.FirstSeen == finding.LastSeen
                ? finding.LastSeen.ToLocalTime().ToString("HH:mm")
                : $"{finding.FirstSeen.ToLocalTime():HH:mm}–{finding.LastSeen.ToLocalTime():HH:mm}";
        }

        public System.Windows.Input.ICommand? DismissCommand { get; }
        public string Key { get; }
        public InsightSeverity Severity { get; }
        public string Title { get; }
        public string Detail { get; }
        public string Evidence { get; }
        public string Actions { get; }
        public string TimeText { get; }

        public bool HasEvidence => Evidence.Length > 0;
        public bool HasActions  => Actions.Length > 0;

        public string SeverityLabel => Severity switch
        {
            InsightSeverity.Problem => "PROBLEM",
            InsightSeverity.Warning => "WARNING",
            _                       => "INFO",
        };

        /// <summary>Badge colour — red / amber / steel, readable on both themes.</summary>
        public string SeverityColor => Severity switch
        {
            InsightSeverity.Problem => "#C84B4B",
            InsightSeverity.Warning => "#C8923B",
            _                       => "#5B7FA6",
        };

        [Reactive] public bool Expanded { get; set; }
    }
}
