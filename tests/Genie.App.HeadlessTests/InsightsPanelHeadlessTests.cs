using System;
using System.Linq;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Genie.App.ViewModels;
using Genie.App.Views;
using Genie.Core.Insights;
using Xunit;

namespace Genie.App.HeadlessTests;

/// <summary>
/// Session Insights panel. Guards a real regression:
/// the header said "1 finding" (the VM refreshed) while the list
/// below stayed empty — the finding card never materialized from the item
/// template. These tests render the real InsightsPanel.axaml with a row and
/// assert the card's text is actually in the visual tree.
/// </summary>
public class InsightsPanelHeadlessTests
{
    private static InsightFinding Finding(
        InsightSeverity severity = InsightSeverity.Warning,
        string title = "'get xyzzy' has failed 11 times") =>
        new(
            Key: "cmdfail:get xyzzy",
            Severity: severity,
            Title: title,
            Detail: "The same command keeps drawing a failure response.",
            Evidence: new[] { "sample response: \"What were you referring to?\"" },
            SuggestedActions: new[] { "check the item name" },
            FirstSeen: DateTimeOffset.UtcNow.AddMinutes(-3),
            LastSeen: DateTimeOffset.UtcNow,
            Occurrences: 11);

    private static (Window Window, InsightsPanel Panel, InsightsViewModel Vm) Show()
    {
        var vm = new InsightsViewModel();
        var panel = new InsightsPanel { DataContext = vm };
        var window = new Window { Width = 500, Height = 600, Content = panel };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();
        return (window, panel, vm);
    }

    private static string[] Texts(InsightsPanel panel) =>
        panel.GetVisualDescendants().OfType<TextBlock>()
             .Select(t => t.Text ?? "").ToArray();

    [AvaloniaFact]
    public void A_finding_renders_a_visible_card_with_a_wired_dismiss()
    {
        var (window, panel, vm) = Show();
        try
        {
            vm.Findings.Add(new InsightsViewModel.FindingRow(Finding(), vm.DismissCommand));
            Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();

            var texts = Texts(panel);
            Assert.Contains("'get xyzzy' has failed 11 times", texts);
            Assert.Contains("WARNING", texts);

            var dismiss = panel.GetVisualDescendants().OfType<Button>()
                               .Single(b => (b.Content as string) == "✕");
            Assert.NotNull(dismiss.Command);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void Expanding_a_card_shows_detail_evidence_and_actions()
    {
        var (window, panel, vm) = Show();
        try
        {
            var row = new InsightsViewModel.FindingRow(Finding()) { Expanded = true };
            vm.Findings.Add(row);
            Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();

            var texts = Texts(panel);
            Assert.Contains("The same command keeps drawing a failure response.", texts);
            Assert.Contains(texts, t => t.Contains("What were you referring to?"));
            Assert.Contains(texts, t => t.Contains("check the item name"));
        }
        finally { window.Close(); }
    }
}
