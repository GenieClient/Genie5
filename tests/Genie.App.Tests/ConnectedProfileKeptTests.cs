using System;
using System.IO;
using System.Linq;
using Genie.App.ViewModels;
using Genie.Core.Profiles;
using Xunit;

namespace Genie.App.Tests;

/// <summary>
/// The window tells the profile store which profile it is connected on, so
/// that profile stays in its list when another window deletes it: the session
/// still uses it. It is not written back, and once the connection is over it
/// goes from this window's list as well.
/// </summary>
// A MainWindowViewModel that builds its core (the first command or connect does
// it) points the shared highlight, preset and name engines (UserHighlights.Engine,
// DefaultHighlights.PresetEngine / NameEngine) at that core and does not put them
// back. Outside this collection that swapped an engine under a test that was
// using one, which failed now and then.
[Collection("highlight-statics")]
public class ConnectedProfileKeptTests
{
    private sealed class Harness : IDisposable
    {
        private readonly string _dir;
        public MainWindowViewModel Vm { get; }
        public ConnectionProfile Connected { get; }
        public string ProfilesPath { get; }

        public Harness()
        {
            _dir = Path.Combine(Path.GetTempPath(), "genie_app_tests_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_dir);
            Vm = new MainWindowViewModel(startup: null, dataDirectoryOverride: _dir);
            Vm.Profiles.Add("Alpha", "h", 1, "acct1", "pw", characterName: "Alpha");
            Connected = Vm.Profiles.Add("Bravo", "h", 1, "acct2", "pw", characterName: "Bravo");
            Vm.SaveProfiles();
            ProfilesPath = Directory.GetFiles(_dir, "profiles.json", SearchOption.AllDirectories).Single();
            // A connect sets both; there is no game to connect to here.
            typeof(MainWindowViewModel).GetProperty(nameof(MainWindowViewModel.ConnectedProfile))!
                .SetValue(Vm, Connected);
            SetConnected(true);
        }

        /// <summary>What the connection's state events set. The profile stays
        /// set after a disconnect, as in the app.</summary>
        public void SetConnected(bool connected) =>
            typeof(MainWindowViewModel).GetProperty(nameof(MainWindowViewModel.IsConnected))!
                .SetValue(Vm, connected);

        public Guid[] DeletedListOnDisk()
        {
            var list = ProfilesPath + ".deleted";
            return File.Exists(list)
                ? System.Text.Json.JsonSerializer.Deserialize<Guid[]>(File.ReadAllText(list)) ?? Array.Empty<Guid>()
                : Array.Empty<Guid>();
        }

        /// <summary>Another window deletes the profile this one is connected on.</summary>
        public void DeleteItElsewhere()
        {
            var other = new ProfileStore();
            other.Load(ProfilesPath);
            other.Remove(Connected.Id);
            Assert.True(other.Save(ProfilesPath));
        }

        public string[] NamesOnDisk()
        {
            var store = new ProfileStore();
            store.Load(ProfilesPath);
            return store.Profiles.Select(p => p.Name).ToArray();
        }

        public void Dispose()
        {
            try { Directory.Delete(_dir, recursive: true); } catch { /* best effort */ }
        }
    }

    [Fact]
    public void A_refresh_keeps_the_connected_profile_another_window_deleted()
    {
        using var h = new Harness();
        h.DeleteItElsewhere();

        h.Vm.RefreshProfiles();

        Assert.Contains(h.Connected, h.Vm.Profiles.Profiles);
    }

    [Fact]
    public void A_save_keeps_the_connected_profile_another_window_deleted_and_does_not_write_it_back()
    {
        using var h = new Harness();
        h.DeleteItElsewhere();
        Assert.Equal(new[] { "Alpha" }, h.NamesOnDisk());

        h.Vm.SaveProfiles();

        Assert.Contains(h.Connected, h.Vm.Profiles.Profiles);
        Assert.Equal(new[] { "Alpha" }, h.NamesOnDisk());
        Assert.Contains(h.Connected.Id, h.DeletedListOnDisk());
    }

    [Fact]
    public void A_startup_layout_set_while_connected_does_not_bring_the_deleted_profile_back()
    {
        // What Save Default Layout and #layout default do to the connected profile.
        using var h = new Harness();
        h.DeleteItElsewhere();

        h.Connected.DefaultLayoutName = "hunting";
        h.Vm.SaveProfiles();

        Assert.Equal(new[] { "Alpha" }, h.NamesOnDisk());
        Assert.Contains(h.Connected.Id, h.DeletedListOnDisk());
    }

