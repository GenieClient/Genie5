using Dock.Model.Mvvm.Controls;
using Genie.App.ViewModels;
using Genie.Core.Layout;

namespace Genie.App.Docking;

/// <summary>
/// Insights tool — Session Insights: the full-detail
/// surface for the deterministic advisor findings (the gaggable
/// <c>[advisor]</c> lines in the main window are the glanceable mirror).
/// Hidden by default; re-open via Window → Insights. Layout lives in
/// <c>Views/InsightsPanel.axaml</c>.
/// </summary>
public class InsightsTool : ActivityTool, IWindowMenuHost
{
    public InsightsViewModel ViewModel { get; }

    /// <summary>Right-click window menu (Close), built by <see cref="GenieDockFactory"/>.</summary>
    public WindowMenuModel? WindowMenu { get; set; }

    public InsightsTool(InsightsViewModel vm, WindowSettings? settings = null)
    {
        ViewModel = vm;
        Id        = "insights";
        Title     = "Insights";

        if (settings is not null)
        {
            ApplyTitle(settings);
            settings.Changed += () => ApplyTitle(settings);
        }

        ActivitySettings = settings;

        // Unread-activity flash: a new finding was raised.
        WireActivity(vm, nameof(InsightsViewModel.LatestTitle));
    }

    private void ApplyTitle(WindowSettings s) =>
        Title = string.IsNullOrEmpty(s.DisplayTitle) ? s.DefaultTitle : s.DisplayTitle;
}
