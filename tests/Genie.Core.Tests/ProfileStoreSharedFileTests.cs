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

    [Fact]
    public void Two_windows_that_each_turn_auto_connect_on_leave_it_on_the_later_one()
    {
        // Neither has seen the other's change: each cleared only the flags it held.
        var dir = TempDir();
        try
        {
            var path = Path.Combine(dir, "profiles.json");
            Seed(path);
            var one = Open(path);
            var two = Open(path);

            var a = Named(one, "Alpha");
            one.Update(a.Id, a.Name, a.IsSimutronics, a.GameCode, a.CharacterName,
                       a.Host, a.Port, a.AccountName, "", autoConnect: true);
            Assert.True(one.Save(path));
            var b = Named(two, "Bravo");
            two.Update(b.Id, b.Name, b.IsSimutronics, b.GameCode, b.CharacterName,
                       b.Host, b.Port, b.AccountName, "", autoConnect: true);
            Assert.True(two.Save(path));

            Assert.Equal("Bravo", Open(path).Profiles.Single(p => p.AutoConnect).Name);
            Assert.Equal("Bravo", two.Profiles.Single(p => p.AutoConnect).Name);
            one.Refresh(path);
            Assert.Equal("Bravo", one.Profiles.Single(p => p.AutoConnect).Name);
        }
        finally { try { Directory.Delete(dir, true); } catch { } }
    }

    [Fact]
    public void Auto_connect_turned_on_for_a_held_profile_leaves_the_flag_another_window_set()
    {
        // The held profile is not written, so clearing the other flag would
        // leave the file with none.
        var dir = TempDir();
        try
        {
            var path = Path.Combine(dir, "profiles.json");
            Seed(path);
            var one = Open(path);
            var two = Open(path);
            var connected = Named(one, "Bravo");

            two.Remove(Named(two, "Bravo").Id);
            var a = Named(two, "Alpha");
            two.Update(a.Id, a.Name, a.IsSimutronics, a.GameCode, a.CharacterName,
                       a.Host, a.Port, a.AccountName, "", autoConnect: true);
            Assert.True(two.Save(path));
            one.Update(connected.Id, connected.Name, connected.IsSimutronics, connected.GameCode,
                       connected.CharacterName, connected.Host, connected.Port, connected.AccountName, "",
                       autoConnect: true);
            Assert.True(one.Save(path, connected.Id));

            Assert.Equal("Alpha", Open(path).Profiles.Single(p => p.AutoConnect).Name);

            // Nor when the connection is over and the held profile goes.
            Assert.True(one.Save(path));
            Assert.Equal("Alpha", Open(path).Profiles.Single(p => p.AutoConnect).Name);
        }
        finally { try { Directory.Delete(dir, true); } catch { } }
    }

    [Fact]
    public void Auto_connect_ticked_on_a_held_profile_keeps_the_flag_another_profile_had()
    {
        // Public #533 case 3: Carol auto-connects. This window is connected on
        // Bravo, which another window deletes. Ticking Auto-connect on Bravo
        // cleared Carol's flag in memory before the save found Bravo held; Bravo
        // is not written, Carol was, and the file had no auto-connect profile.
        var dir = TempDir();
        try
        {
            var path = Path.Combine(dir, "profiles.json");
            var seed = Seed(path);
            var c = Named(seed, "Carol");
            seed.Update(c.Id, c.Name, c.IsSimutronics, c.GameCode, c.CharacterName,
                        c.Host, c.Port, c.AccountName, "", autoConnect: true);
            Assert.True(seed.Save(path));

            var one = Open(path);
            var two = Open(path);
            var connected = Named(one, "Bravo");
            two.Remove(Named(two, "Bravo").Id);
            Assert.True(two.Save(path));

            one.Update(connected.Id, connected.Name, connected.IsSimutronics, connected.GameCode,
                       connected.CharacterName, connected.Host, connected.Port, connected.AccountName, "",
                       autoConnect: true);
            Assert.True(one.Save(path, connected.Id));

            Assert.Equal("Carol", Open(path).Profiles.Single(p => p.AutoConnect).Name);
            Assert.True(Named(one, "Carol").AutoConnect);

            // And after the connection ends and the held profile goes.
            Assert.True(one.Save(path));
            Assert.Equal("Carol", Open(path).Profiles.Single(p => p.AutoConnect).Name);
        }
        finally { try { Directory.Delete(dir, true); } catch { } }
    }

    [Fact]
    public void Auto_connect_moved_to_a_profile_that_is_written_still_clears_the_other()
    {
        // The guard above must not keep two flags when the move does go through.
        var dir = TempDir();
        try
        {
            var path = Path.Combine(dir, "profiles.json");
            var seed = Seed(path);
            var c = Named(seed, "Carol");
            seed.Update(c.Id, c.Name, c.IsSimutronics, c.GameCode, c.CharacterName,
                        c.Host, c.Port, c.AccountName, "", autoConnect: true);
            Assert.True(seed.Save(path));

            var one = Open(path);
            var b = Named(one, "Bravo");
            one.Update(b.Id, b.Name, b.IsSimutronics, b.GameCode, b.CharacterName,
                       b.Host, b.Port, b.AccountName, "", autoConnect: true);
            Assert.True(one.Save(path, b.Id));

            Assert.Equal("Bravo", Open(path).Profiles.Single(p => p.AutoConnect).Name);
        }
        finally { try { Directory.Delete(dir, true); } catch { } }
    }

    [Fact]
    public void Is_saved_is_false_for_a_profile_another_window_deleted()
    {
        var dir = TempDir();
        try
        {
            var path = Path.Combine(dir, "profiles.json");
            Seed(path);
            var one = Open(path);
            var two = Open(path);
            var bravo = Named(one, "Bravo");
            Assert.True(one.IsSaved(bravo.Id));

            two.Remove(Named(two, "Bravo").Id);
            Assert.True(two.Save(path));

            // Connected on it: held, so in the list but not saved.
            one.Refresh(path, bravo.Id);
            Assert.Contains(bravo, one.Profiles);
            Assert.False(one.IsSaved(bravo.Id));

            // Not connected: gone.
            one.Refresh(path);
            Assert.False(one.IsSaved(bravo.Id));
            Assert.True(one.IsSaved(Named(one, "Alpha").Id));

            // A profile added here and not saved yet is one a save would write.
            var added = one.Add("Delta", "h", 1, "acct4", "pw");
            Assert.True(one.IsSaved(added.Id));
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

    [Fact]
    public void A_profile_removed_in_another_window_but_given_a_new_password_here_is_kept()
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
            var bravo = Named(one, "Bravo");
            one.Update(bravo.Id, bravo.Name, bravo.IsSimutronics, bravo.GameCode, bravo.CharacterName,
                       bravo.Host, bravo.Port, bravo.AccountName, "a-new-password");
            Assert.True(one.Save(path));

            var onDisk = Open(path);
            Assert.Equal("a-new-password", onDisk.GetPassword(Named(onDisk, "Bravo")));
        }
        finally { try { Directory.Delete(dir, true); } catch { } }
    }

    [Fact]
    public void Removing_the_last_profile_empties_the_list_in_both_windows()
    {
        var dir = TempDir();
        try
        {
            var path = Path.Combine(dir, "profiles.json");
            var seed = new ProfileStore();
            seed.Add("Only", "h", 1, "acct1", "pw", characterName: "Only");
            Assert.True(seed.Save(path));
            var one = Open(path);
            var two = Open(path);

            one.Remove(Named(one, "Only").Id);
            Assert.True(one.Save(path));
            Assert.True(two.Save(path));

            Assert.Empty(two.Profiles);
            Assert.Empty(Open(path).Profiles);
        }
        finally { try { Directory.Delete(dir, true); } catch { } }
    }

    [Fact]
    public void A_profile_written_back_comes_off_the_deleted_list()
    {
        // Left on it, the Id would take the profile from a window later, when
        // an older build drops it from the file.
        var dir = TempDir();
        try
        {
            var path = Path.Combine(dir, "profiles.json");
            Seed(path);
            var one = Open(path);
            var two = Open(path);
            var bravo = Named(two, "Bravo").Id;

            two.Remove(bravo);
            Assert.True(two.Save(path));
            Assert.Contains(bravo.ToString(), File.ReadAllText(path + ".deleted"));

            Named(one, "Bravo").DefaultLayoutName = "bravo-layout";   // changed here, so it is kept
            Assert.True(one.Save(path));

            Assert.False(File.Exists(path + ".deleted"));
            Assert.Equal(new[] { path }, Directory.GetFiles(dir));
        }
        finally { try { Directory.Delete(dir, true); } catch { } }
    }

    [Fact]
    public void A_damaged_deleted_list_takes_no_profile_away()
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
            File.WriteAllText(path + ".deleted", "{ not a list");
            Assert.True(one.Save(path));

            Assert.Contains(one.Profiles, p => p.Name == "Bravo");
            Assert.Contains(Open(path).Profiles, p => p.Name == "Bravo");
        }
        finally { try { Directory.Delete(dir, true); } catch { } }
    }

    [Fact]
    public void A_torn_deleted_list_keeps_the_deletions_it_still_names_and_is_set_aside()
    {
        // Public #533: a torn list read as empty, so every deletion was
        // forgotten and a profile another window deleted was written back.
        var dir = TempDir();
        try
        {
            var path = Path.Combine(dir, "profiles.json");
            Seed(path);
            var one = Open(path);
            var two = Open(path);
            var bravo = Named(two, "Bravo").Id;

            two.Remove(bravo);
            Assert.True(two.Save(path));
            var torn = $"[\n  \"{bravo}\",\n  \"0000";   // cut off mid-write
            File.WriteAllText(path + ".deleted", torn);
            Assert.True(one.Save(path));

            Assert.DoesNotContain(one.Profiles, p => p.Name == "Bravo");
            Assert.DoesNotContain(Open(path).Profiles, p => p.Name == "Bravo");
            Assert.Equal(torn, File.ReadAllText(path + ".deleted.corrupt"));
        }
        finally { try { Directory.Delete(dir, true); } catch { } }
    }

    [Fact]
    public void A_deleted_list_that_cannot_be_opened_fails_the_save_and_keeps_its_entries()
    {
        // Written over, it would lose Bravo's entry, and a window that still
        // holds Bravo would write the profile back.
        var dir = TempDir();
        try
        {
            var path = Path.Combine(dir, "profiles.json");
            Seed(path);
            var one = Open(path);
            var two = Open(path);
            var three = Open(path);

            two.Remove(Named(two, "Bravo").Id);
            Assert.True(two.Save(path));
            var list = File.ReadAllText(path + ".deleted");
            var before = File.ReadAllBytes(path);

            three.Remove(Named(three, "Carol").Id);
            using (new FileStream(path + ".deleted", FileMode.Open, FileAccess.ReadWrite, FileShare.None))
            {
                Assert.False(three.Save(path));
            }
            Assert.Equal(list, File.ReadAllText(path + ".deleted"));
            Assert.Equal(before, File.ReadAllBytes(path));

            Assert.True(three.Save(path));
            Assert.True(one.Save(path));
            Assert.Equal(new[] { "Alpha" }, Open(path).Profiles.Select(p => p.Name).ToArray());
        }
        finally { try { Directory.Delete(dir, true); } catch { } }
    }

    [Fact]
    public void Deletions_from_two_windows_are_both_on_the_list()
    {
        var dir = TempDir();
        try
        {
            var path = Path.Combine(dir, "profiles.json");
            Seed(path);
            var one = Open(path);
            var two = Open(path);
            var three = Open(path);
            var bravo = Named(one, "Bravo").Id;
            var carol = Named(one, "Carol").Id;

            two.Remove(bravo);
            Assert.True(two.Save(path));
            three.Remove(carol);
            Assert.True(three.Save(path));
            Assert.True(one.Save(path));

            var list = File.ReadAllText(path + ".deleted");
            Assert.Contains(bravo.ToString(), list);
            Assert.Contains(carol.ToString(), list);
            Assert.Equal(new[] { "Alpha" }, one.Profiles.Select(p => p.Name).ToArray());
            Assert.Equal(new[] { "Alpha" }, Open(path).Profiles.Select(p => p.Name).ToArray());
        }
        finally { try { Directory.Delete(dir, true); } catch { } }
    }

    [Fact]
    public void A_save_that_failed_takes_its_deletion_back_off_the_list()
    {
        var dir = TempDir();
        try
        {
            var path = Path.Combine(dir, "profiles.json");
            Seed(path);
            var one = Open(path);
            var bravo = Named(one, "Bravo").Id;
            one.Remove(bravo);

            // A folder where the temp file goes: the write fails.
            Directory.CreateDirectory(path + ".tmp");
            Assert.False(one.Save(path));
            Directory.Delete(path + ".tmp");
            Assert.False(File.Exists(path + ".deleted"));
            Assert.Contains(Open(path).Profiles, p => p.Name == "Bravo");

            Assert.True(one.Save(path));
            Assert.Contains(bravo.ToString(), File.ReadAllText(path + ".deleted"));
            Assert.Equal(new[] { "Alpha", "Carol" }, Open(path).Profiles.Select(p => p.Name).ToArray());
        }
        finally { try { Directory.Delete(dir, true); } catch { } }
    }

    [Fact]
    public void A_save_that_failed_leaves_a_deleted_profile_on_the_list()
    {
        // One changed it here, so its save would write the profile back and
        // take it off the list. That save fails: the delete still holds.
        var dir = TempDir();
        try
        {
            var path = Path.Combine(dir, "profiles.json");
            Seed(path);
            var one = Open(path);
            var two = Open(path);
            var three = Open(path);
            var bravo = Named(two, "Bravo").Id;

            two.Remove(bravo);
            Assert.True(two.Save(path));

            Named(one, "Bravo").DefaultLayoutName = "bravo-layout";
            Directory.CreateDirectory(path + ".tmp");
            Assert.False(one.Save(path));
            Directory.Delete(path + ".tmp");

            Assert.Contains(bravo.ToString(), File.ReadAllText(path + ".deleted"));
            Assert.True(three.Save(path));
            Assert.Equal(new[] { "Alpha", "Carol" }, Open(path).Profiles.Select(p => p.Name).ToArray());
        }
        finally { try { Directory.Delete(dir, true); } catch { } }
    }

    [Fact]
    public void A_save_that_failed_leaves_the_deleted_list_as_it_was()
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
            var list = File.ReadAllText(path + ".deleted");

            one.Remove(Named(one, "Carol").Id);
            Directory.CreateDirectory(path + ".tmp");
            Assert.False(one.Save(path));
            Directory.Delete(path + ".tmp");

            Assert.Equal(list, File.ReadAllText(path + ".deleted"));
        }
        finally { try { Directory.Delete(dir, true); } catch { } }
    }

    [Fact]
    public void A_save_that_cannot_take_a_profile_off_the_deleted_list_does_not_write_it_back()
    {
        // Written back and still on the list, the profile would go from this
        // window too the next time an older build drops it from the file.
        var dir = TempDir();
        try
        {
            var path = Path.Combine(dir, "profiles.json");
            Seed(path);
            var one = Open(path);
            var two = Open(path);
            var carol = Named(two, "Carol").Id;

            two.Remove(Named(two, "Bravo").Id);
            two.Remove(carol);
            Assert.True(two.Save(path));
            var before = File.ReadAllBytes(path);

            Named(one, "Bravo").DefaultLayoutName = "bravo-layout";   // changed here, so it is kept
            // A folder where the list's temp file goes.
            Directory.CreateDirectory(path + ".deleted.tmp");
            Assert.False(one.Save(path));
            Assert.Equal(before, File.ReadAllBytes(path));
            Directory.Delete(path + ".deleted.tmp");

            Assert.True(one.Save(path));
            Assert.Equal(new[] { "Alpha", "Bravo" }, Open(path).Profiles.Select(p => p.Name).ToArray());
            Assert.Equal($"[\"{carol}\"]", File.ReadAllText(path + ".deleted").Replace(" ", "").Replace("\n", "").Replace("\r", ""));
        }
        finally { try { Directory.Delete(dir, true); } catch { } }
    }

    [Fact]
    public void A_profile_goes_on_the_deleted_list_as_another_comes_off_it()
    {
        var dir = TempDir();
        try
        {
            var path = Path.Combine(dir, "profiles.json");
            Seed(path);
            var one = Open(path);
            var two = Open(path);
            var carol = Named(one, "Carol").Id;

            two.Remove(Named(two, "Bravo").Id);
            Assert.True(two.Save(path));

            Named(one, "Bravo").DefaultLayoutName = "bravo-layout";   // changed here, so it is kept
            one.Remove(carol);
            Assert.True(one.Save(path));

            Assert.Equal($"[\"{carol}\"]", File.ReadAllText(path + ".deleted").Replace(" ", "").Replace("\n", "").Replace("\r", ""));
            Assert.Equal(new[] { "Alpha", "Bravo" }, Open(path).Profiles.Select(p => p.Name).ToArray());
        }
        finally { try { Directory.Delete(dir, true); } catch { } }
    }

    [Fact]
    public void A_save_that_could_not_write_the_deleted_list_does_not_make_the_next_one_undo_another_window()
    {
        var dir = TempDir();
        try
        {
            var path = Path.Combine(dir, "profiles.json");
            Seed(path);
            var one = Open(path);
            var two = Open(path);

            Named(two, "Alpha").DefaultLayoutName = "first";
            Assert.True(two.Save(path));

            one.Remove(Named(one, "Carol").Id);
            // A folder where the list's temp file goes: the merge runs, the save fails.
            Directory.CreateDirectory(path + ".deleted.tmp");
            Assert.False(one.Save(path));
            Directory.Delete(path + ".deleted.tmp");

            Named(two, "Alpha").DefaultLayoutName = "second";
            Assert.True(two.Save(path));
            Assert.True(one.Save(path));

            var onDisk = Open(path);
            Assert.Equal("second", Named(onDisk, "Alpha").DefaultLayoutName);
            Assert.Equal(new[] { "Alpha", "Bravo" }, onDisk.Profiles.Select(p => p.Name).ToArray());
        }
        finally { try { Directory.Delete(dir, true); } catch { } }
    }

    [Fact]
    public void A_save_that_cannot_write_the_deleted_list_changes_nothing()
    {
        var dir = TempDir();
        try
        {
            var path = Path.Combine(dir, "profiles.json");
            Seed(path);
            var one = Open(path);
            var bravo = Named(one, "Bravo").Id;
            one.Remove(bravo);
            var before = File.ReadAllBytes(path);

            // A folder where the list goes.
            Directory.CreateDirectory(path + ".deleted");
            Assert.False(one.Save(path));
            Assert.Equal(before, File.ReadAllBytes(path));
            Assert.Equal(new[] { path }, Directory.GetFiles(dir));
            Directory.Delete(path + ".deleted");

            Assert.True(one.Save(path));
            Assert.Contains(bravo.ToString(), File.ReadAllText(path + ".deleted"));
            Assert.Equal(new[] { "Alpha", "Carol" }, Open(path).Profiles.Select(p => p.Name).ToArray());
        }
        finally { try { Directory.Delete(dir, true); } catch { } }
    }

    // ── a build from before the merge is still running ───────────────────────

    /// <summary>What a build from before the merge does at a save: it writes
    /// the list it holds, whatever the file has.</summary>
    private static void OlderBuildSaves(ProfileStore held, string path)
        => File.WriteAllText(path, System.Text.Json.JsonSerializer.Serialize(held.Profiles));

    [Fact]
    public void A_profile_an_older_build_dropped_from_the_file_is_kept_and_written_back()
    {
        var dir = TempDir();
        try
        {
            var path = Path.Combine(dir, "profiles.json");
            Seed(path);
            var older = Open(path);

            var mine = Open(path);
            mine.Add("Delta", "h", 1, "acct4", "secret", characterName: "Delta");
            Assert.True(mine.Save(path));
            var deltaPassword = Named(mine, "Delta").EncryptedPassword;

            OlderBuildSaves(older, path);
            Named(mine, "Alpha").DefaultLayoutName = "alpha-layout";
            Assert.True(mine.Save(path));

            Assert.Contains(mine.Profiles, p => p.Name == "Delta");
            var onDisk = Open(path);
            Assert.Equal(new[] { "Alpha", "Bravo", "Carol", "Delta" },
                         onDisk.Profiles.Select(p => p.Name).ToArray());
            Assert.Equal(deltaPassword, Named(onDisk, "Delta").EncryptedPassword);
            Assert.Equal("alpha-layout", Named(onDisk, "Alpha").DefaultLayoutName);
        }
        finally { try { Directory.Delete(dir, true); } catch { } }
    }

    [Fact]
    public void It_is_kept_also_when_a_window_opened_since_has_saved_the_shorter_list()
    {
        var dir = TempDir();
        try
        {
            var path = Path.Combine(dir, "profiles.json");
            Seed(path);
            var older = Open(path);

            var mine = Open(path);
            mine.Add("Delta", "h", 1, "acct4", "secret", characterName: "Delta");
            Assert.True(mine.Save(path));
            var deltaPassword = Named(mine, "Delta").EncryptedPassword;

            OlderBuildSaves(older, path);
            // Started after that, so it never held Delta, and it merges.
            var opened = Open(path);
            Named(opened, "Carol").DefaultLayoutName = "carol-layout";
            Assert.True(opened.Save(path));

            Assert.True(mine.Save(path));

            var onDisk = Open(path);
            Assert.Equal(new[] { "Alpha", "Bravo", "Carol", "Delta" },
                         onDisk.Profiles.Select(p => p.Name).ToArray());
            Assert.Equal(deltaPassword, Named(onDisk, "Delta").EncryptedPassword);
            Assert.Equal("carol-layout", Named(onDisk, "Carol").DefaultLayoutName);
        }
        finally { try { Directory.Delete(dir, true); } catch { } }
    }

    [Fact]
    public void A_profile_kept_through_a_refresh_still_goes_when_another_window_deletes_it()
    {
        var dir = TempDir();
        try
        {
            var path = Path.Combine(dir, "profiles.json");
            Seed(path);
            var older = Open(path);
            var mine = Open(path);
            mine.Add("Delta", "h", 1, "acct4", "pw", characterName: "Delta");
            Assert.True(mine.Save(path));
            var other = Open(path);

            OlderBuildSaves(older, path);
            mine.Refresh(path);
            Assert.Contains(mine.Profiles, p => p.Name == "Delta");

            other.Remove(Named(other, "Delta").Id);
            Assert.True(other.Save(path));
            Assert.True(mine.Save(path));

            Assert.DoesNotContain(mine.Profiles, p => p.Name == "Delta");
            Assert.Equal(new[] { "Alpha", "Bravo", "Carol" },
                         Open(path).Profiles.Select(p => p.Name).ToArray());
        }
        finally { try { Directory.Delete(dir, true); } catch { } }
    }

    [Fact]
    public void A_deleted_profile_an_older_build_wrote_back_comes_in_again()
    {
        // It held the profile from before the delete. Back in the file, the
        // profile is one to take in, not one this window removed.
        var dir = TempDir();
        try
        {
            var path = Path.Combine(dir, "profiles.json");
            Seed(path);
            var older = Open(path);
            var one = Open(path);
            var two = Open(path);

            two.Remove(Named(two, "Bravo").Id);
            Assert.True(two.Save(path));
            one.Refresh(path);
            Assert.DoesNotContain(one.Profiles, p => p.Name == "Bravo");

            OlderBuildSaves(older, path);
            one.Refresh(path);
            Assert.True(one.Save(path));

            Assert.Contains(one.Profiles, p => p.Name == "Bravo");
            Assert.Equal(new[] { "Alpha", "Bravo", "Carol" },
                         Open(path).Profiles.Select(p => p.Name).ToArray());
            Assert.False(File.Exists(path + ".deleted"));
        }
        finally { try { Directory.Delete(dir, true); } catch { } }
    }

    // ── the connected profile ────────────────────────────────────────────────

    private static Guid[] DeletedList(string path)
    {
        var list = path + ".deleted";
        return File.Exists(list)
            ? System.Text.Json.JsonSerializer.Deserialize<Guid[]>(File.ReadAllText(list)) ?? Array.Empty<Guid>()
            : Array.Empty<Guid>();
    }

    [Fact]
    public void The_connected_profile_stays_when_another_window_deletes_it()
    {
        // Opening a dialog refreshes. The session still uses the profile, so
        // it stays in the list, the same object as before.
        var dir = TempDir();
        try
        {
            var path = Path.Combine(dir, "profiles.json");
            Seed(path);
            var one = Open(path);
            var two = Open(path);
            var connected = Named(one, "Bravo");

            two.Remove(Named(two, "Bravo").Id);
            Assert.True(two.Save(path));

            one.Refresh(path, connected.Id);

            Assert.Same(connected, Named(one, "Bravo"));
        }
        finally { try { Directory.Delete(dir, true); } catch { } }
    }

    [Fact]
    public void A_save_while_connected_does_not_write_the_deleted_profile_back()
    {
        // The save used to write it back and take it off the deleted list, so
        // the deletion in the other window was undone for good.
        var dir = TempDir();
        try
        {
            var path = Path.Combine(dir, "profiles.json");
            Seed(path);
            var one = Open(path);
            var two = Open(path);
            var connected = Named(one, "Bravo");

            two.Remove(Named(two, "Bravo").Id);
            Assert.True(two.Save(path));
            Named(one, "Alpha").DefaultLayoutName = "alpha-layout";
            Assert.True(one.Save(path, connected.Id));

            Assert.Same(connected, Named(one, "Bravo"));                       // still there for the session
            Assert.Equal(new[] { "Alpha", "Carol" }, Open(path).Profiles.Select(p => p.Name).ToArray());
            Assert.Equal("alpha-layout", Named(Open(path), "Alpha").DefaultLayoutName);
            Assert.Equal(new[] { connected.Id }, DeletedList(path));
        }
        finally { try { Directory.Delete(dir, true); } catch { } }
    }

    [Fact]
    public void A_save_while_connected_that_changes_the_deleted_profile_does_not_write_it_back_either()
    {
        // Save Default Layout and #layout default set the connected profile's
        // startup layout. The other window's deletion stands; the change is
        // there for the rest of the session.
        var dir = TempDir();
        try
        {
            var path = Path.Combine(dir, "profiles.json");
            Seed(path);
            var one = Open(path);
            var two = Open(path);
            var connected = Named(one, "Bravo");

            two.Remove(Named(two, "Bravo").Id);
            Assert.True(two.Save(path));
            connected.DefaultLayoutName = "bravo-layout";
            Assert.True(one.Save(path, connected.Id));

            Assert.Equal("bravo-layout", Named(one, "Bravo").DefaultLayoutName);
            Assert.Equal(new[] { "Alpha", "Carol" }, Open(path).Profiles.Select(p => p.Name).ToArray());
            Assert.Equal(new[] { connected.Id }, DeletedList(path));
        }
        finally { try { Directory.Delete(dir, true); } catch { } }
    }

    [Fact]
    public void After_a_save_while_connected_the_deleted_profile_goes_when_the_connection_ends()
    {
        var dir = TempDir();
        try
        {
            var path = Path.Combine(dir, "profiles.json");
            Seed(path);
            var one = Open(path);
            var two = Open(path);
            var connected = Named(one, "Bravo");

            two.Remove(Named(two, "Bravo").Id);
            Assert.True(two.Save(path));
            connected.DefaultLayoutName = "bravo-layout";
            Assert.True(one.Save(path, connected.Id));

            one.Refresh(path);                                                  // not connected any more

            Assert.Equal(new[] { "Alpha", "Carol" }, one.Profiles.Select(p => p.Name).ToArray());
            two.Refresh(path);
            Assert.Equal(new[] { "Alpha", "Carol" }, two.Profiles.Select(p => p.Name).ToArray());
            Assert.Equal(new[] { "Alpha", "Carol" }, Open(path).Profiles.Select(p => p.Name).ToArray());
        }
        finally { try { Directory.Delete(dir, true); } catch { } }
    }

    [Fact]
    public void A_save_after_the_connection_ended_does_not_write_the_held_profile_back()
    {
        // Changed while it was held, and the first thing after the connection
        // is a save, not a refresh.
        var dir = TempDir();
        try
        {
            var path = Path.Combine(dir, "profiles.json");
            Seed(path);
            var one = Open(path);
            var two = Open(path);
            var connected = Named(one, "Bravo");

            two.Remove(Named(two, "Bravo").Id);
            Assert.True(two.Save(path));
            one.Refresh(path, connected.Id);
            connected.DefaultLayoutName = "bravo-layout";

            Assert.True(one.Save(path));

            Assert.Equal(new[] { "Alpha", "Carol" }, one.Profiles.Select(p => p.Name).ToArray());
            Assert.Equal(new[] { "Alpha", "Carol" }, Open(path).Profiles.Select(p => p.Name).ToArray());
            Assert.Equal(new[] { connected.Id }, DeletedList(path));
        }
        finally { try { Directory.Delete(dir, true); } catch { } }
    }

    [Fact]
    public void Several_saves_while_connected_leave_the_deleted_profile_out_each_time()
    {
        var dir = TempDir();
        try
        {
            var path = Path.Combine(dir, "profiles.json");
            Seed(path);
            var one = Open(path);
            var two = Open(path);
            var connected = Named(one, "Bravo");

            two.Remove(Named(two, "Bravo").Id);
            Assert.True(two.Save(path));
            Assert.True(one.Save(path, connected.Id));
            Named(one, "Carol").DefaultLayoutName = "carol-layout";
            Assert.True(one.Save(path, connected.Id));

            Assert.Same(connected, Named(one, "Bravo"));
            Assert.Equal(new[] { "Alpha", "Carol" }, Open(path).Profiles.Select(p => p.Name).ToArray());
            Assert.Equal(new[] { connected.Id }, DeletedList(path));
        }
        finally { try { Directory.Delete(dir, true); } catch { } }
    }

    [Fact]
    public void A_held_profile_that_is_written_again_elsewhere_is_a_profile_like_any_other()
    {
        // A build from before the merge writes its whole list, the deleted
        // profile included, and knows no deleted list.
        var dir = TempDir();
        try
        {
            var path = Path.Combine(dir, "profiles.json");
            Seed(path);
            var one = Open(path);
            var two = Open(path);
            var older = File.ReadAllText(path);                                 // what the older build holds
            var connected = Named(one, "Bravo");

            two.Remove(Named(two, "Bravo").Id);
            Assert.True(two.Save(path));
            one.Refresh(path, connected.Id);                                    // held
            File.WriteAllText(path, older);
            connected.DefaultLayoutName = "bravo-layout";
            Assert.True(one.Save(path, connected.Id));

            Assert.Equal("bravo-layout", Named(Open(path), "Bravo").DefaultLayoutName);
            Assert.Empty(DeletedList(path));
        }
        finally { try { Directory.Delete(dir, true); } catch { } }
    }

    [Fact]
    public void A_change_made_while_held_is_written_once_the_profile_is_in_the_file_again()
    {
        // The change was not written while the profile was held, so it still
        // counts as made here when an older build has written the profile back.
        var dir = TempDir();
        try
        {
            var path = Path.Combine(dir, "profiles.json");
            Seed(path);
            var one = Open(path);
            var two = Open(path);
            var older = File.ReadAllText(path);
            var connected = Named(one, "Bravo");

            two.Remove(Named(two, "Bravo").Id);
            Assert.True(two.Save(path));
            connected.DefaultLayoutName = "bravo-layout";
            Assert.True(one.Save(path, connected.Id));                          // held: not written
            File.WriteAllText(path, older);
            Assert.True(one.Save(path, connected.Id));

            Assert.Equal("bravo-layout", Named(one, "Bravo").DefaultLayoutName);
            Assert.Equal("bravo-layout", Named(Open(path), "Bravo").DefaultLayoutName);
        }
        finally { try { Directory.Delete(dir, true); } catch { } }
    }

    [Fact]
    public void A_profile_this_window_is_not_connected_on_goes_at_a_refresh()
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
            one.Refresh(path, Named(one, "Alpha").Id);

            Assert.Equal(new[] { "Alpha", "Carol" }, one.Profiles.Select(p => p.Name).ToArray());
        }
        finally { try { Directory.Delete(dir, true); } catch { } }
    }

    // ── a profile saved again, and a save that failed ────────────────────────

    [Fact]
    public void Saving_a_profile_again_with_the_password_it_has_keeps_one_set_in_another_window()
    {
        // The Connect dialog fills in the stored password and hands it back
        // at every save.
        var dir = TempDir();
        try
        {
            var path = Path.Combine(dir, "profiles.json");
            Seed(path);
            var one = Open(path);
            var two = Open(path);

            var theirs = Named(two, "Alpha");
            two.Update(theirs.Id, theirs.Name, theirs.IsSimutronics, theirs.GameCode, theirs.CharacterName,
                       theirs.Host, theirs.Port, theirs.AccountName, "a-new-password");
            Assert.True(two.Save(path));

            var mine = Named(one, "Alpha");
            var stored = mine.EncryptedPassword;
            one.Update(mine.Id, mine.Name, mine.IsSimutronics, mine.GameCode, mine.CharacterName,
                       mine.Host, mine.Port, mine.AccountName, one.GetPassword(mine));
            Assert.Equal(stored, mine.EncryptedPassword);
            Assert.True(one.Save(path));

            var onDisk = Open(path);
            Assert.Equal("a-new-password", onDisk.GetPassword(Named(onDisk, "Alpha")));
        }
        finally { try { Directory.Delete(dir, true); } catch { } }
    }

    [Fact]
    public void A_save_that_failed_does_not_make_the_next_one_undo_another_window()
    {
        var dir = TempDir();
        try
        {
            var path = Path.Combine(dir, "profiles.json");
            Seed(path);
            var one = Open(path);
            var two = Open(path);

            Named(two, "Alpha").DefaultLayoutName = "first";
            Assert.True(two.Save(path));

            // A folder where the temp file goes: the merge runs, the write fails.
            Directory.CreateDirectory(path + ".tmp");
            Assert.False(one.Save(path));
            Directory.Delete(path + ".tmp");

            Named(two, "Alpha").DefaultLayoutName = "second";
            Assert.True(two.Save(path));
            Assert.True(one.Save(path));

            Assert.Equal("second", Named(Open(path), "Alpha").DefaultLayoutName);
        }
        finally { try { Directory.Delete(dir, true); } catch { } }
    }

    [Fact]
    public void A_change_saved_here_is_not_written_again_over_another_windows_later_change()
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
            Named(one, "Bravo").DefaultLayoutName = "bravo-layout";
            Assert.True(one.Save(path));

            var onDisk = Open(path);
            Assert.Equal("from-two", Named(onDisk, "Alpha").DefaultLayoutName);
            Assert.Equal("bravo-layout", Named(onDisk, "Bravo").DefaultLayoutName);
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
    public void What_a_refresh_took_in_is_not_written_over_another_windows_later_change()
    {
        var dir = TempDir();
        try
        {
            var path = Path.Combine(dir, "profiles.json");
            Seed(path);
            var one = Open(path);
            var two = Open(path);

            Named(two, "Alpha").DefaultLayoutName = "first";
            Assert.True(two.Save(path));
            one.Refresh(path);
            Named(two, "Alpha").DefaultLayoutName = "second";
            Assert.True(two.Save(path));
            Assert.True(one.Save(path));

            Assert.Equal("second", Named(Open(path), "Alpha").DefaultLayoutName);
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
    public void A_file_that_could_not_be_loaded_does_not_make_a_later_save_delete_its_profiles()
    {
        // A good entry, then one that stops the load: nothing of the first
        // may be left behind to pass for a profile removed here.
        var dir = TempDir();
        try
        {
            var path = Path.Combine(dir, "profiles.json");
            Seed(path);
            var healthy = File.ReadAllText(path);
            File.WriteAllText(path, healthy.TrimEnd().TrimEnd(']') + ", null]");
            var store = Open(path);
            Assert.NotNull(store.LastLoadError);
            Assert.Empty(store.Profiles);

            File.WriteAllText(path, healthy);   // put right again, by hand or by another window
            Assert.True(store.Save(path));

            Assert.Equal(new[] { "Alpha", "Bravo", "Carol" }, Open(path).Profiles.Select(p => p.Name).ToArray());
            Assert.False(File.Exists(path + ".deleted"));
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

    // ── reading while another copy saves ─────────────────────────────────────
    // On Windows the file cannot be opened while a save swaps it in, and the
    // swap fails while the file is open. A read used to take no lock, so a
    // window starting during another's save could come up with no profiles,
    // and a save could fail because another window was reading.

    [Fact]
    public async Task A_window_starting_while_another_saves_gets_the_whole_list()
    {
        var dir = TempDir();
        try
        {
            var path = Path.Combine(dir, "profiles.json");
            var saver = Seed(path);
            using var done = new CancellationTokenSource();
            var problems = new System.Collections.Concurrent.ConcurrentBag<string>();

            var starting = Task.Factory.StartNew(() =>
            {
                while (!done.IsCancellationRequested)
                {
                    var window = Open(path);
                    if (window.LastLoadError is { } error) problems.Add(error);
                    else if (window.Profiles.Count < 3) problems.Add($"{window.Profiles.Count} profiles");
                }
            }, TaskCreationOptions.LongRunning);

            var failed = 0;
            for (var i = 0; i < 40; i++)
            {
                saver.Add($"New{i}", "h", 1, $"acct{i}", "pw");
                if (!saver.Save(path)) failed++;
            }
            done.Cancel();
            await starting;

            Assert.Empty(problems);
            Assert.Equal(0, failed);
            Assert.False(File.Exists(path + ".corrupt"));
            Assert.Equal(43, Open(path).Profiles.Count);
        }
        finally { try { Directory.Delete(dir, true); } catch { } }
    }

    [Fact]
    public async Task A_save_waits_out_something_else_that_has_the_file_open_for_a_moment()
    {
        var dir = TempDir();
        try
        {
            var path = Path.Combine(dir, "profiles.json");
            Seed(path);
            var store = Open(path);
            store.Add("Delta", "h", 1, "acct4", "pw", characterName: "Delta");

            // Not a copy of the app, so it holds no lock: a virus scanner, say.
            using var open = new ManualResetEventSlim(false);
            var scanner = Task.Factory.StartNew(() =>
            {
                using var held = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
                open.Set();
                Thread.Sleep(60);
            }, TaskCreationOptions.LongRunning);
            open.Wait();

            Assert.True(store.Save(path), store.LastSaveError);
            await scanner;
            Assert.Equal(new[] { "Alpha", "Bravo", "Carol", "Delta" },
                         Open(path).Profiles.Select(p => p.Name).ToArray());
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
                Assert.False(mine.Save(path));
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
