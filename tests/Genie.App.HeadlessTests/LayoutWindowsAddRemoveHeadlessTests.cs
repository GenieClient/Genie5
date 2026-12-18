using System;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Reactive.Linq;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Dock.Avalonia.Controls;
using Dock.Model.Core;
using Genie.App.Docking;
using Genie.App.ViewModels;
using Genie.App.Views;
using Xunit;

namespace Genie.App.HeadlessTests;

/// <summary>
/// Public #500 — Configuration ▸ Layout ▸ Windows has Add and Remove, as Genie
/// 4's UCWindows did. Add names a window of your own and creates it, with the
/// settings in the form, as <c>#window add</c> does; Remove takes away a window
/// of your own and refuses Genie's own ("Standard windows may not be
/// removed."). A window added this way is part of a saved layout and comes
/// back when that layout loads, docked or windowed.
/// </summary>
public class LayoutWindowsAddRemoveHeadlessTests : IDisposable
{
    private readonly string _dir = Directory.CreateDirectory(
        Path.Combine(Path.GetTempPath(), "genie_layoutwin_" + Guid.NewGuid().ToString("N"))).FullName;

    public void Dispose()
    {
        try { Directory.Delete(_dir, true); } catch { }
    }

    private sealed class Rig : IDisposable
    {
        public MainWindowViewModel Vm { get; }
        public Window Main { get; }
        public LayoutPanel Panel { get; } = new();
        public int Saves;

        public Rig(string dataDir)
        {
            Vm = new MainWindowViewModel(startup: null, dataDirectoryOverride: dataDir);
            var dock = new DockControl { Layout = Vm.DockLayout, Factory = Vm.DockFactory, InitializeLayout = false };
            ((INotifyPropertyChanged)Vm).PropertyChanged += (_, e) =>
            {
                if (e.PropertyName == nameof(MainWindowViewModel.DockLayout)) dock.Layout = Vm.DockLayout;
            };
            Main = new Window { Width = 1200, Height = 800, Content = dock };
            Main.Show();
            Pump();
            InitPanel();
        }

        public void InitPanel() =>
            Panel.Initialize(Vm.WindowSettings, () => Saves++, null, Vm.UserWindows);

        public GenieDockFactory Factory => (GenieDockFactory)Vm.DockFactory!;

        public void Pump()
        {
            for (int i = 0; i < 3; i++) { Dispatcher.UIThread.RunJobs(); Main.UpdateLayout(); }
        }

