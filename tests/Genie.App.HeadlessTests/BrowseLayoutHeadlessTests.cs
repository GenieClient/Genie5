using System;
using System.IO;
using System.Linq;
using System.Reactive.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows.Input;
using Avalonia.Controls;
using Avalonia.Data;
using Avalonia.Headless.XUnit;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Genie.App.Settings;
using Genie.App.ViewModels;
using Xunit;

namespace Genie.App.HeadlessTests;

/// <summary>
/// Layout ▸ Load Layout ▸ Browse for Layout.
///
/// <para>Genie 4's "Load Layout..." was a file dialog: any layout file, from any
/// folder. Genie 5's Load Layout lists the layouts in its two stores and could
/// not reach a file anywhere else. The submenu now ends with a Browse entry
/// that applies the picked file without copying it into a store.</para>
/// </summary>
public class BrowseLayoutHeadlessTests : IDisposable
{
    private readonly string _dir;
    private readonly string _elsewhere;

    public BrowseLayoutHeadlessTests()
    {
        _dir = Path.Combine(Path.GetTempPath(), "genie_browselayout_" + Guid.NewGuid().ToString("N"));
        _elsewhere = Path.Combine(_dir, "somewhere else");
        Directory.CreateDirectory(_elsewhere);
    }

    public void Dispose()
    {
        try { Directory.Delete(_dir, true); } catch { }
    }

    private MainWindowViewModel NewVm() => new(startup: null, dataDirectoryOverride: Path.Combine(_dir, "data"));

    private static void Refresh(MainWindowViewModel vm) => vm.RefreshLayoutListCommand.Execute().Subscribe();

    private static string LastLine(MainWindowViewModel vm) => vm.GameText.Lines.Last().Text;

    private const string Genie4Xml = """
        <Genie>
          <Windows WindowCount="3">
            <Main Maximized="False" Height="900" Width="1200" Left="10" Top="12" />
            <Game ID="main" Name="Game" Height="660" Width="471" Left="0" Top="0" />
            <Window1 ID="thoughts" Name="Thoughts" Height="278" Width="382" Left="471" Top="0" Visible="True" />
            <Window2 ID="chatter" Name="Chatter" Height="247" Width="400" Left="196" Top="0" Visible="True" />
          </Windows>
        </Genie>
        """;

    // ── The menu list ────────────────────────────────────────────────────

    [AvaloniaFact]
    public void The_load_list_ends_with_a_separator_and_the_browse_entry()
    {
        var vm = NewVm();
        Refresh(vm);

        var items = vm.SavedLayouts;
        Assert.True(items.Count >= 3, "the shipped layouts should be listed too");
        Assert.Equal("-", items[^2].Display);
        Assert.Equal(MainWindowViewModel.BrowseLayoutLabel, items[^1].Display);
        Assert.Same(vm.BrowseLayoutCommand, items[^1].Command);

        // Everything above the separator is a layout, loaded by name.
        Assert.All(items.Take(items.Count - 2), i =>
        {
            Assert.False(string.IsNullOrWhiteSpace(i.Name));
            Assert.Same(vm.LoadLayoutCommand, i.Command);
        });
    }

    [AvaloniaFact]
    public void Refreshing_twice_keeps_one_browse_entry()
    {
        var vm = NewVm();
        Refresh(vm);
        Refresh(vm);

        Assert.Single(vm.SavedLayouts, i => i.Display == MainWindowViewModel.BrowseLayoutLabel);
        Assert.Single(vm.SavedLayouts, i => i.Display == "-");
    }

    /// <summary>The menu hands each entry to its command as the parameter, so
    /// the browse command has to accept one. Headless there is no desktop
    /// window, so the picker returns nothing and the layout stays as it is.</summary>
    [AvaloniaFact]
    public void The_browse_entry_runs_from_the_menu_and_cancelling_changes_nothing()
    {
        var vm = NewVm();
        Refresh(vm);
        var before = vm.DockLayout;
        var lines  = vm.GameText.Lines.Count;

        var entry = vm.SavedLayouts[^1];
        entry.Command.Execute(entry);
        Dispatcher.UIThread.RunJobs();

        Assert.Same(before, vm.DockLayout);
        Assert.Equal(lines, vm.GameText.Lines.Count);
    }

