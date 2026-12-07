using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Genie.App.Settings;
using Genie.App.ViewModels;
using Genie.Core.Profiles;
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

    [Theory]
    [InlineData(LayoutScope.Global, "two", "Two", "Two")]
    [InlineData(LayoutScope.Profile, "two", "Two", "Two")]
    [InlineData(LayoutScope.Global, "a_b", "A/B", "A_B")]
    public void ChangingOnlyTheCaseRenamesTheSameFileAndMovesTheDefault(
        LayoutScope scope, string source, string destination, string stored)
    {
        var global = new LayoutStore(Path.Combine(_dir, "global"));
        var own = new LayoutStore(Path.Combine(_dir, "profile"));
        var store = scope == LayoutScope.Global ? global : own;
        store.Save(new SavedLayout { Name = source, Description = "my windows" });
        var written = new DateTime(2020, 1, 2, 3, 4, 5, DateTimeKind.Utc);
        File.SetLastWriteTimeUtc(Path.Combine(store.Folder, source + ".json"), written);
        var profile = new ConnectionProfile();
        var display = new DisplaySettings();
        if (scope == LayoutScope.Global) display.GlobalDefaultLayout = source;
        else profile.DefaultLayoutName = source;
        var vm = new ManageLayoutsViewModel(global, own, profile, [profile], _ => own, display, () => { }, () => { });
        vm.Selected = vm.Entries.Single(e => e.Name == source);

        vm.Rename(destination);

        var entry = Assert.Single(vm.Entries);
        Assert.Equal(stored, entry.Name);
        Assert.True(entry.IsDefault);
        Assert.Equal(stored, scope == LayoutScope.Global ? display.GlobalDefaultLayout : profile.DefaultLayoutName);
        var file = Assert.Single(Directory.GetFiles(store.Folder));
        Assert.Equal(stored + ".json", Path.GetFileName(file));
        Assert.Equal("my windows", SavedLayout.FromJson(File.ReadAllText(file))?.Description);
        // Moved, not copied: where case is ignored there is no second file to copy to.
        Assert.Equal(written, File.GetLastWriteTimeUtc(file));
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

    [Fact]
    public void ALayoutAnotherWindowDeletedIsReportedAndNothingIsMade()
    {
        var store = new LayoutStore(_dir);
        store.Save(new SavedLayout { Name = "Old", Description = "my windows" });
        var vm = Select(store, new DisplaySettings(), "Old");
        store.Delete("Old");

        vm.Rename("New");

        Assert.Equal("Could not read 'Old'.", vm.Status);
        Assert.Empty(store.List());
    }

    [Fact]
    public void AnUnwritableDestinationIsReportedAndChangesNothing()
    {
        var store = new LayoutStore(_dir);
        store.Save(new SavedLayout { Name = "Old", Description = "my windows" });
        Directory.CreateDirectory(Path.Combine(_dir, "New.json"));
        var display = new DisplaySettings { GlobalDefaultLayout = "Old" };
        var vm = Select(store, display, "Old");

        vm.Rename("New");

        Assert.StartsWith("Could not rename 'Old'", vm.Status);
        Assert.Equal("Old", display.GlobalDefaultLayout);
        Assert.Equal(new[] { "Old" }, store.List());
        Assert.Equal("my windows", store.Load("Old")?.Description);
    }

    [Theory]
    [InlineData("New")]
    [InlineData("OLD")]
    public void AReadOnlyFolderIsReportedAndChangesNothing(string destination)
    {
        // Unix only: Windows has no mode bits, and root is not held by them.
        if (OperatingSystem.IsWindows() || Environment.UserName == "root") return;
        var store = new LayoutStore(_dir);
        store.Save(new SavedLayout { Name = "Old", Description = "my windows" });
        var display = new DisplaySettings { GlobalDefaultLayout = "Old" };
        var vm = Select(store, display, "Old");

        File.SetUnixFileMode(_dir, UnixFileMode.UserRead | UnixFileMode.UserExecute);
        try { vm.Rename(destination); }
        finally { File.SetUnixFileMode(_dir, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute); }

        Assert.StartsWith("Could not rename 'Old'", vm.Status);
        Assert.Equal("Old", display.GlobalDefaultLayout);
        Assert.Equal(new[] { "Old" }, store.List());
        Assert.Equal("my windows", store.Load("Old")?.Description);
    }

    [Fact]
    public void ACopyThatFailsLeavesOnlyTheSource()
    {
        var store = new LayoutStore(_dir);
        store.Save(new SavedLayout { Name = "Old", Description = "my windows" });

        using (new FileStream(Path.Combine(_dir, "Old.json"), FileMode.Open, FileAccess.Read, FileShare.None))
            Assert.ThrowsAny<IOException>(() => store.TryRename("Old", "New", out _));

        Assert.Equal(new[] { "Old" }, store.List());
        Assert.Equal("my windows", store.Load("Old")?.Description);
    }

    [Fact]
    public void AShippedLayoutSavedOverIsListedOnceAndAFileWithNoNameNotAtAll()
    {
        var shipped = Directory.CreateDirectory(Path.Combine(_dir, "shipped")).FullName;
        new LayoutStore(shipped).Save(new SavedLayout { Name = "Shipped" });
        var store = new LayoutStore(Path.Combine(_dir, "user"), shipped);
        store.Save(new SavedLayout { Name = "shipped" });
        File.WriteAllText(Path.Combine(store.Folder, ".json"), "{}");

        Assert.Equal(new[] { "shipped" }, store.List());
    }

    public void Dispose() => Directory.Delete(_dir, recursive: true);
}
