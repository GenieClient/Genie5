using System;
using System.IO;
using System.Linq;
using Genie.App.ViewModels;
using Genie.Core.Profiles;
using Xunit;

namespace Genie.App.Tests;

/// <summary>
/// The window tells the profile store which profile it is connected on, so
/// that profile stays in its list when another window deletes it. Without
/// that a later edit of it, a startup layout for instance, was saved to nothing.
/// </summary>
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
            // A connect sets it; there is no game to connect to here.
            typeof(MainWindowViewModel).GetProperty(nameof(MainWindowViewModel.ConnectedProfile))!
                .SetValue(Vm, Connected);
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
    public void A_save_keeps_the_connected_profile_another_window_deleted()
    {
        using var h = new Harness();
        h.DeleteItElsewhere();
        Assert.Equal(new[] { "Alpha" }, h.NamesOnDisk());

        h.Vm.SaveProfiles();

        Assert.Contains(h.Connected, h.Vm.Profiles.Profiles);
        Assert.Equal(new[] { "Alpha", "Bravo" }, h.NamesOnDisk());
    }
}
