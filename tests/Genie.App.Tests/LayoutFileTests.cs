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
        var read = LayoutFile.Read(Write("my hunt.json", Genie5Json("Inside")));

        Assert.Null(read.Error);
        Assert.Null(read.Genie4);
        Assert.Equal("my hunt", read.Layout!.Name);
        Assert.Equal(new[] { "game-text", "room" }, read.Layout.VisibleTools);
        Assert.False(read.Layout.HandsStripVisible);
    }

    [Fact]
    public void A_Genie_4_layout_is_converted()
    {
        var read = LayoutFile.Read(Write("bottomright.layout", Genie4Xml));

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
        var json = LayoutFile.Read(Write("renamed.layout", Genie5Json()));
        var xml  = LayoutFile.Read(Write("renamed.json", "\n  " + Genie4Xml));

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
        var read = LayoutFile.Read(Write("other.json", text));

        Assert.Null(read.Layout);
        Assert.False(string.IsNullOrWhiteSpace(read.Error));
    }

    [Fact]
    public void A_missing_file_is_refused()
    {
        var read = LayoutFile.Read(Path.Combine(_dir, "nothing-here.json"));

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
        var read = LayoutFile.Read(Path.Combine(ShippedDir(), fileName));

        Assert.True(read.Layout is not null, $"{fileName}: {read.Error}");
        Assert.Equal(Path.GetFileNameWithoutExtension(fileName), read.Layout!.Name);
    }
}
