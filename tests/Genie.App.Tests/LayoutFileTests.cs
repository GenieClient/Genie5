using System;
using System.IO;
using System.Linq;
using Genie.App.Settings;
using Xunit;

namespace Genie.App.Tests;

/// <summary>
/// Layout ▸ Load Layout ▸ Browse reads one file from anywhere on disk:
/// a Genie 5 layout as saved, a Genie 4 <c>.layout</c> through the converter,
/// and nothing else.
/// </summary>
public sealed class LayoutFileTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "genie_layoutfile_" + Guid.NewGuid().ToString("N"));

    public LayoutFileTests() => Directory.CreateDirectory(_dir);

    public void Dispose()
    {
        try { Directory.Delete(_dir, true); } catch { }
    }

    private string Write(string fileName, string text)
    {
        var path = Path.Combine(_dir, fileName);
        File.WriteAllText(path, text);
        return path;
    }

    /// <summary>The windows Genie has, as far as these tests go. The program
    /// passes the dock factory's own list.</summary>
    private static readonly string[] Windows = { "game-text", "room", "mapper", "thoughts" };

    private static LayoutFile.Result Read(string path) => LayoutFile.Read(path, Windows);

    private static string Genie5Json(string name = "Inside") => new SavedLayout
    {
        Name = name,
        VisibleTools = { "game-text", "room" },
        HandsStripVisible = false,
    }.ToJson();

    private const string Genie4Xml = """
        <Genie>
          <Windows WindowCount="3">
            <Main Maximized="False" Height="1088" Width="977" Left="951" Top="12" />
            <Game ID="main" Name="Game" Height="660" Width="471" Left="0" Top="0" />
            <Window1 ID="thoughts" Name="Thoughts" Height="278" Width="382" Left="471" Top="0" Visible="True" />
            <Window2 ID="chatter" Name="Chatter" Height="247" Width="400" Left="196" Top="0" Visible="True" />
          </Windows>
          <ScriptBar Visible="True" Dock="Top" />
        </Genie>
        """;

    [Fact]
    public void A_Genie_5_layout_reads_and_is_named_after_its_file()
    {
        var read = Read(Write("my hunt.json", Genie5Json("Inside")));

        Assert.Null(read.Error);
        Assert.Null(read.Genie4);
        Assert.Equal("my hunt", read.Layout!.Name);
        Assert.Equal(new[] { "game-text", "room" }, read.Layout.VisibleTools);
        Assert.False(read.Layout.HandsStripVisible);
    }

    [Fact]
    public void A_Genie_4_layout_is_converted()
    {
        var read = Read(Write("bottomright.layout", Genie4Xml));

        Assert.Null(read.Error);
        Assert.Equal("bottomright", read.Layout!.Name);
        Assert.True(read.Layout.WindowedMode);
        Assert.Equal(new[] { "game-text", "thoughts" }, read.Layout.VisibleTools);
        Assert.Equal(2, read.Genie4!.Converted);
        Assert.Equal(new[] { "Chatter" }, read.Genie4.Skipped);
    }

    [Fact]
    public void The_content_decides_the_kind_not_the_extension()
    {
        var json = Read(Write("renamed.layout", Genie5Json()));
        var xml  = Read(Write("renamed.json", "\n  " + Genie4Xml));

        Assert.NotNull(json.Layout);
        Assert.Null(json.Genie4);
        Assert.NotNull(xml.Layout);
        Assert.NotNull(xml.Genie4);
    }

    [Theory]
    [InlineData("{}")]                                  // a SavedLayout with nothing in it
    [InlineData("""{"Profiles":[{"Name":"TesterDR"}]}""")] // some other Genie file
    [InlineData("[1, 2, 3]")]
    [InlineData("null")]
    [InlineData("just some text")]
    [InlineData("")]
    [InlineData("<html><body/></html>")]
    [InlineData("<Genie><Scripts/></Genie>")]           // Genie 4 XML, but not a layout
    [InlineData("<Genie><Windows>")]                    // broken XML
    public void A_file_that_is_not_a_layout_is_refused(string text)
    {
        var read = Read(Write("other.json", text));

        Assert.Null(read.Layout);
        Assert.False(string.IsNullOrWhiteSpace(read.Error));
    }

    private const string NotALayout = "not a Genie layout file";
    private const string NotUsable  = "not a usable layout file: ";

    [Theory]
    [InlineData("""{"DockTree":{"Kind":"proportional","Children":null}}""", NotALayout)]   // a group with no list
    [InlineData("""{"DockTree":{}}""", NotALayout)]                                         // a tree with no kind
    [InlineData("""{"DockTree":{"Kind":"proportional","Children":[]}}""", NotALayout)]      // a tree with no window
    [InlineData("""{"DockTree":{"Kind":"leaf","Id":"room"}}""",                             // a window where the root group goes
        NotUsable + "its dock tree does not start with a group of windows")]
    [InlineData("""{"DockTree":{"Kind":"proportional","Children":[{"Kind":"leaf","Id":"room"},null]}}""",
        NotUsable + "its dock tree has an empty entry")]
    [InlineData("""{"DockTree":{"Kind":"proportional","Children":[{"Kind":"leaf","Id":"room"},{"Kind":"documentdock","Children":null}]}}""",
        NotUsable + "a group in its dock tree has no list of windows")]
    [InlineData("""{"WindowedMode":true,"MdiBounds":{"game-text":null}}""",                 // a window with no position
        NotUsable + "a window in windowed mode has no position")]
    [InlineData("""{"MdiBounds":{"game-text":{"X":0,"Y":0,"Width":300,"Height":200,"State":"Normal"}},"VisibleTools":null}""", NotALayout)]
    // Its floating window makes it a layout; the list every other window is opened from is missing.
    [InlineData("""{"VisibleTools":null,"FloatingWindows":[{"ToolIds":["room"],"X":10,"Y":10,"Width":300,"Height":200}]}""",
        NotUsable + "its list of open windows is missing")]
    // A floating window is looked up in the tree by id, and this group would be floated in its place.
    [InlineData("""{"DockTree":{"Kind":"proportional","Children":[{"Kind":"tooldock","Id":"room","Children":[]}]},"FloatingWindows":[{"ToolIds":["room"],"X":10,"Y":10,"Width":300,"Height":200}]}""",
        NotUsable + "a group in its dock tree has the id of a window")]
    [InlineData("""{"VisibleTools":["room"],"FloatingWindows":[null]}""",
        NotUsable + "a floating window lists no windows")]
    [InlineData("""{"VisibleTools":["room"],"FloatingWindows":[{"ToolIds":null}]}""",
        NotUsable + "a floating window lists no windows")]
    public void A_layout_that_cannot_be_built_is_refused(string text, string error)
    {
        var read = Read(Write("broken.json", text));

        Assert.Null(read.Layout);
        Assert.Equal(error, read.Error);
    }

    [Theory]
    // A number the window or the dock cannot be given. "NaN" is how a layout writes "automatic".
    [InlineData("""{"VisibleTools":["room"],"HasWindowGeometry":true,"WindowWidth":"Infinity"}""",
        NotUsable + "the main window's size is not a number")]
    [InlineData("""{"VisibleTools":["room"],"HasWindowGeometry":true,"WindowHeight":"-Infinity"}""",
        NotUsable + "the main window's size is not a number")]
    [InlineData("""{"DockTree":{"Kind":"proportional","Children":[{"Kind":"tooldock","Proportion":"Infinity","Children":[{"Kind":"leaf","Id":"room"}]}]}}""",
        NotUsable + "a group in its dock tree has a share that is not a size")]
    [InlineData("""{"DockTree":{"Kind":"proportional","Children":[{"Kind":"tooldock","Proportion":-1,"Children":[{"Kind":"leaf","Id":"room"}]}]}}""",
        NotUsable + "a group in its dock tree has a share that is not a size")]
    [InlineData("""{"WindowedMode":true,"MdiBounds":{"room":{"X":0,"Y":0,"Width":"Infinity","Height":200,"State":"Normal"}}}""",
        NotUsable + "a window in windowed mode has a position that is not a number")]
    [InlineData("""{"WindowedMode":true,"MdiBounds":{"room":{"X":"NaN","Y":0,"Width":300,"Height":200,"State":"Normal"}}}""",
        NotUsable + "a window in windowed mode has a position that is not a number")]
    // A tree with no window in it is all that would be shown; the list of open windows is not used then.
    [InlineData("""{"DockTree":{"Kind":"proportional","Children":[]},"VisibleTools":["room"]}""", NotALayout)]
    // Without a tree the list is what is shown, and it is empty.
    [InlineData("""{"MdiBounds":{"room":{"X":0,"Y":0,"Width":300,"Height":200,"State":"Normal"}}}""", NotALayout)]
    // A Genie 4 layout with no window Genie 5 has.
    [InlineData("<Genie><Windows/></Genie>", NotUsable + "none of its windows is one Genie 5 has")]
    public void A_layout_that_would_fail_or_show_nothing_is_refused(string text, string error)
    {
        var read = Read(Write("broken.json", text));

        Assert.Null(read.Layout);
        Assert.Equal(error, read.Error);
    }

    // Each of these loaded and closed every window, the game window included:
    // it names a window, but none that would be shown.
    [Theory]
    [InlineData("""{"VisibleTools":["bogus"]}""")]
    [InlineData("""{"DockTree":{"Kind":"proportional","Children":[{"Kind":"tooldock","Children":[{"Kind":"leaf","Id":"bogus"}]}]}}""")]
    [InlineData("""{"VisibleTools":[],"FloatingWindows":[{"ToolIds":["bogus"],"X":10,"Y":10,"Width":300,"Height":200}]}""")]
    [InlineData("""{"WindowedMode":true,"MdiBounds":{"bogus":{"X":0,"Y":0,"Width":300,"Height":200,"State":"Normal"}}}""")]
    // In windowed mode the positions are the windows that open; the list is not used then.
    [InlineData("""{"WindowedMode":true,"MdiBounds":{"bogus":{"X":0,"Y":0,"Width":300,"Height":200,"State":"Normal"}},"VisibleTools":["room"]}""")]
    // Only a dock tree makes a plugin or server dialog window that is not open yet.
    [InlineData("""{"VisibleTools":["pluginwin:notes"]}""")]
    [InlineData("""{"VisibleTools":[],"FloatingWindows":[{"ToolIds":["serverdlg:bank"],"X":10,"Y":10,"Width":300,"Height":200}]}""")]
    public void A_file_that_names_no_window_Genie_has_is_refused(string text)
    {
        var read = Read(Write("unknown.json", text));

        Assert.Null(read.Layout);
        Assert.Equal(NotALayout, read.Error);
    }

    [Theory]
    // One window Genie has is enough; the others are skipped when it is applied.
    [InlineData("""{"VisibleTools":["bogus","room"]}""")]
    [InlineData("""{"VisibleTools":["ROOM"]}""")]                                           // ids are matched without case
    [InlineData("""{"DockTree":{"Kind":"proportional","Children":[{"Kind":"tooldock","Children":[{"Kind":"leaf","Id":"bogus"},{"Kind":"leaf","Id":"Room"}]}]}}""")]
    // A dock tree makes these two kinds of window itself.
    [InlineData("""{"DockTree":{"Kind":"proportional","Children":[{"Kind":"tooldock","Children":[{"Kind":"leaf","Id":"pluginwin:notes"}]}]}}""")]
    [InlineData("""{"DockTree":{"Kind":"proportional","Children":[{"Kind":"tooldock","Children":[{"Kind":"leaf","Id":"serverdlg:bank"}]}]}}""")]
    public void A_file_that_names_one_window_Genie_has_reads(string text)
    {
        var read = Read(Write("known.json", text));

        Assert.NotNull(read.Layout);
        Assert.Null(read.Error);
    }

    private static string TreeOfPluginWindows(int count) =>
        """{"DockTree":{"Kind":"proportional","Children":[{"Kind":"tooldock","Children":["""
        + string.Join(",", Enumerable.Range(1, count).Select(n => $$"""{"Kind":"leaf","Id":"pluginwin:w{{n}}"}"""))
        + "]}]}}";

    [Fact]
    public void A_dock_tree_may_hold_two_hundred_windows_and_no_more()
    {
        const int limit = Genie.App.Docking.GenieDockFactory.MaxTreeWindows;
        Assert.Equal(200, limit);

        Assert.NotNull(Read(Write("many.json", TreeOfPluginWindows(limit))).Layout);

        var read = Read(Write("too-many.json", TreeOfPluginWindows(limit + 1)));
        Assert.Null(read.Layout);
        Assert.Equal(NotUsable + "its dock tree holds more than 200 windows", read.Error);
    }

    [Theory]
    // Every window floating: the tree holds none, the floating windows do.
    [InlineData("""{"DockTree":{"Kind":"proportional","Children":[]},"FloatingWindows":[{"ToolIds":["room"],"X":10,"Y":10,"Width":300,"Height":200}]}""")]
    // An automatic proportion is written as "NaN".
    [InlineData("""{"DockTree":{"Kind":"proportional","Proportion":"NaN","Children":[{"Kind":"tooldock","Proportion":0.25,"Children":[{"Kind":"leaf","Id":"room"}]}]}}""")]
    // What the dock builder skips is not a fault: a kind it does not know, a window with no id.
    [InlineData("""{"DockTree":{"Kind":"proportional","Children":[{"Kind":"leaf","Id":"room"},{"Kind":"future"},{"Kind":"leaf"}]}}""")]
    // In windowed mode the tree is not used, so a broken one does not matter.
    [InlineData("""{"WindowedMode":true,"DockTree":{"Kind":"proportional","Children":null},"MdiBounds":{"game-text":{"X":0,"Y":0,"Width":300,"Height":200,"State":"Normal"}}}""")]
    public void What_applying_a_layout_does_not_use_is_not_checked(string text)
    {
        var read = Read(Write("fine.json", text));

        Assert.NotNull(read.Layout);
        Assert.Null(read.Error);
    }

    // Browse treats a file as a store's own layout only when it is the file
    // the store keeps that name in. One beside it that sanitises to the same
    // name would otherwise be saved over the stored layout without a question.
    [Theory]
    [InlineData("Hunting.json", true)]
    [InlineData(" Hunting .json", false)]
    [InlineData("Hunting.layout", false)]
    public void Only_the_file_a_store_keeps_a_name_in_is_its_own(string fileName, bool own)
    {
        var store = new LayoutStore(Path.Combine(_dir, "Layouts"));

        Assert.Equal(own, store.IsOwnFile(Path.Combine(store.Folder, fileName)));
        Assert.False(store.IsOwnFile(Path.Combine(_dir, "somewhere else", fileName)));
    }

    [Fact]
    public void A_name_that_differs_in_case_is_another_file_where_the_file_system_tells_them_apart()
    {
        var store = new LayoutStore(Path.Combine(_dir, "Layouts"));

        Assert.Equal(!OperatingSystem.IsLinux(), store.IsOwnFile(Path.Combine(store.Folder, "Hunting.JSON")));
    }

    [Fact]
    public void A_file_at_the_size_limit_reads_and_one_byte_over_is_refused()
    {
        var json = Genie5Json();
        var atLimit = Write("at-limit.json", json + new string(' ', (int)LayoutFile.MaxBytes - json.Length));
        var over    = Write("over.json",     json + new string(' ', (int)LayoutFile.MaxBytes - json.Length + 1));
        Assert.Equal(LayoutFile.MaxBytes, new FileInfo(atLimit).Length);

        Assert.NotNull(Read(atLimit).Layout);

        var read = Read(over);
        Assert.Null(read.Layout);
        Assert.Contains("larger than 1 MB", read.Error);
    }

    [Fact]
    public void A_missing_file_is_refused()
    {
        var read = Read(Path.Combine(_dir, "nothing-here.json"));

        Assert.Null(read.Layout);
        Assert.False(string.IsNullOrWhiteSpace(read.Error));
    }

    public static TheoryData<string> ShippedLayoutFiles()
    {
        var data = new TheoryData<string>();
        foreach (var f in Directory.EnumerateFiles(ShippedDir(), "*.json"))
            data.Add(Path.GetFileName(f));
        return data;
    }

    private static string ShippedDir()
    {
        for (var d = new DirectoryInfo(AppContext.BaseDirectory); d is not null; d = d.Parent)
        {
            var dir = Path.Combine(d.FullName, "src", "Genie.App", "Layouts");
            if (Directory.Exists(dir)) return dir;
        }
        throw new DirectoryNotFoundException("src/Genie.App/Layouts not found");
    }

    /// <summary>The "names no panel" refusal must not catch a real layout.</summary>
    [Theory]
    [MemberData(nameof(ShippedLayoutFiles))]
    public void Every_shipped_layout_reads(string fileName)
    {
        var read = Read(Path.Combine(ShippedDir(), fileName));

        Assert.True(read.Layout is not null, $"{fileName}: {read.Error}");
        Assert.Equal(Path.GetFileNameWithoutExtension(fileName), read.Layout!.Name);
    }
}
