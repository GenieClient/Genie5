using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Genie.App.Settings;
using Genie.App.ViewModels;
using Xunit;

namespace Genie.App.Tests;

public sealed class ManageLayoutRenameTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory().FullName;

    private ManageLayoutsViewModel Select(LayoutStore store, DisplaySettings display, string name)
    {
        var vm = new ManageLayoutsViewModel(store, null, null, [], _ => store, display, () => { }, () => { });
        vm.Selected = vm.Entries.Single(e => e.Name == name);
        return vm;
    }

    [Theory]
    [InlineData("One")]
    [InlineData("Two/Three")]
    [InlineData("Shipped")]
    [InlineData("shipped")]
    [InlineData("ONE")]
    public void OccupiedNamePreservesSourceDestinationAndDefault(string destination)
    {
        var shipped = Directory.CreateDirectory(Path.Combine(_dir, "shipped")).FullName;
        new LayoutStore(shipped).Save(new SavedLayout { Name = "Shipped", Description = "original" });
        var store = new LayoutStore(_dir, shipped);
        store.Save(new SavedLayout { Name = "One", Description = "first" });
        store.Save(new SavedLayout { Name = "Two_Three", Description = "second" });
        var display = new DisplaySettings { GlobalDefaultLayout = "Two_Three" };
        var vm = Select(store, display, "Two_Three");

        vm.Rename(destination);

        Assert.Equal("first", store.Load("One")?.Description);
        Assert.Equal("second", store.Load("Two_Three")?.Description);
        Assert.False(store.HasUserCopy("Shipped"));
        Assert.Contains("Shipped", store.List());
        Assert.Equal(3, store.List().Count);
        Assert.Equal("Two_Three", display.GlobalDefaultLayout);
        Assert.Contains("already exists", vm.Status);
    }

    [Fact]
    public void FreeNameMovesLayoutAndUpdatesDefaultToItsListedName()
    {
        var store = new LayoutStore(_dir);
        store.Save(new SavedLayout { Name = "Old", Description = "my windows" });
        var display = new DisplaySettings { GlobalDefaultLayout = "Old" };
        var vm = Select(store, display, "Old");

        vm.Rename("New/Layout");

        var entry = Assert.Single(vm.Entries);
        Assert.Equal("New_Layout", entry.Name);
        Assert.True(entry.IsDefault);
        Assert.Equal(entry.Name, display.GlobalDefaultLayout);
        Assert.Equal("my windows", store.Load(entry.Name)?.Description);
        Assert.False(store.Exists("Old"));
    }

    [Fact]
    public async Task TwoWindowsRenamingToTheSameNameKeepBothLayouts()
    {
        var store = new LayoutStore(_dir);
        store.Save(new SavedLayout { Name = "Left", Description = "first" });
        store.Save(new SavedLayout { Name = "Right", Description = "second" });
        var left = Select(store, new DisplaySettings(), "Left");
        var right = Select(store, new DisplaySettings(), "Right");

        await Task.WhenAll(Task.Run(() => left.Rename("Taken")), Task.Run(() => right.Rename("Taken")));

        var names = store.List();
        Assert.Contains("Taken", names);
        Assert.Equal(new[] { "first", "second" }, names.Select(n => store.Load(n)!.Description).OrderBy(d => d));
    }

    public void Dispose() => Directory.Delete(_dir, recursive: true);
}
