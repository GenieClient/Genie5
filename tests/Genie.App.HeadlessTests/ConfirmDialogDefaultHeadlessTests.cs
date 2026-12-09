using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Genie.App.Views;
using Xunit;

namespace Genie.App.HeadlessTests;

/// <summary>Which button Enter presses in a <see cref="ConfirmDialog"/>. For
/// the remote-lichserver question it is No: a script can raise that question
/// with <c>#lc</c>, and a Yes is remembered for good.</summary>
public class ConfirmDialogDefaultHeadlessTests
{
    [AvaloniaFact]
    public void Yes_is_the_default_unless_No_is_asked_for()
    {
        var plain = new ConfirmDialog("t", "m");
        Assert.True(plain.FindControl<Button>("YesButton")!.IsDefault);
        Assert.False(plain.FindControl<Button>("NoButton")!.IsDefault);

        var careful = new ConfirmDialog("t", "m") { NoIsDefault = true };
        Assert.False(careful.FindControl<Button>("YesButton")!.IsDefault);
        Assert.True(careful.FindControl<Button>("NoButton")!.IsDefault);
        Assert.True(careful.NoIsDefault);
    }
}
