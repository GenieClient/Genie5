using System;
using System.IO;
using System.Text.RegularExpressions;
using Xunit;

namespace Genie.App.Tests;

/// <summary>
/// The mail-waiting chip lives on the hands strip, not the Icon Bar. The hands
/// strip is declared twice in MainWindow (top and bottom dock slots), so the
/// chip has to be hosted in both or it vanishes when the strip is moved.
/// </summary>
public class MailChipPlacementTests
{
    private static string ViewXaml(string fileName)
    {
        for (var d = new DirectoryInfo(AppContext.BaseDirectory); d is not null; d = d.Parent)
        {
            var candidate = Path.Combine(d.FullName, "src", "Genie.App", "Views", fileName);
            if (File.Exists(candidate)) return File.ReadAllText(candidate);
        }
        throw new FileNotFoundException(
            $"Could not locate src/Genie.App/Views/{fileName} walking up from {AppContext.BaseDirectory}");
    }

    [Fact]
    public void Both_hands_strips_host_the_mail_chip()
    {
        var main = ViewXaml("MainWindow.axaml");
        Assert.Equal(2, Regex.Matches(main, @"<views:MailChipView\s*/>").Count);
        // One per strip: each sits just ahead of that strip's rested-EXP gauge.
        Assert.Equal(2, Regex.Matches(main,
            @"<views:MailChipView\s*/>\s*<!--[^>]*-->\s*<views:RestedExpBarView\s*/>").Count);
    }

    [Fact]
    public void The_icon_bar_no_longer_carries_a_mail_chip()
    {
        Assert.DoesNotContain("MailWaiting", ViewXaml("IconBarView.axaml"));
    }

    [Fact]
    public void The_chip_binds_the_mail_state_and_both_commands()
    {
        var chip = ViewXaml("MailChipView.axaml");
        Assert.Contains(@"IsVisible=""{Binding IconBar.MailWaiting}""", chip);
        Assert.Contains(@"Command=""{Binding IconBar.GoToPostOfficeCommand}""", chip);
        Assert.Contains(@"Command=""{Binding IconBar.DismissMailCommand}""", chip);
    }
}