        public void Click(string name) =>
            Panel.FindControl<Button>(name)!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));

        public void ClickApply() =>
            Avalonia.LogicalTree.LogicalExtensions.GetLogicalDescendants(Panel).OfType<Button>().First(b => (b.Content as string) == "Apply")
                 .RaiseEvent(new RoutedEventArgs(Button.ClickEvent));

        public T Ctl<T>(string name) where T : Control => Panel.FindControl<T>(name)!;
        public string Status => Ctl<TextBlock>("StatusText").Text ?? "";

        public void Select(string title)
        {
            var list = Ctl<ListBox>("WindowList");
            var items = ((System.Collections.IEnumerable)list.ItemsSource!).Cast<string>().ToList();
            list.SelectedIndex = items.FindIndex(i => i == title);
            Assert.True(list.SelectedIndex >= 0, $"{title} not in the list: {string.Join(", ", items)}");
        }

        public void AddWindow(string name, bool timestamp = false)
        {
            Click("AddWindowButton");
            Ctl<TextBox>("TitleBox").Text = name;
            Ctl<CheckBox>("TimestampCheck").IsChecked = timestamp;
            ClickApply();
            Pump();
        }

        public void Dispose() => Main.Close();
    }

    private string Data(string name = "data") => Path.Combine(_dir, name);

    [AvaloniaFact]
    public void Add_creates_the_named_window_with_the_forms_settings()
    {
        using var rig = new Rig(Data());
        rig.AddWindow("ExpMods", timestamp: true);

        var id = GenieDockFactory.PluginWindowId("ExpMods");
        Assert.NotNull(rig.Factory.TryGetPluginWindow("ExpMods"));
        Assert.True(rig.Factory.IsToolVisible(id));
        Assert.True(rig.Vm.WindowSettings.Get(id).Timestamp);
        Assert.Contains("Added 'ExpMods'", rig.Status);
        Assert.Equal("ExpMods", rig.Ctl<ListBox>("WindowList").SelectedItem);
        Assert.True(rig.Ctl<Button>("RemoveWindowButton").IsEnabled);
        Assert.Equal(1, rig.Saves);
    }

    [AvaloniaTheory]
    [InlineData("Room")]
    [InlineData("thoughts")]
    [InlineData("main")]
    public void Genies_own_window_names_are_refused(string name)
    {
        using var rig = new Rig(Data());
        var before = rig.Factory.PluginWindows().Count;
        rig.AddWindow(name);

        Assert.Contains("one of Genie's own windows", rig.Status);
        Assert.Equal(before, rig.Factory.PluginWindows().Count);
    }

    [AvaloniaFact]
    public void A_name_already_in_use_is_refused()
    {
        using var rig = new Rig(Data());
        rig.Factory.GetOrCreatePluginWindow("ExpMods");
        rig.InitPanel();
        rig.AddWindow("expmods");

        Assert.Contains("already a window called", rig.Status);
    }

    [AvaloniaFact]
    public void An_empty_name_is_refused()
    {
        using var rig = new Rig(Data());
        rig.AddWindow("   ");

        Assert.Contains("Give the window a name", rig.Status);
    }

    [AvaloniaFact]
    public void Remove_takes_away_a_window_a_script_made()
    {
        using var rig = new Rig(Data());
        rig.Factory.GetOrCreatePluginWindow("Data");   // #window add Data / #echo >Data
        rig.InitPanel();
        rig.Select("Data");
        Assert.True(rig.Ctl<Button>("RemoveWindowButton").IsEnabled);

        rig.Click("RemoveWindowButton");
        rig.Pump();

        var id = GenieDockFactory.PluginWindowId("Data");
        Assert.Null(rig.Factory.TryGetPluginWindow("Data"));
        Assert.False(rig.Factory.IsToolVisible(id));
        Assert.False(rig.Vm.WindowSettings.All.ContainsKey(id));
        Assert.Contains("Removed 'Data'", rig.Status);
        Assert.DoesNotContain("Data", ((System.Collections.IEnumerable)rig.Ctl<ListBox>("WindowList").ItemsSource!).Cast<string>());
    }

    [AvaloniaFact]
    public void A_removed_name_can_be_used_again()
    {
        using var rig = new Rig(Data());
        rig.AddWindow("ExpMods");
        rig.Click("RemoveWindowButton");
        rig.AddWindow("ExpMods");

        Assert.NotNull(rig.Factory.TryGetPluginWindow("ExpMods"));
        Assert.Contains("Added 'ExpMods'", rig.Status);
    }

    [AvaloniaTheory]
    [InlineData("Room")]
    [InlineData("Thoughts")]
    public void Genies_own_windows_cannot_be_removed(string title)
    {
        using var rig = new Rig(Data());
        rig.Select(title);

        Assert.False(rig.Ctl<Button>("RemoveWindowButton").IsEnabled);
    }

    [AvaloniaFact]
    public void A_plugins_window_cannot_be_removed()
    {
        using var rig = new Rig(Data());
        rig.Factory.GetOrCreatePluginWindow("Timers");
        rig.Factory.MarkPluginOwned("Timers");
        rig.InitPanel();
        rig.Select("Timers");

        Assert.False(rig.Ctl<Button>("RemoveWindowButton").IsEnabled);
        Assert.False(rig.Vm.UserWindows.Remove(GenieDockFactory.PluginWindowId("Timers")));
        Assert.NotNull(rig.Factory.TryGetPluginWindow("Timers"));
    }

    [AvaloniaFact]
    public void In_windowed_mode_the_added_window_opens_as_a_window()
    {
        using var rig = new Rig(Data());
        rig.Vm.ToggleWindowedModeCommand.Execute().Subscribe();
        rig.Pump();
        Assert.True(rig.Vm.Display.WindowedMode);

        rig.AddWindow("ExpMods");

        Assert.Single(rig.Main.GetVisualDescendants().OfType<MdiDocumentWindow>(),
            w => (w.DataContext as IDockable)?.Id == GenieDockFactory.PluginWindowId("ExpMods"));
    }

    // ── The restart check the issue asks for ────────────────────────────────

    private static void SaveLayoutAs(MainWindowViewModel vm, string name)
    {
        using var handler = vm.ShowLayoutSavePrompt.RegisterHandler(ctx =>
            ctx.SetOutput(new LayoutSaveResult(name, ctx.Input.DefaultScope ?? LayoutScope.Profile)));
        vm.SaveLayoutAsCommand.Execute().Subscribe();
        Dispatcher.UIThread.RunJobs();
    }

    private static void LoadLayout(MainWindowViewModel vm, string name)
    {
        vm.RefreshLayoutListCommand.Execute().Subscribe();
        vm.LoadLayoutCommand.Execute(vm.SavedLayouts.First(i => i.Name == name)).Subscribe();
        Dispatcher.UIThread.RunJobs();
    }

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void An_added_window_comes_back_with_a_saved_layout(bool windowed)
    {
        var data = Data();
        using (var first = new Rig(data))
        {
            if (windowed) { first.Vm.ToggleWindowedModeCommand.Execute().Subscribe(); first.Pump(); }
            first.AddWindow("ExpMods");
            SaveLayoutAs(first.Vm, "Mine");
        }

        using var next = new Rig(data);   // a new start
        Assert.Null(next.Factory.TryGetPluginWindow("ExpMods"));
        LoadLayout(next.Vm, "Mine");
        next.Pump();

        var id = GenieDockFactory.PluginWindowId("ExpMods");
        Assert.Equal("ExpMods", next.Factory.TryGetPluginWindow("ExpMods")?.Title);
        Assert.True(next.Factory.IsToolVisible(id));
        Assert.Equal(windowed, next.Vm.Display.WindowedMode);
        if (windowed)
            Assert.Single(next.Main.GetVisualDescendants().OfType<MdiDocumentWindow>(),
                w => (w.DataContext as IDockable)?.Id == id);
        // And it is the window #echo >ExpMods writes to, not a second one.
        Assert.Same(next.Factory.TryGetPluginWindow("ExpMods"), next.Factory.GetOrCreatePluginWindow("ExpMods", show: false));
    }
}