    [Fact]
    public void A_profile_saved_while_connected_goes_once_the_connection_has_ended()
    {
        using var h = new Harness();
        h.DeleteItElsewhere();
        h.Connected.DefaultLayoutName = "hunting";
        h.Vm.SaveProfiles();                          // connected: kept, not written
        Assert.Contains(h.Connected, h.Vm.Profiles.Profiles);

        h.SetConnected(false);
        h.Vm.RefreshProfiles();

        Assert.DoesNotContain(h.Connected, h.Vm.Profiles.Profiles);
        Assert.Equal(new[] { "Alpha" }, h.NamesOnDisk());
        Assert.Contains(h.Connected.Id, h.DeletedListOnDisk());
    }

    // ── the layout commands, which set the window's profile's startup layout ──
    // They refresh the list before they change the profile. Changed first, a
    // profile another window deleted would read as edited here and be written back.

    /// <summary>The window's profile has a layout of its own named "hunting".</summary>
    private static void GiveItALayout(Harness h)
    {
        h.Vm.SetProfileLayoutScope(h.Connected);
        h.Vm.HandleLayoutCommand("save hunting");
    }

    [Theory]
    [InlineData("default hunting")]
    [InlineData("savedefault")]
    public void A_layout_command_while_connected_does_not_bring_the_deleted_profile_back(string command)
    {
        using var h = new Harness();
        GiveItALayout(h);
        h.DeleteItElsewhere();

        h.Vm.HandleLayoutCommand(command);

        Assert.Contains(h.Connected, h.Vm.Profiles.Profiles);      // still there for the session
        Assert.Equal(new[] { "Alpha" }, h.NamesOnDisk());
        Assert.Contains(h.Connected.Id, h.DeletedListOnDisk());
    }

    [Theory]
    [InlineData("default hunting")]
    [InlineData("savedefault")]
    public void A_layout_command_after_the_connection_does_not_bring_the_deleted_profile_back(string command)
    {
        // Nothing was saved or refreshed while connected, so the window still
        // holds the profile when the command runs.
        using var h = new Harness();
        GiveItALayout(h);
        h.DeleteItElsewhere();
        h.SetConnected(false);

        h.Vm.HandleLayoutCommand(command);

        Assert.DoesNotContain(h.Connected, h.Vm.Profiles.Profiles);
        Assert.Equal(new[] { "Alpha" }, h.NamesOnDisk());
        Assert.Contains(h.Connected.Id, h.DeletedListOnDisk());
    }

    [Fact]
    public void A_profile_deleted_after_the_connection_ended_is_not_brought_back_by_a_layout_command()
    {
        using var h = new Harness();
        GiveItALayout(h);
        h.SetConnected(false);
        h.DeleteItElsewhere();

        h.Vm.HandleLayoutCommand("default hunting");

        Assert.Equal(new[] { "Alpha" }, h.NamesOnDisk());
        Assert.Contains(h.Connected.Id, h.DeletedListOnDisk());
    }

    // Public #533 case 1: the commands said they had saved the default when
    // the profile was gone and nothing reached it.

    private static string[] LayoutFilesOf(Harness h)
    {
        var dir = Path.GetDirectoryName(h.ProfilesPath)!;
        return Directory.GetFiles(dir, "*", SearchOption.AllDirectories)
                        .Where(f => f.Contains(Path.DirectorySeparatorChar + "Layouts" + Path.DirectorySeparatorChar))
                        .OrderBy(f => f).ToArray();
    }

    [Theory]
    [InlineData("default hunting", true)]
    [InlineData("savedefault",     true)]
    [InlineData("default hunting", false)]
    [InlineData("savedefault",     false)]
    public void A_layout_command_on_a_profile_deleted_elsewhere_says_so_and_saves_nothing(string command, bool connected)
    {
        using var h = new Harness();
        GiveItALayout(h);
        var files = LayoutFilesOf(h);
        h.DeleteItElsewhere();
        h.SetConnected(connected);

        h.Vm.HandleLayoutCommand(command);

        var line = h.Vm.GameText.Lines.Last().Text;
        Assert.Equal("[layout] the profile 'Bravo' was deleted in another Genie window, so the default layout was not saved to it.", line);
        Assert.DoesNotContain(h.Vm.GameText.Lines, l => l.Text.Contains("this profile's default", StringComparison.Ordinal));
        Assert.Equal(files, LayoutFilesOf(h));               // no layout written into the deleted profile's folder
        Assert.Equal("", h.Connected.DefaultLayoutName);
        Assert.Equal(new[] { "Alpha" }, h.NamesOnDisk());
    }

