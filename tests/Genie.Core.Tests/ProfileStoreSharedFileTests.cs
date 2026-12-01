using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Genie.Core.Profiles;
using Xunit;

namespace Genie.Core.Tests;

/// <summary>
/// profiles.json is one file for every running copy of the app, and each copy
/// holds the list in memory from when it started. A save used to write that
/// list back whole, so with two windows open the later save undid the other's
/// changes, and a window that started before a profile was added dropped that
/// profile and its saved password.
///
/// <para>Each test stands two stores on one file, as two windows would be.</para>
/// </summary>
public class ProfileStoreSharedFileTests
{
    private static string TempDir()
    {
        var d = Path.Combine(Path.GetTempPath(), "gc_shared_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(d);
        return d;
    }

    /// <summary>A file with three profiles, and a store that has loaded it.</summary>
    private static ProfileStore Seed(string path)
    {
        var store = new ProfileStore();
        store.Add("Alpha", "h", 1, "acct1", "pw", characterName: "Alpha");
        store.Add("Bravo", "h", 1, "acct2", "pw", characterName: "Bravo");
        store.Add("Carol", "h", 1, "acct3", "pw", characterName: "Carol");
        Assert.True(store.Save(path));
        return store;
    }

    private static ProfileStore Open(string path)
    {
        var store = new ProfileStore();
        store.Load(path);
        return store;
    }

    private static ConnectionProfile Named(ProfileStore store, string name)
        => store.Profiles.Single(p => p.Name == name);

    // ── a save keeps what another copy wrote ─────────────────────────────────

    [Fact]
    public void A_window_opened_before_a_profile_was_added_does_not_drop_it()
    {
        var dir = TempDir();
        try
        {
            var path = Path.Combine(dir, "profiles.json");
            Seed(path);
            var older = Open(path);

            var newer = Open(path);
            newer.Add("Delta", "h", 1, "acct4", "secret", characterName: "Delta");
            Assert.True(newer.Save(path));
            var deltaPassword = Named(newer, "Delta").EncryptedPassword;

            Named(older, "Bravo").DefaultLayoutName = "bravo-layout";
            Assert.True(older.Save(path));

            var onDisk = Open(path);
            Assert.Equal(new[] { "Alpha", "Bravo", "Carol", "Delta" },
                         onDisk.Profiles.Select(p => p.Name).ToArray());
            Assert.Equal(deltaPassword, Named(onDisk, "Delta").EncryptedPassword);
            Assert.Equal("bravo-layout", Named(onDisk, "Bravo").DefaultLayoutName);
        }
        finally { try { Directory.Delete(dir, true); } catch { } }
    }

    [Fact]
    public void Changes_to_different_profiles_from_two_windows_both_stay()
    {
        var dir = TempDir();
        try
        {
            var path = Path.Combine(dir, "profiles.json");
            Seed(path);
            var one = Open(path);
            var two = Open(path);

            Named(one, "Alpha").DefaultLayoutName = "alpha-layout";
            Assert.True(one.Save(path));
            Named(two, "Bravo").DefaultLayoutName = "bravo-layout";
            Assert.True(two.Save(path));
            Named(one, "Carol").DefaultLayoutName = "carol-layout";
            Assert.True(one.Save(path));

            var onDisk = Open(path);
            Assert.Equal("alpha-layout", Named(onDisk, "Alpha").DefaultLayoutName);
            Assert.Equal("bravo-layout", Named(onDisk, "Bravo").DefaultLayoutName);
            Assert.Equal("carol-layout", Named(onDisk, "Carol").DefaultLayoutName);
        }
        finally { try { Directory.Delete(dir, true); } catch { } }
    }

    [Fact]
    public void Changes_to_different_fields_of_one_profile_both_stay()
    {
        // One window re-saves the password, the other sets the startup layout.
        var dir = TempDir();
        try
        {
            var path = Path.Combine(dir, "profiles.json");
            Seed(path);
            var one = Open(path);
            var two = Open(path);

            var alpha = Named(two, "Alpha");
            two.Update(alpha.Id, alpha.Name, alpha.IsSimutronics, alpha.GameCode, alpha.CharacterName,
                       alpha.Host, alpha.Port, alpha.AccountName, "a-new-password");
            Assert.True(two.Save(path));
            var newPassword = alpha.EncryptedPassword;

            Named(one, "Alpha").DefaultLayoutName = "alpha-layout";
            Assert.True(one.Save(path));

            var onDisk = Named(Open(path), "Alpha");
            Assert.Equal(newPassword, onDisk.EncryptedPassword);
            Assert.Equal("alpha-layout", onDisk.DefaultLayoutName);
        }
        finally { try { Directory.Delete(dir, true); } catch { } }
    }

    [Fact]
    public void The_same_field_changed_in_two_windows_takes_the_later_save()
    {
        var dir = TempDir();
        try
        {
            var path = Path.Combine(dir, "profiles.json");
            Seed(path);
            var one = Open(path);
            var two = Open(path);

            Named(one, "Alpha").DefaultLayoutName = "from-one";
            Assert.True(one.Save(path));
            Named(two, "Alpha").DefaultLayoutName = "from-two";
            Assert.True(two.Save(path));

            Assert.Equal("from-two", Named(Open(path), "Alpha").DefaultLayoutName);
        }
        finally { try { Directory.Delete(dir, true); } catch { } }
    }

    [Fact]
    public void A_save_that_changed_nothing_does_not_undo_another_window()
    {
        var dir = TempDir();
        try
        {
            var path = Path.Combine(dir, "profiles.json");
            Seed(path);
            var idle = Open(path);
            var busy = Open(path);

            Named(busy, "Carol").DefaultLayoutName = "carol-layout";
            Assert.True(busy.Save(path));
            Assert.True(idle.Save(path));

            Assert.Equal("carol-layout", Named(Open(path), "Carol").DefaultLayoutName);
        }
        finally { try { Directory.Delete(dir, true); } catch { } }
    }

    [Fact]
    public void Only_one_profile_auto_connects_after_two_windows_save()
    {
        // Turning auto-connect on clears it on the others, which is a change
        // to those profiles too.
        var dir = TempDir();
        try
        {
            var path = Path.Combine(dir, "profiles.json");
            var seed = Seed(path);
            var a = Named(seed, "Alpha");
            seed.Update(a.Id, a.Name, a.IsSimutronics, a.GameCode, a.CharacterName,
                        a.Host, a.Port, a.AccountName, "", autoConnect: true);
            Assert.True(seed.Save(path));

            var one = Open(path);
            var two = Open(path);
            two.Add("Delta", "h", 1, "acct4", "pw");
            Assert.True(two.Save(path));

            var b = Named(one, "Bravo");
            one.Update(b.Id, b.Name, b.IsSimutronics, b.GameCode, b.CharacterName,
                       b.Host, b.Port, b.AccountName, "", autoConnect: true);
            Assert.True(one.Save(path));

            var onDisk = Open(path);
            Assert.Equal(4, onDisk.Profiles.Count);
            Assert.Equal("Bravo", onDisk.Profiles.Single(p => p.AutoConnect).Name);
        }
        finally { try { Directory.Delete(dir, true); } catch { } }
    }

    // ── removing ─────────────────────────────────────────────────────────────

    [Fact]
    public void A_profile_removed_here_stays_removed()
    {
        var dir = TempDir();
        try
        {
            var path = Path.Combine(dir, "profiles.json");
            Seed(path);
            var one = Open(path);
            var two = Open(path);

            two.Add("Delta", "h", 1, "acct4", "pw");
            Assert.True(two.Save(path));
            one.Remove(Named(one, "Bravo").Id);
            Assert.True(one.Save(path));

            Assert.Equal(new[] { "Alpha", "Carol", "Delta" },
                         Open(path).Profiles.Select(p => p.Name).ToArray());
        }
        finally { try { Directory.Delete(dir, true); } catch { } }
    }

    [Fact]
    public void A_profile_removed_in_another_window_is_not_written_back()
    {
        var dir = TempDir();
        try
        {
            var path = Path.Combine(dir, "profiles.json");
            Seed(path);
            var one = Open(path);
            var two = Open(path);

            two.Remove(Named(two, "Bravo").Id);
            Assert.True(two.Save(path));
            Named(one, "Alpha").DefaultLayoutName = "alpha-layout";
            Assert.True(one.Save(path));

            Assert.Equal(new[] { "Alpha", "Carol" }, Open(path).Profiles.Select(p => p.Name).ToArray());
            Assert.Equal(new[] { "Alpha", "Carol" }, one.Profiles.Select(p => p.Name).ToArray());
        }
        finally { try { Directory.Delete(dir, true); } catch { } }
    }

    [Fact]
    public void A_profile_removed_in_another_window_but_changed_here_is_kept()
    {
        // Losing an edit silently is worse than a deleted profile coming back.
        var dir = TempDir();
        try
        {
            var path = Path.Combine(dir, "profiles.json");
            Seed(path);
            var one = Open(path);
            var two = Open(path);

            two.Remove(Named(two, "Bravo").Id);
            Assert.True(two.Save(path));
            Named(one, "Bravo").DefaultLayoutName = "bravo-layout";
            Assert.True(one.Save(path));

            Assert.Equal("bravo-layout", Named(Open(path), "Bravo").DefaultLayoutName);
        }
        finally { try { Directory.Delete(dir, true); } catch { } }
    }

    // ── what the window holds afterwards ─────────────────────────────────────

    [Fact]
    public void A_save_updates_the_profiles_in_memory_without_replacing_them()
    {
        // The connected profile and an open dialog hold these objects.
        var dir = TempDir();
        try
        {
            var path = Path.Combine(dir, "profiles.json");
            Seed(path);
            var one = Open(path);
            var two = Open(path);
            var held = Named(one, "Alpha");

            Named(two, "Alpha").DefaultLayoutName = "alpha-layout";
            two.Add("Delta", "h", 1, "acct4", "pw");
            Assert.True(two.Save(path));
            Named(one, "Bravo").DefaultLayoutName = "bravo-layout";
            Assert.True(one.Save(path));

            Assert.Same(held, Named(one, "Alpha"));
            Assert.Equal("alpha-layout", held.DefaultLayoutName);
            Assert.Equal(new[] { "Alpha", "Bravo", "Carol", "Delta" },
                         one.Profiles.Select(p => p.Name).ToArray());
        }
        finally { try { Directory.Delete(dir, true); } catch { } }
    }

    [Fact]
    public void Refresh_takes_in_another_windows_profile_and_writes_nothing()
    {
        var dir = TempDir();
        try
        {
            var path = Path.Combine(dir, "profiles.json");
            Seed(path);
            var one = Open(path);
            var two = Open(path);
            two.Add("Delta", "h", 1, "acct4", "pw");
            Named(two, "Alpha").DefaultLayoutName = "alpha-layout";
            Assert.True(two.Save(path));
            var before = File.ReadAllText(path);

            one.Refresh(path);

            Assert.Equal(before, File.ReadAllText(path));
            Assert.Equal(new[] { "Alpha", "Bravo", "Carol", "Delta" },
                         one.Profiles.Select(p => p.Name).ToArray());
            Assert.Equal("alpha-layout", Named(one, "Alpha").DefaultLayoutName);
        }
        finally { try { Directory.Delete(dir, true); } catch { } }
    }

    [Fact]
    public void Refresh_keeps_a_change_made_here_that_is_not_saved_yet()
    {
        var dir = TempDir();
        try
        {
            var path = Path.Combine(dir, "profiles.json");
            Seed(path);
            var one = Open(path);
            var two = Open(path);
            Named(two, "Carol").DefaultLayoutName = "carol-layout";
            Assert.True(two.Save(path));

            Named(one, "Alpha").DefaultLayoutName = "alpha-layout";
            one.Remove(Named(one, "Bravo").Id);
            one.Refresh(path);
            Assert.Equal("alpha-layout", Named(one, "Alpha").DefaultLayoutName);
            Assert.DoesNotContain(one.Profiles, p => p.Name == "Bravo");
            Assert.True(one.Save(path));

            var onDisk = Open(path);
            Assert.Equal(new[] { "Alpha", "Carol" }, onDisk.Profiles.Select(p => p.Name).ToArray());
            Assert.Equal("alpha-layout", Named(onDisk, "Alpha").DefaultLayoutName);
            Assert.Equal("carol-layout", Named(onDisk, "Carol").DefaultLayoutName);
        }
        finally { try { Directory.Delete(dir, true); } catch { } }
    }

    [Fact]
    public void Refresh_with_no_file_keeps_the_list()
    {
        var dir = TempDir();
        try
        {
            var path = Path.Combine(dir, "profiles.json");
            var store = Seed(path);
            File.Delete(path);

            store.Refresh(path);

            Assert.Equal(3, store.Profiles.Count);
        }
        finally { try { Directory.Delete(dir, true); } catch { } }
    }

    // ── files that cannot be merged with ─────────────────────────────────────

    [Fact]
    public void A_file_without_ids_is_saved_as_before()
    {
        // Hand-written, so its profiles cannot be matched; the list in memory wins.
        var dir = TempDir();
        try
        {
            var path = Path.Combine(dir, "profiles.json");
            File.WriteAllText(path, "[{\"Name\":\"Alpha\"},{\"Name\":\"Bravo\"}]");
            var store = Open(path);

            Named(store, "Alpha").DefaultLayoutName = "alpha-layout";
            Assert.True(store.Save(path));

            var onDisk = Open(path);
            Assert.Equal(new[] { "Alpha", "Bravo" }, onDisk.Profiles.Select(p => p.Name).ToArray());
            Assert.Equal("alpha-layout", Named(onDisk, "Alpha").DefaultLayoutName);
            Assert.False(File.Exists(path + ".corrupt"));
        }
        finally { try { Directory.Delete(dir, true); } catch { } }
    }

    [Fact]
    public void A_file_damaged_since_it_was_loaded_is_kept_aside_and_the_save_goes_through()
    {
        var dir = TempDir();
        try
        {
            var path = Path.Combine(dir, "profiles.json");
            var store = Seed(path);
            const string damaged = "[{ half a profile list";
            File.WriteAllText(path, damaged);

            Assert.True(store.Save(path));

            Assert.Equal(damaged, File.ReadAllText(path + ".corrupt"));
            Assert.Equal(3, Open(path).Profiles.Count);
        }
        finally { try { Directory.Delete(dir, true); } catch { } }
    }

    // ── saves at the same moment ─────────────────────────────────────────────

    [Fact]
    public async Task Windows_saving_at_the_same_moment_all_get_their_profile_in()
    {
        var dir = TempDir();
        try
        {
            var path = Path.Combine(dir, "profiles.json");
            Seed(path);
            const int windows = 8;
            using var go = new ManualResetEventSlim(false);

            // A thread each, because the lock belongs to the thread that took it.
            var saves = Enumerable.Range(0, windows).Select(i => Task.Factory.StartNew(() =>
            {
                var store = Open(path);
                store.Add($"New{i}", "h", 1, $"acct{i}", "pw");
                go.Wait();
                return store.Save(path);
            }, TaskCreationOptions.LongRunning)).ToArray();
            go.Set();
            var results = await Task.WhenAll(saves);

            Assert.All(results, Assert.True);
            var names = Open(path).Profiles.Select(p => p.Name).ToArray();
            Assert.Equal(3 + windows, names.Length);
            for (var i = 0; i < windows; i++) Assert.Contains($"New{i}", names);
        }
        finally { try { Directory.Delete(dir, true); } catch { } }
    }

    /// <summary>Holds a profile file's save lock on a thread of its own until
    /// disposed, as another copy of the app does while it is saving.</summary>
    private sealed class OtherCopySaving : IDisposable
    {
        private readonly ManualResetEventSlim _done = new(false);
        private readonly Thread _thread;

        public OtherCopySaving(string path)
        {
            var taken = new ManualResetEventSlim(false);
            _thread = new Thread(() =>
            {
                using var mutex = ProfileStore.OpenLock(path);
                mutex.WaitOne();
                taken.Set();
                _done.Wait();
                mutex.ReleaseMutex();
            }) { IsBackground = true };
            _thread.Start();
            taken.Wait();
        }

        public void Dispose()
        {
            _done.Set();
            _thread.Join();
        }
    }

    [Fact]
    public void A_save_while_another_copy_is_saving_writes_nothing_and_the_next_one_carries_the_change()
    {
        var dir = TempDir();
        try
        {
            var path = Path.Combine(dir, "profiles.json");
            Seed(path);
            var before = File.ReadAllBytes(path);
            var store = Open(path);
            store.Add("Delta", "h", 1, "acct4", "pw", characterName: "Delta");

            using (new OtherCopySaving(path))
            {
                Assert.False(store.Save(path));
                Assert.Contains("another running copy", store.LastSaveError);
                Assert.Equal(before, File.ReadAllBytes(path));
                Assert.Equal(new[] { path }, Directory.GetFiles(dir));
            }

            Assert.True(store.Save(path));
            Assert.Null(store.LastSaveError);
            Assert.Equal(new[] { "Alpha", "Bravo", "Carol", "Delta" },
                         Open(path).Profiles.Select(p => p.Name).ToArray());
        }
        finally { try { Directory.Delete(dir, true); } catch { } }
    }

    [Fact]
    public void A_profile_added_while_another_copy_is_in_the_middle_of_a_save_is_not_lost()
    {
        var dir = TempDir();
        try
        {
            var path = Path.Combine(dir, "profiles.json");
            Seed(path);
            // The other copy has read the file for its save and holds the lock.
            var other = Open(path);
            other.Add("Echo", "h", 1, "acct5", "pw", characterName: "Echo");
            var mine = Open(path);
            mine.Add("Delta", "h", 1, "acct4", "pw", characterName: "Delta");

            using (new OtherCopySaving(path))
            {
                mine.Save(path);
                // ... and now writes what it read, with its own profile.
                File.WriteAllText(path, System.Text.Json.JsonSerializer.Serialize(other.Profiles));
            }
            mine.Save(path);

            Assert.Equal(new[] { "Alpha", "Bravo", "Carol", "Echo", "Delta" },
                         Open(path).Profiles.Select(p => p.Name).ToArray());
        }
        finally { try { Directory.Delete(dir, true); } catch { } }
    }

    [Fact]
    public void Save_leaves_no_lock_file_beside_the_profiles()
    {
        var dir = TempDir();
        try
        {
            var path = Path.Combine(dir, "profiles.json");
            var store = Seed(path);
            Assert.True(store.Save(path));

            Assert.Equal(new[] { path }, Directory.GetFiles(dir));
        }
        finally { try { Directory.Delete(dir, true); } catch { } }
    }
}