    /// <summary>The separator entry is a row in the same list; a click that
    /// reaches it must do nothing.</summary>
    [AvaloniaFact]
    public void The_separator_entry_loads_nothing()
    {
        var vm = NewVm();
        Refresh(vm);
        var before = vm.DockLayout;
        var lines  = vm.GameText.Lines.Count;

        var separator = vm.SavedLayouts[^2];
        separator.Command.Execute(separator);
        Dispatcher.UIThread.RunJobs();

        Assert.Same(before, vm.DockLayout);
        Assert.Equal(lines, vm.GameText.Lines.Count);
    }

    // ── How the list draws ───────────────────────────────────────────────

    /// <summary>MainWindow.axaml feeds the Load Layout item from SavedLayouts and
    /// styles each row from its entry. The test below builds the same item in
    /// code, so this pins what it copies.</summary>
    [Fact]
    public void The_real_menu_still_builds_its_rows_from_the_list()
    {
        var xaml = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "MainWindow.axaml"));
        var host = Regex.Match(xaml, @"<MenuItem Header=""_Load Layout"".*?</MenuItem>", RegexOptions.Singleline);

        Assert.True(host.Success, "Load Layout item not found in MainWindow.axaml");
        Assert.Contains(@"ItemsSource=""{Binding SavedLayouts}""", host.Value);
        Assert.Contains(@"Selector=""MenuItem:not(.layouts-host)""", host.Value);
        Assert.Matches(@"Property=""Header""\s+Value=""\{Binding Display\}""", host.Value);
        Assert.Matches(@"Property=""Command""\s+Value=""\{Binding Command\}""", host.Value);
        Assert.Matches(@"Property=""CommandParameter""\s+Value=""\{Binding\}""", host.Value);
    }

    [AvaloniaFact]
    public void In_the_open_menu_the_dash_row_is_a_separator_and_browse_is_an_item()
    {
        var vm = NewVm();
        Refresh(vm);

        var host = new MenuItem { Header = "_Load Layout", ItemsSource = vm.SavedLayouts };
        host.Classes.Add("layouts-host");
        var rows = new Style(x => x.OfType<MenuItem>().Not(y => y.Class("layouts-host")));
        rows.Setters.Add(new Setter(MenuItem.HeaderProperty, new Binding(nameof(LayoutMenuItem.Display))));
        rows.Setters.Add(new Setter(MenuItem.CommandProperty, new Binding(nameof(LayoutMenuItem.Command))));
        rows.Setters.Add(new Setter(MenuItem.CommandParameterProperty, new Binding()));
        host.Styles.Add(rows);

        var layoutMenu = new MenuItem { Header = "_Layout" };
        layoutMenu.Items.Add(host);
        var menu = new Menu();
        menu.Items.Add(layoutMenu);
        var window = new Window { Width = 800, Height = 600, Content = menu };
        window.Show();
        try
        {
            void Pump() { Dispatcher.UIThread.RunJobs(); window.UpdateLayout(); Dispatcher.UIThread.RunJobs(); }
            Pump();
            layoutMenu.Open(); Pump();
            host.Open();       Pump();

            var count     = vm.SavedLayouts.Count;
            var separator = Assert.IsType<MenuItem>(host.ContainerFromIndex(count - 2));
            var browse    = Assert.IsType<MenuItem>(host.ContainerFromIndex(count - 1));
            var first     = Assert.IsType<MenuItem>(host.ContainerFromIndex(0));

            Assert.Contains(":separator", separator.Classes);
            Assert.NotEmpty(separator.GetVisualDescendants().OfType<Separator>());
            Assert.False(separator.Focusable);

            Assert.DoesNotContain(":separator", browse.Classes);
            Assert.Equal(MainWindowViewModel.BrowseLayoutLabel, browse.Header);
            Assert.Same(vm.BrowseLayoutCommand, browse.Command);
            Assert.True(browse.IsEffectivelyEnabled);

            Assert.DoesNotContain(":separator", first.Classes);
            Assert.Same(vm.LoadLayoutCommand, first.Command);
        }
        finally { window.Close(); }
    }

    // ── Loading a picked file ────────────────────────────────────────────

    [AvaloniaFact]
    public async Task A_layout_file_outside_the_stores_is_applied()
    {
        var vm = NewVm();
        vm.Display.ShowIconBar = false;
        vm.Display.ShowScriptBar = false;
        vm.Display.StatusBarAtBottom = false;
        var path = Path.Combine(_elsewhere, "my hunt.json");
        File.WriteAllText(path, vm.CaptureCurrentLayout().ToJson());

        vm.Display.ShowIconBar = vm.Display.ShowScriptBar = vm.Display.StatusBarAtBottom = true;
        var before = vm.DockLayout;

        Assert.True(await vm.LoadLayoutFromFileAsync(path));

        Assert.False(vm.Display.ShowIconBar);
        Assert.False(vm.Display.ShowScriptBar);
        Assert.False(vm.Display.StatusBarAtBottom);
        Assert.NotSame(before, vm.DockLayout);          // the dock tree was rebuilt from the file
        Assert.Equal($"[layout] loaded 'my hunt' from {path}", LastLine(vm));
    }

    [AvaloniaFact]
    public async Task A_loaded_file_is_not_copied_into_the_saved_layouts()
    {
        var vm = NewVm();
        var path = Path.Combine(_elsewhere, "my hunt.json");
        File.WriteAllText(path, vm.CaptureCurrentLayout().ToJson());

        Assert.True(await vm.LoadLayoutFromFileAsync(path));
        Refresh(vm);

        Assert.DoesNotContain(vm.SavedLayouts, i => i.Name == "my hunt");
        Assert.Empty(Directory.EnumerateFiles(Path.Combine(_dir, "data"), "my hunt*", SearchOption.AllDirectories));
    }

    [AvaloniaFact]
    public async Task A_Genie_4_layout_file_is_converted_and_applied()
    {
        var vm = NewVm();
        Assert.False(vm.Display.WindowedMode);
        var path = Path.Combine(_elsewhere, "bottomright.layout");
        File.WriteAllText(path, Genie4Xml);

        Assert.True(await vm.LoadLayoutFromFileAsync(path));

        Assert.True(vm.Display.WindowedMode);
        var lines = vm.GameText.Lines.Select(l => l.Text).ToList();
        Assert.Contains($"[layout] loaded Genie 4 layout 'bottomright' from {path}: 2 windows, in windowed mode", lines);
        Assert.Contains("[layout] windows with no Genie 5 panel (skipped): Chatter", lines);
    }

    [AvaloniaTheory]
    [InlineData("settings.json", """{"Profiles":[{"Name":"TesterDR"}]}""")]
    [InlineData("empty.json", "{}")]
    [InlineData("notes.layout", "these are my notes")]
    [InlineData("scripts.layout", "<Genie><Scripts/></Genie>")]
    public async Task A_file_that_is_not_a_layout_changes_nothing_and_says_so(string fileName, string text)
    {
        var vm = NewVm();
        vm.Display.ShowIconBar = false;
        var before = vm.DockLayout;
        var path = Path.Combine(_elsewhere, fileName);
        File.WriteAllText(path, text);

        Assert.False(await vm.LoadLayoutFromFileAsync(path));

        Assert.Same(before, vm.DockLayout);
        Assert.False(vm.Display.ShowIconBar);
        Assert.False(vm.Display.WindowedMode);
        Assert.StartsWith($"[layout] could not load '{path}': not a Genie", LastLine(vm));
    }

    // A file that looks like a layout and cannot be built. Each of these used
    // to change the bars, save them, and then fail on the windows.
    [AvaloniaTheory]
    [InlineData("no-children.json", """{"ShowStatusBar":false,"DockTree":{"Kind":"proportional","Children":null}}""")]
    [InlineData("empty-tree.json", """{"ShowStatusBar":false,"DockTree":{}}""")]
    [InlineData("null-bounds.json", """{"ShowStatusBar":false,"WindowedMode":true,"MdiBounds":{"game-text":null}}""")]
    [InlineData("half-tree.json", """{"ShowStatusBar":false,"DockTree":{"Kind":"proportional","Children":[{"Kind":"leaf","Id":"room"},{"Kind":"tooldock","Children":null}]}}""")]
    [InlineData("null-entry.json", """{"ShowStatusBar":false,"DockTree":{"Kind":"proportional","Children":[{"Kind":"leaf","Id":"room"},null]}}""")]
    [InlineData("leaf-root.json", """{"ShowStatusBar":false,"DockTree":{"Kind":"leaf","Id":"room"}}""")]
    [InlineData("null-float.json", """{"ShowStatusBar":false,"VisibleTools":["room"],"FloatingWindows":[null]}""")]
    [InlineData("infinite-width.json", """{"ShowStatusBar":false,"VisibleTools":["room"],"HasWindowGeometry":true,"WindowWidth":"Infinity"}""")]
    [InlineData("infinite-share.json", """{"ShowStatusBar":false,"DockTree":{"Kind":"proportional","Children":[{"Kind":"tooldock","Proportion":"Infinity","Children":[{"Kind":"leaf","Id":"room"}]},{"Kind":"tooldock","Proportion":0.25,"Children":[{"Kind":"leaf","Id":"mapper"}]}]}}""")]
    public async Task A_layout_file_that_cannot_be_built_changes_nothing_and_says_so(string fileName, string text)
    {
        var vm = NewVm();
        Assert.True(vm.Display.ShowStatusBar);
        var displayFile = Path.Combine(_dir, "data", "Config", "display.json");
        vm.Display.Save(displayFile);
        var savedBefore = File.ReadAllText(displayFile);
        var before = vm.DockLayout;
        var path = Path.Combine(_elsewhere, fileName);
        File.WriteAllText(path, text);

        Assert.False(await vm.LoadLayoutFromFileAsync(path));

        Assert.True(vm.Display.ShowStatusBar);
        Assert.False(vm.Display.WindowedMode);
        Assert.Same(before, vm.DockLayout);
        Assert.Equal(savedBefore, File.ReadAllText(displayFile));
        Assert.StartsWith($"[layout] could not load '{path}': not a ", LastLine(vm));
    }

    [AvaloniaFact]
    public async Task A_file_over_the_size_limit_is_not_read()
    {
        var vm = NewVm();
        var before = vm.DockLayout;
        var path = Path.Combine(_elsewhere, "huge.json");
        // A good layout, padded past the limit: only its size is wrong.
        File.WriteAllText(path, vm.CaptureCurrentLayout().ToJson() + new string(' ', (int)LayoutFile.MaxBytes));

        Assert.False(await vm.LoadLayoutFromFileAsync(path));

        Assert.Same(before, vm.DockLayout);
        Assert.Equal($"[layout] could not load '{path}': the file is larger than 1 MB, so it is not a layout", LastLine(vm));
    }

    [AvaloniaFact]
    public async Task A_file_that_has_gone_changes_nothing_and_says_so()
    {
        var vm = NewVm();
        var before = vm.DockLayout;
        var path = Path.Combine(_elsewhere, "gone.json");

        Assert.False(await vm.LoadLayoutFromFileAsync(path));

        Assert.Same(before, vm.DockLayout);
        Assert.StartsWith($"[layout] could not load '{path}': ", LastLine(vm));
    }
}
