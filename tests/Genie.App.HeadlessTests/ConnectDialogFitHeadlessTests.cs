using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Genie.App.ViewModels;
using Genie.App.Views;
using Genie.Core.Connection;
using Xunit;

namespace Genie.App.HeadlessTests;

/// <summary>
/// Hand test on #552: with <b>Lich proxy (Genie 4 style)</b> selected, the
/// Connect dialog's note on how Lich has to be running ran under the Cancel and
/// Connect buttons, since the dialog had a fixed height. In every mode the
/// buttons sit below everything above them, and the dialog fits a small screen
/// (1366x768 at 125% is about 614 logical px).
/// </summary>
public class ConnectDialogFitHeadlessTests
{
    [AvaloniaTheory]
    [InlineData(ConnectionMode.DirectSGE)]
    [InlineData(ConnectionMode.LichHeadless)]
    [InlineData(ConnectionMode.LichProxy)]
    public void Nothing_runs_under_the_buttons(ConnectionMode mode) => Check(mode, switchAfterShow: false);

    /// <summary>The way it was found: the dialog opens in one mode and the
    /// player picks another, so the height has to follow the mode.</summary>
    [AvaloniaTheory]
    [InlineData(ConnectionMode.DirectSGE)]
    [InlineData(ConnectionMode.LichHeadless)]
    [InlineData(ConnectionMode.LichProxy)]
    public void Nothing_runs_under_the_buttons_after_picking_the_mode(ConnectionMode mode) => Check(mode, switchAfterShow: true);

    private static void Check(ConnectionMode mode, bool switchAfterShow)
    {
        var vm = new ConnectDialogViewModel();
        var option = ConnectDialogViewModel.ConnectionModes.Single(m => m.Mode == mode);
        if (!switchAfterShow) vm.SelectedMode = option;
        var dialog = new ConnectDialog { DataContext = vm };
        dialog.Show();
        Dispatcher.UIThread.RunJobs();
        if (switchAfterShow)
        {
            // Open on another mode first, then pick this one.
            vm.SelectedMode = ConnectDialogViewModel.ConnectionModes.First(m => m.Mode != mode);
            Dispatcher.UIThread.RunJobs();
            vm.SelectedMode = option;
            Dispatcher.UIThread.RunJobs();
        }
        try
        {
            var buttons = dialog.GetVisualDescendants().OfType<Button>()
                .Where(b => b.Content as string is "Cancel" or "Connect").ToList();
            Assert.Equal(2, buttons.Count);
            var buttonsTop = buttons.Min(b => b.TranslatePoint(new Point(0, 0), dialog)!.Value.Y);
            var buttonsBottom = buttons.Max(b => b.TranslatePoint(new Point(0, b.Bounds.Height), dialog)!.Value.Y);

            foreach (var text in dialog.GetVisualDescendants().OfType<TextBlock>()
                         .Where(t => t.IsEffectivelyVisible && t.Bounds.Height > 0
                                     && !buttons.Any(b => b.IsVisualAncestorOf(t))))
            {
                var bottom = text.TranslatePoint(new Point(0, text.Bounds.Height), dialog)!.Value.Y;
                Assert.True(bottom <= buttonsTop,
                    $"{mode}: '{Short(text.Text)}' ends at {bottom:0} px, under the buttons at {buttonsTop:0} px");
            }
            Assert.True(buttonsBottom <= dialog.ClientSize.Height,
                $"{mode}: the buttons end at {buttonsBottom:0} px, below the {dialog.ClientSize.Height:0} px window");
            Assert.True(dialog.ClientSize.Height <= 600, $"{mode}: the dialog is {dialog.ClientSize.Height:0} px tall");
        }
        finally { dialog.Close(); }

        static string Short(string? s) => s is null ? "" : s.Length > 40 ? s[..40] + "…" : s;
    }
}