    [Fact]
    public void The_layout_commands_still_save_on_a_profile_that_was_not_deleted()
    {
        using var h = new Harness();
        GiveItALayout(h);

        h.Vm.HandleLayoutCommand("default hunting");

        Assert.Equal("[layout] 'hunting' is now this profile's default.", h.Vm.GameText.Lines.Last().Text);
        Assert.Equal("hunting", DefaultOnDisk(h));
    }

    /// <summary>Another window sets the startup layout of this window's profile.</summary>
    private static void SetItsDefaultElsewhere(Harness h, string layout)
    {
        var other = new ProfileStore();
        other.Load(h.ProfilesPath);
        other.Profiles.Single(p => p.Id == h.Connected.Id).DefaultLayoutName = layout;
        Assert.True(other.Save(h.ProfilesPath));
    }

    private static string DefaultOnDisk(Harness h)
    {
        var store = new ProfileStore();
        store.Load(h.ProfilesPath);
        return store.Profiles.Single(p => p.Id == h.Connected.Id).DefaultLayoutName;
    }

    [Fact]
    public void Save_Default_Layout_saves_over_the_default_another_window_set()
    {
        // With no named layout loaded the current default is saved over. Chosen
        // from what this window last read, that was the old default: the
        // layout went into the old one and the line named it.
        using var h = new Harness();
        h.Vm.SetProfileLayoutScope(h.Connected);
        h.Vm.HandleLayoutCommand("save new");
        h.Vm.HandleLayoutCommand("save old");
        h.Vm.HandleLayoutCommand("default old");
        h.Vm.HandleLayoutCommand("reset");                 // no named layout is loaded now
        SetItsDefaultElsewhere(h, "new");

        h.Vm.HandleLayoutCommand("savedefault");

        Assert.Equal("[layout] saved 'new' as this profile's default.", h.Vm.GameText.Lines.Last().Text);
        Assert.Equal("new", DefaultOnDisk(h));
    }

    [Fact]
    public void Deleting_a_layout_clears_the_default_another_window_pointed_at_it()
    {
        using var h = new Harness();
        GiveItALayout(h);
        SetItsDefaultElsewhere(h, "hunting");

        h.Vm.HandleLayoutCommand("delete hunting");

        Assert.Equal("", DefaultOnDisk(h));
    }

    [Fact]
    public void After_the_connection_ended_a_refresh_lets_the_deleted_profile_go()
    {
        using var h = new Harness();
        h.SetConnected(false);
        h.DeleteItElsewhere();

        h.Vm.RefreshProfiles();

        Assert.DoesNotContain(h.Connected, h.Vm.Profiles.Profiles);
    }

    [Fact]
    public void After_the_connection_ended_a_save_does_not_write_the_deleted_profile_back()
    {
        using var h = new Harness();
        h.SetConnected(false);
        h.DeleteItElsewhere();

        h.Vm.SaveProfiles();

        Assert.DoesNotContain(h.Connected, h.Vm.Profiles.Profiles);
        Assert.Equal(new[] { "Alpha" }, h.NamesOnDisk());
        Assert.Contains(h.Connected.Id, h.DeletedListOnDisk());
    }

    [Fact]
    public void A_profile_deleted_while_connected_goes_once_the_connection_has_ended()
    {
        using var h = new Harness();
        h.DeleteItElsewhere();
        h.Vm.RefreshProfiles();                       // connected: kept
        Assert.Contains(h.Connected, h.Vm.Profiles.Profiles);

        h.SetConnected(false);
        h.Vm.RefreshProfiles();

        Assert.DoesNotContain(h.Connected, h.Vm.Profiles.Profiles);
        Assert.Equal(new[] { "Alpha" }, h.NamesOnDisk());
    }
}
