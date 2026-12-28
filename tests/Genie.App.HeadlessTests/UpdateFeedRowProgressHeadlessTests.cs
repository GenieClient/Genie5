using System;
using System.Reactive.Linq;
using System.Threading;
using System.Threading.Tasks;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Genie.App.ViewModels;
using Genie.Core.Update;
using Xunit;

namespace Genie.App.HeadlessTests;

/// <summary>
/// Public #650 — a plugin's first install ended on "Prism.dll — writing"
/// instead of its result. The last progress report of a quick apply was
/// delivered after the apply returned and overwrote the row's status.
/// </summary>
public class UpdateFeedRowProgressHeadlessTests
{
    private static UpdateFeedRow Row(
        Func<FeedEntry, IProgress<UpdateProgress>?, CancellationToken, Task<string>> apply,
        Func<FeedEntry, IProgress<UpdateProgress>?, Task<string>>? chooseFiles = null) =>
        new(new FeedEntry { Name = "Prism" },
            check:  (_, _) => Task.FromResult<(string, string?)>(("ok", null)),
            apply:  apply,
            toggle: (_, _) => { },
            remove: _ => { },
            chooseFiles: chooseFiles);

    private static void Settle(Func<bool> done)
    {
        for (var i = 0; i < 200 && !done(); i++)
        {
            Dispatcher.UIThread.RunJobs();
            Thread.Sleep(5);
        }
        Dispatcher.UIThread.RunJobs();
    }

    [AvaloniaFact]
    public void UpdateEndsOnTheResultEvenWhenTheLastStepIsReportedJustBeforeItReturns()
    {
        var row = Row((_, progress, _) =>
        {
            progress?.Report(new UpdateProgress(0, 1, "Prism.dll", "writing", Indeterminate: true));
            return Task.FromResult("Installed Prism.dll 1.0.0 (loaded).");
        });

        row.UpdateCommand.Execute().Subscribe();
        Settle(() => !row.IsBusy);

        Assert.False(row.IsBusy);
        Assert.Equal("Installed Prism.dll 1.0.0 (loaded).", row.Status);
    }

    [AvaloniaFact]
    public void UpdateSelectedEndsOnTheResultToo()
    {
        var row = Row(
            (_, _, _) => Task.FromResult("unused"),
            (_, progress) =>
            {
                progress?.Report(new UpdateProgress(3, 3, "hunt.cmd", "writing"));
                return Task.FromResult("Updated 3 file(s).");
            });

        row.FilesCommand.Execute().Subscribe();
        Settle(() => !row.IsBusy);

        Assert.Equal("Updated 3 file(s).", row.Status);
    }

    [AvaloniaFact]
    public void ProgressWhileRunningStillShows()
    {
        var row = Row((_, _, _) => Task.FromResult("unused"));
        row.ApplyProgress(new UpdateProgress(2, 5, "Zone 1", "downloading"), () => true);
        Assert.Equal("[2/5] Zone 1 — downloading", row.Status);
        Assert.Equal(40, row.Progress);

        row.ApplyProgress(new UpdateProgress(0, 1, "Prism.dll", "writing", Indeterminate: true), () => false);
        Assert.Equal("[2/5] Zone 1 — downloading", row.Status);
    }
}
